// MenuPlay.cs — the Play flow of the front end (MenuUI, Page.Play) in the "F · Soft dark" look (UiKit.cs): one screen per
// step under the masthead (PLAY lit), the steps as slanted tabs (1 MODE · 2 CIRCUIT · 3 SETUP: the current one raised grey,
// the others light grey; done steps can be tapped to go back), and the action row at the bottom: "‹ BACK" as a text link
// on the left (and Android back / Escape), secondary actions as raised grey slanted blocks beside it, the accent-coloured
// slanted button with its arrow on the right.
//  * Mode: four tall dark grey slanted panels with a line icon, the title in heavy italic capitals, a
//    description and a footer line (laps and rivals, the sessions, the career's round with a progress line, the practice
//    best); the chosen one is raised grey with a thin accent bar along its top. The career skips the Circuit
//    step (its calendar decides); its Setup shows the tier's car and the difficulty (CareerDifficulty.cs) instead of the
//    rival level, and no grid choice.
//  * Circuit: the mode tag, the circuit (type, big italic name, country) and its data rows on the left; the track map
//    as an ink line with a small accent start mark on the right, raised grey slanted ‹ › blocks beside it, a tap / swipe on
//    the map = next / previous; slanted page ticks under it (the current one in the accent).
//  * Setup: the session options as a 3 x 3 grid of grey slanted plates (caption over the value) with black slanted
//    − + blocks: race length, rivals, rival level, grid, qualifying, weather, time of day. The career's Setup shows its
//    level and team instead (read only) and goes to the career hub.
//  * Car & team (Adi, Dec 12; not in the career, whose contract page has them): the car level and the team as cards
//    (MenuTeams.cs), then Start (race / weekend), Practice and, in a race weekend, Skip qualifying.
// The content slides in from the side it was entered from (MenuUI.BeginNav); the masthead and the action row stay.
using FormulaSim;
using UnityEngine;

public sealed partial class MenuUI
{
    public const int StepMode = 0, StepCircuit = 1, StepSetup = 2;   // (StepTeam = 3: MenuTeams.cs)
    public int step;
    const string KeyMode = "mode", KeyCircuit = "circuit", KeySetup = "setup";
    static readonly string[] StepNum = { "1", "2", "3", "4" }, StepName = { "Mode", "Circuit", "Setup", "Car & team" };
    static readonly string[] ModeDesc =
    {
        "Pick a circuit, set the field and go straight to the grid.",
        "Practice, then a timed qualifying session that sets the grid, then the race.",
        "Your career: a rookie, a promise, a nemesis. Ten rounds a season, from the Rookie tier to the world title.",
        "Solo laps on any circuit. Your lap records and sector bests are kept, and a ghost car drives your best lap.",
        "Race real drivers. Host a room, join one, or enter events.",
    };
    string champStatus = "", champStatusShort = "";
    int ctaKey = -1; string ctaSub;
    int setupKey = -1; string setupSub;

    // the championship card's status line (read when the Mode step opens, not per frame: it may load the save)
    void ModeStatus()
    {
        if (!Season.Active && Season.HasSave) Season.Load();
        champStatus = !Season.Active ? "New career  ·  contract offers"
                    : Season.Over ? "Season " + Season.Data.seasonNo + " complete  ·  next season"
                    : "Round " + (Season.Data.round + 1) + " of " + Season.Rounds + "  ·  " + Season.GpNames[Season.Data.round] + "  ·  " + Season.TierNames[Season.Tier] + " tier";
        champStatusShort = !Season.Active ? "Your career starts here" : Season.Over ? "Season " + Season.Data.seasonNo + " complete" : Season.GpNames[Season.Data.round] + "  \u00b7  " + Season.TierNames[Season.Tier] + " tier";
        champFoot = !Season.Active ? "NEW CAREER" : Season.Over ? "SEASON " + Season.Data.seasonNo + " DONE" : "ROUND " + (Season.Data.round + 1) + " / " + Season.Rounds;
        champFrac = !Season.Active ? 0f : Season.Over ? 1f : Season.Data.round / (float)Season.Rounds;
    }

    Choice DrawPlay(ref int map, ref int cls, ref int riv, ref int diff, Track loaded, int loadedFor)
    {
        UiKit.PaperPage();
        UiKit.BrandLogo = step == StepMode;   // (Dec 13: the big RGG logo on the Mode step)
        var f = Masthead(UiKit.NavPlay);
        bool champ = mode == ModeChampionship;
        if (champ && step > StepSetup) step = StepSetup;   // (the career has no Car & team step: its contract page)
        menuCls = cls;
        StepIndicator(f.x0, f.top - U(10), champ);

        float cTop = f.top + U(30), bottom = f.foot - U(12);
        var ch = Choice.None;
        BeginNav();
        if (step == StepMode) DrawModeStep(f.x0, f.x1, cTop, bottom, map, riv, loaded, loadedFor);
        else if (step == StepCircuit) DrawCircuitStep(ref map, loaded, loadedFor, f.x0, f.x1, cTop, bottom);
        else if (step == StepTeam) ch = DrawTeamStep(ref map, ref cls, ref riv, f.x0, f.x1, cTop, bottom);
        else ch = DrawSetupStep(ref map, ref cls, ref riv, ref diff, f.x0, f.x1, cTop, bottom);
        EndNav();

        // ---- the action row: Back (a link) on the left, the step's own actions
        string backSub = step == StepMode ? "Home" : step == StepCircuit ? "Mode" : step == StepTeam ? "Setup" : champ ? "Mode" : "Circuit";
        if (UiKit.Link(new Rect(f.x0, f.actY - U(22), U(96), U(44)), "\u2039  Back", backSub)) Back();
        if (step == StepTeam || (step == StepSetup && champ)) ch = SetupActions(f, map, riv, ch);   // the last step starts the session
        else
        {
            string nx = step == StepMode ? (champ ? "Setup" : "Choose circuit") : step == StepCircuit ? "Setup" : "Car & team";
            if (UiKit.BlackButton(NextRect(f, nx), nx)) GoPlay(step == StepMode && champ ? StepSetup : step + 1, 1);
            // Multiplayer: a wide strip between Back and the next step (the four mode cards keep their width)
            if (step == StepMode)
            {
                var nr = NextRect(f, nx); float mx = f.x0 + U(122);
                if (nr.x - U(26) - mx >= U(64) && MultiStrip(new Rect(mx, f.actY - U(22), nr.x - U(26) - mx, U(44)))) { if (MpMenu.Ready) MpMenu.OpenHub(); else GoPage(Page.Multi); }
            }
        }
        return ch;
    }

