// chat.ts: the filters for what players type in rooms (chat lines and room names). Pure functions, no Nakama calls,
// so test/rules.test.mjs runs them directly. The rude-word lists are the name rules' (rules.ts).

const CHAT_MAX = 120;          // characters in one chat line (MpRooms.ChatMax in the game)
const ROOM_NAME_MAX = 24;

// typed text made safe to show: control characters, direction overrides and zero-width characters become spaces,
// runs of spaces become one, at most max characters (never half an emoji)
function textTidy(text: string, max: number): string {
    let s = String(text === undefined || text === null ? "" : text);
    s = s.replace(/[\u0000-\u001f\u007f-\u009f\u00ad\u061c\u115f\u1160\u180e\u200b-\u200f\u2028-\u202e\u2060-\u206f\u3164\ufe00-\ufe0f\ufeff\uffa0]/g, " ");
    s = s.replace(/\s+/g, " ").replace(/^ | $/g, "");
    if (s.length > max) {
        s = s.substring(0, max);
        const last = s.charCodeAt(s.length - 1);
        if (last >= 0xd800 && last <= 0xdbff) s = s.substring(0, s.length - 1);
        s = s.replace(/ $/, "");
    }
    return s;
}

// one word as a person reads it ("$h1t" -> "shit"), for the rude check
function chatWordPlain(w: string): string {
    return w.replace(/@/g, "a").replace(/\$/g, "s");
}

// true when this run of letters is rude (rules.ts lists; a rude part anywhere, or a whole-word one)
function chatWordRude(w: string): boolean {
    return nameIsRude(chatWordPlain(w));
}

// a chat line ready to send: {text, rude}. Each rude word is replaced by stars ("rude" tells the sender why).
// Letters spelled out one by one ("f u c k", "f.u.c.k") are checked joined up.
function chatClean(text: string): { text: string; rude: boolean } {
    const s = textTidy(text, CHAT_MAX);
    const re = /[A-Za-z0-9@$]+/g;
    const at: number[] = [], words: string[] = [];
    let m: RegExpExecArray | null;
    while ((m = re.exec(s)) !== null) { at.push(m.index); words.push(m[0]); }
    const mask: boolean[] = [];
    let rude = false;
    for (let k = 0; k < words.length; k++)
        if (words[k].length >= 2 && chatWordRude(words[k])) { mask[k] = true; rude = true; }
    // runs of 3 or more one-letter words
    for (let k = 0; k < words.length;) {
        if (words[k].length !== 1) { k++; continue; }
        let e = k;
        while (e < words.length && words[e].length === 1) e++;
        if (e - k >= 3 && chatWordRude(words.slice(k, e).join(""))) {
            for (let j = k; j < e; j++) mask[j] = true;
            rude = true;
        }
        k = e;
    }
    if (!rude) return { text: s, rude: false };
    let out = "", from = 0;
    for (let k = 0; k < words.length; k++) {
        if (!mask[k]) continue;
        out += s.substring(from, at[k]) + stars(words[k].length);
        from = at[k] + words[k].length;
    }
    return { text: out + s.substring(from), rude: true };
}

function stars(n: number): string {
    let s = "";
    for (let i = 0; i < n; i++) s += "*";
    return s;
}

// a room name as the host typed it: "" (empty: the server names it after the host), or the tidy name, or null when
// it is rude (the host is told; nothing is made)
function roomNameClean(name: string): string | null {
    const s = textTidy(name, ROOM_NAME_MAX);
    if (!s) return "";
    const c = chatClean(s);
    return c.rude ? null : c.text;
}
