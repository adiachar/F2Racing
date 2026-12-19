// rooms.ts: online rooms (Docs/MULTIPLAYER.md, "Rooms"). Each room is a Nakama authoritative match ("f2_room") that
// keeps the seats, ready and ghost flags, the host, the chat and the race phase. Phones only ask; the room decides.
// The room list, quick join, codes, invites and the live counts are RPCs (bottom of this file).
//
// Messages are JSON text. Phone -> room op codes are 1..9, room -> phone 100..108 (MpRoomsNet.cs mirrors them).

const ROOM_MODULE = "f2_room";
const ROOM_TICK = 10;                 // ticks a second: the race stream goes out once a tick (room times are in seconds)
const ROOM_MIN = 2, ROOM_MAX = 20;
const ROOM_EMPTY_END_S = 30;          // an empty room closes after this
const ROOM_AWAY_KEEP_S = 20;          // a dropped connection keeps its seat (and ready, ghost, grid) this long
const ROOM_HOST_WAIT_S = 10;          // a new room waits this long for its host before another seat takes over
const ROOM_KICK_BAN_S = 600;          // a removed player can't come back for 10 minutes
const ROOM_RESULTS_S = 90;            // results stay up this long, then the room goes back to the lobby
const ROOM_LIFE_S = 6 * 3600;         // a room ends after 6 hours however busy (a new one is one tap away)
const ROOM_CHAT_KEEP = 30;            // lines a newcomer gets
// rooms of builds from Dec 18 on (proto >= 1) and ranked: the lights wait until every racer's phone has the track
// loaded (op 10), at most ROOM_LOAD_WAIT_MS (a stuck phone can't hold the others), then come ROOM_LIGHTS_LEAD_MS
// later (op 109 {at}: the new lights time). Adi, Dec 18: "the race should not start until every driver comes to the track"
// the game version a phone sends (MpRoomsNet.Version: its racing code version and a fingerprint of its circuits)
const ROOM_PROTO_MAX = 2000000000;
const ROOM_LOAD_WAIT_MS = 30000, ROOM_LIGHTS_LEAD_MS = 10000;
const ROOM_GO_DELAY_MS = 12000;       // from "start" to the lights: every phone loads the track and sees the five lights
const ROOM_LAPS = [3, 5, 10, 15];
const ROOM_SIZES = [8, 12, 16, 20];
const ROOM_MSG_MAX = 512;             // bytes in one message from a phone
const ROOM_WATCH_MAX = 30;            // viewers in one room (they have no seat)
const CAR_BYTES = 20;                 // one car in the race stream (MpRace.cs mirrors the layout)
const CAR_MAX_SPEED = 120;            // m/s: a faster car in the stream is dropped (and counted)
const CAR_MAX_JUMP = 30;              // m between two packets of one car, plus CAR_MAX_SPEED for every second since the last (resets send flag 8)
const CAR_REANCHOR = 10;              // jumps dropped in a row before the room takes the car where it is (Dec 18: one dropped jump froze the car for good)
const CODE_LETTERS = "ABCDEFGHJKLMNPQRSTUVWXYZ";   // no I or O (they look like 1 and 0)
const ONLINE_STREAM: nkruntime.Stream = { mode: 120, label: "f2_online" };

// phone -> room
const OP_READY = 1, OP_GHOST = 2, OP_CHAT = 3, OP_KICK = 4, OP_START = 5, OP_FINISH = 6, OP_AGAIN = 7, OP_PING = 8, OP_CAR = 9, OP_LOADED = 10;
// room -> phone
const OP_STATE = 100, OP_LINE = 101, OP_HISTORY = 102, OP_NOTE = 103, OP_GO = 104, OP_CARS = 105, OP_PONG = 108, OP_RETIME = 109;

const PHASE_LOBBY = 0, PHASE_RACING = 1, PHASE_RESULTS = 2;

interface RoomSeat {
    p: nkruntime.Presence;          // the connection now
    pid: string; name: string; cc: string;
    ready: boolean; ghost: boolean; grid: number; ping: number;
    away: number;                   // tick the connection dropped, 0 = here
    chatMs: number; chatN: number; chatT: number;   // chat limit: last line, lines in this 10 s window, its start
    pingMs: number;                 // last ping message (2 a second at most)
    racing: boolean;                // on the grid of the race now running
    loaded: boolean;                // racing: this phone has the track loaded (op 10)
    finishMs: number;               // race time the phone reported, 0 = none yet, -1 = did not finish
    car: Uint8Array | null;         // the newest car packet of this race (CAR_BYTES), fresh: not sent on yet
    carFresh: boolean; carX: number; carY: number; carBad: number;
    carMs: number; carMiss: number; // when the last car packet was taken; jumps dropped since
    carProg: number;                // laps done (+ fraction) in this car's newest packet: a ranked finish needs the full distance
    watch: boolean;                 // a viewer: no seat on the grid (in RoomState.watch, never in seats)
    rp: number;                     // ranked rooms: the driver's RP when joining (matchmaking's room average)
}
interface RoomLine { id: string; n: string; t: string; s: number; }
interface RoomResult { id: string; n: string; cc: string; pos: number; ms: number; xp: number; rk?: any; }
interface RoomState {
    name: string; track: number; tn: string; laps: number; car: number; max: number;
    priv: boolean; ghost: boolean; code: string; region: string;
    proto: number;                  // the game version of the phone that made it (MpRoomsNet.Version; 0: a build from before Dec 18)
    host: string;                   // the host's user ID
    seats: { [userId: string]: RoomSeat };
    watch: { [userId: string]: RoomSeat };    // viewers
    pending: { [userId: string]: { pid: string; name: string; cc: string; tick: number; w: boolean; rp: number } };
    kicked: { [userId: string]: number };     // until this tick
    invited: { [userId: string]: number };    // until this tick
    phase: number; phaseTick: number;
    chat: RoomLine[];
    loadBy: number;                 // racing: wait for loaded phones until this time (0 = not waiting)
    seed: number; goAt: number; raceEnd: number; gone: RoomResult[];   // racers who left during the race
    grid: string[]; ghosts: string[];         // the race now running: racer IDs in grid order, the ghosts among them
    results: RoomResult[];
    emptyTick: number; born: number;
    dirty: boolean; labelDirty: boolean;
    // ranked (ranked.ts): no host, no ready; the race starts by itself RANKED_COUNTDOWN_MS after the room has
    // "min" drivers (startAt, unix ms; 0 = not counting down). uidOf: Player ID -> user ID of the race's drivers.
    ranked: boolean; min: number; minLap: number; startAt: number; uidOf: { [pid: string]: string };
}

