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

    // the racing name of this phone's racer ("" = none): live once signed in this launch, else the last profile the server
    // sent (mp.profile), without starting the account. Read on a page change, not per frame (MenuUI.SyncAccount).
    public static string RacerName()
    {
        if (!Ready) return "";
        if (MpScreens.SignedIn) return Mp.Account.Name;
        if (UnityEngine.PlayerPrefs.GetString(F2Online.MpAccount.KDevice, "").Length == 0) return "";
        var p = F2Online.MpJson.TryParse(UnityEngine.PlayerPrefs.GetString(F2Online.MpAccount.KProfile, ""));
        return p == null ? "" : F2Online.MpJson.Str(p, "name");
    }
}
