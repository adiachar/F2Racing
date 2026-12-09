// rules.test.mjs: checks the name rules in build/index.js without a server (node test/rules.test.mjs, after npm run build).
import fs from "node:fs";
import vm from "node:vm";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const ctx = vm.createContext({});
vm.runInContext(fs.readFileSync(path.join(here, "../build/index.js"), "utf8"), ctx);
const { nameShape, nameKey, nameProblem, nameIdeas } = ctx;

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

console.log(fails ? `rules: ${fails} FAILED` : "rules: all passed");
process.exit(fails ? 1 : 0);