function roomInt(v: any, lo: number, hi: number, dflt: number): number {
    const n = Math.floor(Number(v));
    return isNaN(n) ? dflt : n < lo ? lo : n > hi ? hi : n;
}
function roomBool(v: any): boolean { return v === true || v === "true" || v === 1 || v === "1"; }

function roomLabel(s: RoomState): string {
    if (s.ranked) {
        let n = 0, sum = 0;
        for (const k in s.seats) { n++; sum += s.seats[k].rp; }
        return JSON.stringify({ f2: 1, rk: 1, priv: 1, open: s.phase === PHASE_LOBBY && n < s.max ? 1 : 0, rp: n ? Math.round(sum / n) : 0, n: n, max: s.max, racing: s.phase === PHASE_RACING ? 1 : 0, pv: s.proto });
    }
    let hostName = "", hostCc = "";
    const h = s.seats[s.host];
    if (h) { hostName = h.name; hostCc = h.cc; }
    let n = 0;
    for (const k in s.seats) n++;
    return JSON.stringify({
        f2: 1, name: s.name, host: hostName, hcc: hostCc, track: s.track, tn: s.tn, laps: s.laps, car: s.car,
        n: n, w: roomWatchCount(s), max: s.max, ghost: s.ghost ? 1 : 0, racing: s.phase === PHASE_RACING ? 1 : 0, priv: s.priv ? 1 : 0, pv: s.proto
    });
}

function roomCount(s: RoomState): number { let n = 0; for (const k in s.seats) n++; return n; }
function roomWatchCount(s: RoomState): number { let n = 0; for (const k in s.watch) n++; return n; }

// seats in grid order
function roomOrder(s: RoomState): RoomSeat[] {
    const list: RoomSeat[] = [];
    for (const k in s.seats) list.push(s.seats[k]);
    list.sort(function (a, b) { return a.grid - b.grid; });
    return list;
}

function roomFreeGrid(s: RoomState): number {
    const used: { [g: number]: boolean } = {};
    for (const k in s.seats) used[s.seats[k].grid] = true;
    for (let g = 0; g < ROOM_MAX; g++) if (!used[g]) return g;
    return ROOM_MAX;
}

function roomUserOf(s: RoomState, pid: string): string {
    for (const k in s.seats) if (s.seats[k].pid === pid) return k;
    return "";
}

function roomPresences(s: RoomState): nkruntime.Presence[] {
    const list: nkruntime.Presence[] = [];
    for (const k in s.seats) if (!s.seats[k].away) list.push(s.seats[k].p);
    for (const k in s.watch) list.push(s.watch[k].p);
    return list;
}

function roomSend(d: nkruntime.MatchDispatcher, op: number, body: any, to: nkruntime.Presence[] | null): void {
    d.broadcastMessage(op, JSON.stringify(body), to, null, true);
}

function roomNote(d: nkruntime.MatchDispatcher, p: nkruntime.Presence, why: string): void {
    roomSend(d, OP_NOTE, { why: why }, [p]);
}

// a line in the chat: from a player (id, n) or from the room itself (s = 1: "Kiran.R joined")
function roomLine(s: RoomState, d: nkruntime.MatchDispatcher, id: string, n: string, t: string, sys: boolean): void {
    const line: RoomLine = { id: id, n: n, t: t, s: sys ? 1 : 0 };
    s.chat.push(line);
    if (s.chat.length > ROOM_CHAT_KEEP) s.chat.shift();
    const to = roomPresences(s);
    if (to.length) roomSend(d, OP_LINE, line, to);
}

function roomState(s: RoomState): string {
    const seats: any[] = [];
    const order = roomOrder(s);
    const host = s.seats[s.host];
    for (let i = 0; i < order.length; i++) {
        const t = order[i];
        seats.push({
            id: t.pid, n: t.name, cc: t.cc, h: host && t.pid === host.pid ? 1 : 0, r: t.ready ? 1 : 0, g: t.ghost ? 1 : 0,
            p: t.ping, grid: t.grid, away: t.away ? 1 : 0, race: t.racing ? 1 : 0
        });
    }
    const watch: any[] = [];
    for (const k in s.watch) watch.push({ id: s.watch[k].pid, n: s.watch[k].name, cc: s.watch[k].cc });
    return JSON.stringify({
        watch: watch,
        room: { name: s.name, track: s.track, tn: s.tn, laps: s.laps, car: s.car, max: s.max, priv: s.priv ? 1 : 0, ghost: s.ghost ? 1 : 0, region: s.region, rk: s.ranked ? 1 : 0, min: s.min },
        startAt: s.startAt,
        code: s.code, host: host ? host.pid : "", phase: s.phase, seats: seats,
        results: s.phase === PHASE_RESULTS ? s.results : [], goAt: s.phase === PHASE_RACING ? s.goAt : 0
    });
}

// the host left (or never came): the next seat on the grid takes over, a connected one first
function roomPassHost(s: RoomState, d: nkruntime.MatchDispatcher): void {
    if (s.ranked) return;                       // a ranked room has no host
    const order = roomOrder(s);
    let next: RoomSeat | null = null;
    for (let i = 0; i < order.length && !next; i++) if (!order[i].away) next = order[i];
    if (!next && order.length) next = order[0];
    if (!next) return;
    s.host = next.p.userId;
    next.ready = false;
    roomLine(s, d, "", "", next.name + " is the host now", true);
    s.dirty = true; s.labelDirty = true;
}

