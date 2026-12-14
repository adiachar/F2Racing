// MpUiRooms.cs — the room screens (previews approved by Adi, Dec 9: /mnt/project-files/multiplayer/rooms-preview.png):
//  * the room list: every public room (name, host, circuit, laps, drivers, ghost, ping), QUICK JOIN, + HOST A ROOM,
//    JOIN BY CODE, filters; a drag scrolls it.
//  * host a room: name, circuit, laps, drivers, who can join (everyone / friends only), ghost mode (players choose / off).
//  * the room: the grid (2 to 20 seats, ready marks, ghost tags), GHOST ME, I'M READY (the host: START RACE), INVITE
//    (the room code), and the room chat on the right; after a race the same room shows the result and RACE AGAIN.
// Numbers come from Mp.Rooms only (the server's); nothing is made up. Row texts are made when the list changes.
using F2Online;
using FormulaSim;
using UnityEngine;

static class MpUiRooms
{
    static float U(float v) { return UiKit.U(v); }

    // ---------------------------------------------------------------- shared state
    static bool hooked, dirty = true;
    static string note = ""; static float noteT;
    static bool busy;                                  // a join / create on its way
    static void Hook()
    {
        var r = Mp.Rooms;
        if (hooked && r.Changed != null) return;
        hooked = true;
        r.Changed = () => dirty = true;
        r.Said = Note;                           // "fast", "rude", "notready", "kicked", "gone" from the room
    }
    static void Note(string why) { note = MpRooms.Say(why); noteT = Time.unscaledTime; }
    static bool NoteOn { get { return note.Length > 0 && Time.unscaledTime - noteT < 3.5f; } }

    static string TrackName(int i, string fallback)
    {
        if (i >= 0 && i < Circuits.All.Length) return Circuits.All[i].name;
        return fallback;
    }

    // after a join / create / quick join: into the room, or the reason on the list
    static void Entered(string why)
    {
        busy = false;
        if (why.Length == 0) MpScreens.Go(MpScreens.Page.Lobby, MpScreens.Page.Rooms);
        else Note(why);
    }

    internal static void QuickJoin()
    {
        Hook(); busy = true;
        Mp.Rooms.QuickJoin(Entered);
    }

    internal static void ShotLobby(bool results)
    {
        Hook();
        var m = Mp.Rooms as MpRoomsMock;
        if (m == null) return;
        m.MyName = MenuProfile.Name; m.MyCountry = "IN";
        m.EnterNow(results);
        MpScreens.Go(results ? MpScreens.Page.Results : MpScreens.Page.Lobby, MpScreens.Page.Rooms);
    }

    // ---------------------------------------------------------------- the list
    struct Row { public string name, host, cc, track, laps, drivers, ghost, ping, state; public float fill; public int ms; public bool join, watch; }
    static Row[] rows = new Row[0];
    static int rowCount;
    static string headSub = "", lastProblem = "";
    static int filter;                                 // 0 all, 1 has space, 2 ghost ok, 3 no ghost
    static readonly string[] Filters = { "All", "Has space", "Ghost OK", "No ghost" };
    static float scroll, dragFrom = -1f, scrollFrom;
    static bool codeOpen;
    static string code = "";
    static int[] rowRoom = new int[0];

    internal static void OpenCode() { codeOpen = true; code = ""; }

    static bool Pass(MpRoomInfo r)
    {
        switch (filter)
        {
            case 1: return !r.Full;
            case 2: return r.AllowGhost;
            case 3: return !r.AllowGhost;
            default: return true;
        }
    }

    static void BuildRows()
    {
        dirty = false;
        var list = Mp.Rooms.List;
        if (rows.Length < list.Count) { rows = new Row[list.Count]; rowRoom = new int[list.Count]; }
        rowCount = 0;
        for (int i = 0; i < list.Count; i++)
        {
            var r = list[i];
            if (!Pass(r)) continue;
            rowRoom[rowCount] = i;
            rows[rowCount++] = new Row
            {
                name = r.Name, host = r.HostName, cc = r.HostCountry, track = UiKit.Upper(TrackName(r.Track, r.TrackName)),
                laps = r.Laps + " LAPS", drivers = r.Players + " / " + r.Max + " DRIVERS", fill = r.Max > 0 ? r.Players / (float)r.Max : 0f,
                ghost = r.AllowGhost ? "GHOST OK" : "NO GHOST", ping = r.PingMs < 0 ? "" : r.PingMs + " ms", ms = r.PingMs,
                state = r.Full ? "FULL" : r.Racing ? "RACING" : "", join = !r.Full,
                watch = (r.Racing || r.Full) && Mp.Rooms is F2Online.MpRoomsNet,  // a race on (or no seat): watch it (Adi, Dec 10)
            };
        }
        int n = Mp.Rooms.DriversOnline;
        string region = list.Count > 0 ? list[0].Region : "";
        headSub = n < 0 ? "" : n.ToString("N0") + (n == 1 ? " driver online" : " drivers online") + (region.Length > 0 ? "  ·  server: " + region : "");
    }

