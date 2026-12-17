// settings.mjs: settings on the account (settings.ts) against a local server.
//   node test/settings.mjs [base url] [server key]
import crypto from "node:crypto";
const BASE = process.argv[2] || "http://127.0.0.1:7350";
const KEY = process.argv[3] || "local-test-key";
let fails = 0, checks = 0;
function ok(what, cond, detail) { checks++; if (!cond) { fails++; console.log(`FAIL ${what}${detail !== undefined ? ": " + JSON.stringify(detail) : ""}`); } }
const basic = "Basic " + Buffer.from(KEY + ":").toString("base64");
let ipSeq = Math.floor(Math.random() * 60000);
const freshIp = () => { ipSeq++; return `10.${220 + ((ipSeq >> 16) & 15)}.${(ipSeq >> 8) & 255}.${ipSeq & 255}`; };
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
async function device() {
    const r = await call("POST", "/v2/account/authenticate/device?create=true", { body: { id: crypto.randomUUID() }, ip: freshIp() });
    if (r.status !== 200) throw new Error("sign-in " + JSON.stringify(r));
    return { bearer: "Bearer " + r.json.token };
}

const a = await device(), b = await device(), c = await device();
let r = await rpc(a, "mp_settings");
ok("nothing saved yet", r.ok && r.t === 0 && JSON.stringify(r.v) === "{}", r);
const v = { tilt: 1, steerGain: 82.5, volMaster: 0.7, units: 0, "hudMapMode2": 2, name: "x" };
const t0 = Date.now();
r = await rpc(a, "mp_settings_set", { v });
ok("save", r.ok && r.t >= t0 - 5000, r);
const t1 = r.t;
r = await rpc(a, "mp_settings");
ok("load back", r.ok && r.t === t1 && JSON.stringify(r.v) === JSON.stringify(v), r);
ok("other player sees only their own", (await rpc(b, "mp_settings")).t === 0);
await new Promise(res => setTimeout(res, 20));
r = await rpc(a, "mp_settings_set", { v: { tilt: 0 } });
const r2 = await rpc(a, "mp_settings");
ok("a new save replaces the old", r.ok && r2.t === r.t && r2.t >= t1 && JSON.stringify(r2.v) === '{"tilt":0}', r2);
// bad shapes are refused and keep the saved copy
const many = {}; for (let i = 0; i < 151; i++) many["k" + i] = i;
const big = {}; for (let i = 0; i < 120; i++) big["key_number_" + i] = "x".repeat(60);
for (const [what, bad] of [["missing", undefined], ["array", [1, 2]], ["nested", { a: { b: 1 } }], ["bool", { a: true }],
    ["null value", { a: null }], ["long string", { a: "x".repeat(65) }], ["bad key", { "a b": 1 }], ["long key", { ["k".repeat(33)]: 1 }],
    ["too many keys", many], ["too big", big], ["string", "tilt=1"]]) {
    const x = await rpc(c, "mp_settings_set", bad === undefined ? {} : { v: bad });
    ok("refused " + what, x.ok === false && x.why === "bad", x);
}
ok("refusals save nothing", (await rpc(c, "mp_settings")).t === 0);
ok("a's copy kept", JSON.stringify((await rpc(a, "mp_settings")).v) === '{"tilt":0}');
ok("bad body", (await rpc(a, "mp_settings_set", "not json")).ok === false);
// no session: refused
const ns = await call("POST", "/v2/rpc/mp_settings", { body: JSON.stringify("{}") });
ok("no session refused", ns.status !== 200, ns.status);
// the rate limit: 12 a minute
let rate = false;
for (let i = 0; i < 14; i++) if ((await rpc(b, "mp_settings_set", { v: { i } })).why === "rate") rate = true;
ok("rate limited", rate);
// deleting the account deletes its settings (FK cascade)
const del = await call("DELETE", "/v2/account", { auth: a.bearer });
ok("account deleted", del.status === 200, del.status);
console.log(fails ? `settings: ${fails} of ${checks} FAILED` : `settings: all ${checks} passed`);
process.exit(fails ? 1 : 0);
