// MpUiPlayers.cs — the Players page (Adi, Dec 14: preview /mnt/project-files/multiplayer/players/): search any driver by
// name or Player ID, who is online now, friends and friend requests, your own Player ID and "appear offline"; tap a
// driver: their driver card (the Menus lane's MenuUI.DriverCard) with Invite to room, Add friend and Copy ID. The room's
// "+ Invite" sheet (MpUiRooms) draws its list with Rows here.
//  * Strings are made when Mp.Players changes (its Version), never while drawing; only the visible rows are drawn.
//  * A popup takes every touch: while it is open the page under it sees input events as used.
using F2Online;
using UnityEngine;

static class MpUiPlayers
{
    static float U(float v) { return UiKit.U(v); }

    static string typed = "";
    static bool searching;                   // the box has a name or an ID in it (set when it changes, not per frame)
    static int tab;                          // 0 online now, 1 friends
    static float scroll, refreshAt;
    static int ver = -1;
    static string onlineTab = "ONLINE NOW", friendsTab = "FRIENDS", resultsHead = "RESULTS", asksHead = "", friendsHead = "", asksBadge = "";
    static string myName = "", mySub = "", myId = "", note = "";
    static float noteT;

    internal static void Open()
    {
        typed = ""; searching = false; tab = 0; scroll = 0f; popupId = "";
        var p = Mp.Players;
        p.Type("");
        if (Mp.TestRooms) { ShotData(); return; }
        p.Online(); p.LoadFriends();
        refreshAt = Time.unscaledTime + 20f;
        PushMyCard();
    }

    // the player's own card values to the server (the server checks them)
    internal static void PushMyCard()
    {
        if (!MpScreens.SignedIn) return;
        MenuProfile.Load();
        int status = MenuUI.StatusOf(MenuProfile.Level), bg = Mathf.Clamp(MenuUI.CardBackgroundChoice, 0, MenuUI.CardBackgrounds - 1);
        if (MenuUI.BackgroundStatus[bg] > status) bg = 0;
        Mp.Players.PushMyCard(MenuProfile.Num, Mathf.Clamp(MenuUI.CardPictureChoice, 0, MenuUI.CardPictures - 1), bg, Mathf.Clamp(MenuProfile.Level, 1, 100),
            Mathf.Clamp(MenuProfile.Dr, 0, DriverRating.Max), Mathf.Clamp(6 - MenuProfile.Grade, 1, 6), MenuProfile.Races, MenuProfile.Wins, MenuProfile.Podiums);
    }

    static void Strings()
    {
        var p = Mp.Players;
        if (p.Version == ver) return;
        ver = p.Version;
        onlineTab = p.OnlineCount >= 0 ? "ONLINE NOW  " + p.OnlineCount.ToString("N0") : "ONLINE NOW";
        friendsTab = "FRIENDS  " + p.Friends;
        asksBadge = p.FriendAsks > 0 ? p.FriendAsks.ToString() : "";
        asksHead = "REQUESTS  ·  " + p.FriendAsks;
        friendsHead = "FRIENDS  ·  " + p.FriendsOnline + " ONLINE";
        resultsHead = p.Busy && p.Results.Count == 0 ? "SEARCHING" : "RESULTS  ·  " + p.Results.Count;
        string nm = Mp.Ready && Mp.Account.Name.Length > 0 ? Mp.Account.Name : MenuProfile.Name;
        myName = nm;
        int lv = MenuProfile.Level;
        string cc = Mp.Ready ? Mp.Account.Country : "";
        mySub = (cc.Length > 0 ? cc + "  ·  " : "") + "LV " + lv + "  ·  " + MenuUI.StatusNames[MenuUI.StatusOf(lv)];
        myId = Mp.Ready ? MpPlayers.SpacedId(Mp.Account.PlayerId) : "";
        if (Mp.TestRooms) myId = "482 913 0571";
        CardStrings();
    }

    static void Note(string s) { note = s; noteT = Time.unscaledTime; }
    static bool NoteOn { get { return note.Length > 0 && Time.unscaledTime - noteT < 2.5f; } }

