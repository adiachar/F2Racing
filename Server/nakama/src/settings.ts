// settings.ts: the player's game settings kept on their account (Adi, Dec 17: "when I log in through Google, you should
// also store my settings"), so they come back on a new phone. The phone decides which settings travel (Online/MpUnity.cs
// MpSettingsSync: controls, assists, camera, HUD, sound) and sends them as one flat object; the server only checks the
// shape and size and keeps the newest copy with its save time.
//   mp_settings_set {v: {key: number|string, ...}} -> {ok, t} | {ok: false, why: bad|rate}
//   mp_settings     {}                              -> {ok, t, v} (t 0 and v {} when nothing is saved yet)

const SETTINGS_TABLE =
    "CREATE TABLE IF NOT EXISTS f2_settings (" +
    " user_id UUID PRIMARY KEY REFERENCES users (id) ON DELETE CASCADE," +
    " data TEXT NOT NULL, t BIGINT NOT NULL)";
const SETTINGS_MAX_KEYS = 150;
const SETTINGS_MAX_BYTES = 6000;
const SETTINGS_KEY = /^[A-Za-z0-9_.]{1,32}$/;

function settingsTableInit(nk: nkruntime.Nakama): void {
    nk.sqlExec(SETTINGS_TABLE, []);
}

// the object as sent, or null when it is not a small flat object of numbers and short strings
function settingsClean(v: any): { [k: string]: number | string } | null {
    if (!v || typeof v !== "object" || Array.isArray(v)) return null;
    const out: { [k: string]: number | string } = {};
    let n = 0;
    for (const k in v) {
        if (!SETTINGS_KEY.test(k) || ++n > SETTINGS_MAX_KEYS) return null;
        const x = v[k];
        if (typeof x === "number") { if (!isFinite(x)) return null; out[k] = x; }
        else if (typeof x === "string") { if (x.length > 64) return null; out[k] = x; }
        else return null;
    }
    return out;
}

function rpcSettingsSet(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitSettings(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const v = settingsClean(roomBody(payload).v);
    if (!v) return JSON.stringify({ ok: false, why: "bad" });
    const data = JSON.stringify(v);
    if (data.length > SETTINGS_MAX_BYTES) return JSON.stringify({ ok: false, why: "bad" });
    const t = Date.now();
    nk.sqlExec("INSERT INTO f2_settings (user_id, data, t) VALUES ($1, $2, $3)" +
        " ON CONFLICT (user_id) DO UPDATE SET data = EXCLUDED.data, t = EXCLUDED.t", [userId, data, t]);
    return JSON.stringify({ ok: true, t: t });
}

function rpcSettings(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitSettings(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const rows = nk.sqlQuery("SELECT data, t FROM f2_settings WHERE user_id = $1", [userId]);
    if (!rows.length) return JSON.stringify({ ok: true, t: 0, v: {} });
    let v: any = {};
    try { v = JSON.parse(String(rows[0].data)); } catch (e) { v = {}; }
    return JSON.stringify({ ok: true, t: Number(rows[0].t), v: v });
}