function roomRemove(s: RoomState, d: nkruntime.MatchDispatcher, userId: string, why: string): void {
    const t = s.seats[userId];
    if (!t) return;
    delete s.seats[userId];
    if (s.phase === PHASE_RACING && t.racing && t.finishMs === 0)
        s.gone.push({ id: t.pid, n: t.name, cc: t.cc, pos: 0, ms: -1, xp: 0 });
    roomLine(s, d, "", "", t.name + why, true);
    if (userId === s.host) roomPassHost(s, d);
    s.dirty = true; s.labelDirty = true;
}

// XP for a room race: every finisher gets 50, plus 10 for each driver beaten, plus 50 for the win; 10 for a start
// without a finish. (Alone on the grid: 25.) The phone adds it to the player's level.
function roomXp(pos: number, field: number, finished: boolean): number {
    if (!finished) return 10;
    if (field < 2) return 25;
    return 50 + 10 * (field - pos) + (pos === 1 ? 50 : 0);
}

function roomResults(s: RoomState): RoomResult[] {
    const fin: RoomSeat[] = [], dnf: RoomResult[] = [];
    for (const k in s.seats) {
        const t = s.seats[k];
        if (!t.racing) continue;
        if (t.finishMs > 0) fin.push(t);
        else dnf.push({ id: t.pid, n: t.name, cc: t.cc, pos: 0, ms: -1, xp: 0 });
    }
    fin.sort(function (a, b) { return a.finishMs - b.finishMs; });
    const field = fin.length + dnf.length + s.gone.length;
    const out: RoomResult[] = [];
    for (let i = 0; i < fin.length; i++)
        out.push({ id: fin[i].pid, n: fin[i].name, cc: fin[i].cc, pos: i + 1, ms: fin[i].finishMs, xp: roomXp(i + 1, field, true) });
    const rest = dnf.concat(s.gone);
    for (let i = 0; i < rest.length; i++) {
        rest[i].pos = out.length + 1;
        rest[i].xp = roomXp(0, field, false);
        out.push(rest[i]);
    }
    return out;
}

function roomToLobby(s: RoomState, tick: number): void {
    s.phase = PHASE_LOBBY; s.phaseTick = tick; s.results = []; s.gone = [];
    for (const k in s.seats) { const t = s.seats[k]; t.ready = false; t.racing = false; t.finishMs = 0; }
    s.dirty = true; s.labelDirty = true;
}

// ---- the match handler ----

function roomInit(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, params: { [key: string]: any }): { state: RoomState; tickRate: number; label: string } {
    const s: RoomState = {
        name: String(params.name || "Room"), track: roomInt(params.track, 0, 99, 0), tn: String(params.tn || "").substring(0, 32),
        laps: roomInt(params.laps, 1, 50, 5), car: roomInt(params.car, 0, 9, 0), max: roomInt(params.max, ROOM_MIN, ROOM_MAX, 12),
        priv: roomBool(params.priv), ghost: roomBool(params.ghost), code: String(params.code || ""), region: String(params.region || ""),
        proto: roomInt(params.proto, 0, ROOM_PROTO_MAX, 0),
        host: String(params.host || ""),
        seats: {}, watch: {}, pending: {}, kicked: {}, invited: {},
        phase: PHASE_LOBBY, phaseTick: 0, chat: [], seed: 0, goAt: 0, loadBy: 0, raceEnd: 0, gone: [], results: [], grid: [], ghosts: [],
        emptyTick: 0, born: 0, dirty: false, labelDirty: false,
        ranked: roomBool(params.ranked), min: roomInt(params.min, 2, ROOM_MAX, 6), minLap: roomInt(params.minLap, 1, 600000, 25000), startAt: 0, uidOf: {}
    };
    return { state: s, tickRate: ROOM_TICK, label: roomLabel(s) };
}

function roomJoinAttempt(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, d: nkruntime.MatchDispatcher, tick: number,
    s: RoomState, p: nkruntime.Presence, meta: { [key: string]: any }): { state: RoomState; accept: boolean; rejectMessage?: string } | null {
    const uid = p.userId;
    if (s.kicked[uid] && s.kicked[uid] > tick) return { state: s, accept: false, rejectMessage: "kicked" };
    // another build of the game (MpRoomsNet.Proto; a build without it is 0): refused, so cars and tracks match
    if (roomInt(meta && meta.proto, 0, ROOM_PROTO_MAX, 0) !== s.proto) return { state: s, accept: false, rejectMessage: "version" };
    if (s.seats[uid] || s.watch[uid]) return { state: s, accept: true };   // back after a dropped connection, or a second phone
    const w = !!(meta && roomBool(meta.watch));
    let taken = w ? roomWatchCount(s) : roomCount(s);
    for (const k in s.pending) if (s.pending[k].tick + 5 * ROOM_TICK > tick && k !== uid && s.pending[k].w === w) taken++;
    if (taken >= (w ? ROOM_WATCH_MAX : s.max)) return { state: s, accept: false, rejectMessage: "full" };
    if (s.ranked && (w || s.phase !== PHASE_LOBBY)) return { state: s, accept: false, rejectMessage: "full" };
    if (s.priv && !s.ranked && uid !== s.host && !(s.invited[uid] > tick) && !(meta && String(meta.code || "").toUpperCase() === s.code))
        return { state: s, accept: false, rejectMessage: "code" };
    const me = playerRead(nk, uid);
    if (!me || !me.name) return { state: s, accept: false, rejectMessage: "name" };
    if (s.ranked && rankedLocked(nk, uid)) return { state: s, accept: false, rejectMessage: "level" };
    const rp = s.ranked ? rankRead(nk, uid, rankSeason(Date.now())).rp : 0;
    s.pending[uid] = { pid: me.code, name: me.name, cc: me.country, tick: tick, w: w, rp: rp };
    return { state: s, accept: true };
}

