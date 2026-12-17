// search.ts: finding other players (Docs/MULTIPLAYER.md "Player search").
//  * mp_player_search {q}: a 10-digit Player ID finds that player; otherwise the start of a name (compared the way
//    names are kept unique: rules.ts nameKey), using an index, so it stays fast with millions of players.
//  * mp_online_list {}: some of the drivers online now (the socket's mp_hello puts them in ONLINE_STREAM). The list of
//    who is online is read from memory once every ONLINE_LIST_S seconds for everyone; each caller gets a different
//    slice of it.
//  * online: 0 offline, 1 online, 2 racing. A driver who chose "appear offline" (mp_hello {hide: true}) shows 0 and is
//    never listed. Racing is set by rooms.ts for the length of a race (localcache "race:<user>"), and cleared when the
//    driver leaves the room. Placeholder drivers (placeholder.ts) are always offline.
// A row: {id, n, cc, on, lv, t, dv, av, ph}: Player ID, name, country, online, level, ranked tier/division (-1 when not
// placed this season), card picture (avatar 0..7, 255 = photo), photo version (0 = none), friend state (friends.ts) and
// cl (1: a placeholder driver, closed to friend requests and invites).
// Tap a row: mp_card {id}.

const SEARCH_MAX = 20;
const ONLINE_LIST_MAX = 30;
const ONLINE_LIST_S = 10;

function searchInit(nk: nkruntime.Nakama): void {
    // prefix search on the unique name key: in byte order ("C"), LIKE 'abc%' is a range of this index and ORDER BY
    // walks it, so a search reads only the rows it returns
    nk.sqlExec("CREATE INDEX IF NOT EXISTS f2_player_name_c ON f2_player ((name_key COLLATE \"C\"))", []);
}

// online: a socket is open (every socket of a user is in that user's notification stream, mode 0) and the game is in
// front ("away" while it is in the background: mp_hello {away}). A drop shorter than ONLINE_GRACE_S (a phone switching
// network and reconnecting) doesn't show as offline. Appear offline always wins.
const ONLINE_GRACE_S = 12;
function playerOnline(nk: nkruntime.Nakama, userId: string): number {
    if (nk.localcacheGet("hide:" + userId) === 1 || nk.localcacheGet("away:" + userId) === 1) return 0;
    if (nk.streamCount({ mode: 0, subject: userId }) > 0) nk.localcachePut("on:" + userId, 1, ONLINE_GRACE_S);
    else if (nk.localcacheGet("on:" + userId) !== 1) return 0;
    return nk.localcacheGet("race:" + userId) === 1 ? 2 : 1;
}

const SEARCH_ROW_SQL =
    "SELECT p.user_id, p.player_code, p.name, p.country, p.placeholder, c.level, c.avatar, c.photo_ver, c.photo_hidden, c.photo IS NOT NULL AS has_photo," +
    " r.rp, r.season, r.games FROM f2_player p LEFT JOIN f2_card c ON c.user_id = p.user_id LEFT JOIN f2_rank r ON r.user_id = p.user_id ";

// st: the caller's friend states by user ID (friends.ts), or null to look them up for these rows
function searchRows(nk: nkruntime.Nakama, rows: any[], skip: string, st: { [id: string]: number } | null): any[] {
    const season = rankSeason(Date.now());
    if (!st) {
        const ids: string[] = [];
        for (let i = 0; i < rows.length; i++) ids.push(String(rows[i].user_id));
        st = skip ? friendStates(nk, skip, ids) : {};
    }
    const out: any[] = [];
    for (let i = 0; i < rows.length; i++) {
        const r = rows[i];
        const uid = String(r.user_id);
        if (uid === skip || !r.name) continue;
        let t = -1, dv = -1;
        if (r.rp !== null && r.rp !== undefined && Number(r.season) === season && Number(r.games) >= RANK_PLACEMENT) {
            const sh = rankOf(Number(r.rp));         // Champion needs the world place: shown on the card, not in lists
            t = sh.tier; dv = sh.div;
        }
        const photo = r.has_photo && Number(r.photo_hidden) === 0 ? Number(r.photo_ver) : 0;
        let av = r.avatar === null || r.avatar === undefined ? 0 : Number(r.avatar);
        if (av === CARD_AVATAR_PHOTO && !photo) av = 0;
        out.push({ id: String(r.player_code), n: r.name, cc: r.country || "", on: r.placeholder ? 0 : playerOnline(nk, uid),
            lv: r.level === null || r.level === undefined ? 1 : Number(r.level), t: t, dv: dv, av: av, ph: photo,
            fs: st[uid] === undefined || st[uid] === 3 ? -1 : st[uid], cl: r.placeholder ? 1 : 0 });
    }
    return out;
}

