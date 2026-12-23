// team.mjs: the own team's name (team.ts): the rules in build/index.js, then mp_team_claim on a local server started with
// test/local.yml (its TEAM_BLOCKED holds made-up names).   node test/team.mjs [base url] [server key]
import crypto from "node:crypto";
import fs from "node:fs";
import vm from "node:vm";
import path from "node:path";
import { fileURLToPath } from "node:url";

const BASE = process.argv[2] || "http://127.0.0.1:7350", KEY = process.argv[3] || "local-test-key";
let fails = 0, checks = 0;
function eq(what, got, want) { checks++; if (JSON.stringify(got) !== JSON.stringify(want)) { fails++; console.log(`FAIL ${what}: got ${JSON.stringify(got)}, want ${JSON.stringify(want)}`); } }

const here = path.dirname(fileURLToPath(import.meta.url)), ctx = vm.createContext({});
vm.runInContext(fs.readFileSync(path.join(here, "../build/index.js"), "utf8"), ctx);
const list = ctx.teamBlockedParse("Zorblat Racing, Quimbex,=zub,,x");
eq("list", Array.from(list), ["Zorblat Racing", "Quimbex", "=zub"]);
const P = n => ctx.teamProblem(n, list);
for (const [n, want] of [
    ["Night Owls", ""], ["Blue 77 GP", ""], ["Zubair Racing", ""], ["Class Act", ""], ["Tavrinho", ""],
    ["ab", "short"], ["A very long team", "long"], ["7 Up", "start"], ["Night_Owls", "chars"], ["Night  Owls", "double"],
    ["Quimbex", "real"], ["My Quimbex 2", "real"], ["Q u i m b e x", "real"], ["Qu1mb3x", "real"], ["QUIMMBEX", "real"], ["ZorblatRacing", "real"],
    ["Zub", "real"], ["Zub Racing", "real"], ["Team ZUB", "real"],
    ["Tavrin", "game"], ["Tavrin GP", "game"], ["tavr1n", "game"], ["Team Ixion", "game"],
    ["Fuck Racing", "rude"], ["f u c k", "rude"], ["Ass Racing", "rude"], ["Official Team", "reserved"]]) eq("rule " + n, P(n), want);

const basic = "Basic " + Buffer.from(KEY + ":").toString("base64");
let ip = Math.floor(Math.random() * 60000);
async function post(p, auth, body, xip) {
    const r = await fetch(BASE + p, { method: "POST", headers: { "Content-Type": "application/json", Authorization: auth, ...(xip ? { "X-Forwarded-For": xip } : {}) }, body: JSON.stringify(body) });
    return r.json();
}
async function robot() { ip++; return "Bearer " + (await post("/v2/account/authenticate/device?create=true", basic, { id: crypto.randomUUID() }, `10.99.${ip >> 8 & 255}.${ip & 255}`)).token; }
async function rpc(who, id, p) { const r = await post("/v2/rpc/" + id, who, JSON.stringify(p)); return r.payload ? JSON.parse(r.payload) : r; }
const tag = crypto.randomBytes(3).toString("hex").replace(/[0-9]/g, c => "abcdefghjk"[c]);
const a = await robot(), b = await robot(), T = "Owl " + tag;
eq("no team at first", (await rpc(a, "mp_profile", {})).team, "");
eq("claim", await rpc(a, "mp_team_claim", { name: T }), { ok: true, why: "", name: T });
eq("in the profile", (await rpc(a, "mp_profile", {})).team, T);
eq("again is fine", (await rpc(a, "mp_team_claim", { name: T.toUpperCase() })).ok, true);
eq("taken", (await rpc(b, "mp_team_claim", { name: T })).why, "taken");
eq("taken, other look", (await rpc(b, "mp_team_claim", { name: "0w l" + tag })).why, "start");
eq("taken, no space", (await rpc(b, "mp_team_claim", { name: "Ow1" + tag })).why, "taken");
eq("real (server's list)", (await rpc(b, "mp_team_claim", { name: "Quimbex GP" })).why, "real");
eq("game", (await rpc(b, "mp_team_claim", { name: "Kovari" })).why, "game");
eq("change", (await rpc(a, "mp_team_claim", { name: "Fox " + tag })).ok, true);
eq("the old one is free", (await rpc(b, "mp_team_claim", { name: T })).ok, true);
eq("give back", (await rpc(b, "mp_team_claim", { name: "" })).ok, true);
eq("gone", (await rpc(b, "mp_profile", {})).team, "");
const many = await Promise.all(Array.from({ length: 12 }, robot));
const race = await Promise.all(many.map(w => rpc(w, "mp_team_claim", { name: "Elk " + tag })));
eq("race: one winner", race.filter(r => r.ok).length, 1);
eq("race: the rest hear taken", race.filter(r => r.why === "taken").length, 11);
let rate = 0; for (let i = 0; i < 20; i++) if ((await rpc(many[0], "mp_team_claim", { name: "" })).why === "rate") rate++;
eq("limit", rate > 0, true);
console.log(fails ? `team: ${fails} of ${checks} FAILED` : `team: all ${checks} passed`);
process.exit(fails ? 1 : 0);
