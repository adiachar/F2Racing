// MpScreens.cs — the multiplayer screens and their entry points for the menus (Docs/MULTIPLAYER.md). The Menus lane
// owns the Play page's Multiplayer tile, the first-launch order and the Settings account row, and calls these; the
// Multiplayer lane owns the screens behind them: the Play multiplayer hub, sign-in and racing name, the room list,
// host a room, the room (grid, ready, ghost, chat) and the results back in the room.
//  * Open: a multiplayer screen is showing. The menus skip drawing their own page while it is (MpUiHost draws the
//    screen on top, in its own OnGUI, so nothing else is needed). Closed fires when the player leaves the screens.
//  * Nothing here runs until the first Open: MpUiHost is made then, and it is switched off whenever no screen shows.
//  * Without a server yet (Mp.Ready false) there are no rooms and no counts (nothing made up is shown; Adi, Dec 9:
//    "make sure the numbers are real"). Screenshots (Shot) use test rooms.
using System;
using F2Online;
using UnityEngine;

public static class MpScreens
{
    public enum Page { None, Hub, SignIn, Name, Rooms, Host, Lobby, Results, Account, Players }

    internal static Page Cur = Page.None;
    static Page afterSignIn = Page.Hub;
    static Action firstLaunchDone;
    public static Action Closed;
    // the sign-in found a racer that already has a name (Google on a new phone): the first launch skips the setup pages
    public static bool Returning;                     // the player left the multiplayer screens (back to the Play page)

    public static bool Open { get { return Cur != Page.None; } }
    public static bool Ready { get { return Mp.Ready; } }                    // the server is known
    public static bool SignedIn { get { return Mp.Ready && Mp.Account.State == MpState.Online; } }
    public static bool IsGuest { get { return SignedIn && !Mp.Account.Google; } }
    public static bool Live { get { return Mp.Ready || Mp.TestRooms; } }     // a server (or the screenshots' test rooms)
    // friends online, as initials for the hub's avatars, and its line ("3 friends online"); null until the friends
    // list comes from the server (phase 2): never made up
    public static string[] FriendsOnline;
    public static string FriendsLine = "";

    // the Play page's Multiplayer tile
    public static void OpenHub() { Go(NeedsSignIn() ? Page.SignIn : Page.Hub, Page.Hub); }
    public static void OpenBrowser() { Go(NeedsSignIn() ? Page.SignIn : Page.Rooms, Page.Rooms); }
    // find drivers, friends (MpUiPlayers)
    public static void OpenPlayers()
    {
        if (NeedsSignIn()) { Go(Page.SignIn, Page.Hub); return; }
        Go(Page.Players, Page.Hub);
        MpUiPlayers.Open();
    }
    public static void OpenCreateRoom() { Go(NeedsSignIn() ? Page.SignIn : Page.Host, Page.Host); }
    public static void QuickJoin()
    {
        if (NeedsSignIn()) { Go(Page.SignIn, Page.Hub); return; }
        Go(Page.Rooms, Page.Rooms);
        MpUiRooms.QuickJoin();
    }

    // first launch: sign-in, then the racing name; done() when the player has a name (or chose to play offline)
    public static void OpenSignIn(Action done)
    {
        firstLaunchDone = done;
        Go(Page.SignIn, Page.None);
    }

    // "Your account" (sign out, delete account): the hub's player chip, or Settings (MpMenu.OpenAccount)
    public static void OpenAccount()
    {
        if (NeedsSignIn()) { Go(Page.SignIn, Page.Hub); return; }
        MpUiAccount.Reset();
        Go(Page.Account, Page.Hub);
    }

    // the account is gone (MpUiAccount): the sign-in page, which says so
    internal static void Deleted() { Go(Page.SignIn, Page.Hub); }

    // Settings, for a guest: keep this racer on any phone
    public static void LinkGoogle() { MpUiSignIn.LinkGoogle(); }
    public static void SignOut() { if (Mp.Ready) Mp.Account.SignOut(); }

    // Draw: kept for the menus' seam; MpUiHost already draws the open screen
    public static void Draw() { }

    public static void Back()
    {
        switch (Cur)
        {
            case Page.Rooms: case Page.Host: case Page.Account: case Page.Players: Go(Page.Hub, afterSignIn); break;
            case Page.Lobby: case Page.Results: Mp.Rooms.Leave(); Go(Page.Rooms, afterSignIn); break;
            case Page.Name:
                if (firstLaunchDone != null) SignInDone();          // first launch: back = play offline for now (SignIn would send the guest straight back here)
                else Close();                                       // from the Multiplayer page: back leaves multiplayer (SignIn sent the signed-in guest straight back here: Back did nothing; Menus lane, Dec 11)
                break;
            default: Close(); break;
        }
    }

    // a room race starts (GameManagerOnline): the screens go, the room and the link stay
    public static void Hide()
    {
        Cur = Page.None;
        MpUiHost.Sync();
    }

    // after a room race: the room's page again (its results while the room shows them)
    public static void ShowRoom()
    {
        if (!Mp.Ready || Mp.Rooms.Lobby == null) return;
        Go(Mp.Rooms.Lobby.Phase == MpPhase.Results ? Page.Results : Page.Lobby, Page.Hub);
    }

