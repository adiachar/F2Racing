// MpUiHub.cs — the Play multiplayer page (Adi, Dec 9: "make sure our play multiplayer UI looks better, I want you to
// design it"; preview /mnt/project-files/multiplayer/hub-redesign-preview.png). Left: a slanted hero panel over a
// baked grid render (Resources/Online/mp_hero, one texture loaded on first open) with the live count, QUICK MATCH,
// Join a room / Host a room, friends and Join by code. Right: the events, shown locked for now. Top: the brand,
// "‹ MODES" and the player's chip (name, country, Player ID).
using F2Online;
using FormulaSim;
using UnityEngine;

static class MpUiHub
{
    static float U(float v) { return UiKit.U(v); }
    const float Sk = 6f;                         // the hero and the event cards lean a little less than buttons

    static Texture2D hero; static bool heroTried;
    static int liveN = -2, roomsN = -2, pingN = -2;
    static string liveText = "", roomsText = "", pingText = "", idText = "", initials = "", shownName = "";
    static string[] evTrack;

    static void Strings()
    {
        var r = Mp.Rooms;
        if (r.DriversOnline != liveN)
        {
            liveN = r.DriversOnline;
            liveText = liveN >= 0 ? "LIVE  ·  " + liveN.ToString("N0") + (liveN == 1 ? " DRIVER ONLINE" : " DRIVERS ONLINE")
                : MpScreens.Live ? "CONNECTING" : "SERVERS OPEN SOON";
        }
        if (r.RoomsOpen != roomsN) { roomsN = r.RoomsOpen; roomsText = roomsN < 0 ? "See every room" : roomsN == 1 ? "1 room open" : roomsN + " rooms open"; }
        if (r.BestPingMs != pingN) { pingN = r.BestPingMs; pingText = pingN < 0 ? "The best room for you, in seconds" : "Best room near you  ·  " + pingN + " ms"; }
        string nm = Mp.Ready && Mp.Account.Name.Length > 0 ? Mp.Account.Name : MenuProfile.Name;
        if (nm != shownName)
        {
            shownName = nm;
            initials = nm.Length >= 2 ? nm.Substring(0, 2).ToUpperInvariant() : nm.ToUpperInvariant();
            string id = Mp.Ready ? Mp.Account.PlayerId : "";
            idText = id.Length == 10 ? "ID " + id.Substring(0, 4) + " " + id.Substring(4, 3) + " " + id.Substring(7) : "";
        }
        if (evTrack == null)
        {
            var ev = Mp.Events; evTrack = new string[ev.Length];
            for (int i = 0; i < ev.Length; i++)
                evTrack[i] = ev[i].Track >= 0 && ev[i].Track < Circuits.All.Length ? Circuits.All[ev[i].Track].name : "";
        }
    }

    internal static void Draw()
    {
        Strings();
        var f = UiKit.PaperFrame();
        UiKit.PaperPage();
        UiKit.Masthead(f, UiKit.NavNone, false, null);
        float cy = f.safe.y + U(28);
        float bw = RggLogo.SymbolWidth(U(21f)) + U(16);   // the masthead logo's width (UiKit.Masthead, no nav)
        var e = Event.current;
        if (UiKit.Link(new Rect(f.x0 + bw, cy - U(22), U(90), U(44)), "‹  Modes", null, true, 9.5f)
            || (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)) { if (e.type == EventType.KeyDown) e.Use(); MpScreens.Close(); return; }
        float chipX = PlayerChip(new Rect(f.x1, cy - U(14), 0f, U(28)));
        PlayersPill(new Rect(chipX - U(8), cy - U(14), 0f, U(28)));

        float top = f.head + U(2), bottom = f.bottom - U(14);
        var heroR = new Rect(f.x0 + U(10), top, f.w * 0.565f, bottom - top);
        Hero(heroR);
        Events(new Rect(heroR.xMax + U(16), top, f.x1 - heroR.xMax - U(16), bottom - top));
    }