    internal static void Draw()
    {
        Strings();
        bool popup = popupId.Length > 0;
        // the popup takes every touch and key: the page under it sees them as used (same draw order on every event,
        // so the controls keep their IDs)
        var e = Event.current; var et = e.type;
        bool block = popup && Blocks(et);
        if (block) e.type = EventType.Used;
        Page();
        if (block) e.type = et;
        if (popup) Popup();
        if (!popup && Time.unscaledTime > refreshAt && !Mp.TestRooms) { refreshAt = Time.unscaledTime + 20f; Mp.Players.Online(); Mp.Players.LoadFriends(); }
    }

    static void Page()
    {
        var f = MpUi.Page("Players");
        var p = Mp.Players;
        float x0 = f.x0 + U(10), lw = f.w * 0.56f, y = f.head + U(2);
        // search
        string t = MpUi.Field(new Rect(x0, y, lw, U(32)), typed, 16, "Name or Player ID", 12f);
        if (t != typed) { typed = t; searching = t.Trim().Length > 0; scroll = 0f; p.Type(t); }
        y += U(44);
        var listR = new Rect(x0 - U(6), y + U(30), lw + U(6), f.foot - y - U(30));
        if (searching)
        {
            UiKit.Text(new Rect(x0, y, lw, U(22)), resultsHead, UiKit.HeavyItalic, 13f, UiKit.Fg);
            if (p.Problem.Length > 0) UiKit.Text(new Rect(x0, y + U(30), lw, U(16)), p.Problem, UiKit.Semi, 9f, UiKit.InkMuted);
            else if (!p.Busy && p.Results.Count == 0 && p.Query.Length > 0) UiKit.Text(new Rect(x0, y + U(30), lw, U(16)), "No driver by that name or ID", UiKit.Semi, 9f, UiKit.InkMuted);
            Rows(listR, p.Results, null, null, 0);
        }
        else
        {
            // tabs: online now / friends (with the number of requests)
            float tw0 = UiKit.Width(onlineTab, UiKit.HeavyItalic, 10f) + U(22), tw1 = UiKit.Width(friendsTab, UiKit.HeavyItalic, 10f) + U(22) + (asksBadge.Length > 0 ? U(18) : 0f);
            if (Tab(new Rect(x0, y, tw0, U(24)), onlineTab, tab == 0, "")) { tab = 0; scroll = 0f; }
            if (Tab(new Rect(x0 + tw0 + U(5), y, tw1, U(24)), friendsTab, tab == 1, asksBadge)) { tab = 1; scroll = 0f; }
            if (tab == 0) Rows(listR, p.OnlineList, null, null, 0);
            else Rows(listR, p.FriendsList, asksHead, friendsHead, 1);
            if (tab == 0 && p.OnlineList.Count == 0) UiKit.Text(new Rect(x0, listR.y + U(4), lw, U(16)), p.Problem.Length > 0 ? p.Problem : "No other drivers online right now", UiKit.Semi, 9f, UiKit.InkMuted);
            if (tab == 1 && p.FriendsList.Count == 0) UiKit.Text(new Rect(x0, listR.y + U(4), lw, U(30)), "No friends yet. Open a driver's card to add them.", UiKit.Semi, 9f, UiKit.InkMuted, TextAnchor.UpperLeft, true);
        }
        MePanel(new Rect(x0 + lw + U(34), f.head + U(2), f.x1 - (x0 + lw + U(34)), U(150)));
        UiKit.Text(new Rect(x0 + lw + U(40), f.head + U(162), f.x1 - (x0 + lw + U(40)), U(30)), "Tap a driver to open their card. Share your Player ID so friends can find you.",
            UiKit.Body, 8.4f, UiKit.InkMuted, TextAnchor.UpperLeft, true);
        if (NoteOn) UiKit.Text(new Rect(x0, f.actY - U(44), lw, U(14)), note, UiKit.Semi, 9f, UiKit.BadInk);
        if (MpUi.BackLink(f)) MpScreens.Back();
    }

    internal static bool Blocks(EventType t)
    {
        return t == EventType.MouseDown || t == EventType.MouseUp || t == EventType.MouseDrag || t == EventType.ScrollWheel
            || t == EventType.KeyDown || t == EventType.KeyUp || t == EventType.TouchDown || t == EventType.TouchUp || t == EventType.TouchMove;
    }

