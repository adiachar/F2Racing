// ranked.ts: ranked online seasons (Docs/MULTIPLAYER.md "Ranked"). The rules are in rankrules.ts; this file keeps
// each driver's season row (f2_rank), answers the game's ranked RPCs, finds or makes a ranked room, and applies a
// ranked race's result when the room ends it (rooms.ts calls rankedResults). Everything is worked out here at the
// race's end: the phones only show it.

const RANK_TABLE =
    "CREATE TABLE IF NOT EXISTS f2_rank (" +
    " user_id UUID PRIMARY KEY REFERENCES users (id) ON DELETE CASCADE," +
    " season INT NOT NULL," +
    " rp INT NOT NULL," +
    " games INT NOT NULL DEFAULT 0," +             // ranked races this season
    " best INT NOT NULL DEFAULT -1," +             // best rank this season: tier * 3 + div (after placement)
    " badge INT NOT NULL DEFAULT -1," +            // the best rank of the last season played: shown next to the name
    " shield INT NOT NULL DEFAULT 0," +            // 1: just promoted, the next race can't drop the division
    " updated_at TIMESTAMPTZ NOT NULL DEFAULT now())";
const RANK_INDEX = "CREATE INDEX IF NOT EXISTS f2_rank_season_rp ON f2_rank (season, rp DESC)";

const RANKED_MAX = 20;
const RANKED_LAPS = 5;
const RANKED_COUNTDOWN_MS = 15000;      // from the 6th driver to the start (more may join until then)
const RANKED_BAND = 250;                // RP between a driver and a room's average to join it...
const RANKED_BAND_GROW = 25;            // ...plus this for every second the driver has been looking
const RANKED_LEVEL = 7;                 // driver level ranked opens at (MenuUI.RankedLevel, Adi Dec 14); the card's level
const RANKED_MIN_LAP_MS = 25000;        // no lap of any circuit is quicker: a faster ranked finish is refused

interface RankRow { season: number; rp: number; games: number; best: number; badge: number; shield: number; }

function rankTableInit(nk: nkruntime.Nakama): void {
    nk.sqlExec(RANK_TABLE, []);
    nk.sqlExec(RANK_INDEX, []);
}

// local tests only make laps this short (env RANKED_MIN_LAP_MS); the real server keeps the default
function rankedMinLapMs(ctx: nkruntime.Context): number {
    const v = Number(ctx.env["RANKED_MIN_LAP_MS"] || "");
    return v >= 1 && v <= RANKED_MIN_LAP_MS ? Math.floor(v) : RANKED_MIN_LAP_MS;
}

// the driver's level as the phone last sent it on the card (mp_card_set; it only goes up): below RANKED_LEVEL, no ranked
function rankedLocked(nk: nkruntime.Nakama, userId: string): boolean {
    const rows = nk.sqlQuery("SELECT level FROM f2_card WHERE user_id = $1", [userId]);
    return !rows.length || Number(rows[0].level) < RANKED_LEVEL;
}

function rankedMin(ctx: nkruntime.Context): number {
    const v = Number(ctx.env["RANKED_MIN"] || "");
    return v >= 2 && v <= RANKED_MAX ? Math.floor(v) : 6;
}

// the driver's row for this season, made or reset as needed (a new season: the partial reset, last season's best
// becomes the badge)
function rankRead(nk: nkruntime.Nakama, userId: string, season: number): RankRow {
    const rows = nk.sqlQuery("SELECT season, rp, games, best, badge, shield FROM f2_rank WHERE user_id = $1", [userId]);
    if (!rows.length) {
        nk.sqlExec("INSERT INTO f2_rank (user_id, season, rp) VALUES ($1, $2, $3) ON CONFLICT DO NOTHING", [userId, season, RANK_START_RP]);
        return { season: season, rp: RANK_START_RP, games: 0, best: -1, badge: -1, shield: 0 };
    }
    const r = rows[0];
    const row: RankRow = { season: Number(r.season), rp: Number(r.rp), games: Number(r.games), best: Number(r.best), badge: Number(r.badge), shield: Number(r.shield) };
    if (row.season < season) {
        const badge = row.best >= 0 ? row.best : row.badge;
        const rp = row.games >= RANK_PLACEMENT ? rankSoftReset(row.rp) : RANK_START_RP;
        nk.sqlExec("UPDATE f2_rank SET season = $2, rp = $3, games = 0, best = -1, badge = $4, shield = 0, updated_at = now() WHERE user_id = $1",
            [userId, season, rp, badge]);
        return { season: season, rp: rp, games: 0, best: -1, badge: badge, shield: 0 };
    }
    return row;
}

