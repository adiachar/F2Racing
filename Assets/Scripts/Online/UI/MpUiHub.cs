// MpUiHub.cs — the Multiplayer page, in the Earth menu's look (Adi, Dec 25: every page of the new menu's family;
// preview: the "Multiplayer" page of the menu designs). The Earth's horizon behind (the menu's own, EarthHome.Behind:
// nothing is loaded for it). Top: the brand and the player's chip (name, country, Player ID) with "Players". Then the
// title with the live count beside it, and the player's rank: the rank's badge (Adi, Dec 25: "show the Bronze rank
// badge", not the rank in big letters) with the points and the bar to the next division. Bottom row, as on Home: the
// back square in its fixed place, the dock (Join a room / Host a room / Join by code) and the one coloured block,
// QUICK MATCH. The events are not listed while they are locked: one line says they open soon.
// Every number is the server's (Adi, Dec 9: "make sure the numbers are real"): without a server or a rank, the page
// says so. Strings are made when their data changes, not while drawing.
using F2Online;
using UnityEngine;

static class MpUiHub
{
    static float U(float v) { return UiKit.U(v); }

    static int liveN = -2, roomsN = -2, pingN = -2;
    static string liveText = "", roomsText = "", pingText = "", idText = "", initials = "", shownName = "";
    static float openT = -9f, drawT = -9f;        // this visit began (the parts come in one after another)
    static int rankKey = int.MinValue;            // the rank's words: made again when MpRank or the lock changes
    static string rankLine = "", rankHead = "", rankNext = "";

    static void Strings()
    {
        var r = Mp.Rooms;
        if (r.DriversOnline != liveN)
        {
            liveN = r.DriversOnline;
            liveText = liveN >= 0 ? liveN.ToString("N0") + (liveN == 1 ? " driver online" : " drivers online")
                : MpScreens.Live ? "Connecting" : "Servers open soon";
        }
        if (r.RoomsOpen != roomsN) { roomsN = r.RoomsOpen; roomsText = roomsN < 0 ? "See every room" : roomsN == 1 ? "1 room open" : roomsN + " rooms open"; }
        if (r.BestPingMs != pingN) { pingN = r.BestPingMs; pingText = pingN < 0 ? "The best room for you, in seconds" : "Best room near you  \u00b7  " + pingN + " ms"; }
        string nm = Mp.Ready && Mp.Account.Name.Length > 0 ? Mp.Account.Name : MenuProfile.Name;
        if (nm != shownName)
        {
            shownName = nm;
            initials = nm.Length >= 2 ? nm.Substring(0, 2).ToUpperInvariant() : nm.ToUpperInvariant();
            string id = Mp.Ready ? Mp.Account.PlayerId : "";
            idText = id.Length == 10 ? "ID " + id.Substring(0, 4) + " " + id.Substring(4, 3) + " " + id.Substring(7) : "";
        }
    }

    // the rank's three lines. rankHead: the points, or what stands between the player and a rank
    static void RankStrings(bool locked, bool signedIn)
    {
        int k = ((MpRank.Version * 8 + MpRank.PlacementLeft) * 16) + (MpRank.Available ? 1 : 0) + (MpRank.Placed ? 2 : 0) + (locked ? 4 : 0) + (signedIn ? 8 : 0);
        if (k == rankKey) return;
        rankKey = k;
        string season = MpRank.SeasonName;
        if (season.Length > 1) season = season.Substring(0, 1) + season.Substring(1).ToLowerInvariant();   // "SEASON 1" as the page writes it
        rankLine = "Ranked" + (season.Length > 0 ? "  \u00b7  " + season : "") + (MpRank.Available && MpRank.DaysLeftText.Length > 0 ? "  \u00b7  " + MpRank.DaysLeftText : "");
        rankNext = "";
        if (locked) rankHead = RankText.LockedSub;
        else if (!MpRank.Available) rankHead = signedIn ? "Season opens soon" : "Sign in to play";
        else if (!MpRank.Placed) rankHead = MpRank.PlacementLeft == 1 ? "1 placement race left" : MpRank.PlacementLeft + " placement races left";
        else
        {
            rankHead = MpRank.Points.ToString("N0") + " RP";
            if (MpRank.NextPoints <= 0 || MpRank.Tier >= 5) rankNext = "Top rank";
            else
            {
                int nt = MpRank.Division >= 2 ? MpRank.Tier + 1 : MpRank.Tier, nd = MpRank.Division >= 2 ? 0 : MpRank.Division + 1;
                rankNext = Mathf.Max(0, MpRank.NextPoints - MpRank.Points) + " RP to " + RankText.Names[Mathf.Clamp(nt, 0, 5)] + (nt >= 5 ? "" : " " + RankText.Div[nd]);
            }
        }
    }

