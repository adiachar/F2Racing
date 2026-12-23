// MenuTeams.cs — the car level and the team, picked from cards instead of − + inputs (Adi, Dec 12: "the team should be
// chosen with the team logo ... a grid of teams ... currently it's just the input and the user will not know which is
// the top one and which is the lower one ... some teams are accessible only after certain levels of driver").
//  * Play > 4 CAR & TEAM (quick race, race weekend, practice; MenuUI.DrawTeamStep): the three car levels in a row from
//    the lowest to the highest (Apex Rookie, Apex Challenger, Apex Premier: a letter, power, top speed and
//    a bar that grows with the level), and under them the teams as cards: the badge on the team's colour, the name,
//    the team-mate, five strength marks. The first card is the player's own colours (a tap on it when chosen opens
//    the My Team page, MenuMyTeam.cs); the teams follow from the slowest to the fastest.
//  * The career's contract page (SeasonUI.DrawPick) draws the same cards, and the career's three levels as a ladder.
//  * A team opens at a driver level (MenuProfile.Level): the faster its best driver, the higher (NeedLevel). A locked
//    card is dim with a lock and "Level n"; a tap says what it needs.
//  * QuickTeam: the team picked for sessions outside the career (saved "quickTeam", -1 = his own colours). The session
//    reads it (GameManagerMate.cs: the car's livery, the team-mate; PlayerSuit: the suit).
// The badges: Resources/Ui/UiTeams.png (512x512, 4x4 cells, white on transparent; Tools/UiIcons/build_teams.py), loaded
// when a card is first drawn. Every string is built once; nothing is allocated per frame.
using FormulaSim;
using UnityEngine;

public static class QuickTeam
{
    const string Key = "quickTeam";
    static int cur = int.MinValue;
    // -1 = the player's own colours, else the team's index in Livery.Teams (a team he can no longer have counts as -1)
    public static int Index
    {
        get
        {
            if (cur == int.MinValue)
            {
                cur = Mathf.Clamp(PlayerPrefs.GetInt(Key, -1), -1, Livery.Teams.Length - 1);
                if (cur >= 0 && TeamCard.Locked(cur)) cur = -1;
            }
            return cur;
        }
        set
        {
            int v = Mathf.Clamp(value, -1, Livery.Teams.Length - 1);
            if (v == Index) return;
            cur = v; PlayerPrefs.SetInt(Key, v);
        }
    }
}

public static class TeamCard
{
    public const int Own = 11;            // the badge cell of the player's own colours
    static Texture2D tex;
    static int[] need, pips, order; static string[] mate, lockLine, nameUp; static Color[] ownDot;
    static readonly int glyphLock = UiKit.GlyphIndex("lockc");
    static float U(float v) => UiKit.U(v);

    static void Build()
    {
        if (need != null) return;
        int n = Livery.Teams.Length;
        need = new int[n]; pips = new int[n]; order = new int[n]; mate = new string[n]; lockLine = new string[n]; nameUp = new string[n];
        var pace = new double[n];
        for (int t = 0; t < n; t++)
        {
            double best = 0; string who = "";
            foreach (var g in DriverProfile.Grid) if (g.team == Livery.Teams[t].name && g.pace > best) { best = g.pace; who = g.name; }
            pace[t] = best; mate[t] = who; order[t] = t;
            // the driver level a team asks for: open to a new driver up to the back of the midfield, then two or three
            // levels a step (about two races a level at first, eight at level 16)
            need[t] = best < 0.70 ? 1 : best < 0.78 ? 2 : best < 0.88 ? 4 : best < 0.925 ? 7 : best < 0.945 ? 10 : best < 0.98 ? 13 : 16;
            pips[t] = Mathf.Clamp(Mathf.RoundToInt(1f + ((float)best - 0.5f) * 8f), 1, 5);
            lockLine[t] = "DRIVER LV " + need[t];
            nameUp[t] = Livery.Teams[t].name.ToUpperInvariant();
        }
        System.Array.Sort(order, (a, b) => pace[a] != pace[b] ? pace[a].CompareTo(pace[b]) : a.CompareTo(b));   // the slowest first
        // a dot for each of his own liveries: the body colour (a black car: its second colour, so the dot shows on the card)
        ownDot = new Color[Livery.Player.Length];
        for (int i = 0; i < ownDot.Length; i++) ownDot[i] = Livery.Player[i].primary.maxColorComponent > 0.2f ? Livery.Player[i].primary : Livery.Player[i].secondary;
    }