function roomJoin(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, d: nkruntime.MatchDispatcher, tick: number,
    s: RoomState, presences: nkruntime.Presence[]): { state: RoomState } | null {
    for (let i = 0; i < presences.length; i++) {
        const p = presences[i];
        const have = s.seats[p.userId] || s.watch[p.userId];
        if (have) {
            // the same driver again: the newest connection keeps the seat, an older one still open is dropped
            if (!have.away && have.p.sessionId !== p.sessionId) d.matchKick([have.p]);
            have.p = p; have.away = 0;
        } else {
            const who = s.pending[p.userId];
            if (!who) { d.matchKick([p]); continue; }       // never happens: every join passed roomJoinAttempt
            const seat: RoomSeat = {
                p: p, pid: who.pid, name: who.name, cc: who.cc, ready: false, ghost: false, grid: who.w ? -1 : roomFreeGrid(s),
                ping: -1, away: 0, chatMs: 0, chatN: 0, chatT: 0, pingMs: 0, racing: false, loaded: false, finishMs: 0,
                car: null, carFresh: false, carX: 0, carY: 0, carBad: 0, carMs: 0, carMiss: 0, carProg: 0, watch: who.w, rp: who.rp
            };
            if (who.w) s.watch[p.userId] = seat; else s.seats[p.userId] = seat;
            roomLine(s, d, "", "", who.name + (who.w ? " is watching" : " joined"), true);
        }
        delete s.pending[p.userId];
        roomSend(d, OP_HISTORY, { lines: s.chat }, [p]);
        if (s.phase === PHASE_RACING) roomSendGo(s, d, [p]);      // joined (or came back) during the race: start it there too
        s.emptyTick = 0;
    }
    s.dirty = true; s.labelDirty = true;
    return { state: s };
}

function roomLeave(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, d: nkruntime.MatchDispatcher, tick: number,
    s: RoomState, presences: nkruntime.Presence[]): { state: RoomState } | null {
    for (let i = 0; i < presences.length; i++) {
        const p = presences[i];
        const v = s.watch[p.userId];
        if (v) { if (v.p.sessionId === p.sessionId) { delete s.watch[p.userId]; s.dirty = true; s.labelDirty = true; } continue; }
        const t = s.seats[p.userId];
        if (!t || t.p.sessionId !== p.sessionId) continue;       // removed already, or an older connection
        nk.localcacheDelete("race:" + p.userId);                  // player search: no longer racing
        // a dropped connection (weak network) keeps the seat for a while; leaving on purpose frees it now
        if (Number(p.reason) === 4 /* PresenceReasonDisconnect (a Go value: compare as a number) */) { t.away = tick; s.dirty = true; }
        else roomRemove(s, d, p.userId, " left");
    }
    return { state: s };
}

function roomMsg(m: nkruntime.MatchMessage, nk: nkruntime.Nakama): any {
    if (!m.data || m.data.byteLength > ROOM_MSG_MAX) return null;
    try { const v = JSON.parse(nk.binaryToString(m.data)); return v && typeof v === "object" ? v : null; } catch (e) { return null; }
}

