// MpMenu.cs — the seam between the menus and the Multiplayer lane (Assets/Scripts/Online). The menus call only these; they
// open the multiplayer screens (MpScreens). Without a server (Mp.Ready false) Ready is false, nothing opens, and the menus
// keep the local welcome page on the first launch.
public static class MpMenu
{
    public static bool Ready { get { return MpScreens.Ready; } }       // a server is live (Mp.Ready)
    public static bool IsGuest { get { return !MpScreens.SignedIn || MpScreens.IsGuest; } } // not signed in with Google
    public static void OpenHub() { MpScreens.OpenHub(); }              // the Play multiplayer hub
    public static void OpenRanked() { MpScreens.OpenHub(); }           // Home's Ranked card (the Multiplayer lane points this at the Ranked screen; sign-in first if needed)
    public static void OpenBrowser() { MpScreens.OpenBrowser(); }      // the room browser: every public room, join
    public static void OpenCreateRoom() { MpScreens.OpenCreateRoom(); } // host: create a room
    public static void QuickJoin() { MpScreens.QuickJoin(); }          // the best open room
    public static void LinkGoogle() { MpScreens.LinkGoogle(); }        // Settings > Account: a guest continues with Google
    public static void SignOut() { MpScreens.SignOut(); }
    public static bool ReturningRacer { get { return MpScreens.Returning; } }   // signed in to a racer that already had a name
    public static void OpenAccount() { MpScreens.OpenAccount(); }      // Settings > Account: sign out, delete account (Google Play's rule)

    // the racing name of this phone's racer ("" = none). Live from the account once it is made (also in the moment after
    // a name is taken, while the account reloads its profile: Dec 11, the Welcome page asked the name again because this
    // looked only at "online"), else the last profile the server sent (mp.profile), without starting the account.
    // Read on a page change, not per frame (MenuUI.SyncAccount).
    public static string RacerName()
    {
        if (!Ready) return "";
        if (UnityEngine.PlayerPrefs.GetString(F2Online.MpAccount.KDevice, "").Length == 0) return "";   // no racer on this phone
        string n = Mp.Account.Name;
        if (n.Length > 0 || MpScreens.SignedIn) return n;
        var p = F2Online.MpJson.TryParse(UnityEngine.PlayerPrefs.GetString(F2Online.MpAccount.KProfile, ""));
        return p == null ? "" : F2Online.MpJson.Str(p, "name");
    }

    // one country (Adi, Dec 11: asked once, on the racing-name page): the menus' country (MenuProfile) goes to the racer as
    // soon as its account is online, and a racer that already has one (Google on a new phone) brings it to a phone that
    // has none. Called when a country is picked and when the menus see a racer; the account's Changed event does the
    // rest, so nothing runs per frame.
    static bool countryDue, hooked;
    static readonly System.Action<bool> countrySent = ok => { };
    public static void CountryChanged()
    {
        if (!Ready || UnityEngine.PlayerPrefs.GetString(F2Online.MpAccount.KDevice, "").Length == 0) return;   // no racer to tell
        countryDue = true;
        if (!hooked) { hooked = true; Mp.Account.Changed += CountrySync; }
        CountrySync();
    }
    static void CountrySync()
    {
        if (!countryDue) return;
        var acc = Mp.Account;
        if (acc.State != F2Online.MpState.Online) return;
        countryDue = false;
        if (MenuProfile.Country == 0) { int c = MenuProfile.CountryOf(acc.Country); if (c > 0) MenuProfile.SetCountry(c); return; }
        string cc = MenuProfile.Iso(MenuProfile.Country);
        if (cc != acc.Country) acc.SetCountry(cc, countrySent);
    }
}
