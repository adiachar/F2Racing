// rules.test.mjs: checks the name rules in build/index.js without a server (node test/rules.test.mjs, after npm run build).
import fs from "node:fs";
import vm from "node:vm";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const ctx = vm.createContext({});
vm.runInContext(fs.readFileSync(path.join(here, "../build/index.js"), "utf8"), ctx);
const { nameShape, nameKey, nameProblem, nameIdeas, chatClean, roomNameClean, textTidy } = ctx;
const { rankSeason, rankDaysLeft, rankWeekTracks, rankOf, rankShown, rankNext, rankDivFloor, rankRace, rankApply, rankSoftReset } = ctx;

let fails = 0;
function eq(what, got, want) {
    if (JSON.stringify(got) !== JSON.stringify(want)) { fails++; console.log(`FAIL ${what}: got ${JSON.stringify(got)}, want ${JSON.stringify(want)}`); }
}

// shape
eq("ok", nameShape("Adi"), "");
eq("short", nameShape("Ad"), "short");
eq("long", nameShape("A234567890123456x"), "long");
eq("16 ok", nameShape("A234567890123456"), "");
eq("start digit", nameShape("1adi"), "start");
eq("start _", nameShape("_adi"), "start");
eq("space", nameShape("ad i"), "chars");
eq("unicode", nameShape("Adí"), "chars");
eq("emoji", nameShape("Adi\u{1F600}"), "chars");
eq("double", nameShape("a__di"), "double");
eq("double mix", nameShape("a._di"), "double");
eq("end", nameShape("adi_"), "end");
eq("dots ok", nameShape("adi.racer_77"), "");

// one key for look-alikes
const same = ["Adi", "ADI", "adi", "A_di", "a.d.i", "Ad1", "AdI", "Adl"];
for (const n of same) eq("key " + n, nameKey(n), nameKey("adi"));
eq("key o/0", nameKey("Rocket0"), nameKey("rocketo"));
eq("key rn/m", nameKey("Barny"), nameKey("Bamy"));
eq("key vv/w", nameKey("vvolf"), nameKey("wolf"));
eq("different", nameKey("Adi") === nameKey("Ada"), false);

// rude and reserved
for (const n of ["fuckboy", "F_u_c_k", "Fuuuck", "sh1thead", "chutiya9", "bhenchod", "Madarchod1", "dick", "dick69", "Ass", "randi"])
    eq("rude " + n, nameProblem(n), "rude");
for (const n of ["Shital", "Nigam", "therapist", "Assassin", "Peacock", "Dickson", "Grape", "Cucumber", "Lauda_fan", "Randiv", "Scunthorpe"])
    eq("innocent " + n, nameProblem(n), n === "Scunthorpe" ? "rude" : "");   // "cunt" is a whole word inside it: refused, as most games do
for (const n of ["Admin", "admin_77", "Adm1n", "F2Racing", "f2_racing_x", "Official", "Tavrin", "TAVRIN", "guest", "Moderator2"])
    eq("reserved " + n, nameProblem(n), "reserved");
eq("not reserved", nameProblem("Tavrinho"), "");

// ideas: valid, at most 16, no duplicates
let k = 0; const rnd = () => ((k = (k * 7 + 3) % 10) / 10);
for (const typed of ["Adi", "averyveryverylongname", "9lives", "x", "Admin", "a__b"]) {
    const ideas = Array.from(nameIdeas(typed, rnd));
    if (ideas.length < 3) { fails++; console.log(`FAIL ideas ${typed}: only ${ideas.length}`); }
    for (const i of ideas) if (nameProblem(i) !== "") { fails++; console.log(`FAIL idea ${i} for ${typed}: ${nameProblem(i)}`); }
    if (new Set(ideas).size !== ideas.length) { fails++; console.log(`FAIL ideas repeat for ${typed}`); }
}

// chat: rude words become stars, the rest stays as typed
const cc = (t) => { const r = chatClean(t); return [r.text, r.rude]; };
eq("chat plain", cc("Good luck everyone!"), ["Good luck everyone!", false]);
eq("chat rude", cc("you fucking noob"), ["you ******* noob", true]);
eq("chat leet", cc("$h1t driving"), ["**** driving", true]);
eq("chat whole only", cc("nice pass, shital"), ["nice pass, shital", false]);
eq("chat whole word", cc("ass"), ["***", true]);
eq("chat class ok", cc("class act"), ["class act", false]);
eq("chat hindi", cc("abe chutiya"), ["abe *******", true]);
eq("chat spelled", cc("f u c k you"), ["* * * * you", true]);
eq("chat dotted", cc("f.u.c.k"), ["*.*.*.*", true]);
eq("chat initials ok", cc("G G W P"), ["G G W P", false]);
eq("chat lauda masked (a Hindi swear word too)", cc("Rahul Lauda style"), ["Rahul ***** style", true]);
eq("chat therapist ok", cc("my therapist"), ["my therapist", false]);
eq("chat tidy", cc("  hi \n\t there  "), ["hi there", false]);
eq("chat rtl", cc("ab" + String.fromCharCode(0x202e) + "cd"), ["ab cd", false]);
eq("chat max", chatClean("x".repeat(200)).text.length, 120);
eq("chat emoji cut", chatClean("y".repeat(119) + "\u{1F600}").text, "y".repeat(119));
eq("chat empty", cc("   "), ["", false]);
eq("room name", roomNameClean("  Sunday   sprint "), "Sunday sprint");
eq("room name empty", roomNameClean("   "), "");
eq("room name rude", roomNameClean("bitch room"), null);
eq("room name long", roomNameClean("a".repeat(40)).length, 24);