// mp_player_search: {q} -> {ok, rows} | {ok: false, why: short|rate}. Online players first, then by name.
function rpcPlayerSearch(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitSearch(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const q = String(roomBody(payload).q || "").trim();
    const digits = q.replace(/[\s-]/g, "");
    let rows: any[];
    if (/^\d{10}$/.test(digits)) {
        rows = nk.sqlQuery(SEARCH_ROW_SQL + "WHERE p.player_code = $1", [Number(digits)]);
    } else {
        if (q.length < 2 || q.length > 16 || !/^[A-Za-z0-9_.]+$/.test(q)) return JSON.stringify({ ok: false, why: "short" });
        const key = nameKey(q).replace(/[\\%_]/g, "\\$&");
        if (key.length < 2) return JSON.stringify({ ok: false, why: "short" });
        // the exact name first, then names that start with it in index order (reads only SEARCH_MAX index entries,
        // however many millions of names share a short start)
        rows = nk.sqlQuery(SEARCH_ROW_SQL + "WHERE p.name_key = $1", [nameKey(q)]);
        const more = nk.sqlQuery(SEARCH_ROW_SQL + "WHERE p.name_key COLLATE \"C\" LIKE $1 AND p.name_key <> $2 ORDER BY p.name_key COLLATE \"C\" LIMIT $3",
            [key + "%", nameKey(q), SEARCH_MAX]);
        for (let i = 0; i < more.length; i++) rows.push(more[i]);
    }
    const list = searchRows(nk, rows, userId, null);
    list.sort(function (a, b) { return (b.on > 0 ? 1 : 0) - (a.on > 0 ? 1 : 0); });
    if (list.length > SEARCH_MAX) list.length = SEARCH_MAX;
    return JSON.stringify({ ok: true, rows: list });
}

// mp_online_list: {} -> {ok, rows, online}
function rpcOnlineList(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitSearch(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    let ids = nk.localcacheGet("ol:ids");
    if (typeof ids !== "string") {
        const seen: { [k: string]: boolean } = {};
        const all: string[] = [];
        const ps = nk.streamUserList(ONLINE_STREAM, true, true);
        for (let i = 0; i < ps.length; i++) {
            const u = ps[i].userId;
            if (seen[u] || nk.localcacheGet("hide:" + u) === 1 || nk.localcacheGet("away:" + u) === 1) continue;
            seen[u] = true; all.push(u);
        }
        ids = all.join(",");
        nk.localcachePut("ol:ids", ids, ONLINE_LIST_S);
    }
    const all = ids === "" ? [] : String(ids).split(",");
    // a slice that differs per caller (and per refresh), so a busy server shows everyone someone
    const pick: string[] = [];
    if (all.length) {
        let h = Math.floor(Date.now() / (ONLINE_LIST_S * 1000));
        for (let i = 0; i < userId.length; i++) h = (h * 31 + userId.charCodeAt(i)) | 0;
        const start = Math.abs(h) % all.length;
        for (let i = 0; i < all.length && pick.length < ONLINE_LIST_MAX + 1; i++) pick.push(all[(start + i) % all.length]);
    }
    const rows = pick.length ? nk.sqlQuery(SEARCH_ROW_SQL + "WHERE p.user_id = ANY($1::uuid[])", [pick]) : [];
    const list = searchRows(nk, rows, userId, null);
    list.sort(function (a, b) { return b.on - a.on || (b.lv - a.lv); });
    if (list.length > ONLINE_LIST_MAX) list.length = ONLINE_LIST_MAX;
    return JSON.stringify({ ok: true, rows: list, online: all.length });
}