    static Rect NextRect(UiKit.Frame f, string label) { float w = Mathf.Max(U(170), UiKit.BlackButtonWidth(label)); return new Rect(f.x1 - w, f.actY - U(24), w, U(48)); }

    // 1 MODE   2 CIRCUIT   3 SETUP   4 CAR & TEAM: slanted tabs, the current one raised grey, the others dark grey (done ones:
    // tap = back to it); the career's skipped circuit step faded, and it has no fourth step
    void StepIndicator(float x, float y, bool champ)
    {
        float h = U(24), gap = U(4), sk = UiKit.SlantW(h);
        for (int i = 0; i < (champ ? 3 : 4); i++)
        {
            bool active = i == step, done = i < step, skipped = champ && i == StepCircuit;
            string nm = UiKit.Upper(StepName[i]);
            float nw = UiKit.Width(StepNum[i], UiKit.HeavyItalic, 10f), lw = UiKit.Width(nm, UiKit.HeavyItalic, 10f), w = nw + U(7) + lw + U(26) + 2f * sk;
            var r = new Rect(x, y, w, h);
            bool hit = UiKit.Press(new Rect(x, y - U(10), w, U(44)), done && !skipped, out float p);
            if (hit && done && !skipped) GoPlay(i, -1);
            UiKit.PushAlpha(skipped ? 0.4f : 1f);
            UiKit.Slant(r, active ? UiKit.Chosen : Color.Lerp(UiKit.Chip, UiKit.ChipHi, p));
            float tx = r.center.x - (nw + U(7) + lw) * 0.5f;
            UiKit.Text(new Rect(tx, y, nw + U(3), h), StepNum[i], UiKit.HeavyItalic, 10f, active ? UiKit.Fg : UiKit.InkMuted);
            UiKit.Text(new Rect(tx + nw + U(7), y, lw + U(4), h), nm, UiKit.HeavyItalic, 10f, active ? UiKit.Fg : UiKit.InkMuted);
            UiKit.PopAlpha();
            x += w + gap;
        }
    }

    // ================================================================== 1 mode
    // (Dec 14, Adi: the canvas v2 page design) a circuit tile on the left, then the four modes as tall photo cards: a render of
    // the game across the top fading into the card, the title, a line, and chips / a footer; the chosen one raised with the
    // accent bar along its top. Multiplayer stays a strip in the action row (DrawPlay). Narrow screens drop the circuit tile.
    static readonly string[] ModeTitle = { "QUICK RACE", "RACE WEEKEND", "CHAMPIONSHIP", "PRACTICE" };
    static readonly int[] ModePhoto = { UiKit.PhotoQuick, UiKit.PhotoWeekend, UiKit.PhotoChamp, UiKit.PhotoPractice };
    static readonly string[] WeekendChips = { "1  PRACTICE", "2  QUALI", "3  RACE" };
    static readonly int[] ModeOrder = { ModeQuick, ModeWeekend, ModeChampionship, ModePractice }; // the cards, left to right
    int quickFootKey = -1; string quickFoot = "", quickSub = "";
    readonly string[] quickChips = new string[3];
    string champFoot = ""; float champFrac;
    void DrawModeStep(float x0, float x1, float cTop, float bottom, int map, int riv, Track loaded, int loadedFor)
    {
        int qk = (lapsIdx * 100 + riv) * 1000 + Weather.Index * 100 + map;
        if (qk != quickFootKey)
        {
            quickFootKey = qk;
            quickFoot = (lapsText[lapsIdx] + "  \u00b7  " + (rivalCounts[riv] == 0 ? "solo" : rivalCounts[riv] + " rivals")).ToUpperInvariant();
            quickChips[0] = lapsText[lapsIdx].ToUpperInvariant();
            quickChips[1] = rivalCounts[riv] == 0 ? "SOLO" : rivalCounts[riv] + " RIVALS";
            quickChips[2] = Weather.Names[Mathf.Clamp(Weather.Index, 0, Weather.Names.Length - 1)].ToUpperInvariant();
            quickSub = cards[Mathf.Clamp(map, 0, cards.Length - 1)].name;
        }
        PracticeStrings(map, menuCls);
        float h = bottom - cTop, sl = UiKit.SlantW(h, UiKit.SkewPanel), gap = Mathf.Max(3f, U(7f));
        float W = x1 - x0;
        bool side = W >= U(620);
        float lw = side ? Mathf.Clamp(W * 0.2f, U(140), U(180)) : 0f;
        if (side) CircuitTile(new Rect(x0, cTop, lw, h), map, loaded, loadedFor);
        float px0 = side ? x0 + lw - sl + gap : x0, CW = x1 - px0, cw = (CW + 3f * (sl - gap)) / 4f;
        for (int k = 0; k < 4; k++)
        {
            int i = ModeOrder[k];
            if (ModeCard(new Rect(px0 + k * (cw - sl + gap), cTop, cw, h), i, k) && mode != i) { mode = i; PlayerPrefs.SetInt("gameMode", mode); }
        }
    }

