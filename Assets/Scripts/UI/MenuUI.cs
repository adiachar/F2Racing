// MenuUI.cs — the front end, drawn with IMGUI in the "F · Soft dark" look (UiKit.cs) from GameManager.OnGUI. Every menu
// page has the same frame: the masthead ("REAL/GRID GP", the nav PLAY / DRIVER / SETTINGS as a dark pill with the
// page's item a raised grey pill), the content, and the action row at the bottom (Back as a text link on the left, secondary
// actions as raised grey slanted blocks, the one accent-coloured slanted primary button with its arrow on the right). The
// accent (UiKit.Team) is the brand red, or the player's team colour (SyncAccent).
//  * Home (Page.Start, MenuHome.cs): the driver's number in heavy italic with a thin accent bar, name, level, the
//    DR / SR as quiet type; the 3D driver in the middle (MenuStudio.cs) on a grey floor ellipse with two thin livery
//    lines right of him (MenuStripes.cs); the next race as a dark grey slanted card on the right; the other modes as grey
//    tiles and RACE (the last mode and circuit, straight to Setup); the licence credits as a small block above the tiles.
//  * Play (MenuPlay.cs): 1 Mode · 2 Circuit · 3 Setup as slanted step tabs, one screen each, Back as a link (and
//    Android back / Escape), the accent button bottom-right. Championship skips the circuit (its calendar decides) and
//    opens the season hub (SeasonUI.cs).
//  * Driver (MenuDriver.cs): the driver profile (name, number, country, level, ratings, stats).
//  * Loading: the mode tag, the circuit name centred, an off-white segment running along a dark track and a tip; drawn for
//    one frame before the (slow) build. The menu's 3D is released before it and the unused assets are purged on it (once).
//  * Results: your position as the giant italic number with the accent bar, points / championship tags, the race data,
//    the timing table (the fastest lap tagged FL, time penalties "+5s" in a small bad tint) and beside it the driver's
//    progress (MenuProgress.cs: +XP, the XP line filling, level up, the ratings and why).
//    "Watch race" (the whole race, any camera; its download button saves a video) / "Menu" (Home) / "Race again".
// A plain C# class: GameManager owns the game settings and hands them in by ref; this class draws, keeps the page
// that is up and the race-length setting. The game is paused while any page is showing (GameManager checks Showing).
// Layout units: 390 units = screen height (UiKit.U). Touch targets are 44+ units; layouts keep to Screen.safeArea
// and fit 16:9 to 21:9. Strings shown every frame are built once (on a change), not per frame.
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public sealed partial class MenuUI
{
    // Start = the Home page. Play = the Mode / Circuit / Setup flow (step).
    public enum Page { None, Credits, Welcome, Customize, Multi, Start, Loading, Results, Season, QualiResult, Play, Driver, Helmet, Challenges, Card, Downloads, Guide, Skills, Badges, Profile, Career }
    // Livery: Setup changed Livery.PlayerIndex (GameManager puts it on the car)
    public enum Choice { None, RaceAgain, Replay, Settings, StartRace, Livery }

    // game mode (saved as "gameMode"): a quick race, a race weekend (qualifying + race), or the championship (SeasonUI.cs)
    // ModePractice: solo laps, lap records and the best lap's ghost (GameManagerPractice.cs); 3 so old saves keep their mode
    public const int ModeQuick = 0, ModeWeekend = 1, ModeChampionship = 2, ModePractice = 3;
    public static readonly string[] ModeNames = { "Quick race", "Race weekend", "Championship", "Practice" };
    public int mode;
    public static readonly int[] QualiMinutes = { 5, 8, 12, 18 }; // qualifying length, game minutes (saved as "qualiLen")
    public int qualiIdx = 1;
    public bool quali;                                     // the session the loading page is starting is qualifying
    public readonly SeasonUI season;
    public string resultNote;                              // GameManager: grid -> finish, fastest lap, points (results page)
    public bool seasonNext;                                // results of a championship round: "Next round" instead of "Race again"

    public Page page = Page.Start;
    public bool Showing => page != Page.None;
    public bool practice;                                  // the session the loading page is starting
    public static readonly int[] LapCounts = { 1, 3, 5, 10 };
    public int lapsIdx;                                    // race length, saved as "laps"
    // where the player starts a race: 0 Back, 1 Random, 2 Pole, 3.. = P2, P3, ... (saved as "gridPos")
    public static readonly string[] GridNames = { "Back", "Random", "Pole", "P2", "P3", "P4", "P5", "P6", "P7", "P8", "P9", "P10", "P11", "P12", "P13", "P14", "P15", "P16" };
    public int gridIdx;
    public void SetGrid(int v) { gridIdx = Mathf.Clamp(v, 0, GridNames.Length - 1); PlayerPrefs.SetInt("gridPos", gridIdx); }
    public bool canReplay;                                 // GameManager: the race's recording is there to watch (GameManagerReplay.cs)

    // one car in the results; GameManager fills these when the player takes the flag
    // penalty: time penalties (s), already taken off progress (GameManagerProgress.cs); shown as "+5s"
    // dr / grid: the car's driver rating points and grid slot (GameManager.PgRateRows; DriverRating.cs), 0 = not rated
    public struct Row { public string name; public Color colour; public bool player, dnf; public double progress, best, penalty; public int dr, grid; } // dnf: retired (RaceRetire.cs)

    readonly string[] mapNames; readonly int playgroundIdx; readonly int[] rivalCounts; readonly string[] diffNames;
    readonly MapPreview[] previews; readonly double[] lengths;   // per circuit, built when first needed
    int loadShownFrame = -1, loadTickFrame = -1, loadBarFrame = -1; float loadT = -1f, loadBar;
    const float LoadOutAt = 0.3f;   // the page settles, then the circuit is built under it a piece a frame while the logo laps on (Adi, Dec 19: "the animation should continue till the race is ready"; it played two laps first while the build froze it). SessionFade lifts it in the race

    // ---- per-circuit text, built once
    sealed class CardInfo { public string upper, name, number, country, eyebrow, corners, pole, length = "—"; }
    readonly CardInfo[] cards;
    // option value strings (no string building per frame)
    readonly string[] rivText, lapsText, qualiText;
    static readonly string[] Ord = MakeOrd(40);
    static string[] MakeOrd(int n) { var a = new string[n + 1]; for (int i = 0; i <= n; i++) a[i] = i.ToString(); return a; }
    static readonly string[] ModeHint = { "Straight to the grid", "Practice  ·  qualifying  ·  race", null, "Solo  ·  lap records  ·  ghost" };

    static readonly string[] Tips =
    {
        "Brake in a straight line, then ease off the pedal as you turn in.",
        "Purple is the fastest time of the session; green is your personal best.",
        "Soft tyres grip the most but wear the fastest.",
        "On a damp track a drying line forms: stay on it for grip.",
        "In a race weekend, qualifying sets your place on the grid.",
        "Settings  ·  Assists: traction control, ABS, steering and braking help, racing line.",
        "Drag a thumb or tilt the phone to steer: change it in Settings  ·  Controls.",
    };
    int tipIdx;

    // results
    Row[] results; string[] gaps, bests, pens; int fastestRow = -1; int resLaps, resPos, resStops; double resTime, resPenalty; bool resDnf;
    string resHead, resPosStr, resOfStr, resTimeStr, resBestStr, resStopsStr, resPenStr, resRoadStr; bool resPlayerFastest;
    string noteParsed; string noteLine, notePts, noteChamp;   // resultNote split for display

    public MenuUI(string[] mapNames, int playgroundIdx, int[] rivalCounts, string[] diffNames)
    {
        this.mapNames = mapNames; this.playgroundIdx = playgroundIdx; this.rivalCounts = rivalCounts; this.diffNames = diffNames;
        previews = new MapPreview[mapNames.Length]; lengths = new double[mapNames.Length];
        lapsIdx = Mathf.Clamp(PlayerPrefs.GetInt("laps", 1), 0, LapCounts.Length - 1);
        gridIdx = Mathf.Clamp(PlayerPrefs.GetInt("gridPos", 0), 0, GridNames.Length - 1);
        mode = Mathf.Clamp(PlayerPrefs.GetInt("gameMode", 0), 0, ModeNames.Length - 1);
        qualiIdx = Mathf.Clamp(PlayerPrefs.GetInt("qualiLen", 1), 0, QualiMinutes.Length - 1);
        season = new SeasonUI(this);

        rivText = new string[rivalCounts.Length];
        for (int i = 0; i < rivalCounts.Length; i++) rivText[i] = rivalCounts[i] == 0 ? "None" : rivalCounts[i] + " cars";
        lapsText = new string[LapCounts.Length];
        for (int i = 0; i < LapCounts.Length; i++) lapsText[i] = LapCounts[i] + (LapCounts[i] == 1 ? " lap" : " laps");
        qualiText = new string[QualiMinutes.Length];
        for (int i = 0; i < QualiMinutes.Length; i++) qualiText[i] = QualiMinutes[i] + " min";
        ModeHint[2] = Season.Rounds + " rounds  ·  full grid  ·  points";

        cards = new CardInfo[mapNames.Length]; BuildOrder();
        string total = realCount.ToString("00");
        for (int i = 0; i < mapNames.Length; i++)
        {
            var c = new CardInfo { name = mapNames[i], upper = mapNames[i].ToUpperInvariant(), number = (System.Array.IndexOf(mapOrder, i) + 1).ToString("00") }; // (its place in the menu's cycle, not in Circuits.All)
            if (i == playgroundIdx || i >= Circuits.All.Length)
            {
                c.country = "Open test area"; c.eyebrow = "Free driving"; c.corners = "—"; c.pole = "—"; c.length = "Open";
            }
            else
            {
                var def = Circuits.All[i];
                c.country = Country(def.id);
                string type = def.style == CircuitStyle.Street ? "Street circuit" : def.style == CircuitStyle.Test ? "Test track" : "Permanent circuit";
                c.eyebrow = type + "  ·  " + c.number + " / " + total;
                int t = Turns(def.id); c.corners = t > 0 ? t.ToString() : "—";
                c.pole = def.realPole > 0 ? Fmt(def.realPole) : "—";
            }
            cards[i] = c;
        }
    }

    // facts the track data does not carry (official figures)
    static string Country(string id) => id switch
    {
        "marina" => "Riviera", "greenwood" => "Belgium", "parkside" => "Italy", "airfield" => "Great Britain", "thunderhills" => "Japan",
        "redhill" => "United States", "goldvalley" => "Hungary", "redsun" => "Spain", "alpinering" => "Austria", "sanddunes" => "Netherlands",
        _ => "Test circuit",
    };
    static int Turns(string id) => id switch
    {
        "marina" => 19, "greenwood" => 19, "parkside" => 11, "airfield" => 15, "thunderhills" => 17, "redhill" => 18, "goldvalley" => 15,
        "redsun" => 13, "alpinering" => 11, "sanddunes" => 17, _ => 0,
    };

    // true once the "Loading…" frame has been on screen: GameManager.Update then builds the circuit
    public bool LoadDue => page == Page.Loading && !shotHoldLoad && loadShownFrame >= 0 && Time.frameCount > loadShownFrame + 1 && loadT >= LoadOutAt;   // (Adi, Dec 17: the logo's lap plays twice before the build, which blocks the frames after it)

    // a race video's Resume (GameManagerVideo.cs): its circuit loads behind this page; GameManager ends it
    int videoLoad = -1;
    public void BeginVideoLoading(int map) { BeginLoading(false); videoLoad = map; }
    public void EndVideoLoading() { videoLoad = -1; }
    public void BeginLoading(bool practiceSession, bool qualifying = false)
    {
        videoLoad = -1;
        practice = practiceSession; quali = qualifying; loadShownFrame = -1; page = Page.Loading; loadT = -1f; GameManager.LoadFrac = 0f; loadBar = 0f;
        tipIdx = (tipIdx + 1 + (int)(Time.realtimeSinceStartup * 7f)) % Tips.Length;
        GUIUtility.keyboardControl = 0;
        ReleaseStudio(); purged = false; // the menu's 3D goes before the circuit is built; the loading page purges once
    }

    // the menu's 3D (MenuStudio.cs) destroyed now; also called by GameManager.StartSession
    public void ReleaseStudio() { if (studio.Alive) { studio.Release(); releaseFrame = Time.frameCount; } GameLogo.Release(); ReleaseEarth(); }   // (and the logo's big textures: the loading page loads them again)

    public void ShowResults(Row[] rows, string circuit, int laps, double raceTime, double refLap, int pitStops = 0, double penalty = 0)
    {
        var list = new List<Row>(rows);
        list.Sort((a, b) => b.progress.CompareTo(a.progress));
        results = list.ToArray(); gaps = new string[results.Length]; bests = new string[results.Length]; pens = new string[results.Length]; resultNote = null; seasonNext = false;
        fastestRow = -1; for (int i = 0; i < results.Length; i++) if (results[i].best > 0 && !double.IsNaN(results[i].best) && (fastestRow < 0 || results[i].best < results[fastestRow].best)) fastestRow = i;
        resLaps = laps; resTime = raceTime; resPos = 1; resPlayerFastest = false; resStops = pitStops; resPenalty = penalty; resDnf = false;
        double lead = results.Length > 0 ? results[0].progress : 0, myBest = double.NaN;
        for (int i = 0; i < results.Length; i++)
        {
            if (results[i].player) { resPos = i + 1; myBest = results[i].best; resPlayerFastest = i == fastestRow; resDnf = results[i].dnf; }
            double behind = lead - results[i].progress;
            int lapsDown = (int)System.Math.Floor(behind);
            gaps[i] = results[i].dnf ? "DNF" : i == 0 ? "Winner" : lapsDown >= 1 ? $"+{lapsDown} lap{(lapsDown > 1 ? "s" : "")}" : $"+{behind * refLap:0.0}s";
            bests[i] = Fmt(results[i].best);
            pens[i] = results[i].penalty > 0 ? $"+{results[i].penalty:0}s" : null;
        }
        resHead = $"Race result  ·  {circuit}  ·  {laps} lap{(laps > 1 ? "s" : "")}";
        resPosStr = resDnf ? "DNF" : "P" + resPos; resOfStr = results.Length > 1 ? "of " + results.Length : "time trial";
        // where he crossed the line (time penalties are added after the flag, as in F1): say so when they moved him
        // (Adi, Dec 12: "I finished P4 and it shows P2")
        resRoadStr = null;
        if (!resDnf && results.Length > 1 && refLap > 0)
        {
            int me = -1; for (int i = 0; i < results.Length; i++) if (results[i].player) { me = i; break; }
            if (me >= 0)
            {
                double mine = results[me].progress + results[me].penalty / refLap; int road = 1;
                for (int i = 0; i < results.Length; i++) if (i != me && !results[i].dnf && results[i].progress + results[i].penalty / refLap > mine) road++;
                if (road != resPos)
                    resRoadStr = "Crossed the line P" + road + "  ·  " + (road > resPos ? "up " + (road - resPos) : "down " + (resPos - road)) + " after time penalties (+s in the list)";
            }
        }
        resTimeStr = Fmt(resTime); resBestStr = Fmt(myBest);
        resStopsStr = resStops > 0 ? resStops.ToString() : null;
        resPenStr = resPenalty > 0 ? $"+{resPenalty:0} s" : null;
        noteParsed = null; noteLine = notePts = noteChamp = null;
        MenuProfile.RecordRace(resPos, results.Length, resPlayerFastest, results, laps); // career stats, XP, safety and driver rating (MenuDriver.cs)
        page = Page.Results; reveal = false; // (the post-race sequence, PostRace.cs, hides this page and reopens it with the progress reveal: OpenResults)
    }

    // a career task ended (CareerSession.cs; what it won: CareerMode.LastResult). Home until the career's own page is in
    public void OpenCareerResult() { career.Open(true); GoPage(Page.Career); }   // (the chapter page shows what it won: CareerScreens.cs)

    // ------------------------------------------------------------------ drawing
    internal static float S(float v) => v * Screen.height / 390f;
    static float U(float v) => UiKit.U(v);
    internal static void Fill(Rect r, Color c) => UiKit.Rect(r, c);

    // ---- the menu's 3D studio, navigation, Android back
    public CarModel playerCar;                             // GameManager sets it (kept for its hook; the studio shows no car)
    readonly MenuStudio studio = new MenuStudio();
    readonly MenuStripes stripes = new MenuStripes(); // Home's livery stripes behind the driver
    Track drawLoaded; int drawLoadedFor = -1;          // the circuit GameManager has built (Home's next-race outline)
    int releaseFrame = -1, drawFrame = -10; bool purged = true, escDue, restyleDue;
    int navDir = 1; const int KeyNav = 0x5A20;

    static bool StudioPage(Page p) => p == Page.Start || p == Page.Play || p == Page.Multi || p == Page.Customize || p == Page.Driver || p == Page.Helmet || p == Page.Season || p == Page.Challenges || p == Page.Card || p == Page.Downloads || p == Page.Profile || p == Page.Career;
    public static bool ShowsStudio(Page p) => StudioPage(p); // (a video saves in the background on these: the race camera is off under them, GameManagerVideo.cs)
    public bool StudioAlive => studio.Alive;
    // the pages the stage (and with it "no circuit drawn behind the menu") is kept under: those that show it, and the
    // paper pages of the launch (the splash, the no-server name page), so that from the game's first frame to Home no
    // frame draws the circuit and none can show it between two pages
    static bool StageKept(Page p) => StudioPage(p) || p == Page.Credits || p == Page.Welcome || p == Page.Guide || p == Page.Skills || p == Page.Badges;   // (the guide: the stage hidden, no circuit drawn under it)
    int stageBorn = -1;

    // A multiplayer screen (sign in, racing name, rooms) covers the menus, and on a frame where it changes its page it
    // may draw nothing: what is under it shows. So under it never the circuit (Adi, Dec 11: "the car on the racetrack"
    // flashed between the sign-in pages): the stage stays, hidden (its camera only clears to the paper, and the
    // circuit's camera is off with it: no 3D is drawn under these screens); where there is no stage, the paper.
    void UnderScreens()
    {
        if (Event.current.type != EventType.Repaint) return;
        bool paper = true;
        if (StageKept(page))
        {
            paper = !studio.Alive;   // (made now: this frame's cameras have drawn already)
            if (paper) studio.Create(PlayerLivery());
            studio.Tick(MenuStudio.ShotHidden, false);
            stripes.Sync(studio.Cam, false);
        }
        if (paper) UiKit.PaperPage();
    }
    // the livery the driver's suit shows: the team's in a championship, else the player's own
    Livery PlayerLivery()
    {
        if (mode == ModeChampionship && Season.Active && !Season.Over) PlayerSuit.SetTeam(Season.Data.team); // (the career hub: his team's)
        return PlayerSuit.Current;                                                                           // (else the last he joined / picked: it stays)
    }

    public void GoHome() { page = Page.Start; navDir = -1; GUIUtility.keyboardControl = 0; UiKit.Mark(KeyNav); }

    // ---- the masthead nav (PLAY / DRIVER / SETTINGS; the wordmark = Home)
    Choice navChoice;
    // the page frame and masthead of a menu page; a tap on the nav acts at once (Settings is handed to GameManager)
    internal UiKit.Frame Masthead(int active, float footH = 82f)
    {
        var f = UiKit.PaperFrame(footH);
        Nav(UiKit.Masthead(f, active));
        return f;
    }
    void Nav(int hit)
    {
        switch (hit)
        {
            case UiKit.NavHome: if (page != Page.Start) GoHome(); break;
            case UiKit.NavPlay: if (page != Page.Play || step != StepMode) GoPlay(StepMode, page == Page.Play ? -1 : 1); break;
            case UiKit.NavChallenges: if (page != Page.Challenges) GoPage(Page.Challenges); break;
            case UiKit.NavDriver: if (page != Page.Driver) GoPage(Page.Driver); break;
            case UiKit.NavSettings: navChoice = Choice.Settings; break;
            case UiKit.NavDownloads: if (page != Page.Downloads) GoPage(Page.Downloads); break;
        }
    }
    public void GoPlay(int toStep, int dir)
    {
        if (toStep == StepMode && (page != Page.Play || step != StepMode)) ModeStatus();
        if (page != Page.Play) ReadMapLocks(); // (Dec 18) the map locks for this visit
        page = Page.Play; step = toStep; navDir = dir; UiKit.Mark(KeyNav);
    }
    void GoPage(Page p) { page = p; navDir = 1; GUIUtility.keyboardControl = 0; UiKit.Mark(KeyNav); }

    // Android back / Escape: one page or step back
    void Back()
    {
        if (CountryPicker.Open) { CountryPicker.Close(); return; }   // the country list first
        switch (page)
        {
            case Page.Play:
                if (step == StepTeam) GoPlay(StepSetup, -1);
                else if (step == StepSetup) GoPlay(mode == ModeChampionship ? StepMode : StepCircuit, -1);
                else if (step == StepCircuit) GoPlay(StepMode, -1);
                else GoHome();
                break;
            case Page.Card: if (cardFromDriver) GoPage(Page.Driver); else GoHome(); break;
            case Page.Start: BackHome(); break;   // (Home: only the Quick race globe has somewhere to go back from)
            case Page.Results: if (CareerMode.Now != null) OpenCareerResult(); else GoHome(); break;
            case Page.Driver: case Page.Challenges: case Page.Downloads: case Page.Skills: case Page.Career: GoHome(); break;
            case Page.Multi: GoPlay(StepMode, -1); break;
            case Page.Customize: if (revisitKit) { PlayerPrefs.Save(); revisitKit = false; GoPage(Page.Driver); } break;
            case Page.Helmet: case Page.Badges: case Page.Profile: GoPage(Page.Driver); break;
            case Page.Guide: GoPlay(StepCircuit, -1); break;
            case Page.Season: season.Back(); break; // story cards, contract, full tables, then Home (SeasonUI.cs)
        }
    }

    // content of a page or step slides in from the side it was entered from (header and backdrop stay)
    Matrix4x4 navMatrix;
    void BeginNav()
    {
        float t = UiKit.EaseOut(UiKit.Since(KeyNav) / 0.3f);
        navMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.Translate(new Vector3(U(36) * navDir * (1f - t), 0f, 0f)) * navMatrix;
        UiKit.PushAlpha(0.15f + 0.85f * t);
    }
    void EndNav() { UiKit.PopAlpha(); GUI.matrix = navMatrix; }

    // Draws the page that is up. loaded / loadedFor: the circuit GameManager has built now (its preview needs no rebuild).
    // The front end's colours are exact (UiKit.Exact) only while it draws.
    public Choice Draw(ref int map, ref int cls, ref int riv, ref int diff, Track loaded, int loadedFor)
    {
        UiKit.Exact = true;
        try { return DrawPage(ref map, ref cls, ref riv, ref diff, loaded, loadedFor); }
        finally { UiKit.Exact = false; }
    }
    Choice DrawPage(ref int map, ref int cls, ref int riv, ref int diff, Track loaded, int loadedFor)
    {
        if (MpScreens.Open) { drawFrame = Time.frameCount; racerDue = true; UnderScreens(); return Choice.None; } // a multiplayer screen is drawn over the menus (MpUiHost)
        WatchMpIntro();   // the first-launch sign-in closed by its Back: on as "play offline" (MenuWelcome.cs)
        SyncAccount();    // signed in: the racing name is the driver's name (MenuDriver.cs)
        SyncAccent();
        var ev = Event.current;
        int f = Time.frameCount;
        if (f != drawFrame)
        {
            // the back key, once a frame; not on the frame the settings screen (drawn instead of this) closed with it
            escDue = Input.GetKeyDown(KeyCode.Escape) && f - drawFrame <= 1;
            drawFrame = f;
        }
        // the studio lives while a menu page that can show it is up
        if (StageKept(page)) { if (!studio.Alive) { studio.Create(PlayerLivery()); stageBorn = f; } }
        else ReleaseStudio();
        if (ev.type == EventType.Repaint && studio.Alive)
        {
            if (restyleDue) { restyleDue = false; studio.Restyle(PlayerLivery()); }
            // (the launch splash: Home's stage is drawn under it, so Home is whole on its first frame)
            bool home = page == Page.Start || page == Page.Credits;
            int shot = home ? MenuStudio.ShotHidden : page == Page.Customize ? MenuStudio.ShotCustom : page == Page.Driver ? MenuStudio.ShotDriver : page == Page.Helmet ? MenuStudio.ShotHelmet : MenuStudio.ShotHidden;
            studio.Tick(shot, page == Page.Start);
            stripes.Sync(studio.Cam, false);   // (Home is the Earth page now: no driver, floor or livery lines on it)
            // the stage made on this frame: the frame's cameras had drawn the circuit before it, and a page that shows
            // the stage would show the car on the track for that frame (Adi, Dec 11). The paper under it, this once.
            if (stageBorn == f) UiKit.PaperPage();
        }
        drawLoaded = loaded; drawLoadedFor = loadedFor;
        if (escDue) { escDue = false; Back(); }
        // a nav item tapped on the settings page (drawn instead of this one): take it now
        navChoice = Choice.None;
        if (UiKit.NavRequest != UiKit.NavNone) { int nr = UiKit.NavRequest; UiKit.NavRequest = UiKit.NavNone; if (StudioPage(page)) Nav(nr); }

        if (page == Page.Start && !creditsDone) { creditsDone = true; page = Page.Credits; creditsT0 = Time.unscaledTime; } // once per launch: the credits splash before Home
        var ch = Choice.None;
        if (page != Page.Guide) GuideVoiceIdle();   // (the guide's narrator stops and lets its pack go)
        switch (page)
        {
            case Page.Credits: DrawCredits(); break;
            case Page.Welcome: DrawWelcome(); break;
            case Page.Multi: DrawMulti(); break;
            case Page.Customize: DrawCustomize(); break;
            case Page.Start: ch = DrawHome(ref map); break;
            case Page.Play: ch = DrawPlay(ref map, ref cls, ref riv, ref diff, loaded, loadedFor); break;
            case Page.Driver: DrawDriverPage(); break;
            case Page.Profile: DrawProfilePage(); break;
            case Page.Career: ch = DrawCareer(); break;
            case Page.Challenges: DrawChallengesPage(); break;
            case Page.Downloads: DrawDownloadsPage(); break;
            case Page.Card: DrawCardPage(); break;
            case Page.Guide: DrawGuidePage(); break;
            case Page.Skills: DrawSkillsPage(); break;
            case Page.Helmet: DrawHelmetPage(); break;
            case Page.Badges: DrawBadgesPage(); break;
            case Page.Loading: DrawLoading(map); break;
            case Page.Results: ch = DrawResults(); break;
            case Page.Season: ch = season.DrawHub(ref map); break;
            case Page.QualiResult: ch = season.DrawQuali(); break;
        }
        return ch != Choice.None ? ch : navChoice;
    }

    // ================================================================== track map (the Circuit step)
    int lastMap = -1, mapDir = 1, mapStepDir; const int KeyMap = 0x5A17;

    // the neighbours of the circuit on screen (map - 1, map + 1) built ahead, one every few frames when the page is idle
    // (each is a circuit build, ~10-50 ms), so pressing < or > shows its map at once
    int prefetchFrame;
    void PrefetchNeighbours(int map, Track loaded, int loadedFor)
    {
        if (Event.current.type != EventType.Repaint || GUIUtility.hotControl != 0 || UiKit.Opened(KeyCircuit) < 0.8f || Time.frameCount - prefetchFrame < 15) return;
        int n = mapNames.Length;
        for (int d = -1; d <= 1; d += 2)
        {
            int k = ((map + d) % n + n) % n;
            if (k < previews.Length && k < Circuits.All.Length && k != playgroundIdx && previews[k] == null) { Preview(k, loaded, loadedFor); prefetchFrame = Time.frameCount; return; }
        }
    }

    void DrawTestArea(Rect r)
    {
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        for (int i = 1; i < 6; i++) UiKit.VHair(r.x + r.width * i / 6f, r.y + U(10), r.yMax - U(10), UiKit.Paper);
        for (int i = 1; i < 4; i++) UiKit.Hair(r.x + U(30), r.xMax - U(30), r.y + r.height * i / 4f, UiKit.Paper);
        UiKit.Text(new Rect(r.x, r.center.y - U(14), r.width, U(28)), "FREE DRIVING", UiKit.HeavyItalic, 22f, UiKit.Fg, TextAnchor.MiddleCenter);
        UiKit.Text(new Rect(r.x, r.center.y + U(12), r.width, U(18)), "0-100 and top speed", UiKit.Body, 11f, UiKit.InkSub, TextAnchor.MiddleCenter);
    }

    // ------------------------------------------------------------------ track map
    // The outline is rendered once per circuit into a texture with mipmaps: a crisp anti-aliased ink line (#111111,
    // coverage in alpha) on nothing, north up, so it sits on the paper page. The red start mark, the direction arrow and
    // the sector splits are drawn on top with IMGUI so they stay sharp at any size.
    sealed class MapPreview { public Texture2D tex, thumb; public Vector2 start, s1, s2, dir; public float aspect; }
    static float[] bufLine;

    MapPreview Preview(int map, Track loaded, int loadedFor)
    {
        if (map < 0 || map >= Circuits.All.Length || map == playgroundIdx) return null;
        if (previews[map] != null) return previews[map];
        var t = loaded != null && loadedFor == map ? loaded : Circuits.All[map].Build();
        lengths[map] = t.length; cards[map].length = (t.length / 1000.0).ToString("0.000") + " km";
        int W = Screen.height >= 1000 ? 512 : 384, H = W * 5 / 8, n = W * H;
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var q in t.pts) { minX = System.Math.Min(minX, q.x); maxX = System.Math.Max(maxX, q.x); minY = System.Math.Min(minY, q.y); maxY = System.Math.Max(maxY, q.y); }
        float margin = W * 0.07f;
        float k = Mathf.Min((W - 2 * margin) / Mathf.Max(1f, (float)(maxX - minX)), (H - 2 * margin) / Mathf.Max(1f, (float)(maxY - minY)));
        float ox = W * 0.5f - (float)(minX + maxX) * 0.5f * k, oy = H * 0.5f - (float)(minY + maxY) * 0.5f * k;
        float PxX(double x) => ox + (float)x * k;
        float PxY(double y) => oy + (float)y * k;   // texture rows go up: north up

        if (bufLine == null || bufLine.Length < n) bufLine = new float[n];
        else System.Array.Clear(bufLine, 0, n);
        float lineR = W / 230f;
        void Stamp(float fx, float fy)
        {
            int r = Mathf.CeilToInt(lineR) + 2, cx = Mathf.RoundToInt(fx), cy = Mathf.RoundToInt(fy);
            for (int dy = -r; dy <= r; dy++)
            {
                int iy = cy + dy; if (iy < 0 || iy >= H) continue;
                for (int dx = -r; dx <= r; dx++)
                {
                    int ix = cx + dx; if (ix < 0 || ix >= W) continue;
                    float ddx = ix - fx, ddy = iy - fy, d = Mathf.Sqrt(ddx * ddx + ddy * ddy);
                    int i = iy * W + ix;
                    float ln = Mathf.Clamp01(lineR + 0.5f - d); if (ln > bufLine[i]) bufLine[i] = ln;
                }
            }
        }
        for (int i = 0; i < t.N; i++)
        {
            // fill in between points so the line has no gaps at any texture size
            var a = t.pts[i]; var b = t.pts[(i + 1) % t.N];
            float ax = PxX(a.x), ay = PxY(a.y), bx = PxX(b.x), by = PxY(b.y);
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(bx - ax), Mathf.Abs(by - ay))));
            for (int s = 0; s < steps; s++) Stamp(ax + (bx - ax) * s / steps, ay + (by - ay) * s / steps);
        }
        var tex = LineTex(W, H, n); // white, coverage in alpha (tinted when drawn: ink on the Circuit step)

        // the thumbnail for Home's next-race card: the same outline, small and bold (drawn in yellow on ink)
        {
            int tw = 200, th = 125, tn = tw * th; float tm = tw * 0.07f;
            float tk = Mathf.Min((tw - 2 * tm) / Mathf.Max(1f, (float)(maxX - minX)), (th - 2 * tm) / Mathf.Max(1f, (float)(maxY - minY)));
            float tox = tw * 0.5f - (float)(minX + maxX) * 0.5f * tk, toy = th * 0.5f - (float)(minY + maxY) * 0.5f * tk;
            System.Array.Clear(bufLine, 0, Mathf.Min(bufLine.Length, tn));
            int W0 = W, H0 = H; float lr0 = lineR, ox0 = ox, oy0 = oy, k0 = k;
            W = tw; H = th; lineR = tw / 70f; ox = tox; oy = toy; k = tk;
            for (int i = 0; i < t.N; i++)
            {
                var a = t.pts[i]; var b = t.pts[(i + 1) % t.N];
                float ax = PxX(a.x), ay = PxY(a.y), bx = PxX(b.x), by = PxY(b.y);
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(bx - ax), Mathf.Abs(by - ay))));
                for (int s = 0; s < steps; s++) Stamp(ax + (bx - ax) * s / steps, ay + (by - ay) * s / steps);
            }
            var thumb = LineTex(tw, th, tn);
            W = W0; H = H0; lineR = lr0; ox = ox0; oy = oy0; k = k0;
            thumbTmp = thumb;
        }

        Vector2 Uv(TrackPoint p) => new Vector2(PxX(p.x) / W, 1f - PxY(p.y) / H);
        SectorMap.Ends(Circuits.All[map], out double f1, out double f2);
        var pvw = new MapPreview { tex = tex, thumb = thumbTmp, aspect = W / (float)H, start = Uv(t.pts[0]) }; thumbTmp = null;
        pvw.s1 = Uv(t.pts[Mathf.Clamp((int)(f1 * t.N), 0, t.N - 1)]);
        pvw.s2 = Uv(t.pts[Mathf.Clamp((int)(f2 * t.N), 0, t.N - 1)]);
        var ahead = t.pts[Mathf.Min(t.N - 1, 6)];
        var d0 = new Vector2(PxX(ahead.x) - PxX(t.pts[0].x), -(PxY(ahead.y) - PxY(t.pts[0].y)));
        pvw.dir = d0.sqrMagnitude > 1e-6f ? d0.normalized : Vector2.right;
        previews[map] = pvw;
        return pvw;
    }

    Texture2D thumbTmp;
    static Texture2D LineTex(int W, int H, int n)
    {
        var px = new Color32[n];
        for (int i = 0; i < n; i++) px[i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(bufLine[i]) * 255f));
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        tex.SetPixels32(px); tex.Apply(true, true);
        return tex;
    }

    static Rect FitAspect(Rect area, float aspect)
    {
        float w = area.width, h = w / aspect;
        if (h > area.height) { h = area.height; w = h * aspect; }
        return new Rect(area.center.x - w * 0.5f, area.center.y - h * 0.5f, w, h);
    }

    static void DrawMap(Rect area, MapPreview pv, bool overlays)
    {
        var dr = FitAspect(area, pv.aspect);
        if (Event.current.type == EventType.Repaint) GUI.DrawTexture(dr, pv.tex, ScaleMode.StretchToFill, true, 0f, UiKit.TintOf(UiKit.Fg), 0f, 0f);
        if (!overlays) return;
        Vector2 P(Vector2 uv) => new Vector2(dr.x + uv.x * dr.width, dr.y + uv.y * dr.height);
        // sector splits: a small ink dot on a paper ring, and the sector that starts there
        SectorMark(P(pv.s1), dr.center, "S2");
        SectorMark(P(pv.s2), dr.center, "S3");
        // start / finish: the red mark (a square on a paper ring), an ink arrow for the direction of travel
        var s = P(pv.start);
        UiKit.Dot(s, 6.5f, UiKit.Paper);
        float q = Mathf.Round(U(8f));
        UiKit.Rect(new Rect(Mathf.Round(s.x - q * 0.5f), Mathf.Round(s.y - q * 0.5f), q, q), UiKit.Red);
        var m = GUI.matrix;
        var ap = s + pv.dir * U(15);
        GUIUtility.RotateAroundPivot(Mathf.Atan2(pv.dir.y, pv.dir.x) * Mathf.Rad2Deg, ap);
        UiKit.Icon(new Rect(ap.x - U(6), ap.y - U(6), U(12), U(12)), UiKit.IconNext, UiKit.Fg);
        GUI.matrix = m;
    }

    static void SectorMark(Vector2 p, Vector2 centre, string label)
    {
        UiKit.Dot(p, 4f, UiKit.Paper); UiKit.Dot(p, 2.4f, UiKit.Fg);
        var o = p - centre; o = o.sqrMagnitude > 1f ? o.normalized : Vector2.up;
        var c = p + o * U(13);
        UiKit.Text(new Rect(c.x - U(12), c.y - U(7), U(24), U(14)), label, UiKit.Medium, 8.5f, UiKit.InkSub, TextAnchor.MiddleCenter);
    }

    // ================================================================== loading
    static readonly string[] LoadTag = { "Quick race", "Race weekend", "Championship", "Practice" };
    int loadMap; bool loadCover;
    // the loading page over the race's first frames, at alpha a (SessionFade.cs); draws only, changes no loading state
    public void DrawLoadingCover(float a)
    {
        loadCover = true; UiKit.PushAlpha(a);
        try { DrawLoading(loadMap); }
        finally { UiKit.PopAlpha(); loadCover = false; }
    }
    void DrawLoading(int map)
    {
        float sw = Screen.width, sh = Screen.height;
        UiKit.PaperPage();
        var f = UiKit.PaperFrame(72f);
        if (videoLoad >= 0) map = videoLoad;
        if (!loadCover) loadMap = map;
        var info = cards[Mathf.Clamp(map, 0, cards.Length - 1)];
        string kind = videoLoad >= 0 ? "Loading  ·  race video" : quali ? "Loading  ·  qualifying" : practice ? (map == playgroundIdx ? "Loading  ·  test area" : "Loading  ·  practice") : "Loading  ·  race";
        // (Adi, Dec 17: "think like a professional UI designer") one hero: the logo in the middle of the screen (then: its car and
        // dashes launching away as the session loads (GameLogo.cs: the circuit is built in one blocking step, so the
        // launch plays first, LoadDue waits for it). The session and circuit sit quietly bottom left, the tip bottom right.
        // (Adi, Dec 19: the launching logo looked frozen whenever a load piece held a frame; "very minimal" is fine) the
        // logo stands still, and a thin bar under it fills as the circuit's pieces are built (GameManager.LoadFrac): a pause
        // reads as work, not a stuck animation. Its fill eases towards the real progress and never goes back.
        GameLogo.Tick(ref loadT, ref loadTickFrame);   // (the page's clock: LoadDue waits a moment for the page to settle)
        // (Adi, Dec 24: the new logo) the stacked logo standing still, a light band running through its plate
        float lh = Mathf.Min(sh * GameLogo.LoadingHeight, sw * 0.30f);
        var lc = new Vector2(sw * 0.5f, f.safe.y + (sh - f.safe.y) * 0.40f);
        GameLogo.Loading(lc, lh, Mathf.Max(loadT, 0f));
        float target = loadCover ? 1f : GameManager.LoadFrac;
        if (Event.current.type == EventType.Repaint && loadBarFrame != Time.frameCount)
        {
            loadBarFrame = Time.frameCount;
            loadBar = Mathf.Max(loadBar, Mathf.MoveTowards(loadBar, target, Mathf.Max(0.004f, (target - loadBar) * 0.18f)));
        }
        if (loadCover) loadBar = 1f;
        float bw = Mathf.Min(U(180f), sw * 0.3f), bh = Mathf.Max(2f, Mathf.Round(U(2.5f))), bby = Mathf.Round(lc.y + lh * 0.5f + U(18));
        UiKit.Rect(new Rect(Mathf.Round(sw * 0.5f - bw * 0.5f), bby, bw, bh), UiKit.PaperTrack);
        UiKit.Rect(new Rect(Mathf.Round(sw * 0.5f - bw * 0.5f), bby, Mathf.Round(bw * loadBar), bh), UiKit.Red);
        UiKit.Busy(0.1f);   // (the menu frame rate stays high: one load piece a frame)
        UiKit.Text(new Rect(f.x0, bby + U(8), f.w, U(14)), kind, UiKit.Heavy, 8.6f, UiKit.InkMuted, TextAnchor.MiddleCenter);
        // bottom left: the session as a tag, the circuit in heavy italic capitals, the country
        int mi = Mathf.Clamp(mode, 0, LoadTag.Length - 1);
        string tag = videoLoad >= 0 ? "RACE VIDEO" : quali ? "QUALIFYING" : practice && mode != ModePractice ? "PRACTICE" : UiKit.Upper(LoadTag[mi]);
        float by = sh - f.safe.y - U(26), half = f.w * 0.5f - U(16);
        float tgw = UiKit.StampWidth(tag, 8.6f) + U(8);
        UiKit.Stamp(new Rect(f.x0, by - U(62), tgw, U(18)), tag, UiKit.Chosen, UiKit.OnColor(UiKit.Chosen), 8.6f);
        UiKit.Text(new Rect(f.x0, by - U(40), half, U(30)), info.upper, UiKit.HeavyItalic, UiKit.Fit(info.upper, UiKit.HeavyItalic, 22f, half, 13f), UiKit.Fg, TextAnchor.MiddleLeft);
        UiKit.Text(new Rect(f.x0, by - U(13), half, U(16)), info.country, UiKit.Body, 10.5f, UiKit.InkSub, TextAnchor.MiddleLeft);
        // bottom right: a tip, in two lines at most
        string tip = Tips[tipIdx];
        float tipW = Mathf.Min(half, U(360));
        UiKit.Text(new Rect(f.x1 - tipW, by - U(62), tipW, U(18)), "TIP", UiKit.Heavy, 8.6f, UiKit.InkMuted, TextAnchor.MiddleRight);
        UiKit.Text(new Rect(f.x1 - tipW, by - U(42), tipW, U(44)), tip, UiKit.Body, 10.5f, UiKit.InkSub, TextAnchor.UpperRight, true);
        // (Adi, Dec 18: no dark gap before the race) the page stays up while the circuit is built and is drawn on top of the
        // race's first frames by SessionFade, which dissolves it once the circuit is in memory and drawing
        if (loadCover) return;
        // the frame has really been drawn: from the next-but-one frame on, the heavy build may start
        if (Event.current.type == EventType.Repaint && loadShownFrame < 0) loadShownFrame = Time.frameCount;
        // once per loading page, after the studio's objects are really gone (Destroy runs at the end of a frame):
        // free what the menu used before the circuit is built
        if (!purged && Event.current.type == EventType.Repaint && Time.frameCount > releaseFrame)
        {
            purged = true;
            Resources.UnloadUnusedAssets(); System.GC.Collect();
        }
    }

    // the accent (UiKit.Team): the colour of the team whose suit the driver wears (the career's team in a running
    // championship, else the team or the livery he last picked: PlayerSuit), fitted so white capitals read on it; every
    // team has its own (Adi, Dec 12; UiKit.AccentFit). His first livery keeps the brand red.
    int accentFrame = -100;
    void SyncAccent()
    {
        if (Time.frameCount - accentFrame < 20 && !restyleDue) return;
        accentFrame = Time.frameCount;
        if (mode == ModeChampionship && Season.Active && !Season.Over && Season.Data != null) { UiKit.Team = TeamCard.Accent(Season.Data.team); return; }
        int t = PlayerSuit.TeamIndex;
        if (t >= 0) { UiKit.Team = TeamCard.Accent(t); return; }
        int li = PlayerSuit.OwnIndex;
        UiKit.Team = li == 0 ? UiKit.Red : UiKit.AccentFor(Livery.Player[li]);
    }
    internal static int ModeIcon(int m) => m == ModeWeekend ? UiKit.IconFlag : m == ModeChampionship ? UiKit.IconTrophy : m == ModePractice ? UiKit.IconStopwatch : UiKit.IconBolt;

    // ================================================================== results
    void ParseNote()
    {
        noteParsed = resultNote; noteLine = notePts = noteChamp = null;
        if (string.IsNullOrEmpty(resultNote)) return;
        var line = new System.Text.StringBuilder();
        foreach (var raw in resultNote.Split(new[] { "  ·  " }, System.StringSplitOptions.RemoveEmptyEntries))
        {
            string p = raw.Replace("<b>", "").Replace("</b>", "").Replace(" → ", " to ").Trim();
            if (p.EndsWith(" pts")) notePts = p.ToUpperInvariant();
            else if (p.StartsWith("Championship")) noteChamp = p.ToUpperInvariant();
            else if (p.StartsWith("Fastest lap")) continue; // shown in the table (purple)
            else { if (line.Length > 0) line.Append("  ·  "); line.Append(p); }
        }
        noteLine = line.Length > 0 ? line.ToString() : null;
    }

    Choice DrawResults()
    {
        if (!reveal && unlockI < unlockN) { DrawUnlock(); return Choice.None; } // a badge won: its unlock first (MenuUnlock.cs)
        if (reveal) return DrawReveal(); // the progress reveal first (MenuProgress.cs)
        if (!ReferenceEquals(noteParsed, resultNote)) ParseNote();
        UiKit.PaperPage();
        var f = UiKit.PaperFrame(72f);
        UiKit.BrandLogo = true;   // (Adi, Dec 14: logo C, the big REAL/GRID GP wordmark, on the results)
        UiKit.Masthead(f, UiKit.NavNone, false, resHead);
        float x0 = f.x0, x1 = f.x1, W = f.w, top = f.top;
        int n = results.Length;
        const string scr = "results";

        // ---- the race data, right-aligned on the header line (race time, best / fastest lap, stops, penalties)
        float e1 = UiKit.Enter(scr, 1), e2 = UiKit.Enter(scr, 2);
        UiKit.PushAlpha(e2);
        float dx = x1, dy = UiKit.Rise(new Rect(0, top + U(4), 0, 0), e2, 8f).y;
        if (resPenStr != null) dx = DatumLeft(dx, dy, "Penalties", resPenStr, UiKit.BadInk);
        if (resStopsStr != null) dx = DatumLeft(dx, dy, "Pit stops", resStopsStr, UiKit.Fg);
        dx = DatumLeft(dx, dy, resPlayerFastest ? "Fastest lap" : "Best lap", resBestStr, UiKit.Fg);
        dx = DatumLeft(dx, dy, "Race time", resTimeStr, UiKit.Fg);
        UiKit.PopAlpha();

        // ---- the position: the giant italic number with the red bar; beside it "of 20", the points / championship tags, the note
        UiKit.PushAlpha(e1);
        const float ps = 74f;
        var big = UiKit.Rise(new Rect(x0 - U(3), top - U(6), U(220), U(72)), e1, 14f);
        float bx = UiKit.BigNumberBar(big, resPosStr, ps, UiKit.Fg, UiKit.Team) + U(14), bw = Mathf.Max(U(60), dx - U(24) - bx);
        UiKit.Text(new Rect(bx, top + U(2), bw, U(20)), resOfStr, UiKit.HeavyItalic, 15f, UiKit.Fg);
        float tagX = bx, ty = top + U(25);
        if (notePts != null) { float w = UiKit.StampWidth(notePts, 9f); UiKit.Stamp(new Rect(tagX, ty, w, U(18)), notePts, UiKit.Chosen, UiKit.Fg, 9f); tagX += w + U(6); }
        if (noteChamp != null) { float w = UiKit.StampWidth(noteChamp, 9f); UiKit.Stamp(new Rect(tagX, ty, w, U(18)), noteChamp, UiKit.Chip, UiKit.Fg, 9f); }
        float ly = notePts != null || noteChamp != null ? top + U(47) : top + U(24);
        if (noteLine != null) UiKit.Text(new Rect(bx, ly, bw, U(16)), noteLine, UiKit.Body, UiKit.Fit(noteLine, UiKit.Body, 11f, bw, 8f), UiKit.InkSub);
        if (resRoadStr != null) { float ry = noteLine != null ? ly + U(16) : ly; UiKit.Text(new Rect(bx, ry, bw, U(16)), resRoadStr, UiKit.Body, UiKit.Fit(resRoadStr, UiKit.Body, 10.5f, bw, 8f), UiKit.BadInk); }
        UiKit.PopAlpha();

        // ---- timing table (left) and the driver's progress (right, MenuProgress.cs), a quiet rule between them
        float tTop = top + U(76), tBottom = f.foot - U(8);
        float progW = MenuProfile.Last != null ? Mathf.Clamp(W * 0.3f, U(190), U(230)) : 0f;
        var tp = new Rect(x0, tTop, W - (progW > 0f ? progW + U(24) : 0f), tBottom - tTop);
        if (progW > 0f)
        {
            UiKit.VHair(x1 - progW - U(12), tTop, tBottom, UiKit.PaperTrack);
            DrawProgressPanel(new Rect(x1 - progW, tTop, progW, tBottom - tTop), scr);
        }
        float et = UiKit.Enter(scr, 6, 0.04f, 0.45f);
        UiKit.PushAlpha(et);
        tp = UiKit.Rise(tp, et, 12f);
        int cols = n > 8 ? 2 : 1, perCol = (n + cols - 1) / cols;
        float colGap = U(22), tw = tp.width;
        if (cols == 1) tw = Mathf.Min(tw, U(560));
        float cw = (tw - (cols - 1) * colGap) / cols, headY = tp.y;
        float tableY = headY + U(16), rh = Mathf.Min(U(24), (tp.yMax - tableY) / Mathf.Max(1, perCol));
        // two columns (9+ cars) are narrow: smaller captions and the best-lap column a little right, so "DR" and
        // "BEST LAP" do not run together (Adi, Dec 13); the FL stamp drops out when it cannot fit (below)
        float ks = cols == 2 ? 7.2f : 8.5f, bx0 = cols == 2 ? 0.565f : 0.55f;
        // slim columns (4:3 screens with 9+ cars, Dec 13 check): position, driver and gap only (the DR grade and the
        // best lap need room; the experience panel and FASTEST LAP above still show them), fixed offsets on the left
        // measured, not a fixed size (the UI scale changed on Dec 14 and a fixed U(330) made 16:9 slim): a full row
        // needs room for a name, a best lap and a gap side by side
        float fs = Mathf.Clamp(rh / U(1) * 0.5f, 9.5f, 12f);
        bool slim = cw < UiKit.Width("Salazar-Rey  1:23.888  +10.8s", UiKit.Body, fs) * 1.5f;
        float nx = slim ? U(34) : cw * 0.15f, nw = slim ? cw * 0.72f - U(34) : cw * 0.40f, gx = slim ? 0.70f : 0.76f, gw = slim ? 0.28f : 0.22f;
        if (slim) ks = 7.2f;
        for (int c = 0; c < cols; c++)
        {
            float x = tp.x + c * (cw + colGap);
            UiKit.Kicker(new Rect(x + (slim ? U(4) : U(10)), headY, slim ? U(28) : cw * 0.1f, U(14)), slim ? "#" : "Pos", ks);
            UiKit.Kicker(new Rect(x + nx, headY, nw, U(14)), "Driver", ks);
            if (!slim)
            {
                UiKit.Kicker(new Rect(x + cw * 0.495f, headY, cw * 0.055f, U(14)), "DR", ks);
                UiKit.Kicker(new Rect(x + cw * bx0, headY, cw * 0.22f, U(14)), "Best lap", ks);
            }
            UiKit.Kicker(new Rect(x + cw * gx, headY, cw * gw, U(14)), "Gap", ks, TextAnchor.MiddleRight);
            UiKit.Rect(new Rect(x, tableY - U(2), cw, Mathf.Max(2f, Mathf.Round(U(2f)))), UiKit.RuleStrong);
        }
        for (int i = 0; i < n; i++)
        {
            var r = results[i];
            float x = tp.x + (i / perCol) * (cw + colGap), y = tableY + (i % perCol) * rh;
            float ei = UiKit.Enter(scr, 7 + i % perCol, 0.025f);
            UiKit.PushAlpha(ei);
            UiKit.PaperRow(new Rect(x, y, cw, rh), r.player);
            UiKit.Text(new Rect(x + (slim ? U(4) : U(10)), y, slim ? U(22) : cw * 0.08f, rh), Ord[Mathf.Min(i + 1, Ord.Length - 1)], UiKit.HeavyItalic, fs, i < 3 ? UiKit.Fg : UiKit.InkSub);
            UiKit.Slant(new Rect(x + (slim ? U(24) : cw * 0.112f), y + rh * 0.24f, Mathf.Round(U(4f)) + UiKit.SlantW(rh * 0.52f), rh * 0.52f), r.colour); // team colour
            UiKit.Text(new Rect(x + nx, y, nw, rh), r.name, r.player ? UiKit.Heavy : UiKit.Medium, slim ? UiKit.Fit(r.name, r.player ? UiKit.Heavy : UiKit.Medium, fs, nw - (pens[i] != null ? U(30) : 0f), 7f) : fs, UiKit.Fg);
            if (pens[i] != null) UiKit.Text(new Rect(x + nx, y, slim ? nw : cw * 0.345f - U(4), rh), pens[i], UiKit.Heavy, fs * 0.85f, UiKit.BadInk, TextAnchor.MiddleRight); // time penalty
            int drg = r.player ? MenuProfile.DrGrade : r.dr > 0 ? DriverRating.GradeOf(r.dr) : -1; // driver rating (DriverRating.cs)
            if (drg >= 0 && !slim)
            {
                // the driver-rating badge (UiKit.Badge, Menus lane's shields; Adi, Dec 14), one quad, centred in the DR column
                float bs = Mathf.Min(rh * 0.9f, U(22f)), bcx = x + cw * 0.5225f;
                UiKit.Badge(new Rect(Mathf.Round(bcx - bs * 0.5f), Mathf.Round(y + (rh - bs) * 0.5f), bs, bs), UiKit.BadgeDr + drg);
            }
            bool fl = i == fastestRow && !slim;
            if (!slim) UiKit.Text(new Rect(x + cw * bx0, y, cw * 0.22f, rh), bests[i], fl ? UiKit.Heavy : UiKit.Body, fs, fl ? UiKit.Purple : UiKit.InkSub); // the race's fastest lap in purple (Adi, Dec 14)
            if (fl)
            {
                float sx = x + cw * bx0 + UiKit.Width(bests[i], UiKit.Heavy, fs) + U(6), sw2 = UiKit.StampWidth("FL", 7.5f);
                // never over the gap ("Winner") on a narrow phone table (Dec 13): keep the stamp left of the gap's text
                float gapL = x + cw * (gx + gw) - UiKit.Width(gaps[i], i == 0 ? UiKit.Heavy : UiKit.Body, fs) - U(6);
                if (sx + sw2 > gapL) sx = gapL - sw2;
                if (sx >= x + cw * bx0 + UiKit.Width(bests[i], UiKit.Heavy, fs) + U(2)) // no room at all: the bold time alone marks it
                    UiKit.Stamp(new Rect(sx, y + rh * 0.5f - U(7f), sw2, U(14)), "FL", UiKit.Purple, Color.white, 7.5f); // fastest lap
            }
            UiKit.Text(new Rect(x + cw * gx, y, cw * gw, rh), gaps[i], i == 0 ? UiKit.Heavy : UiKit.Body, fs, i == 0 ? UiKit.Fg : UiKit.InkSub, TextAnchor.MiddleRight);
            UiKit.PopAlpha();
        }
        UiKit.PopAlpha();

        // ---- actions: Menu (a link), Replay (raised grey), the accent button right
        float eb = UiKit.Enter(scr, 9);
        UiKit.PushAlpha(eb);
        Choice ch = Choice.None;
        bool careerRace = CareerMode.Now != null;   // a career race: on to the chapter page, which shows what it won (CareerScreens.cs)
        string prim = careerRace ? "Continue" : seasonNext ? (Season.Over ? "Standings" : "Next round") : "Race again";
        float pw = Mathf.Max(U(170), UiKit.BlackButtonWidth(prim));
        var pr = new Rect(x1 - pw, f.actY - U(24), pw, U(48));
        if (UiKit.BlackButton(pr, prim)) { if (careerRace) OpenCareerResult(); else if (seasonNext) season.Open(); else ch = Choice.RaceAgain; }
        float lx = x0, lw = UiKit.LinkWidth("Menu", "Home") + U(16);
        if (UiKit.Link(new Rect(lx, f.actY - U(22), lw, U(44)), "Menu", "Home")) { if (careerRace) OpenCareerResult(); else GoHome(); }
        lx += lw + U(16);
        if (canReplay)
        {
            float rw = UiKit.InkButtonWidth("Watch race", "Whole race  ·  any camera");
            if (UiKit.InkButton(new Rect(lx, f.actY - U(22), rw, U(44)), "Watch race", "Whole race  ·  any camera")) ch = Choice.Replay;
        }
        UiKit.PopAlpha();
        return ch;
    }

    // a caption / value pair placed to the left of x (right-aligned data on a line); returns its left edge minus the gap
    static float DatumLeft(float x, float y, string cap, string val, Color col)
    {
        float w = UiKit.DatumWidth(cap, val, 16f);
        UiKit.Datum(new Rect(x - w, y, w, U(36)), cap, val, col, 16f, TextAnchor.MiddleRight);
        return x - w - U(26);
    }

    internal static string Fmt(double t)
    {
        if (double.IsNaN(t) || double.IsInfinity(t) || t <= 0) return "—";
        int m = (int)(t / 60); return $"{m}:{t - m * 60:00.000}";
    }
}
