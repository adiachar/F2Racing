// team.ts: the player's own team name (the game's My Team page; Adi, Dec 23): unique among all players, never one of the
// game's 11 teams, a real racing team's or a rude one. Rules like the racer names' (rules.ts), with spaces allowed.
//  * Real team names are NOT in this public repo: the list is TEAM_BLOCKED in the server's own .env (setup.sh keeps it),
//    names split by commas. "abc" is refused anywhere in a name, "=abc" only as a whole word (short names that sit inside
//    innocent words). Look-alikes fold as in nameKey, so "A8c" and "a b c" are caught too.
//  * A team name can change at any time (the calls are limited); the old one is free again at once.

const TEAM_TABLE =
    "CREATE TABLE IF NOT EXISTS f2_team (" +
    " user_id UUID PRIMARY KEY REFERENCES users (id) ON DELETE CASCADE," +   // the account goes, its team name goes
    " name TEXT NOT NULL," +                                                  // as typed (shown)
    " team_key TEXT NOT NULL UNIQUE," +                                       // teamKey
    " changed_at TIMESTAMPTZ NOT NULL DEFAULT now())";

const TEAM_MIN = 3, TEAM_MAX = 14;
// the game's 11 teams (Livery.cs Teams)
const GAME_TEAMS = ["tavrin", "kovari", "ostrel", "brevane", "maldris", "ixion", "lorken", "eskar", "sandrel", "verrick", "auriel"];

let teamBlocked: string[] | null = null;     // TEAM_BLOCKED, split (each script VM reads it once)

function teamTableInit(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama): void {
    nk.sqlExec(TEAM_TABLE, []);
    if (!teamBlockedList(ctx).length) logger.warn("TEAM_BLOCKED is empty: real team names are not refused");
}

function teamBlockedParse(s: string): string[] {
    const out: string[] = [], raw = s.split(",");
    for (let i = 0; i < raw.length; i++) { const w = raw[i].replace(/^\s+|\s+$/g, ""); if (teamPlain(w).length > 1) out.push(w); }
    return out;
}
function teamBlockedList(ctx: nkruntime.Context): string[] {
    if (teamBlocked === null) teamBlocked = teamBlockedParse(ctx.env["TEAM_BLOCKED"] || "");
    return teamBlocked;
}

// "" when the shape is right, else short, long, start, chars or double (PlayerTeam.Shape in the game is the same)
function teamShape(name: string): string {
    if (name.length < TEAM_MIN) return "short";
    if (name.length > TEAM_MAX) return "long";
    if (!/^[A-Za-z]/.test(name)) return "start";
    if (!/^[A-Za-z0-9 ]+$/.test(name)) return "chars";
    if (/  /.test(name) || / $/.test(name)) return "double";
    return "";
}

function teamPlain(s: string): string { return s.replace(/[^A-Za-z0-9]/g, ""); }
function teamKey(name: string): string { return nameKey(teamPlain(name)); }

// every way the text can be read: look-alikes folded, digits as letters, repeated letters once
function teamForms(s: string): string[] {
    const forms = nameWords(teamPlain(s)), out = [teamKey(s)];
    for (let i = 0; i < forms.length; i++) out.push(nameKey(forms[i]));
    return out;
}
function teamHas(name: string, word: string, whole: boolean): boolean {
    const a = teamForms(name), b = teamForms(word);
    for (let i = 0; i < a.length; i++)
        for (let j = 0; j < b.length; j++) if (whole ? a[i] === b[j] : a[i].indexOf(b[j]) >= 0) return true;
    return false;
}

// "" when the name may be used (before checking whether someone has it), else a teamShape reason, rude, game (one of the
// game's teams), real (a real racing team) or reserved (staff-like words)
function teamProblem(name: string, blocked: string[]): string {
    const s = teamShape(name);
    if (s) return s;
    const words = name.split(" "), all = words.concat([name]);
    for (let i = 0; i < all.length; i++) if (nameIsRude(teamPlain(all[i]))) return "rude";
    for (let i = 0; i < GAME_TEAMS.length; i++)
        for (let k = 0; k < all.length; k++) if (teamHas(all[k], GAME_TEAMS[i], true)) return "game";
    for (let i = 0; i < blocked.length; i++) {
        const whole = blocked[i].charAt(0) === "=";
        if (!whole) { if (teamHas(name, blocked[i], false)) return "real"; continue; }
        for (let k = 0; k < all.length; k++) if (teamHas(all[k], blocked[i], true)) return "real";
    }
    if (nameIsReserved(teamPlain(name))) return "reserved";
    return "";
}

function teamOf(nk: nkruntime.Nakama, userId: string): string {
    const rows = nk.sqlQuery("SELECT name FROM f2_team WHERE user_id = $1", [userId]);
    return rows.length ? String(rows[0].name) : "";
}

// mp_team_claim: {name} -> {ok, why, name}. "" gives the name back. The database's unique key is the final judge.
function rpcTeamClaim(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    const name = readName(payload);
    if (limitTeam(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    if (name === "") {
        nk.sqlExec("DELETE FROM f2_team WHERE user_id = $1", [userId]);
        return JSON.stringify({ ok: true, why: "", name: "" });
    }
    const problem = teamProblem(name, teamBlockedList(ctx));
    if (problem) return JSON.stringify({ ok: false, why: problem });
    const key = teamKey(name);
    const rows = nk.sqlQuery("SELECT user_id FROM f2_team WHERE team_key = $1", [key]);
    if (rows.length && String(rows[0].user_id) !== userId) return JSON.stringify({ ok: false, why: "taken" });
    try {
        nk.sqlExec("INSERT INTO f2_team (user_id, name, team_key) VALUES ($1, $2, $3)" +
            " ON CONFLICT (user_id) DO UPDATE SET name = $2, team_key = $3, changed_at = now()", [userId, name, key]);
    } catch (e) {
        // someone took it between the check and now
        if (String(e).indexOf("23505") >= 0 || String(e).indexOf("duplicate") >= 0) return JSON.stringify({ ok: false, why: "taken" });
        throw e;
    }
    return JSON.stringify({ ok: true, why: "", name: name });
}