// position in the world (or one country) by RP among placed drivers of the season; 1 = top
function rankPos(nk: nkruntime.Nakama, season: number, rp: number, cc: string): number {
    const rows = cc
        ? nk.sqlQuery("SELECT count(*) AS n FROM f2_rank r JOIN f2_player p ON p.user_id = r.user_id WHERE r.season = $1 AND r.games >= $2 AND r.rp > $3 AND p.country = $4", [season, RANK_PLACEMENT, rp, cc])
        : nk.sqlQuery("SELECT count(*) AS n FROM f2_rank WHERE season = $1 AND games >= $2 AND rp > $3", [season, RANK_PLACEMENT, rp]);
    return Number(rows[0].n) + 1;
}

function rankCount(nk: nkruntime.Nakama, season: number, cc: string): number {
    const rows = cc
        ? nk.sqlQuery("SELECT count(*) AS n FROM f2_rank r JOIN f2_player p ON p.user_id = r.user_id WHERE r.season = $1 AND r.games >= $2 AND p.country = $3", [season, RANK_PLACEMENT, cc])
        : nk.sqlQuery("SELECT count(*) AS n FROM f2_rank WHERE season = $1 AND games >= $2", [season, RANK_PLACEMENT]);
    return Number(rows[0].n);
}

// "top n%" as a whole number 1..100 (0 = not placed or nobody yet)
function rankTopPct(pos: number, count: number): number {
    if (count <= 0 || pos <= 0) return 0;
    return Math.max(1, Math.min(100, Math.ceil(pos * 100 / count)));
}