    public static int Count { get { Build(); return need.Length; } }
    public static int ByPace(int k) { Build(); return order[Mathf.Clamp(k, 0, order.Length - 1)]; }   // k-th team, the slowest first
    public static int NeedLevel(int team) { Build(); return team >= 0 && team < need.Length ? need[team] : 1; }
    public static bool Locked(int team) { MenuProfile.Load(); return MenuProfile.Level < NeedLevel(team); }
    public static string Mate(int team) { Build(); return team >= 0 && team < mate.Length ? mate[team] : ""; }
    public static string LockLine(int team) { Build(); return lockLine[Mathf.Clamp(team, 0, lockLine.Length - 1)]; }
    public static string NameUpper(int team) { Build(); return nameUp[Mathf.Clamp(team, 0, nameUp.Length - 1)]; }
    // the driver level a car class asks for (CarConfig.ClassNames: 0 Premier, 1 Challenger, 2 Rookie; Adi, Dec 12:
    // "open challenger after driver level 5 and premier after driver level 7 or 10")
    public static int ClassNeed(int cls) => cls == 0 ? 10 : cls == 1 ? 5 : 1;
    // a class the career has reached (promotion) is open everywhere, whatever the level (Dec 17, Adi); saved as the
    // fastest class raced in a career round, "careerClassOpen" (2 Rookie .. 0 Premier; CareerSession sets it)
    public const string CareerOpenKey = "careerClassOpen";
    static int careerOpen = -1;
    public static void CareerReached(int cls) { int c = CareerOpen(); if (cls < c) { careerOpen = cls; PlayerPrefs.SetInt(CareerOpenKey, cls); } }
    static int CareerOpen() { if (careerOpen < 0) careerOpen = Mathf.Clamp(PlayerPrefs.GetInt(CareerOpenKey, 2), 0, 2); return careerOpen; }
    public static bool ClassLocked(int cls) { MenuProfile.Load(); return MenuProfile.Level < ClassNeed(cls) && cls < CareerOpen(); }
    // the fastest class he may drive that is not above cls
    public static int ClassOpen(int cls) { cls = Mathf.Clamp(cls, 0, 2); while (cls < 2 && ClassLocked(cls)) cls++; return cls; }
    public static int Strength(int team) { Build(); return pips[Mathf.Clamp(team, 0, pips.Length - 1)]; }
    // the menus' accent for a team: its colour in the tables, else (white / grey / black cars) its livery's next colour
    public static Color Accent(int team)
    {
        team = Mathf.Clamp(team, 0, Livery.Teams.Length - 1);
        return UiKit.AccentFit(Livery.TeamColour(team), out Color a) ? a : UiKit.AccentFor(Livery.Teams[team]);
    }

