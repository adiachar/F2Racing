// placeholder.mjs: the placeholder drivers (placeholder.ts) against a local server started with them on (the
// default). With --gone: a server started with PLACEHOLDERS=0 has none left.
//   node test/placeholder.mjs [base url] [server key] [--gone] [base url] [server key]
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



const NAMES = ["Kavi_Rane", "Tomas.V", "Lia_Moreno", "Sanjay_GP", "Yuki.T", "Oskar_N", "Ravi.F1", "Elena_K", "Jayden.R", "Priya_S", "Marco.B", "Noor_A"];
const me = await robot("Plc" + tag);
let r;
if (process.argv.includes("--gone")) {
    let found = 0;
    for (const n of NAMES) { r = await rpc(me, "mp_player_search", { q: n }); if (r.ok && r.rows.some(x => x.n === n)) found++; }
    ok("all removed", found === 0, found);
} else {
    const ids = [];
    for (const n of NAMES) {
        r = await rpc(me, "mp_player_search", { q: n });
        const row = r.ok ? r.rows.find(x => x.n === n) : null;
        ok(n + " found", !!row, r);
        if (!row) continue;
        ok(n + " offline", row.on === 0, row);
        ok(n + " unranked", row.t === -1, row);
        ids.push(row.id);
        await new Promise(res => setTimeout(res, 120));
    }
    r = await rpc(me, "mp_card", { id: ids[11] });
    ok("card looks real", r.ok && r.n === "Noor_A" && r.level === 46 && r.races === 164 && r.bg === 3 && r.on === 0 && r.closed === 1 && r.rank === null, r);
    r = await rpc(me, "mp_card", { id: ids[0] });
    ok("level 4 card", r.ok && r.level === 4 && r.closed === 1, r);
    ok("no friend request", (await rpc(me, "mp_friend_add", { id: ids[3] })).why === "closed");
    ok("no invite", ["closed"].includes((await rpc(me, "mp_room_invite", { room: "x", to: ids[3] })).why));
    r = await rpc(me, "mp_online_list", {});
    ok("never in the online list", r.ok && !r.rows.some(x => NAMES.includes(x.n)), r.rows && r.rows.map(x => x.n));
    r = await rpc(me, "mp_rank_board", { scope: "world" });
    ok("not on the ranked board", r.ok && !r.rows.some(x => NAMES.includes(x.n)), r.rows && r.rows.map(x => x.n));
    // custom sign-in (their account kind) is closed to the game
    const cs = await call("POST", "/v2/account/authenticate/custom?create=false", { body: { id: "f2-placeholder-1" }, ip: freshIp() });
    ok("nobody can sign in as one", cs.status !== 200, cs.status);
}
console.log(fails ? `${fails} of ${checks} checks FAILED` : `placeholder: all ${checks} passed`);
process.exit(fails ? 1 : 0);
