// MpMenu.cs — the seam between the menus and the Multiplayer lane (Assets/Scripts/Online). The menus call only these; they
// open the multiplayer screens (MpScreens). Without a server (Mp.Ready false) Ready is false, nothing opens, and the menus
// keep the local welcome page on the first launch.
public static class MpMenu
{
    public static bool Ready { get { return MpScreens.Ready; } }       // a server is live (Mp.Ready)
    public static bool IsGuest { get { return !MpScreens.SignedIn || MpScreens.IsGuest; } } // not signed in with Google
    public static void OpenHub() { MpScreens.OpenHub(); }              // the Play multiplayer hub
    public static void OpenBrowser() { MpScreens.OpenBrowser(); }      // the room browser: every public room, join
    public static void OpenCreateRoom() { MpScreens.OpenCreateRoom(); } // host: create a room
    public static void QuickJoin() { MpScreens.QuickJoin(); }          // the best open room
    public static void LinkGoogle() { MpScreens.LinkGoogle(); }        // Settings > Account: a guest continues with Google
    public static void SignOut() { MpScreens.SignOut(); }
}
