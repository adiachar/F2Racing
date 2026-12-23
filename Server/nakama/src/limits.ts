// limits.ts: per-player rate limits, kept in Nakama's local cache (one server node; a cluster would move this to a
// shared store). A window counts calls; the call that goes over the limit is refused until the window ends.

// true when this call is over the limit (and must be refused)
function overLimit(nk: nkruntime.Nakama, who: string, what: string, max: number, windowSec: number): boolean {
    const key = "rl:" + what + ":" + who;
    const now = Date.now();
    // the cache holds plain values only: "<window start ms>:<count>"
    const v = nk.localcacheGet(key);
    let t = now, n = 0;
    if (typeof v === "string") {
        const c = v.indexOf(":");
        const vt = Number(v.substring(0, c)), vn = Number(v.substring(c + 1));
        if (now - vt < windowSec * 1000) { t = vt; n = vn; }
    }
    n++;
    nk.localcachePut(key, t + ":" + n, windowSec);
    return n > max;
}

// the limits (Docs/MULTIPLAYER.md, "Limits"); each is checked as several windows where a burst and a day both matter
function limitNameCheck(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "nchk1", 5, 1) || overLimit(nk, who, "nchk60", 120, 60) || overLimit(nk, who, "nchkd", 3000, 86400);
}
function limitNameClaim(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "nclm60", 10, 60) || overLimit(nk, who, "nclmd", 100, 86400);
}
// the team name (team.ts): asked when the field is left, not at every letter
function limitTeam(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "team60", 15, 60) || overLimit(nk, who, "teamd", 200, 86400);
}
function limitProfile(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "prof60", 60, 60);
}
// sign-ins per client address (guest accounts are free to make, so a flood of them is the thing to stop). Set high:
// Indian mobile networks put many phones behind one address. The proxy in front of Nakama must overwrite
// X-Forwarded-For with the real address (Server/deploy/Caddyfile), or a client could fake it.
function limitSignIn(nk: nkruntime.Nakama, ip: string): boolean {
    return overLimit(nk, ip, "auth60", 60, 60) || overLimit(nk, ip, "authh", 1000, 3600);
}
// rooms (rooms.ts): the list and counts, making rooms (quick join can make one), codes, invites
function limitRooms(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "rlst10", 20, 10) || overLimit(nk, who, "rlsth", 1500, 3600);
}
function limitRoomCreate(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "rmk60", 10, 60) || overLimit(nk, who, "rmkh", 60, 3600);
}
// a code is 6 of 24 letters (191 million): 10 tries a minute make guessing hopeless
function limitRoomCode(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "rcd60", 10, 60) || overLimit(nk, who, "rcdd", 200, 86400);
}
function limitInvite(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "inv60", 20, 60) || overLimit(nk, who, "invd", 500, 86400);
}
// ranked (ranked.ts): the rank and the boards (the ranked page asks for both when it opens, and after a race)
function limitRank(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "rnk10", 12, 10) || overLimit(nk, who, "rnkh", 900, 3600);
}
// driver card (card.ts): reading cards (a grid of players can ask for many), setting your own, photo reports
function limitCard(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "crd10", 30, 10) || overLimit(nk, who, "crdh", 2000, 3600);
}
// settings on the account (settings.ts): a save after a change, a load at sign-in
function limitSettings(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "set60", 12, 60) || overLimit(nk, who, "setd", 400, 86400);
}
function limitReport(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "rpt60", 5, 60) || overLimit(nk, who, "rptd", 30, 86400);
}
// player search (search.ts): typing in the search box (the game waits for a pause in typing) and the online list
function limitSearch(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "srch10", 15, 10) || overLimit(nk, who, "srchh", 600, 3600);
}
// friends (friends.ts): requests, accepts, declines and removes
function limitFriend(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "frd60", 20, 60) || overLimit(nk, who, "frdd", 200, 86400);
}