    // the circuit the next race uses: kicker, the map, the name, country / length / turns; a tap = the Circuit step
    // (the career: its calendar decides, so the tile shows the round instead and does nothing)
    string circTileKick = ""; int circTileKey = -1;
    void CircuitTile(Rect r, int map, Track loaded, int loadedFor)
    {
        float e = UiKit.Enter(KeyMode, 0, 0.05f, 0.4f);
        r = UiKit.Rise(r, e, 10f);
        UiKit.PushAlpha(e);
        bool champ = mode == ModeChampionship;
        const float sk = UiKit.SkewPanel;
        float slh = UiKit.SlantW(r.height, sk) * 0.5f;
        bool hit = UiKit.Press(new Rect(r.x + slh, r.y, r.width - 2f * slh, r.height), !champ, out float p);
        UiKit.Slant(r, Color.Lerp(UiKit.Chip, UiKit.ChipHi, p), sk);
        map = Mathf.Clamp(map, 0, cards.Length - 1);
        var info = cards[map];
        int ck = map * 4 + (champ ? 1 : 0) + (Season.Active ? 2 : 0);
        if (ck != circTileKey) { circTileKey = ck; circTileKick = champ ? (Season.Active && !Season.Over ? "CAREER  \u00b7  " + champFoot : "CAREER") : "CIRCUIT  \u00b7  " + info.number + "/" + cards.Length.ToString("00"); }
        float L(float y) => r.x + UiKit.SlantW(r.yMax - y, sk) + U(14);   // the left edge, following the lean
        float iw = r.width - UiKit.SlantW(r.height, sk) - U(22);
        UiKit.Kicker(new Rect(L(r.y + U(14)), r.y + U(8), iw, U(16)), circTileKick, UiKit.Fit(circTileKick, UiKit.Heavy, 8.5f, iw, 6.5f));
        float ny = r.yMax - U(64);
        var mr = new Rect(L(r.y + r.height * 0.4f) - U(4), r.y + U(30), iw, ny - r.y - U(36));
        if (champ)
        {
            UiKit.Icon(new Rect(mr.center.x - U(22), mr.center.y - U(22), U(44), U(44)), UiKit.IconTrophy, UiKit.InkMuted);
            string gp = Season.Active && !Season.Over ? Season.GpNames[Season.Data.round] : "Contract offers";
            UiKit.Text(new Rect(L(ny), ny, iw, U(34)), UiKit.Upper(gp), UiKit.HeavyItalic, UiKit.Fit(UiKit.Upper(gp), UiKit.HeavyItalic, 13f, iw, 9f), UiKit.Fg, TextAnchor.UpperLeft);
            UiKit.Text(new Rect(L(ny + U(34)), ny + U(34), iw, U(16)), "The calendar picks it", UiKit.Body, 8.6f, UiKit.InkSub);
        }
        else
        {
            bool pg = map == playgroundIdx;
            var pv = pg ? null : Preview(map, loaded, loadedFor);
            if (pv != null) DrawMap(mr, pv, false);
            else if (pg) DrawTestArea(mr);
            UiKit.Text(new Rect(L(ny), ny, iw, U(34)), info.upper, UiKit.HeavyItalic, UiKit.Fit(info.upper, UiKit.HeavyItalic, 13f, iw * 1.6f, 9f), UiKit.Fg, TextAnchor.UpperLeft, true);
            UiKit.Text(new Rect(L(ny + U(36)), ny + U(36), iw, U(16)), info.country + "  \u00b7  " + info.length, UiKit.Body, UiKit.Fit(info.country + "  \u00b7  " + info.length, UiKit.Body, 8.6f, iw, 6.5f), UiKit.InkSub);
        }
        UiKit.PopAlpha();
        if (hit && !champ) GoPlay(StepCircuit, 1);
    }

    // Multiplayer as a wide strip in the action row, between Back and the next step: the headset, the name, a line, an arrow; true when tapped
    static int stripGlyph = -2;
    bool MultiStrip(Rect r)
    {
        if (stripGlyph == -2) stripGlyph = UiKit.GlyphIndex("headset");
        float e = UiKit.Enter(KeyMode, 5, 0.05f, 0.4f);
        r = UiKit.Rise(r, e, 10f);
        UiKit.PushAlpha(e);
        bool hit = UiKit.Press(r, true, out float p);
        const float sk = UiKit.SkewPanel;
        UiKit.Slant(r, Color.Lerp(UiKit.Chip, UiKit.ChipHi, p), sk);
        float sl = UiKit.SlantW(r.height, sk), x = r.x + sl * 0.5f + U(15);
        UiKit.Glyph(new Rect(x, r.center.y - U(11), U(22), U(22)), stripGlyph, UiKit.Fg);
        x += U(34);
        // narrow (4:3): the name shrinks, the line goes when it no longer fits
        float room = r.xMax - sl * 0.5f - U(40) - x, ms = UiKit.Fit("MULTIPLAYER", UiKit.HeavyItalic, 16f, room, 8f);
        float tw = UiKit.Width("MULTIPLAYER", UiKit.HeavyItalic, ms);
        if (UiKit.Width("MULTIPLAYER", UiKit.HeavyItalic, 8f) <= room) UiKit.Text(new Rect(x, r.y, tw + U(6), r.height), "MULTIPLAYER", UiKit.HeavyItalic, ms, UiKit.Fg);
        x += tw + U(16);
        if (r.xMax - x - U(60) >= UiKit.Width("Race real drivers  \u00b7  rooms and events", UiKit.Body, 9.4f)) UiKit.Text(new Rect(x, r.y, r.xMax - x - U(60), r.height), "Race real drivers  \u00b7  rooms and events", UiKit.Body, 9.4f, UiKit.InkSub);
        UiKit.Icon(new Rect(r.xMax - sl * 0.5f - U(34), r.center.y - U(9), U(18), U(18)), UiKit.IconChevR, UiKit.Fg);
        UiKit.PopAlpha();
        return hit;
    }

