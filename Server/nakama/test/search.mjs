// search.mjs: player search and the online list (search.ts) against a local server.
//   node test/search.mjs [base url] [server key]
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
    const say = async (h) => {
        const c = String(++cid);
        const r = await new Promise((res) => { wait.set(c, res); ws.send(JSON.stringify({ cid: c, rpc: { id: "mp_hello", payload: JSON.stringify(h || {}) } })); });
        return JSON.parse(r.rpc.payload);
    };
    who.ws = ws; who.hello = say;
    return say(hello);
}

// names share a start so a prefix finds them all
const base = "Srch" + tag;
const a = await robot(base + "Ace"), b = await robot(base + "Bo"), c = await robot(base + "Cid"), h = await robot(base + "Hid");
const unnamed = await robot(null);
const me = await robot("Me" + tag);

// offline at first
let r = await rpc(me, "mp_player_search", { q: base });
ok("prefix finds all 4", r.ok && r.rows.length === 4, r);
ok("all offline", r.ok && r.rows.every(x => x.on === 0), r);
ok("row fields", r.ok && r.rows.every(x => /^\d{10}$/.test(x.id) && x.cc === "IN" && x.lv === 1 && x.t === -1 && x.av === 0 && x.ph === 0), r.rows && r.rows[0]);
r = await rpc(me, "mp_player_search", { q: base.toLowerCase() + "BO" });
ok("case-insensitive, exact", r.ok && r.rows.length === 1 && r.rows[0].n === b.name, r);
r = await rpc(me, "mp_player_search", { q: a.pid });
ok("by Player ID", r.ok && r.rows.length === 1 && r.rows[0].n === a.name, r);
r = await rpc(me, "mp_player_search", { q: a.pid.slice(0, 3) + " " + a.pid.slice(3, 6) + "-" + a.pid.slice(6) });
ok("by spaced Player ID", r.ok && r.rows.length === 1 && r.rows[0].id === a.pid, r);
r = await rpc(me, "mp_player_search", { q: unnamed.pid });
ok("a player with no name is not shown", r.ok && r.rows.length === 0, r);
ok("one letter refused", (await rpc(me, "mp_player_search", { q: "S" })).why === "short");
ok("wildcards refused", (await rpc(me, "mp_player_search", { q: "%%" })).why === "short");
r = await rpc(me, "mp_player_search", { q: "Srch" + tag + "_" });
ok("underscore is not a wildcard", r.ok, r);
r = await rpc(me, "mp_player_search", { q: "zzzz" + tag });
ok("nothing found", r.ok && r.rows.length === 0, r);

// online: a and c say hello, h says hello hidden
await online(a); await online(c); await online(h, { hide: true });
r = await rpc(me, "mp_player_search", { q: base });
const on = Object.fromEntries(r.rows.map(x => [x.n, x.on]));
ok("online shown", on[a.name] === 1 && on[c.name] === 1 && on[b.name] === 0, on);
ok("appear offline", on[h.name] === 0, on);
ok("online first", r.rows[0].on === 1 && r.rows[1].on === 1, r.rows.map(x => x.on));
await sleep(10500);                                   // the online list is cached for 10 s
r = await rpc(me, "mp_online_list", {});
const names = r.ok ? r.rows.map(x => x.n) : [];
ok("online list has a and c", r.ok && names.includes(a.name) && names.includes(c.name), r);
ok("online list hides h and offline b", r.ok && !names.includes(h.name) && !names.includes(b.name), names);
ok("online count", r.ok && r.online >= 2, r.online);
r = await rpc(a, "mp_online_list", {});
ok("not listed to myself", r.ok && !r.rows.some(x => x.n === a.name), r);
// the game in the background: offline until it says hello again
await c.hello({ away: true });
r = await rpc(me, "mp_player_search", { q: c.pid });
ok("background = offline", r.ok && r.rows[0].on === 0, r);
await sleep(10500);
r = await rpc(me, "mp_online_list", {});
ok("background not in online list", r.ok && !r.rows.some(x => x.n === c.name), r.rows.map(x => x.n));
await c.hello({});
r = await rpc(me, "mp_player_search", { q: c.pid });
ok("back in front = online", r.ok && r.rows[0].on === 1, r);
// appear offline holds while connected, and after a reconnect that says hide again
await h.hello({ hide: true });
r = await rpc(me, "mp_player_search", { q: h.pid });
ok("appear offline holds", r.ok && r.rows[0].on === 0, r);
// a quick drop and reconnect doesn't flicker; a closed app goes offline within the grace
a.ws.close(); await sleep(800);
r = await rpc(me, "mp_player_search", { q: a.pid });
ok("brief drop still online (no flicker)", r.ok && r.rows[0].on === 1, r);
await online(a);
r = await rpc(me, "mp_player_search", { q: a.pid });
ok("reconnected online", r.ok && r.rows[0].on === 1, r);
a.ws.close(); await sleep(13000);
r = await rpc(me, "mp_player_search", { q: a.pid });
ok("closed app offline after the grace", r.ok && r.rows[0].on === 0, r);
// the card a row opens
r = await rpc(me, "mp_card", { id: c.pid });
ok("tap opens the card", r.ok && r.n === c.name, r);
// rate limit
let refused = 0;
for (let i = 0; i < 20; i++) if ((await rpc(b, "mp_player_search", { q: base })).why === "rate") refused++;
ok("rate limit", refused >= 4, refused);

for (const w of [c, h]) w.ws.close();
console.log(fails ? `${fails} of ${checks} checks FAILED` : `search: all ${checks} passed`);
process.exit(fails ? 1 : 0);
