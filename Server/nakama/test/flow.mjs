// flow.mjs: the backend end to end for the new parts (card, search, friends, presence): duplicate and simultaneous
// requests, bad or old sessions, account deletion cleaning up after itself. Against a local server.
//   node test/flow.mjs [base url] [server key]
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
    const who = { token: r.json.token, bearer: "Bearer " + r.json.token, name, refresh: r.json.refresh_token };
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
    const say = async (h) => {
        const c = String(++cid);
        const r = await new Promise((res) => { wait.set(c, res); ws.send(JSON.stringify({ cid: c, rpc: { id: "mp_hello", payload: JSON.stringify(h || {}) } })); });
        return JSON.parse(r.rpc.payload);
    };
    who.ws = ws; who.hello = say;
    return say(hello);
}


import { execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "flow-"));
const jpgFile = path.join(tmp, "p.jpg");
execFileSync("ffmpeg", ["-loglevel", "error", "-y", "-f", "lavfi", "-i", "testsrc=size=128x128", "-frames:v", "1", "-q:v", "5", jpgFile]);
const jpg = fs.readFileSync(jpgFile).toString("base64");

const A = await robot("Flw" + tag + "A"), B = await robot("Flw" + tag + "B"), C = await robot("Flw" + tag + "C");
let r;

// 1. no session, a garbage session: every new RPC refuses
for (const id of ["mp_card", "mp_card_set", "mp_card_photo_set", "mp_player_search", "mp_online_list", "mp_friends", "mp_friend_add", "mp_friend_remove", "mp_card_report"]) {
    ok(id + " without a session", (await call("POST", "/v2/rpc/" + id, { body: "{}" })).status === 401);
    ok(id + " with a bad session", (await call("POST", "/v2/rpc/" + id, { auth: "Bearer x.y.z", body: "{}" })).status === 401);
}
// a refreshed session keeps working on the new RPCs
const ref = await call("POST", "/v2/account/session/refresh", { body: { token: A.refresh || "" } });
if (A.refresh) ok("refreshed session works", ref.status === 200 && (await rpc({ bearer: "Bearer " + ref.json.token }, "mp_friends", {})).ok);

// 2. bad bodies never crash a call
for (const body of ["", "null", "[]", "{\"id\":{}}", "{\"q\":12}", "not json"]) {
    for (const id of ["mp_card", "mp_player_search", "mp_friend_add", "mp_card_set", "mp_card_photo_set"]) {
        const x = await call("POST", "/v2/rpc/" + id, { auth: A.bearer, body: JSON.stringify(body) });
        ok(id + " with " + body + " answers", x.status === 200 || x.status === 400, x.status);
    }
    await sleep(150);
}
await sleep(10500);   // past the rate windows used above

// 3. the same request twice, and two at once
const look = { num: 7, helmet: 0, avatar: 1, bg: 0, level: 3, dr: 1100, sr: 3, races: 5, wins: 1, podiums: 2 };
r = await Promise.all([rpc(A, "mp_card_set", look), rpc(A, "mp_card_set", look)]);
ok("same card twice at once", r.every(x => x.ok), r);
r = await Promise.all([rpc(A, "mp_card_set", { ...look, races: 6 }), rpc(A, "mp_card_set", { ...look, races: 4 })]);
const card = await rpc(B, "mp_card", { id: A.pid });
ok("a lower save racing a higher one never wins", card.races === 6, { r, races: card.races });
// photo day limit holds against uploads at once
r = await Promise.all([1, 2, 3, 4, 5].map(() => rpc(C, "mp_card_photo_set", { jpg })));
ok("5 photos at once: 3 saved", r.filter(x => x.ok).length === 3 && r.filter(x => x.why === "day").length === 2, r);
// friend requests both ways at the same moment end as friends
r = await Promise.all([rpc(A, "mp_friend_add", { id: B.pid }), rpc(B, "mp_friend_add", { id: A.pid })]);
const fa = (await rpc(A, "mp_card", { id: B.pid })).fs, fb = (await rpc(B, "mp_card", { id: A.pid })).fs;
ok("asked each other at once: friends", fa === 0 && fb === 0, { r, fa, fb });
r = await Promise.all([rpc(A, "mp_friend_add", { id: B.pid }), rpc(A, "mp_friend_add", { id: B.pid })]);
ok("accept twice: still friends", r.every(x => x.ok && x.fs === 0), r);

// 4. deleting an account takes its card, photo, friends and reports with it
await rpc(B, "mp_friend_add", { id: C.pid });
await rpc(B, "mp_card_report", { id: C.pid });
const del = await call("DELETE", "/v2/account", { auth: C.bearer });
ok("account deleted", del.status === 200, del.status);
ok("its card is gone", (await rpc(B, "mp_card", { id: C.pid })).why === "player");
ok("its photo is gone", (await rpc(B, "mp_card_photo", { id: C.pid })).why !== undefined);
r = await rpc(B, "mp_friends", {});
ok("gone from friends lists", r.ok && !r.rows.some(x => x.id === C.pid) && r.rows.some(x => x.id === A.pid), r.rows);
ok("not found by search", (await rpc(A, "mp_player_search", { q: C.pid })).rows.length === 0);

// 5. a server answer is always JSON with ok (the game reads why)
r = await rpc(A, "mp_friend_add", { id: "123" });
ok("friendly refusal", r.ok === false && r.why === "player", r);

fs.rmSync(tmp, { recursive: true, force: true });
console.log(fails ? `${fails} of ${checks} checks FAILED` : `flow: all ${checks} passed`);
process.exit(fails ? 1 : 0);
