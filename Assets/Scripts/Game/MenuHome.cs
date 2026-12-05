// MenuHome.cs — the Home page of the front end (MenuUI, Page.Start), "Pit Lane" option B (UiKit.cs), over the 3D studio
// (MenuStudio.cs: the driver standing a little left of centre, in the night or day studio; drag across him to turn him).
// The driver and his rank are the hero. Layout (844 x 390 units, no masthead):
//  * left: "WELCOME BACK", the driver's name in big italic caps, "#27 · country"; the RANK: a gold ring that fills toward
//    the next driver-rating grade with the grade letter inside, the rank name ("Contender II") and "1,640 DR · next B";
//    then the numbers: level, wins, podiums, safety
//  * centre: the 3D driver (nothing drawn over him)
//  * right: three tiles: RACE NOW (big: the race setup page with the last circuit and session; the circuit's map
//    faint in it), CAREER (the career hub), DRIVER (the profile)
//  * bottom left: Settings and Credits (the licence credits open in place over the numbers)
// Rank names: each driver-rating grade (DriverRating.cs, E .. A+) has a name, and E .. A are split in three divisions
// (III, II, I) by the share of the way to the next grade: display only, the rating itself is unchanged.
// Strings are built when what they show changes, not per frame.
using FormulaSim;
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeyHome = "home";

    static readonly string[] RankBase = { "Rookie", "Club", "Contender", "Pro", "Elite", "Legend" };
    static readonly string[] RankNames = MakeRankNames();   // [grade * 3 + division]
    static string[] MakeRankNames()
    {
        string[] div = { " III", " II", " I" }; var a = new string[RankBase.Length * 3];
        for (int g = 0; g < RankBase.Length; g++) for (int d = 0; d < 3; d++) a[g * 3 + d] = g >= RankBase.Length - 1 ? RankBase[g] : RankBase[g] + div[d];
        return a;
    }
    static int RankDiv(float frac) => frac < 1f / 3f ? 0 : frac < 2f / 3f ? 1 : 2;

    int homeKey = int.MinValue; string homeRaceSub, homeCareerSub, homeDriverSub, homeCareerBig, homeDriverBig, homeId, homeLevel; bool homeSeasonTried, creditsOpen;
    int rankKey = int.MinValue; string rankName, rankSub, rankCaption, rankLetter;

    // the rank strings (Home and the masthead caption): rebuilt when the rating, level or theme changes
    void RankStrings()
    {
        MenuProfile.Load();
        int key = MenuProfile.Dr * 7 + MenuProfile.Level * 100003;
        if (key == rankKey && rankName != null) return;
        rankKey = key;
        int g = MenuProfile.DrGrade;
        rankName = RankNames[g * 3 + RankDiv(MenuProfile.DrFrac)];
        rankLetter = DriverRating.Grades[g];
        rankSub = MenuProfile.DrStr + " DR  ·  " + DriverRating.NextLabel[g];
        rankCaption = rankLetter + "  ·  " + rankName + "     Lv " + MenuProfile.Level;
    }

    // the home page's strings: rebuilt when the mode, circuit, race length, season or profile changes
    void HomeStrings(int map)
    {
        MenuProfile.Load();
        RankStrings();
        if (!homeSeasonTried) { homeSeasonTried = true; if (!Season.Active && Season.HasSave) Season.Load(); } // once: not a file check per frame
        var sd = Season.Data;
        int key = mode * 1000 + map + lapsIdx * 100000 + (sd != null ? (sd.round + 1) * 1000000 + sd.results.Count * 37 + sd.seasonNo * 7919 + 13 : 0)
                + cards[Mathf.Clamp(map, 0, cards.Length - 1)].length.Length * 3 + MenuProfile.Num * 131 + MenuProfile.Country * 17 + MenuProfile.Name.Length * 7 + MenuProfile.Xp * 3 + MenuProfile.Wins * 101;
        if (key == homeKey && homeRaceSub != null) return;
        homeKey = key;

        var c = cards[Mathf.Clamp(map, 0, cards.Length - 1)];
        int rm = mode == ModeChampionship ? ModeQuick : mode;
        homeRaceSub = ModeNames[rm] + "  ·  " + c.name + (map == playgroundIdx ? "" : "  ·  " + lapsText[lapsIdx]);
        bool running = Season.Active && !Season.Over;
        homeCareerSub = running ? "Round " + (sd.round + 1) + " of " + Season.Rounds + "  ·  " + Season.GpNames[sd.round] + (sd.results.Count > 0 ? "  ·  P" + Season.Rank(0) : "")
                      : Season.Over ? "Season " + sd.seasonNo + " complete" : "Start your career";
        homeCareerBig = running ? "R" + (sd.round + 1) : "01";
        homeDriverSub = MenuProfile.LevelStr + "  ·  " + MenuProfile.XpStr;
        homeDriverBig = "#" + MenuProfile.NumStr; homeLevel = MenuProfile.Level.ToString();
        homeId = "#" + MenuProfile.NumStr + (MenuProfile.Country > 0 ? "  ·  " + MenuProfile.Countries[MenuProfile.Country] : "");
    }

    Choice DrawHome(ref int map)
    {
        // no page fill: the studio's backdrop is the page, the driver stands left of centre
        HomeStrings(map);
        var s = UiKit.Safe;
        float x0 = s.x + U(UiKit.Margin), x1 = s.xMax - U(24), y0 = s.y, y1 = s.yMax;
        var ch = Choice.None;

        // ---- right: the tiles (from just right of the driver to the margin)
        float tx0 = Mathf.Max(s.x + s.width * (MenuStudio.HomeX + 0.13f), x1 - U(400)), tw = x1 - tx0;
        float ty0 = y0 + U(22), ty1 = y1 - U(22), gap = U(9), bigH = (ty1 - ty0 - gap) * 0.56f;
        float halfW = (tw - gap) * 0.5f;
        var raceR = new Rect(tx0, ty0, tw, bigH);
        var careerR = new Rect(tx0, ty0 + bigH + gap, halfW, ty1 - ty0 - bigH - gap);
        var driverR = new Rect(tx0 + halfW + gap, careerR.y, halfW, careerR.height);
        float et = UiKit.Enter(KeyHome, 2, 0.05f, 0.45f);
        UiKit.PushAlpha(et);
        if (HomeTile(UiKit.Slide(raceR, et, 12f), 0, "Race now", homeRaceSub, null, "Quick race", map, 30f))
        {
            if (mode == ModeChampionship) { mode = ModeQuick; PlayerPrefs.SetInt("gameMode", mode); }
            GoPlay(StepSetup, 1);
        }
        float et2 = UiKit.Enter(KeyHome, 3, 0.05f, 0.45f);
        UiKit.PopAlpha(); UiKit.PushAlpha(et2);
        if (HomeTile(UiKit.Slide(careerR, et2, 12f), 1, "Career", homeCareerSub, homeCareerBig, null, -1, 21f))
        {
            mode = ModeChampionship; PlayerPrefs.SetInt("gameMode", mode); season.Open();
        }
        if (HomeTile(UiKit.Slide(driverR, et2, 12f), 2, "Driver", homeDriverSub, homeDriverBig, null, -1, 21f)) GoPage(Page.Driver);
        UiKit.PopAlpha();

        // ---- left: welcome, name, id, rank, numbers
        float lw = Mathf.Min(U(270), s.x + s.width * (MenuStudio.HomeX - 0.09f) - x0);
        float e0 = UiKit.Enter(KeyHome, 0, 0.05f, 0.45f);
        UiKit.PushAlpha(e0);
        float ly = y0 + U(26);
        UiKit.Kicker(UiKit.Slide(new Rect(x0, ly, lw, U(14)), e0, -10f), "Welcome back", UiKit.Red, 9.5f);
        string nm = UiKit.Upper(MenuProfile.Name);
        float ns = UiKit.Fit(nm, UiKit.HeavyItalic, 38f, lw, 20f);
        UiKit.Text(UiKit.Slide(new Rect(x0 - U(2), ly + U(14), lw + U(4), U(48)), e0, -14f), nm, UiKit.HeavyItalic, ns, UiKit.Ink);
        UiKit.Text(new Rect(x0, ly + U(60), lw, U(16)), homeId, UiKit.Medium, 11f, UiKit.InkSub);
        UiKit.PopAlpha();

        float e1 = UiKit.Enter(KeyHome, 1, 0.05f, 0.45f);
        UiKit.PushAlpha(e1);
        float ry = ly + U(100), ring = U(64);
        var ringR = UiKit.Slide(new Rect(x0, ry, ring, ring), e1, -10f);
        UiKit.RankRing(ringR, MenuProfile.DrFrac, rankLetter, 24f);
        float rx = ringR.xMax + U(14), rw = lw - (rx - x0);
        UiKit.Kicker(new Rect(rx, ry + U(6), rw, U(13)), "Driver rank", 8.5f);
        UiKit.Text(new Rect(rx, ry + U(19), rw, U(26)), rankName, UiKit.HeavyItalic, UiKit.Fit(rankName, UiKit.HeavyItalic, 19f, rw, 12f), UiKit.Ink);
        UiKit.Text(new Rect(rx, ry + U(44), rw, U(15)), rankSub, UiKit.Body, UiKit.Fit(rankSub, UiKit.Body, 10.5f, rw, 7.5f), UiKit.InkSub);
        UiKit.PopAlpha();

        float e2 = UiKit.Enter(KeyHome, 2, 0.05f, 0.45f);
        UiKit.PushAlpha(e2);
        float sy = ry + ring + U(30);
        if (creditsOpen) HomeCredits(new Rect(x0, sy - U(6), Mathf.Max(lw, U(250)), y1 - U(58) - sy + U(6)));
        else
        {
            float sx = x0, sw = Mathf.Min(U(64), lw / 4f);
            HomeStat(new Rect(sx, sy, sw, U(40)), "Level", homeLevel, UiKit.Ink); sx += sw;
            HomeStat(new Rect(sx, sy, sw, U(40)), "Wins", MenuProfile.WinsStr, UiKit.Ink); sx += sw;
            HomeStat(new Rect(sx, sy, sw, U(40)), "Podiums", MenuProfile.PodiumsStr, UiKit.Ink); sx += sw;
            HomeStat(new Rect(sx, sy, sw, U(40)), "Safety", MenuProfile.Safety, UiKit.PaperGrade(MenuProfile.Grade));
        }
        UiKit.PopAlpha();

        // ---- bottom left: Settings, Credits
        float ea = UiKit.Enter(KeyHome, 4, 0.04f, 0.45f);
        UiKit.PushAlpha(ea);
        float by = y1 - U(46), bx = x0;
        if (HomeLink(new Rect(bx - U(8), by, U(84), U(40)), "Settings")) ch = Choice.Settings;
        bx += U(92);
        if (HomeLink(new Rect(bx - U(8), by, U(80), U(40)), creditsOpen ? "Close" : "Credits")) creditsOpen = !creditsOpen;
        UiKit.PopAlpha();

        // ---- drag across the driver: turn him
        studio.Spin(new Rect(x0 + lw + U(8), y0 + U(10), tx0 - U(10) - (x0 + lw + U(8)), y1 - y0 - U(20)));
        return ch;
    }

    // "LEVEL / 14": a tracked caption over a big italic number
    static void HomeStat(Rect r, string caption, string value, Color c)
    {
        UiKit.Text(new Rect(r.x, r.y, r.width, U(26)), value, UiKit.HeavyItalic, 22f, c);
        UiKit.Kicker(new Rect(r.x, r.y + U(25), r.width + U(20), U(12)), caption, 8f);
    }

    static bool HomeLink(Rect r, string label)
    {
        bool hit = UiKit.Press(r, true, out float p);
        UiKit.Text(new Rect(r.x + U(8), r.y, r.width - U(8), r.height), UiKit.Caps(label), UiKit.HeavyItalic, 10.5f, Color.Lerp(UiKit.InkSub, UiKit.Red, p));
        return hit;
    }

    void HomeCredits(Rect r)
    {
        UiKit.Kicker(new Rect(r.x, r.y, r.width, U(13)), "Credits", 8.5f);
        float y = r.y + U(16), w = r.width;
        string[] lines = CreditLines;
        for (int i = 0; i < lines.Length && y < r.yMax; i++)
        {
            float h = Mathf.Min(UiKit.Height(lines[i], UiKit.Body, 7.5f, w), r.yMax - y);
            UiKit.Text(new Rect(r.x, y, w, h), lines[i], UiKit.Body, 7.5f, UiKit.InkSub, TextAnchor.UpperLeft, true);
            y += h + U(3);
        }
    }
    static string[] creditLines;
    static string[] CreditLines => creditLines ??= new[] { People.Credit, CarModel.CarCredit, CarModel.WheelCredit, RealWorld.Attribution };

    // a Home tile: a raised surface (rounded), a faint big figure or the circuit's map in it, the kicker tag top left,
    // the italic title and a sub line at the bottom; red edge while pressed. kind: 0 race, 1 career, 2 driver.
    bool HomeTile(Rect r, int kind, string title, string sub, string big, string tag, int map, float titleSize)
    {
        bool hit = UiKit.Press(r, true, out float p);
        UiKit.Gradient(r, UiKit.TileHi, UiKit.Tile, 7f);
        if (p > 0.01f) UiKit.Rect(r, UiKit.A(UiKit.PaperTint, p), 7f);
        UiKit.Outline(r, UiKit.A(UiKit.Ink, 0.08f + 0.5f * p), 7f, 0.7f);
        float pad = U(14);
        if (kind == 0 && map >= 0)
        {
            // the circuit's map, faint, in the tile's right part (built once per circuit; a card with no map yet builds it)
            var pv = map < previews.Length ? previews[map] : null;
            if (pv == null && map != playgroundIdx && map < Circuits.All.Length && Event.current.type == EventType.Repaint && UiKit.Opened(KeyHome) > 0.6f) pv = Preview(map, null, -1);
            if (pv != null)
            {
                UiKit.PushAlpha(UiKit.Night ? 0.30f : 0.22f);
                var mr = new Rect(r.x + r.width * 0.38f, r.y + pad * 0.6f, r.width * 0.60f, r.height - pad * 1.2f);
                var dr = FitAspect(mr, pv.aspect);
                GUI.DrawTexture(dr, pv.tex, ScaleMode.StretchToFill, true, 0f, UiKit.Ink * GUI.color, 0f, 0f);
                UiKit.PopAlpha();
            }
        }
        else if (big != null)
        {
            // a big faint figure in the right part: the round ("R3"), the driver's number
            float bs = r.height * 0.62f / U(1);
            UiKit.Text(new Rect(r.x, r.y - r.height * 0.06f, r.width - pad * 0.6f, r.height), big, UiKit.HeavyItalic, bs, UiKit.A(UiKit.Ink, UiKit.Night ? 0.07f : 0.08f), TextAnchor.UpperRight);
        }
        if (tag != null)
        {
            string ts = UiKit.Caps(tag); float tw = UiKit.Width(ts, UiKit.Heavy, 8f) + U(12);
            UiKit.Stamp(new Rect(r.x + pad, r.y + pad, tw, U(16)), ts, UiKit.Red, Color.white, 8f);
        }
        string tt = UiKit.Upper(title);
        float tsz = UiKit.Fit(tt, UiKit.HeavyItalic, titleSize, r.width - 2 * pad, 12f);
        float th = U(tsz * 1.15f);
        UiKit.Text(new Rect(r.x + pad, r.yMax - pad - U(15) - th, r.width - 2 * pad, th), tt, UiKit.HeavyItalic, tsz, Color.Lerp(UiKit.Ink, UiKit.Red, p));
        UiKit.Text(new Rect(r.x + pad, r.yMax - pad - U(14), r.width - 2 * pad, U(14)), sub, UiKit.Body, UiKit.Fit(sub, UiKit.Body, 10f, r.width - 2 * pad, 7f), UiKit.InkSub);
        return hit;
    }
}
