// MenuHome.cs — the Home page of the front end (MenuUI, Page.Start) in the "F · Soft dark" look (UiKit.cs), over the 3D
// studio (MenuStudio.cs: the driver standing in the middle on the plain page; drag across the middle to turn him) and the
// backdrop behind him (MenuStripes.cs: a dark grey floor ellipse under his feet, two thin livery lines right of him in
// the accent and mid grey, leaning 22°, passing behind the next-race card).
// Layout (the "F · Soft dark — Home" mockup (FHome.dc.html), 1200 x 540 px = 2400 x 1080 at 0.5x; 1 px = 0.72 units):
//  * masthead: "REAL/GRID GP" (the slash in the accent) and the dark nav pill (PLAY raised grey: Home is where play starts)
//  * left: the driver's number "01" in heavy italic with a thin accent bar, his name, LEVEL with a thin line
//    and the XP, the driver rating and the safety rating as quiet type (a grey caption, the grade in heavy italic, the
//    value) split by a hairline; the whole block opens the Driver page. (The licence credits moved to a splash before Home: MenuCredits.cs)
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
    // the Earth home (EarthHome.cs; Adi, Dec 25: the premium menu, design 1): the page, and its dock's four cells
    readonly EarthHome earth = new EarthHome();
    readonly CareerScreens career = new CareerScreens();   // the career's chapter page (CareerScreens.cs; Page.Career)
    static readonly int[] DockIcon = { UiKit.IconNext, UiKit.IconBolt, UiKit.IconFlag, UiKit.IconTrophy, UiKit.IconStopwatch };   // (Career: a drawn arrow. A fifth line icon would be one more 87 KB texture on Home)
    static readonly string[] DockTitle = { "Career", "Quick race", "Multiplayer", "Challenges", "School" }, DockSub = { "Chapters and rivals", "Any circuit", "Ranked and rooms", "New every day", "Learn every skill" };
    int homeMap = -1;
    // the first time Home opens in a launch its parts slide in one after another (Adi, Dec 8: slight, premium); after ~2 s
    // this is 1 and the old short fade applies again. No allocation: three floats.
    float homeT0 = -1f;
    float Intro(int n)
    {
        float age = Time.unscaledTime - homeT0;
        if (age > 2f) return UiKit.Enter(KeyHome, n);
        return UiKit.EaseOut((age - 0.06f * n - 0.05f) / 0.6f);
    }

    // the home page's strings: rebuilt when the mode, circuit, race length, weather, time, season or profile changes
    void HomeStrings(int map)
    {
        MenuProfile.Load();
        if (!homeSeasonTried) { homeSeasonTried = true; if (!Season.Active && Season.HasSave) Season.Load(); } // once: not a file check per frame
        var sd = Season.Data;
        int key = mode * 1000 + map + lapsIdx * 100000 + (sd != null ? (sd.round + 1) * 1000000 + sd.results.Count * 37 + sd.seasonNo * 7919 + 13 : 0)
                + cards[Mathf.Clamp(map, 0, cards.Length - 1)].length.Length * 3 + Weather.Choice * 7 + TimeOfDay.Index * 70001;
        if (key == homeKey && homeNext != null) return;
        homeKey = key;
        bool running = Season.Active && !Season.Over;

        homeNext = "Next  ·  " + (mode == ModeChampionship ? (running ? "Career  ·  round " + (sd.round + 1) : "Career") : ModeNames[mode]);
        homeRace = mode == ModeChampionship ? (Season.Active ? "Continue career" : "Start career") : mode == ModePractice ? "Practice" : "Race";
        string wx = Weather.ChoiceName + "  ·  " + TimeOfDay.Names[Mathf.Clamp(TimeOfDay.Index, 0, TimeOfDay.Names.Length - 1)];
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
            // (Dec 18) the Test track is out of the pickers but stays the light world the menus boot on: Home shows the
            // first open circuit instead, which the Play page also switches to
            if (Retired(map)) { if (mapOrder == null) BuildOrder(); map = mapOrder[0]; }
            var c = cards[Mathf.Clamp(map, 0, cards.Length - 1)];
            homeMap = map != playgroundIdx ? map : -1;
            homeName = c.upper;
            if (map == playgroundIdx) homeInfo = "Free driving\n0-100  ·  top speed\n" + wx;
            else if (mode == ModePractice) homeInfo = (c.length != "—" ? c.length + "  ·  " : "") + "solo laps\nGhost of your best lap\n" + wx;
            else homeInfo = lapsText[lapsIdx] + (c.length != "—" ? "  ·  " + c.length : "") + "\n" + (c.pole != "—" ? "Pole " + c.pole : "Pole —") + "\n" + wx;
        }

    }

    Choice DrawHome(ref int map)
    {
        // no page fill: the studio camera clears to the page colour, the backdrop and the driver stand in the middle
        var f = Masthead(UiKit.NavPlay);
        UpdateCleanup();   // (the old in-game updater is gone, Adi Dec 20: its last downloaded APK is deleted once)
        HomeStrings(map);
        // (the old Home's driver block, next-race card and tiles are gone: the Earth page, EarthHome.cs)
        // Quick race on the Earth: the chosen circuit's outline (made once, a moment after it comes into view)
        Texture2D thumb = null;
        if (earth.Picking && pinMap != null)
        {
            int pm = pinMap[earth.Picked];
            var pv = pm < previews.Length ? previews[pm] : null;
            if (pv == null && Event.current.type == EventType.Repaint && GUIUtility.hotControl == 0 && UiKit.Since(KeyPin) > 0.5f) pv = Preview(pm, drawLoaded, drawLoadedFor);
            if (pv != null) thumb = pv.thumb;
        }
        int tap = earth.Draw(f, homeNext, homeName, homeInfo, homeRace, DockIcon, DockTitle, DockSub, !CarModel.LowDetail, thumb);
        if (tap == EarthHome.TapPickView) UiKit.Mark(KeyPin);
        else if (tap == EarthHome.TapPick)
        {
            map = pinMap[earth.Picked]; mode = ModeQuick; PlayerPrefs.SetInt("gameMode", mode);
            earth.ClosePick();
            GoPlay(MapLocked(map) ? StepCircuit : StepSetup, 1);   // (a locked circuit: the Circuit step says how it opens)
        }
        if (tap == EarthHome.TapMain) GoPlay(StepMode, 1);   // (Adi, Dec 17: RACE opens the mode page first)
        else if (tap == EarthHome.TapNext) { if (mode == ModeChampionship) season.Open(); else GoPlay(StepCircuit, 1); }
        else if (tap == EarthHome.TapDock) { career.Open(false); career.BeginIntro(); GoPage(Page.Career); }
        else if (tap == EarthHome.TapDock + 1)
        {
            ReadMapLocks(); pinMap = null;   // (the locks as they are now: a tap, not per frame)
            if (Pins(map) >= 0) { earth.OpenPick(Pins(map)); UiKit.Mark(KeyPin); }
            else { mode = ModeQuick; PlayerPrefs.SetInt("gameMode", mode); GoPlay(StepCircuit, 1); }   // (no circuit has a place on the Earth: the old Circuit step)
        }
        else if (tap == EarthHome.TapDock + 2) MpMenu.OpenRanked();
        else if (tap == EarthHome.TapDock + 3) GoPage(Page.Challenges);
        else if (tap == EarthHome.TapDock + 4) GoPage(Page.Skills);
        return Choice.None;
    }

    internal void ShotCareer(int goal = -1) { career.Open(false); career.ShotGoal(goal); GoPage(Page.Career); }   // DebugShots menu=career
    // the career's chapter page (CareerScreens.cs): the way in on the Earth, then the chapter's own pictures
    Choice DrawCareer()
    {
        var f = Masthead(UiKit.NavPlay);
        float since = UiKit.Since(KeyNav);
        int m = Mathf.Max(0, Circuits.IndexOf(CareerMode.Chapters[career.Chapter].track));
        string name = cards[Mathf.Clamp(m, 0, cards.Length - 1)].upper;
        if (career.Intro)
        {   // the way in: the Earth turns to the circuit, the fall into cloud, the circuit from the air
            float cloud = Place(CareerMode.Chapters[career.Chapter].track, out float lon, out float lat) ? earth.Dive(f, career.IntroTime, lon, lat, !CarModel.LowDetail) : 1f;
            if (!career.DrawIntro(f, cloud, name)) { earth.EndDive(); UiKit.Mark(KeyNav); }
            return Choice.None;
        }
        // (no Earth behind this page: its pictures fill it, so the Earth's own pictures are given back while it is open and
        // the chapter's sheet takes their memory; Home loads them again as it does after a race)
        if (earth.Loaded && Event.current.type == EventType.Repaint) earth.Release();
        int tap = career.Draw(f, since, name);
        if (tap == CareerScreens.TapBack) GoHome();
        else if (tap == CareerScreens.TapStart) { if (CareerMode.Start(career.Chapter, career.Selected)) BeginLoading(false); }
        else if (tap == CareerScreens.TapRetry) { ReleaseStudio(); return Choice.RaceAgain; }   // (no loading page on a retry: the stage, which holds the race camera off, and the Earth go here)
        return Choice.None;
    }

    // the circuits that have a place on the Earth, in the pickers' order (built once). Returns the pin of `map` (0 when
    // it has none), or -1 when no circuit has a place.
    int[] pinMap;
    // where a circuit is on the Earth (longitude, latitude in degrees): its country, as MenuUI.Country (the track data
    // is in metres and carries no place). A circuit without a row has no point and stays in the Circuit step.
    static bool Place(string id, out float lon, out float lat)
    {
        (lon, lat) = id switch
        {
            "greenwood" => (5.9f, 50.4f), "parkside" => (9.3f, 45.6f), "airfield" => (-1.0f, 52.1f), "thunderhills" => (136.5f, 34.8f),
            "redhill" => (-97.6f, 30.1f), "goldvalley" => (19.2f, 47.6f), "redsun" => (2.3f, 41.6f), "alpinering" => (14.8f, 47.2f),
            "sanddunes" => (4.5f, 52.4f), _ => (0f, -999f),
        };
        return lat > -900f;
    }
    const int KeyPin = 0x45504E;
    int Pins(int map)
    {
        if (pinMap == null)
        {
            if (mapOrder == null) BuildOrder();
            int n = 0;
            for (int i = 0; i < mapOrder.Length; i++) { int m = mapOrder[i]; if (m < Circuits.All.Length && Place(Circuits.All[m].id, out _, out _)) n++; }
            pinMap = new int[n];
            earth.SetPins(n);
            int k = 0;
            for (int i = 0; i < mapOrder.Length; i++)
            {
                int m = mapOrder[i];
                if (m >= Circuits.All.Length || !Place(Circuits.All[m].id, out float lon, out float lat)) continue;
                var c = cards[Mathf.Clamp(m, 0, cards.Length - 1)];
                bool lk = MapLocked(m);
                string info = c.country + (c.length != "—" ? "  ·  " + c.length : "") + (lk ? "\nOpens as your level goes up" : c.pole != "—" ? "\nPole " + c.pole : "");
                earth.SetPin(k, c.upper, info, lon, lat, lk);
                pinMap[k++] = m;
            }
        }
        if (pinMap.Length == 0) return -1;
        int at = System.Array.IndexOf(pinMap, map);
        return at < 0 ? 0 : at;
    }

    // the Earth's pictures and material, given back (MenuUI.ReleaseStudio: before a session loads)
    void ReleaseEarth() { earth.Release(); career.Release(); }
    // the phone's back button on Home: the Quick race globe closes (the Earth home is under it)
    void BackHome() { if (earth.Picking) earth.ClosePick(); }
}