    internal static void DrawList()
    {
        Hook();
        var rooms = Mp.Rooms;
        if (dirty) BuildRows();
        var f = MpUi.Page("Multiplayer  ·  Play multiplayer");
        float x0 = f.x0 + U(10), x1 = f.x1 - U(10), y = f.head + U(6);
        UiKit.Text(new Rect(x0, y, U(200), U(28)), "ROOMS", UiKit.HeavyItalic, 23f, UiKit.Fg);
        string sub = rooms.Problem.Length > 0 && rowCount == 0 ? rooms.Problem : headSub;
        UiKit.Text(new Rect(x0, y + U(27), U(330), U(14)), sub, UiKit.Semi, 9f, UiKit.InkSub);
        // actions
        float bh = U(32), bx = x1;
        float qw = U(140); bx -= qw;
        bool live = MpScreens.Live;
        if (UiKit.BlackButton(new Rect(bx, y + U(4), qw, bh), busy ? "Joining..." : "Quick join", 12f, live && !busy)) QuickJoin();
        float hw = U(132); bx -= hw + U(8);
        if (UiKit.SlantButton(new Rect(bx, y + U(4), hw, bh), "+ Host a room", UiKit.Chosen, false, 11f, live && !busy)) MpScreens.Go(MpScreens.Page.Host, MpScreens.Page.Host);
        float cw = U(122); bx -= cw + U(8);
        if (UiKit.SlantButton(new Rect(bx, y + U(4), cw, bh), "Join by code", UiKit.Chosen, false, 11f, live && !busy)) OpenCode();
        y += U(50);
        int nf = UiKit.PillTabs(new Rect(x0, y, 0f, U(24)), Filters, filter, 8.4f, true, false, 0x4D50);
        if (nf != filter) { filter = nf; dirty = true; scroll = 0f; }
        if (NoteOn) UiKit.Text(new Rect(x0 + U(330), y, x1 - x0 - U(330), U(24)), note, UiKit.Semi, 9f, UiKit.BadInk, TextAnchor.MiddleRight);
        y += U(32);

        var listR = new Rect(x0, y, x1 - x0, f.foot - y);
        float rh = U(36), gap = U(5);
        if (rooms.Loading && rowCount == 0) UiKit.Text(listR, "Finding rooms...", UiKit.Semi, 11f, UiKit.InkSub, TextAnchor.UpperCenter);
        else if (rowCount == 0)
        {
            UiKit.Text(new Rect(listR.x, listR.y + U(20), listR.width, U(18)), live ? "No rooms right now." : "Online rooms open when the game's servers go live.", UiKit.HeavyItalic, 13f, UiKit.InkSub, TextAnchor.MiddleCenter);
            if (live && UiKit.BlackButton(new Rect(listR.center.x - U(100), listR.y + U(48), U(200), U(36)), "Host a room", 12f)) MpScreens.Go(MpScreens.Page.Host, MpScreens.Page.Host);
        }
        else
        {
            float content = rowCount * (rh + gap), maxScroll = Mathf.Max(0f, content - listR.height);
            scroll = Mathf.Clamp(scroll, 0f, maxScroll);
            GUI.BeginClip(listR);
            for (int i = 0; i < rowCount; i++)
            {
                float ry = i * (rh + gap) - scroll;
                if (ry + rh < 0f || ry > listR.height) continue;
                DrawRow(new Rect(0f, ry, listR.width, rh), ref rows[i], i);
            }
            GUI.EndClip();
            DragScroll(listR, maxScroll);
        }
        if (MpUi.BackLink(f, null)) { if (codeOpen) codeOpen = false; else MpScreens.Back(); }
        if (codeOpen) CodeCard();
    }

