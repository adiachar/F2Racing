// smoke.mjs: robot players against a running Nakama with this module (Server/nakama/README.md says how to start one).
//   node test/smoke.mjs [base url] [server key] [robots]
// Each robot pretends to come from its own address (X-Forwarded-For; only valid without a proxy in front, as here).
import crypto from "node:crypto";

const BASE = process.argv[2] || "http://127.0.0.1:7350";
const KEY = process.argv[3] || "local-test-key";
const ROBOTS = Number(process.argv[4] || 1000);
const GOOGLE_AUD = "test-web-client.apps.googleusercontent.com";

let fails = 0, checks = 0;
function ok(what, cond, detail) { checks++; if (!cond) { fails++; console.log(`FAIL ${what}${detail !== undefined ? ": " + JSON.stringify(detail) : ""}`); } }
const basic = "Basic " + Buffer.from(KEY + ":").toString("base64");
let ipSeq = 0;
const freshIp = () => { ipSeq++; return `10.${(ipSeq >> 16) & 255}.${(ipSeq >> 8) & 255}.${ipSeq & 255}`; };

async function call(method, path, { auth, body, ip } = {}) {
    const headers = { "Content-Type": "application/json", Authorization: auth || basic };
    if (ip) headers["X-Forwarded-For"] = ip;
    const r = await fetch(BASE + path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
    const text = await r.text();
    let json = null; try { json = JSON.parse(text); } catch { json = text; }
    return { status: r.status, json };
}
async function guest(ip, extra = {}) {
    const r = await call("POST", "/v2/account/authenticate/device?create=true", { body: { id: crypto.randomUUID(), ...extra }, ip: ip || freshIp() });
    return r.status === 200 ? { bearer: "Bearer " + r.json.token, refresh: r.json.refresh_token, ip } : { error: r };
}
async function rpc(who, id, payload) {
    const r = await call("POST", "/v2/rpc/" + id, { auth: who.bearer, body: JSON.stringify(payload || {}) });
    return r.status === 200 ? JSON.parse(r.json.payload) : { httpStatus: r.status, error: r.json };
}
async function pool(n, width, fn) {
    const out = new Array(n); let next = 0;
    await Promise.all(Array.from({ length: width }, async () => { while (next < n) { const i = next++; out[i] = await fn(i); } }));
    return out;
}
const pct = (arr, p) => { const s = [...arr].sort((a, b) => a - b); return s[Math.min(s.length - 1, Math.floor(s.length * p))]; };
const tag = crypto.randomBytes(3).toString("hex").replace(/[0-9]/g, c => "abcdefghij"[c]);   // names unique per run

// 1. many guest sign-ups, each gets a unique 10-digit Player ID
let t0 = Date.now();
const robots = await pool(ROBOTS, 25, async () => {
    const g = await guest();
    if (g.error) return g;
    const p = await rpc(g, "mp_profile");
    return { ...g, profile: p };
});
const signUpMs = Date.now() - t0;
const bad = robots.filter(r => r.error || !r.profile || !r.profile.ok);
ok("all sign-ups worked", bad.length === 0, bad.slice(0, 2));
const ids = robots.filter(r => r.profile && r.profile.ok).map(r => r.profile.playerId);
ok("Player IDs are 10 digits", ids.every(id => /^[1-9][0-9]{9}$/.test(id)), ids.find(id => !/^[1-9][0-9]{9}$/.test(id)));
ok("Player IDs unique", new Set(ids).size === ids.length);
ok("new players have no name", robots.every(r => !r.profile || r.profile.name === ""));
console.log(`sign-up: ${ROBOTS} robots in ${signUpMs} ms (${Math.round(ROBOTS * 1000 / signUpMs)} per s, 25 at a time)`);

// 2. the sign-in limit per address
const floodIp = `10.250.${crypto.randomInt(256)}.${crypto.randomInt(256)}`;   // fresh each run: the limit window outlives a run
const flood = await pool(70, 10, () => call("POST", "/v2/account/authenticate/device?create=true", { body: { id: crypto.randomUUID() }, ip: floodIp }));
const refused = flood.filter(r => r.status === 429).length;
// the count is kept without locks, so calls landing at the very same moment can slip a few through: a rate limit,
// not an exact quota
ok("sign-in limit refuses past 60 a minute from one address", refused >= 5 && refused <= 10, { refused });

// 3. name check answers
const [a, b, c, d] = robots;
const chk = async (who, name) => rpc(who, "mp_name_check", { name });
ok("free name", (await chk(a, "Zed" + tag)).why === "", await chk(a, "Zed" + tag));
let nth = 500;   // a robot each, so no check runs into the 5-a-second limit
for (const [name, why] of [["ab", "short"], ["9lives", "start"], ["ad min", "chars"], ["a__b", "double"], ["adi_", "end"],
    ["fuckboy", "rude"], ["Admin_1", "reserved"], ["Tavrin", "reserved"]])
    { const r = await chk(robots[nth++], name); ok(`check ${name} -> ${why}`, r.why === why && r.ok === false, r); }
const rr = await chk(c, "Admin");
ok("ideas for a reserved name are free and valid", Array.isArray(rr.ideas) && rr.ideas.length === 3, rr);

// 4. many claims of one name at the same moment: exactly one wins
const contested = "Speedy" + tag;
const claims = await Promise.all(robots.slice(10, 60).map(r => rpc(r, "mp_name_claim", { name: contested })));
const winners = claims.filter(r => r.ok).length, taken = claims.filter(r => r.why === "taken").length;
ok("one winner of 50 at once", winners === 1 && taken === 49, { winners, taken, other: claims.filter(r => !r.ok && r.why !== "taken").slice(0, 2) });
ok("losers get 3 ideas", claims.filter(r => r.why === "taken").every(r => r.ideas.length === 3));
for (const look of ["SPEEDY" + tag.toUpperCase(), "Sp_eedy" + tag, "Speedy." + tag])
    { const r = await chk(d, look); ok(`look-alike ${look} taken`, r.why === "taken", r); }

// 5. name changes: the first is free, then once in 30 days; capitals only is always allowed; an old name comes free
const e = robots[100], f = robots[101];
const n1 = "Alpha" + tag, n2 = "Bravo" + tag, n3 = "Charlie" + tag;
ok("first name", (await rpc(e, "mp_name_claim", { name: n1 })).ok);
ok("first change free", (await rpc(e, "mp_name_claim", { name: n2 })).ok);
const w = await rpc(e, "mp_name_claim", { name: n3 });
ok("second change waits 30 days", w.why === "wait" && w.nameDays === 30, w);
ok("capitals-only change allowed", (await rpc(e, "mp_name_claim", { name: n2.toUpperCase() })).ok);
ok("own name checks as yours", (await chk(e, n2.toLowerCase())).why === "yours");
ok("old name free again", (await rpc(f, "mp_name_claim", { name: n1 })).ok);
const acc = await call("GET", "/v2/account", { auth: e.bearer });
ok("display name set", acc.json.user && acc.json.user.display_name === n2.toUpperCase(), acc.json.user);
ok("username is p + Player ID", acc.json.user && acc.json.user.username === "p" + robots[100].profile.playerId, acc.json.user && acc.json.user.username);
const prof = await rpc(e, "mp_profile");
ok("profile shows name and wait", prof.name === n2.toUpperCase() && prof.nameDays === 30, prof);

// 6. country
ok("country set", (await rpc(e, "mp_set_country", { country: "IN" })).ok);
ok("country shown", (await rpc(e, "mp_profile")).country === "IN");
ok("bad country refused", (await rpc(e, "mp_set_country", { country: "India" })).ok === false);

// 7. name check limit: 5 a second
const burst = await Promise.all(Array.from({ length: 10 }, () => chk(robots[200], "Zz" + tag)));
const limited = burst.filter(r => r.why === "rate").length;
ok("name check limit (5 a second)", limited >= 4 && limited <= 5, { limited });

// 8. guards on Nakama's own API
const g2 = await guest(freshIp(), { username: "admin" });
await rpc(g2, "mp_profile");
const acc2 = await call("GET", "/v2/account", { auth: g2.bearer });
ok("username sent at sign-up is dropped", /^p[0-9]{10}$/.test(acc2.json.user.username), acc2.json.user.username);
ok("direct account change refused", (await call("PUT", "/v2/account", { auth: a.bearer, body: { display_name: "Admin" } })).status === 403);
ok("storage write refused", (await call("PUT", "/v2/storage", { auth: a.bearer, body: { objects: [{ collection: "x", key: "y", value: "{}" }] } })).status === 403);
ok("email sign-in refused", (await call("POST", "/v2/account/authenticate/email?create=true", { body: { email: "x@example.com", password: "password123" }, ip: freshIp() })).status === 403);
ok("custom sign-in refused", (await call("POST", "/v2/account/authenticate/custom?create=true", { body: { id: "custom-id-123456" }, ip: freshIp() })).status === 403);
ok("RPC without sign-in refused", (await call("POST", "/v2/rpc/mp_profile", { body: "{}" })).status === 401);
const jwt = (claims) => ["eyJhbGciOiJSUzI1NiJ9", Buffer.from(JSON.stringify(claims)).toString("base64url"), "c2ln"].join(".");
ok("Google token for another app refused", (await call("POST", "/v2/account/authenticate/google?create=true", { body: { token: jwt({ iss: "https://accounts.google.com", aud: "someone-else" }) }, ip: freshIp() })).status === 403);
const forged = await call("POST", "/v2/account/authenticate/google?create=true", { body: { token: jwt({ iss: "https://accounts.google.com", aud: GOOGLE_AUD }) }, ip: freshIp() });
ok("forged Google token refused", forged.status !== 200, forged.status);
ok("Google server auth code refused", (await call("POST", "/v2/account/authenticate/google?create=true", { body: { token: "4/0AbCdEfG" }, ip: freshIp() })).status === 403);

// 9. session refresh
const ref = await call("POST", "/v2/account/session/refresh", { body: { token: a.refresh } });
ok("session refresh", ref.status === 200 && ref.json.token, ref.status);
ok("refreshed token works", (await rpc({ bearer: "Bearer " + ref.json.token }, "mp_profile")).ok);

// 10. account deletion frees the name
const h = robots[300];
const nh = "Hotel" + tag;
ok("claim before delete", (await rpc(h, "mp_name_claim", { name: nh })).ok);
const del = await call("DELETE", "/v2/account", { auth: h.bearer });
ok("account delete", del.status === 200, del);
ok("deleted player's name is free", (await chk(robots[301], nh)).why === "", await chk(robots[301], nh));

// 11. name check speed with 50 players checking at once (5 checks each, within their own limit)
const times = [];
await pool(250, 50, async (i) => {
    const t = Date.now(); await chk(robots[400 + (i % 50)], "Kilo" + tag + (i % 50)); times.push(Date.now() - t);
});
console.log(`name check: p50 ${pct(times, 0.5)} ms, p95 ${pct(times, 0.95)} ms, max ${Math.max(...times)} ms (250 checks, 50 at once)`);
ok("name check p95 under 100 ms", pct(times, 0.95) < 100);

console.log(fails ? `smoke: ${fails} of ${checks} FAILED` : `smoke: all ${checks} passed`);
process.exit(fails ? 1 : 0);