    // "Players": find drivers and friends (MpUiPlayers); a dot with the number of friend requests
    static readonly int userGlyph = UiKit.GlyphIndex("user");
    static int asksN = -1; static string asksText = ""; static float friendsAt;
    static void PlayersPill(Rect r)
    {
        if (!Mp.Ready && !Mp.TestRooms) return;
        if (MpScreens.SignedIn && Event.current.type == EventType.Repaint && Time.unscaledTime > friendsAt)
        {
            friendsAt = Time.unscaledTime + 60f;           // friend requests for the dot, once a minute while the hub shows
            Mp.Players.LoadFriends();
            MpUiPlayers.PushMyCard();
        }
        int asks = Mp.Players.FriendAsks;
        if (asks != asksN) { asksN = asks; asksText = asks > 0 ? asks.ToString() : ""; }
        float tw = UiKit.Width("PLAYERS", UiKit.HeavyItalic, 9.5f), w = U(12) + U(14) + U(6) + tw + U(12) + (asksText.Length > 0 ? U(16) : 0f);
        var pr = new Rect(r.x - w, r.y, w, r.height);
        bool hit = UiKit.Press(pr, true, out float p);
        UiKit.Rect(pr, Color.Lerp(UiKit.Chip, UiKit.ChipHi, p), 999f);
        float x = pr.x + U(12);
        UiKit.Glyph(new Rect(x, pr.center.y - U(7), U(14), U(14)), userGlyph, UiKit.Fg);
        x += U(20);
        UiKit.Text(new Rect(x, pr.y, tw + U(4), pr.height), "PLAYERS", UiKit.HeavyItalic, 9.5f, UiKit.Fg);
        if (asksText.Length > 0)
        {
            var b = new Rect(x + tw + U(4), pr.center.y - U(6.5f), U(13), U(13));
            UiKit.Rect(b, UiKit.Fg, 999f);
            UiKit.Text(b, asksText, UiKit.Heavy, 7f, UiKit.Paper, TextAnchor.MiddleCenter);
        }
        if (hit) MpScreens.OpenPlayers();
    }

    static float PlayerChip(Rect r)
    {
        float nw = UiKit.Width(shownName, UiKit.HeavyItalic, 10.5f), iw = idText.Length > 0 ? UiKit.Width(idText, UiKit.Heavy, 7.8f) + U(8) : 0f;
        string cc = Mp.Ready ? Mp.Account.Country : "";
        float w = U(6) + r.height - U(6) + U(7) + (cc.Length > 0 ? U(22) : 0f) + nw + U(6) + iw + U(10);
        var pr = new Rect(r.x - w, r.y, w, r.height);
        UiKit.Rect(pr, UiKit.Chip, 999f);
        if (Mp.Ready && UiKit.Press(pr, true, out float _)) MpScreens.OpenAccount();   // tap: your account (sign out, delete)
        float x = pr.x + U(4), d = r.height - U(8);
        MpUi.Avatar(new Rect(x, pr.y + U(4), d, d), initials, false);
        x += d + U(7);
        if (cc.Length > 0) x += MpUi.Cc(new Rect(x, pr.y, U(20), pr.height), cc);
        UiKit.Text(new Rect(x, pr.y, nw + U(4), pr.height), shownName, UiKit.HeavyItalic, 10.5f, UiKit.Fg);
        x += nw + U(6);
        if (iw > 0f) UiKit.Text(new Rect(x, pr.y, iw, pr.height), idText, UiKit.Heavy, 7.8f, UiKit.InkMuted);
        return pr.x;
    }