    static void DrawRow(Rect r, ref Row w, int i)
    {
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        float s = UiKit.SlantW(r.height, UiKit.SkewPanel), x = r.x + s + U(8), W = r.width - 2f * s - U(16);
        float c1 = W * 0.27f, c2 = W * 0.17f, c3 = W * 0.08f, c4 = W * 0.13f, c5 = W * 0.11f, c6 = W * 0.09f;
        UiKit.Text(new Rect(x, r.y + U(4), c1, U(16)), w.name, UiKit.HeavyItalic, UiKit.Fit(w.name, UiKit.HeavyItalic, 11.5f, c1 - U(6), 8f), UiKit.Fg);
        float hx = x - U(2) + MpUi.Cc(new Rect(x - U(2), r.y + U(20), U(20), U(12)), w.cc);
        UiKit.Text(new Rect(hx, r.y + U(20), c1, U(12)), w.host, UiKit.Regular, 8.2f, UiKit.InkMuted);
        x += c1;
        // a long circuit name goes on two lines
        float tsz = UiKit.Fit(w.track, UiKit.Heavy, 8.6f, c2 - U(8), 7.4f);
        bool twoLines = UiKit.Width(w.track, UiKit.Heavy, tsz) > c2 - U(8);
        UiKit.Text(new Rect(x, r.y, c2 - U(8), r.height), w.track, UiKit.Heavy, twoLines ? 7.4f : tsz, UiKit.InkSoft, TextAnchor.MiddleLeft, twoLines);
        x += c2;
        UiKit.Text(new Rect(x, r.y, c3, r.height), w.laps, UiKit.Heavy, 8.6f, UiKit.InkSoft);
        x += c3;
        UiKit.Text(new Rect(x, r.y + U(5), c4, U(14)), w.drivers, UiKit.Heavy, 8.4f, UiKit.InkSoft);
        UiKit.Meter(new Rect(x, r.y + U(22), U(52), Mathf.Max(2f, U(2.6f))), w.fill);
        x += c4;
        UiKit.Text(new Rect(x, r.y, c5, r.height), w.ghost, UiKit.Heavy, 8.4f, w.ghost == "GHOST OK" ? UiKit.InkSoft : UiKit.InkMuted);
        x += c5;
        if (w.ping.Length > 0)
        {
            MpUi.Ping(new Rect(x, r.center.y - U(5), U(14), U(10)), w.ms);
            UiKit.Text(new Rect(x + U(17), r.y, c6, r.height), w.ping, UiKit.Heavy, 8.4f, UiKit.InkSoft);
        }
        float jw = U(66), jx = r.xMax - s - jw - U(4);
        if (w.watch)
        {
            if (UiKit.SlantButton(new Rect(jx, r.y + U(5), jw, r.height - U(10)), "Watch", UiKit.Chosen, false, 10f, !busy))
            {
                busy = true;
                ((F2Online.MpRoomsNet)Mp.Rooms).JoinWatch(Mp.Rooms.List[rowRoom[i]].Id, Entered);
            }
        }
        else if (w.join)
        {
            if (UiKit.SlantButton(new Rect(jx, r.y + U(5), jw, r.height - U(10)), "Join", UiKit.Chosen, false, 10f, !busy))
            {
                busy = true;
                Mp.Rooms.Join(Mp.Rooms.List[rowRoom[i]].Id, Entered);
            }
        }
        else UiKit.Text(new Rect(jx, r.y, jw, r.height), w.state, UiKit.Heavy, 8.4f, UiKit.InkMuted, TextAnchor.MiddleRight);
        if ((w.join || w.watch) && w.state.Length > 0) UiKit.Text(new Rect(jx - U(64), r.y, U(58), r.height), w.state, UiKit.Heavy, 7.6f, UiKit.InkMuted, TextAnchor.MiddleRight);
    }

    // a drag on the list (not on a button) scrolls it
    static void DragScroll(Rect r, float max)
    {
        var e = Event.current;
        if (e.type == EventType.MouseDown && r.Contains(e.mousePosition) && GUIUtility.hotControl == 0) { dragFrom = e.mousePosition.y; scrollFrom = scroll; }
        else if (e.type == EventType.MouseDrag && dragFrom >= 0f) { scroll = Mathf.Clamp(scrollFrom - (e.mousePosition.y - dragFrom), 0f, max); UiKit.Busy(0.3f); e.Use(); }
        else if (e.type == EventType.MouseUp) dragFrom = -1f;
        else if (e.type == EventType.ScrollWheel && r.Contains(e.mousePosition)) { scroll = Mathf.Clamp(scroll + e.delta.y * U(12), 0f, max); e.Use(); }
    }

    // join by code: a card over the dimmed list
    static void CodeCard()
    {
        UiKit.Rect(new Rect(0, 0, Screen.width, Screen.height), UiKit.A(Color.black, 0.55f));
        var c = new Rect(Screen.width * 0.5f - U(170), Screen.height * 0.5f - U(80), U(340), U(160));
        UiKit.Slant(c, UiKit.ChipHi, UiKit.SkewPanel);
        float s = UiKit.SlantW(c.height, UiKit.SkewPanel), x = c.x + s + U(10), w = c.width - 2f * s - U(20);
        UiKit.Text(new Rect(x, c.y + U(14), w, U(22)), "JOIN BY CODE", UiKit.HeavyItalic, 15f, UiKit.Fg);
        UiKit.Text(new Rect(x, c.y + U(36), w, U(14)), "Ask the host for the room's 6-letter code.", UiKit.Body, 9f, UiKit.InkSub);
        string t = MpUi.Field(new Rect(x - U(4), c.y + U(58), w * 0.6f, U(36)), code, 6, "K7Q2XD", 15f);
        if (t != code) code = t.ToUpperInvariant();
        if (UiKit.BlackButton(new Rect(x - U(4) + w * 0.6f + U(8), c.y + U(58), w * 0.4f - U(4), U(36)), busy ? "..." : "Join", 12f, code.Length == 6 && !busy))
        {
            busy = true;
            Mp.Rooms.JoinByCode(code, why => { Entered(why); if (why.Length == 0) codeOpen = false; });
        }
        if (NoteOn) UiKit.Text(new Rect(x, c.y + U(100), w, U(14)), note, UiKit.Semi, 9f, UiKit.BadInk);
        if (UiKit.Link(new Rect(x, c.yMax - U(46), U(90), U(44)), "Cancel", null, true, 10f)) codeOpen = false;
    }

