// friends.ts: friends (Docs/MULTIPLAYER.md "Friends"), on Nakama's own friend graph (the user_edge table: one indexed
// row per direction, so a list costs the same with 10 players or 10 million). The game calls only these RPCs; Nakama's
// own friend calls are refused (hooks.ts) so every limit here holds.
//  * mp_friend_add {id}: a request; if that player already asked you, you are friends at once (that is "accept")
//  * mp_friend_remove {id}: decline a request, take one back, or stop being friends
//  * mp_friends {}: {rows: search rows (search.ts) + fs}, requests to you first, then friends online, then the rest
// fs (friend state, also on search rows and mp_card): -1 none, 0 friends, 1 you asked, 2 they asked you.

const FRIENDS_MAX = 300;          // friends and open requests you sent
const FRIEND_ASKS_MAX = 100;      // requests waiting for one player (more are refused: no flooding one player)
const FS_NONE = -1, FS_FRIENDS = 0, FS_SENT = 1, FS_GOT = 2, FS_BLOCKED = 3;

// the friend state of each of these users for one player (one indexed query)
function friendStates(nk: nkruntime.Nakama, userId: string, ids: string[]): { [id: string]: number } {
    const out: { [id: string]: number } = {};
    if (!ids.length) return out;
    const rows = nk.sqlQuery("SELECT destination_id, state FROM user_edge WHERE source_id = $1 AND destination_id = ANY($2::uuid[])", [userId, ids]);
    for (let i = 0; i < rows.length; i++) out[String(rows[i].destination_id)] = Number(rows[i].state);
    return out;
}
function friendState(nk: nkruntime.Nakama, userId: string, other: string): number {
    const s = friendStates(nk, userId, [other])[other];
    return s === undefined ? FS_NONE : s;
}
function edgeCount(nk: nkruntime.Nakama, userId: string, states: number[]): number {
    return Number(nk.sqlQuery("SELECT count(*) AS n FROM user_edge WHERE source_id = $1 AND state = ANY($2::int[])", [userId, states])[0].n);
}
function friendTarget(nk: nkruntime.Nakama, payload: string): string | null {
    const id = String(roomBody(payload).id || "").replace(/\D/g, "");
    if (id.length !== 10) return null;
    const rows = nk.sqlQuery("SELECT user_id, placeholder FROM f2_player WHERE player_code = $1 AND name IS NOT NULL", [Number(id)]);
    if (!rows.length) return null;
    return rows[0].placeholder ? "closed" : String(rows[0].user_id);
}

// mp_friend_add: {id} -> {ok, fs} | {ok: false, why: player|self|full|theirs|closed|rate}
function rpcFriendAdd(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitFriend(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const target = friendTarget(nk, payload);
    if (!target) return JSON.stringify({ ok: false, why: "player" });
    if (target === "closed") return JSON.stringify({ ok: false, why: "closed" });       // a placeholder driver
    if (target === userId) return JSON.stringify({ ok: false, why: "self" });
    const st = friendState(nk, userId, target);
    if (st === FS_FRIENDS || st === FS_SENT) return JSON.stringify({ ok: true, fs: st });
    // a player who blocked you (state 3 on their side) looks like a request that was never answered
    if (friendState(nk, target, userId) === FS_BLOCKED) return JSON.stringify({ ok: true, fs: FS_SENT });
    if (edgeCount(nk, userId, [FS_FRIENDS, FS_SENT]) >= FRIENDS_MAX) return JSON.stringify({ ok: false, why: "full" });
    if (st !== FS_GOT) {
        if (edgeCount(nk, target, [FS_GOT]) >= FRIEND_ASKS_MAX) return JSON.stringify({ ok: false, why: "theirs" });
    } else if (edgeCount(nk, target, [FS_FRIENDS, FS_SENT]) >= FRIENDS_MAX) return JSON.stringify({ ok: false, why: "theirs" });
    nk.friendsAdd(userId, ctx.username || "", [target], [], {});
    // two players asking each other at the same moment: one request lands as "they asked you"; asking is accepting
    let now = friendState(nk, userId, target);
    if (now === FS_GOT) { nk.friendsAdd(userId, ctx.username || "", [target], [], {}); now = friendState(nk, userId, target); }
    return JSON.stringify({ ok: true, fs: now });
}

// mp_friend_remove: {id} -> {ok, fs: -1}
function rpcFriendRemove(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitFriend(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const target = friendTarget(nk, payload);
    if (!target || target === "closed") return JSON.stringify({ ok: false, why: "player" });
    const st = friendState(nk, userId, target);
    if (st === FS_FRIENDS || st === FS_SENT || st === FS_GOT) nk.friendsDelete(userId, ctx.username || "", [target], []);
    return JSON.stringify({ ok: true, fs: FS_NONE });
}

// mp_friends: {} -> {ok, rows, asks (requests to you), online (friends online)}
function rpcFriends(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitSearch(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    // newest first; at most FRIENDS_MAX friends and sent, FRIEND_ASKS_MAX received, so this is bounded
    const edges = nk.sqlQuery("SELECT destination_id, state FROM user_edge WHERE source_id = $1 AND state < 3 ORDER BY update_time DESC LIMIT $2",
        [userId, FRIENDS_MAX + FRIEND_ASKS_MAX]);
    const ids: string[] = [], st: { [id: string]: number } = {};
    for (let i = 0; i < edges.length; i++) { const d = String(edges[i].destination_id); ids.push(d); st[d] = Number(edges[i].state); }
    const rows = ids.length ? nk.sqlQuery(SEARCH_ROW_SQL + "WHERE p.user_id = ANY($1::uuid[])", [ids]) : [];
    const list = searchRows(nk, rows, userId, st);
    function order(r: any): number { return r.fs === FS_GOT ? 0 : r.fs === FS_FRIENDS ? (r.on > 0 ? 1 : 2) : 3; }
    list.sort(function (a, b) { return order(a) - order(b) || (a.n < b.n ? -1 : a.n > b.n ? 1 : 0); });
    let asks = 0, online = 0;
    for (let i = 0; i < list.length; i++) { if (list[i].fs === FS_GOT) asks++; if (list[i].fs === FS_FRIENDS && list[i].on > 0) online++; }
    return JSON.stringify({ ok: true, rows: list, asks: asks, online: online });
}

// Nakama's own friend calls: the game uses the RPCs above
function denyFriends(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, req: any): any { return deny("this friends call"); }
