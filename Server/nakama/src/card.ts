// card.ts: the driver card other players see (Docs/MULTIPLAYER.md "Driver card"): the look the player chose (car
// number, helmet, picture, card background), the career numbers the phone keeps, the ranked rank (always the
// server's own, ranked.ts), and an optional custom photo.
//  * Look: checked here (ranges; backgrounds 2..5 need the level that unlocks them).
//  * Career numbers (level, driver rating, safety S1..S6, races, wins, podiums): the phone keeps them for now, so they
//    are range-checked and can never go down or jump more than a race could explain between two saves. The ranked
//    numbers never come from the phone.
//  * Photo: a square JPEG the phone made (128 px, at most 16 KB), kept in the database as base64 text (the JS runtime
//    cannot bind BYTEA) and handed out through
//    mp_card_photo. Three reports from different players hide it at once (the card falls back to the picture);
//    an admin can show it again from the console (f2_card.photo_hidden = 0).

const CARD_TABLE =
    "CREATE TABLE IF NOT EXISTS f2_card (" +
    " user_id UUID PRIMARY KEY REFERENCES users (id) ON DELETE CASCADE," +
    " num INT NOT NULL DEFAULT 1, helmet INT NOT NULL DEFAULT 0, avatar INT NOT NULL DEFAULT 0, bg INT NOT NULL DEFAULT 0," +
    " level INT NOT NULL DEFAULT 1, dr INT NOT NULL DEFAULT 0, sr INT NOT NULL DEFAULT 1," +
    " races INT NOT NULL DEFAULT 0, wins INT NOT NULL DEFAULT 0, podiums INT NOT NULL DEFAULT 0," +
    " photo TEXT, photo_ver INT NOT NULL DEFAULT 0, photo_hidden INT NOT NULL DEFAULT 0," +
    " photo_day DATE, photo_n INT NOT NULL DEFAULT 0," +
    " updated_at TIMESTAMPTZ NOT NULL DEFAULT now())";
const REPORT_TABLE =
    "CREATE TABLE IF NOT EXISTS f2_photo_report (" +
    " target UUID NOT NULL REFERENCES users (id) ON DELETE CASCADE," +
    " reporter UUID NOT NULL REFERENCES users (id) ON DELETE CASCADE," +
    " photo_ver INT NOT NULL, at TIMESTAMPTZ NOT NULL DEFAULT now(), PRIMARY KEY (target, reporter, photo_ver))";

const CARD_AVATARS = 8, CARD_BGS = 6, CARD_HELMETS = 64;
const CARD_BG_LEVEL = [1, 1, 25, 40, 60, 80];     // backgrounds 2..5 unlock at PRO, ELITE, MASTER, LEGEND
const CARD_MAX_LEVEL = 100;
const CARD_DR_MAX = 99999;                       // DriverRating.Max
const CARD_PHOTO_MAX = 16384;                       // bytes of JPEG
const CARD_PHOTO_PX = 128;
const CARD_PHOTOS_A_DAY = 3;
const CARD_REPORTS_HIDE = 3;
const CARD_AVATAR_PHOTO = 255;                      // avatar id: the custom photo

function cardTableInit(nk: nkruntime.Nakama): void {
    nk.sqlExec(CARD_TABLE, []);
    nk.sqlExec(REPORT_TABLE, []);
}

function cardEnsure(nk: nkruntime.Nakama, userId: string): void {
    nk.sqlExec("INSERT INTO f2_card (user_id) VALUES ($1) ON CONFLICT DO NOTHING", [userId]);
}

