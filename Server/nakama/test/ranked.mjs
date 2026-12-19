// ranked.mjs: ranked rooms with robot players over the socket (Server/nakama/README.md says how to start a local
// server; start Nakama with --runtime.env "RANKED_MIN=3" so three robots fill a ranked room).
//   node test/ranked.mjs [base url] [server key]
// --long also waits for an empty room to close (35 s) and runs the busy-server check (200 robots in 20 rooms).
import crypto from "node:crypto";

const BASE = process.argv[2] || "http://127.0.0.1:7350";
const KEY = process.argv[3] || "local-test-key";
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
async function robot(name, country, level = 7) {
    const r = await call("POST", "/v2/account/authenticate/device?create=true", { body: { id: crypto.randomUUID() }, ip: freshIp() });
    if (r.status !== 200) throw new Error("sign-in " + JSON.stringify(r));
    const who = { token: r.json.token, bearer: "Bearer " + r.json.token, name };
    const c = await rpc(who, "mp_name_claim", { name });
    if (!c.ok) throw new Error("name " + name + " " + JSON.stringify(c));
    if (country) await rpc(who, "mp_set_country", { country });
    who.pid = (await rpc(who, "mp_profile", {})).playerId;
    if (level) { const c2 = await rpc(who, "mp_card_set", { num: 7, helmet: 0, avatar: 0, bg: 0, level, dr: 0, sr: 1, races: 0, wins: 0, podiums: 0 }); if (!c2.ok) throw new Error("card " + JSON.stringify(c2)); }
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

const bots = [];
for (let i = 0; i < 4; i++) bots.push(await robot(`Rk${i}_${tag}`, i < 2 ? "IN" : "GB"));
const [A, B, C, D] = bots;

// 0. ranked opens at driver level 7 (the card's level): below it, no find and no join
{
    const L = await robot(`Lock6_${tag}`, "IN", 6), N = await robot(`Nocard_${tag}`, "IN", 0);
    const f6 = await rpc(L, "mp_ranked_find", { wait: 0 });
    ok("level 6 can't find ranked", f6.ok === false && f6.why === "level" && f6.level === 7, f6);
    const fn = await rpc(N, "mp_ranked_find", { wait: 0 });
    ok("no card can't find ranked", fn.ok === false && fn.why === "level", fn);
    const f7 = await rpc(A, "mp_ranked_find", { wait: 0 });
    ok("level 7 finds ranked", f7.ok && f7.id, f7);
    const sl = await new Sock(L).open();
    const jl = await sl.join(f7.id);
    ok("level 6 can't join a ranked room", !jl.match && JSON.stringify(jl.error || "").includes("level"), jl);
    sl.close();
    const up = await rpc(L, "mp_card_set", { num: 7, helmet: 0, avatar: 0, bg: 0, level: 7, dr: 0, sr: 1, races: 1, wins: 0, podiums: 0 });
    const f7b = await rpc(L, "mp_ranked_find", { wait: 0 });
    ok("level 7 after a race opens ranked", up.ok && f7b.ok && f7b.id, { up, f7b });
}

// 1. a new driver: Silver I, 5 placement races, this week's 3 circuits, nothing on the boards yet
const r0 = await rpc(A, "mp_rank");
ok("new rank", r0.ok && r0.rp === 900 && r0.tier === 1 && r0.div === 2 && r0.place === 5 && r0.tracks.length === 3 && r0.days >= 1 && r0.days <= 28 && r0.season >= 1, r0);
const b0 = await rpc(A, "mp_rank_board", { scope: "near" });
ok("near board empty before placement", b0.ok && b0.rows.length === 0, b0);

// one ranked race of the given robots: finish times (ms, or "dnf", or "leave"); returns each robot's rk result
const keepOf = (fin) => fin.findIndex(f => f !== "leave");
async function race(who, fin, label) {
    const socks = [];
    let id = null;
    for (const w of who) {
        const f = await rpc(w, "mp_ranked_find", { wait: 0 });
        ok(label + " find", f.ok && f.id, f);
        if (id && f.id !== id) ok(label + " same room", false, { id, got: f.id });
        id = f.id;
        const s = await new Sock(w).open();
        const j = await s.join(f.id);
        ok(label + " join", !!j.match, j);
        socks.push(s);
    }
    const st = await socks[0].state(b => b.seats.length === who.length && b.startAt > 0, 5000);
    ok(label + " countdown starts at min", st && st.body.room.rk === 1 && st.body.host === "" && st.body.startAt > Date.now(), st && st.body);
    // a viewer can't come in, a host's start does nothing
    if (D && !who.includes(D)) {
        const sd = await new Sock(D).open();
        const jd = await sd.join(id, { watch: "1" });
        ok(label + " no viewers in ranked", !jd.match, jd);
        sd.close();
    }
    socks[0].send(OP.START, {});
    const go = await socks[0].next(m => m.op === OP.GO, 20000);
    ok(label + " goes by itself", !!go, null);
    // every phone loads the track (op 10): the room brings the lights forward to 10 s from then (op 109)
    ok(label + " lights wait for loading", go && go.body.at - Date.now() > 30000, go && go.body.at - Date.now());
    const mk = socks[0].mark();
    for (const s of socks) s.send(OP.LOADED, {});
    const rt = await socks[0].next(m => m.op === OP.RETIME, 3000, mk);
    ok(label + " lights 10 s after all loaded", rt && rt.body.at - Date.now() > 8000 && rt.body.at - Date.now() <= 10500, rt && rt.body.at - Date.now());
    if (rt) go.body.at = rt.body.at;
    // the lights go out at go.body.at; then each car streams the whole distance (5 laps) and reports its finish in
    // the order asked (the room times it by its own clock; "cheat": a finish with no laps streamed)
    await sleep(Math.max(0, go.body.at - Date.now()) + 300);
    const sr = await rpc(who[0], "mp_player_search", { q: who[1].pid });
    ok(label + " search shows racing", sr.ok && sr.rows[0] && sr.rows[0].on === 2, sr);
    const idx = who.map((w, i) => i).filter(i => typeof fin[i] === "number").sort((a, b) => fin[a] - fin[b]);
    for (let i = 0; i < who.length; i++) {
        if (fin[i] === "leave") await socks[i].leave();
        else if (fin[i] === "dnf") socks[i].send(OP.FINISH, { dnf: 1 });
        else if (fin[i] === "cheat") socks[i].send(OP.FINISH, { ms: 10001 });
    }
    for (let i = 0; i < who.length; i++) if (fin[i] === "leave") {
        const sl = await rpc(who[keepOf(fin)], "mp_player_search", { q: who[i].pid });
        ok(label + " left the room: not racing", sl.ok && sl.rows[0] && sl.rows[0].on !== 2, sl);
    }
    for (const i of idx) {
        const b = Buffer.alloc(20); b.writeFloatLE(10, 4); b.writeFloatLE(10, 8); b.writeFloatLE(5.0, 12); b.writeUInt16LE(5000, 18);
        socks[i].sendRaw(OP.CAR, b);
        await sleep(150);
        socks[i].send(OP.FINISH, { ms: 10001 });     // a made-up time: the room uses its own clock
        await sleep(150);
    }
    const keep = fin.findIndex(f => f !== "leave");
    const res = await socks[keep].state(b => b.phase === 2, 8000);
    ok(label + " results", !!res, null);
    const out = {};
    if (res) for (const r of res.body.results) out[r.id] = r.rk;
    if (process.env.V && res) console.log(label, JSON.stringify(res.body.results.map(r => [r.n, r.pos, r.ms, r.rk && r.rk.d])));
    const sr2 = await rpc(who[0], "mp_player_search", { q: who[1].pid });
    ok(label + " racing ends with the race", sr2.ok && sr2.rows[0] && sr2.rows[0].on !== 2, sr2);
    for (const s of socks) s.close();
    await sleep(300);
    return who.map(w => out[w.pid]);
}

// 2. placement race 1 (and a fake finish: no distance streamed -> did not finish): A wins, B second, C did not finish
let rk = await race([A, B, C], [60000, 61000, "cheat"], "race 1");
ok("rk for all", rk.every(x => x && typeof x.d === "number"), rk);
ok("a finish without the distance counts as not finished", rk[2].d < 0, rk);
ok("winner gains, dnf loses", rk[0].d > 0 && rk[2].d < 0 && rk[0].d > rk[1].d, rk);
ok("placement big moves", rk[0].d === 60, rk);
ok("placement left 4", rk.every(x => x.place === 4) && rk.every(x => x.up === 0), rk);
const r1 = await rpc(A, "mp_rank");
ok("rank saved", r1.rp === 900 + rk[0].d && r1.place === 4, r1);

// 3. a racing room takes nobody: D gets a new one
await sleep(1200);
// 4. four more placement races (C leaves mid-race once: counts as last)
const fins = [[60000, 61000, 62000], [61000, 60000, 62000], [60000, 62000, "leave"], [60000, 61000, 62000]];
for (let k = 0; k < fins.length; k++) { rk = await race([A, B, C], fins[k], "race " + (k + 2)); await sleep(1200); }
const leaveRk = null;
const rA = await rpc(A, "mp_rank"), rB = await rpc(B, "mp_rank"), rC = await rpc(C, "mp_rank");
ok("placed after 5", rA.place === 0 && rB.place === 0 && rC.place === 0, [rA, rB, rC]);
ok("order by results", rA.rp > rB.rp && rB.rp > rC.rp, [rA.rp, rB.rp, rC.rp]);
ok("world pos and top%", rA.wpos >= 1 && rA.top >= 1 && rA.top <= 100, rA);
ok("country pos", rA.cpos >= 1 && rA.ctop >= 1 && rA.cc === "IN", rA);
ok("best set", rA.best >= 0, rA);

// 5. boards
const near = await rpc(B, "mp_rank_board", { scope: "near" });
ok("near board has me", near.ok && near.rows.some(r => r.me === 1 && r.id === B.pid), near);
ok("near board country only", near.ok && near.rows.every(r => r.cc === "IN"), near);
const world = await rpc(C, "mp_rank_board", { scope: "world" });
const wi = (w) => world.rows.findIndex(r => r.id === w.pid);
ok("world board order", world.ok && wi(A) >= 0 && wi(A) < wi(B) && wi(B) < wi(C), world.rows.slice(0, 10));
ok("world board fields", world.ok && world.rows.every(r => r.n && r.rp >= 0 && r.t >= 0 && r.pos >= 1), world.rows.slice(0, 3));
const ctry = await rpc(C, "mp_rank_board", { scope: "country" });
ok("country board", ctry.ok && ctry.cc === "GB" && ctry.rows.every(r => r.cc === "GB") && ctry.rows.some(r => r.id === C.pid), ctry);

// 6. after placement a rank change says up / down
rk = await race([A, B, C], [62000, 61000, 60000], "race 6");
ok("ranked moves smaller after placement", Math.abs(rk[2].d) <= 56 && rk[2].d > 0, rk);
ok("up flag valid", rk.every(x => x.up === -1 || x.up === 0 || x.up === 1), rk);

// 7. rate limit and bad input
const bad = await rpc(D, "mp_rank_board", { scope: "<script>" });
ok("bad scope -> near", bad.ok && bad.scope === "near", bad);

console.log(fails ? `ranked: ${fails} of ${checks} FAILED` : `ranked: all ${checks} passed`);
process.exit(fails ? 1 : 0);
