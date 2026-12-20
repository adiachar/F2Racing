// rules.ts: the rules for player names. Pure functions, no Nakama calls, so the tests can run them directly.
// The game (Assets/Scripts/Online/Net/MpNames.cs) mirrors nameShape() for instant feedback while typing;
// the server is the only judge.
//
// A name is 3 to 16 characters: letters, digits, _ and . (starts with a letter, no two of _ . in a row, does not
// end with one). Names are unique by their key (nameKey): capitals, _ and . are ignored and look-alike letters fold
// together (0 = o, 1 = i = l, rn = m, vv = w), so "Adi", "ADI", "A_di" and "Ad1" are the same name and nobody can
// pose as someone else.

const NAME_MIN = 3;
const NAME_MAX = 16;

// "" when the name has a valid shape, otherwise one of: short, long, start, chars, double, end
function nameShape(name: string): string {
    if (name.length < NAME_MIN) return "short";
    if (name.length > NAME_MAX) return "long";
    if (!/^[A-Za-z]/.test(name)) return "start";
    if (!/^[A-Za-z0-9_.]+$/.test(name)) return "chars";
    if (/[_.][_.]/.test(name)) return "double";
    if (/[_.]$/.test(name)) return "end";
    return "";
}

// the uniqueness key (see the top of this file)
function nameKey(name: string): string {
    let s = name.toLowerCase().replace(/[_.]/g, "");
    s = s.replace(/rn/g, "m").replace(/vv/g, "w");
    s = s.replace(/0/g, "o").replace(/[1il]/g, "l");
    return s;
}

// letters as a person reads them, for the word checks: digits read as letters, repeats collapsed
function nameWords(name: string): string[] {
    const plain = name.toLowerCase().replace(/[_.]/g, "")
        .replace(/0/g, "o").replace(/1/g, "i").replace(/3/g, "e").replace(/4/g, "a")
        .replace(/5/g, "s").replace(/7/g, "t").replace(/8/g, "b").replace(/9/g, "g");
    const collapsed = plain.replace(/(.)\1+/g, "$1");
    return plain === collapsed ? [plain] : [plain, collapsed];
}

// rude anywhere in the name (English and Hindi / Hinglish); none of them sits inside a common innocent word or name
// ("shit" is in Shital, "rapist" in therapist, "niga" in Nigam, "lauda" in a famous name: those are whole-name only)
const BAD_PARTS = [
    "fuck", "fuk", "fck", "bullshit", "shithead", "bitch", "biatch", "cunt", "nigger", "nigga", "faggot", "fagot",
    "whore", "slut", "porn", "pussy", "dildo", "penis", "vagina", "boob", "asshole", "bastard", "retard", "hitler",
    "wank", "jerkoff", "xxx",
    "chutiya", "chutia", "chootia", "chutiye", "madarchod", "maderchod", "madarchot", "behenchod", "bhenchod",
    "benchod", "bhencho", "bhosd", "bhosad", "bsdk", "gandu", "gaandu", "lodu", "chod", "harami", "haramkhor",
    "jhaat", "jhant"
];
// rude only as the whole name (with or without digits after it): these sit inside innocent words or real names
const BAD_WHOLE = ["ass", "sex", "cock", "dick", "shit", "cum", "rape", "rapist", "nazi", "horny", "randi", "kutta",
    "kutti", "kamina", "kameena", "suar", "tatti", "lund", "lauda", "laude", "lavda", "lawda", "chud", "mc", "bc"];

// true when the name contains a rude word
function nameIsRude(name: string): boolean {
    const forms = nameWords(name);
    for (let f = 0; f < forms.length; f++) {
        const w = forms[f];
        for (let i = 0; i < BAD_PARTS.length; i++) if (w.indexOf(BAD_PARTS[i]) >= 0) return true;
    }
    // the whole-name words, with any digits at the end left off first ("dick69")
    const bare = nameWords(name.replace(/[0-9_.]+$/, ""));
    for (let f = 0; f < bare.length; f++)
        for (let i = 0; i < BAD_WHOLE.length; i++) if (bare[f] === BAD_WHOLE[i]) return true;
    return false;
}

// names nobody may take: staff-like words (also as the start of a name) and the game's own names
const RESERVED_START = ["admin", "f2racing", "official", "moderator", "support", "staff", "system", "server",
    "anthropic", "claude", "gamemaster"];
const RESERVED_WHOLE = ["mod", "mods", "dev", "devs", "developer", "gm", "root", "null", "undefined", "guest", "player",
    "anonymous", "owner", "host", "racer", "driver", "unknown", "nobody", "everyone",
    // the game's 11 teams (Livery.cs / AiDriver.cs)
    "tavrin", "kovari", "ostrel", "brevane", "maldris", "ixion", "lorken", "eskar", "sandrel", "verrick", "auriel"];

function nameIsReserved(name: string): boolean {
    const k = nameKey(name);
    for (let i = 0; i < RESERVED_START.length; i++) if (k.indexOf(nameKey(RESERVED_START[i])) === 0) return true;
    for (let i = 0; i < RESERVED_WHOLE.length; i++) if (k === nameKey(RESERVED_WHOLE[i])) return true;
    return false;
}

// "" when the name may be used (before checking whether someone has it), else the reason (nameShape's, rude, reserved)
function nameProblem(name: string): string {
    const s = nameShape(name);
    if (s) return s;
    if (nameIsRude(name)) return "rude";
    if (nameIsReserved(name)) return "reserved";
    return "";
}

// candidate names close to what the player typed, best first; the caller keeps the free ones.
// rnd: a function returning 0..1 (Math.random on the server, a fixed one in tests)
function nameIdeas(typed: string, rnd: () => number): string[] {
    let base = typed.replace(/[^A-Za-z0-9_.]/g, "").replace(/[_.]{2,}/g, "_").replace(/^[^A-Za-z]+/, "").replace(/[_.]+$/, "");
    if (base.length < 2) base = "racer";
    if (base.length > 11) base = base.substring(0, 11).replace(/[_.]+$/, "");
    if (nameIsRude(base) || nameIsReserved(base)) base = "racer";
    const n2 = 10 + Math.floor(rnd() * 90), n3 = 100 + Math.floor(rnd() * 900), n2b = 10 + Math.floor(rnd() * 90);
    const raw = [base + "_" + n2, base + n3, base + ".gp", "the_" + base, base + "_f2", base + "." + n2b, base + "_racer"];
    const out: string[] = [];
    for (let i = 0; i < raw.length; i++) {
        const c = raw[i].length > NAME_MAX ? raw[i].substring(0, NAME_MAX) : raw[i];
        if (nameProblem(c) === "" && out.indexOf(c) < 0) out.push(c);
    }
    return out;
}
