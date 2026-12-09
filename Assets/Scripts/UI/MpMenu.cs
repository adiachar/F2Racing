// MpMenu.cs — the seam between the menus and the Multiplayer lane (Assets/Scripts/Online). The menus call only these; the
// Multiplayer lane fills the bodies (Mp.Account, rooms, lobby). All no-ops while there is no server: Ready stays false, so the
// menus skip the sign-in / racing-name steps of the first launch and keep the local welcome page.
public static class MpMenu
{
    public static bool Ready;                  // a server is live (Mp.Ready)
    public static bool IsGuest = true;         // not signed in with Google
    public static void OpenBrowser() { }       // the room browser: every public room, join
    public static void OpenCreateRoom() { }    // host: create a room
    public static void QuickJoin() { }         // the best open room
    public static void LinkGoogle() { }        // Settings > Account: a guest continues with Google
    public static void SignOut() { }
}