    // ---------------------------------------------------------------- host a room
    static string roomName = "";
    static int trackIdx = 3, lapsSel = 1, maxSel = 1, whoSel, ghostSel;
    static readonly int[] LapsVals = { 3, 5, 10, 15 }, MaxVals = { 8, 12, 16, 20 };
    static readonly string[] LapsNames = { "3", "5", "10", "15" }, MaxNames = { "8", "12", "16", "20" };
    static readonly string[] WhoNames = { "Everyone", "Friends" }, GhostNames = { "Allowed", "Off" };
    static string sumRace = "", sumSeats = "", trackShown = "";
    static int sumKey = -1;

    static int TrackStep(int i, int d)
    {
        int n = Circuits.All.Length;
        for (int k = 0; k < n; k++) { i = (i + d + n) % n; if (Circuits.All[i].style != CircuitStyle.Test) return i; }
        return i;
    }

    internal static void DrawHost()
    {
        Hook();
        if (Circuits.All[trackIdx].style == CircuitStyle.Test) trackIdx = TrackStep(trackIdx, 1);
        int key = trackIdx * 10000 + lapsSel * 1000 + maxSel * 100 + whoSel * 10 + ghostSel;
        if (key != sumKey)
        {
            sumKey = key; trackShown = TrackName(trackIdx, "");
            sumRace = trackShown + "  ·  " + LapsVals[lapsSel] + " laps";
            sumSeats = MaxVals[maxSel] + " drivers  ·  " + (whoSel == 0 ? "everyone" : "friends only");
        }
        if (roomName.Length == 0) roomName = (Mp.Ready && Mp.Account.Name.Length > 0 ? Mp.Account.Name : MenuProfile.Name) + "'s room";
        var f = MpUi.Page("Multiplayer  ·  Host a room");
        float x = f.x0 + U(20), y = f.head + U(6), w = f.w * 0.52f;
        UiKit.Text(new Rect(x, y, w, U(28)), "HOST A ROOM", UiKit.HeavyItalic, 23f, UiKit.Fg);
        y += U(34);
        UiKit.Kicker(new Rect(x, y, w, U(12)), "Room name", UiKit.InkMuted, 8f); y += U(13);
        string t = MpUi.Field(new Rect(x - U(4), y, w, U(32)), roomName, 24, "Room name", 12.5f);
        if (t != roomName) roomName = t;
        y += U(40);
        UiKit.Kicker(new Rect(x, y, w, U(12)), "Circuit", UiKit.InkMuted, 8f); y += U(13);
        var cr = new Rect(x - U(4), y, w, U(32));
        UiKit.Slant(cr, UiKit.Chip);
        if (UiKit.Glyph(new Rect(cr.x + U(8), cr.y, U(40), cr.height), "‹", 20f)) trackIdx = TrackStep(trackIdx, -1);
        if (UiKit.Glyph(new Rect(cr.xMax - U(48), cr.y, U(40), cr.height), "›", 20f)) trackIdx = TrackStep(trackIdx, 1);
        string tu = UiKit.Upper(trackShown);
        UiKit.Text(cr, tu, UiKit.HeavyItalic, UiKit.Fit(tu, UiKit.HeavyItalic, 12.5f, cr.width - U(110), 8f), UiKit.Fg, TextAnchor.MiddleCenter);
        y += U(40);
        float half = w * 0.5f;
        UiKit.Kicker(new Rect(x, y, half, U(12)), "Laps", UiKit.InkMuted, 8f);
        UiKit.Kicker(new Rect(x + half, y, half, U(12)), "Drivers", UiKit.InkMuted, 8f); y += U(14);
        lapsSel = UiKit.PillTabs(new Rect(x, y, 0f, U(26)), LapsNames, lapsSel, 9f, true, false, 0x4D51);
        maxSel = UiKit.PillTabs(new Rect(x + half, y, 0f, U(26)), MaxNames, maxSel, 9f, true, false, 0x4D52);
        y += U(34);
        UiKit.Kicker(new Rect(x, y, half, U(12)), "Who can join", UiKit.InkMuted, 8f);
        UiKit.Kicker(new Rect(x + half, y, half, U(12)), "Ghost mode", UiKit.InkMuted, 8f); y += U(14);
        whoSel = UiKit.PillTabs(new Rect(x, y, 0f, U(26)), WhoNames, whoSel, 8.6f, true, false, 0x4D53);
        ghostSel = UiKit.PillTabs(new Rect(x + half, y, 0f, U(26)), GhostNames, ghostSel, 8.6f, true, false, 0x4D54);

        // the summary card
        var card = new Rect(f.x1 - U(270), f.head + U(10), U(260), U(200));
        UiKit.Slant(card, UiKit.Chip, UiKit.SkewPanel);
        float s = UiKit.SlantW(card.height, UiKit.SkewPanel), cx = card.x + s + U(8), cw = card.width - 2f * s - U(12), cy = card.y + U(16);
        UiKit.Kicker(new Rect(cx, cy, cw, U(12)), "Your room", UiKit.InkMuted, 8f); cy += U(13);
        UiKit.Text(new Rect(cx, cy, cw + U(6), U(18)), roomName, UiKit.HeavyItalic, UiKit.Fit(roomName, UiKit.HeavyItalic, 13f, cw, 9f), UiKit.Fg); cy += U(26);
        UiKit.Kicker(new Rect(cx - s * 0.15f, cy, cw, U(12)), "Race", UiKit.InkMuted, 8f); cy += U(13);
        UiKit.Text(new Rect(cx - s * 0.17f, cy, cw + U(6), U(18)), sumRace, UiKit.HeavyItalic, UiKit.Fit(sumRace, UiKit.HeavyItalic, 12.5f, cw, 8f), UiKit.Fg); cy += U(26);
        UiKit.Kicker(new Rect(cx - s * 0.3f, cy, cw, U(12)), "Seats", UiKit.InkMuted, 8f); cy += U(13);
        UiKit.Text(new Rect(cx - s * 0.32f, cy, cw + U(6), U(18)), sumSeats, UiKit.HeavyItalic, 12.5f, UiKit.Fg); cy += U(28);
        UiKit.Text(new Rect(cx - s * 0.45f, cy, cw, U(30)), "Friends can join with your room code too. You start the race when everyone is ready.", UiKit.Body, 8.4f, UiKit.InkMuted, TextAnchor.UpperLeft, true);

        if (NoteOn) UiKit.Text(new Rect(f.x1 - U(470), f.actY - U(36), U(220), U(14)), note, UiKit.Semi, 9f, UiKit.BadInk, TextAnchor.MiddleRight);
        if (UiKit.BlackButton(new Rect(f.x1 - U(230), f.actY - U(20), U(220), U(40)), busy ? "Creating..." : "Create room", 14f, MpScreens.Live && !busy && roomName.Trim().Length > 0))
        {
            busy = true;
            Mp.Rooms.Create(new MpRoomSettings { Name = roomName.Trim(), Track = trackIdx, Laps = LapsVals[lapsSel], Max = MaxVals[maxSel], Private = whoSel == 1, AllowGhost = ghostSel == 0 }, Entered);
        }
        if (MpUi.BackLink(f, null)) MpScreens.Back();
    }