    public static void Badge(Rect r, int cell, Color ink)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (tex == null) { tex = Resources.Load<Texture2D>("Ui/UiTeams"); if (tex == null) return; }
        var oc = GUI.color; GUI.color = UiKit.TintOf(ink);
        GUI.DrawTextureWithTexCoords(r, tex, new Rect((cell % 4) * 0.25f, 1f - (cell / 4 + 1) * 0.25f, 0.25f, 0.25f));
        GUI.color = oc;
    }

    static readonly Color InkLight = new Color(0.97f, 0.97f, 0.98f), InkDark = new Color(0.06f, 0.06f, 0.07f);
    // the badge's ink on a team colour: dark on a light body (yellow, cyan, white), else white
    static Color InkOn(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b > 0.52f ? InkDark : InkLight;

    // One card. cell: the badge (the team's index, or Own); l: the colours (the block = the body colour, a thin line of
    // the second colour beside it); sub: the line under the name (a locked card shows the lock and lockText instead);
    // strength 1..5 (0: none; dots > 0: that many colour dots instead, dot = the lit one). True when it is tapped.
    public static bool Draw(Rect r, int cell, Livery l, string nameUpper, string sub, int strength, bool chosen, bool locked, string lockText, int key, float e, int dots = 0, int dot = 0)
    {
        r = UiKit.Rise(r, e, 10f);
        UiKit.PushAlpha(e);
        bool hit = UiKit.Press(r, true, out float p);
        float s = UiKit.Smooth(key, chosen ? 1f : 0f, 12f);
        UiKit.Slant(r, Color.Lerp(Color.Lerp(UiKit.Chip, UiKit.ChipHi, p), UiKit.ChosenPanel, s));
        float h = r.height, sl = UiKit.SlantW(h);
        // the team's block at the left end, its second colour as a thin line beside it
        float bw = Mathf.Min(h * 0.92f, r.width * 0.34f) + sl, lw = Mathf.Max(2f, Mathf.Round(U(2.5f)));
        // (a locked card: the colours mixed into the card's grey, not drawn half clear: a clear slanted block shows the seam
        //  where its body and its ends overlap)
        float dim = locked ? 0.36f : 1f;
        UiKit.Slant(new Rect(r.x, r.y, bw, h), Color.Lerp(UiKit.Chip, l.primary, dim));
        UiKit.Slant(new Rect(r.x + bw - sl, r.y, sl + lw, h), Color.Lerp(UiKit.Chip, l.secondary, dim));
        float bs = Mathf.Min(h * 0.64f, (bw - sl) * 0.86f);
        Badge(new Rect(r.x + bw * 0.5f - bs * 0.5f, r.center.y - bs * 0.5f, bs, bs), cell, UiKit.A(InkOn(l.primary), locked ? 0.45f : 1f));
        if (s > 0.01f)
        {
            // chosen: a thin accent bar along the top edge (as the mode cards)
            float bh = Mathf.Max(3f, Mathf.Round(U(3.5f))), sb = UiKit.SlantW(bh);
            UiKit.PushAlpha(s); UiKit.Slant(new Rect(r.x + sl - sb, r.y, r.width - sl + sb, bh), UiKit.Team); UiKit.PopAlpha();
        }
        // the name, the line under it, the strength marks: three rows that follow the lean
        // (a short card, four a row on a narrower screen: the name and the line only)
        bool tall = h >= U(46);
        float tx = r.x + bw + lw + U(7), tw = r.xMax - sl * 0.55f - U(5) - tx, cy = r.center.y + (tall ? 0f : U(6));
        UiKit.Text(new Rect(tx - sl * 0.22f, cy - U(21), tw, U(18)), nameUpper, UiKit.HeavyItalic, UiKit.Fit(nameUpper, UiKit.HeavyItalic, 12f, tw, 7.5f), locked ? UiKit.InkSub : UiKit.Fg);
        float sx = tx - sl * 0.5f;
        if (locked)
        {
            float g = U(10);
            UiKit.Glyph(new Rect(sx, cy - U(2.5f), g, g), glyphLock, UiKit.InkSoft);
            UiKit.Text(new Rect(sx + g + U(4), cy - U(4), tw, U(13)), lockText, UiKit.Heavy, UiKit.Fit(lockText, UiKit.Heavy, 8.2f, tw - g - U(2), 6.4f), UiKit.InkSoft);
        }
        else if (sub != null) UiKit.Text(new Rect(sx, cy - U(4), tw, U(13)), sub, UiKit.Body, UiKit.Fit(sub, UiKit.Body, 8.8f, tw, 6.8f), UiKit.InkSub);
        float py = cy + U(13.5f), px = tx - sl * 0.78f;
        if (!tall) { UiKit.PopAlpha(); return hit; }
        if (dots > 0)
        {
            // his own liveries: one dot each, the one he wears bigger with a small mark under it
            Build();
            for (int i = 0; i < dots && i < ownDot.Length; i++)
            {
                bool on = i == dot; float d = U(on ? 6.5f : 4.5f), dx = px + i * U(10.5f);
                UiKit.Rect(new Rect(dx + (U(6.5f) - d) * 0.5f, py + U(1.5f) - d * 0.5f, d, d), ownDot[i], 999f);
                if (on) UiKit.Rect(new Rect(dx + U(1.25f), py + U(6f), U(4f), Mathf.Max(1f, U(1.2f))), UiKit.Fg);
            }
        }
        else if (strength > 0)
        {
            float pw = U(8.5f), ph = Mathf.Max(2f, U(3.2f)), psl = UiKit.SlantW(ph);
            for (int i = 0; i < 5; i++)
                UiKit.Slant(new Rect(px + i * (pw + U(1.5f)), py, pw + psl, ph), i < strength ? (locked ? UiKit.RuleStrong : UiKit.Fg) : UiKit.PaperTrack);
        }
        UiKit.PopAlpha();
        return hit;
    }

    // A level card: the number in a slanted block, "LEVEL n" over the name, and a bar that fills with the level (so the
    // order reads at a glance). A wide card has a line of figures over the bar at its right end; a narrow one the bar
    // under the name. locked: dim, with a lock. tappable false: a ladder that only shows (the career). True when tapped.
    public static bool Level(Rect r, string num, string caption, string nameUpper, string spec, float frac, bool chosen, bool locked, string lockText, int key, float e, bool tappable = true)
    {
        r = UiKit.Rise(r, e, 10f);
        UiKit.PushAlpha(e);
        bool hit = UiKit.Press(r, tappable, out float p) && tappable;   // (a locked card is tapped too: the caller says what it needs)
        float s = UiKit.Smooth(key, chosen ? 1f : 0f, 12f);
        UiKit.Slant(r, Color.Lerp(Color.Lerp(UiKit.Chip, UiKit.ChipHi, p), UiKit.ChosenPanel, s));
        float h = r.height, sl = UiKit.SlantW(h), bw = h * 0.74f + sl, cy = r.center.y;
        UiKit.Slant(new Rect(r.x, r.y, bw, h), locked ? UiKit.ChipHi : Color.Lerp(UiKit.Chosen, UiKit.Team, s));   // (opaque: a half clear slant shows a seam)
        UiKit.PushAlpha(locked ? 0.5f : 1f);
        UiKit.Text(new Rect(r.x, r.y, bw, h), num, UiKit.HeavyItalic, 20f, UiKit.Fg, TextAnchor.MiddleCenter);
        if (s > 0.01f)
        {
            float bh = Mathf.Max(3f, Mathf.Round(U(3.5f))), sb = UiKit.SlantW(bh);
            UiKit.PushAlpha(s); UiKit.Slant(new Rect(r.x + sl - sb, r.y, r.width - sl + sb, bh), UiKit.Team); UiKit.PopAlpha();
        }
        bool wide = r.width >= U(230);
        float rw = wide ? Mathf.Min(U(88), r.width * 0.34f) : 0f, tx = r.x + bw + U(8), tw = r.xMax - sl * 0.6f - U(6) - tx - (wide ? rw + U(8) : 0f);
        float th = Mathf.Max(3f, U(4f)), tsl = UiKit.SlantW(th);
        Color bar = locked ? UiKit.RuleStrong : Color.Lerp(UiKit.InkSoft, UiKit.Team, s);
        UiKit.Kicker(new Rect(tx - sl * 0.2f, cy - U(wide ? 17f : 19f), tw, U(12)), caption, Color.Lerp(UiKit.InkSub, UiKit.RedOnInk, s), UiKit.Fit(UiKit.Caps(caption), UiKit.Heavy, wide ? 7.9f : 7.2f, tw, 6.2f) / 0.92f);
        if (wide)
        {
            UiKit.Text(new Rect(tx - sl * 0.42f, cy - U(5), tw, U(20)), nameUpper, UiKit.HeavyItalic, UiKit.Fit(nameUpper, UiKit.HeavyItalic, 12.5f, tw, 8f), UiKit.Fg);
            // the right end: the figures, the bar under them
            float rx = r.xMax - sl * 0.55f - rw - U(8);
            if (locked && lockText != null) spec = lockText;
            if (spec != null) UiKit.Text(new Rect(rx - sl * 0.1f, cy - U(15), rw, U(13)), spec, UiKit.Semi, UiKit.Fit(spec, UiKit.Semi, 8.8f, rw, 6.5f), UiKit.InkSoft, TextAnchor.MiddleRight);
            var tr = new Rect(rx - sl * 0.45f, cy + U(5), rw + tsl, th);
            UiKit.Slant(tr, UiKit.PaperTrack);
            UiKit.Slant(new Rect(tr.x, tr.y, Mathf.Max(tsl * 2f, tr.width * Mathf.Clamp01(frac)), th), bar);
        }
        else
        {
            UiKit.Text(new Rect(tx - sl * 0.36f, cy - U(9), tw, U(18)), nameUpper, UiKit.HeavyItalic, UiKit.Fit(nameUpper, UiKit.HeavyItalic, 12f, tw, 7.5f), UiKit.Fg);
            var tr = new Rect(tx - sl * 0.62f, cy + U(11.5f), tw, th);
            UiKit.Slant(tr, UiKit.PaperTrack);
            UiKit.Slant(new Rect(tr.x, tr.y, Mathf.Max(tsl * 2f, tr.width * Mathf.Clamp01(frac)), th), bar);
        }
        UiKit.PopAlpha();
        if (locked) { float g = U(10); UiKit.Glyph(wide ? new Rect(tx - sl * 0.2f + tw - g, cy - U(16), g, g) : new Rect(r.xMax - sl * 0.25f - g - U(7), r.y + U(6), g, g), glyphLock, UiKit.InkSub); }
        UiKit.PopAlpha();
        return hit;
    }
}