    // a mode card: the photo across the top (dimmed a little unless chosen), the title, a line, chips or a footer
    bool ModeCard(Rect r, int i, int k)
    {
        float e = UiKit.Enter(KeyMode, 1 + k, 0.05f, 0.4f);
        r = UiKit.Rise(r, e, 10f);
        UiKit.PushAlpha(e);
        const float sk = UiKit.SkewPanel;
        float slh = UiKit.SlantW(r.height, sk) * 0.5f;   // the tap area: the card's middle (the boxes of neighbours overlap by the slant)
        bool hit = UiKit.Press(new Rect(r.x + slh, r.y, r.width - 2f * slh, r.height), true, out float p);
        float s = UiKit.Smooth(0x6D00 + i, mode == i ? 1f : 0f, 12f);
        UiKit.Slant(r, Color.Lerp(Color.Lerp(UiKit.Chip, UiKit.ChipHi, p), UiKit.ChosenPanel, s), sk);
        UiKit.PhotoTop(r, ModePhoto[i], 0.62f + 0.38f * s);
        if (s > 0.01f)
        {
            // the accent bar along the top edge (the top slice of the same parallelogram)
            float bh = Mathf.Max(3f, Mathf.Round(U(4.3f))), sl0 = UiKit.SlantW(r.height, sk), sb = UiKit.SlantW(bh, sk);
            UiKit.PushAlpha(s);
            UiKit.Slant(new Rect(r.x + sl0 - sb, r.y, r.width - sl0 + sb, bh), UiKit.Team, sk);
            UiKit.PopAlpha();
        }
        // text from the bottom up: footer / chips, the line, the title (over the photo's faded end)
        float L(float y) => r.x + UiKit.SlantW(r.yMax - y, sk) + U(13);
        float w = r.width - UiKit.SlantW(r.height, sk) - U(22);
        Color ff = Color.Lerp(UiKit.InkSub, UiKit.Fg, s);
        float fy = r.yMax - U(30), ty = fy - U(50), sy = ty + U(24);
        string title = ModeTitle[i];
        UiKit.Text(new Rect(L(ty + U(10)), ty, w + U(6), U(22)), title, UiKit.HeavyItalic, UiKit.Fit(title, UiKit.HeavyItalic, 17f, w, 10f), UiKit.Fg);
        string sub = i == ModeQuick ? quickSub : i == ModeWeekend ? "Practice, qualifying, the race" : i == ModeChampionship ? champStatusShort : "Lap records  \u00b7  ghost car";
        UiKit.Text(new Rect(L(sy + U(7)), sy, w, U(14)), sub, UiKit.Body, UiKit.Fit(sub, UiKit.Body, 9f, w, 6.5f), UiKit.InkSub);
        float cx = L(fy + U(9)), ch = U(17);
        if (i == ModeQuick || i == ModeWeekend)
        {
            // chips: laps / rivals / weather, or the three sessions (they shrink together to fit)
            var arr = i == ModeQuick ? quickChips : WeekendChips;
            float cs = 7.6f, tot = 0f;
            for (int c = 0; c < 3; c++) tot += UiKit.Width(arr[c], UiKit.Heavy, cs) + U(12) + U(4);
            if (tot > w) cs = Mathf.Max(5.8f, cs * w / tot);
            float end = cx + w;
            for (int c = 0; c < 3; c++)
            {
                if (cx + UiKit.Width(arr[c], UiKit.Heavy, cs) + U(12) > end + U(2)) break;   // narrow: the chips that fit
                float cwid = UiKit.Width(arr[c], UiKit.Heavy, cs) + U(12);
                var cr = new Rect(cx, fy, cwid, ch);
                UiKit.Rect(cr, i == ModeWeekend && c == 2 ? UiKit.Chosen : UiKit.ChipHi);
                UiKit.Text(cr, arr[c], UiKit.Heavy, cs, ff, TextAnchor.MiddleCenter);
                cx += cwid + U(4);
            }
        }
        else if (i == ModeChampionship)
        {
            float lw2 = w * 0.4f, lh = Mathf.Max(2f, Mathf.Round(U(3f)));
            UiKit.Rect(new Rect(cx, fy + U(7), lw2, lh), UiKit.PaperTrack);
            if (champFrac > 0.001f) UiKit.Rect(new Rect(cx, fy + U(7), lw2 * champFrac, lh), UiKit.Fg);
            UiKit.Text(new Rect(cx + lw2 + U(6), fy, w - lw2 - U(6), U(16)), champFoot, UiKit.Heavy, UiKit.Fit(champFoot, UiKit.Heavy, 8.2f, w - lw2 - U(8), 6f), ff);
        }
        else
        {
            UiKit.Kicker(new Rect(cx, fy - U(4), w, U(10)), "Your best", 7.6f);
            UiKit.Text(new Rect(cx, fy + U(5), w, U(18)), prBestStr, UiKit.HeavyItalic, 13f, ff);
        }
        UiKit.PopAlpha();
        return hit;
    }

    // ================================================================== 2 circuit
    // Left: the circuit (type, the name once as the title, country) and its data chips. Right: the big track map with
    // < and > beside it, a tap on the map = the next circuit, a swipe = next / previous; page dots under it.
    float mapPressX;
    int[] mapOrder; int realCount;   // the cycle: the real circuits first (one dot each), then test track(s) and playground

