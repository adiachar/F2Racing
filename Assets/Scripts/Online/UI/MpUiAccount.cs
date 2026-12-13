// MpUiAccount.cs — "Your account" (Google Play's rule for apps with online accounts: a player can delete the account
// and its data from inside the game). Opened by tapping the player chip on the multiplayer page, or from Settings
// (MpMenu.OpenAccount). Left: what is kept and the actions (add Google for a guest, sign out, delete account, which
// asks once more before it deletes). Right: the racer card. Deleting removes the account on the server (its name,
// Player ID, country and every row tied to it go with it: f2_player is ON DELETE CASCADE) and this phone's keys.
using F2Online;
using UnityEngine;

static class MpUiAccount
{
    static float U(float v) { return UiKit.U(v); }

    static bool asking, deleting;
    static string note = "";
    static bool noteBad, shot;

    internal static void Reset() { asking = false; deleting = false; note = ""; noteBad = false; }

    internal static void Draw()
    {
        var acc = Mp.Account;
        if (!shot && !deleting && acc.State != MpState.Online && acc.State != MpState.Connecting) { MpScreens.OpenHub(); return; }
        var f = MpUi.Page("Account");
        float x = f.x0 + U(20), y = f.head + U(14), w = f.w * 0.5f;
        UiKit.Kicker(new Rect(x, y, w, U(14)), "Multiplayer", UiKit.RedOnInk, 9.5f);
        y += U(16);
        UiKit.Text(new Rect(x, y, w, U(34)), "YOUR ACCOUNT", UiKit.HeavyItalic, 28f, UiKit.Fg, TextAnchor.UpperLeft);
        y += U(40);
        UiKit.Text(new Rect(x, y, U(360), U(34)), "The server keeps your Player ID, racing name and country. Races and career stay on this phone.",
            UiKit.Body, 10.6f, UiKit.InkSub, TextAnchor.UpperLeft, true);
        y += U(46);
        float bw = U(270), bh = U(38);

        if (!asking)
        {
            if (!acc.Google)
            {
                if (MpUiSignIn.GoogleButton(new Rect(x, y, bw, bh), !deleting)) MpUiSignIn.LinkGoogle();
                y += U(48);
            }
            if (UiKit.SlantButton(new Rect(x, y, bw, bh), "Sign out", UiKit.Chosen, false, 13f, !deleting))
            {
                acc.SignOut();
                MpScreens.Close();
                return;
            }
            y += U(48);
            if (UiKit.SlantButton(new Rect(x, y, bw, bh), "Delete account", UiKit.Chosen, false, 13f, !deleting)) { asking = true; note = ""; }
            y += U(48);
        }
        else
        {
            // the one extra question: what goes, and that it can't come back
            float boxW = Mathf.Min(U(360), f.x1 - U(300) - x - U(24));        // clear of the racer card
            var box = new Rect(x - U(4), y - U(4), boxW, U(50));
            UiKit.Rect(box, UiKit.A(UiKit.Red, 0.14f), 6f);
            UiKit.Text(new Rect(x + U(6), y + U(2), boxW - U(16), U(44)),
                acc.Google ? "Delete your racer for good? Your Player ID, racing name and country are removed from the server. This can't be undone."
                           : "Delete your racer for good? Your Player ID, racing name and country are removed from the server, and a guest racer can't be got back.",
                UiKit.Body, 10f, UiKit.Fg, TextAnchor.UpperLeft, true);
            y += U(60);
            if (UiKit.SlantButton(new Rect(x, y, bw, bh), deleting ? "Deleting..." : "Delete for good", UiKit.Red, false, 13f, !deleting)) Delete();
            y += U(48);
            if (UiKit.SlantButton(new Rect(x, y, bw, bh), "Keep my account", UiKit.Chosen, false, 13f, !deleting)) asking = false;
            y += U(48);
        }
        string line = note.Length > 0 ? note : MpUiSignIn.GoogleNote;
        if (line.Length > 0) UiKit.Text(new Rect(x, y, U(320), U(30)), line, UiKit.Body, 9f, (note.Length == 0 || noteBad) ? UiKit.BadInk : UiKit.InkMuted, TextAnchor.UpperLeft, true);

        MpUiSignIn.RacerCard(new Rect(f.x1 - U(300), f.head + U(14), U(290), U(250)), false);
        if (MpUi.BackLink(f, null) && !deleting) { asking = false; MpScreens.Back(); }
    }

    static void Delete()
    {
        deleting = true;
        note = "";
        var rooms = Mp.RoomsIfMade;
        if (rooms != null) rooms.Leave();
        Mp.Account.DeleteAccount(ok =>
        {
            deleting = false;
            asking = false;
            if (ok) { MpScreens.Deleted(); return; }
            note = "Couldn't delete it: no connection. Try again."; noteBad = true;
        });
    }

    // DebugShots mpscreen=account / accountask
    internal static void Shot(bool ask)
    {
        var a = Mp.Account;
        a.PlayerId = "4827193056"; a.Name = "Speedy_Adi"; a.Country = "IN";
        asking = ask; shot = true;
    }
}