    // ---------------------------------------------------------------- the room (and the result after a race)
    static MpRoomInfo shownRoom;
    static int shownSeats = -1, shownReady = -1, shownPhase = -1;
    static string caption = "", gridHead = "", gridInfo = "", chatCount = "", resHead = "", resInfo = "";
    static bool inviteOpen;

    static void LobbyStrings(MpLobby l)
    {
        int ready = 0; foreach (var st in l.Seats) if (st.Ready) ready++;
        if (shownRoom == l.Room && shownSeats == l.Seats.Count && shownReady == ready && shownPhase == (int)l.Phase) return;
        shownRoom = l.Room; shownSeats = l.Seats.Count; shownReady = ready; shownPhase = (int)l.Phase;
        string tn = UiKit.Upper(TrackName(l.Room.Track, l.Room.TrackName));
        caption = "Room  ·  " + l.Room.Name + (l.InviteCode.Length > 0 ? "  ·  code " + l.InviteCode : "");
        gridHead = "GRID  " + l.Seats.Count + " / " + l.Room.Max;
        gridInfo = tn + "  ·  " + l.Room.Laps + " LAPS  ·  " + ready + " READY";
        chatCount = l.Seats.Count + (l.Seats.Count == 1 ? " DRIVER" : " DRIVERS");
        resHead = "RACE OVER";
        int myPos = 0; foreach (var rr in l.Results) if (rr.Me) myPos = rr.Pos;
        resInfo = tn + "  ·  " + (myPos > 0 ? "YOU FINISHED P" + myPos + "  ·  " : "") + ready + " / " + l.Seats.Count + " READY FOR THE NEXT RACE";
    }

