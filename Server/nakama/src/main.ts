// main.ts: the F2Racing server module for Nakama (Docs/MULTIPLAYER.md). Built into build/index.js by `npm run build`
// (tsc joins every file of tsconfig.json "files" into one script; no imports). Nakama runs InitModule at start-up.

const MODULE_VERSION = "1";

function InitModule(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, initializer: nkruntime.Initializer) {
    playerTableInit(nk);
    // hooks.ts (Nakama reads these register calls from InitModule's own body)
    initializer.registerBeforeAuthenticateDevice(beforeAuthDevice);
    initializer.registerBeforeAuthenticateGoogle(beforeAuthGoogle);
    initializer.registerBeforeLinkGoogle(beforeLinkGoogle);
    initializer.registerBeforeAuthenticateEmail(denySignIn);
    initializer.registerBeforeAuthenticateCustom(denySignIn);
    initializer.registerBeforeAuthenticateFacebook(denySignIn);
    initializer.registerBeforeAuthenticateFacebookInstantGame(denySignIn);
    initializer.registerBeforeAuthenticateGameCenter(denySignIn);
    initializer.registerBeforeAuthenticateApple(denySignIn);
    initializer.registerBeforeAuthenticateSteam(denySignIn);
    initializer.registerBeforeLinkEmail(denyLink);
    initializer.registerBeforeLinkCustom(denyLink);
    initializer.registerBeforeLinkFacebook(denyLink);
    initializer.registerBeforeLinkFacebookInstantGame(denyLink);
    initializer.registerBeforeLinkGameCenter(denyLink);
    initializer.registerBeforeLinkApple(denyLink);
    initializer.registerBeforeLinkSteam(denyLink);
    initializer.registerBeforeImportFacebookFriends(denyImport);
    initializer.registerBeforeImportSteamFriends(denyImport);
    initializer.registerBeforeUpdateAccount(denyAccountUpdate);
    initializer.registerBeforeWriteStorageObjects(denyStorageWrite);
    initializer.registerBeforeCreateGroup(denyGroupCreate);
    initializer.registerRpc("mp_profile", rpcProfile);
    initializer.registerRpc("mp_name_check", rpcNameCheck);
    initializer.registerRpc("mp_name_claim", rpcNameClaim);
    initializer.registerRpc("mp_set_country", rpcSetCountry);
    logger.info("F2Racing module %s loaded", MODULE_VERSION);
}

// keep InitModule from being dropped by any later minifier
!InitModule && InitModule.bind(null);