function roomLoop(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, d: nkruntime.MatchDispatcher, tick: number,
    s: RoomState, messages: nkruntime.MatchMessage[]): { state: RoomState } | null {
    if (s.born === 0) s.born = tick || 1;
    const now = Date.now();
    for (let i = 0; i < messages.length; i++) {
        const m = messages[i];
        const t = s.seats[m.sender.userId] || s.watch[m.sender.userId];
        if (!t || t.away || t.p.sessionId !== m.sender.sessionId) continue;
        if (m.opCode === OP_CAR) { if (!t.watch) roomCar(s, t, m.data); continue; }
        if (t.watch && m.opCode !== OP_CHAT && m.opCode !== OP_PING) continue;    // viewers only chat
        const v = roomMsg(m, nk);
        if (!v) continue;
        const isHost = m.sender.userId === s.host;
        if (s.ranked && m.opCode !== OP_CHAT && m.opCode !== OP_PING && m.opCode !== OP_FINISH && m.opCode !== OP_LOADED) continue;   // no host, no ready
        switch (m.opCode) {
            case OP_READY:
                if (s.phase === PHASE_LOBBY && t.ready !== !!v.r) { t.ready = !!v.r; s.dirty = true; }
                break;
            case OP_GHOST:
                if (s.phase === PHASE_LOBBY && s.ghost && t.ghost !== !!v.g) { t.ghost = !!v.g; s.dirty = true; }
                break;
            case OP_CHAT: {
                if (now - t.chatT > 10000) { t.chatT = now; t.chatN = 0; }
                if (now - t.chatMs < 1000 || t.chatN >= 5) { roomNote(d, t.p, "fast"); break; }
                const c = chatClean(typeof v.t === "string" ? v.t : "");
                if (!c.text) break;
                t.chatMs = now; t.chatN++;
                roomLine(s, d, t.pid, t.name, c.text, false);
                if (c.rude) roomNote(d, t.p, "rude");
                break;
            }
            case OP_KICK: {
                if (!isHost) break;
                const uid = roomUserOf(s, String(v.id || ""));
                if (!uid || uid === s.host) break;
                const k = s.seats[uid];
                s.kicked[uid] = tick + ROOM_KICK_BAN_S * ROOM_TICK;
                delete s.invited[uid];
                if (!k.away) { roomNote(d, k.p, "kicked"); d.matchKick([k.p]); }
                roomRemove(s, d, uid, " was removed by the host");
                break;
            }
            case OP_START: {
                if (!isHost || s.phase !== PHASE_LOBBY) break;
                let all = true;
                for (const k in s.seats) if (k !== s.host && !s.seats[k].away && !s.seats[k].ready) all = false;
                if (!all) { roomNote(d, t.p, "notready"); break; }
                roomStartRace(nk, s, d, tick, now);
                s.dirty = true; s.labelDirty = true;
                break;
            }
            case OP_FINISH: {
                // phase 3's race server will time the race itself; until then each phone reports its own time
                if (s.phase !== PHASE_RACING || !t.racing || t.finishMs !== 0) break;
                const ms = Math.floor(Number(v.ms));
                t.finishMs = v.dnf ? -1 : ms >= 10000 && ms <= s.laps * 600000 ? ms : -1;
                if (s.ranked && t.finishMs > 0) {
                    // ranked: the phone's own time is not trusted. The time is the room's clock from the lights, and
                    // the car must have streamed the whole distance (its packets pass the speed and jump checks)
                    const el = now - s.goAt;
                    t.finishMs = t.carProg >= s.laps - 0.05 && el >= s.laps * s.minLap ? el : -1;
                }
                s.dirty = true;
                break;
            }
            case OP_LOADED:
                if (s.phase === PHASE_RACING && t.racing && !t.loaded) t.loaded = true;
                break;
            case OP_AGAIN:
                if (isHost && s.phase === PHASE_RESULTS) roomToLobby(s, tick);
                break;
            case OP_PING: {
                if (now - t.pingMs < 500) break;
                t.pingMs = now;
                const rtt = Math.floor(Number(v.rtt));
                if (rtt >= 0 && rtt < 10000 && rtt !== t.ping) { t.ping = rtt; s.dirty = true; }
                roomSend(d, OP_PONG, { c: v.c, now: now }, [t.p]);
                break;
            }
        }
    }

    // the race ends when every racer has finished (or left), or at the time limit
    if (s.phase === PHASE_RACING && s.loadBy > 0) {
        // every racer still here has the track (one who dropped doesn't hold the others), or the wait is over
        let all = true;
        for (const k in s.seats) { const r = s.seats[k]; if (r.racing && !r.away && !r.loaded) all = false; }
        if (all || now >= s.loadBy) {
            s.loadBy = 0;
            const at = Math.min(s.goAt, now + ROOM_LIGHTS_LEAD_MS);
            if (at < s.goAt) {
                s.goAt = at;
                const to = roomPresences(s);
                if (to.length) roomSend(d, OP_RETIME, { at: at }, to);
            }
        }
    }
    if (s.phase === PHASE_RACING) {
        let open = 0;
        for (const k in s.seats) if (s.seats[k].racing && s.seats[k].finishMs === 0) open++;
        if (open === 0 || tick >= s.raceEnd) {
            s.results = roomResults(s);
            if (s.ranked) {
                try {
                    const rk = rankedResults(nk, logger, s.results, s.uidOf);
                    for (let i = 0; i < s.results.length; i++) { const v = rk[s.results[i].id]; if (v) s.results[i].rk = v; }
                } catch (e) { logger.error("ranked results not saved: %s", String(e)); }
            }
            s.phase = PHASE_RESULTS; s.phaseTick = tick;
            for (const k in s.seats) nk.localcacheDelete("race:" + s.seats[k].p.userId);
            for (const k in s.seats) s.seats[k].ready = false;
            s.dirty = true; s.labelDirty = true;
        }
    } else if (s.phase === PHASE_RESULTS && tick - s.phaseTick >= ROOM_RESULTS_S * ROOM_TICK) {
        if (s.ranked) {                         // a ranked room races once: "race again" finds a new one
            const to = roomPresences(s);
            if (to.length) roomSend(d, OP_NOTE, { why: "gone" }, to);
            roomEnd(nk, s);
            return null;
        }
        roomToLobby(s, tick);
    } else if (s.ranked && s.phase === PHASE_LOBBY) {
        // the countdown: starts at "min" drivers here, stops if they drop below it, the race goes at its end
        const n = roomCount(s);
        if (n >= s.min && s.startAt === 0) { s.startAt = now + RANKED_COUNTDOWN_MS; s.dirty = true; }
        else if (n < s.min && s.startAt !== 0) { s.startAt = 0; s.dirty = true; }
        else if (s.startAt !== 0 && now >= s.startAt) { s.startAt = 0; roomStartRace(nk, s, d, tick, now); }
    }

    // once a second: dropped connections that did not come back, the host, old bans and invites
    if (tick % ROOM_TICK === 0) {
        for (const k in s.seats) {
            const t = s.seats[k];
            if (t.away && tick - t.away >= ROOM_AWAY_KEEP_S * ROOM_TICK) roomRemove(s, d, k, " lost connection");
        }
        if (!s.seats[s.host] && roomCount(s) > 0 && tick - s.born >= ROOM_HOST_WAIT_S * ROOM_TICK) roomPassHost(s, d);
        for (const k in s.kicked) if (s.kicked[k] <= tick) delete s.kicked[k];
        for (const k in s.invited) if (s.invited[k] <= tick) delete s.invited[k];
        for (const k in s.pending) if (s.pending[k].tick + 5 * ROOM_TICK <= tick) delete s.pending[k];
    }

    if (roomCount(s) === 0 && roomWatchCount(s) === 0) {
        if (!s.emptyTick) s.emptyTick = tick || 1;
        if (tick - s.emptyTick >= ROOM_EMPTY_END_S * ROOM_TICK) { roomEnd(nk, s); return null; }
    }
    if (tick - s.born >= ROOM_LIFE_S * ROOM_TICK) {
        const to = roomPresences(s);
        if (to.length) roomSend(d, OP_NOTE, { why: "gone" }, to);
        roomEnd(nk, s);
        return null;
    }

    if (s.phase === PHASE_RACING) roomCarsOut(s, d, tick);

    if (s.dirty) {
        const to = roomPresences(s);
        if (to.length) d.broadcastMessage(OP_STATE, roomState(s), to, null, true);
        s.dirty = false;
    }
    if (s.labelDirty) { d.matchLabelUpdate(roomLabel(s)); s.labelDirty = false; }
    return { state: s };
}