    internal static void DrawLobby(bool results)
    {
        // the invite sheet takes every touch and key while open: the room under it sees them as used
        var ev = Event.current; var et = ev.type;
        bool block = inviteOpen && MpUiPlayers.Blocks(et);
        if (block) ev.type = EventType.Used;
        DrawRoom(results);
        if (block) ev.type = et;
        if (inviteOpen && Mp.Rooms.Lobby != null && MpScreens.Cur != MpScreens.Page.Rooms) InviteSheet(Mp.Rooms.Lobby);
    }

    static void DrawRoom(bool results)
    {
        Hook();
        var rooms = Mp.Rooms;
        var l = rooms.Lobby;
        if (l == null) { MpScreens.Go(MpScreens.Page.Rooms, MpScreens.Page.Rooms); return; }
        if (l.Phase == MpPhase.Results && !results) { MpScreens.Go(MpScreens.Page.Results, MpScreens.Page.Rooms); return; }
        LobbyStrings(l);
        var f = UiKit.PaperFrame();
        UiKit.PaperPage();
        UiKit.Masthead(f, UiKit.NavNone, false, caption);
        float chatW = f.w * 0.4f;
        var chatR = new Rect(f.x1 - chatW, f.head + U(4), chatW, f.bottom - U(14) - f.head - U(4));
        float x0 = f.x0 + U(10), x1 = chatR.x - U(18), y = f.head + U(4);
        var me = l.Me;
        if (!results)
        {
            UiKit.Text(new Rect(x0, y, U(220), U(22)), gridHead, UiKit.HeavyItalic, 17f, UiKit.Fg);
            UiKit.Text(new Rect(x0, y + U(21), x1 - x0 - U(96), U(12)), gridInfo, UiKit.Heavy, UiKit.Fit(gridInfo, UiKit.Heavy, 8f, x1 - x0 - U(96), 6.5f), UiKit.InkSub);
            if (UiKit.SlantButton(new Rect(x1 - U(88), y + U(2), U(84), U(26)), "+ Invite", UiKit.Chosen, false, 9.5f)) OpenInvite();
            Grid(new Rect(x0, y + U(40), x1 - x0, f.foot - y - U(46)), l);
            // the action row
            float ay = f.actY - U(18);
            float sx = x0;
            if (l.IAmViewer)
                UiKit.Text(new Rect(sx, ay, x1 - x0 - U(260), U(26)), "WATCHING  ·  the race opens here when it starts", UiKit.HeavyItalic, 10f, UiKit.Fg);
            else if (l.Room.AllowGhost)
            {
                bool g = me != null && me.Ghost;
                if (Switch(new Rect(sx, ay + U(4), U(32), U(18)), g)) rooms.SetGhost(!g);
                UiKit.Text(new Rect(sx + U(40), ay, U(90), U(26)), "GHOST ME", UiKit.HeavyItalic, 10.5f, UiKit.Fg);
            }
            else UiKit.Text(new Rect(sx, ay, U(150), U(26)), "No ghosts in this room", UiKit.Semi, 9f, UiKit.InkMuted);
            if (UiKit.SlantButton(new Rect(x1 - U(250), ay - U(4), U(80), U(34)), "Leave", UiKit.Chosen, false, 11f)) { rooms.Leave(); MpScreens.Go(MpScreens.Page.Rooms, MpScreens.Page.Rooms); return; }
            if (l.IAmHost)
            {
                if (UiKit.BlackButton(new Rect(x1 - U(162), ay - U(6), U(162), U(38)), "Start race", 13f, l.CanStart)) rooms.StartRace(why => { if (why.Length > 0) Note(why); });
            }
            else if (!l.IAmViewer)
            {
                bool rd = me != null && me.Ready;
                if (UiKit.SlantButton(new Rect(x1 - U(162), ay - U(6), U(162), U(38)), rd ? "Ready" : "I'm ready", rd ? UiKit.Chosen : UiKit.Team, !rd, 13f)) rooms.SetReady(!rd);
            }
        }
        else
        {
            UiKit.Text(new Rect(x0, y, x1 - x0, U(22)), resHead, UiKit.HeavyItalic, 17f, UiKit.Fg);
            UiKit.Text(new Rect(x0, y + U(21), x1 - x0, U(12)), resInfo, UiKit.Heavy, UiKit.Fit(resInfo, UiKit.Heavy, 8f, x1 - x0, 6.5f), UiKit.InkSub);
            Results(new Rect(x0, y + U(40), x1 - x0, f.foot - y - U(46)), l);
            float ay = f.actY - U(18);
            if (UiKit.SlantButton(new Rect(x0, ay - U(4), U(110), U(34)), "Leave room", UiKit.Chosen, false, 11f)) { rooms.Leave(); MpScreens.Go(MpScreens.Page.Rooms, MpScreens.Page.Rooms); return; }
            bool rd = me != null && me.Ready;
            if (!l.IAmViewer && UiKit.SlantButton(new Rect(x1 - U(180), ay - U(6), U(180), U(38)), rd ? "Ready" : "Race again", rd ? UiKit.Chosen : UiKit.Team, !rd, 13f)) rooms.SetReady(!rd);
        }
        if (NoteOn) UiKit.Text(new Rect(x0, f.actY - U(44), x1 - x0, U(14)), note, UiKit.Semi, 9f, UiKit.BadInk, TextAnchor.MiddleRight);
        MpUi.Chat(chatR, l, rooms, "Room chat", chatCount);
        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { e.Use(); rooms.Leave(); MpScreens.Go(MpScreens.Page.Rooms, MpScreens.Page.Rooms); }
    }

