// MpUiSignIn.cs — "Race real drivers" (sign in once: Google or guest) and "Pick your racing name" (checked live as
// the player types; a taken name offers 3 free ideas). Previews approved by Adi, Dec 9
// (/mnt/project-files/multiplayer/signin-name-preview.png). Shown on the first launch (the Menus lane's flow) and
// the first time the Multiplayer page opens without an account. Right: the racer card (Player ID, name, country,
// Google or guest).
using F2Online;
using UnityEngine;

static class MpUiSignIn
{
    static float U(float v) { return UiKit.U(v); }

    static string typed = "", claimWhy = "", claimLine = "", idText = "", googleNote = "";
    static bool claiming;
    internal static string GoogleNote { get { return googleNote; } }
    static readonly string[] counter = new string[MpNames.Max + 1];
    static string lastId = "";

    static string IdText()
    {
        string id = Mp.Account.PlayerId;
        if (id != lastId) { lastId = id; idText = id.Length == 10 ? id.Substring(0, 4) + " " + id.Substring(4, 3) + " " + id.Substring(7) : ""; }
        return idText;
    }

    static string Counter(int n)
    {
        n = Mathf.Clamp(n, 0, MpNames.Max);
        if (counter[n] == null) counter[n] = n + " / " + MpNames.Max;
        return counter[n];
    }

    static string CountryName()
    {
        int c = MenuProfile.Country;
        return c > 0 && c < MenuProfile.Countries.Length ? MenuProfile.Countries[c] : "Not set";
    }

    // ---------------------------------------------------------------- sign in
    internal static void DrawSignIn()
    {
        var acc = Mp.Account;
        if (Mp.Ready) acc.Start();
        // signed in: the name next (or done when there is one)
        if (acc.State == MpState.Online)
        {
            // (the name page is drawn at once: a frame with no page on it showed what is under the screens; ToName
            // keeps where the sign-in was headed: Menus lane, Dec 11)
            if (acc.Name.Length == 0) { MpScreens.ToName(); DrawName(); return; }
            MpScreens.Returning = true;                     // a racer that already had a name: straight on (Adi, Dec 13)
            MpScreens.SignInDone(); return;
        }
        var f = MpUi.Page("Multiplayer");
        float x = f.x0 + U(20), y = f.head + U(14), w = f.w * 0.5f;
        UiKit.Kicker(new Rect(x, y, w, U(14)), "Multiplayer", UiKit.RedOnInk, 9.5f);
        y += U(16);
        UiKit.Text(new Rect(x, y, w, U(64)), "RACE REAL\nDRIVERS", UiKit.HeavyItalic, 28f, UiKit.Fg, TextAnchor.UpperLeft);
        y += U(70);
        UiKit.Text(new Rect(x, y, U(360), U(34)), "Play with friends, or join drivers from around the world. Make your racer once: a Player ID and a name nobody else has.",
            UiKit.Body, 10.6f, UiKit.InkSub, TextAnchor.UpperLeft, true);
        y += U(46);
        bool busy = acc.State == MpState.Connecting;
        if (GoogleButton(new Rect(x, y, U(270), U(38)), !busy && Mp.Ready)) SignInGoogle();
        y += U(48);
        if (UiKit.SlantButton(new Rect(x, y, U(270), U(38)), acc.HasSavedGuest ? "Back to my guest racer" : "Play as guest", UiKit.Chosen, true, 13f, !busy && Mp.Ready)) acc.PlayAsGuest();
        y += U(48);
        string line = busy ? "Signing in..." : googleNote.Length > 0 ? googleNote : acc.Problem.Length > 0 ? acc.Problem
            : Mp.Ready ? "Google keeps your racer on any phone. A guest racer stays on this phone; you can add Google any time."
            : "Online opens when the game's servers go live.";
        bool bad = !busy && (googleNote.Length > 0 || acc.Problem.Length > 0);
        UiKit.Text(new Rect(x, y, U(320), U(30)), line, UiKit.Body, 9f, bad ? UiKit.BadInk : UiKit.InkMuted, TextAnchor.UpperLeft, true);
        if (acc.State == MpState.NoNet && UiKit.Link(new Rect(x, y + U(26), U(90), U(40)), "Try again", null, true, 10f)) acc.Retry();

        RacerCard(new Rect(f.x1 - U(300), f.head + U(14), U(290), U(250)), false);
        if (MpUi.BackLink(f, null)) MpScreens.Back();
        // the first launch can always go on without online
        if (UiKit.Link(new Rect(f.x1 - U(200), f.actY - U(22), U(200), U(44)), "Play offline for now", null, true, 11f, TextAnchor.MiddleRight))
            MpScreens.SignInDone();
    }