    static bool Tab(Rect r, string label, bool on, string badge)
    {
        bool hit = UiKit.Press(r, true, out float pr);
        UiKit.Slant(r, on ? UiKit.Chosen : Color.Lerp(UiKit.Chip, UiKit.ChipHi, pr));
        if (on) UiKit.Slant(new Rect(r.x + UiKit.SlantW(r.height) - UiKit.SlantW(U(2.5f)), r.y, r.width - UiKit.SlantW(r.height) + UiKit.SlantW(U(2.5f)), U(2.5f)), UiKit.Team);
        float tw = UiKit.Width(label, UiKit.HeavyItalic, 10f);
        float x = r.center.x - (tw + (badge.Length > 0 ? U(18) : 0f)) * 0.5f;
        UiKit.Text(new Rect(x, r.y, tw + U(4), r.height), label, UiKit.HeavyItalic, 10f, on ? UiKit.Fg : UiKit.InkSub);
        if (badge.Length > 0)
        {
            var b = new Rect(x + tw + U(5), r.center.y - U(6.5f), U(13), U(13));
            UiKit.Rect(b, UiKit.Fg, 999f);
            UiKit.Text(b, badge, UiKit.Heavy, 7f, UiKit.Paper, TextAnchor.MiddleCenter);
        }
        return hit;
    }

