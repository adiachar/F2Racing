// player.ts: the f2_player table (Player ID, unique name, country) and the RPCs the game calls for it.
// Docs/MULTIPLAYER.md has the RPC list. Every RPC answers JSON; a refusal is an answer with ok = false and a reason
// ("why"), not an error, so the game can show it next to the name field.

const PLAYER_TABLE =
    "CREATE TABLE IF NOT EXISTS f2_player (" +
    " user_id UUID PRIMARY KEY REFERENCES users (id) ON DELETE CASCADE," +   // the account goes, its name goes
    " player_code BIGINT NOT NULL UNIQUE CHECK (player_code BETWEEN 1000000000 AND 9999999999)," +
    " name TEXT," +                                                          // as typed (shown)
    " name_key TEXT UNIQUE," +                                               // rules.ts nameKey: unique, NULL until named
    " name_changes INT NOT NULL DEFAULT 0," +                                // changes after the first name
    " name_changed_at TIMESTAMPTZ," +
    " country TEXT," +
    " created_at TIMESTAMPTZ NOT NULL DEFAULT now())";

const NAME_WAIT_DAYS = 30;           // after the one free change, a name can change once in this many days
const DAY_S = 86400;

interface PlayerRow { code: string; name: string; changes: number; changedS: number; country: string; }

function playerTableInit(nk: nkruntime.Nakama): void {
    nk.sqlExec(PLAYER_TABLE, []);
}

function rowOf(r: any): PlayerRow {
    return {
        code: String(r.player_code), name: r.name || "", changes: Number(r.name_changes) || 0,
        changedS: Number(r.changed_s) || 0, country: r.country || ""
    };
}

function playerRead(nk: nkruntime.Nakama, userId: string): PlayerRow | null {
    const rows = nk.sqlQuery("SELECT player_code, name, name_changes, country," +
        " COALESCE(FLOOR(EXTRACT(EPOCH FROM name_changed_at))::BIGINT, 0) AS changed_s FROM f2_player WHERE user_id = $1", [userId]);
    return rows.length ? rowOf(rows[0]) : null;
}

// a random 10-digit Player ID (not counted up, so it says nothing about how many players there are)
function randomPlayerCode(): number {
    return 1000000000 + Math.floor(Math.random() * 9000000000);
}

// the player's row, made on first use with a fresh Player ID. The account's Nakama username becomes "p<Player ID>",
// so it is unique and never a word a player chose (names live in f2_player; the shown name is the display name).
function playerEnsure(nk: nkruntime.Nakama, logger: nkruntime.Logger, userId: string): PlayerRow {
    const have = playerRead(nk, userId);
    if (have) return have;
    for (let attempt = 0; attempt < 8; attempt++) {
        const code = randomPlayerCode();
        const res = nk.sqlExec("INSERT INTO f2_player (user_id, player_code) VALUES ($1, $2) ON CONFLICT DO NOTHING", [userId, code]);
        if (res.rowsAffected > 0) {
            try { nk.accountUpdateId(userId, "p" + code, null, null, null, null, null, null); }
            catch (e) { logger.warn("username p%s not set for %s: %s", String(code), userId, String(e)); }
            return { code: String(code), name: "", changes: 0, changedS: 0, country: "" };
        }
        const now = playerRead(nk, userId);       // made by a call running at the same time
        if (now) return now;                       // else the code was taken: try another
    }
    throw { message: "no free Player ID", code: nkruntime.Codes.INTERNAL } as nkruntime.Error;
}

// days until this player may change his name again (0 = now; a first name and the first change are free)
function nameWaitDays(p: PlayerRow, nowS: number): number {
    if (!p.name || p.changes === 0) return 0;
    const left = p.changedS + NAME_WAIT_DAYS * DAY_S - nowS;
    return left > 0 ? Math.ceil(left / DAY_S) : 0;
}

function nameTaken(nk: nkruntime.Nakama, key: string, userId: string): boolean {
    const rows = nk.sqlQuery("SELECT user_id FROM f2_player WHERE name_key = $1", [key]);
    return rows.length > 0 && String(rows[0].user_id) !== userId;
}

// up to 3 free names close to "typed"
function nameFreeIdeas(nk: nkruntime.Nakama, typed: string): string[] {
    const ideas = nameIdeas(typed, Math.random);
    if (!ideas.length) return [];
    const keys: string[] = [], marks: string[] = [];
    for (let i = 0; i < ideas.length; i++) { keys.push(nameKey(ideas[i])); marks.push("$" + (i + 1)); }
    const rows = nk.sqlQuery("SELECT name_key FROM f2_player WHERE name_key IN (" + marks.join(",") + ")", keys);
    const used: { [k: string]: boolean } = {};
    for (let i = 0; i < rows.length; i++) used[String(rows[i].name_key)] = true;
    const out: string[] = [];
    for (let i = 0; i < ideas.length && out.length < 3; i++) if (!used[keys[i]]) out.push(ideas[i]);
    return out;
}