    // the grid: two staggered columns like a real grid, pole on the left
    static void Grid(Rect r, MpLobby l)
    {
        int n = l.Seats.Count, rowsN = Mathf.Max(5, (n + 1) / 2);
        float colW = (r.width - U(14)) * 0.5f, stagger = U(12);
        float pitch = Mathf.Min(U(34), (r.height - stagger) / rowsN), h = pitch - U(5);
        for (int i = 0; i < n; i++)
        {
            var st = l.Seats[i];
            int col = i % 2, row = i / 2;
            var sr = new Rect(r.x + col * (colW + U(14)), r.y + row * pitch + col * stagger, colW, h);
            UiKit.Slant(sr, st.Me ? UiKit.Chosen : UiKit.Chip, UiKit.SkewPanel);
            float s = UiKit.SlantW(h, UiKit.SkewPanel);
            if (st.Me) UiKit.Slant(new Rect(sr.x, sr.y, s + U(3), h), UiKit.Team, UiKit.SkewPanel);
            float x = sr.x + s + U(6);
            UiKit.Text(new Rect(x, sr.y, U(26), h), SeatNum(i), UiKit.HeavyItalic, 10f, UiKit.InkMuted);
            x += U(24);
            x += MpUi.Cc(new Rect(x, sr.y, U(20), h), st.Country);
            float nw = Mathf.Min(UiKit.Width(st.Name, UiKit.HeavyItalic, 10f), sr.xMax - s - x - U(60));
            UiKit.Text(new Rect(x, sr.y, nw + U(4), h), st.Name, UiKit.HeavyItalic, UiKit.Fit(st.Name, UiKit.HeavyItalic, 10f, nw + U(2), 7f), UiKit.Fg);
            x += nw + U(6);
            if (st.Host) x += Tag(new Rect(x, sr.y, 0f, h), "HOST", UiKit.InkSub);
            if (st.Me) x += Tag(new Rect(x, sr.y, 0f, h), "YOU", UiKit.Fg);
            float rx = sr.xMax - s - U(10);
            MpUi.ReadyDot(new Vector2(rx, sr.center.y), st.Ready || st.Host);
            if (st.Ghost) UiKit.Text(new Rect(rx - U(52), sr.y, U(42), h), "GHOST", UiKit.Heavy, 7.4f, new Color(0.62f, 0.71f, 1f), TextAnchor.MiddleRight);
        }
    }

    static readonly string[] seatNum = new string[20];
    static string SeatNum(int i) { if (seatNum[i] == null) seatNum[i] = "P" + (i + 1); return seatNum[i]; }
    static readonly string[] posNum = new string[21];
    static string PosNum(int p) { p = Mathf.Clamp(p, 0, 20); if (posNum[p] == null) posNum[p] = p.ToString(); return posNum[p]; }

    static float Tag(Rect r, string t, Color c)
    {
        float w = UiKit.Width(t, UiKit.Heavy, 6.8f) + U(8);
        var tr = new Rect(r.x, r.center.y - U(6), w, U(12));
        UiKit.Rect(tr, UiKit.ChipHi, 2f);
        UiKit.Text(tr, t, UiKit.Heavy, 6.8f, c, TextAnchor.MiddleCenter);
        return w + U(4);
    }

    static bool Switch(Rect r, bool on)
    {
        bool hit = UiKit.Press(r, true, out float p);
        float k = UiKit.Smooth(0x4D55, on ? 1f : 0f, 16f);
        UiKit.Rect(r, Color.Lerp(UiKit.PaperTrack, UiKit.Team, k), 999f);
        float d = r.height - U(4);
        UiKit.Rect(new Rect(Mathf.Lerp(r.x + U(2), r.xMax - U(2) - d, k), r.y + U(2), d, d), Color.Lerp(UiKit.InkSub, Color.white, k), 999f);
        return hit;
    }