    // Google's own button style for dark pages (rounded, #131314 with a grey edge, the G mark): Google's sign-in rules
    static Texture2D gMark; static bool gTried;
    internal static bool GoogleButton(Rect r, bool enabled)
    {
        bool hit = UiKit.Press(r, enabled, out float p);
        UiKit.PushAlpha(enabled ? 1f : 0.4f);
        UiKit.Rect(r, new Color(0.557f, 0.569f, 0.561f), 999f);
        UiKit.Rect(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), Color.Lerp(new Color(0.075f, 0.075f, 0.078f), new Color(0.16f, 0.16f, 0.17f), p), 999f);
        if (!gTried) { gTried = true; gMark = Resources.Load<Texture2D>("Online/g_mark"); }
        const string label = "Continue with Google";
        float lw = UiKit.Width(label, UiKit.Semi, 11.5f), gs = U(16), tw = gs + U(10) + lw, x = r.center.x - tw * 0.5f;
        if (gMark != null && Event.current.type == EventType.Repaint) GUI.DrawTexture(new Rect(x, r.center.y - gs * 0.5f, gs, gs), gMark);
        UiKit.Text(new Rect(x + gs + U(10), r.y, lw + U(4), r.height), label, UiKit.Semi, 11.5f, new Color(0.89f, 0.89f, 0.89f));
        UiKit.PopAlpha();
        return hit;
    }

    static void SignInGoogle()
    {
        googleNote = "";
        MpGoogle.SignIn((token, err) =>
        {
            if (token != null) Mp.Account.SignInGoogle(token);
            else googleNote = err;
        });
    }

    // Settings, for a guest: add Google to this racer (or move to the racer that Google account already has)
    internal static void LinkGoogle()
    {
        if (!Mp.Ready) return;
        googleNote = "";
        MpGoogle.SignIn((token, err) =>
        {
            if (token == null) { googleNote = err; return; }
            Mp.Account.LinkGoogle(token, why =>
            {
                if (why == "google-used") Mp.Account.SwitchToGoogle(token);
                else if (why.Length > 0) googleNote = why == "net" ? "No connection. Try again" : "Google sign-in failed. Try again";
            });
        });
    }

    // ---------------------------------------------------------------- the racing name
    const string NameTitle = "PICK YOUR RACING NAME", NameRule = "3 to 16 characters: letters, numbers, _ and .  Start with a letter.";
    internal static void ShotName()
    {
        var a = Mp.Account;
        a.PlayerId = "4827193056"; a.Country = "IN";
        typed = "Speedy_Adi";
        a.Names.Text = typed; a.Names.Why = ""; a.Names.Line = MpNames.Say(""); a.Names.Busy = false;
    }

    static bool prefilled;
    const string NeedCountry = "Choose your country to continue.";
    static string countryTried = "";

    // the menus' driver name in the racing names' letters: spaces to _, other signs dropped, at most MpNames.Max
    static string NameFrom(string n)
    {
        if (string.IsNullOrEmpty(n) || n == "Driver") return "";
        var sb = new System.Text.StringBuilder(MpNames.Max);
        foreach (char c in n.Trim())
        {
            if (sb.Length >= MpNames.Max) break;
            if (c == ' ') { if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_'); }
            else if (char.IsLetterOrDigit(c) || c == '_' || c == '.') sb.Append(c);
        }
        return sb.ToString().Trim('_', '.');
    }

    internal static void DrawName()
    {
        // the country's search list, opened from its field below, instead of the page (Menus lane, Dec 11: MenuCountry.cs)
        if (CountryPicker.Open) { CountryPicker.Draw(); return; }
        var acc = Mp.Account;
        var nc = acc.Names;
        // a player who already gave a name on the menus' Welcome page doesn't type it again (Menus lane, Dec 10)
        if (!prefilled && typed.Length == 0 && acc.Name.Length == 0 && PlayerPrefs.GetInt("profileSet", 0) == 1)
        {
            prefilled = true;
            typed = NameFrom(MenuProfile.Name);
            if (typed.Length > 0) nc.Type(typed);
        }
        var f = MpUi.Page("Multiplayer  ·  Your racer");
        // the name and, under it, the country on this one page (Adi, Dec 11: no other page asks for them): the title on
        // one line and the rows a little closer make the room
        float x = f.x0 + U(20), y = f.head + U(8), w = f.w * 0.5f;
        UiKit.Kicker(new Rect(x, y, w, U(14)), "Your racer", UiKit.RedOnInk, 9.5f);
        y += U(15);
        UiKit.Text(new Rect(x, y, w, U(32)), NameTitle, UiKit.HeavyItalic, UiKit.Fit(NameTitle, UiKit.HeavyItalic, 26f, w, 16f), UiKit.Fg, TextAnchor.MiddleLeft);
        y += U(38);
        UiKit.Kicker(new Rect(x, y, w, U(12)), "Racing name", UiKit.InkMuted, 8.5f);
        y += U(14);
        var fr = new Rect(x, y, U(330), U(40));
        string s = MpUi.Field(fr, typed, MpNames.Max, "Your name", 15f);
        if (s != typed) { typed = s; claimWhy = ""; nc.Type(s); }
        float sk = UiKit.SlantW(fr.height);
        UiKit.Text(new Rect(fr.xMax - sk - U(60), fr.y, U(50), fr.height), Counter(typed.Length), UiKit.Heavy, 8.5f, UiKit.InkMuted, TextAnchor.MiddleRight);
        y += U(45);
        // the answer (nothing typed yet: the rule for a name)
        string why = claimWhy.Length > 0 ? claimWhy : nc.Why;
        string line = claimWhy.Length > 0 ? claimLine : nc.Line;
        bool ok = claimWhy.Length == 0 && !nc.Busy && (nc.Why == "" || nc.Why == "yours") && typed.Length > 0;
        float d = U(14);
        if (typed.Length > 0 && !nc.Busy)
        {
            var dr = new Rect(x, y, d, d);
            UiKit.Rect(dr, ok ? UiKit.GoodInk : UiKit.BadInk, 999f);
            UiKit.Icon(UiKit.Scale(dr, 0.72f), ok ? UiKit.IconCheck : UiKit.IconClose, UiKit.Paper);
        }
        if (typed.Length == 0) UiKit.Text(new Rect(x, y - U(1), U(330), U(16)), NameRule, UiKit.Body, 8.8f, UiKit.InkMuted);
        else UiKit.Text(new Rect(x + (!nc.Busy ? d + U(7) : 0f), y - U(1), U(320), U(16)), line, UiKit.Semi, 10.5f, UiKit.Fg);
        y += U(19);
        // ideas for a taken / reserved / rude name
        var ideas = nc.Ideas;
        bool showIdeas = !ok && claimWhy.Length == 0 && ideas.Length > 0 && !nc.Busy && typed.Length > 0;
        if (showIdeas)
        {
            float ix = x;
            for (int i = 0; i < ideas.Length && i < 3; i++)
            {
                float iw = UiKit.Width(ideas[i], UiKit.HeavyItalic, 11f) + U(30);
                if (UiKit.SlantButton(new Rect(ix, y, iw, U(28)), ideas[i], UiKit.Chosen, false, 11f)) { typed = ideas[i]; claimWhy = ""; nc.Type(typed); }
                ix += iw + U(8);
            }
            y += U(32);
        }
        // the country, under the name (flag and name; a tap opens the search list)
        UiKit.Kicker(new Rect(x, y, w, U(12)), "Country", UiKit.InkMuted, 8.5f);
        y += U(14);
        CountryPicker.Field(new Rect(x, y, U(330), U(40)));
        y += U(48);
        // the button needs both fields: a name that can be taken and a country (Adi, Dec 12; Menus lane). A racer that
        // already has a country (Google on a new phone) brings it, so it is not asked again
        if (MenuProfile.Country == 0 && acc.Country.Length > 0 && acc.Country != countryTried)
        {
            countryTried = acc.Country;
            int c0 = MenuProfile.CountryOf(acc.Country);
            if (c0 > 0) MenuProfile.SetCountry(c0);
        }
        bool nameOk = nc.CanClaim && !claiming && claimWhy.Length == 0 && typed == nc.Text;
        bool needCountry = MenuProfile.Country == 0;
        bool can = nameOk && !needCountry;
        if (UiKit.BlackButton(new Rect(x - U(4), y, U(230), U(40)), claiming ? "Taking..." : "Take this name", 14f, can))
        {
            claiming = true;
            string want = typed;
            acc.ClaimName(want, (w2, ideas2) =>
            {
                claiming = false;
                if (w2.Length == 0) { claimWhy = ""; MpScreens.SignInDone(); return; }
                claimWhy = w2; claimLine = MpNames.Say(w2, acc.NameDays);
                if (ideas2.Length > 0) { nc.Ideas = ideas2; }
            });
        }
        y += U(43);
        if (nameOk && needCountry)   // the one thing still missing, said under the dim button
            UiKit.Text(new Rect(x, y, U(330), U(14)), NeedCountry, UiKit.Semi, 9.5f, UiKit.RedOnInk);
        else if (!showIdeas)   // (with the ideas row the button is where this line is)
            UiKit.Text(new Rect(x, y, U(330), U(14)), acc.Name.Length == 0 || acc.NameDays == 0 ? "Your first change is free. After that, once every 30 days." : MpNames.Say("wait", acc.NameDays),
                UiKit.Body, 8.8f, UiKit.InkMuted);

        RacerCard(new Rect(f.x1 - U(300), f.head + U(14), U(290), U(250)), true);
        if (MpUi.BackLink(f, null)) MpScreens.Back();
    }

    // the racer card on the right: Player ID, the name as typed, country, Google or guest
    internal static void RacerCard(Rect r, bool named)
    {
        var acc = Mp.Account;
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        float s = UiKit.SlantW(r.height, UiKit.SkewPanel), x = r.x + s + U(10), w = r.width - 2f * s - U(14), y = r.y + U(16);
        string id = IdText();
        UiKit.Kicker(new Rect(x, y, w, U(12)), "Player ID", UiKit.InkMuted, 8f);
        y += U(13);
        if (id.Length > 0)
        {
            UiKit.Text(new Rect(x, y, w + U(10), U(26)), id, UiKit.HeavyItalic, 21f, UiKit.Fg);
            y += U(26);
            UiKit.Text(new Rect(x, y, w, U(12)), "Friends add you with this", UiKit.Body, 8.5f, UiKit.InkMuted);
            y += U(16);
        }
        else { UiKit.Text(new Rect(x, y, w, U(18)), "Given when you sign in", UiKit.HeavyItalic, 13f, UiKit.InkSub); y += U(24); }
        UiKit.Hair(x, x + w - s * 0.4f, y, UiKit.PaperTrack);
        y += U(10);
        UiKit.Kicker(new Rect(x - s * 0.1f, y, w, U(12)), "Racing name", UiKit.InkMuted, 8f);
        y += U(13);
        string nm = named ? (typed.Length > 0 ? typed : acc.Name) : acc.Name;
        UiKit.Text(new Rect(x - s * 0.12f, y, w, U(18)), nm.Length > 0 ? nm : named ? "Not picked yet" : "You pick it next", UiKit.HeavyItalic, 13.5f, nm.Length > 0 ? UiKit.Fg : UiKit.InkSub);
        y += U(24);
        UiKit.Kicker(new Rect(x - s * 0.2f, y, w, U(12)), "Country", UiKit.InkMuted, 8f);
        y += U(13);
        UiKit.Text(new Rect(x - s * 0.24f, y, w, U(18)), CountryName(), UiKit.HeavyItalic, 13.5f, UiKit.Fg);
        y += U(26);
        UiKit.Hair(x - s * 0.3f, x + w - s * 0.7f, y, UiKit.PaperTrack);
        y += U(10);
        if (acc.State != MpState.Online) { UiKit.Text(new Rect(x - s * 0.35f, y, w, U(28)), "Then: Play with friends, or join any room online.", UiKit.Body, 8.6f, UiKit.InkMuted, TextAnchor.UpperLeft, true); return; }
        if (acc.Google) { UiKit.Text(new Rect(x - s * 0.35f, y, w, U(14)), "Signed in with Google", UiKit.Semi, 10f, UiKit.Fg); UiKit.Text(new Rect(x - s * 0.38f, y + U(14), w, U(12)), "Your racer is safe on any phone.", UiKit.Body, 8.5f, UiKit.InkMuted); }
        else
        {
            UiKit.Text(new Rect(x - s * 0.35f, y, w, U(14)), "Playing as guest", UiKit.Semi, 10f, UiKit.Fg);
            UiKit.Text(new Rect(x - s * 0.38f, y + U(14), w - U(80), U(24)), "Add Google to keep this racer if you change phones.", UiKit.Body, 8.2f, UiKit.InkMuted, TextAnchor.UpperLeft, true);
            if (UiKit.SlantButton(new Rect(x + w - U(76), y + U(2), U(72), U(28)), "Add Google", UiKit.Chosen, false, 9f)) LinkGoogle();
        }
    }
}
