// rooms.mjs: robot players in online rooms, over Nakama's real-time socket, against a running Nakama with this module
// (Server/nakama/README.md says how to start one).
//   node test/rooms.mjs [base url] [server key] [--long]
// --long also waits for an empty room to close (35 s) and runs the busy-server check (200 robots in 20 rooms).
import crypto from "node:crypto";

const BASE = process.argv[2] || "http://127.0.0.1:7350";
const KEY = process.argv[3] || "local-test-key";
const LONG = process.argv.includes("--long");
const WS = BASE.replace(/^http/, "ws");

let fails = 0, checks = 0;
function ok(what, cond, detail) { if (process.env.V) console.log("ok?", what, !!cond); checks++; if (!cond) { fails++; console.log(`FAIL ${what}${detail !== undefined ? ": " + JSON.stringify(detail) : ""}`); } }
const basic = "Basic " + Buffer.from(KEY + ":").toString("base64");
let ipSeq = Math.floor(Math.random() * 60000);
const freshIp = () => { ipSeq++; return `10.${200 + ((ipSeq >> 16) & 15)}.${(ipSeq >> 8) & 255}.${ipSeq & 255}`; };
const sleep = (ms) => new Promise(r => setTimeout(r, ms));
const tag = crypto.randomBytes(3).toString("hex").replace(/[0-9]/g, c => "abcdefghij"[c]);

