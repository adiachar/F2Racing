// placeholder.ts: a few made-up drivers so the first players don't find an empty game (Adi, Dec 14). They are
// temporary: made at start-up (env PLACEHOLDERS, on unless "0"), marked f2_player.placeholder = true, and removed all
// at once by starting the server with PLACEHOLDERS=0 (their accounts are deleted, with everything that hangs off them).
//  * They look like real drivers in search and on their driver card, and are always offline (search.ts, card.ts).
//  * Never in the online list (they have no socket), never on ranked boards (they never race: no f2_rank row).
//  * Closed to friend requests and room invites (friends.ts, rooms.ts: why "closed"): they could never answer.
// Their accounts use custom IDs "f2-placeholder-<n>"; custom sign-in is refused to the game (hooks.ts), so nobody can
// sign in as one.

interface Placeholder { n: string; cc: string; lv: number; av: number; bg: number; num: number; dr: number; sr: number; races: number; wins: number; podiums: number; }
const PLACEHOLDERS: Placeholder[] = [
    { n: "Kavi_Rane", cc: "IN", lv: 4, av: 0, bg: 0, num: 14, dr: 1180, sr: 3, races: 11, wins: 0, podiums: 1 },
    { n: "Tomas.V", cc: "CZ", lv: 7, av: 3, bg: 1, num: 8, dr: 1420, sr: 3, races: 19, wins: 1, podiums: 3 },
    { n: "Lia_Moreno", cc: "ES", lv: 9, av: 5, bg: 1, num: 21, dr: 1650, sr: 4, races: 26, wins: 2, podiums: 5 },
    { n: "Sanjay_GP", cc: "IN", lv: 12, av: 1, bg: 0, num: 44, dr: 1930, sr: 3, races: 34, wins: 3, podiums: 8 },
    { n: "Yuki.T", cc: "JP", lv: 15, av: 6, bg: 1, num: 9, dr: 2240, sr: 4, races: 41, wins: 5, podiums: 12 },
    { n: "Oskar_N", cc: "SE", lv: 18, av: 2, bg: 0, num: 31, dr: 2610, sr: 2, races: 52, wins: 4, podiums: 13 },
    { n: "Ravi.F1", cc: "IN", lv: 22, av: 4, bg: 1, num: 7, dr: 3150, sr: 4, races: 63, wins: 8, podiums: 19 },
    { n: "Elena_K", cc: "GR", lv: 26, av: 7, bg: 2, num: 27, dr: 3720, sr: 5, races: 77, wins: 9, podiums: 24 },
    { n: "Jayden.R", cc: "AU", lv: 31, av: 0, bg: 2, num: 3, dr: 4480, sr: 4, races: 95, wins: 13, podiums: 31 },
    { n: "Priya_S", cc: "IN", lv: 35, av: 5, bg: 2, num: 16, dr: 5240, sr: 5, races: 112, wins: 15, podiums: 38 },
    { n: "Marco.B", cc: "IT", lv: 41, av: 3, bg: 3, num: 55, dr: 7610, sr: 5, races: 138, wins: 21, podiums: 49 },
    { n: "Noor_A", cc: "AE", lv: 46, av: 6, bg: 3, num: 11, dr: 10840, sr: 6, races: 164, wins: 27, podiums: 61 },
];

function placeholderInit(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama): void {
    nk.sqlExec("ALTER TABLE f2_player ADD COLUMN IF NOT EXISTS placeholder BOOLEAN NOT NULL DEFAULT false", []);
    if ((ctx.env["PLACEHOLDERS"] || "1") === "0") { placeholderRemove(logger, nk); return; }
    let made = 0;
    for (let i = 0; i < PLACEHOLDERS.length; i++) {
        const p = PLACEHOLDERS[i];
        try {
            const userId = nk.authenticateCustom("f2-placeholder-" + (i + 1), undefined, true).userId;
            const row = playerEnsure(nk, logger, userId);
            nk.sqlExec("UPDATE f2_player SET placeholder = true WHERE user_id = $1", [userId]);
            // the name, unless a real driver has it already (then this one stays nameless: never shown)
            if (!row.name && !nameTaken(nk, nameKey(p.n), userId))
                nk.sqlExec("UPDATE f2_player SET name = $2, name_key = $3, country = $4 WHERE user_id = $1 AND name IS NULL", [userId, p.n, nameKey(p.n), p.cc]);
            cardEnsure(nk, userId);
            nk.sqlExec("UPDATE f2_card SET num = $2, avatar = $3, bg = $4, level = $5, dr = $6, sr = $7, races = $8, wins = $9, podiums = $10 WHERE user_id = $1",
                [userId, p.num, p.av, p.bg, p.lv, p.dr, p.sr, p.races, p.wins, p.podiums]);
            made++;
        } catch (e) { logger.warn("placeholder %s not made: %s", p.n, String(e)); }
    }
    logger.info("placeholder drivers: %d", made);
}

// every placeholder driver's account, deleted (their name, card, friends and requests go with it)
function placeholderRemove(logger: nkruntime.Logger, nk: nkruntime.Nakama): void {
    const rows = nk.sqlQuery("SELECT user_id FROM f2_player WHERE placeholder", []);
    for (let i = 0; i < rows.length; i++) {
        try { nk.accountDeleteId(String(rows[i].user_id), false); } catch (e) { logger.warn("placeholder not deleted: %s", String(e)); }
    }
    if (rows.length) logger.info("placeholder drivers removed: %d", rows.length);
}