// the size of a baseline or progressive JPEG from its SOF marker, or null when the bytes are not a JPEG
function jpegSize(b: Uint8Array): { w: number; h: number } | null {
    if (b.length < 4 || b[0] !== 0xFF || b[1] !== 0xD8) return null;
    let i = 2;
    while (i + 9 < b.length) {
        if (b[i] !== 0xFF) return null;
        const m = b[i + 1];
        if (m === 0xD8 || (m >= 0xD0 && m <= 0xD7) || m === 0x01) { i += 2; continue; }
        const len = (b[i + 2] << 8) | b[i + 3];
        if (len < 2) return null;
        if (m >= 0xC0 && m <= 0xCF && m !== 0xC4 && m !== 0xC8 && m !== 0xCC)
            return { h: (b[i + 5] << 8) | b[i + 6], w: (b[i + 7] << 8) | b[i + 8] };
        i += 2 + len;
    }
    return null;
}

function cardIntIn(v: any, lo: number, hi: number): number | null {
    const n = Number(v);
    if (!isFinite(n) || Math.floor(n) !== n || n < lo || n > hi) return null;
    return n;
}

// mp_card_set: {num, helmet, avatar, bg, level, dr, sr, races, wins, podiums} -> {ok} | {ok: false, why: bad|locked|rate}
function rpcCardSet(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitProfile(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const b = roomBody(payload);
    const num = cardIntIn(b.num, 1, 99), helmet = cardIntIn(b.helmet, 0, CARD_HELMETS - 1), bg = cardIntIn(b.bg, 0, CARD_BGS - 1);
    const avatar = b.avatar === CARD_AVATAR_PHOTO ? CARD_AVATAR_PHOTO : cardIntIn(b.avatar, 0, CARD_AVATARS - 1);
    const level = cardIntIn(b.level, 1, CARD_MAX_LEVEL), dr = cardIntIn(b.dr, 0, CARD_DR_MAX), sr = cardIntIn(b.sr, 1, 6);
    const races = cardIntIn(b.races, 0, 1000000), wins = cardIntIn(b.wins, 0, 1000000), podiums = cardIntIn(b.podiums, 0, 1000000);
    if (num === null || helmet === null || bg === null || avatar === null || level === null || dr === null || sr === null ||
        races === null || wins === null || podiums === null || wins > podiums || podiums > races)
        return JSON.stringify({ ok: false, why: "bad" });
    if (level < CARD_BG_LEVEL[bg]) return JSON.stringify({ ok: false, why: "locked" });
    cardEnsure(nk, userId);
    // the career numbers only move forward, and no faster than races explain (a level needs at least one race)
    const old = nk.sqlQuery("SELECT level, races, wins, podiums FROM f2_card WHERE user_id = $1", [userId])[0];
    const dRaces = races - Number(old.races);
    if (races < Number(old.races) || wins < Number(old.wins) || podiums < Number(old.podiums) || level < Number(old.level) ||
        wins - Number(old.wins) > dRaces || podiums - Number(old.podiums) > dRaces || (level - Number(old.level) > 3 * Math.max(dRaces, 0) + 1 && Number(old.races) > 0))
        return JSON.stringify({ ok: false, why: "bad" });
    // the same checks again inside the write (two saves at once can't move a number down)
    const res = nk.sqlExec("UPDATE f2_card SET num = $2, helmet = $3, avatar = $4, bg = $5, level = $6, dr = $7, sr = $8, races = $9, wins = $10, podiums = $11, updated_at = now()" +
        " WHERE user_id = $1 AND races <= $9 AND wins <= $10 AND podiums <= $11 AND level <= $6",
        [userId, num, helmet, avatar, bg, level, dr, sr, races, wins, podiums]);
    return JSON.stringify(res.rowsAffected > 0 ? { ok: true } : { ok: false, why: "bad" });
}

// mp_card: {id: Player ID} -> {ok, id, n, cc, num, helmet, avatar, bg, level, dr, sr, races, wins, podiums, rank: {t, dv, rp,
// placed} | null, badge, photo (version, 0 = none or hidden)} | {ok: false, why: player|rate}
function rpcCard(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitCard(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const id = String(roomBody(payload).id || "").replace(/\D/g, "");
    if (id.length !== 10) return JSON.stringify({ ok: false, why: "player" });
    const rows = nk.sqlQuery("SELECT p.user_id, p.player_code, p.name, p.country, p.placeholder, c.num, c.helmet, c.avatar, c.bg, c.level, c.dr, c.sr, c.races, c.wins, c.podiums," +
        " c.photo_ver, c.photo_hidden, c.photo IS NOT NULL AS has_photo FROM f2_player p LEFT JOIN f2_card c ON c.user_id = p.user_id WHERE p.player_code = $1", [Number(id)]);
    if (!rows.length) return JSON.stringify({ ok: false, why: "player" });
    const r = rows[0];
    const target = String(r.user_id);
    const season = rankSeason(Date.now());
    const rk = nk.sqlQuery("SELECT season, rp, games, badge, best FROM f2_rank WHERE user_id = $1", [target]);
    let rank: any = null, badge = -1;
    if (rk.length) {
        const cur = Number(rk[0].season) === season;
        badge = cur ? Number(rk[0].badge) : (Number(rk[0].best) >= 0 ? Number(rk[0].best) : Number(rk[0].badge));
        if (cur && Number(rk[0].games) >= RANK_PLACEMENT) {
            const rp = Number(rk[0].rp);
            const sh = rankShown(rp, rankPos(nk, season, rp, ""));
            rank = { t: sh.tier, dv: sh.div, rp: rp };
        }
    }
    const mine = target === userId;
    const photo = r.has_photo && (mine || Number(r.photo_hidden) === 0) ? Number(r.photo_ver) : 0;
    const n = (v: any, d: number) => v === null || v === undefined ? d : Number(v);
    return JSON.stringify({
        ok: true, id: id, n: r.name || "", cc: r.country || "", num: n(r.num, 1), helmet: n(r.helmet, 0),
        avatar: photo ? n(r.avatar, 0) : (n(r.avatar, 0) === CARD_AVATAR_PHOTO ? 0 : n(r.avatar, 0)), bg: n(r.bg, 0),
        level: n(r.level, 1), dr: n(r.dr, 0), sr: n(r.sr, 1), races: n(r.races, 0), wins: n(r.wins, 0), podiums: n(r.podiums, 0),
        rank: rank, badge: badge, photo: photo, hidden: mine && Number(r.photo_hidden) === 1 ? 1 : 0,
        fs: mine ? -1 : (function (f: number) { return f === 3 ? -1 : f; })(friendState(nk, userId, target)),
        on: mine ? 1 : r.placeholder ? 0 : playerOnline(nk, target),
        closed: r.placeholder ? 1 : 0                    // a placeholder driver (placeholder.ts): no friend requests or invites
    });
}

// mp_card_photo_set: {jpg: base64 | ""} -> {ok, photo (version)} | {ok: false, why: size|format|day|rate}. "" removes it.
function rpcCardPhotoSet(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitProfile(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const b = roomBody(payload);
    const s = typeof b.jpg === "string" ? b.jpg : null;
    if (s === null) return JSON.stringify({ ok: false, why: "format" });
    cardEnsure(nk, userId);
    if (s === "") {
        nk.sqlExec("UPDATE f2_card SET photo = NULL, photo_hidden = 0, avatar = CASE WHEN avatar = $2 THEN 0 ELSE avatar END WHERE user_id = $1", [userId, CARD_AVATAR_PHOTO]);
        return JSON.stringify({ ok: true, photo: 0 });
    }
    if (s.length > Math.ceil(CARD_PHOTO_MAX / 3) * 4 + 4 || !/^[A-Za-z0-9+/]+=*$/.test(s)) return JSON.stringify({ ok: false, why: "size" });
    let bytes: Uint8Array;
    try { bytes = new Uint8Array(nk.base64Decode(s)); } catch (e) { return JSON.stringify({ ok: false, why: "format" }); }
    if (bytes.length > CARD_PHOTO_MAX) return JSON.stringify({ ok: false, why: "size" });
    const sz = jpegSize(bytes);
    if (!sz || sz.w !== CARD_PHOTO_PX || sz.h !== CARD_PHOTO_PX) return JSON.stringify({ ok: false, why: "format" });
    // one statement counts the day and saves (two uploads at once can't both slip under the limit). A new photo starts
    // unreported and shown; a hidden one stays hidden until an admin looks (no way around a hide).
    const rows = nk.sqlQuery("UPDATE f2_card SET photo = $2, photo_ver = photo_ver + 1, avatar = $4," +
        " photo_n = CASE WHEN photo_day = CURRENT_DATE THEN photo_n + 1 ELSE 1 END, photo_day = CURRENT_DATE," +
        " photo_hidden = CASE WHEN photo_hidden = 2 THEN 2 ELSE 0 END" +
        " WHERE user_id = $1 AND (photo_day IS DISTINCT FROM CURRENT_DATE OR photo_n < $3) RETURNING photo_ver",
        [userId, s, CARD_PHOTOS_A_DAY, CARD_AVATAR_PHOTO]);
    if (!rows.length) return JSON.stringify({ ok: false, why: "day" });
    return JSON.stringify({ ok: true, photo: Number(rows[0].photo_ver) });
}

// mp_card_photo: {id: Player ID} -> {ok, photo (version), jpg (base64)} | {ok: false, why: none|player|rate}
function rpcCardPhoto(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitCard(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const id = String(roomBody(payload).id || "").replace(/\D/g, "");
    if (id.length !== 10) return JSON.stringify({ ok: false, why: "player" });
    const rows = nk.sqlQuery("SELECT c.user_id, c.photo, c.photo_ver, c.photo_hidden FROM f2_card c JOIN f2_player p ON p.user_id = c.user_id WHERE p.player_code = $1", [Number(id)]);
    if (!rows.length || !rows[0].photo) return JSON.stringify({ ok: false, why: "none" });
    if (Number(rows[0].photo_hidden) !== 0 && String(rows[0].user_id) !== userId) return JSON.stringify({ ok: false, why: "none" });
    return JSON.stringify({ ok: true, photo: Number(rows[0].photo_ver), jpg: String(rows[0].photo) });
}

// mp_card_report: {id: Player ID} -> {ok, hidden}. One report per player per photo; CARD_REPORTS_HIDE from different
// players hide it (photo_hidden 1; an admin sets 2 to keep it hidden for good, 0 to show it again).
function rpcCardReport(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitReport(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const id = String(roomBody(payload).id || "").replace(/\D/g, "");
    if (id.length !== 10) return JSON.stringify({ ok: false, why: "player" });
    const rows = nk.sqlQuery("SELECT c.user_id, c.photo_ver, c.photo_hidden FROM f2_card c JOIN f2_player p ON p.user_id = c.user_id WHERE p.player_code = $1 AND c.photo IS NOT NULL", [Number(id)]);
    if (!rows.length) return JSON.stringify({ ok: false, why: "none" });
    const target = String(rows[0].user_id), ver = Number(rows[0].photo_ver);
    if (target === userId) return JSON.stringify({ ok: false, why: "self" });
    nk.sqlExec("INSERT INTO f2_photo_report (target, reporter, photo_ver) VALUES ($1, $2, $3) ON CONFLICT DO NOTHING", [target, userId, ver]);
    const n = Number(nk.sqlQuery("SELECT count(*) AS n FROM f2_photo_report WHERE target = $1 AND photo_ver = $2", [target, ver])[0].n);
    let hidden = Number(rows[0].photo_hidden) !== 0;
    if (!hidden && n >= CARD_REPORTS_HIDE) {
        nk.sqlExec("UPDATE f2_card SET photo_hidden = 1 WHERE user_id = $1 AND photo_ver = $2 AND photo_hidden = 0", [target, ver]);
        hidden = true;
        logger.warn("photo of player %s hidden after %d reports", id, n);
    }
    return JSON.stringify({ ok: true, hidden: hidden });
}