    static void Hero(Rect r)
    {
        if (!heroTried) { heroTried = true; hero = Resources.Load<Texture2D>("Online/mp_hero"); }
        float s = UiKit.SlantW(r.height, Sk);
        if (Event.current.type == EventType.Repaint)
        {
            if (hero != null) GUI.DrawTexture(r, hero, ScaleMode.ScaleAndCrop, false);
            else UiKit.Rect(r, UiKit.ChipHi);
        }
        // the text side dark, the picture showing on the right; a dark floor for the tiles
        // (the two halves meet on a whole pixel: a fractional seam shows as a thin light line)
        float x0 = Mathf.Round(r.x), km = Mathf.Round(r.x + r.width * 0.5f), x1 = Mathf.Round(r.xMax);
        UiKit.Gradient(new Rect(x0, r.y, km - x0, r.height), UiKit.A(UiKit.Paper, 0.97f), UiKit.A(UiKit.Paper, 0.86f), 0f, true);
        UiKit.Gradient(new Rect(km, r.y, x1 - km, r.height), UiKit.A(UiKit.Paper, 0.86f), UiKit.A(UiKit.Paper, 0.12f), 0f, true);
        float fh = r.height * 0.42f;
        UiKit.Gradient(new Rect(r.x, r.yMax - fh, r.width, fh), UiKit.A(UiKit.Paper, 0f), UiKit.A(UiKit.Paper, 0.94f));
        // the lean: page-coloured wedges over the top-left and bottom-right corners, the accent along the top
        float far = U(60);
        UiKit.Slant(new Rect(r.x - far, r.y, far + s, r.height), UiKit.Paper, Sk);
        UiKit.Slant(new Rect(r.xMax - s, r.y, far + s, r.height), UiKit.Paper, Sk);
        float bh = Mathf.Max(3f, Mathf.Round(U(3.6f))), sb = UiKit.SlantW(bh, Sk);
        UiKit.Slant(new Rect(r.x + s - sb, r.y, r.width - s + sb, bh), UiKit.Team, Sk);

        float x = r.x + s * 0.55f + U(26), y = r.y + U(18), w = r.width * 0.62f;
        // live pill
        float lw = UiKit.Width(liveText, UiKit.Heavy, 8f) + U(30);
        var lp = new Rect(x, y, lw, U(18));
        UiKit.Rect(lp, UiKit.A(Color.black, 0.45f), 999f);
        UiKit.Dot(new Vector2(lp.x + U(10), lp.center.y), 2.6f, liveN >= 0 ? UiKit.GoodInk : UiKit.InkSub);
        UiKit.Text(new Rect(lp.x + U(18), lp.y, lw, lp.height), liveText, UiKit.Heavy, 8f, UiKit.Fg);
        y += U(26);
        float ts = UiKit.Fit("PLAY MULTIPLAYER", UiKit.HeavyItalic, 30f, r.width - (x - r.x) - U(20), 20f);
        UiKit.Text(new Rect(x, y, r.width, U(36)), "PLAY MULTIPLAYER", UiKit.HeavyItalic, ts, UiKit.Fg);
        y += U(38);
        UiKit.Text(new Rect(x, y, Mathf.Min(w, U(250)), U(30)), "Up to 20 drivers on one grid. Race your friends, or anyone, anywhere.", UiKit.Body, 10f, UiKit.InkSoft, TextAnchor.UpperLeft, true);
        y += U(40);
        if (UiKit.BlackButton(new Rect(x - U(4), y, U(232), U(42)), "Quick match", 15f)) MpScreens.QuickJoin();
        y += U(46);
        UiKit.Text(new Rect(x, y, U(240), U(14)), pingText, UiKit.Semi, 8.5f, UiKit.InkSub);
        y += U(20);
        float tw = U(142), th = U(46);
        if (HeroTile(new Rect(x - U(6), y, tw, th), UiKit.IconFlag, "JOIN A ROOM", roomsText)) MpScreens.OpenBrowser();
        if (HeroTile(new Rect(x - U(6) + tw + U(9), y, tw, th), UiKit.IconPlus, "HOST A ROOM", "Your rules")) MpScreens.OpenCreateRoom();

        // footer: friends online (from the server's friends list, phase 2), invite, join by code. The links keep
        // their room: the friends line gives way first when the hero is narrow.
        float fy = r.yMax - U(30), fx = x - s * 0.3f;
        float invW = UiKit.Width("INVITE FRIENDS", UiKit.HeavyItalic, 9f), joinW = UiKit.Width("JOIN BY CODE", UiKit.HeavyItalic, 9f);
        float joinX = r.xMax - s - U(22) - joinW;
        var fr = MpScreens.FriendsOnline;
        if (fr != null && fr.Length > 0)
        {
            float d = U(20);
            for (int i = 0; i < fr.Length && i < 3; i++) MpUi.Avatar(new Rect(fx + d * 0.72f * i, fy, d, d), fr[i], true);
            float ax = fx + d * (0.72f * (Mathf.Min(3, fr.Length) - 1) + 1f) + U(8);
            float flw = UiKit.Width(MpScreens.FriendsLine, UiKit.Semi, 9f);
            fx = ax;
            if (ax + flw + U(14) + invW + U(16) <= joinX)
            {
                UiKit.Text(new Rect(ax, fy, flw + U(4), d), MpScreens.FriendsLine, UiKit.Semi, 9f, UiKit.InkSoft);
                fx = ax + flw + U(14);
            }
        }
        if (UiKit.Link(new Rect(fx, fy - U(12), invW + U(8), U(44)), "Invite friends", null, true, 9f)) MpScreens.OpenCreateRoom();
        if (UiKit.Link(new Rect(joinX - U(8), fy - U(12), joinW + U(8), U(44)), "Join by code", null, true, 9f, TextAnchor.MiddleRight))
        {
            MpScreens.OpenBrowser();
            MpUiRooms.OpenCode();
        }
    }

