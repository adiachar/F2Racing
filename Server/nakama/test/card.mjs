// card.mjs: the driver card RPCs (card.ts) against a local server.
//   node test/card.mjs [base url] [server key]
import crypto from "node:crypto";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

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
async function robot(name) {
    const r = await call("POST", "/v2/account/authenticate/device?create=true", { body: { id: crypto.randomUUID() }, ip: freshIp() });
    if (r.status !== 200) throw new Error("sign-in " + JSON.stringify(r));
    const who = { token: r.json.token, bearer: "Bearer " + r.json.token, name };
    const c = await rpc(who, "mp_name_claim", { name });
    if (!c.ok) throw new Error("name " + JSON.stringify(c));
    await rpc(who, "mp_set_country", { country: "IN" });
    who.pid = (await rpc(who, "mp_profile", {})).playerId;
    return who;
}
// a JPEG of the given size, made with ffmpeg
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "card-"));
function jpeg(w, h, extra) {
    const f = path.join(tmp, `${w}x${h}${extra ? "p" : ""}.jpg`);
    execFileSync("ffmpeg", ["-loglevel", "error", "-y", "-f", "lavfi", "-i", `testsrc=size=${w}x${h}`, "-frames:v", "1", "-q:v", "5", ...(extra || []), f]);
    return fs.readFileSync(f);
}

const a = await robot("Card" + tag + "A"), b = await robot("Card" + tag + "B");
const look = { num: 7, helmet: 3, avatar: 2, bg: 1, level: 5, dr: 1200, sr: 3, races: 10, wins: 2, podiums: 4 };

// set and read back
let r = await rpc(a, "mp_card_set", look);
ok("set ok", r.ok, r);
r = await rpc(b, "mp_card", { id: a.pid });
ok("card read", r.ok && r.num === 7 && r.helmet === 3 && r.avatar === 2 && r.bg === 1 && r.level === 5 && r.dr === 1200 && r.sr === 3 &&
    r.races === 10 && r.wins === 2 && r.podiums === 4 && r.n === a.name && r.cc === "IN" && r.photo === 0 && r.rank === null, r);
r = await rpc(b, "mp_card", { id: b.pid });
ok("blank card has defaults", r.ok && r.num === 1 && r.level === 1 && r.avatar === 0, r);
ok("unknown player", (await rpc(a, "mp_card", { id: "1234" })).why === "player");

// ranges and locks
for (const [k, v] of [["num", 0], ["num", 100], ["helmet", 64], ["avatar", 8], ["avatar", 254], ["bg", 6], ["sr", 0], ["sr", 7], ["level", 101], ["dr", -1], ["num", 1.5], ["num", "x"]])
    ok(`range ${k}=${v}`, (await rpc(a, "mp_card_set", { ...look, [k]: v })).why === "bad");
ok("wins > podiums refused", (await rpc(a, "mp_card_set", { ...look, wins: 5 })).why === "bad");
ok("bg 2 locked below level 25", (await rpc(a, "mp_card_set", { ...look, bg: 2 })).why === "locked");
ok("bg 5 locked below 80", (await rpc(a, "mp_card_set", { ...look, bg: 5, level: 79, races: 60 })).why === "locked");
// career numbers only go forward, and no faster than races explain
ok("races cannot go down", (await rpc(a, "mp_card_set", { ...look, races: 9 })).why === "bad");
ok("level cannot go down", (await rpc(a, "mp_card_set", { ...look, level: 4 })).why === "bad");
ok("more wins than races", (await rpc(a, "mp_card_set", { ...look, races: 11, wins: 4, podiums: 6 })).why === "bad");
ok("level jump too big", (await rpc(a, "mp_card_set", { ...look, races: 11, level: 30 })).why === "bad");
r = await rpc(a, "mp_card_set", { ...look, races: 20, wins: 3, podiums: 6, level: 25, bg: 2 });
ok("bg 2 at level 25", r.ok, r);
r = await rpc(b, "mp_card", { id: a.pid });
ok("bg 2 shown", r.bg === 2 && r.level === 25, r);