// ranked (rankrules.ts)
const D = (y, m, d) => Date.UTC(y, m - 1, d);
eq("season before start", rankSeason(D(2026, 12, 1)), 1);
eq("season 1", rankSeason(D(2026, 12, 14)), 1);
eq("season 1 last day", rankSeason(D(2027, 1, 10) + 86399000), 1);
eq("season 2", rankSeason(D(2027, 1, 11)), 2);
eq("days left at start", rankDaysLeft(D(2026, 12, 14)), 28);
eq("days left before start", rankDaysLeft(D(2026, 12, 13)), 28);
eq("days left last hour", rankDaysLeft(D(2027, 1, 11) - 3600000), 1);
const wk = rankWeekTracks(D(2026, 12, 14));
eq("week tracks 3 distinct real circuits", [wk.length, new Set(wk).size, wk.every(t => t >= 1 && t <= 10)], [3, 3, true]);
eq("week tracks change weekly", JSON.stringify(rankWeekTracks(D(2026, 12, 21))) !== JSON.stringify(wk), true);
eq("same week same tracks", rankWeekTracks(D(2026, 12, 20)), wk);
eq("bronze III", rankOf(0), { tier: 0, div: 0 });
eq("bronze I", rankOf(699), { tier: 0, div: 2 });
eq("silver III", rankOf(700), { tier: 1, div: 0 });
eq("start silver I", rankOf(900), { tier: 1, div: 2 });
eq("gold III", rankOf(1000), { tier: 2, div: 0 });
eq("diamond I", rankOf(5000), { tier: 4, div: 2 });
eq("champion top 100", rankShown(1900, 100), { tier: 5, div: 2 });
eq("not champion below diamond I", rankShown(1899, 1), { tier: 4, div: 1 });
eq("diamond 101st", rankShown(1950, 101), { tier: 4, div: 2 });
eq("not champion below diamond", rankShown(1599, 1), { tier: 3, div: 2 });
eq("next from gold II", rankNext(rankDivFloor(2, 1)), rankDivFloor(2, 2));
eq("next from silver I", rankNext(950), 1000);
eq("next at diamond I", rankNext(3000), 0);
eq("soft reset", [rankSoftReset(1900), rankSoftReset(900), rankSoftReset(500)], [1400, 900, 700]);
// a race of equals: the winner gains, the last loses, the sum is about zero, a quitter is last
const eqr = rankRace([1000, 1000, 1000, 1000], [true, true, true, false], [false, false, false, false]);
eq("equal race order", eqr[0].d > eqr[1].d && eqr[1].d > eqr[2].d && eqr[2].d > eqr[3].d, true);
eq("equal race sums to ~0", Math.abs(eqr.reduce((a, r) => a + r.d, 0)) <= 2, true);
eq("winner of 4 equals", eqr[0].d, 28);
// beating higher-rated drivers pays more, and is the "beat" part
const up = rankRace([800, 1400, 1400], [true, true, true], [false, false, false]);
eq("upset gain > equal win", up[0].d > 28, true);
eq("beat part", up[0].beat, up[0].d);
eq("losing to a lower driver costs", up[1].d < 0, true);
eq("placement moves more", rankRace([1000, 1000], [true, true], [true, false])[0].d, 60);
eq("never below 0", rankRace([10, 10], [false, true], [false, false])[0].d, -10);
eq("alone: nothing", rankRace([1000], [true], [false])[0].d, 0);
// promotion shield
const f = rankDivFloor(2, 1);
eq("promoted sets shield", rankApply(f - 5, 10, false), { rp: f + 5, shield: true });
eq("shield holds the floor", rankApply(f + 5, -30, true), { rp: f, shield: false });
eq("no shield drops", rankApply(f + 5, -30, false), { rp: f - 25, shield: false });
eq("gain clears shield", rankApply(f + 5, 10, true), { rp: f + 15, shield: false });

console.log(fails ? `rules: ${fails} FAILED` : "rules: all passed");
process.exit(fails ? 1 : 0);
