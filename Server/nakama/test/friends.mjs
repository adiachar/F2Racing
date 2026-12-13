// friends.mjs: friends (friends.ts) against a local server.
//   node test/friends.mjs [base url] [server key]
import crypto from "node:crypto";

const BASE = process.argv[2] || "http://127.0.0.1:7350";
const KEY = process.argv[3] || "local-test-key";
const WS = BASE.replace(/^http/, "ws");
let fails = 0, checks = 0;
function ok(what, cond, detail) { checks++; if (!cond) { fails++; console.log(`FAIL ${what}${detail !== undefined ? ": " + JSON.stringify(detail) : ""}`); } }
const basic = "Basic " + Buffer.from(KEY + ":").toString("base64");
let ipSeq = Math.floor(Math.random() * 60000);
const freshIp = () => { ipSeq++; return `10.${240 + ((ipSeq >> 16) & 7)}.${(ipSeq >> 8) & 255}.${ipSeq & 255}`; };
const sleep = (ms) => new Promise(r => setTimeout(r, ms));
const tag = crypto.randomBytes(3).toString("hex").replace(/[0-9]/g, c => "abcdefghij"[c]);

async function call(method, p, { auth, body, ip } = {}) {
    const headers = { "Content-Type": "application/json", Authorization: auth || basic };
    if (ip) headers["X-Forwarded-For"] = ip;
    const r = await fetch(BASE + p, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
    const text = await r.text();
    let json = null; try { json = JSON.parse(text); } catch { json = text; }
    return { status: r.status, json };
}
async function rpc(who, id, payload) {
    const r = await call("POST", "/v2/rpc/" + id, { auth: who.bearer, body: JSON.stringify(payload || {}) });
    return r.status === 200 ? JSON.parse(r.json.payload) : { httpStatus: r.status, error: r.json };
}
async function robot(name) {
    const r = await call("POST", "/v2/account/authenticate/device?create=true", { body: { id: crypto.randomUUID() }, ip: freshIp() });
    if (r.status !== 200) throw new Error("sign-in " + JSON.stringify(r));
    const who = { token: r.json.token, bearer: "Bearer " + r.json.token, name };
    if (name) {
        const c = await rpc(who, "mp_name_claim", { name });
        if (!c.ok) throw new Error("name " + name + " " + JSON.stringify(c));
        await rpc(who, "mp_set_country", { country: "IN" });
    }
    who.pid = (await rpc(who, "mp_profile", {})).playerId;
    return who;
}
// a socket that says hello (that is what puts a driver online)
async function online(who, hello) {
    const ws = new WebSocket(`${WS}/ws?lang=en&status=false&format=json&token=${encodeURIComponent(who.token)}`);
    await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
    let cid = 0; const wait = new Map();
    ws.onmessage = (ev) => { const m = JSON.parse(ev.data); if (m.cid && wait.has(m.cid)) { wait.get(m.cid)(m); wait.delete(m.cid); } };
    const c = String(++cid);
    const r = await new Promise((res) => { wait.set(c, res); ws.send(JSON.stringify({ cid: c, rpc: { id: "mp_hello", payload: JSON.stringify(hello || {}) } })); });
    who.ws = ws;
    return JSON.parse(r.rpc.payload);
}


const A = await robot("Frd" + tag + "A"), B = await robot("Frd" + tag + "B"), C = await robot("Frd" + tag + "C");
let r;
const fsOf = async (who, other) => (await rpc(who, "mp_card", { id: other.pid })).fs;

ok("starts as none", await fsOf(A, B) === -1);
ok("self refused", (await rpc(A, "mp_friend_add", { id: A.pid })).why === "self");
ok("unknown player", (await rpc(A, "mp_friend_add", { id: "1000000001" })).why === "player");
r = await rpc(A, "mp_friend_add", { id: B.pid });
ok("request sent", r.ok && r.fs === 1, r);
ok("again is the same", (await rpc(A, "mp_friend_add", { id: B.pid })).fs === 1);
ok("B sees it received", await fsOf(B, A) === 2);
r = await rpc(B, "mp_friends", {});
ok("B's list: one ask", r.ok && r.asks === 1 && r.rows[0].id === A.pid && r.rows[0].fs === 2, r);
r = await rpc(B, "mp_player_search", { q: A.pid });
ok("search row has fs", r.ok && r.rows[0].fs === 2, r);
// accept
r = await rpc(B, "mp_friend_add", { id: A.pid });
ok("accept = friends", r.ok && r.fs === 0, r);
ok("A sees friends", await fsOf(A, B) === 0);
r = await rpc(A, "mp_friends", {});
ok("A's list", r.ok && r.rows.length === 1 && r.rows[0].fs === 0 && r.asks === 0, r);
// online friends count and order
await online(B);
r = await rpc(A, "mp_friends", {});
ok("friend online", r.ok && r.online === 1 && r.rows[0].on === 1, r);
// decline
await rpc(C, "mp_friend_add", { id: A.pid });
r = await rpc(A, "mp_friends", {});
ok("ask first in the list", r.ok && r.rows[0].id === C.pid && r.rows[0].fs === 2 && r.asks === 1, r.rows);
r = await rpc(A, "mp_friend_remove", { id: C.pid });
ok("decline", r.ok && r.fs === -1, r);
ok("C sees none", await fsOf(C, A) === -1);
// take back a request
await rpc(C, "mp_friend_add", { id: B.pid });
await rpc(C, "mp_friend_remove", { id: B.pid });
ok("taken back", await fsOf(B, C) === -1);
// unfriend
await rpc(B, "mp_friend_remove", { id: A.pid });
ok("unfriended both ways", await fsOf(A, B) === -1 && await fsOf(B, A) === -1);
// Nakama's own friend calls are closed
const raw = await call("POST", "/v2/friend?ids=" + "00000000-0000-0000-0000-000000000000", { auth: A.bearer });
ok("direct add refused", raw.status !== 200, raw.status);
const rawDel = await call("DELETE", "/v2/friend?ids=" + "00000000-0000-0000-0000-000000000000", { auth: A.bearer });
ok("direct delete refused", rawDel.status !== 200, rawDel.status);
// too many asks to one player
const D = await robot("Frd" + tag + "D");
let sent = 0;
for (let i = 0; i < 3; i++) { const x = await robot("Frd" + tag + "x" + i); if ((await rpc(x, "mp_friend_add", { id: D.pid })).fs === 1) sent++; }
ok("several can ask", sent === 3, sent);
// rate limit
let refused = 0;
for (let i = 0; i < 25; i++) if ((await rpc(C, "mp_friend_add", { id: D.pid })).why === "rate") refused++;
ok("rate limit", refused >= 3, refused);

if (B.ws) B.ws.close();
console.log(fails ? `${fails} of ${checks} checks FAILED` : `friends: all ${checks} passed`);
process.exit(fails ? 1 : 0);