    void BuildOrder()
    {
        int n = mapNames.Length;
        mapOrder = new int[n]; int k = 0;
        for (int i = 0; i < n; i++) if (i != playgroundIdx && i < Circuits.All.Length && Circuits.All[i].style != CircuitStyle.Test) mapOrder[k++] = i;
        realCount = k;
        for (int i = 0; i < n; i++) if (i != playgroundIdx && (i >= Circuits.All.Length || Circuits.All[i].style == CircuitStyle.Test)) mapOrder[k++] = i;
        if (playgroundIdx >= 0 && playgroundIdx < n) mapOrder[k++] = playgroundIdx;
    }
    int MapStep(int map, int d)
    {
        int n = mapOrder.Length, pos = System.Array.IndexOf(mapOrder, map);
        if (pos < 0) pos = 0;
        return mapOrder[((pos + d) % n + n) % n];
    }

    void DrawCircuitStep(ref int map, Track loaded, int loadedFor, float x0, float x1, float cTop, float bottom)
    {
        float W = x1 - x0, L = W * 0.38f, bodyY = cTop;
        if (mapOrder == null) BuildOrder();
        int n = mapOrder.Length;
        float bw = U(40), bh = U(52), mapTop = bodyY - U(4), mapBottom = bottom - U(16);
        var area = new Rect(x0 + L + U(12), mapTop, W - L - U(12), mapBottom - mapTop);
        var prevB = new Rect(area.x, area.center.y - bh * 0.5f, bw, bh);
        var nextB = new Rect(area.xMax - bw, prevB.y, bw, bh);
        var mapR = new Rect(prevB.xMax + U(10), area.y, nextB.x - U(10) - prevB.xMax - U(10), area.height);

        // ---- input first, so a change shows this frame
        float ea = UiKit.Enter(KeyCircuit, 5);
        UiKit.PushAlpha(ea);
        if (UiKit.BlockButton(prevB, UiKit.IconChevL, UiKit.Chosen, true, 0.55f)) { map = MapStep(map, -1); mapStepDir = -1; }
        if (UiKit.BlockButton(nextB, UiKit.IconChevR, UiKit.Chosen, true, 0.55f)) { map = MapStep(map, 1); mapStepDir = 1; }
        UiKit.PopAlpha();
        int sw = MapSwipe(mapR);
        if (sw != 0) { map = MapStep(map, sw); mapStepDir = sw; }

        bool pg = map == playgroundIdx;
        if (map != lastMap)
        {
            UiKit.Mark(KeyMap);
            mapDir = mapStepDir != 0 ? mapStepDir : lastMap < 0 || map > lastMap ? 1 : -1;
            mapStepDir = 0; lastMap = map;
        }
        float mt = UiKit.EaseOut(UiKit.Since(KeyMap) / 0.4f);
        var info = cards[map];

        // ---- the mode as a tag in its colour, the circuit: kicker (type, n / total), the name (once), country
        float e1 = UiKit.Enter(KeyCircuit, 1), e2 = UiKit.Enter(KeyCircuit, 2), e3 = UiKit.Enter(KeyCircuit, 3);
        UiKit.PushAlpha(e1);
        string mt0 = UiKit.Upper(ModeNames[mode]); float mtw = UiKit.StampWidth(mt0, 8.5f) + U(6);
        UiKit.Stamp(new Rect(x0, bodyY - U(2), mtw, U(18)), mt0, UiKit.Chosen, UiKit.Fg, 8.5f);
        UiKit.PopAlpha();
        UiKit.PushAlpha(e1 * mt);
        UiKit.Kicker(UiKit.Slide(new Rect(x0 + mtw + U(8), bodyY - U(2), L - mtw - U(8), U(18)), mt, 10f * mapDir), info.eyebrow, UiKit.Fit(UiKit.Caps(info.eyebrow), UiKit.Heavy, 9.2f, L - mtw - U(10), 6.5f));
        UiKit.PopAlpha();
        float ns = UiKit.Fit(info.upper, UiKit.HeavyItalic, 30f, L - U(8), 17f);
        UiKit.PushAlpha(e2 * mt);
        UiKit.Text(UiKit.Slide(UiKit.Rise(new Rect(x0 - U(1), bodyY + U(20), L + U(8), U(44)), e2, 12f), mt, 18f * mapDir), info.upper, UiKit.HeavyItalic, ns, UiKit.Fg);
        UiKit.PopAlpha();
        UiKit.PushAlpha(e3 * mt);
        UiKit.Text(UiKit.Slide(new Rect(x0, bodyY + U(62), L, U(18)), mt, 12f * mapDir), info.country, UiKit.Body, 13f, UiKit.InkSub);
        UiKit.PopAlpha();

        // ---- the map (built first: it measures the length for the data rows)
        var pv = pg ? null : Preview(map, loaded, loadedFor);
        float e5 = UiKit.Enter(KeyCircuit, 4, 0.04f, 0.6f);
        UiKit.PushAlpha(e5 * (0.35f + 0.65f * mt));
        var mr = UiKit.Slide(UiKit.Scale(mapR, 0.96f + 0.04f * mt), mt, 16f * mapDir);
        if (pv != null) DrawMap(mr, pv, true);
        else if (pg) DrawTestArea(mr);
        UiKit.PopAlpha();

        // ---- page ticks: a slanted tick per real circuit, then a small square for the test track / playground
        float dg = U(13), extra = n - realCount, dw = (n - 1) * dg + (extra > 0 ? U(8) : 0f), dx = mapR.center.x - dw * 0.5f, dy = mapBottom + U(8);
        UiKit.PushAlpha(ea);
        for (int k = 0; k < n; k++)
        {
            bool on = mapOrder[k] == map;
            var col = on ? UiKit.Team : UiKit.PaperTrack;
            float x = dx + k * dg + (k >= realCount ? U(8) : 0f);
            if (k < realCount) UiKit.Slant(new Rect(x - U(5), dy - U(3), U(10), U(6)), col);
            else { float h = on ? U(3f) : U(2.5f); UiKit.Rect(new Rect(x - h, dy - h, 2f * h, 2f * h), on ? UiKit.Fg : UiKit.PaperTrack); }
        }
        UiKit.PopAlpha();

        // ---- data rows under the name: label left, value right in heavy italic, a quiet rule under each
        float ry = bodyY + U(94), rh = U(32), rw = Mathf.Min(L - U(8), U(260));
        for (int i = 0; i < 3; i++)
        {
            float ec = UiKit.Enter(KeyCircuit, 4 + i);
            UiKit.PushAlpha(ec);
            var r = UiKit.Rise(new Rect(x0, ry + i * rh, rw, rh), ec, 8f);
            string cap, val; Color vc = UiKit.Fg;
            if (pg) { cap = i == 0 ? "Timing" : i == 1 ? "Drive" : "Tests"; val = i == 0 ? "Off" : i == 1 ? "Free" : "0-100  ·  Vmax"; }
            else if (mode == ModePractice && i == 2) { PracticeStrings(map, menuCls); cap = "Your best"; val = prBestStr; } // (LapRecords.cs)
            else { cap = i == 0 ? "Length" : i == 1 ? "Turns" : "Target pole"; val = i == 0 ? info.length : i == 1 ? info.corners : info.pole; }
            if (i == 0) UiKit.Rect(new Rect(r.x, r.y, r.width, Mathf.Max(2f, Mathf.Round(U(2f)))), UiKit.RuleStrong);
            UiKit.Kicker(new Rect(r.x, r.y, r.width * 0.5f, r.height), cap, 9.5f);
            UiKit.Text(new Rect(r.x, r.y, r.width, r.height), val, UiKit.HeavyItalic, 15f, vc, TextAnchor.MiddleRight);
            UiKit.Hair(r.x, r.xMax, r.yMax - UiKit.HairPx, UiKit.PaperTrack);
            UiKit.PopAlpha();
        }
        PrefetchNeighbours(map, loaded, loadedFor);
    }