    public static void Close()
    {
        Cur = Page.None;
        if (Mp.Ready) { if (watching) Mp.Rooms.Watch(false); Mp.Account.Stop(); }
        watching = false;
        MpUiHost.Sync();
        if (Closed != null) Closed();
    }

    // previews and screenshots (DebugShots menu=mp mpscreen=...): open a screen on test data
    public static void Shot(string screen)
    {
        Mp.TestRooms = true;
        if (screen == "hub" || screen == "hubrank" || screen == "") { FriendsOnline = new[] { "KR", "M7", "TT" }; FriendsLine = "3 friends online"; }
        if (screen == "hubrank") MpUiHub.ShotRank();   // (the hub with a made-up rank)
        switch (screen)
        {
            case "signin": Go(Page.SignIn, Page.Hub); break;
            case "name": Go(Page.Name, Page.Hub); MpUiSignIn.ShotName(); break;
            case "rooms": Go(Page.Rooms, Page.Rooms); break;
            case "account": case "accountask": Go(Page.Account, Page.Hub); MpUiAccount.Shot(screen == "accountask"); break;
            case "host": Go(Page.Host, Page.Host); break;
            case "lobby": Go(Page.Rooms, Page.Rooms); MpUiRooms.ShotLobby(false); break;
            case "results": Go(Page.Rooms, Page.Rooms); MpUiRooms.ShotLobby(true); break;
            case "players": case "friends": case "card": Go(Page.Players, Page.Hub); MpUiPlayers.Open(); MpUiPlayers.Shot(screen); break;
            case "invite": Go(Page.Rooms, Page.Rooms); MpUiRooms.ShotLobby(false); MpUiPlayers.Open(); MpUiRooms.ShotInvite(); break;
            default: Go(Page.Hub, Page.Hub); break;
        }
    }

    static bool NeedsSignIn()
    {
        if (!Mp.Ready) return false;
        Mp.Account.Start();
        return Mp.Account.State == MpState.NeedSignIn || (Mp.Account.State == MpState.Online && Mp.Account.Name.Length == 0);
    }

    // sign in -> the racing name, keeping where the sign-in was headed. (Menus lane, Dec 11: Go(Name, Cur) made that
    // "SignIn", and after "Take this name" the screens went SignIn -> SignInDone -> SignIn for ever: a blank page with
    // no way out, for a player who signs in from the Multiplayer page. Found with Tools/Shots/flow_signin.py.)
    internal static void ToName()
    {
        Cur = Page.Name;
        MpUiHost.Sync();
    }

    internal static void Go(Page s, Page after)
    {
        if (s == Page.SignIn || s == Page.Name) afterSignIn = after;
        Cur = s;
        if (s == Page.Rooms) Mp.Rooms.Refresh();
        MpUiHost.Sync();
    }

    // the live link and the counts while a rooms screen shows, once the account is signed in (MpUiHost, each frame)
    static bool watching;
    internal static void KeepWatch()
    {
        if (watching || !Mp.Ready || Cur == Page.SignIn || Cur == Page.Name || Mp.Account.State != MpState.Online) return;
        watching = true;
        Mp.Rooms.Watch(true);
    }

    // the sign-in steps finished (a name was taken, or "play offline for now")
    internal static void SignInDone()
    {
        if (firstLaunchDone != null) { var d = firstLaunchDone; firstLaunchDone = null; Cur = Page.None; MpUiHost.Sync(); d(); return; }
        if (afterSignIn == Page.None) { Close(); return; }
        Go(afterSignIn, afterSignIn);
    }
}

// draws the open multiplayer screen over the menus; enabled only while one is open
public sealed class MpUiHost : MonoBehaviour
{
    static MpUiHost host;

    internal static void Sync()
    {
        if (host == null)
        {
            if (!MpScreens.Open) return;
            var go = new GameObject("MpUi");
            DontDestroyOnLoad(go);
            host = go.AddComponent<MpUiHost>();
        }
        host.enabled = MpScreens.Open;
    }

    void Awake() { useGUILayout = false; }      // GUI.* only: no extra Layout pass (as GameManager)

    void OnGUI()
    {
        GUI.depth = -20;                       // over the menus' own OnGUI
        UiKit.Refresh();
        if (Event.current.type == EventType.Repaint) MpScreens.KeepWatch();
        UiKit.Exact = true;                    // the front end's exact colours (UiKit.Exact), as MenuUI draws them
        try
        {
            switch (MpScreens.Cur)
            {
                case MpScreens.Page.Hub: MpUiHub.Draw(); break;
                case MpScreens.Page.SignIn: MpUiSignIn.DrawSignIn(); break;
                case MpScreens.Page.Name: MpUiSignIn.DrawName(); break;
                case MpScreens.Page.Rooms: MpUiRooms.DrawList(); break;
                case MpScreens.Page.Host: MpUiRooms.DrawHost(); break;
                case MpScreens.Page.Lobby: MpUiRooms.DrawLobby(false); break;
                case MpScreens.Page.Results: MpUiRooms.DrawLobby(true); break;
                case MpScreens.Page.Account: MpUiAccount.Draw(); break;
                case MpScreens.Page.Players: MpUiPlayers.Draw(); break;
            }
        }
        finally { UiKit.Exact = false; }
    }
}
