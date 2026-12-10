// hooks.ts: guards on Nakama's own client API. Players sign in only as a guest (a random device ID made by the game)
// or with Google; names and profiles change only through our RPCs (player.ts), so every rule there holds.

function deny(what: string): never {
    throw { message: what + " is not allowed", code: nkruntime.Codes.PERMISSION_DENIED } as nkruntime.Error;
}

function signInLimit(ctx: nkruntime.Context, nk: nkruntime.Nakama): void {
    if (ctx.clientIp && limitSignIn(nk, ctx.clientIp))
        throw { message: "too many sign-ins, try again in a minute", code: nkruntime.Codes.RESOURCE_EXHAUSTED } as nkruntime.Error;
}

// the Google OAuth client IDs our app's tokens are made for (env GOOGLE_CLIENT_IDS, comma separated). Nakama's own
// google_auth.client_ids checks the same; this second check fails closed when the setting is missing.
function googleAudOk(ctx: nkruntime.Context, nk: nkruntime.Nakama, token: string | undefined): boolean {
    const list = (ctx.env["GOOGLE_CLIENT_IDS"] || "").split(",");
    if (!token || list.length === 0 || !list[0]) return false;
    const parts = token.split(".");
    if (parts.length !== 3) return false;                       // an ID token (JWT), never a server auth code
    let claims: any = null;
    try { claims = JSON.parse(nk.binaryToString(nk.base64UrlDecode(parts[1], false))); } catch (e) { return false; }
    if (!claims || typeof claims.aud !== "string") return false;
    for (let i = 0; i < list.length; i++) if (list[i] && list[i].replace(/\s/g, "") === claims.aud) return true;
    return false;
}

// Nakama's JavaScript runtime finds a hook by the name of a top-level function, and only in register calls written
// inside InitModule itself (main.ts), so every hook is a top-level function registered there.
type Ctx = nkruntime.Context; type Log = nkruntime.Logger; type Nk = nkruntime.Nakama;

// guest: the game sends a random ID it keeps on the phone; any username it sends is dropped (playerEnsure sets one)
function beforeAuthDevice(ctx: Ctx, logger: Log, nk: Nk, req: nkruntime.AuthenticateDeviceRequest): nkruntime.AuthenticateDeviceRequest {
    signInLimit(ctx, nk);
    req.username = "";
    return req;
}
function beforeAuthGoogle(ctx: Ctx, logger: Log, nk: Nk, req: nkruntime.AuthenticateGoogleRequest): nkruntime.AuthenticateGoogleRequest {
    signInLimit(ctx, nk);
    if (!googleAudOk(ctx, nk, req.account ? req.account.token : undefined)) deny("this Google token");
    req.username = "";
    return req;
}
function beforeLinkGoogle(ctx: Ctx, logger: Log, nk: Nk, req: nkruntime.LinkGoogleRequest): nkruntime.LinkGoogleRequest {
    if (!googleAudOk(ctx, nk, req.account ? req.account.token : undefined)) deny("this Google token");
    return req;
}
// other sign-in kinds, direct account changes, client storage writes and groups: not used by the game
function denySignIn(ctx: Ctx, logger: Log, nk: Nk, req: any): any { return deny("this sign-in kind"); }
function denyLink(ctx: Ctx, logger: Log, nk: Nk, req: any): any { return deny("this account link"); }
function denyImport(ctx: Ctx, logger: Log, nk: Nk, req: any): any { return deny("friend import"); }
function denyAccountUpdate(ctx: Ctx, logger: Log, nk: Nk, req: any): any { return deny("changing the account directly"); }
function denyStorageWrite(ctx: Ctx, logger: Log, nk: Nk, req: any): any { return deny("writing storage"); }
function denyGroupCreate(ctx: Ctx, logger: Log, nk: Nk, req: any): any { return deny("making groups"); }
