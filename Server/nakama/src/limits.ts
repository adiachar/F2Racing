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
function limitProfile(nk: nkruntime.Nakama, who: string): boolean {
    return overLimit(nk, who, "prof60", 60, 60);
}
// sign-ins per client address (guest accounts are free to make, so a flood of them is the thing to stop). Set high:
// Indian mobile networks put many phones behind one address. The proxy in front of Nakama must overwrite
// X-Forwarded-For with the real address (Server/deploy/Caddyfile), or a client could fake it.
function limitSignIn(nk: nkruntime.Nakama, ip: string): boolean {
    return overLimit(nk, ip, "auth60", 60, 60) || overLimit(nk, ip, "authh", 1000, 3600);
}