// mp_rank: {} -> {ok, season, days, rp, tier, div, next, floor, place (placement races left), wpos, cpos, top, ctop,
// best, badge, shield, tracks}
function rpcRank(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitRank(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const now = Date.now(), season = rankSeason(now);
    const row = rankRead(nk, userId, season);
    const me = playerRead(nk, userId);
    const cc = me ? me.country : "";
    const placed = row.games >= RANK_PLACEMENT;
    const wpos = placed ? rankPos(nk, season, row.rp, "") : 0;
    const cpos = placed && cc ? rankPos(nk, season, row.rp, cc) : 0;
    const shown = rankShown(row.rp, wpos);
    return JSON.stringify({
        ok: true, season: season, days: rankDaysLeft(now), rp: row.rp, tier: shown.tier, div: shown.div,
        next: rankNext(row.rp), floor: rankDivFloor(Math.min(shown.tier, 4), shown.tier >= 5 ? 2 : shown.div),
        place: Math.max(0, RANK_PLACEMENT - row.games), wpos: wpos, cpos: cpos,
        top: placed ? rankTopPct(wpos, rankCount(nk, season, "")) : 0,
        ctop: cpos > 0 ? rankTopPct(cpos, rankCount(nk, season, cc)) : 0,
        best: row.best, badge: row.badge, shield: row.shield, tracks: rankWeekTracks(now), cc: cc
    });
}

function rankBoardRow(r: any, pos: number, me: string): any {
    const rp = Number(r.rp);
    const sh = rankShown(rp, Number(r.wpos) || pos);
    return { pos: pos, id: String(r.player_code), n: r.name || "", cc: r.country || "", rp: rp, t: sh.tier, dv: sh.div, me: String(r.user_id) === me ? 1 : 0 };
}

// mp_rank_board: {scope: near | country | world} -> {ok, scope, rows: [{pos, id, n, cc, rp, t, dv, me}], top: row|null}.
// near: the driver's country, 3 above and 3 below (the whole world when no country is set); country / world: the
// top 100. Only placed drivers are on a board.
function rpcRankBoard(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitRank(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const b = roomBody(payload);
    const scope = b.scope === "world" ? "world" : b.scope === "country" ? "country" : "near";
    const season = rankSeason(Date.now());
    const row = rankRead(nk, userId, season);
    const me = playerRead(nk, userId);
    const cc = scope === "world" || !me ? "" : me.country;
    const base = "SELECT r.user_id, r.rp, p.player_code, p.name, p.country FROM f2_rank r JOIN f2_player p ON p.user_id = r.user_id" +
        " WHERE r.season = $1 AND r.games >= $2 AND p.name IS NOT NULL" + (cc ? " AND p.country = $3" : "");
    const args: any[] = cc ? [season, RANK_PLACEMENT, cc] : [season, RANK_PLACEMENT];
    const rows: any[] = [];
    let top: any = null;
    if (scope !== "near") {
        const list = nk.sqlQuery(base + " ORDER BY r.rp DESC, p.player_code LIMIT 100", args);
        for (let i = 0; i < list.length; i++) rows.push(rankBoardRow(list[i], i + 1, userId));
    } else if (row.games >= RANK_PLACEMENT) {
        const n = args.length;
        const above = nk.sqlQuery(base + " AND r.rp > $" + (n + 1) + " ORDER BY r.rp ASC, p.player_code DESC LIMIT 3", args.concat([row.rp]));
        const below = nk.sqlQuery(base + " AND r.rp <= $" + (n + 1) + " AND r.user_id <> $" + (n + 2) + " ORDER BY r.rp DESC, p.player_code LIMIT 3", args.concat([row.rp, userId]));
        const mine = nk.sqlQuery(base + " AND r.user_id = $" + (n + 1), args.concat([userId]));
        const myPos = rankPos(nk, season, row.rp, cc);
        for (let i = above.length - 1; i >= 0; i--) rows.push(rankBoardRow(above[i], myPos - 1 - i, userId));
        if (mine.length) rows.push(rankBoardRow(mine[0], myPos, userId));
        for (let i = 0; i < below.length; i++) rows.push(rankBoardRow(below[i], myPos + 1 + i, userId));
        if (myPos > 4) {
            const t = nk.sqlQuery(base + " ORDER BY r.rp DESC, p.player_code LIMIT 1", args);
            if (t.length) top = rankBoardRow(t[0], 1, userId);
        }
    }
    return JSON.stringify({ ok: true, scope: scope, cc: cc, rows: rows, top: top });
}

// ---- matchmaking ----

interface RankedLabel { f2: number; rk: number; open: number; rp: number; n: number; max: number; pv?: number; }

// mp_ranked_find: {wait (seconds looking so far)} -> {ok, id} | {ok: false, why: name|level|rate}. level: the card's level is under RANKED_LEVEL
// (the phone sends mp_card_set first). The fullest ranked room
// still waiting for its start whose drivers are near this driver's RP (the band widens while the driver waits);
// none: a new ranked room on one of this week's circuits.
function rpcRankedFind(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitRoomCreate(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const me = playerRead(nk, userId);
    if (!me || !me.name) return JSON.stringify({ ok: false, why: "name" });
    if (rankedLocked(nk, userId)) return JSON.stringify({ ok: false, why: "level", level: RANKED_LEVEL });
    const b = roomBody(payload);
    const skip = typeof b.skip === "string" ? b.skip : "";
    const pv = roomInt(b.proto, 0, ROOM_PROTO_MAX, 0);     // only drivers on the same game version race together
    const wait = roomInt(b.wait, 0, 600, 0);
    const now = Date.now(), season = rankSeason(now);
    const row = rankRead(nk, userId, season);
    const band = RANKED_BAND + RANKED_BAND_GROW * wait;
    // the label index catches up about once a second: rooms made in the last seconds come from the cache too, so
    // drivers looking at the same moment meet in one room instead of each making their own
    const ms = nk.matchList(100, true, null, null, null, "+label.rk:1 +label.open:1");
    const seen: { [id: string]: boolean } = {};
    const fresh = nk.localcacheGet("rk:new");
    const freshIds = typeof fresh === "string" && fresh.length ? fresh.split(",") : [];
    for (let i = 0; i < freshIds.length; i++) {
        const m = nk.matchGet(freshIds[i]);
        if (m) ms.push(m);
    }
    let best: { id: string; l: RankedLabel } | null = null;
    for (let i = 0; i < ms.length; i++) {
        if (seen[ms[i].matchId]) continue;
        seen[ms[i].matchId] = true;
        let l: RankedLabel | null = null;
        try { l = JSON.parse(ms[i].label); } catch (e) { l = null; }
        if (!l || l.rk !== 1 || l.open !== 1 || ms[i].matchId === skip || l.n >= l.max || (l.pv || 0) !== pv) continue;
        if (l.n > 0 && Math.abs(l.rp - row.rp) > band) continue;
        if (!best || l.n > best.l.n) best = { id: ms[i].matchId, l: l };
    }
    if (best) return JSON.stringify({ ok: true, id: best.id });
    const tracks = rankWeekTracks(now);
    const id = nk.matchCreate(ROOM_MODULE, {
        name: "Ranked", track: tracks[Math.floor(Math.random() * tracks.length)], tn: "", laps: RANKED_LAPS, car: 0,
        max: RANKED_MAX, priv: true, ghost: false, code: "", region: roomRegion(ctx), host: "", ranked: true, min: rankedMin(ctx), minLap: rankedMinLapMs(ctx), proto: pv
    });
    freshIds.push(id);
    nk.localcachePut("rk:new", freshIds.slice(-8).join(","), 5);
    return JSON.stringify({ ok: true, id: id });
}

// ---- a ranked race's result (rooms.ts, when the room ends the race) ----
// order: the room's results (finishers by time, then those who did not finish, then those who left); uidOf: Player ID
// -> user ID for everyone who started. Writes every driver's new RP and returns, by Player ID, what the result
// screen shows: {d, beat, rp, t, dv, ft, fdv, up (1 promoted, -1 dropped, 0), place (placement races left), shield}.
function rankedResults(nk: nkruntime.Nakama, logger: nkruntime.Logger, order: RoomResult[], uidOf: { [pid: string]: string }): { [pid: string]: any } {
    const season = rankSeason(Date.now());
    const uids: string[] = [], rows: RankRow[] = [], rp: number[] = [], done: boolean[] = [], placing: boolean[] = [], pids: string[] = [];
    for (let i = 0; i < order.length; i++) {
        const uid = uidOf[order[i].id];
        if (!uid) continue;
        const row = rankRead(nk, uid, season);
        uids.push(uid); rows.push(row); rp.push(row.rp); done.push(order[i].ms > 0); placing.push(row.games < RANK_PLACEMENT); pids.push(order[i].id);
    }
    const out: { [pid: string]: any } = {};
    if (uids.length < 2) return out;
    const res = rankRace(rp, done, placing);
    for (let i = 0; i < uids.length; i++) {
        const row = rows[i];
        const before = rankOf(row.rp);
        const a = rankApply(row.rp, res[i].d, row.shield === 1);
        const after = rankOf(a.rp);
        const games = row.games + 1;
        const placedNow = games >= RANK_PLACEMENT;
        const code = after.tier * 3 + after.div;
        const best = placedNow ? Math.max(row.best, code) : row.best;
        // relative to what is stored (one driver in two rooms at once can't lose a result), never below 0
        nk.sqlExec("UPDATE f2_rank SET rp = GREATEST(0, rp + $2), games = games + 1, best = GREATEST(best, $3), shield = $4, updated_at = now() WHERE user_id = $1 AND season = $5",
            [uids[i], a.rp - row.rp, best, a.shield ? 1 : 0, season]);
        const wasPlaced = row.games >= RANK_PLACEMENT;
        const cmp = (after.tier - before.tier) * 3 + (after.div - before.div);
        out[pids[i]] = {
            d: a.rp - row.rp, beat: res[i].beat, rp: a.rp, t: after.tier, dv: after.div, ft: before.tier, fdv: before.div,
            up: !wasPlaced ? 0 : cmp > 0 ? 1 : cmp < 0 ? -1 : 0, place: Math.max(0, RANK_PLACEMENT - games), shield: a.shield ? 1 : 0,
            next: rankNext(a.rp), floor: rankDivFloor(after.tier, after.div)
        };
    }
    return out;
}