    // a hero tile: raised grey slanted block, a line icon, the title and a grey line
    static bool HeroTile(Rect r, int icon, string title, string sub)
    {
        bool hit = UiKit.Press(r, true, out float p);
        UiKit.Slant(r, UiKit.A(Color.Lerp(UiKit.Chosen, UiKit.ChosenHi, p), 0.94f));
        float sk = UiKit.SlantW(r.height), ix = r.x + sk + U(8), isz = U(18);
        UiKit.Outline(new Rect(ix, r.center.y - U(11), U(22), U(22)), UiKit.Fg, 3f, Mathf.Max(1.5f, U(1.4f)));
        UiKit.Icon(new Rect(ix + U(2), r.center.y - isz * 0.5f, isz, isz), icon, UiKit.Fg);
        float tx = ix + U(30), tw2 = r.xMax - sk - tx;
        UiKit.Text(new Rect(tx, r.center.y - U(13), tw2 + U(6), U(15)), title, UiKit.HeavyItalic, UiKit.Fit(title, UiKit.HeavyItalic, 11.5f, tw2, 8f), UiKit.Fg);
        UiKit.Text(new Rect(tx - U(1), r.center.y + U(2), tw2, U(12)), sub, UiKit.Semi, 8.3f, UiKit.InkSub);
        return hit;
    }

    static void Events(Rect r)
    {
        UiKit.Text(new Rect(r.x + U(4), r.y, r.width, U(22)), "EVENTS", UiKit.HeavyItalic, 15f, UiKit.Fg);
        float pw = UiKit.Width("LOCKED", UiKit.Heavy, 7.8f) + U(26);
        var pill = new Rect(r.xMax - pw - U(6), r.y + U(3), pw, U(16));
        UiKit.Rect(pill, UiKit.Chip, 999f);
        UiKit.Glyph(new Rect(pill.x + U(6), pill.y + U(3), U(10), U(10)), UiKit.GlyphIndex("lockc"), UiKit.InkSub);
        UiKit.Text(new Rect(pill.x + U(18), pill.y, pw, pill.height), "LOCKED", UiKit.Heavy, 7.8f, UiKit.InkSub);
        var ev = Mp.Events;
        float y = r.y + U(28), ch = U(56), gap = U(7);
        for (int i = 0; i < ev.Length && y + ch <= r.yMax - U(16); i++)
        {
            var c = new Rect(r.x, y, r.width, ch);
            UiKit.Slant(c, UiKit.Chip, Sk);
            float s = UiKit.SlantW(ch, Sk), x = c.x + s + U(6);
            UiKit.Icon(new Rect(x, c.center.y - U(13), U(26), U(26)), UiKit.IconTrophy, UiKit.A(UiKit.Fg, 0.42f));
            x += U(38);
            float tw = c.xMax - s - U(30) - x;
            string t = UiKit.Upper(ev[i].Title);
            UiKit.Text(new Rect(x, c.center.y - U(15), tw + U(6), U(16)), t, UiKit.HeavyItalic, UiKit.Fit(t, UiKit.HeavyItalic, 11.5f, tw, 8f), UiKit.InkSoft);
            UiKit.Text(new Rect(x - U(1), c.center.y + U(1), tw, U(13)), ev[i].Detail, UiKit.Semi, 8.4f, UiKit.InkMuted);
            if (evTrack[i].Length > 0) UiKit.Text(new Rect(x - U(2), c.center.y + U(12), tw, U(11)), evTrack[i], UiKit.Regular, 7.4f, UiKit.InkMuted);
            UiKit.Glyph(new Rect(c.xMax - s - U(22), c.center.y - U(6), U(12), U(12)), UiKit.GlyphIndex("lockc"), UiKit.InkMuted);
            y += ch + gap;
        }
        UiKit.Text(new Rect(r.x + U(6), r.yMax - U(14), r.width, U(14)), "Events open soon. Race in rooms to be ready.", UiKit.Regular, 8.4f, UiKit.InkMuted);
    }
}