// the race starts: everyone connected races (a ranked room: the drivers' user IDs are kept for the result)
function roomStartRace(nk: nkruntime.Nakama, s: RoomState, d: nkruntime.MatchDispatcher, tick: number, now: number): void {
    const grid: string[] = [], ghosts: string[] = [];
    const order = roomOrder(s);
    for (let j = 0; j < order.length; j++) {
        const r = order[j];
        r.racing = !r.away; r.finishMs = 0; r.loaded = false;
        if (!r.racing) continue;
        grid.push(r.pid);
        nk.localcachePut("race:" + r.p.userId, 1, s.laps * 180 + 120);   // player search shows "racing" (search.ts)
        if (r.ghost && s.ghost) ghosts.push(r.pid);
    }
    s.phase = PHASE_RACING; s.phaseTick = tick; s.gone = [];
    s.seed = Math.floor(Math.random() * 2147483647);
    if (s.proto >= 1 || s.ranked) { s.loadBy = now + ROOM_LOAD_WAIT_MS; s.goAt = s.loadBy + ROOM_LIGHTS_LEAD_MS; }
    else { s.loadBy = 0; s.goAt = now + ROOM_GO_DELAY_MS; }
    // the longest a race may take: 3 minutes a lap, plus 2 (phase 3's race server will judge this itself)
    s.raceEnd = tick + (s.laps * 180 + 120) * ROOM_TICK;
    for (const k in s.seats) { const r = s.seats[k]; r.car = null; r.carFresh = false; r.carBad = 0; r.carMiss = 0; r.carProg = 0; }
    s.grid = grid; s.ghosts = ghosts;
    s.uidOf = {};
    for (const k in s.seats) if (s.seats[k].racing) s.uidOf[s.seats[k].pid] = k;
    roomSendGo(s, d, roomPresences(s));
    roomLine(s, d, "", "", "The race is starting", true);
    s.dirty = true; s.labelDirty = true;
}

// GO for the race now running, to everyone (or to one who joined during it); grid: racer IDs in grid order, the
// slot in the car stream is the index in it
function roomSendGo(s: RoomState, d: nkruntime.MatchDispatcher, to: nkruntime.Presence[]): void {
    if (!to.length) return;
    roomSend(d, OP_GO, { seed: s.seed, at: s.goAt, track: s.track, tn: s.tn, laps: s.laps, car: s.car, grid: s.grid, ghosts: s.ghosts }, to);
}

// ---- the race stream ----
// A racer's car (op 9, CAR_BYTES, little-endian): 0 slot (set here), 1 lap, 2 flags (1 pit, 2 finished, 4 ghost,
// 8 reset: a jump is fine), 3 steer (int8), 4 x, 8 y (float32, m), 12 progress (float32, laps + fraction),
// 16 heading (uint16, 0..2 pi), 18 speed (uint16, cm/s). Only racers of the running race send; the room keeps the
// newest one and sends every new one on at the next tick (op 105: 0 tick (uint16), 2 count, 3 0, then the cars).
function roomCar(s: RoomState, t: RoomSeat, data: ArrayBuffer): void {
    if (s.phase !== PHASE_RACING || !t.racing || !data || data.byteLength !== CAR_BYTES) return;
    const slot = s.grid.indexOf(t.pid);
    if (slot < 0) return;
    const b = new Uint8Array(data);
    const dv = new DataView(data);
    const x = dv.getFloat32(4, true), y = dv.getFloat32(8, true), pr = dv.getFloat32(12, true);
    const v = dv.getUint16(18, true) / 100;
    if (!isFinite(x) || !isFinite(y) || !isFinite(pr) || Math.abs(x) > 1e5 || Math.abs(y) > 1e5 || v > CAR_MAX_SPEED) { t.carBad++; return; }
    const now = Date.now();
    if (t.car && (b[2] & 8) === 0) {
        // a phone that stalls (loading, a slow frame) or puts its car back on the track moves further than 30 m between
        // two packets: allow the distance a car can drive in the time since, and never drop a car for good (before
        // Dec 18 the first dropped jump kept every later packet of that car away: the other phones saw it frozen)
        const dx = x - t.carX, dy = y - t.carY, lim = CAR_MAX_JUMP + CAR_MAX_SPEED * Math.min(Math.max(now - t.carMs, 0), 5000) / 1000;
        if (dx * dx + dy * dy > lim * lim) { t.carBad++; if (++t.carMiss < CAR_REANCHOR) return; }
    }
    t.carMiss = 0; t.carMs = now;
    if (!t.car) t.car = new Uint8Array(CAR_BYTES);
    for (let i = 0; i < CAR_BYTES; i++) t.car[i] = b[i];     // (no TypedArray.set in Nakama's JavaScript)
    t.car[0] = slot;
    t.carX = x; t.carY = y; t.carFresh = true;
    if (pr > t.carProg && pr < s.laps + 1) t.carProg = pr;
}

function roomCarsOut(s: RoomState, d: nkruntime.MatchDispatcher, tick: number): void {
    let n = 0;
    for (const k in s.seats) if (s.seats[k].carFresh) n++;
    if (n === 0) return;
    const out = new Uint8Array(4 + n * CAR_BYTES);
    out[0] = tick & 255; out[1] = (tick >> 8) & 255; out[2] = n; out[3] = 0;
    let o = 4;
    for (const k in s.seats) {
        const t = s.seats[k];
        if (!t.carFresh || !t.car) continue;
        for (let i = 0; i < CAR_BYTES; i++) out[o + i] = t.car[i];
        o += CAR_BYTES; t.carFresh = false;
    }
    const to = roomPresences(s);
    if (to.length) d.broadcastMessage(OP_CARS, out.buffer, to, null, false);
}

function roomEnd(nk: nkruntime.Nakama, s: RoomState): void {
    if (s.code) nk.localcacheDelete("rc:" + s.code);
}

function roomTerminate(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, d: nkruntime.MatchDispatcher, tick: number,
    s: RoomState, graceSeconds: number): { state: RoomState } | null {
    const to = roomPresences(s);
    if (to.length) roomSend(d, OP_NOTE, { why: "gone" }, to);
    roomEnd(nk, s);
    return { state: s };
}