// photo: format, size, day limit
const good = jpeg(128, 128).toString("base64");
ok("not a jpeg", (await rpc(a, "mp_card_photo_set", { jpg: Buffer.from("hello world, not a picture").toString("base64") })).why === "format");
ok("wrong size", (await rpc(a, "mp_card_photo_set", { jpg: jpeg(96, 96).toString("base64") })).why === "format");
ok("too big", (await rpc(a, "mp_card_photo_set", { jpg: crypto.randomBytes(17000).toString("base64") })).why === "size");
ok("bad base64", (await rpc(a, "mp_card_photo_set", { jpg: "!!!!" })).why === "size");
ok("no photo yet", (await rpc(b, "mp_card_photo", { id: a.pid })).why === "none");
r = await rpc(a, "mp_card_photo_set", { jpg: good });
ok("photo set", r.ok && r.photo === 1, r);
r = await rpc(b, "mp_card", { id: a.pid });
ok("card shows photo", r.photo === 1 && r.avatar === 255, r);
r = await rpc(b, "mp_card_photo", { id: a.pid });
ok("photo served unchanged", r.ok && r.photo === 1 && r.jpg === good, { ok: r.ok, len: r.jpg && r.jpg.length, want: good.length });
const prog = jpeg(128, 128, ["-pix_fmt", "yuvj444p"]).toString("base64");
r = await rpc(a, "mp_card_photo_set", { jpg: prog });
ok("second photo", r.ok && r.photo === 2, r);
r = await rpc(a, "mp_card_photo_set", { jpg: good });
ok("third photo", r.ok && r.photo === 3, r);
ok("fourth photo today refused", (await rpc(a, "mp_card_photo_set", { jpg: good })).why === "day");

// reports: one per player, three different players hide it, owner still sees it, a hidden photo isn't served
ok("cannot report self", (await rpc(a, "mp_card_report", { id: a.pid })).why === "self");
r = await rpc(b, "mp_card_report", { id: a.pid });
ok("report 1", r.ok && !r.hidden, r);
r = await rpc(b, "mp_card_report", { id: a.pid });
ok("same reporter twice counts once", r.ok && !r.hidden, r);
const c = await robot("Card" + tag + "C"), d = await robot("Card" + tag + "D");
ok("report 2", !(await rpc(c, "mp_card_report", { id: a.pid })).hidden);
r = await rpc(d, "mp_card_report", { id: a.pid });
ok("report 3 hides", r.ok && r.hidden, r);
r = await rpc(b, "mp_card", { id: a.pid });
ok("hidden: others see the picture", r.photo === 0 && r.avatar === 0 && r.hidden === 0, r);
ok("hidden photo not served", (await rpc(b, "mp_card_photo", { id: a.pid })).why === "none");
r = await rpc(a, "mp_card", { id: a.pid });
ok("owner sees it hidden", r.photo === 3 && r.hidden === 1, r);
ok("owner can still fetch it", (await rpc(a, "mp_card_photo", { id: a.pid })).ok);
// removing it works even when hidden
r = await rpc(a, "mp_card_photo_set", { jpg: "" });
ok("photo removed", r.ok && r.photo === 0, r);
r = await rpc(a, "mp_card", { id: a.pid });
ok("after remove", r.photo === 0 && r.avatar === 0, r);

// no write to anyone else, and a guest with no token can't call
ok("no token refused", (await call("POST", "/v2/rpc/mp_card", { body: JSON.stringify({ id: a.pid }) })).status !== 200);

fs.rmSync(tmp, { recursive: true, force: true });
console.log(fails ? `${fails} of ${checks} checks FAILED` : `all ${checks} passed`);
process.exit(fails ? 1 : 0);
