// GameManagerAccount.cs — Settings > ACCOUNT (Adi, Dec 22: "in the settings I need an account section where I can sign
// out or sign in"), another part of GameManager. Menu only (hidden in a race), so nothing here runs while racing.
// Rows: who is signed in (tap: Your account, with Delete account), Sign in / Add Google (opens the sign-in or account
// page), Sign out (tap twice; a guest racer is kept on this phone and "Back to my guest racer" signs in to it again).
// The row texts are worked out at most twice a second while Settings is open, and only change with the account.
using UnityEngine;

public partial class GameManager
{
    string accWho = "", accName = "";
    int accKind = -1;                  // 0 no racer, 1 guest, 2 Google (the row texts were made for this)
    float accAt = -10, accOutArmedT = -10;

    // 0 no racer on this phone, 1 guest, 2 Google
    int AccKind()
    {
        if (!MpMenu.Ready) return 0;
        float now = Time.realtimeSinceStartup;
        if (now - accAt < 0.5f && accKind >= 0) return accKind;
        accAt = now;
        string n = MpMenu.RacerName();
        bool has = PlayerPrefs.GetString(F2Online.MpAccount.KDevice, "").Length > 0;   // a racer on this phone
        int k = !has ? 0 : Mp.Account.IsGoogle ? 2 : 1;
        if (k != accKind || n != accName)
        {
            accKind = k; accName = n;
            string who = n.Length > 0 ? n : "Your racer";
            accWho = k == 0 ? "Not signed in" : k == 1 ? who + "  ·  guest" : who + "  ·  Google";
        }
        return accKind;
    }

    SettingsUI.Tab AccountTab()
    {
        var acc = new SettingsUI.Tab("ACCOUNT") { noReset = true };
        acc.Button("Racer", "Your online racer. Tap for your account page: Player ID, racer card, delete account.",
            () => { AccKind(); return accWho; }, () => { CloseSettings(); MpMenu.OpenAccount(); }).Icon("helmet").HiddenWhen(() => InRace || !MpMenu.Ready);
        acc.Button("Sign in", "Google keeps your racer and settings on every phone. A guest racer stays on this phone only.",
            () => AccKind() == 1 ? "Add Google" : "Sign in", () => { CloseSettings(); MpMenu.OpenAccount(); })
            .Icon("check").HiddenWhen(() => InRace || !MpMenu.Ready || AccKind() == 2);
        acc.Button("Sign out", "Sign out of your racer on this phone. Google: sign in again any time. Guest: \"Back to my guest racer\" on the sign-in page brings it back. Tap twice.",
            () => Time.realtimeSinceStartup - accOutArmedT < 3f ? "Tap again to sign out" : "Sign out", AccSignOutTap)
            .Icon("exit").HiddenWhen(() => InRace || !MpMenu.Ready || AccKind() == 0);
        acc.Button("Online", "Online play is not available right now. Races and career work as usual.", () => "Offline", () => { })
            .Icon("warn").HiddenWhen(() => InRace || MpMenu.Ready);
        acc.Button("Account", "Sign in and sign out from the main menu's Settings.", () => "In the menu", () => { }).Icon("helmet").HiddenWhen(() => !InRace);
        return acc;
    }

    void AccSignOutTap()
    {
        float now = Time.realtimeSinceStartup;
        if (now - accOutArmedT >= 3f) { accOutArmedT = now; return; }
        accOutArmedT = -10;
        var rooms = Mp.RoomsIfMade; if (rooms != null) rooms.Leave();
        MpMenu.SignOut();
        accAt = -10;   // the rows again at once
        Flash("Signed out");
    }
}
