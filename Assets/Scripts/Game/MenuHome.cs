// MenuHome.cs — the Home page of the front end (MenuUI, Page.Start) in the "F · Soft dark" look (UiKit.cs), over the 3D
// studio (MenuStudio.cs: the driver standing in the middle on the plain page; drag across the middle to turn him) and the
// backdrop behind him (MenuStripes.cs: a dark grey floor ellipse under his feet, two thin livery lines right of him in
// the accent and mid grey, leaning 22°, passing behind the next-race card).
// Layout (the "F · Soft dark — Home" mockup (FHome.dc.html), 1200 x 540 px = 2400 x 1080 at 0.5x; 1 px = 0.72 units):
//  * masthead: "APEX/WORLD SERIES" (the slash in the accent) and the dark nav pill (PLAY raised grey: Home is where play starts)
//  * left: the driver's number "01" in heavy italic with a thin accent bar, his name, LEVEL with a thin line
//    and the XP, the driver rating and the safety rating as quiet type (a grey caption, the grade in heavy italic, the
//    value) split by a hairline; the whole block opens the Driver page. Under it, above the tiles: the licence credits
//  * right: the next race as a dark grey slanted card (a page-colour gap round it): a red kicker ("NEXT · QUICK RACE"; the
//    round in a championship), the circuit in off-white italic capitals, laps / pole / weather, the circuit outline in off-white;
//    a tap changes it (the Circuit step, or the career hub)
//  * bottom: the other three modes as dark grey slanted tiles with a line icon and italic capitals (championship
//    trophy, race weekend flag, practice stopwatch, quick race bolt) and the only coloured block, RACE = the last mode
//    and circuit, straight to the Setup step; in the career mode "Continue career" / "Start career" (the career hub).
// Strings are built when what they show changes, not per frame.
using FormulaSim;
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeyHome = "home";

    int homeKey = int.MinValue; string homeNext, homeName, homeInfo, homeRace = "Race"; bool homeSeasonTried;
    static readonly int[] HomeTileOrder = { ModeChampionship, ModeWeekend, ModePractice, ModeQuick }; // the tiles: the first three that are not the current mode
    readonly int[] homeTiles = new int[3]; readonly string[] homeTileSub = new string[3];
    int homeMap = -1;

    // the home page's strings: rebuilt when the mode, circuit, race length, weather, time, season or profile changes
    void HomeStrings(int map)
    {
        MenuProfile.Load();
        if (!homeSeasonTried) { homeSeasonTried = true; if (!Season.Active && Season.HasSave) Season.Load(); } // once: not a file check per frame
        var sd = Season.Data;
        int key = mode * 1000 + map + lapsIdx * 100000 + (sd != null ? (sd.round + 1) * 1000000 + sd.results.Count * 37 + sd.seasonNo * 7919 + 13 : 0)
                + cards[Mathf.Clamp(map, 0, cards.Length - 1)].length.Length * 3 + Weather.Index * 7 + TimeOfDay.Index * 70001;
        if (key == homeKey && homeNext != null) return;
        homeKey = key;
        bool running = Season.Active && !Season.Over;

        homeNext = "Next  ·  " + (mode == ModeChampionship ? (running ? "Career  ·  round " + (sd.round + 1) : "Career") : ModeNames[mode]);
        homeRace = mode == ModeChampionship ? (Season.Active ? "Continue career" : "Start career") : mode == ModePractice ? "Practice" : "Race";
        string wx = Weather.Names[Mathf.Clamp(Weather.Index, 0, Weather.Names.Length - 1)] + "  ·  " + TimeOfDay.Names[Mathf.Clamp(TimeOfDay.Index, 0, TimeOfDay.Names.Length - 1)];
        homeMap = -1;
        if (mode == ModeChampionship)
        {
            if (running)
            {
                homeMap = Season.CircuitIndex(sd.round);
                homeName = Circuits.All[homeMap].name.ToUpperInvariant();
                homeInfo = Season.GpNames[sd.round] + "\n" + Season.TierNames[Season.Tier] + " tier  ·  " + LapCounts[lapsIdx] + " laps\n" + wx;
            }
            else
            {
                homeName = Season.Over ? "SEASON COMPLETE" : "NEW CAREER";
                homeInfo = Season.Over ? "Season " + sd.seasonNo + "\nNext season" : "A rookie, a promise,\na nemesis";
            }
        }
        else
        {
            var c = cards[Mathf.Clamp(map, 0, cards.Length - 1)];
            homeMap = map != playgroundIdx ? map : -1;
            homeName = c.upper;
            if (map == playgroundIdx) homeInfo = "Free driving\n0-100  ·  top speed\n" + wx;
            else if (mode == ModePractice) homeInfo = (c.length != "—" ? c.length + "  ·  " : "") + "solo laps\nGhost of your best lap\n" + wx;
            else homeInfo = lapsText[lapsIdx] + (c.length != "—" ? "  ·  " + c.length : "") + "\n" + (c.pole != "—" ? "Pole " + c.pole : "Pole —") + "\n" + wx;
        }

        // the tiles: the three modes that RACE does not start
        int k = 0;
        for (int j = 0; j < HomeTileOrder.Length && k < 3; j++) if (HomeTileOrder[j] != mode) homeTiles[k++] = HomeTileOrder[j];
        for (int i = 0; i < 3; i++)
        {
            int m = homeTiles[i];
            homeTileSub[i] = m == ModeChampionship ? (running ? "Round " + (sd.round + 1) + " of " + Season.Rounds + (sd.results.Count > 0 ? "  ·  P" + Season.Rank(0) : "") : Season.Over ? "Season complete" : "New career")
                           : m == ModePractice ? "Lap records  ·  ghost" : m == ModeWeekend ? "Quali + race" : "Straight to the grid";
        }
    }

    Choice DrawHome(ref int map)
    {
        // no page fill: the studio camera clears to the page colour, the backdrop and the driver stand in the middle
        var f = Masthead(UiKit.NavPlay);
        HomeStrings(map);
        float y0 = f.safe.y, x0 = f.x0, x1 = f.x1;
        var ch = Choice.None;

        // ---- bottom: the tiles and RACE (laid out first: the credits sit above them)
        float th = U(48), ty = f.bottom - U(20) - th, bx0 = x0 + U(8), bx1 = x1 - U(8);
        float raceW = Mathf.Min(UiKit.BlackButtonWidth(homeRace, 18.8f) + U(24), f.w * 0.34f);
        var race = new Rect(bx1 - raceW, ty, raceW, th);
        // the tiles end before the livery lines cross the row (they lean left towards the bottom), unless that would make
        // them too narrow: then the lines simply pass behind the last tile, as they pass behind the next-race card
        float gap = U(9), natural = 0f, tilesEnd = race.x - U(18);
        float clear = MenuStripes.ClearLeftOf(ty + th) - U(14);
        if (clear - bx0 >= 3f * U(128) + 2f * gap) tilesEnd = Mathf.Min(tilesEnd, clear);
        float tilesW = tilesEnd - bx0;
        for (int i = 0; i < 3; i++) natural += Mathf.Max(U(141), UiKit.TileWidth(ModeNames[homeTiles[i]], homeTileSub[i], th));
        float tk = Mathf.Min(1f, (tilesW - 2f * gap) / Mathf.Max(1f, natural));

        // ---- left: the driver (number, name, level, DR / SR) -> Driver page
        float lw = Mathf.Min(U(262), f.w * 0.32f);
        float e0 = UiKit.Enter(KeyHome, 0, 0.05f, 0.45f);
        UiKit.PushAlpha(e0);
        var block = UiKit.Slide(new Rect(x0 + U(3), y0 + U(62), lw, U(196)), e0, -10f);
        bool hitDriver = DriverBlock(block, y0, true);
        UiKit.PopAlpha();
        if (hitDriver) GoPage(Page.Driver);

        // ---- right: the next race, a dark grey slanted card with a page-colour gap round it
        float rw = Mathf.Min(U(260), f.w * 0.33f);
        float e1 = UiKit.Enter(KeyHome, 1, 0.05f, 0.45f);
        UiKit.PushAlpha(e1);
        var card = UiKit.Slide(new Rect(x1 - U(6) - rw, y0 + U(72), rw, U(154)), e1, 10f);
        if (NextCard(card)) { if (mode == ModeChampionship) season.Open(); else GoPlay(StepCircuit, 1); }
        UiKit.PopAlpha();

        // ---- drag across the middle: turn the driver
        studio.Spin(new Rect(block.xMax + U(8), f.head + U(4), card.x - U(8) - block.xMax - U(8), ty - U(8) - f.head - U(4)));

        // ---- the tiles (the modes RACE does not start) and RACE, the one coloured block
        float ea = UiKit.Enter(KeyHome, 3, 0.04f, 0.45f);
        UiKit.PushAlpha(ea);
        float lx = bx0;
        for (int i = 0; i < 3; i++)
        {
            int m = homeTiles[i];
            float w = Mathf.Max(U(141), UiKit.TileWidth(ModeNames[m], homeTileSub[i], th)) * tk;
            if (UiKit.Tile(UiKit.Rise(new Rect(lx, ty, w, th), ea, 8f), ModeIcon(m), ModeNames[m], homeTileSub[i]))
            {
                mode = m; PlayerPrefs.SetInt("gameMode", mode);
                if (m == ModeChampionship) season.Open(); else GoPlay(StepCircuit, 1);
            }
            lx += w + gap;
        }
        if (UiKit.BlackButton(UiKit.Rise(race, ea, 8f), homeRace, 18.8f)) { if (mode == ModeChampionship) season.Open(); else GoPlay(StepSetup, 1); } // the career: straight to its hub
        UiKit.PopAlpha();

        // ---- the licence credits for the people, car and steering-wheel models (CC BY / MIT) and the map data: always on
        // Home, a small wrapped block above the tiles
        HomeCredits(x0 + U(3), block.yMax + U(4), ty - U(8), e0);
        return ch;
    }

    // the next race: a dark grey parallelogram (a page-colour gap round it, so the livery lines read as passing behind it), the
    // content upright with generous padding; true when tapped
    int nameFitKey; float nameFitSize = 23f, nameFitH;
    bool NextCard(Rect card)
    {
        bool hit = UiKit.Press(card, true, out float pn);
        UiKit.Slant(UiKit.SlantGrow(card, U(3.6f)), UiKit.Paper);
        UiKit.Slant(card, Color.Lerp(UiKit.Chip, UiKit.ChipHi, pn));
        float sk = UiKit.SlantW(card.height), px = card.x + sk * 0.5f + U(28), pw = card.xMax - sk * 0.5f - U(24) - px;
        float y = card.y + U(16);
        string kick = UiKit.Caps(homeNext);
        UiKit.Text(new Rect(px, y, pw, U(14)), kick, UiKit.Heavy, UiKit.Fit(kick, UiKit.Heavy, 8f, pw, 6f), UiKit.RedOnInk);
        y += U(21);
        // the circuit: off-white italic capitals, up to two lines
        int nk = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(homeName) ^ (Mathf.RoundToInt(pw) * 7919) ^ Screen.height;
        if (nk != nameFitKey)
        {
            nameFitKey = nk; nameFitSize = 23f;
            while (nameFitSize > 14f && UiKit.Height(homeName, UiKit.HeavyItalic, nameFitSize, pw + U(4)) > U(nameFitSize * 2.35f)) nameFitSize -= 1f;
            nameFitH = UiKit.Height(homeName, UiKit.HeavyItalic, nameFitSize, pw + U(4));
        }
        UiKit.Text(new Rect(px - U(1), y, pw + U(4), nameFitH), homeName, UiKit.HeavyItalic, nameFitSize, UiKit.Fg, TextAnchor.UpperLeft, true);
        y += nameFitH + U(8);
        // laps, pole, weather; the outline in off-white beside them (once built: MenuUI.Preview, after a moment on the page)
        UiKit.Text(new Rect(px, y, pw * 0.6f + U(20), card.yMax - U(10) - y), homeInfo, UiKit.Body, 9.2f, UiKit.InkSoft, TextAnchor.UpperLeft);
        if (homeMap >= 0)
        {
            var pv = homeMap < previews.Length ? previews[homeMap] : null;
            if (pv == null && Event.current.type == EventType.Repaint && GUIUtility.hotControl == 0 && UiKit.Opened(KeyHome) > 0.6f) pv = Preview(homeMap, drawLoaded, drawLoadedFor);
            if (pv != null && pv.thumb != null && Event.current.type == EventType.Repaint)
            {
                float aw = Mathf.Min(U(80), pw * 0.42f);
                var area = new Rect(px + pw - aw, y - U(4), aw, card.yMax - U(12) - (y - U(4)));
                var dr = FitAspect(area, pv.thumb.width / (float)pv.thumb.height);
                dr.x = area.xMax - dr.width; dr.y = area.yMax - dr.height;
                GUI.DrawTexture(dr, pv.thumb, ScaleMode.StretchToFill, true, 0f, UiKit.TintOf(UiKit.Fg), 0f, 0f);
            }
        }
        return hit;
    }

    // the credits block: wrapped small grey text from (x, top) down to bottom, as wide as the stripes leave free
    int credKey; float credSize = 6f, credH;
    void HomeCredits(float x, float top, float bottom, float alpha)
    {
        // as wide as the left column allows: clear of the floor ellipse under the driver (screen centre) and the lines
        float w = Mathf.Min(U(270), Mathf.Min(MenuStripes.ClearLeftOf(bottom), Screen.width * 0.5f - U(100)) - U(14) - x);
        if (w < U(60) || bottom - top < U(12)) return;
        int key = Mathf.RoundToInt(w) * 7919 + Mathf.RoundToInt(bottom - top) * 31 + Screen.height;
        if (key != credKey)
        {
            credKey = key; credSize = 6.2f;
            while (credSize > 4.6f && UiKit.Height(HomeCredit, UiKit.Body, credSize, w) > bottom - top) credSize -= 0.2f;
            credH = UiKit.Height(HomeCredit, UiKit.Body, credSize, w);
        }
        UiKit.Text(new Rect(x, bottom - credH, w, credH + U(2)), HomeCredit, UiKit.Body, credSize, UiKit.A(UiKit.InkMuted, alpha), TextAnchor.UpperLeft, true);
    }
    const string HomeCredit = People.Credit + "\n" + CarModel.CarCredit + "\n" + CarModel.WheelCredit + "  ·  " + RealWorld.Attribution;
}