async function call(method, path, { auth, body, ip } = {}) {
    const headers = { "Content-Type": "application/json", Authorization: auth || basic };
    if (ip) headers["X-Forwarded-For"] = ip;
    const r = await fetch(BASE + path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
    const text = await r.text();
    let json = null; try { json = JSON.parse(text); } catch { json = text; }
    return { status: r.status, json };
}
async function rpc(who, id, payload) {
    const r = await call("POST", "/v2/rpc/" + id, { auth: who.bearer, body: JSON.stringify(payload || {}) });
    return r.status === 200 ? JSON.parse(r.json.payload) : { httpStatus: r.status, error: r.json };
}

// a signed-in robot with a racing name
async function robot(name, country) {
    const r = await call("POST", "/v2/account/authenticate/device?create=true", { body: { id: crypto.randomUUID() }, ip: freshIp() });
    if (r.status !== 200) throw new Error("sign-in " + JSON.stringify(r));
    const who = { token: r.json.token, bearer: "Bearer " + r.json.token, name };
    const c = await rpc(who, "mp_name_claim", { name });
    if (!c.ok) throw new Error("name " + name + " " + JSON.stringify(c));
    if (country) await rpc(who, "mp_set_country", { country });
    who.pid = (await rpc(who, "mp_profile", {})).playerId;
    return who;
}

// Nakama's socket, JSON envelopes. Room messages are kept in .got as {op, body} in arrival order.
class Sock {
    constructor(who) { this.who = who; this.cid = 0; this.wait = new Map(); this.got = []; this.notes = []; this.closed = false; }
    open() {
        return new Promise((res, rej) => {
            this.ws = new WebSocket(`${WS}/ws?lang=en&status=false&format=json&token=${encodeURIComponent(this.who.token)}`);
            this.ws.onopen = () => res(this);
            this.ws.onerror = (e) => rej(new Error("socket " + (e.message || "error")));
            this.ws.onclose = () => { this.closed = true; };
            this.ws.onmessage = (ev) => {
                const m = JSON.parse(ev.data);
                if (m.cid && this.wait.has(m.cid)) { const f = this.wait.get(m.cid); this.wait.delete(m.cid); f(m); return; }
                if (m.match_data && Number(m.match_data.op_code) === 105) {
                    this.got.push({ op: 105, body: Buffer.from(m.match_data.data || "", "base64"), at: Date.now() });
                } else if (m.match_data) {
                    const body = JSON.parse(Buffer.from(m.match_data.data || "", "base64").toString("utf8") || "null");
                    this.got.push({ op: Number(m.match_data.op_code), body, at: Date.now() });
                } else if (m.notifications) for (const n of m.notifications.notifications) this.notes.push(n);
            };
        });
    }
    ask(env) {
        const cid = String(++this.cid);
        return new Promise((res) => { this.wait.set(cid, res); this.ws.send(JSON.stringify({ cid, ...env })); });
    }
    async rpc(id, payload) {
        const r = await this.ask({ rpc: { id, payload: JSON.stringify(payload || {}) } });
        return r.rpc ? JSON.parse(r.rpc.payload) : { error: r.error };
    }
    join(id, meta) { this.room = id; return this.ask({ match_join: { match_id: id, metadata: meta || {} } }); }
    leave() { const id = this.room; this.room = null; return this.ask({ match_leave: { match_id: id } }); }
    send(op, body) {
        this.ws.send(JSON.stringify({ match_data_send: { match_id: this.room, op_code: String(op), data: Buffer.from(JSON.stringify(body)).toString("base64"), reliable: true } }));
    }
    sendRaw(op, buf) {
        this.ws.send(JSON.stringify({ match_data_send: { match_id: this.room, op_code: String(op), data: Buffer.from(buf).toString("base64"), reliable: false } }));
    }
    // the first message (from index `from`) that passes test, within ms
    async next(test, ms = 3000, from = 0) {
        const end = Date.now() + ms;
        for (;;) {
            for (let i = from; i < this.got.length; i++) if (test(this.got[i])) return this.got[i];
            if (Date.now() > end) return null;
            await sleep(20);
        }
    }
    mark() { return this.got.length; }
    state(test, ms, from) { return this.next(m => m.op === 100 && (!test || test(m.body)), ms, from); }
    close() { this.ws.close(); }
}
const OP = { LOADED: 10, RETIME: 109, READY: 1, GHOST: 2, CHAT: 3, KICK: 4, START: 5, FINISH: 6, AGAIN: 7, PING: 8, CAR: 9, STATE: 100, LINE: 101, HISTORY: 102, NOTE: 103, GO: 104, PONG: 108 };
const seat = (st, who) => st.seats.find(s => s.id === who.pid);

// ---- the robots ----
const names = ["Kiran", "Meera", "Arjun", "Zoya", "Dev", "Isha", "Rohan", "Tara", "Vik", "Nila", "Omar", "Leela"];
const bots = [];
for (let i = 0; i < names.length; i++) bots.push(await robot(`${names[i]}_${tag}`, i % 2 ? "IN" : "GB"));
const [A, B, C, D, E] = bots;
const sockOf = new Map();
async function sock(who) { const s = await new Sock(who).open(); sockOf.set(who, s); return s; }

// 1. online count: drivers with a socket that said hello
const sa = await sock(A), sb = await sock(B);
const h0 = await sa.rpc("mp_hello");
ok("hello", h0.ok && h0.online >= 1 && h0.region.length > 0, h0);
await sb.rpc("mp_hello");
await sleep(3100);                                      // the counts are cached for 3 s
const st1 = await rpc(A, "mp_stats");
ok("online counts both", st1.ok && st1.online >= 2, st1);

// 2. make a public room and join it
const made = await rpc(A, "mp_room_create", { name: "  Sunday   sprint ", track: 2, tn: "Harbour Loop", laps: 5, car: 0, max: 8, priv: false, ghost: true });
ok("create", made.ok && made.id && /^[A-HJ-NP-Z]{6}$/.test(made.code), made);
let j = await sa.join(made.id);
ok("host joins", j.match && j.match.match_id === made.id, j);
let s = await sa.state(b => b.seats.length === 1);
ok("host state", s && s.body.room.name === "Sunday sprint" && s.body.host === A.pid && s.body.code === made.code && s.body.room.region === h0.region, s && s.body);
ok("host seat", s && seat(s.body, A) && seat(s.body, A).h === 1 && seat(s.body, A).n === A.name && seat(s.body, A).cc === "GB", s && s.body);

// 3. the list shows it (Nakama indexes room labels about once a second)
await sleep(1200);
const list = await rpc(B, "mp_rooms");
const mine = list.ok && list.rooms.find(r => r.id === made.id);
ok("listed", mine && mine.n === 1 && mine.max === 8 && mine.host === A.name && mine.tn === "Harbour Loop" && mine.racing === 0, list);
ok("list has no codes", list.ok && !JSON.stringify(list).includes(made.code));

// 4. B joins: both see two seats and the "joined" line; B gets the chat so far
let mA = sa.mark();
j = await sb.join(made.id);
ok("B joins", !!j.match, j);
s = await sa.state(b => b.seats.length === 2, 3000, mA);
ok("A sees B", s && seat(s.body, B) && seat(s.body, B).grid === 1 && seat(s.body, B).h === 0, s && s.body);
const hist = await sb.next(m => m.op === OP.HISTORY);
ok("B gets history", hist && Array.isArray(hist.body.lines), hist);
const joinedLine = await sa.next(m => m.op === OP.LINE && m.body.s === 1 && m.body.t === B.name + " joined", 3000, mA);
ok("joined line", !!joinedLine);

// 5. chat: lines reach everyone; too fast is refused; rude words become stars
mA = sa.mark(); let mB = sb.mark();
sb.send(OP.CHAT, { t: "Good luck everyone" });
let line = await sa.next(m => m.op === OP.LINE && m.body.s === 0, 3000, mA);
ok("chat reaches A", line && line.body.t === "Good luck everyone" && line.body.id === B.pid && line.body.n === B.name, line);
sb.send(OP.CHAT, { t: "again" });
let note = await sb.next(m => m.op === OP.NOTE, 3000, mB);
ok("chat too fast", note && note.body.why === "fast", note);
await sleep(1100);
mA = sa.mark(); mB = sb.mark();
sb.send(OP.CHAT, { t: "you fucking noob" });
line = await sa.next(m => m.op === OP.LINE && m.body.s === 0, 3000, mA);
ok("rude masked", line && line.body.t === "you ******* noob", line);
note = await sb.next(m => m.op === OP.NOTE, 3000, mB);
ok("rude note", note && note.body.why === "rude", note);
await sleep(1100);
mA = sa.mark();
sb.send(OP.CHAT, { t: "y".repeat(600) });
await sleep(400);
ok("oversized message dropped", !sa.got.slice(mA).some(m => m.op === OP.LINE && m.body.s === 0));

// 6. ready, ghost, ping
mA = sa.mark();
sb.send(OP.GHOST, { g: 1 });
s = await sa.state(b => seat(b, B) && seat(b, B).g === 1, 3000, mA);
ok("ghost on", !!s);
mB = sb.mark();
sb.send(OP.PING, { c: 12345, rtt: 87 });
const pong = await sb.next(m => m.op === OP.PONG, 3000, mB);
ok("pong", pong && pong.body.c === 12345, pong);
s = await sa.state(b => seat(b, B) && seat(b, B).p === 87, 3000, mA);
ok("ping shown", !!s);

// 7. start: only the host, only when everyone is ready
mA = sa.mark(); mB = sb.mark();
sb.send(OP.START, {});
await sleep(400);
ok("guest can't start", !sb.got.slice(mB).some(m => m.op === OP.GO));
sa.send(OP.START, {});
note = await sa.next(m => m.op === OP.NOTE, 3000, mA);
ok("not ready", note && note.body.why === "notready", note);
sb.send(OP.READY, { r: 1 });
s = await sa.state(b => seat(b, B) && seat(b, B).r === 1, 3000, mA);
ok("B ready", !!s);
mA = sa.mark(); mB = sb.mark();
sa.send(OP.START, {});
const goA = await sa.next(m => m.op === OP.GO, 3000, mA), goB = await sb.next(m => m.op === OP.GO, 3000, mB);
ok("go to both", goA && goB && goA.body.seed === goB.body.seed && goA.body.laps === 5 && goA.body.track === 2, [goA, goB]);
ok("go grid", goA && goA.body.grid.length === 2 && goA.body.grid[0] === A.pid && goA.body.ghosts.length === 1 && goA.body.ghosts[0] === B.pid, goA);
ok("go time ahead", goA && goA.body.at > Date.now() + 3000, goA);
await sleep(2100);
const racing = (await rpc(C, "mp_rooms")).rooms.find(r => r.id === made.id);
ok("listed as racing", racing && racing.racing === 1, racing);

// 7b. the race stream and a viewer (phase 3)
const car = (x, y, speed, flags = 0) => {
    const b = Buffer.alloc(20); b[1] = 1; b[2] = flags; b.writeInt8(-20, 3);
    b.writeFloatLE(x, 4); b.writeFloatLE(y, 8); b.writeFloatLE(1.25, 12); b.writeUInt16LE(12000, 16); b.writeUInt16LE(Math.round(speed * 100), 18);
    return b;
};
const cars = (m) => { const out = []; for (let i = 0; i < m.body[2]; i++) { const o = 4 + i * 20; out.push({ slot: m.body[o], x: m.body.readFloatLE(o + 4), flags: m.body[o + 2] }); } return out; };
const sv = await sock(C);
let mV = sv.mark();
const vj = await sv.join(made.id, { watch: "1" });
ok("viewer joins", !!(vj && vj.match), vj && vj.error);
const vgo = await sv.next(m => m.op === OP.GO, 3000, mV);
ok("viewer gets the race", vgo && vgo.body.grid.length === 2 && vgo.body.seed === goA.body.seed, vgo);
s = await sa.state(b => b.watch && b.watch.length === 1, 3000, mA);
ok("viewer listed, no seat", s && s.body.watch[0].id === C.pid && s.body.seats.length === 2 && !seat(s.body, C), s && s.body);
const vis = (await rpc(D, "mp_rooms")).rooms.find(r => r.id === made.id);
ok("viewers don't take seats", vis && vis.n === 2, vis);
mA = sa.mark(); mB = sb.mark(); mV = sv.mark();
sa.sendRaw(9, car(100.5, -40, 61.2));
let cm = await sv.next(m => m.op === 105, 3000, mV);
let cl = cm ? cars(cm) : [];
ok("viewer gets the car", cl.length === 1 && cl[0].slot === 0 && Math.abs(cl[0].x - 100.5) < 0.01, cl);
cm = await sb.next(m => m.op === 105, 3000, mB);
ok("racer gets the car", cm && cars(cm)[0].slot === 0, cm && cars(cm));
mV = sv.mark();
sb.sendRaw(9, car(10, 10, 130));               // too fast
sa.sendRaw(9, car(1100, -40, 61));             // a 1000 m jump
sv.sendRaw(9, car(0, 0, 10));                  // a viewer can't drive
await sleep(500);
ok("bad cars dropped", sv.got.slice(mV).filter(m => m.op === 105).length === 0, sv.got.slice(mV).map(m => m.op === 105 ? cars(m) : m.op));
sa.sendRaw(9, car(200, -40, 61, 8));           // a reset may jump
sb.sendRaw(9, car(12, 10, 50));
await sleep(400);
const seen = []; for (const m of sv.got.slice(mV)) if (m.op === 105) seen.push(...cars(m));
ok("reset and second car", seen.some(c => c.slot === 0 && Math.abs(c.x - 200) < 0.01) && seen.some(c => c.slot === 1), seen);
// a car that keeps jumping (a stalled phone, Back to track on an old build) is taken where it is after 10 packets,
// never dropped for good (Dec 18: the friend's car stayed frozen on the other phone)
mV = sv.mark();
for (let i = 0; i < 10; i++) { sa.sendRaw(9, car(4000, -40, 61)); await sleep(30); }
await sleep(300);
const re = []; for (const m of sv.got.slice(mV)) if (m.op === 105) re.push(...cars(m));
ok("a jumping car comes back", re.some(c => c.slot === 0 && Math.abs(c.x - 4000) < 0.01), re);
mA = sa.mark();
sv.send(OP.CHAT, { t: "go go go" });
const vline = await sa.next(m => m.op === OP.LINE && m.body.t === "go go go", 3000, mA);
ok("viewer chats", vline && vline.body.id === C.pid, vline);
sv.send(OP.READY, { r: 1 });
await sv.leave(); sv.close();
s = await sa.state(b => b.watch && b.watch.length === 0, 3000, mA);
ok("viewer left", !!s);

// 8. results: times the phones report (phase 3's race server will judge them), XP by place
mA = sa.mark();
sb.send(OP.FINISH, { ms: 91234 });
sa.send(OP.FINISH, { ms: 90000 });
s = await sa.state(b => b.phase === 2, 3000, mA);
ok("results", s && s.body.results.length === 2 && s.body.results[0].id === A.pid && s.body.results[0].pos === 1 && s.body.results[1].ms === 91234, s && s.body);
ok("xp", s && s.body.results[0].xp === 110 && s.body.results[1].xp === 50, s && s.body.results);
ok("ready cleared", s && s.body.seats.every(x => x.r === 0), s && s.body);
mA = sa.mark();
sb.send(OP.AGAIN, {});
await sleep(400);
ok("guest can't restart", sa.got.slice(mA).every(m => m.op !== 100 || m.body.phase === 2));
sa.send(OP.AGAIN, {});
s = await sa.state(b => b.phase === 0, 3000, mA);
ok("back to lobby", !!s);

// 9. a friends-only room: never listed, joined only with its code
const sc = await sock(C), sd = await sock(D);
const pm = await rpc(C, "mp_room_create", { name: "Friends only", track: 1, laps: 3, max: 12, priv: true, ghost: false });
ok("private create", pm.ok, pm);
await sc.join(pm.id);
await sc.state();
await sleep(2100);
ok("private not listed", !(await rpc(D, "mp_rooms")).rooms.some(r => r.id === pm.id));
j = await sd.join(pm.id);
ok("no code, no entry", j.error && /code/.test(j.error.message), j);
const bad = await rpc(D, "mp_room_code", { code: "ZZZZZZ" });
ok("wrong code", !bad.ok && bad.why === "code", bad);
const found = await rpc(D, "mp_room_code", { code: pm.code.toLowerCase() });
ok("code finds room", found.ok && found.id === pm.id, found);
j = await sd.join(found.id, { code: pm.code });
ok("code lets in", !!j.match, j);
let mD = sd.mark();
sd.send(OP.GHOST, { g: 1 });
await sleep(400);
ok("ghost off in this room", !sd.got.slice(mD).some(m => m.op === 100 && seat(m.body, D) && seat(m.body, D).g === 1));

// 10. kick: the host removes D, who can't come back
mD = sd.mark();
let mC = sc.mark();
sd.send(OP.KICK, { id: C.pid });
await sleep(300);
sc.send(OP.KICK, { id: D.pid });
note = await sd.next(m => m.op === OP.NOTE, 3000, mD);
ok("kicked note", note && note.body.why === "kicked", note);
s = await sc.state(b => b.seats.length === 1, 3000, mC);
ok("kicked out", !!s);
await sleep(300);
j = await sd.join(pm.id, { code: pm.code });
ok("kicked stays out", j.error && /kicked/.test(j.error.message), j);

// 11. invites: a driver in the room sends one; the friend gets it live and can enter a friends-only room
const se = await sock(E);
let inv = await rpc(D, "mp_room_invite", { room: pm.id, to: E.pid });
ok("only from inside", !inv.ok && inv.why === "notin", inv);
inv = await rpc(C, "mp_room_invite", { room: pm.id, to: "1234" });
ok("bad player id", !inv.ok && inv.why === "player", inv);
inv = await rpc(C, "mp_room_invite", { room: pm.id, to: E.pid });
ok("invite sent", inv.ok, inv);
const n = await (async () => { for (let i = 0; i < 100 && !se.notes.length; i++) await sleep(30); return se.notes[0]; })();
const nc = n && JSON.parse(n.content);
ok("invite arrives", n && n.code === 110 && nc.room === pm.id && nc.from === C.name && nc.code === pm.code, n);
j = await se.join(pm.id);
ok("invited enters", !!j.match, j);
await se.leave();

// 12. a dropped connection keeps the seat; leaving on purpose frees it; the host role moves on
mA = sa.mark();
sb.close();
s = await sa.state(b => seat(b, B) && seat(b, B).away === 1, 4000, mA);
ok("dropped keeps seat", !!s, s && s.body);
const sb2 = await sock(B);
mA = sa.mark();
j = await sb2.join(made.id);
ok("rejoin", !!j.match, j);
s = await sa.state(b => seat(b, B) && seat(b, B).away === 0, 3000, mA);
ok("same seat back", s && seat(s.body, B).grid === 1, s && s.body);
let mB2 = sb2.mark();
await sa.leave();
s = await sb2.state(b => b.seats.length === 1, 3000, mB2);
ok("host moves on", s && s.body.host === B.pid, s && s.body);
const hostLine = await sb2.next(m => m.op === OP.LINE && m.body.t === B.name + " is the host now", 3000, mB2);
ok("host line", !!hostLine);

// 13. full rooms refuse; quick join fills the fullest room with space
const full = await rpc(bots[5], "mp_room_create", { name: "Small", track: 0, laps: 3, max: 8 });
const fullSocks = [];
for (let i = 5; i < 12; i++) { const k = await sock(bots[i]); fullSocks.push(k); const r = await k.join(full.id); if (!r.match) ok("fill " + i, false, r); }
const extra = await sock(A);
j = await extra.join(full.id);
ok("7 of 8 lets in", !!j.match, j);
await extra.leave();
const nine = bots.slice(0, 2);
const k1 = await sock(nine[0]);
j = await k1.join(full.id);
ok("8th seat", !!j.match, j);
const k2 = await sock(C);
j = await k2.join(full.id);
ok("full refuses", j.error && /full/.test(j.error.message), j);
await k1.leave();
await sleep(2100);
const q = await rpc(D, "mp_quick", { track: 3, tn: "Coast", car: 0 });
ok("quick picks the fullest", q.ok && q.id === full.id && !q.made, q);
await sleep(2100);
const q2 = await rpc(D, "mp_quick", { track: 3, tn: "Coast", car: 0, skip: full.id });
ok("quick skips a room", q2.ok && q2.id !== full.id, q2);

// 14. the client's own match calls are closed
const lm = await call("GET", "/v2/match?limit=10", { auth: A.bearer });
ok("list matches denied", lm.status !== 200, lm.status);
const mc = await sc.ask({ match_create: {} });
ok("match create denied", !!mc.error, mc);
const cj = await sc.ask({ channel_join: { target: "lobby", type: 1 } });
ok("chat channels denied", !!cj.error, cj);

// 15. the online count falls when sockets close
for (const k of [sa, sb2, sc, sd, se, extra, k1, k2, ...fullSocks]) k.close();
await sleep(3500);
const st2 = await rpc(A, "mp_stats");
ok("online falls", st2.ok && st2.online < st1.online, [st1, st2]);

// 16. (--long) an empty room closes after 30 s, and its code stops working
if (LONG) {
    const lone = await rpc(E, "mp_room_create", { name: "Empty", track: 0 });
    await sleep(36000);
    const gone = await rpc(E, "mp_room_code", { code: lone.code });
    ok("empty room closes", !gone.ok && gone.why === "code", gone);
}

// 17. (--long) a busy server: 200 robots in 20 rooms, everyone chats and readies at once
if (LONG) {
    const crowd = new Array(200);
    let next = 0;
    await Promise.all(Array.from({ length: 20 }, async () => { while (next < 200) { const i = next++; crowd[i] = await robot(`r${i}_${tag}`); } }));
    const rooms = [];
    for (let r = 0; r < 20; r++) rooms.push((await rpc(crowd[r * 10], "mp_room_create", { name: "Load " + r, track: r % 5, max: 12 })).id);
    const ks = await Promise.all(crowd.map(w => new Sock(w).open()));
    const t0 = Date.now();
    const joins = await Promise.all(ks.map((k, i) => k.join(rooms[Math.floor(i / 10)])));
    const joinMs = Date.now() - t0;
    ok("crowd joins", joins.every(x => x.match), joins.filter(x => !x.match).slice(0, 3));
    await sleep(500);
    const marks = ks.map(k => k.mark());
    const t1 = Date.now();
    ks.forEach((k, i) => k.send(OP.CHAT, { t: "hello from " + i }));
    const lat = [];
    await Promise.all(ks.map(async (k, i) => {
        const got = await k.next(m => m.op === OP.LINE && m.body.s === 0 && /hello from/.test(m.body.t), 5000, marks[i]);
        if (got) lat.push(got.at - t1);
    }));
    lat.sort((a, b) => a - b);
    ok("crowd chat arrives", lat.length === 200, lat.length);
    console.log(`busy: 200 joins in ${joinMs} ms; first chat line p50 ${lat[100]} ms, p95 ${lat[190]} ms`);
    ks.forEach(k => k.close());
}

// 12. game versions (MpRoomsNet.Proto): a room made by one build refuses a phone with another, and lets the same in
{
    const pv = await rpc(E, "mp_room_create", { name: "Version 1", track: 1, laps: 3, max: 4, priv: true, ghost: true, proto: 1 });
    ok("versioned create", pv.ok, pv);
    const se = await sock(E);
    ok("maker joins with its version", !!(await se.join(pv.id, { proto: "1" })).match);
    const sOld = await sock(A);
    const jo = await sOld.join(pv.id, { code: pv.code });
    ok("older build refused (version)", !jo.match && jo.error && /version/.test(jo.error.message), jo);
    const jn = await sOld.join(pv.id, { code: pv.code, proto: "2" });
    ok("newer build refused (version)", !jn.match && jn.error && /version/.test(jn.error.message), jn);
    const js = await sOld.join(pv.id, { code: pv.code, proto: "1" });
    ok("same version joins", !!js.match, js);
    // the lights wait for every racer's track (op 10); one still loading holds them, the last one in brings them to 10 s
    sOld.send(OP.READY, { r: 1 });
    await sleep(300);
    let mE = se.mark();
    se.send(OP.START, {});
    const g = await se.next(m => m.op === OP.GO, 3000, mE);
    ok("versioned room waits for loading", g && g.body.at - Date.now() > 30000, g && g.body);
    mE = se.mark();
    se.send(OP.LOADED, {});
    ok("one loaded: still waiting", !(await se.next(m => m.op === OP.RETIME, 1500, mE)));
    sOld.send(OP.LOADED, {});
    const rt = await se.next(m => m.op === OP.RETIME, 3000, mE);
    ok("all loaded: lights in 10 s", rt && rt.body.at - Date.now() > 8000 && rt.body.at - Date.now() <= 10500, rt && rt.body);
    sOld.close(); se.close();
}

console.log(fails ? `rooms: ${fails} of ${checks} FAILED` : `rooms: all ${checks} passed`);
process.exit(fails ? 1 : 0);
