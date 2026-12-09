// MpScreens.cs — the multiplayer screens' entry points for the menus (Docs/MULTIPLAYER.md). The Menus lane owns the
// Multiplayer hub page, the first-launch order and the Settings account row, and calls these; the Multiplayer lane
// owns the screens behind them (room browser, create room, room lobby with chat, sign-in and racing name).
//  * Open: a multiplayer screen is showing; the menu then calls Draw() from its OnGUI instead of its own page.
//  * The screens are being built (previews first, Adi's OK): until then the calls below do nothing and Open stays
//    false, so wiring them now is safe.
public static class MpScreens
{
    public static bool Open { get; private set; }

    public static bool Ready { get { return Mp.Ready; } }                    // the server is known (else hide online)
    public static bool SignedIn { get { return Mp.Ready && Mp.Account.State == F2Online.MpState.Online; } }
    public static bool IsGuest { get { return SignedIn && !Mp.Account.Google; } }

    public static void OpenBrowser() { }        // the room list: every public room, join, quick join, create
    public static void OpenCreateRoom() { }     // host a room
    public static void QuickJoin() { }          // straight into the best room with space
    public static void OpenSignIn() { }         // first launch: "Race real drivers" (Google / guest), then the name
    public static void LinkGoogle() { }         // Settings, for a guest: keep this racer on any phone
    public static void SignOut() { }

    public static void Draw() { }               // the open screen (IMGUI, UiKit look)
    public static void Back() { Open = false; }
}