    // ---- the driver rows. mode 0: tap opens the card; 1: friends (requests get Accept / ✕); 2: the room's invite sheet
    // (an Invite button). headA / headB: section heads for friends (requests, then friends)
    internal static void Rows(Rect r, System.Collections.Generic.List<MpPlayerRow> list, string headA, string headB, int mode, bool friendsOnly = false)
    {
        float rh = U(32), gap = U(4), headH = U(18);
        // the list's height, to scroll
        int asks = 0;
        if (mode == 1) for (int i = 0; i < list.Count; i++) if (list[i].Friend == 2) asks++;
        int shown = list.Count;
        if (friendsOnly) { shown = 0; for (int i = 0; i < list.Count; i++) if (list[i].Friend == 0) shown++; }
        float total = shown * (rh + gap) + (mode == 1 ? (asks > 0 ? headH : 0f) + (list.Count > asks ? headH : 0f) : 0f);
        float maxScroll = Mathf.Max(0f, total - r.height);
        var e = Event.current;
        if (r.Contains(e.mousePosition))
        {
            if (e.type == EventType.ScrollWheel) { scroll += e.delta.y * U(12); e.Use(); }
            else if (e.type == EventType.MouseDrag && maxScroll > 0f) { scroll -= e.delta.y; if (Mathf.Abs(e.delta.y) > 2f) GUIUtility.hotControl = 0; e.Use(); }
        }
        scroll = Mathf.Clamp(scroll, 0f, maxScroll);
        GUI.BeginClip(r);
        float y = -scroll;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            if (friendsOnly && p.Friend != 0) continue;
            if (mode == 1 && i == 0 && p.Friend == 2) { Head(y, r.width, headA); y += headH; }
            if (mode == 1 && p.Friend != 2 && (i == 0 || list[i - 1].Friend == 2)) { Head(y, r.width, headB); y += headH; }
            var row = new Rect(U(6), y, r.width - U(6), rh);
            y += rh + gap;
            if (row.yMax < 0f || row.y > r.height) continue;
            Row(row, p, mode, r);
        }
        GUI.EndClip();
    }

    static void Head(float y, float w, string s) { if (y > -U(20)) UiKit.Kicker(new Rect(U(10), y + U(2), w, U(14)), s, 8f); }

    static void Row(Rect row, MpPlayerRow p, int mode, Rect clip)
    {
        float sk = UiKit.SlantW(row.height);
        UiKit.Slant(row, UiKit.Chip);
        // the buttons take their taps before the row (their Press runs first)
        float rx = row.xMax - sk - U(8);
        bool btnHit = false;
        if (mode == 1 && p.Friend == 2)
        {
            var no = new Rect(rx - U(24), row.y + U(5), U(24), row.height - U(10));
            var yes = new Rect(no.x - U(6) - U(66), no.y, U(66), no.height);
            if (UiKit.SlantButton(yes, "Accept", UiKit.Fg, false, 8.6f)) { btnHit = true; string id = p.Id; Mp.Players.Add(id, why => { if (why.Length > 0) Note(MpPlayers.FriendSay(why)); }); }
            if (MiniButton(no, true)) { btnHit = true; string id = p.Id; Mp.Players.Remove(id, why => { if (why.Length > 0) Note(MpPlayers.FriendSay(why)); }); }
            rx = yes.x - U(10);
        }
        else if (mode == 2 && !p.Closed)
        {
            var b = new Rect(rx - U(62), row.y + U(5), U(62), row.height - U(10));
            if (p.Invited) UiKit.Text(b, "INVITED", UiKit.HeavyItalic, 8f, UiKit.InkSub, TextAnchor.MiddleCenter);
            else if (UiKit.SlantButton(b, "Invite", UiKit.Chosen, false, 8.6f)) { btnHit = true; Invite(p.Id); }
            rx = b.x - U(10);
        }
        bool hit = UiKit.Press(row, !btnHit && mode != 2, out float pr);
        if (pr > 0.01f) UiKit.Slant(row, UiKit.A(Color.white, 0.05f * pr));
        float x = row.x + sk + U(4), ps = row.height - U(8);
        MenuUI.CardPicture(new Rect(x, row.y + U(4), ps, ps), p.Avatar >= MenuUI.CardPictures ? 0 : p.Avatar);
        x += ps + U(8);
        // status, rank, then the name takes what is left
        float sw = U(58);
        var st = new Rect(rx - sw, row.y, sw, row.height);
        if (p.Online == 1) UiKit.Dot(new Vector2(st.xMax - UiKit.Width(p.OnlineText, UiKit.HeavyItalic, 7.6f) - U(8), st.center.y), 2.6f, UiKit.GoodInk);
        else if (p.Online == 2) UiKit.Glyph(new Rect(st.xMax - UiKit.Width(p.OnlineText, UiKit.HeavyItalic, 7.6f) - U(13), st.center.y - U(4.5f), U(9), U(9)), flagGlyph, UiKit.Fg);
        UiKit.Text(st, p.OnlineText, UiKit.HeavyItalic, 7.6f, p.Online > 0 ? UiKit.InkSoft : UiKit.InkMuted, TextAnchor.MiddleRight);
        float rw = U(76), rkx = st.x - U(8) - rw;
        if (p.Tier >= 0)
        {
            float bs = U(18);
            UiKit.Badge(new Rect(rkx, row.center.y - bs * 0.5f, bs, bs), UiKit.BadgeRank + Mathf.Clamp(p.Tier, 0, 5), p.Tier < 5 ? Mathf.Clamp(p.Div, 0, 2) + 1 : -1);
            UiKit.Text(new Rect(rkx + bs + U(5), row.y, rw - bs - U(5), row.height), p.RankText, UiKit.HeavyItalic, UiKit.Fit(p.RankText, UiKit.HeavyItalic, 7.8f, rw - bs - U(5), 6f), UiKit.Fg);
        }
        else UiKit.Text(new Rect(rkx + U(23), row.y, rw - U(23), row.height), "UNRANKED", UiKit.HeavyItalic, 7.6f, UiKit.InkMuted);
        float nw = rkx - U(6) - x;
        UiKit.Text(new Rect(x, row.y + U(3), nw, U(15)), p.Name, UiKit.HeavyItalic, UiKit.Fit(p.Name, UiKit.HeavyItalic, 10.5f, nw, 7f), UiKit.Fg);
        UiKit.Text(new Rect(x, row.y + U(17), nw, U(11)), p.Sub, UiKit.Heavy, UiKit.Fit(p.Sub, UiKit.Heavy, 6.6f, nw, 5.5f), UiKit.InkSub);
        if (hit) OpenCard(p.Id);
    }
    static readonly int flagGlyph = UiKit.GlyphIndex("flag");

    static bool MiniButton(Rect r, bool cross)
    {
        bool hit = UiKit.Press(r, true, out float pr);
        UiKit.Slant(r, Color.Lerp(UiKit.Chosen, UiKit.ChosenHi, pr));
        UiKit.Glyph(UiKit.Scale(new Rect(r.center.x - r.height * 0.5f, r.y, r.height, r.height), 0.5f), crossGlyph, UiKit.Fg);
        return hit;
    }
    static readonly int crossGlyph = UiKit.GlyphIndex("cross");

    // ---- right: your driver, your Player ID (copy), appear offline
    static void MePanel(Rect r)
    {
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        float sk = UiKit.SlantW(r.height, UiKit.SkewPanel), x = r.x + sk * 0.6f + U(14), w = r.width - sk * 1.6f - U(28), y = r.y + U(12);
        UiKit.Kicker(new Rect(x, y, w, U(12)), "Your driver", 7.6f);
        y += U(16);
        var c = MenuUI.MyCard();
        float ps = U(32);
        MenuUI.CardPicture(new Rect(x, y, ps, ps), c.picture);
        float bs = U(26);
        if (c.ranked) UiKit.Badge(new Rect(x + w - bs, y + U(3), bs, bs), c.rankCell, c.rankPips);
        UiKit.Text(new Rect(x + ps + U(8), y + U(1), w - ps - bs - U(12), U(17)), myName, UiKit.HeavyItalic, UiKit.Fit(myName, UiKit.HeavyItalic, 13f, w - ps - bs - U(12), 9f), UiKit.Fg);
        UiKit.Text(new Rect(x + ps + U(8), y + U(18), w - ps - U(8), U(12)), mySub, UiKit.Heavy, 6.8f, UiKit.InkSub);
        y += ps + U(14);
        UiKit.Kicker(new Rect(x, y, w, U(12)), "Your Player ID", 7.6f);
        y += U(14);
        // narrow screens (4:3 tablets): the ID shrinks to leave the Copy button its room
        float isz = UiKit.Fit(myId, UiKit.HeavyItalic, 15f, w - U(70), 9f), iw = UiKit.Width(myId, UiKit.HeavyItalic, isz);
        UiKit.Text(new Rect(x, y, iw + U(4), U(22)), myId, UiKit.HeavyItalic, isz, UiKit.Fg);
        if (myId.Length > 0 && UiKit.SlantButton(new Rect(x + iw + U(12), y + U(1), U(56), U(20)), "Copy", UiKit.Chosen, false, 8f))
        {
            GUIUtility.systemCopyBuffer = Mp.Ready ? Mp.Account.PlayerId : "";
            Note("Player ID copied");
        }
        y += U(30);
        float aw = w - U(42);
        UiKit.Text(new Rect(x, y, aw, U(13)), "APPEAR OFFLINE", UiKit.HeavyItalic, UiKit.Fit("APPEAR OFFLINE", UiKit.HeavyItalic, 9f, aw, 6.5f), UiKit.Fg);
        UiKit.Text(new Rect(x, y + U(12), aw, U(11)), "Others won't see you online", UiKit.Regular, UiKit.Fit("Others won't see you online", UiKit.Regular, 7f, aw, 5.5f), UiKit.InkMuted);
        bool hide = Mp.HideOnline;
        if (Switch(new Rect(x + w - U(32), y + U(3), U(32), U(18)), hide)) Mp.HideOnline = !hide;
    }

    static bool Switch(Rect r, bool on)
    {
        bool hit = UiKit.Press(r, true, out float p);
        float k = UiKit.Smooth(0x4D56, on ? 1f : 0f, 16f);
        UiKit.Rect(r, Color.Lerp(UiKit.PaperTrack, UiKit.Fg, k), 999f);
        float d = r.height - U(4);
        UiKit.Rect(new Rect(Mathf.Lerp(r.x + U(2), r.xMax - U(2) - d, k), r.y + U(2), d, d), Color.Lerp(UiKit.InkSub, UiKit.Paper, k), 999f);
        return hit;
    }

    // ---- invites: into the room you are in; with no room, a private room is made first (then the room's page)
    static bool making;
    internal static void Invite(string id)
    {
        var rooms = Mp.Rooms;
        if (Mp.TestRooms) { Mp.Players.MarkInvited(id); return; }
        if (rooms.Lobby != null)
        {
            if (Mp.Players.IsInvited(id)) return;              // a second tap before the answer sends nothing
            Mp.Players.MarkInvited(id);
            rooms.Invite(id, why => { if (why.Length == 0) Note("Invite sent"); else { Mp.Players.UnmarkInvited(id); Note(MpRooms.Say(why)); } });
            return;
        }
        if (making) return;
        making = true;
        string nm = Mp.Account.Name.Length > 0 ? Mp.Account.Name : "My";
        var s = new MpRoomSettings { Name = nm + "'s room", Track = Mp.QuickTrack(), Laps = 5, Max = 12, Private = true };
        rooms.Create(s, why =>
        {
            making = false;
            if (why.Length > 0) { Note(MpRooms.Say(why)); return; }
            Mp.Players.ClearInvited();
            rooms.Invite(id, w2 => { if (w2.Length == 0) Mp.Players.MarkInvited(id); });
            popupId = "";
            MpScreens.ShowRoom();
        });
    }

    // ================================================================== the driver card popup
    static string popupId = "";
    static readonly DriverCardInfo popInfo = new DriverCardInfo();
    static string popStatus = "", popFriend = "", popInvite = "INVITE TO ROOM";
    internal static bool PopupOpen { get { return popupId.Length > 0; } }

    internal static void OpenCard(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        popupId = id; ver = -1;
        if (!Mp.TestRooms) Mp.Players.Card(id, null);
    }
    internal static void CloseCard() { popupId = ""; }

    static void CardStrings()
    {
        var c = Mp.Players.Shown;
        if (c == null || c.Id != popupId) return;
        var i = popInfo;
        i.name = c.Name; i.num = c.Num.ToString("00"); i.lv = "LV " + c.Level; i.country = MenuProfile.CountryOf(c.Country);
        i.picture = c.Avatar >= 0 && c.Avatar < MenuUI.CardPictures ? c.Avatar : 0;
        i.status = MenuUI.StatusOf(c.Level);
        int bg = Mathf.Clamp(c.Background, 0, MenuUI.CardBackgrounds - 1);
        i.background = MenuUI.BackgroundStatus[bg] <= i.status ? bg : 0;
        int g = DriverRating.GradeOf(c.Dr); float fr = DriverRating.FracOf(c.Dr);
        i.dr = DriverRating.Pts(c.Dr); i.drCell = UiKit.BadgeDr + g; i.drPips = g >= DriverRating.Grades.Length - 1 ? -1 : fr < 1f / 3f ? 1 : fr < 2f / 3f ? 2 : 3;
        int sr = Mathf.Clamp(c.Sr, 1, 6);
        i.sr = Progression.GradesUp[sr - 1]; i.srCell = UiKit.BadgeSr + sr - 1;
        i.races = c.Races.ToString("N0"); i.wins = c.Wins.ToString("N0"); i.podiums = c.Podiums.ToString("N0");
        i.ranked = c.Tier >= 0;
        int tier = Mathf.Clamp(c.Tier, 0, 5);
        i.rankCell = UiKit.BadgeRank + (i.ranked ? tier : 0);
        i.rankPips = i.ranked && tier < 5 ? Mathf.Clamp(c.Div, 0, 2) + 1 : -1;
        i.rankCap = i.ranked ? MpPlayers.RankName(c.Tier, c.Div) : "RANKED";
        i.rankVal = i.ranked ? c.Rp.ToString("N0") : "UNRANKED";
        popStatus = c.OnlineText;
        popFriend = c.Friend == 0 ? "Friends" : c.Friend == 1 ? "Request sent" : c.Friend == 2 ? "Accept friend" : "Add friend";
        popInvite = Mp.Rooms.Lobby != null ? "INVITE TO ROOM" : "INVITE TO A NEW ROOM";
    }

    static void Popup()
    {
        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { e.Use(); CloseCard(); return; }
        var s = UiKit.Safe;
        UiKit.Rect(new Rect(0, 0, Screen.width, Screen.height), UiKit.A(UiKit.Paper, 0.93f));
        // a tap anywhere else closes it (the card and the buttons take their own taps first: drawn after, used before)
        var c = Mp.Players.Shown;
        bool ready = c != null && c.Id == popupId;
        float ch = s.height * 0.8f, cw = ch * MenuUI.CardAspect;
        var cr = new Rect(s.center.x - cw - U(14), s.y + (s.height - ch) * 0.5f, cw, ch);
        float ax = cr.xMax + U(40), aw = Mathf.Min(U(200), s.xMax - ax - U(30)), y = cr.y + U(8);
        var close = new Rect(s.xMax - U(44), s.y + U(14), U(28), U(28));
        if (UiKit.Press(close, true, out float cp)) { CloseCard(); return; }
        UiKit.Rect(close, Color.Lerp(UiKit.Chip, UiKit.ChipHi, cp), 999f);
        UiKit.Glyph(UiKit.Scale(close, 0.5f), crossGlyph, UiKit.Fg);
        if (!ready)
        {
            UiKit.Text(new Rect(cr.x, cr.center.y - U(10), cr.width, U(20)), Mp.Players.Problem.Length > 0 ? Mp.Players.Problem : "Loading...", UiKit.Semi, 10f, UiKit.InkSub, TextAnchor.MiddleCenter);
            return;
        }
        MenuUI.DriverCard(cr, popInfo);
        UiKit.Kicker(new Rect(ax, y, aw, U(12)), "Player ID", 7.6f);
        UiKit.Text(new Rect(ax, y + U(12), aw, U(22)), c.IdText, UiKit.HeavyItalic, 15f, UiKit.Fg);
        y += U(42);
        if (c.Online == 1) UiKit.Dot(new Vector2(ax + U(3), y + U(7)), 3f, UiKit.GoodInk);
        else if (c.Online == 2) UiKit.Glyph(new Rect(ax - U(2), y + U(1), U(11), U(11)), flagGlyph, UiKit.Fg);
        UiKit.Text(new Rect(ax + (c.Online > 0 ? U(12) : 0f), y, aw, U(14)), popStatus, UiKit.HeavyItalic, 9f, c.Online > 0 ? UiKit.Fg : UiKit.InkMuted);
        y = cr.y + ch * 0.46f;
        bool me = Mp.Ready && c.Id == Mp.Account.PlayerId;
        if (c.Closed && !me)
        {
            UiKit.Text(new Rect(ax, y, aw, U(30)), "Not taking friend requests or invites right now.", UiKit.Semi, 9f, UiKit.InkMuted, TextAnchor.UpperLeft, true);
            if (UiKit.SlantButton(new Rect(ax, y + U(40), aw * 0.5f, U(30)), "Copy ID", UiKit.Chosen, false, 9.5f)) { GUIUtility.systemCopyBuffer = c.Id; Note("Player ID copied"); }
        }
        else if (!me)
        {
            if (UiKit.SlantButton(new Rect(ax, y, aw, U(40)), popInvite, UiKit.Team, true, UiKit.Fit(popInvite, UiKit.HeavyItalic, 13f, aw - U(50), 9f), !making)) Invite(c.Id);
            y += U(48);
            float hw = (aw - U(6)) * 0.5f;
            bool pending = c.Friend == 1;
            if (UiKit.SlantButton(new Rect(ax, y, hw, U(30)), popFriend, c.Friend == 2 ? UiKit.Fg : UiKit.Chosen, false, UiKit.Fit(popFriend, UiKit.HeavyItalic, 9.5f, hw - U(20), 7f), !pending && c.Friend != 0))
            {
                string id = c.Id;
                Mp.Players.Add(id, why => { if (why.Length > 0) Note(MpPlayers.FriendSay(why)); });
            }
            if (UiKit.SlantButton(new Rect(ax + hw + U(6), y, hw, U(30)), "Copy ID", UiKit.Chosen, false, 9.5f)) { GUIUtility.systemCopyBuffer = c.Id; Note("Player ID copied"); }
            y += U(40);
            if (c.Friend == 0 || c.Friend == 1)
            {
                if (UiKit.Link(new Rect(ax, y, U(110), U(26)), c.Friend == 0 ? "Remove friend" : "Cancel request", null, true, 8.6f))
                { string id = c.Id; Mp.Players.Remove(id, why => { if (why.Length > 0) Note(MpPlayers.FriendSay(why)); }); }
                y += U(26);
            }
            if (c.Photo > 0 && UiKit.Link(new Rect(ax, y, U(110), U(26)), "Report photo", null, true, 8.6f))
            { string id = c.Id; Mp.Players.Report(id, ok => Note(ok ? "Thanks, we'll take a look" : "Couldn't send the report")); }
        }
        if (NoteOn) UiKit.Text(new Rect(ax, cr.yMax - U(16), aw, U(14)), note, UiKit.Semi, 9f, UiKit.InkSoft);
        // a tap outside the card and the buttons closes it (and never reaches the page under it)
        bool outside = !cr.Contains(e.mousePosition) && !(e.mousePosition.x > ax - U(10) && e.mousePosition.x < ax + aw + U(10));
        if (e.type == EventType.MouseDown && outside) e.Use();
        if (e.type == EventType.MouseUp && !cr.Contains(e.mousePosition) && !(e.mousePosition.x > ax - U(10) && e.mousePosition.x < ax + aw + U(10)) && GUIUtility.hotControl == 0) { CloseCard(); e.Use(); }
    }

    // ================================================================== screenshots (DebugShots menu=mp mpscreen=players|friends|card)
    internal static void Shot(string screen)
    {
        tab = screen == "friends" ? 1 : 0;
        if (screen == "card") { typed = "ve"; searching = true; OpenCard("7310442190"); }
    }

    static void ShotData()
    {
        var p = Mp.Players;
        p.OnlineList.Clear(); p.FriendsList.Clear(); p.Results.Clear();
        p.OnlineCount = 312;
        Add(p.OnlineList, "Kaito_R", "JP", 80, 5, 2, 2, 7);
        Add(p.OnlineList, "Arjun_K", "IN", 34, 2, 1, 1, 1);
        Add(p.OnlineList, "Meera.R", "IN", 22, 1, 2, 2, 2);
        Add(p.OnlineList, "Nord.Lena", "DE", 41, 3, 0, 1, 3);
        Add(p.OnlineList, "Dev_Apex", "IN", 9, -1, 0, 1, 4);
        Add(p.OnlineList, "T.Hollis", "GB", 27, 2, 0, 1, 5);
        Add(p.OnlineList, "RiverSpin", "AU", 30, 1, 1, 2, 6);
        Add(p.FriendsList, "Rohan.V", "IN", 19, 1, 2, 1, 1, 2);
        Add(p.FriendsList, "Kiran_77", "IN", 31, 2, 0, 0, 4, 2);
        Add(p.FriendsList, "Meera.R", "IN", 22, 1, 2, 2, 2, 0);
        Add(p.FriendsList, "Arjun_K", "IN", 34, 2, 1, 1, 1, 0);
        Add(p.FriendsList, "Dev_Apex", "IN", 9, -1, 0, 1, 4, 0);
        Add(p.FriendsList, "Tanvi_S", "IN", 14, 1, 0, 0, 3, 0);
        p.FriendAsks = 2; p.FriendsOnline = 3; p.Friends = 4;
        Add(p.Results, "Vexa", "FI", 34, 2, 1, 1, 1);
        Add(p.Results, "VeloMarc", "BR", 52, 3, 2, 2, 2);
        Add(p.Results, "Vera.S", "IN", 6, -1, 0, 0, 4);
        p.Shown = new MpCard { Id = "7310442190", Name = "Vexa", Country = "FI", Num = 27, Avatar = 1, Background = 3, Level = 34, Dr = 2410, Sr = 5,
            Races = 212, Wins = 18, Podiums = 61, Tier = 2, Div = 1, Rp = 1240, Online = 1, IdText = "731 044 2190", OnlineText = "ONLINE" };
        p.Version++;
    }
    static int shotN;
    static void Add(System.Collections.Generic.List<MpPlayerRow> l, string n, string cc, int lv, int tier, int div, int on, int av, int fs = -1)
    {
        var r = new MpPlayerRow { Id = (1000000000 + (++shotN) * 7919).ToString(), Name = n, Country = cc, Level = lv, Tier = tier, Div = div, Online = on, Avatar = av, Friend = fs };
        MpPlayers.Strings(r);
        l.Add(r);
    }
}
