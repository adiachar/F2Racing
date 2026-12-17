// rankrules.ts: the ranked rules as pure functions (no Nakama calls), so test/rules.test.mjs can run them directly.
// Docs/MULTIPLAYER.md "Ranked". Seasons last 4 weeks; ranks Bronze, Silver, Gold, Platinum, Diamond (III, II, I each),
// then Champion (world top 100 at Diamond I). Rank points (RP) move like a many-player Elo: beating a driver
// with more RP earns more, losing to one with less costs more. Quitting counts as last.

const RANK_SEASON_START_MS = Date.UTC(2026, 11, 14);    // Monday 14 Dec 2026, 00:00 UTC: season 1 starts
const RANK_SEASON_DAYS = 28;
const RANK_WEEK_MS = 7 * 86400000;
const RANK_START_RP = 900;                              // a new driver starts in Silver I
const RANK_PLACEMENT = 5;                               // races before the first rank shows
const RANK_K = 56;                                      // RP at stake in one race (all opponents together)
const RANK_K_PLACEMENT = 120;                           // placement races move faster
const RANK_TIERS = 6;                                   // 0 Bronze .. 4 Diamond, 5 Champion
const RANK_FLOOR = [0, 700, 1000, 1300, 1600];          // the first RP of each tier (Bronze .. Diamond); closer tiers (Dec 17)
const RANK_DIAMOND_STEP = 150;                          // Diamond III 1600, II 1750, I 1900 and up
const RANK_CHAMPION_TOP = 100;
const RANK_TRACKS = 10;                                 // circuits 1..10 of the game's list (0 is the test track)

function rankSeason(nowMs: number): number {
    if (nowMs < RANK_SEASON_START_MS) return 1;
    return 1 + Math.floor((nowMs - RANK_SEASON_START_MS) / (RANK_SEASON_DAYS * 86400000));
}

// whole days left in the season now running (at least 1 while it runs)
function rankDaysLeft(nowMs: number): number {
    const s = rankSeason(nowMs);
    const end = RANK_SEASON_START_MS + s * RANK_SEASON_DAYS * 86400000;
    return Math.max(1, Math.ceil((end - Math.max(nowMs, RANK_SEASON_START_MS)) / 86400000));
}

// the three circuits of this week (indices in the game's circuit list), the same for every driver
function rankWeekTracks(nowMs: number): number[] {
    const w = Math.max(0, Math.floor((nowMs - RANK_SEASON_START_MS) / RANK_WEEK_MS));
    const a = (w * 7) % RANK_TRACKS;
    return [1 + a, 1 + (a + 3) % RANK_TRACKS, 1 + (a + 7) % RANK_TRACKS];
}

// a division's first RP: tier 0..4, div 0 (III) .. 2 (I)
function rankDivFloor(tier: number, div: number): number {
    if (tier >= 4) return RANK_FLOOR[4] + div * RANK_DIAMOND_STEP;
    const lo = RANK_FLOOR[tier], hi = RANK_FLOOR[tier + 1];
    return Math.round(lo + (hi - lo) * div / 3);
}

// tier 0..4 and division 0..2 for some RP (Champion is decided by the world rank: rankShown)
function rankOf(rp: number): { tier: number; div: number } {
    let tier = 0;
    for (let t = 4; t >= 0; t--) if (rp >= RANK_FLOOR[t]) { tier = t; break; }
    let div = 0;
    for (let d = 2; d >= 0; d--) if (rp >= rankDivFloor(tier, d)) { div = d; break; }
    return { tier: tier, div: div };
}

// the rank a driver shows: Champion only at Diamond I and in the world top 100 (Adi, Dec 17: very hard to reach, even
// while there are few players)
function rankShown(rp: number, worldPos: number): { tier: number; div: number } {
    const r = rankOf(rp);
    if (r.tier === 4 && r.div === 2 && worldPos > 0 && worldPos <= RANK_CHAMPION_TOP) return { tier: 5, div: 2 };
    return r;
}

// RP of the next division (0 at Diamond I: only the world rank is above)
function rankNext(rp: number): number {
    const r = rankOf(rp);
    if (r.tier === 4 && r.div === 2) return 0;
    if (r.div < 2) return rankDivFloor(r.tier, r.div + 1);
    return rankDivFloor(r.tier + 1, 0);
}

// the season's partial reset: halfway back to the start
function rankSoftReset(rp: number): number {
    return Math.round(RANK_START_RP + (rp - RANK_START_RP) * 0.5);
}

// one race's RP for every driver. order: the finishing order (index 0 won); rp: each driver's RP before the race (same
// order); done: false for a driver who did not finish or left (they count as last, tied among themselves);
// placing: true for a driver still in the placement races. Returns per driver {d, beat}: the change, and the part of
// it won from drivers with more RP who finished behind (the result screen's "beat higher").
function rankRace(rp: number[], done: boolean[], placing: boolean[]): { d: number; beat: number }[] {
    const n = rp.length, out: { d: number; beat: number }[] = [];
    for (let i = 0; i < n; i++) {
        if (n < 2) { out.push({ d: 0, beat: 0 }); continue; }
        const k = (placing[i] ? RANK_K_PLACEMENT : RANK_K) / (n - 1);
        let sum = 0, beat = 0;
        for (let j = 0; j < n; j++) {
            if (j === i) continue;
            const s = !done[i] && !done[j] ? 0.5 : !done[i] ? 0 : !done[j] ? 1 : i < j ? 1 : 0;
            const e = 1 / (1 + Math.pow(10, (rp[j] - rp[i]) / 400));
            const g = k * (s - e);
            sum += g;
            if (rp[j] > rp[i] && s === 1) beat += g;
        }
        let d = Math.round(sum);
        if (rp[i] + d < 0) d = -rp[i];
        out.push({ d: d, beat: Math.max(0, Math.min(Math.round(beat), Math.max(0, d))) });
    }
    return out;
}

// the RP after a race, with the promotion shield: right after a promotion the next race can't drop the driver
// below the division's floor. Returns the new RP and whether the shield is up for the race after.
function rankApply(rp: number, d: number, shield: boolean): { rp: number; shield: boolean } {
    let now = rp + d;
    if (now < 0) now = 0;
    const before = rankOf(rp);
    if (shield && d < 0) {
        const floor = rankDivFloor(before.tier, before.div);
        if (now < floor) now = Math.min(rp, floor);
    }
    const after = rankOf(now);
    const promoted = after.tier > before.tier || (after.tier === before.tier && after.div > before.div);
    return { rp: now, shield: promoted };
}