function readName(payload: string): string {
    let body: any = null;
    try { body = JSON.parse(payload || "{}"); } catch (e) { body = null; }
    if (!body || typeof body.name !== "string") throw { message: "name missing", code: nkruntime.Codes.INVALID_ARGUMENT } as nkruntime.Error;
    return body.name.replace(/^\s+|\s+$/g, "");
}

function needUser(ctx: nkruntime.Context): string {
    if (!ctx.userId) throw { message: "sign in first", code: nkruntime.Codes.UNAUTHENTICATED } as nkruntime.Error;
    return ctx.userId;
}

// mp_profile: {} -> {playerId, name, country, team, google, nameDays}
function rpcProfile(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitProfile(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const p = playerEnsure(nk, logger, userId);
    const acc = nk.accountGetId(userId);
    return JSON.stringify({
        ok: true, playerId: p.code, name: p.name, country: p.country, team: teamOf(nk, userId),
        google: !!(acc.user && acc.user.googleId), nameDays: nameWaitDays(p, Math.floor(Date.now() / 1000))
    });
}

// mp_name_check: {name} -> {ok, why, ideas}. why: "" free, "yours" (already this player's), "taken", "rate", or a
// rules.ts reason (short, long, start, chars, double, end, rude, reserved)
function rpcNameCheck(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    const name = readName(payload);
    if (limitNameCheck(nk, userId)) return JSON.stringify({ ok: false, why: "rate", ideas: [] });
    const problem = nameProblem(name);
    if (problem) return JSON.stringify({ ok: false, why: problem, ideas: problem === "long" || problem === "short" ? [] : nameFreeIdeas(nk, name) });
    const key = nameKey(name);
    const rows = nk.sqlQuery("SELECT user_id FROM f2_player WHERE name_key = $1", [key]);
    if (rows.length && String(rows[0].user_id) === userId) return JSON.stringify({ ok: true, why: "yours", ideas: [] });
    if (rows.length) return JSON.stringify({ ok: false, why: "taken", ideas: nameFreeIdeas(nk, name) });
    return JSON.stringify({ ok: true, why: "", ideas: [] });
}

// mp_name_claim: {name} -> {ok, why, name, nameDays, ideas}. The database's unique key is the final judge: of two
// players claiming the same name at the same moment, exactly one gets it.
function rpcNameClaim(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    const name = readName(payload);
    if (limitNameClaim(nk, userId)) return JSON.stringify({ ok: false, why: "rate", ideas: [] });
    const problem = nameProblem(name);
    if (problem) return JSON.stringify({ ok: false, why: problem, ideas: nameFreeIdeas(nk, name) });
    const p = playerEnsure(nk, logger, userId);
    const key = nameKey(name);
    const nowS = Math.floor(Date.now() / 1000);
    const sameKey = !!p.name && nameKey(p.name) === key;          // only capitals or _ . changed: free at any time
    if (!sameKey) {
        const wait = nameWaitDays(p, nowS);
        if (wait > 0) return JSON.stringify({ ok: false, why: "wait", nameDays: wait, ideas: [] });
        if (nameTaken(nk, key, userId)) return JSON.stringify({ ok: false, why: "taken", ideas: nameFreeIdeas(nk, name) });
    }
    const counts = p.name && !sameKey ? 1 : 0;
    try {
        nk.sqlExec("UPDATE f2_player SET name = $2, name_key = $3, name_changes = name_changes + $4," +
            " name_changed_at = CASE WHEN $4 = 1 THEN now() ELSE name_changed_at END WHERE user_id = $1",
            [userId, name, key, counts]);
    } catch (e) {
        // the unique key refused it: someone took the name between the check and now
        if (String(e).indexOf("23505") >= 0 || String(e).indexOf("duplicate") >= 0)
            return JSON.stringify({ ok: false, why: "taken", ideas: nameFreeIdeas(nk, name) });
        throw e;
    }
    try { nk.accountUpdateId(userId, null, name, null, null, null, null, null); }
    catch (e) { logger.warn("display name not set for %s: %s", userId, String(e)); }
    const after = playerRead(nk, userId) || p;
    return JSON.stringify({ ok: true, why: "", name: name, nameDays: nameWaitDays(after, nowS), ideas: [] });
}

// mp_set_country: {country: "IN"} -> {ok}. Two capital letters (ISO 3166-1 alpha-2), or "" for none.
function rpcSetCountry(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitProfile(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    let body: any = null;
    try { body = JSON.parse(payload || "{}"); } catch (e) { body = null; }
    const c = body && typeof body.country === "string" ? body.country : null;
    if (c === null || !/^([A-Z]{2})?$/.test(c)) return JSON.stringify({ ok: false, why: "country" });
    playerEnsure(nk, logger, userId);
    nk.sqlExec("UPDATE f2_player SET country = $2 WHERE user_id = $1", [userId, c]);
    return JSON.stringify({ ok: true });
}