    // part n of the page comes in after the ones before it: slow enough to be felt (the family's pace, EarthHome.cs)
    static float In(float since, int n) => UiKit.EaseOut((since - 0.09f * n - 0.05f) / 0.95f);

    internal static void Draw()
    {
        Strings();
        float now = Time.unscaledTime;
        var e = Event.current;
        bool paint = e.type == EventType.Repaint;
        if (paint) { if (now - drawT > 0.3f) openT = now; drawT = now; }   // (a new visit: the page was not drawn just now)
        float since = now - openT;
        var f = UiKit.PaperFrame();
        UiKit.PaperPage();
        EarthHome.Behind(f, since);
        if (since < 2.6f) UiKit.Busy(0.1f);
        UiKit.Masthead(f, UiKit.NavNone, false, null);
        float cy = f.safe.y + U(28);
        float chipX = PlayerChip(new Rect(f.x1, cy - U(14), 0f, U(28)));
        PlayersPill(new Rect(chipX - U(8), cy - U(14), 0f, U(28)));
        float x0 = f.x0 + U(14), x1 = f.x1 - U(14), W = x1 - x0, top = f.safe.y;

        // ---- the heading: the title, the live count beside it, the events' line on the right
        float e0 = In(since, 0);
        UiKit.PushAlpha(e0);
        float hy = top + U(64) + (1f - e0) * U(10);
        float tw0 = UiKit.Width("MULTIPLAYER", UiKit.HeavyItalic, 22f), lx = x0 + tw0 + U(16);
        UiKit.Text(new Rect(x0 - U(1), hy, tw0 + U(8), U(28)), "MULTIPLAYER", UiKit.HeavyItalic, 22f, UiKit.Fg);
        UiKit.Dot(new Vector2(lx + U(3), hy + U(15)), 2.6f, liveN >= 0 ? UiKit.GoodInk : UiKit.InkSub);
        UiKit.Text(new Rect(lx + U(12), hy + U(5), U(220), U(20)), liveText, UiKit.Semi, 10.5f, UiKit.InkSub);
        UiKit.Text(new Rect(x1 - U(160), hy + U(5), U(160), U(20)), "Events open soon", UiKit.Semi, 10.5f, UiKit.InkSub, TextAnchor.MiddleRight);
        UiKit.PopAlpha();

        // ---- the rank: its badge, and beside it the points with the bar to the next division
        bool locked = RankText.Locked, placed = !locked && MpRank.Available && MpRank.Placed;
        RankStrings(locked, MpScreens.SignedIn);
        float e1 = In(since, 1);
        UiKit.PushAlpha(e1);
        float ry = top + U(98) + (1f - e1) * U(14);
        UiKit.Text(new Rect(x0, ry, W * 0.6f, U(16)), rankLine, UiKit.Semi, 11.5f, UiKit.InkSub);
        var badge = new Rect(x0 - U(6), ry + U(22), U(84), U(84));
        if (paint)
        {
            var gc = GUI.color; if (!placed) GUI.color = new Color(gc.r * 0.6f, gc.g * 0.6f, gc.b * 0.6f, gc.a);   // no rank yet: the badge is dimmed
            UiKit.Badge(badge, UiKit.BadgeRank + (placed ? Mathf.Clamp(MpRank.Tier, 0, 5) : 0), placed && MpRank.Tier < 5 ? Mathf.Clamp(MpRank.Division, 0, 2) + 1 : -1);
            GUI.color = gc;
        }
        float tx = badge.xMax + U(12), tw = Mathf.Min(U(210), x1 - tx);
        if (placed)
        {
            UiKit.Text(new Rect(tx - U(1), badge.y + U(14), tw, U(26)), rankHead, UiKit.HeavyItalic, 20f, UiKit.Fg);
            UiKit.Meter(new Rect(tx, badge.y + U(47), tw, Mathf.Max(2f, Mathf.Round(U(4f)))), MpRank.Progress01, UiKit.Fg);
            UiKit.Text(new Rect(tx, badge.y + U(55), tw, U(16)), rankNext, UiKit.Semi, 10.5f, UiKit.InkSub);
        }
        else
        {
            bool steps = !locked && MpRank.Available;   // five steps, one lit for each placement race done
            UiKit.Text(new Rect(tx - U(1), badge.center.y - (steps ? U(20) : U(11)), tw, U(22)), rankHead, UiKit.HeavyItalic, UiKit.Fit(rankHead, UiKit.HeavyItalic, 15f, tw, 10f), UiKit.Fg);
            if (steps && paint)
                for (int i = 0; i < 5; i++) UiKit.Rect(new Rect(tx + i * U(27), badge.center.y + U(8), U(23), Mathf.Max(2f, Mathf.Round(U(4f)))), i < 5 - MpRank.PlacementLeft ? UiKit.Fg : UiKit.PaperTrack);
        }
        UiKit.PopAlpha();

        // ---- the bottom row's place is fixed (as on Home): back, the dock, the one coloured block
        float bh = U(52), by = f.bottom - U(38) - bh, sq = U(44), mw = Mathf.Min(U(170), W * 0.24f);

        // ---- above it: friends online on the left, the best room's line on the right
        float e2 = In(since, 2);
        UiKit.PushAlpha(e2);
        float fy = by - U(30) + (1f - e2) * U(10);
        var fr = MpScreens.FriendsOnline;
        if (fr != null && fr.Length > 0)
        {
            float d = U(20);
            for (int i = 0; i < fr.Length && i < 3; i++) MpUi.Avatar(new Rect(x0 + d * 0.72f * i, fy, d, d), fr[i], true);
            float ax = x0 + d * (0.72f * (Mathf.Min(3, fr.Length) - 1) + 1f) + U(8);
            UiKit.Text(new Rect(ax, fy, W * 0.4f, d), MpScreens.FriendsLine, UiKit.Semi, 10.5f, UiKit.InkSoft);
        }
        UiKit.Text(new Rect(x1 - W * 0.5f, fy, W * 0.5f, U(20)), pingText, UiKit.Semi, 10.5f, UiKit.InkSub, TextAnchor.MiddleRight);
        UiKit.PopAlpha();

        float e3 = In(since, 3);
        UiKit.PushAlpha(e3);
        bool back = EarthHome.Square(UiKit.Rise(new Rect(x0, by + (bh - sq) * 0.5f, sq, sq), e3, 16f), UiKit.IconBack);
        var dock = UiKit.Rise(new Rect(x0 + sq + U(8), by, W - sq - U(8) - mw - U(8), bh), e3, 16f);
        if (paint) { UiKit.Shadow(dock, 0f, 10f, 0.45f, 5f); EarthHome.Plate(dock); }
        float cw = dock.width / 3f;
        int tap = -1;
        if (EarthHome.Cell(new Rect(dock.x, dock.y, cw, bh), UiKit.IconFlag, "Join a room", roomsText, true)) tap = 0;
        if (EarthHome.Cell(new Rect(dock.x + cw, dock.y, cw, bh), UiKit.IconPlus, "Host a room", "Your rules, your friends", false)) tap = 1;
        if (EarthHome.Cell(new Rect(dock.x + cw * 2f, dock.y, cw, bh), UiKit.IconArrow, "Join by code", "A friend's room", false)) tap = 2;
        UiKit.PopAlpha();
        float e4 = In(since, 4);
        UiKit.PushAlpha(e4);
        if (EarthHome.Block(UiKit.Rise(new Rect(x1 - mw, by, mw, bh), e4, 16f), "QUICK MATCH")) tap = 3;
        UiKit.PopAlpha();

        if (back || (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)) { if (e.type == EventType.KeyDown) e.Use(); MpScreens.Close(); return; }
        if (tap == 0) MpScreens.OpenBrowser();
        else if (tap == 1) MpScreens.OpenCreateRoom();
        else if (tap == 2) { MpScreens.OpenBrowser(); MpUiRooms.OpenCode(); }
        else if (tap == 3) MpScreens.QuickJoin();
    }

    // screenshots (menu=mp mpscreen=hubrank): a made-up rank, to see the badge, the points and the bar
    internal static void ShotRank()
    {
        MenuProfile.Load(); if (MenuProfile.Level < RankText.Level) MenuProfile.Level = RankText.Level;   // (ranked is open: the shot's profile is new, level 1; nothing is saved)
        MpRank.Available = true; MpRank.Placed = true; MpRank.PlacementLeft = 0; MpRank.Tier = 0; MpRank.Division = 1;
        MpRank.Points = 1240; MpRank.NextPoints = 1400; MpRank.Progress01 = 0.62f; MpRank.DaysLeftText = "12 days left"; MpRank.Version++;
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
}
