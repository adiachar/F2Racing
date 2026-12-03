// MenuHome.cs — the Home page of the front end (MenuUI, Page.Start) in the "Livery pop" look (UiKit.cs, Option B),
// over the 3D studio (MenuStudio.cs: the driver standing in the middle; drag across the middle to turn him) and the
// livery stripes behind him (MenuStripes.cs: a wide team-red band, a black band and a thin yellow band, leaning 22°).
// Layout (the "B · Livery pop — Home" mockup, 1200 x 540 px = 2400 x 1080 at 0.5x; 1 px = 0.72 units):
//  * masthead: "APEX/WORLD SERIES" and the nav pill (PLAY lit: Home is where play starts)
//  * left: the driver's number "01" in heavy italic ink with a red slanted bar, his name, the blue slanted LEVEL tag,
//    the DR and SR plates (slanted, ink-framed, the grade letter on a colour block: DR purple, SR by grade); the whole
//    block opens the Driver page. Under it, above the tiles: the licence credits (small, wrapped, clear of the stripes)
//  * right: the next race as a black card (left edge slanted): a yellow kicker ("NEXT · QUICK RACE"), the round as a
//    red tag in a championship, the circuit in white italic capitals, laps / pole / weather, the circuit outline in
//    yellow; a tap changes it (the Circuit step, or the career hub)
//  * bottom: the other three modes as slanted colour tiles with a white line icon (championship blue + trophy, race
//    weekend yellow + flag, practice green + stopwatch, quick race red + bolt) and the red RACE = the last mode and
//    circuit, straight to the Setup step; in the career mode "Continue career" / "Start career" (the career hub).
// Strings are built when what they show changes, not per frame.
using FormulaSim;
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeyHome = "home";

    int homeKey = int.MinValue; string homeNext, homeName, homeInfo, homeRound, homeRace = "Race"; bool homeSeasonTried;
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

        homeNext = "Next  ·  " + (mode == ModeChampionship ? "Career" : ModeNames[mode]);
        homeRace = mode == ModeChampionship ? (Season.Active ? "Continue career" : "Start career") : mode == ModePractice ? "Practice" : "Race";
        bool running = Season.Active && !Season.Over;
        string wx = Weather.Names[Mathf.Clamp(Weather.Index, 0, Weather.Names.Length - 1)] + "  ·  " + TimeOfDay.Names[Mathf.Clamp(TimeOfDay.Index, 0, TimeOfDay.Names.Length - 1)];
        homeRound = null; homeMap = -1;
        if (mode == ModeChampionship)
        {
            if (running)
            {
                homeMap = Season.CircuitIndex(sd.round);
                homeName = Circuits.All[homeMap].name.ToUpperInvariant();
                homeRound = "ROUND " + (sd.round + 1);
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
        // no page fill: the studio camera clears to white, the stripes and the driver stand in the middle
        var f = Masthead(UiKit.NavPlay);
        HomeStrings(map);
        float y0 = f.safe.y, x0 = f.x0, x1 = f.x1;
        var ch = Choice.None;

        // ---- bottom: the tiles and RACE (laid out first: the credits sit above them)
        float th = U(50), ty = f.bottom - U(19) - th;
        float raceW = Mathf.Min(UiKit.BlackButtonWidth(homeRace, 20f) + U(20), f.w * 0.34f);
        var race = new Rect(x1 - raceW, ty, raceW, th);
        float gap = U(10), tilesW = race.x - U(18) - (x0 + U(6)), natural = 0f;
        for (int i = 0; i < 3; i++) natural += UiKit.TileWidth(ModeNames[homeTiles[i]], homeTileSub[i], th);
        float tk = Mathf.Min(1f, (tilesW - 2f * gap) / Mathf.Max(1f, natural));

        // ---- left: the driver (number, name, level, DR / SR) -> Driver page
        float lw = Mathf.Min(U(262), f.w * 0.32f);
        float e0 = UiKit.Enter(KeyHome, 0, 0.05f, 0.45f);
        UiKit.PushAlpha(e0);
        var block = UiKit.Slide(new Rect(x0, y0 + U(62), lw, U(196)), e0, -10f);
        bool hitDriver = DriverBlock(block, y0, true);
        UiKit.PopAlpha();
        if (hitDriver) GoPage(Page.Driver);

        // ---- right: the next race, a black card
        float rw = Mathf.Min(U(238), f.w * 0.3f);
        float e1 = UiKit.Enter(KeyHome, 1, 0.05f, 0.45f);
        UiKit.PushAlpha(e1);
        var card = UiKit.Slide(new Rect(x1 - rw, y0 + U(69), rw, U(150)), e1, 10f);
        if (NextCard(card)) { if (mode == ModeChampionship) season.Open(); else GoPlay(StepCircuit, 1); }
        UiKit.PopAlpha();

        // ---- drag across the middle: turn the driver
        studio.Spin(new Rect(block.xMax + U(8), f.head + U(4), card.x - U(8) - block.xMax - U(8), ty - U(8) - f.head - U(4)));

        // ---- the tiles (the modes RACE does not start) and the red RACE
        float ea = UiKit.Enter(KeyHome, 3, 0.04f, 0.45f);
        UiKit.PushAlpha(ea);
        float lx = x0 + U(6);
        for (int i = 0; i < 3; i++)
        {
            int m = homeTiles[i];
            float w = UiKit.TileWidth(ModeNames[m], homeTileSub[i], th) * tk;
            if (UiKit.Tile(UiKit.Rise(new Rect(lx, ty, w, th), ea, 8f), ModeIcon(m), ModeNames[m], homeTileSub[i], ModeColour(m)))
            {
                mode = m; PlayerPrefs.SetInt("gameMode", mode);
                if (m == ModeChampionship) season.Open(); else GoPlay(StepCircuit, 1);
            }
            lx += w + gap;
        }
        if (UiKit.BlackButton(UiKit.Rise(race, ea, 8f), homeRace, 20f)) { if (mode == ModeChampionship) season.Open(); else GoPlay(StepSetup, 1); } // the career: straight to its hub
        UiKit.PopAlpha();

        // ---- the licence credits for the people, car and steering-wheel models (CC BY / MIT) and the map data: always on
        // Home, a small wrapped block above the tiles, kept clear of the stripes (which lean left towards the bottom)
        HomeCredits(x0 + U(2), block.yMax + U(6), ty - U(8), e0);
        return ch;
    }

    // the next race: a black card with its left edge slanted; true when tapped
    int nameFitKey; float nameFitSize = 24f, nameFitH;
    bool NextCard(Rect card)
    {
        bool hit = UiKit.Press(card, true, out float pn);
        UiKit.Slant(card, Color.Lerp(UiKit.Ink, UiKit.InkPressed, pn), UiKit.SkewPanel, true, false);
        float sk = UiKit.SlantW(card.height, UiKit.SkewPanel), px = card.x + sk + U(6), pw = card.xMax - U(14) - px;
        float y = card.y + U(14);
        // the kicker (yellow) and, in a championship, the round as a red tag on the right
        float rtw = homeRound != null ? UiKit.StampWidth(homeRound, 8.5f) : 0f;
        string kick = UiKit.Caps(homeNext);
        UiKit.Text(new Rect(px, y, pw - rtw - U(6), U(14)), kick, UiKit.Heavy, UiKit.Fit(kick, UiKit.Heavy, 8.3f, pw - rtw - U(6), 6f), UiKit.Yellow);
        if (homeRound != null) UiKit.Stamp(new Rect(card.xMax - U(14) - rtw, y - U(1), rtw, U(16)), homeRound, UiKit.Team, Color.white, 8.5f);
        y += U(22);
        // the circuit: white italic capitals, up to two lines
        int nk = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(homeName) ^ (Mathf.RoundToInt(pw) * 7919) ^ Screen.height;
        if (nk != nameFitKey)
        {
            nameFitKey = nk; nameFitSize = 24f;
            while (nameFitSize > 15f && UiKit.Height(homeName, UiKit.HeavyItalic, nameFitSize, pw + U(4)) > U(nameFitSize * 2.35f)) nameFitSize -= 1f;
            nameFitH = UiKit.Height(homeName, UiKit.HeavyItalic, nameFitSize, pw + U(4));
        }
        float ns = nameFitSize, nh = nameFitH;
        UiKit.Text(new Rect(px - U(1), y, pw + U(4), nh), homeName, UiKit.HeavyItalic, ns, Color.white, TextAnchor.UpperLeft, true);
        y += nh + U(6);
        // laps, pole, weather; the outline in yellow beside them (once built: MenuUI.Preview, after a moment on the page)
        float iw = pw * 0.56f;
        UiKit.Text(new Rect(px, y, iw + U(20), card.yMax - U(10) - y), homeInfo, UiKit.Body, 9.2f, new Color(0.85f, 0.85f, 0.85f, 1f), TextAnchor.UpperLeft);
        if (homeMap >= 0)
        {
            var pv = homeMap < previews.Length ? previews[homeMap] : null;
            if (pv == null && Event.current.type == EventType.Repaint && GUIUtility.hotControl == 0 && UiKit.Opened(KeyHome) > 0.6f) pv = Preview(homeMap, drawLoaded, drawLoadedFor);
            if (pv != null && pv.thumb != null && Event.current.type == EventType.Repaint)
            {
                var area = new Rect(card.xMax - U(12) - pw * 0.46f, y - U(10), pw * 0.46f, card.yMax - U(10) - (y - U(10)));
                var dr = FitAspect(area, pv.thumb.width / (float)pv.thumb.height);
                dr.x = area.xMax - dr.width;
                GUI.DrawTexture(dr, pv.thumb, ScaleMode.StretchToFill, true, 0f, UiKit.TintOf(UiKit.Yellow), 0f, 0f);
            }
        }
        return hit;
    }

    // the credits block: wrapped small grey text from (x, top) down to bottom, as wide as the stripes leave free
    int credKey; float credSize = 6f, credH;
    void HomeCredits(float x, float top, float bottom, float alpha)
    {
        float w = Mathf.Min(U(300), MenuStripes.ClearLeftOf(bottom) - U(14) - x);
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