// the RPCs ask a room things through signals: {op: "in", user} -> {in, code, name, track, tn, priv}; {op: "invite",
// user, to} also lets "to" join a friends-only room for 10 minutes
function roomSignal(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, d: nkruntime.MatchDispatcher, tick: number,
    s: RoomState, data: string): { state: RoomState; data?: string } | null {
    let v: any = null;
    try { v = JSON.parse(data); } catch (e) { v = null; }
    if (!v) return { state: s, data: "{}" };
    const isIn = !!s.seats[String(v.user)];
    if (v.op === "invite" && isIn && v.to) s.invited[String(v.to)] = tick + 600 * ROOM_TICK;
    return { state: s, data: JSON.stringify({ in: isIn, code: isIn ? s.code : "", name: s.name, track: s.track, tn: s.tn, priv: s.priv }) };
}

// ---- RPCs ----

interface RoomLabel { f2: number; name: string; host: string; hcc: string; track: number; tn: string; laps: number; car: number; n: number; max: number; ghost: number; racing: number; priv: number; w?: number; pv?: number; }

// every public room (at most 100 are read: plenty for one server; the list shows the best ones)
function roomsPublic(nk: nkruntime.Nakama): { id: string; l: RoomLabel }[] {
    const ms = nk.matchList(100, true, null, null, null, "+label.f2:1 +label.priv:0");
    const out: { id: string; l: RoomLabel }[] = [];
    for (let i = 0; i < ms.length; i++) {
        let l: RoomLabel | null = null;
        try { l = JSON.parse(ms[i].label); } catch (e) { l = null; }
        if (l && l.f2 === 1 && !l.priv) out.push({ id: ms[i].matchId, l: l });
    }
    return out;
}

// the live counts: drivers with the online screens open right now, and public rooms with space
function roomStats(nk: nkruntime.Nakama): { online: number; open: number } {
    const cached = nk.localcacheGet("rs:stats");
    if (typeof cached === "string") { const c = cached.split(":"); return { online: Number(c[0]), open: Number(c[1]) }; }
    const rooms = roomsPublic(nk);
    let open = 0;
    for (let i = 0; i < rooms.length; i++) if (rooms[i].l.n < rooms[i].l.max) open++;
    const online = nk.streamCount(ONLINE_STREAM);
    nk.localcachePut("rs:stats", online + ":" + open, 3);
    return { online: online, open: open };
}

function roomBody(payload: string): any {
    let b: any = null;
    try { b = JSON.parse(payload || "{}"); } catch (e) { b = null; }
    return b && typeof b === "object" ? b : {};
}

function roomRegion(ctx: nkruntime.Context): string { return ctx.env["REGION"] || ""; }

// mp_hello (over the socket): counts this driver as online while the socket is open. {hide: true} is "appear offline"
// (player search never shows this driver online; kept for a day, sent again on every connect); {away: true} the game
// is in the background. -> {ok, online, open, region}
function rpcHello(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    const b = roomBody(payload);
    if (b.hide === true) nk.localcachePut("hide:" + userId, 1, 86400);
    else nk.localcacheDelete("hide:" + userId);
    // {away: true}: the game went to the background (shown offline until it comes back and says hello again)
    if (b.away === true) { nk.localcachePut("away:" + userId, 1, 86400); return JSON.stringify({ ok: true }); }
    nk.localcacheDelete("away:" + userId);
    if (ctx.sessionId) {
        nk.streamUserJoin(userId, ctx.sessionId, ONLINE_STREAM, true, false, "");
        nk.localcacheDelete("rs:stats");          // the count this driver sees includes this driver
    }
    const st = roomStats(nk);
    return JSON.stringify({ ok: true, online: st.online, open: st.open, region: roomRegion(ctx) });
}