    // the map itself: a tap = the next circuit, a sideways swipe = next (to the left) / previous (to the right).
    // Returns the step (-1, 0, 1) on release.
    int MapSwipe(Rect r)
    {
        int id = GUIUtility.GetControlID(FocusType.Passive);
        var e = Event.current; int res = 0;
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (e.button == 0 && r.Contains(e.mousePosition)) { GUIUtility.hotControl = id; mapPressX = e.mousePosition.x; e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id) e.Use();
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id)
                {
                    GUIUtility.hotControl = 0;
                    float dx = e.mousePosition.x - mapPressX;
                    if (Mathf.Abs(dx) > U(24)) res = dx < 0 ? 1 : -1;
                    else if (r.Contains(e.mousePosition)) res = 1;
                    e.Use();
                }
                break;
        }
        return res;
    }

    // ================================================================== 3 setup
    static readonly string[] TeamColours = { "Team colours" };
    // Setup tiles: 0 career level, 1 team (both the career only, read only: the car level and the team of the other modes
    // are the next step's cards, MenuTeams.cs), 2 rivals, 3 rival level / difficulty, 4 grid, 5 race length, 6 qualifying,
    // 7 weather, 8 time of day (9 ghost: Practice only)
    static readonly int[] TilesQuickMain = { 5, 2, 3, 4, 7, 8 }, TilesWeekendMain = { 5, 6, 4, 2, 3, 7, 8 }, TilesChampMain = { 0, 3, 5, 7, 8 }, TilesPracticeMain = { 9, 7, 8 };
    static readonly int[] TilesChampMore = { 1, 2, 4 }, TilesNone = { };
    static readonly string[] CareerLevel = { "Apex Rookie", "Apex Challenger", "Apex Premier" };   // by Season.Tier
    bool setupMore;
    // the lines the Setup and the Car & team steps show about the session (built when a choice changes, not per frame)
    void SetupStrings(int map, int riv)
    {
        bool champ = mode == ModeChampionship;
        int hk = mode * 1000 + map;
        if (hk != setupKey)
        {
            setupKey = hk;
            setupSub = champ ? "The calendar picks the circuit, the tier the car  ·  full grid  ·  points"
                     : cards[Mathf.Clamp(map, 0, cards.Length - 1)].name + "  ·  " + cards[Mathf.Clamp(map, 0, cards.Length - 1)].country;
        }
        int key = lapsIdx * 1000 + riv * 10 + qualiIdx * 100000 + (champ ? 7 : 0) + mode * 3;
        if (key != ctaKey)
        {
            ctaKey = key;
            ctaSub = champ ? "Career hub  ·  next round" : mode == ModePractice ? "Solo laps  ·  records  ·  ghost of your best lap" : mode == ModeWeekend ? qualiText[qualiIdx] + " qualifying, then race" : lapsText[lapsIdx] + "  ·  " + (rivalCounts[riv] == 0 ? "solo" : rivalCounts[riv] + " rivals");
        }
    }
    Choice DrawSetupStep(ref int map, ref int cls, ref int riv, ref int diff, float x0, float x1, float cTop, float bottom)
    {
        float W = x1 - x0;
        var ch = Choice.None;
        bool champ = mode == ModeChampionship, pg = map == playgroundIdx && !champ;
        SetupStrings(map, riv);
        float e1 = UiKit.Enter(KeySetup, 0);
        UiKit.PushAlpha(e1);
        // the mode: a thin grey slanted bar, the name in heavy italic capitals, the circuit under it
        UiKit.Slant(UiKit.Rise(new Rect(x0, cTop - U(4), U(5) + UiKit.SlantW(U(26)), U(26)), e1, 10f), UiKit.InkSub);
        float tx0 = x0 + U(14) + UiKit.SlantW(U(26));
        UiKit.Text(UiKit.Rise(new Rect(tx0, cTop - U(6), W * 0.6f, U(30)), e1, 10f), UiKit.Upper(ModeNames[mode]), UiKit.HeavyItalic, 21f, UiKit.Fg);
        UiKit.Text(new Rect(tx0, cTop + U(21), W * 0.6f, U(16)), setupSub, UiKit.Body, UiKit.Fit(setupSub, UiKit.Body, 11f, W * 0.55f, 8.5f), UiKit.InkSub);
        string cs = pg ? "Free driving  ·  0-100  ·  top speed" : ctaSub;
        UiKit.Text(new Rect(x0 + W * 0.4f, cTop - U(9), W * 0.6f, U(22)), cs, UiKit.Heavy, UiKit.Fit(cs, UiKit.Heavy, 11f, W * 0.4f, 8f), UiKit.Fg, TextAnchor.MiddleRight);
        UiKit.PopAlpha();

        // ---- 3 x 3 dark grey slanted plates: caption / value, raised grey − + blocks
        float gy = cTop + U(50), cg = U(16);
        float th = Mathf.Max(U(46), (bottom - gy) / 3f), tw = (W - 2 * cg) / 3f;
        // the tiles: race length, rivals, rival level, grid, (qualifying in a weekend), weather, time of day; the career's
        // read-only ones sit behind "More options"
        bool prac = mode == ModePractice;
        int[] mainT = champ ? TilesChampMain : prac ? TilesPracticeMain : mode == ModeWeekend ? TilesWeekendMain : TilesQuickMain, moreT = champ ? TilesChampMore : TilesNone;
        int tileN = mainT.Length + (setupMore ? moreT.Length : 0);
        if (prac) { if (!pg) RecordsPanel(map, cls, new Rect(x0, gy + th + U(6), W, Mathf.Max(U(46), bottom - gy - th - U(6))), UiKit.Enter(KeySetup, 4)); } // the circuit's lap records (MenuPractice.cs)
        if (champ)
        {
            // "More options" / "Fewer options": a small grey slanted toggle with a + / − mark
            string mo = setupMore ? "Fewer options" : "More options";
            float mw = UiKit.Width(UiKit.Upper(mo), UiKit.HeavyItalic, 9.5f) + U(44) + UiKit.SlantW(U(24)) * 2f;
            var mrr = new Rect(x1 - mw, cTop + U(15), mw, U(24));
            if (UiKit.Press(new Rect(mrr.x, mrr.y - U(10), mrr.width, U(44)), true, out float pm)) setupMore = !setupMore;
            UiKit.Slant(mrr, setupMore ? UiKit.Chosen : Color.Lerp(UiKit.Chip, UiKit.ChipHi, pm));
            Color mfc = UiKit.Fg;
            float sk0 = UiKit.SlantW(mrr.height);
            UiKit.Icon(new Rect(mrr.x + sk0 + U(6), mrr.center.y - U(6), U(12), U(12)), setupMore ? UiKit.IconMinus : UiKit.IconPlus, mfc);
            UiKit.Text(new Rect(mrr.x + sk0 + U(22), mrr.y, mw, mrr.height), UiKit.Upper(mo), UiKit.HeavyItalic, 9.5f, mfc);
        }
        for (int i = 0; i < tileN; i++)
        {
            int t = i < mainT.Length ? mainT[i] : moreT[i - mainT.Length];
            int col = i % 3, row = i / 3;
            var r = new Rect(x0 + col * (tw + cg), gy + row * th, tw, th);
            float ei = UiKit.Enter(KeySetup, 1 + col + row);
            switch (t)
            {
                case 0:   // the career's level decides the car (a new career starts at level 1)
                    SetupTile(r, "Career class", CareerLevel[Season.Active ? Season.Tier : 0], 0, 1, false, 0, ei);
                    break;
                case 1:   // the career's team (picked on its contract page)
                    SetupTile(r, "Team", Season.Active && Season.Data != null ? Season.Teams[Mathf.Clamp(Season.Data.team, 0, Season.Teams.Count - 1)] : TeamColours[0], 0, 1, false, 8, ei);
                    break;
                case 2: riv = SetupTile(r, "Rivals", champ ? "Full grid" : rivText[riv], riv, rivalCounts.Length, !pg && !champ, 1, ei); break;
                case 3:
                    if (champ)
                    {
                        // the career's difficulty (a preset or Custom; GameManager applies it at the session start)
                        int dn = SetupTile(r, "Difficulty", Difficulty.Name, Difficulty.Current, Difficulty.Names.Length, true, 2, ei);
                        if (dn != Difficulty.Current) Difficulty.Set(dn);
                    }
                    else { int n = SetupTile(r, "Rival level", diffNames[diff], diff, diffNames.Length, !pg, 2, ei); if (n != diff) { diff = n; Difficulty.RivalLevelChanged(n); } }
                    break;
                case 4:
                    if (champ) SetupTile(r, "Grid", "Qualifying", 0, 1, false, 3, ei); // a career's grid comes from qualifying
                    else { int n = SetupTile(r, "Grid", GridNames[gridIdx], gridIdx, GridNames.Length, !pg, 3, ei); if (n != gridIdx) SetGrid(n); }
                    break;
                case 5: { int n = SetupTile(r, "Race length", lapsText[lapsIdx], lapsIdx, LapCounts.Length, !pg, 4, ei); if (n != lapsIdx) { lapsIdx = n; PlayerPrefs.SetInt("laps", lapsIdx); } break; }
                case 6: { int n = SetupTile(r, "Qualifying", qualiText[qualiIdx], qualiIdx, QualiMinutes.Length, !pg && mode != ModeQuick, 5, ei); if (n != qualiIdx) { qualiIdx = n; PlayerPrefs.SetInt("qualiLen", qualiIdx); } break; }
                case 7: Weather.Index = SetupTile(r, "Weather", Weather.Names[Weather.Index], Weather.Index, Weather.Names.Length, true, 6, ei); break; // applied and saved at the start of the session
                case 9: { int g = PracticeGhost.Mode; int n = SetupTile(r, "Ghost car", g == 2 ? "Gold medal" : g == 1 ? "Best lap" : "Off", g, 3, !pg, 9, ei); if (n != g) PracticeGhost.Mode = n; break; }
                case 8:
                {
                    // Night on street circuits only (elsewhere it shows and uses Evening); saved at once, used by the next build
                    bool street = map != playgroundIdx && map < Circuits.All.Length && Circuits.All[map].style == CircuitStyle.Street;
                    int cur = (int)TimeOfDay.For(street), n = SetupTile(r, "Time of day", TimeOfDay.Names[cur], cur, TimeOfDay.Count(street), true, 7, ei);
                    if (n != cur) TimeOfDay.Set(n, false);
                    break;
                }
            }
        }
        return ch;
    }

    // the Setup step's action row (right of Back): Practice / Skip qualifying as raised grey blocks, the accent Start on the right
    Choice SetupActions(UiKit.Frame f, int map, int riv, Choice ch)
    {
        bool champ = mode == ModeChampionship, pg = map == playgroundIdx && !champ;
        string prim = pg ? "Drive" : mode == ModeWeekend ? "Start weekend" : champ ? "Career hub" : mode == ModePractice ? "Start practice" : "Start race";
        float pw = Mathf.Max(U(170), UiKit.BlackButtonWidth(prim));
        var pr = new Rect(f.x1 - pw, f.actY - U(24), pw, U(48));
        float lx = f.x0 + U(96) + U(14), ly = f.actY - U(22);
        if (pg || mode == ModePractice)
        {
            if (UiKit.BlackButton(pr, prim)) BeginLoading(true);
        }
        else if (mode == ModeWeekend)
        {
            if (UiKit.BlackButton(pr, prim)) BeginLoading(false, true);
            // the two raised grey blocks with their sub-lines when they fit beside the primary button, else the titles only
            string s1 = "Free practice", s2 = "Race from the grid setting";
            if (lx + UiKit.InkButtonWidth("Practice", s1) + U(10) + UiKit.InkButtonWidth("Skip qualifying", s2) > pr.x - U(12)) { s1 = null; s2 = null; }
            float w1 = UiKit.InkButtonWidth("Practice", s1);
            if (UiKit.InkButton(new Rect(lx, ly, w1, U(44)), "Practice", s1)) BeginLoading(true);
            lx += w1 + U(10);
            if (UiKit.InkButton(new Rect(lx, ly, UiKit.InkButtonWidth("Skip qualifying", s2), U(44)), "Skip qualifying", s2)) BeginLoading(false);
        }
        else
        {
            if (UiKit.BlackButton(pr, prim)) { if (champ) season.Open(); else BeginLoading(false); }
            if (!champ && UiKit.InkButton(new Rect(lx, ly, UiKit.InkButtonWidth("Practice", "Free practice"), U(44)), "Practice", "Free practice")) BeginLoading(true);
        }
        return ch;
    }

    // ---- a setup row: caption over the value on the left, − + on the right; tapping the value steps forward too.
    // key: a stable number per row (value slide). e: entry animation 0..1. Returns the new index.
    static readonly System.Collections.Generic.Dictionary<int, float> tileDir = new System.Collections.Generic.Dictionary<int, float>();
    int SetupTile(Rect r, string caption, string value, int index, int count, bool enabled, int key, float e, bool wrap = true)
    {
        r = UiKit.Rise(r, e, 8f);
        r.height -= U(8); // the gap between rows
        UiKit.PushAlpha(e);
        float bw = U(38), bh = r.height;
        var plus = new Rect(r.xMax - bw, r.y, bw, bh);
        var minus = new Rect(plus.x - bw - U(3), r.y, bw, bh);
        var body = new Rect(r.x, r.y, minus.x - U(3) - r.x, r.height);
        int old = index; float dirNow = 0f; int k = 0x5E700 + key;
        if (UiKit.Press(body, enabled && count > 1, out float pb)) { index = wrap ? (index + 1) % count : Mathf.Min(count - 1, index + 1); dirNow = 1f; }
        UiKit.Slant(body, Color.Lerp(UiKit.Chip, UiKit.ChipHi, pb));
        if (UiKit.BlockButton(minus, UiKit.IconMinus, UiKit.Chosen, enabled && (wrap || index > 0), 0.42f)) { index = wrap ? (index - 1 + count) % count : Mathf.Max(0, index - 1); dirNow = -1f; }
        if (UiKit.BlockButton(plus, UiKit.IconPlus, UiKit.Chosen, enabled && (wrap || index < count - 1), 0.42f)) { index = wrap ? (index + 1) % count : Mathf.Min(count - 1, index + 1); dirNow = 1f; }
        if (index != old) { UiKit.Mark(k); tileDir[k] = dirNow; }
        UiKit.PushAlpha(enabled ? 1f : 0.4f);
        float sk = UiKit.SlantW(body.height), vx = body.x + sk * 0.5f + U(10), vw = body.width - sk - U(16), cy = body.center.y;
        UiKit.Kicker(new Rect(vx + sk * 0.25f, cy - U(16), vw, U(13)), caption, 8.2f);
        float t = UiKit.EaseOut(UiKit.Since(k) / 0.22f), dir = tileDir.TryGetValue(k, out float sd) ? sd : 1f;
        UiKit.PushAlpha(0.25f + 0.75f * t);
        string vu = UiKit.Upper(value);
        UiKit.Text(new Rect(vx + U(8) * dir * (1f - t), cy - U(4), vw, U(22)), vu, UiKit.HeavyItalic, UiKit.Fit(vu, UiKit.HeavyItalic, 14f, vw, 9.5f), UiKit.Fg);
        UiKit.PopAlpha();
        UiKit.PopAlpha();
        UiKit.PopAlpha();
        return index;
    }
}
