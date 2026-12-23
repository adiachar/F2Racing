// main.ts: the F2Racing server module for Nakama (Docs/MULTIPLAYER.md). Built into build/index.js by `npm run build`
// (tsc joins every file of tsconfig.json "files" into one script; no imports). Nakama runs InitModule at start-up.

const MODULE_VERSION = "3";

function InitModule(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, initializer: nkruntime.Initializer) {
    playerTableInit(nk);
    teamTableInit(ctx, logger, nk);
    rankTableInit(nk);
    cardTableInit(nk);
    settingsTableInit(nk);
    searchInit(nk);
    placeholderInit(ctx, logger, nk);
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
    initializer.registerRpc("mp_team_claim", rpcTeamClaim);   // team.ts
    // rooms.ts
    initializer.registerMatch(ROOM_MODULE, {
        matchInit: roomInit, matchJoinAttempt: roomJoinAttempt, matchJoin: roomJoin, matchLeave: roomLeave,
        matchLoop: roomLoop, matchTerminate: roomTerminate, matchSignal: roomSignal
    });
    initializer.registerRpc("mp_hello", rpcHello);
    initializer.registerRpc("mp_stats", rpcStats);
    initializer.registerRpc("mp_rooms", rpcRooms);
    initializer.registerRpc("mp_room_create", rpcRoomCreate);
    initializer.registerRpc("mp_room_code", rpcRoomCode);
    initializer.registerRpc("mp_quick", rpcQuick);
    initializer.registerRpc("mp_room_invite", rpcRoomInvite);
    // ranked.ts
    initializer.registerRpc("mp_rank", rpcRank);
    initializer.registerRpc("mp_rank_board", rpcRankBoard);
    initializer.registerRpc("mp_ranked_find", rpcRankedFind);
    initializer.registerRpc("mp_card", rpcCard);
    initializer.registerRpc("mp_settings", rpcSettings);
    initializer.registerRpc("mp_settings_set", rpcSettingsSet);
    initializer.registerRpc("mp_card_set", rpcCardSet);
    initializer.registerRpc("mp_card_photo", rpcCardPhoto);
    initializer.registerRpc("mp_card_photo_set", rpcCardPhotoSet);
    initializer.registerRpc("mp_card_report", rpcCardReport);
    initializer.registerRpc("mp_player_search", rpcPlayerSearch);
    initializer.registerRpc("mp_online_list", rpcOnlineList);
    initializer.registerRpc("mp_friends", rpcFriends);
    initializer.registerRpc("mp_friend_add", rpcFriendAdd);
    initializer.registerRpc("mp_friend_remove", rpcFriendRemove);
    initializer.registerBeforeAddFriends(denyFriends);
    initializer.registerBeforeDeleteFriends(denyFriends);
    initializer.registerBeforeBlockFriends(denyFriends);
    initializer.registerBeforeListMatches(denyListMatches);
    initializer.registerRtBefore("MatchCreate", denyRt);
    initializer.registerRtBefore("MatchmakerAdd", denyRt);
    initializer.registerRtBefore("ChannelJoin", denyRt);
    initializer.registerRtBefore("ChannelMessageSend", denyRt);
    initializer.registerRtBefore("PartyCreate", denyRt);
    initializer.registerRtBefore("StatusFollow", denyRt);
    initializer.registerRtBefore("StatusUpdate", denyRt);
    logger.info("F2Racing module %s loaded", MODULE_VERSION);
}

// keep InitModule from being dropped by any later minifier
!InitModule && InitModule.bind(null);