public sealed partial class MenuUI
{
    // ================================================================== 4 car & team
    public const int StepTeam = 3;
    // by car class (CarConfig.ClassNames: 0 Premier, 1 Challenger, 2 Rookie); the cards show them the other way round
    // (no "Level 1 / 2 / 3" on them: Adi, Dec 12, "confusing if it is driver level or some other level")
    static readonly string[] LevelNum = { "P", "C", "R" }, LevelCap = { "Top class", "Middle class", "Entry class" };
    static readonly string[] LevelLock = { "Driver level 10", "Driver level 5", "" };
    static readonly string[] LevelSpec = { "1,000 hp  ·  350 km/h", "620 hp  ·  325 km/h", "380 hp  ·  295 km/h" };
    static readonly float[] LevelFrac = { 1f, 0.66f, 0.4f };
    static string[] levelName, ownName;
    const string KeyTeam = "team";
    const int TeamNoteKey = 0x7EA0;
    string teamLine = ""; int teamLineFor = int.MinValue; string teamNote = "";

    Choice DrawTeamStep(ref int map, ref int cls, ref int riv, float x0, float x1, float cTop, float bottom)
    {
        var ch = Choice.None;
        float W = x1 - x0;
        if (levelName == null)
        {
            levelName = new string[CarConfig.ClassNames.Length];
            for (int i = 0; i < levelName.Length; i++) levelName[i] = CarConfig.ClassNames[i].ToUpperInvariant();
            ownName = new string[Livery.Player.Length];
            for (int i = 0; i < ownName.Length; i++) ownName[i] = Livery.Player[i].name;
        }
        MenuProfile.Load();
        SetupStrings(map, riv);
        int qt = QuickTeam.Index, li = Livery.PlayerIndex;
        // the page shows what he drives as: his suit (and so the accent) follows the pick when a career left another on
        // (two int compares a frame; a change runs once)
        if (qt >= 0 ? PlayerSuit.TeamIndex != qt : (PlayerSuit.TeamIndex >= 0 || PlayerSuit.OwnIndex != li))
        {
            if (qt >= 0) PlayerSuit.SetTeam(qt); else PlayerSuit.SetOwn(li);
            TeamPicked();
        }
        if (TeamCard.ClassLocked(cls)) cls = TeamCard.ClassOpen(cls);   // (a class above his driver level: the fastest he may drive)
        if (teamLineFor != MenuProfile.Level)
        {
            teamLineFor = MenuProfile.Level;
            teamLine = "Your driver level: " + MenuProfile.Level + "  ·  faster cars and teams open as it rises";
        }

        // ---- the car level: lowest to highest, left to right
        float e0 = UiKit.Enter(KeyTeam, 0);
        UiKit.PushAlpha(e0);
        UiKit.Kicker(new Rect(x0, cTop - U(6), W * 0.4f, U(13)), "Car class", 8.6f);
        string cs = map == playgroundIdx ? "Free driving  ·  0-100  ·  top speed" : ctaSub;
        UiKit.Text(new Rect(x0 + W * 0.4f, cTop - U(7), W * 0.6f, U(14)), cs, UiKit.Heavy, UiKit.Fit(cs, UiKit.Heavy, 9.5f, W * 0.55f, 7.5f), UiKit.InkSub, TextAnchor.MiddleRight);
        UiKit.PopAlpha();
        float ly = cTop + U(10), lh = U(44), lg = U(8), n = levelName.Length, lw = (W - (n - 1) * lg) / n;
        for (int k = 0; k < levelName.Length; k++)
        {
            int c = levelName.Length - 1 - k;   // the class of the k-th card (Rookie first)
            bool cl = TeamCard.ClassLocked(c);
            if (TeamCard.Level(new Rect(x0 + k * (lw + lg), ly, lw, lh), LevelNum[c], LevelCap[c], levelName[c], LevelSpec[c], LevelFrac[c], c == cls, cl, LevelLock[c], 0x7E40 + c, UiKit.Enter(KeyTeam, 1 + k)) && c != cls)
            {
                if (!cl) cls = c;
                else { teamNote = CarConfig.ClassNames[c] + " opens at driver level " + TeamCard.ClassNeed(c) + "  ·  you are level " + MenuProfile.Level; UiKit.Mark(TeamNoteKey); }
            }
        }

        // ---- the team: his own colours, then the teams from the slowest to the fastest, six a row
        float ky = ly + lh + U(9);
        float e1 = UiKit.Enter(KeyTeam, 3);
        UiKit.PushAlpha(e1);
        UiKit.Kicker(new Rect(x0, ky, U(60), U(13)), "Team", 8.6f);
        bool note = UiKit.Since(TeamNoteKey) < 3.5f;
        string tl = note ? teamNote : teamLine;
        UiKit.Text(new Rect(x0 + U(60), ky, W - U(60), U(13)), tl, note ? UiKit.Semi : UiKit.Body, UiKit.Fit(tl, UiKit.Body, 9f, W - U(60), 7f), note ? UiKit.Fg : UiKit.InkSub, TextAnchor.MiddleRight);
        if (note) UiKit.Busy(0.2f);
        UiKit.PopAlpha();
        int cols = W >= U(720) ? 6 : 4;   // (a 16:9 or 4:3 screen: four a row, three short rows)
        int cards = TeamCard.Count + 1, rows = (cards + cols - 1) / cols;
        float gy = ky + U(17), gx = U(8), gyy = U(6), cw = (W - (cols - 1) * gx) / cols, chh = Mathf.Min(U(58), (bottom - gy - (rows - 1) * gyy) / rows);
        for (int k = 0; k < cards; k++)
        {
            int col = k % cols, row = k / cols;
            var r = new Rect(x0 + col * (cw + gx), gy + row * (chh + gyy), cw, chh);
            float e = UiKit.Enter(KeyTeam, 4 + col + row);
            if (k == 0)
            {
                // his own colours: a tap picks them; a tap when they are picked = the My Team page
                if (TeamCard.Draw(r, TeamCard.Own, Livery.Player[li], PlayerTeam.LabelUpper, qt < 0 ? "Edit name and car  \u203a" : ownName[li], 0, qt < 0, false, null, 0x7E80, e, Livery.Player.Length, li))
                {
                    if (qt < 0) { OpenMyTeam(Page.Play); return Choice.None; }   // (Adi, Dec 23: his team's name and car, MenuMyTeam.cs)
                    QuickTeam.Index = -1;
                    TeamPicked(); ch = Choice.Livery;   // (GameManager: its livery index, the suit, the car)
                }
                continue;
            }
            int t = TeamCard.ByPace(k - 1);
            bool locked = TeamCard.Locked(t);
            if (TeamCard.Draw(r, t, Livery.Teams[t], TeamCard.NameUpper(t), TeamCard.Mate(t), TeamCard.Strength(t), qt == t, locked, TeamCard.LockLine(t), 0x7E81 + t, e))
            {
                if (locked)
                {
                    teamNote = Livery.Teams[t].name + " opens at driver level " + TeamCard.NeedLevel(t) + "  ·  you are level " + MenuProfile.Level;
                    UiKit.Mark(TeamNoteKey);
                }
                else if (qt != t) { QuickTeam.Index = t; PlayerSuit.SetTeam(t); TeamPicked(); }
            }
        }
        return ch;
    }

    // a team or a livery was picked: the accent now, the studio's driver and car when they are up
    void TeamPicked() { accentFrame = -100; if (studio.Alive) restyleDue = true; }
}