    static void Results(Rect r, MpLobby l)
    {
        float pitch = Mathf.Min(U(29), r.height / Mathf.Max(1, l.Results.Count)), h = pitch - U(4);
        for (int i = 0; i < l.Results.Count; i++)
        {
            var rr = l.Results[i];
            var row = new Rect(r.x, r.y + i * pitch, r.width, h);
            if (row.yMax > r.yMax) break;
            UiKit.Slant(row, rr.Me ? UiKit.Chosen : UiKit.Chip, UiKit.SkewPanel);
            float s = UiKit.SlantW(h, UiKit.SkewPanel), x = row.x + s + U(8);
            UiKit.Text(new Rect(x, row.y, U(22), h), PosNum(rr.Pos), UiKit.HeavyItalic, 12f, UiKit.Fg);
            x += U(26);
            x += MpUi.Cc(new Rect(x, row.y, U(20), h), rr.Country);
            UiKit.Text(new Rect(x, row.y, row.width * 0.5f, h), rr.Name, UiKit.HeavyItalic, 10.5f, UiKit.Fg);
            UiKit.Text(new Rect(row.xMax - s - U(150), row.y, U(84), h), rr.Time, UiKit.Heavy, 9f, UiKit.InkSoft, TextAnchor.MiddleRight);
            UiKit.Text(new Rect(row.xMax - s - U(62), row.y, U(52), h), rr.XpText, UiKit.Heavy, 8.6f, UiKit.GoodInk, TextAnchor.MiddleRight);
        }
    }

    // ---- "+ Invite": the room code, friends (online first) with Invite on each, and a search for any driver
    static string inviteTyped = "", inviteRoom = "";
    static bool inviteSearch;
    static void OpenInvite()
    {
        inviteOpen = true; inviteTyped = ""; inviteSearch = false; GUIUtility.keyboardControl = 0;
        var l = Mp.Rooms.Lobby;
        string room = l != null ? l.Room.Id : "";
        if (room != inviteRoom) { inviteRoom = room; Mp.Players.ClearInvited(); }
        Mp.Players.Type("");
        if (!Mp.TestRooms) Mp.Players.LoadFriends();
    }
    internal static void ShotInvite() { OpenInvite(); }

    static string inviteHead = ""; static int inviteVer = -1;
    static void InviteSheet(MpLobby l)
    {
        var p = Mp.Players;
        if (p.Version != inviteVer)
        {
            inviteVer = p.Version;
            inviteHead = inviteSearch ? "RESULTS  ·  " + p.Results.Count : "FRIENDS  ·  " + p.FriendsOnline + " ONLINE";
        }
        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { e.Use(); inviteOpen = false; return; }
        UiKit.Rect(new Rect(0, 0, Screen.width, Screen.height), UiKit.A(UiKit.Paper, 0.8f));
        var s = UiKit.Safe;
        float w = Mathf.Min(U(360), s.width - U(40)), h = s.height - U(56);
        var c = new Rect(s.center.x - w * 0.5f, s.y + U(28), w, h);
        UiKit.Rect(c, UiKit.Paper);                       // the page's own colour: the field and the rows stand out on it
        UiKit.Outline(c, UiKit.Chosen, 0f, Mathf.Max(1f, U(1f)));
        float x = c.x + U(18), iw = c.width - U(36), y = c.y + U(14);
        UiKit.Text(new Rect(x, y, iw, U(22)), "INVITE FRIENDS", UiKit.HeavyItalic, 14f, UiKit.Fg);
        if (l.InviteCode.Length > 0)
        {
            UiKit.Kicker(new Rect(x, y - U(2), iw, U(10)), "Room code", 6.8f, TextAnchor.UpperRight);
            UiKit.Text(new Rect(x, y + U(7), iw, U(18)), l.InviteCode, UiKit.HeavyItalic, 12f, UiKit.Fg, TextAnchor.MiddleRight);
        }
        y += U(30);
        string t = MpUi.Field(new Rect(x, y, iw, U(28)), inviteTyped, 16, "Search any driver", 10.5f);
        if (t != inviteTyped) { inviteTyped = t; inviteSearch = t.Trim().Length > 0; p.Type(t); inviteVer = -1; }
        y += U(36);
        UiKit.Kicker(new Rect(x, y, iw, U(12)), inviteHead, 7.6f);
        y += U(14);
        var list = inviteSearch ? p.Results : p.FriendsList;
        var lr = new Rect(x - U(8), y, iw + U(8), c.yMax - U(40) - y);
        MpUiPlayers.Rows(lr, list, null, null, 2, !inviteSearch);
        if (list.Count == 0 || (!inviteSearch && p.Friends == 0))
            UiKit.Text(new Rect(x, y + U(4), iw, U(30)), inviteSearch ? (p.Problem.Length > 0 ? p.Problem : p.Busy ? "Searching..." : "No driver by that name or ID")
                : "No friends yet. Search a driver, or share the room code.", UiKit.Semi, 9f, UiKit.InkMuted, TextAnchor.UpperLeft, true);
        if (UiKit.Link(new Rect(x, c.yMax - U(38), U(90), U(36)), "‹  Close", null, true, 10f)) inviteOpen = false;
    }
}