// mp_stats: {} -> {ok, online, open, region}
function rpcStats(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitRooms(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const st = roomStats(nk);
    return JSON.stringify({ ok: true, online: st.online, open: st.open, region: roomRegion(ctx) });
}

// mp_rooms: {} -> {ok, rooms: [{id, name, host, hcc, track, tn, laps, car, n, max, ghost, racing}], online, open, region}
// Rooms with space come first (fullest first: they start soonest), then racing ones, then full ones; 50 at most.
function rpcRooms(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitRooms(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const pv = roomInt(roomBody(payload).proto, 0, ROOM_PROTO_MAX, 0);    // only rooms of this game version (MpRoomsNet.Proto)
    const cached = nk.localcacheGet("rs:list:" + pv);
    if (typeof cached === "string") return cached;
    const rooms = roomsPublic(nk).filter(function (r) { return (r.l.pv || 0) === pv; });
    function rank(l: RoomLabel): number { return l.n >= l.max ? 2 : l.racing ? 1 : 0; }
    rooms.sort(function (a, b) { return rank(a.l) - rank(b.l) || b.l.n - a.l.n; });
    const list: any[] = [];
    for (let i = 0; i < rooms.length && list.length < 50; i++) {
        const l = rooms[i].l;
        if (l.n === 0) continue;                 // a room whose host has not arrived yet
        list.push({ id: rooms[i].id, name: l.name, host: l.host, hcc: l.hcc, track: l.track, tn: l.tn, laps: l.laps, car: l.car, n: l.n, max: l.max, ghost: l.ghost, racing: l.racing });
    }
    const st = roomStats(nk);
    const out = JSON.stringify({ ok: true, rooms: list, online: st.online, open: st.open, region: roomRegion(ctx) });
    nk.localcachePut("rs:list:" + pv, out, 2);
    return out;
}

function roomCodeNew(nk: nkruntime.Nakama): string {
    for (let a = 0; a < 20; a++) {
        let c = "";
        for (let i = 0; i < 6; i++) c += CODE_LETTERS.charAt(Math.floor(Math.random() * CODE_LETTERS.length));
        if (nk.localcacheGet("rc:" + c) === null || nk.localcacheGet("rc:" + c) === undefined) return c;
    }
    throw { message: "no free room code", code: nkruntime.Codes.INTERNAL } as nkruntime.Error;
}

function roomMake(ctx: nkruntime.Context, nk: nkruntime.Nakama, userId: string, me: PlayerRow, b: any): { id: string; code: string } | string {
    let name = roomNameClean(typeof b.name === "string" ? b.name : "");
    if (name === null) return "rude";
    if (!name) name = textTidy(me.name + "'s room", ROOM_NAME_MAX);
    const laps = roomInt(b.laps, 1, 50, 5), max = roomInt(b.max, ROOM_MIN, ROOM_MAX, 12);
    const code = roomCodeNew(nk);
    const id = nk.matchCreate(ROOM_MODULE, {
        name: name, track: roomInt(b.track, 0, 99, 0), tn: textTidy(typeof b.tn === "string" ? b.tn : "", 32),
        laps: ROOM_LAPS.indexOf(laps) >= 0 ? laps : 5, car: roomInt(b.car, 0, 9, 0),
        max: ROOM_SIZES.indexOf(max) >= 0 ? max : 12, priv: roomBool(b.priv), ghost: b.ghost === undefined ? true : roomBool(b.ghost),
        code: code, region: roomRegion(ctx), host: userId, proto: roomInt(b.proto, 0, ROOM_PROTO_MAX, 0)
    });
    nk.localcachePut("rc:" + code, id, ROOM_LIFE_S + 60);
    nk.localcacheDelete("rs:list:" + roomInt(b.proto, 0, ROOM_PROTO_MAX, 0)); nk.localcacheDelete("rs:stats");
    return { id: id, code: code };
}

// mp_room_create: {name, track, tn, laps, car, max, priv, ghost} -> {ok, id, code} | {ok: false, why: rude|name|rate}
function rpcRoomCreate(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitRoomCreate(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const me = playerRead(nk, userId);
    if (!me || !me.name) return JSON.stringify({ ok: false, why: "name" });
    const r = roomMake(ctx, nk, userId, me, roomBody(payload));
    if (typeof r === "string") return JSON.stringify({ ok: false, why: r });
    return JSON.stringify({ ok: true, id: r.id, code: r.code });
}

// mp_room_code: {code} -> {ok, id} | {ok: false, why: code|rate}
function rpcRoomCode(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitRoomCode(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const code = String(roomBody(payload).code || "").toUpperCase().replace(/[^A-Z]/g, "");
    const id = code.length === 6 ? nk.localcacheGet("rc:" + code) : null;
    if (typeof id !== "string" || !nk.matchGet(id)) return JSON.stringify({ ok: false, why: "code" });
    return JSON.stringify({ ok: true, id: id });
}

// mp_quick: {track, tn, car} -> {ok, id, made}. The fullest public room in its lobby with space; none: a new room
// hosted by this driver (the track the phone sent, 5 laps, 12 drivers, ghost allowed).
function rpcQuick(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitRoomCreate(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const b = roomBody(payload);
    const skip = typeof b.skip === "string" ? b.skip : "";       // a room that was just full: try another
    const pv = roomInt(b.proto, 0, ROOM_PROTO_MAX, 0);
    const rooms = roomsPublic(nk);
    let best: { id: string; l: RoomLabel } | null = null;
    for (let i = 0; i < rooms.length; i++) {
        const r = rooms[i];
        if (r.id === skip || r.l.racing || r.l.n === 0 || r.l.n >= r.l.max || (r.l.pv || 0) !== pv) continue;
        if (!best || r.l.n > best.l.n) best = r;
    }
    if (best) return JSON.stringify({ ok: true, id: best.id, made: false });
    const me = playerRead(nk, userId);
    if (!me || !me.name) return JSON.stringify({ ok: false, why: "name" });
    const r = roomMake(ctx, nk, userId, me, { track: b.track, tn: b.tn, car: b.car, laps: 5, max: 12, ghost: true, proto: pv });
    if (typeof r === "string") return JSON.stringify({ ok: false, why: r });
    return JSON.stringify({ ok: true, id: r.id, made: true, code: r.code });
}

// mp_room_invite: {room, to (Player ID)} -> {ok} | {ok: false, why: player|gone|notin|rate}. The friend gets a
// notification (code 110: {room, code, from, fromId, name, track, tn}) when online, and may join a friends-only room.
function rpcRoomInvite(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, payload: string): string {
    const userId = needUser(ctx);
    if (limitInvite(nk, userId)) return JSON.stringify({ ok: false, why: "rate" });
    const b = roomBody(payload);
    const roomId = String(b.room || ""), to = String(b.to || "").replace(/\D/g, "");
    if (to.length !== 10) return JSON.stringify({ ok: false, why: "player" });
    const rows = nk.sqlQuery("SELECT user_id, placeholder FROM f2_player WHERE player_code = $1", [Number(to)]);
    if (!rows.length) return JSON.stringify({ ok: false, why: "player" });
    if (rows[0].placeholder) return JSON.stringify({ ok: false, why: "closed" });       // a placeholder driver (placeholder.ts)
    const target = String(rows[0].user_id);
    if (!roomId || !nk.matchGet(roomId)) return JSON.stringify({ ok: false, why: "gone" });
    let info: any = null;
    try { info = JSON.parse(nk.matchSignal(roomId, JSON.stringify({ op: "invite", user: userId, to: target }))); } catch (e) { info = null; }
    if (!info || !info.in) return JSON.stringify({ ok: false, why: "notin" });
    const me = playerRead(nk, userId);
    nk.notificationSend(target, "room", {
        room: roomId, code: info.code, from: me ? me.name : "", fromId: me ? me.code : "", name: info.name, track: info.track, tn: info.tn
    }, 110, userId, false);
    return JSON.stringify({ ok: true });
}

// the client's own match calls: rooms are listed and made only through the RPCs above (a code never shows in a list)
function denyListMatches(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, req: any): any { return deny("listing matches"); }
function denyRt(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, env: any): any { return deny("this realtime call"); }
