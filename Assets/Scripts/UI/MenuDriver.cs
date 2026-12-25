// MenuDriver.cs — the Driver page of the front end (MenuUI), and the player's profile (MenuProfile).
//  * "F · Soft dark" look (UiKit.cs), the masthead with DRIVER lit. Left: the same driver block as Home (the number in
//    heavy italic with a thin accent bar, the name, LEVEL with a thin line, the two ratings as quiet type);
//    centre: the 3D driver (MenuStudio.cs; drag to turn him); right: the editable profile: name (a text field on a grey
//    slanted plate; the phone's keyboard opens), number 1-99 and country (‹ value › with black slanted arrow blocks),
//    level with its black XP line, then GT-style the two ratings side by side, worst to best: driver rating E D C B A A+
//    with its points, safety rating S1 .. S6 with its score, the current grade a black slanted chip. At the bottom:
//    Back (a link) and the career stats.
//  * the driver block (Home and Driver) ends in the two ratings: a grey caption, the grade in heavy italic and the
//    value, split by a hairline (RatingStat).
// MenuProfile keeps the profile in PlayerPrefs: drvName, drvNum, drvCountry, drvRaces, drvWins, drvPodiums,
// drvPoles, drvXp (total), drvSr (safety rating 0-100), drvDr (driver rating points, DriverRating.cs). Races, XP and
// the ratings are recorded when the results
// page opens (MenuUI.ShowResults, with the race's tally from GameManagerProgress.cs; rules in Progression.cs), poles
// when qualifying ends (SeasonUI.ShowQuali; their XP comes with the race). The strings shown are rebuilt when a value
// changes.
using FormulaSim;
using UnityEngine;

public static class MenuProfile
{
    public static readonly string[] Countries =
    {
        "—", "Argentina", "Australia", "Austria", "Belgium", "Brazil", "Canada", "China", "Denmark", "Finland", "France",
        "Germany", "Great Britain", "Ireland", "Italy", "Japan", "Mexico", "Monaco", "Netherlands", "New Zealand", "Norway",
        "Poland", "Portugal", "South Africa", "Spain", "Sweden", "Switzerland", "Thailand", "United States",
        // appended (saved indices stay valid): more countries, typed or stepped to on the first-launch page
        "India", "Indonesia", "Malaysia", "Singapore", "South Korea", "Vietnam", "Philippines", "Pakistan", "Bangladesh", "Sri Lanka", "Nepal",
        "United Arab Emirates", "Saudi Arabia", "Qatar", "Turkey", "Egypt", "Nigeria", "Kenya", "Chile", "Colombia", "Peru", "Czechia", "Hungary", "Greece", "Romania", "Ukraine",
    };
    // ISO 3166-1 codes in the same order (the multiplayer account keeps the country as a code: Mp.Account.Country)
    static readonly string[] IsoCodes =
    {
        "", "AR", "AU", "AT", "BE", "BR", "CA", "CN", "DK", "FI", "FR", "DE", "GB", "IE", "IT", "JP", "MX", "MC", "NL", "NZ", "NO",
        "PL", "PT", "ZA", "ES", "SE", "CH", "TH", "US",
        "IN", "ID", "MY", "SG", "KR", "VN", "PH", "PK", "BD", "LK", "NP",
        "AE", "SA", "QA", "TR", "EG", "NG", "KE", "CL", "CO", "PE", "CZ", "HU", "GR", "RO", "UA",
    };
    public static string Iso(int c) => c > 0 && c < IsoCodes.Length ? IsoCodes[c] : "";
    public static int CountryOf(string cc) { if (!string.IsNullOrEmpty(cc)) for (int i = 1; i < IsoCodes.Length; i++) if (IsoCodes[i] == cc) return i; return 0; }
    static bool loaded;
    public static bool HasName = true;   // a name was typed (false while the field is empty: shown as "Driver")
    public static string Name = "Driver", NumStr = "1", LevelStr = "Level 1", XpStr = "0 / 250 XP", SrStr = "70";
    public static string RacesStr = "0", WinsStr = "0", PodiumsStr = "0", PolesStr = "0";
    public static int Num = 1, Country, Races, Wins, Podiums, Poles, Xp, Level = 1, Grade = 1;
    public static float XpFrac, Sr = Progression.SrStart, SrFrac;
    // driver rating (DriverRating.cs): points, grade (0 E .. 5 A+), share of the way to the next grade, "12,450"
    public static int Dr = DriverRating.Start, DrGrade;
    public static float DrFrac;
    public static string DrStr = "1,000";
    public static string Safety => Progression.Grades[Grade];   // the grade name (S6 .. S1)
    public static RaceProgress Pending;  // GameManager (FinishRace): the race just finished, applied by RecordRace
    public static RaceOutcome Last;      // the last race's XP and safety change (results page)
    public static bool PolePending;      // pole in the qualifying just run: its XP comes with the race from pole
    public static float XpMult = 1f;     // the difficulty's XP multiplier (CareerDifficulty.cs; GameManager sets it at session start)
    public static bool RoomRace;         // the race is a multiplayer room's (GameManager.ProgressBegin): the room's server gives
                                         // its XP (MpUnity XpEarned), so no race XP and no driver rating here (Dec 17, Adi)

    public static void Load()
    {
        if (loaded) return; loaded = true;
        Name = PlayerPrefs.GetString("drvName", "Driver");
        HasName = !string.IsNullOrEmpty(Name);
        if (!HasName) Name = "Driver";
        Num = Mathf.Clamp(PlayerPrefs.GetInt("drvNum", 1), 1, 99);
        Country = Mathf.Clamp(PlayerPrefs.GetInt("drvCountry", 0), 0, Countries.Length - 1);
        Races = PlayerPrefs.GetInt("drvRaces", 0); Wins = PlayerPrefs.GetInt("drvWins", 0);
        Podiums = PlayerPrefs.GetInt("drvPodiums", 0); Poles = PlayerPrefs.GetInt("drvPoles", 0); Xp = Mathf.Max(0, PlayerPrefs.GetInt("drvXp", 0));
        Sr = Mathf.Clamp(PlayerPrefs.GetFloat("drvSr", Progression.SrStart), 0f, 100f);
        Dr = Mathf.Clamp(PlayerPrefs.GetInt("drvDr", DriverRating.Start), 0, DriverRating.Max);
        Build();
    }
    static void Build()
    {
        NumStr = Num.ToString();
        Level = Progression.LevelOf(Xp); XpFrac = Progression.FracOf(Xp);
        LevelStr = Progression.LevelNames[Level];
        XpStr = Level >= Progression.MaxLevel ? "Max level" : (Xp - Progression.StartOf(Level)) + " / " + Progression.Need(Level) + " XP";
        Grade = Progression.GradeOf(Sr); SrStr = Mathf.RoundToInt(Sr).ToString(); SrFrac = Progression.GradeFrac(Sr);
        DrGrade = DriverRating.GradeOf(Dr); DrFrac = DriverRating.FracOf(Dr); DrStr = DriverRating.Pts(Dr);
        RacesStr = Races.ToString(); WinsStr = Wins.ToString(); PodiumsStr = Podiums.ToString(); PolesStr = Poles.ToString();
    }

    // typed text as it is: an empty name is kept while typing and shown as "Driver"
    public static void SetName(string s)
    {
        Load();
        if (s == null) s = "";
        PlayerPrefs.SetString("drvName", s);
        HasName = s.Length > 0;
        Name = HasName ? s : "Driver";
        SuitName.Changed();   // the suit's name patches (People/SuitName.cs): redrawn only when the words differ
    }
    public static string Typed => PlayerPrefs.GetString("drvName", "Driver");
    public static void SetNum(int n) { Load(); Num = Mathf.Clamp(n, 1, 99); PlayerPrefs.SetInt("drvNum", Num); Build(); SuitName.Changed(); }
    public static void SetCountry(int c) { Load(); Country = Mathf.Clamp(c, 0, Countries.Length - 1); PlayerPrefs.SetInt("drvCountry", Country); }

    // a race finished (pos 1-based of cars; fastest = the player set the race's fastest lap): career stats, XP from
    // the race (Pending: laps, overtakes, clean laps; Progression.cs has the numbers), the safety rating and the
    // driver rating (rows: the result in finishing order with each car's DR and grid slot; laps: the race length)
    public static void RecordRace(int pos, int cars, bool fastest, MenuUI.Row[] rows = null, int raceLaps = 1)
    {
        Load();
        var rp = Pending; Pending = null;
        Races++;
        bool dnf = false; // retired (RaceRetire.cs): no finish, place or fastest-lap XP, no win / podium; DR with the quit cost (DriverRating.Race)
        if (rows != null) for (int i = 0; i < rows.Length; i++) if (rows[i].player) dnf = rows[i].dnf;
        bool field = cars > 1;
        if (field && pos == 1 && !dnf) Wins++;
        if (field && pos <= 3 && !dnf) Podiums++;
        var o = new RaceOutcome { xpBefore = Xp, levelBefore = Level, srBefore = Sr, gradeBefore = Grade };

        // ---- XP: (label, value) sources, the biggest three are listed
        int laps = rp != null ? rp.laps : 0, ot = rp != null ? Mathf.Min(rp.overtakes, Progression.MaxOvertakes) : 0, cl = rp != null ? rp.cleanLaps : 0;
        int xPos = field && !dnf ? Mathf.Max(0, cars - pos) * Progression.XpPerPlace + (pos == 1 ? Progression.XpWin : pos <= 3 ? Progression.XpPodium : 0) : 0;
        bool pole = PolePending && field && rp != null && rp.fromPole; PolePending = false;
        var names = new[] { "Finish", "Position", "Laps", "Overtakes", "Clean laps", "Pole", "Fastest lap" };
        var vals = new[] { dnf ? 0 : Progression.XpFinish, xPos, laps * Progression.XpPerLap, ot * Progression.XpOvertake, cl * Progression.XpCleanLap,
                           pole ? Progression.XpPole : 0, field && fastest && !dnf ? Progression.XpFastest : 0 };
        // the race's length scales everything but the per-lap XP (finish, place, win / podium, overtakes, pole, fastest lap), so a sprint pays
        // about as much a minute as a long race; racing alone pays half (Progression.LengthXp / SoloXp)
        float lenK = Progression.LengthXp(raceLaps);
        for (int i = 0; i < vals.Length; i++) if (i != 2 && i != 4) vals[i] = Mathf.RoundToInt(vals[i] * lenK);
        if (!field) for (int i = 0; i < vals.Length; i++) vals[i] = Mathf.RoundToInt(vals[i] * Progression.SoloXp);
        if (RoomRace) for (int i = 0; i < vals.Length; i++) vals[i] = 0;   // the room's server gives this race's XP
        int gain = 0; foreach (int v in vals) gain += v;
        int raw = gain; gain = Progression.WithDifficulty(gain, XpMult); // harder difficulty = more XP
        Xp += gain;
        o.xpGain = gain; o.xpAfter = Xp; o.xpGainStr = "+" + gain + " XP";
        var sb = new System.Text.StringBuilder();
        var used = new bool[vals.Length];
        for (int k = 0; k < 3; k++)
        {
            int best = -1; for (int i = 0; i < vals.Length; i++) if (!used[i] && vals[i] > 0 && (best < 0 || vals[i] > vals[best])) best = i;
            if (best < 0) break;
            used[best] = true;
            if (sb.Length > 0) sb.Append("  \u00b7  ");
            sb.Append(names[best]).Append(" +").Append(vals[best]);
        }
        if (gain != raw) { if (sb.Length > 0) sb.Append("  \u00b7  "); sb.Append(Difficulty.XpLabel(XpMult)); }
        if (RoomRace) sb.Append("XP from the room's results");
        else if (!field) { if (sb.Length > 0) sb.Append("  \u00b7  "); sb.Append("Alone: half XP"); }
        o.xpDetail = sb.ToString();

        // ---- safety rating: the race's own tally (a clean-race pull at the flag is in it already)
        if (rp != null) Sr = Mathf.Clamp(rp.sr, 0f, 100f);
        o.srAfter = Sr;
        Save();
        o.levelAfter = Level; o.gradeAfter = Grade;
        o.xpAfterStr = XpStr;
        o.srBeforeStr = Mathf.RoundToInt(o.srBefore).ToString(); o.srAfterStr = SrStr;
        o.srDelta = Mathf.RoundToInt(o.srAfter) - Mathf.RoundToInt(o.srBefore);
        o.srDeltaStr = o.srDelta > 0 ? "+" + o.srDelta : o.srDelta < 0 ? "\u2013" + (-o.srDelta) : "\u00b10";
        Reasons(o, rp);
        if (!RoomRace) RateRace(o, rows, raceLaps);   // a room's drivers have no driver rating here: not rated
        Challenges.Record(pos, cars, fastest, dnf, rp, XpMult);   // daily / weekly challenges (Career/Challenges.cs)
        Last = o;
    }

    // the driver rating: an Elo against the field (DriverRating.Race); not rated without rivals
    static void RateRace(RaceOutcome o, MenuUI.Row[] rows, int laps)
    {
        o.drBefore = o.drAfter = Dr; o.drGradeBefore = o.drGradeAfter = DrGrade;
        if (!DriverRating.Race(Dr, rows, laps, out float d, out int beaten, out int avg)) return;
        o.drRated = true;
        Dr = DriverRating.Apply(Dr, d);
        Save();
        o.drAfter = Dr; o.drGradeAfter = DrGrade;
        o.drBeforeStr = DriverRating.Pts(o.drBefore); o.drAfterStr = DrStr;
        o.drDelta = o.drAfter - o.drBefore;
        o.drDeltaStr = o.drDelta > 0 ? "+" + DriverRating.Pts(o.drDelta) : o.drDelta < 0 ? "\u2013" + DriverRating.Pts(-o.drDelta) : "\u00b10";
        int n = rows.Length - 1;
        o.drNote = (beaten >= n ? "Beat all " + n : "Beat " + beaten + " of " + n) + "  \u00b7  field " + DriverRating.Grades[DriverRating.GradeOf(avg)];
    }

    // a race quit or restarted after lights out (GameManagerProgress.ProgressAbandon): DR as last, minus a bit more
    public static void CommitQuit(float dLevel)
    {
        Load();
        if (dLevel >= 0f) return;
        Dr = DriverRating.Apply(Dr, dLevel);
        Save();
    }

    // shot mode (DebugShots.cs dr=): the driver rating before the made-up finish
    public static void SetDr(int pts) { Load(); Dr = Mathf.Clamp(pts, 0, DriverRating.Max); Save(); }

    // up to three reasons for the safety change, the biggest first
    static void Reasons(RaceOutcome o, RaceProgress rp)
    {
        o.reasons = 0;
        if (rp == null) return;
        string X(string s, int n) => n > 1 ? s + "  \u00d7" + n : s;
        var lab = new[] { X("Clean sectors", rp.cleanSectors), "Clean race", X("Contact", rp.contacts), X("Ramming", rp.rams), X("Corner cutting", rp.cuts), X("Off track", rp.offTracks), X("Barrier", rp.barriers) };
        var val = new[] { rp.gainSectors, rp.gainClean, -rp.lossContact, -rp.lossRam, -rp.lossCut, -rp.lossOff, -rp.lossBarrier };
        var used = new bool[val.Length];
        for (int k = 0; k < 3; k++)
        {
            int best = -1;
            for (int i = 0; i < val.Length; i++) if (!used[i] && Mathf.Abs(val[i]) >= 0.05f && (best < 0 || Mathf.Abs(val[i]) > Mathf.Abs(val[best]))) best = i;
            if (best < 0) break;
            used[best] = true;
            o.reason[o.reasons] = lab[best]; o.reasonVal[o.reasons] = Progression.Signed(val[best]); o.reasonGood[o.reasons] = val[best] > 0; o.reasons++;
        }
    }

    // an unfinished race (restart, leave): its safety penalties still count, its clean driving does not
    public static void CommitLoss(float loss)
    {
        Load();
        if (loss <= 0f) return;
        Sr = Mathf.Clamp(Sr - loss, 0f, 100f);
        Save();
    }

    // bonus XP outside a race result (career goals, Season.Record)
    public static void AddXp(int xp)
    {
        Load();
        if (xp <= 0) return;
        Xp += xp;
        Save();
    }

    public static void RecordPole()
    {
        Load();
        Poles++; PolePending = true;
        PlayerPrefs.SetInt("drvPoles", Poles);
        Build();
    }

    // debug (Settings > Game > Reset progress): XP, level, both ratings and career stats back to new
    public static void ResetProgress()
    {
        Load();
        Xp = 0; Sr = Progression.SrStart; Dr = DriverRating.Start; Races = Wins = Podiums = Poles = 0; Last = null; Pending = null; PolePending = false;
        Save();
    }

    static void Save()
    {
        PlayerPrefs.SetInt("drvRaces", Races); PlayerPrefs.SetInt("drvWins", Wins); PlayerPrefs.SetInt("drvPodiums", Podiums);
        PlayerPrefs.SetInt("drvPoles", Poles); PlayerPrefs.SetInt("drvXp", Xp); PlayerPrefs.SetFloat("drvSr", Sr);
        PlayerPrefs.SetInt("drvDr", Dr);
        PlayerPrefs.Save();
        Build();
    }
}

public sealed partial class MenuUI
{
    const string KeyDriver = "driver";
    GUIStyle nameStyle; int nameStyleH = -1; string nameTyped;

    // the driver block's strings: "01" and "LEVEL 3", rebuilt when the number or the level changes
    int num2For = -1, levelTagFor = -1; string num2 = "01", levelUp = "LEVEL 1";
    void DriverStrings()
    {
        MenuProfile.Load();
        if (num2For != MenuProfile.Num) { num2For = MenuProfile.Num; num2 = MenuProfile.Num.ToString("00"); }
        int lk = MenuProfile.Xp * 3 + MenuProfile.Level;
        if (levelTagFor != lk || levelUp == null) { levelTagFor = lk; levelUp = MenuProfile.LevelStr.ToUpperInvariant(); }
    }

    // the driver rating's step inside its grade as pips (III = 1 lit, II = 2, I = 3; none at the top grade, Legend)
    internal static int DrPips() => MenuProfile.DrGrade >= DriverRating.Grades.Length - 1 ? -1 : MenuProfile.DrFrac < 1f / 3f ? 1 : MenuProfile.DrFrac < 2f / 3f ? 2 : 3;
    internal static int SafetyPips() => MenuProfile.Grade == 0 ? 3 : MenuProfile.SrFrac < 1f / 3f ? 1 : MenuProfile.SrFrac < 2f / 3f ? 2 : 3;
    internal static int SrCell() => UiKit.BadgeSr + 5 - MenuProfile.Grade;   // (Progression.Grades runs S6 .. S1)

    // the driver's rank name (Rookie, Club, Contender, Pro, Elite, Legend; III / II / I inside a grade) in place of
    // "Driver rating" above the grade and DR: rebuilt only when the rating changes
    static readonly string[] RankBase = { "Rookie", "Club", "Contender", "Pro", "Elite", "Legend" }, RankDivs = { " III", " II", " I" };
    int rankKey = int.MinValue; string rankLabel = "Driver rating";
    string RankLabel()
    {
        int key = MenuProfile.Dr;
        if (key == rankKey) return rankLabel;
        rankKey = key;
        int g = Mathf.Clamp(MenuProfile.DrGrade, 0, RankBase.Length - 1), d = MenuProfile.DrFrac < 1f / 3f ? 0 : MenuProfile.DrFrac < 2f / 3f ? 1 : 2;
        rankLabel = g >= RankBase.Length - 1 ? RankBase[g] : RankBase[g] + RankDivs[d];
        return rankLabel;
    }

    bool cardHit;   // the card strip was tapped (DriverBlock on Home)
    bool DriverBlock(Rect block, float y0, bool tap)
    {
        float pd = 0f;
        // Home: the block's tap ends above the card strip (the first Press to see a tap uses it)
        bool hit = tap && UiKit.Press(new Rect(block.x, block.y, block.width, y0 + U(206) - block.y), true, out pd);
        DriverStrings();
        float lw = block.width, x = block.x;
        Color ink = Color.Lerp(UiKit.Fg, UiKit.InkSub, pd);
        UiKit.BigNumberBar(new Rect(x - U(3), y0 + U(58), lw, U(96)), num2, 84f, ink, UiKit.Team, 0.62f);
        string nm = UiKit.Upper(MenuProfile.Name);
        UiKit.Text(new Rect(x, y0 + U(150), lw, U(30)), nm, UiKit.HeavyItalic, UiKit.Fit(nm, UiKit.HeavyItalic, 23f, lw - U(6), 13f), ink);
        // Driver already shows XP and both ratings in the profile column.
        if (!tap) return false;
        // the level: LEVEL n, a thin line, the XP
        float ly = y0 + U(186), lvw = UiKit.Width(levelUp, UiKit.Heavy, 9.4f);
        UiKit.Text(new Rect(x + U(1), ly, lvw + U(4), U(16)), levelUp, UiKit.Heavy, 9.4f, UiKit.Fg);
        float mx = x + U(1) + lvw + U(8), mw = Mathf.Min(U(87), lw * 0.34f);
        UiKit.Meter(new Rect(mx, ly + U(6.5f), mw, Mathf.Max(2f, Mathf.Round(U(3f)))), MenuProfile.XpFrac);
        UiKit.Text(new Rect(mx + mw + U(8), ly, lw - (mx + mw + U(8) - x), U(16)), MenuProfile.XpStr, UiKit.Medium, UiKit.Fit(MenuProfile.XpStr, UiKit.Medium, 9.4f, lw - (mx + mw + U(8) - x), 7f), UiKit.InkSub);
        cardHit = CardStrip(new Rect(x, y0 + U(210), Mathf.Min(lw, U(250)), U(52)));
        return hit;
    }

    // ================================================================== driver
    // (Dec 25, Adi: the Earth menu's family) the driver stands in the middle, big, and turns on a drag. Left: the name
    // in big type, the level with its line, the two ratings as plates with their badges (a tap: the Badges page).
    // Right: his sections as plates (card, helmet, wardrobe, badges). Bottom: back in its fixed place and the career
    // numbers on one bar. The name, number and country are edited on the Driver card page (MenuCard.cs).
    static readonly int GlyphUser = UiKit.GlyphIndex("user"), GlyphHelmet = UiKit.GlyphIndex("helmet"), GlyphSuit = UiKit.GlyphIndex("suit"), GlyphTrophy = UiKit.GlyphIndex("trophy");
    static readonly string[] SecTitle = { "DRIVER CARD", "HELMET", "WARDROBE", "BADGES" }, SecSub = { "Name, number, flag", "Designs and colours", "Suit, gloves and boots", "Driver, safety, ranked" };
    static readonly int[] SecGlyph = { GlyphUser, GlyphHelmet, GlyphSuit, GlyphTrophy };
    static readonly string[] StatCap = { "Races", "Wins", "Podiums", "Poles" };
    int carKickFor = -1; string carKick = "Car 01";
    void DrawDriverPage()
    {
        MenuProfile.Load();
        DriverStrings();
        if (carKickFor != MenuProfile.Num) { carKickFor = MenuProfile.Num; carKick = "Car " + num2; }
        // no page fill: the studio camera clears to the page colour and the driver stands in the middle
        var f = Masthead(UiKit.NavDriver);
        float since = UiKit.Since(KeyNav);
        if (since < 2.6f) UiKit.Busy(0.1f);
        float top = f.safe.y, x0 = f.x0 + U(14), x1 = f.x1 - U(14), W = x1 - x0;
        float bh = U(52), by = f.bottom - U(38) - bh, sq = U(44), gap = U(8);
        float lw = Mathf.Min(U(270), W * 0.31f), PW = Mathf.Min(U(236), W * 0.28f);
        studio.Spin(new Rect(x0 + lw + U(8), f.head + U(4), W - lw - PW - U(16), by - U(8) - f.head));
        studio.DriverFx = 0.5f * (x0 + lw + x1 - PW) / Mathf.Max(1f, Screen.width);   // in the middle of the open space

        // ---- left: who he is
        float e0 = ChIn(since, 0);
        UiKit.PushAlpha(e0);
        float y = top + U(70) + (1f - e0) * U(12);
        UiKit.Text(new Rect(x0, y, lw, U(16)), carKick, UiKit.Semi, 11.5f, UiKit.InkSub);
        string nm = UiKit.Upper(MenuProfile.Name);
        UiKit.Text(new Rect(x0 - U(2), y + U(18), lw + U(4), U(50)), nm, UiKit.HeavyItalic, UiKit.Fit(nm, UiKit.HeavyItalic, 40f, lw, 16f), UiKit.Fg);
        UiKit.PopAlpha();
        float e1 = ChIn(since, 1);
        UiKit.PushAlpha(e1);
        y = top + U(146) + (1f - e1) * U(12);
        UiKit.Text(new Rect(x0, y, lw * 0.5f, U(20)), levelUp, UiKit.HeavyItalic, 14f, UiKit.Fg);
        UiKit.Text(new Rect(x0, y + U(2), lw, U(18)), MenuProfile.XpStr, UiKit.Semi, 9.6f, UiKit.InkSub, TextAnchor.MiddleRight);
        UiKit.Meter(new Rect(x0, y + U(24), lw, Mathf.Max(2f, Mathf.Round(U(4f)))), MenuProfile.XpFrac * UiKit.EaseOut((since - 0.6f) / 0.9f), CardGold);
        UiKit.PopAlpha();
        float half = (lw - gap) * 0.5f, ry = top + U(186), rh = Mathf.Min(U(66), by - U(12) - ry);
        bool badges = false;
        for (int i = 0; i < 2; i++)
        {
            float er = ChIn(since, 2 + i);
            UiKit.PushAlpha(er);
            var rr = UiKit.Rise(new Rect(x0 + i * (half + gap), ry, half, rh), er, 14f);
            badges |= i == 0 ? RatingPlate(rr, "Driver rating", RankLabel(), UiKit.BadgeDr + MenuProfile.DrGrade, DrPips(), MenuProfile.DrFrac, since)
                             : RatingPlate(rr, "Safety rating", MenuProfile.Safety, SrCell(), SafetyPips(), MenuProfile.SrFrac, since);
            UiKit.PopAlpha();
        }
        if (badges) GoPage(Page.Badges);

        // ---- right: his sections
        float sh = Mathf.Min(U(48), (by - U(12) - (top + U(74)) - 3f * gap) / 4f);
        for (int i = 0; i < 4; i++)
        {
            float es = ChIn(since, 2 + i);
            UiKit.PushAlpha(es);
            bool hit = SectionPlate(UiKit.Rise(new Rect(x1 - PW, top + U(74) + i * (sh + gap), PW, sh), es, 14f), SecGlyph[i], SecTitle[i], SecSub[i]);
            UiKit.PopAlpha();
            if (!hit) continue;
            if (i == 0) { cardFromDriver = true; GoPage(Page.Card); }
            else if (i == 1) GoPage(Page.Helmet);
            else if (i == 2) { revisitKit = true; custCat = CatGloves; custCatT = Time.unscaledTime; GoPage(Page.Customize); }
            else GoPage(Page.Badges);
        }

        // ---- bottom: back in its fixed place, the career numbers on one bar
        float eb = ChIn(since, 5);
        UiKit.PushAlpha(eb);
        if (EarthHome.Square(new Rect(x0, by + (bh - sq) * 0.5f, sq, sq), UiKit.IconBack)) Back();
        var bar = UiKit.Rise(new Rect(x0 + sq + gap, by, W - sq - gap, bh), eb, 16f);
        if (Event.current.type == EventType.Repaint)
        {
            UiKit.Shadow(bar, 0f, 10f, 0.45f, 5f);
            EarthHome.Plate(bar);
            float cw = bar.width / 4f;
            for (int i = 0; i < 4; i++)
            {
                var c = new Rect(bar.x + i * cw, bar.y, cw, bar.height);
                if (i > 0) UiKit.Rect(new Rect(c.x, c.y + U(12), UiKit.HairPx, c.height - U(24)), UiKit.A(Color.white, 0.10f));
                string v = i == 0 ? MenuProfile.RacesStr : i == 1 ? MenuProfile.WinsStr : i == 2 ? MenuProfile.PodiumsStr : MenuProfile.PolesStr;
                float vw = UiKit.Width(v, UiKit.HeavyItalic, 20f);
                UiKit.Text(new Rect(c.x + U(16), c.y, vw + U(6), c.height), v, UiKit.HeavyItalic, 20f, UiKit.Fg);
                UiKit.Text(new Rect(c.x + U(16) + vw + U(10), c.y + U(2), cw - vw - U(30), c.height), StatCap[i], UiKit.Semi, 10f, UiKit.InkSub);
            }
        }
        UiKit.PopAlpha();
    }

    // one rating as a plate: its badge, the caption, the grade's name and the line to the next grade. True when tapped.
    static bool RatingPlate(Rect r, string cap, string val, int cell, int pips, float frac, float since)
    {
        bool tap = UiKit.Press(r, true, out float pr);
        if (Event.current.type != EventType.Repaint) return tap;
        EarthHome.Plate(r);
        if (pr > 0.01f) UiKit.Rect(r, UiKit.A(Color.white, 0.05f * pr));
        float bs = Mathf.Min(U(44), r.height - U(12)), tx = r.x + bs + U(10), tw = r.xMax - U(10) - tx;
        UiKit.BadgeIdle(new Rect(r.x + U(5), r.center.y - bs * 0.5f, bs, bs), cell, pips, cell >= UiKit.BadgeSr ? 0.6f : 0.25f);
        UiKit.Text(new Rect(tx, r.center.y - U(24), tw, U(14)), cap, UiKit.Semi, UiKit.Fit(cap, UiKit.Semi, 8.8f, tw, 6.5f), UiKit.InkSub);
        UiKit.Text(new Rect(tx, r.center.y - U(11), tw, U(20)), val, UiKit.HeavyItalic, UiKit.Fit(val, UiKit.HeavyItalic, 14f, tw, 9f), UiKit.Fg);
        UiKit.Meter(new Rect(tx, r.center.y + U(14), tw, Mathf.Max(2f, Mathf.Round(U(3.5f)))), frac * UiKit.EaseOut((since - 0.8f) / 0.9f));
        return tap;
    }

    // a section of the driver as a plate: the icon in a tinted square, the title, a quiet line, the arrow. True when tapped.
    static bool SectionPlate(Rect r, int glyph, string title, string sub)
    {
        bool hit = UiKit.Press(r, true, out float p);
        if (Event.current.type != EventType.Repaint) return hit;
        EarthHome.Plate(r);
        if (p > 0.01f) UiKit.Rect(r, UiKit.A(Color.white, 0.05f * p));
        float b = Mathf.Min(U(32), r.height - U(12));
        var box = new Rect(r.x + U(9), r.center.y - b * 0.5f, b, b);
        UiKit.Rect(box, Color.Lerp(UiKit.A(UiKit.Team, 0.16f), UiKit.Team, p));
        UiKit.Glyph(UiKit.Scale(box, 0.62f), glyph, Color.Lerp(UiKit.Team, UiKit.OnColor(UiKit.Team), p));
        float tx = box.xMax + U(9), tw = r.xMax - U(26) - tx;
        UiKit.Text(new Rect(tx, r.center.y - U(15), tw, U(16)), title, UiKit.HeavyItalic, UiKit.Fit(title, UiKit.HeavyItalic, 12f, tw, 9f), UiKit.Fg);
        UiKit.Text(new Rect(tx, r.center.y + U(1), tw, U(13)), sub, UiKit.Body, UiKit.Fit(sub, UiKit.Body, 9.2f, tw, 7f), UiKit.InkSub);
        UiKit.Icon(new Rect(r.xMax - U(20), r.center.y - U(5), U(10), U(10)), UiKit.IconNext, UiKit.InkSub);
        if (p > 0.01f) UiKit.Rect(new Rect(r.x, r.yMax - U(2.5f), r.width * p, U(2.5f)), UiKit.Team);
        return hit;
    }

    // shot mode (DebugShots.cs menu=home|driver): open a menu page
    // DebugShots menu=welcome (1) | custom (2): the first-launch pages; custcat=0..4 (the kit's category), or on the welcome
    // page (builds without a server only): 0 nothing typed, 1 a name and a country, 3 the Driver page with a racing name
    internal static int ShotFirst, ShotCustCat;
    internal void ShotPage(bool driver)
    {
        if (ShotFirst == 1)
        {
            creditsDone = true; OpenWelcome();
            if (ShotCustCat >= 1) { MenuProfile.SetName(ShotCustCat == 1 ? "Adi" : "Speedy_Adi"); nameTyped = MenuProfile.Name; MenuProfile.SetCountry(29); }
            if (ShotCustCat >= 2) { lockedShot = true; GoPage(Page.Driver); }
            return;
        }
        if (ShotFirst > 0) { creditsDone = true; GoPage(Page.Customize); custCat = Mathf.Clamp(ShotCustCat, 0, CatCount - 1); return; }
        if (driver) GoPage(ShotBadgesFlag ? Page.Badges : ShotHelmetFlag ? Page.Helmet : Page.Driver); else GoHome();
    }
    internal void ShotSetup(bool more) { mode = ModeQuick; GoPlay(StepSetup, 1); setupMore = more; } // DebugShots menu=setup more=0|1
    internal void ShotPlay(int toStep, int m) { mode = Mathf.Clamp(m, 0, ModeNames.Length - 1); GoPlay(toStep, 1); } // DebugShots menu=mode|circuit
    internal bool shotHoldLoad;                                                     // DebugShots menu=loading: the page stays up, nothing is built
    internal void ShotLoading(int m, bool qualifying) { mode = Mathf.Clamp(m, 0, ModeNames.Length - 1); BeginLoading(false, qualifying); shotHoldLoad = true; }

    // a career number (caption over a big italic value) placed to the left of x, centred on y; returns the next x
    // the name: an IMGUI text field (the on-screen keyboard opens on a phone) on a grey slanted plate (white with a red
    // frame while typing)
    void NameField(Rect r, string hint = "Driver")
    {
        EnsureNameStyle();
        if (nameTyped == null) nameTyped = MenuProfile.Typed;
        NameFieldDraw(r, hint);
    }

    // one name everywhere (Adi, Dec 10: "is the name asked twice?"): signed in to multiplayer, the racing name (unique,
    // checked by the server, changed in Multiplayer) is the driver's name in races, on Home and on the Driver page, shown
    // read-only; offline, the name typed here (it fills the racing-name field when multiplayer is opened later)
    bool lockedShot;   // screenshots: the read-only racing name without a server
    string racerName = ""; bool racerDue = true; Page racerPage = (Page)(-1);
    bool NameLocked => lockedShot || racerName.Length > 0;

    // each menu frame: the racer's name read again on a page change or after the multiplayer screens (racerDue), and put in
    // the profile when it differs (otherwise an int and a string compare, no allocation)
    void SyncAccount()
    {
        if (page != racerPage) { racerPage = page; racerDue = true; }
        if (racerDue) { racerDue = false; racerName = MpMenu.RacerName(); if (racerName.Length > 0) MpMenu.CountryChanged(); } // (and the two countries made one)
        if (racerName.Length > 0 && racerName != MenuProfile.Name) { MenuProfile.SetName(racerName); nameTyped = racerName; PlayerPrefs.Save(); }
    }

    // the racing name, read-only: the name and a lock (it changes in Multiplayer)
    static readonly int GlyphLock = UiKit.GlyphIndex("lockc");
    void LockedName(Rect r)
    {
        UiKit.Slant(r, UiKit.Chip);
        float sk = UiKit.SlantW(r.height), x = r.x + sk + U(8), right = r.xMax - sk - U(8), g = U(15);
        UiKit.Glyph(new Rect(right - g, r.center.y - g * 0.5f, g, g), GlyphLock, UiKit.InkMuted);
        UiKit.Text(new Rect(x, r.y, right - g - U(6) - x, r.height), MenuProfile.Name, UiKit.HeavyItalic, 15f, UiKit.Fg);
    }
    void EnsureNameStyle()
    {
        if (nameStyle == null || nameStyleH != Screen.height)
        {
            nameStyleH = Screen.height;
            nameStyle = new GUIStyle(GUI.skin.textField)
            {
                font = UiKit.HeavyItalic, fontSize = Mathf.Max(8, Mathf.RoundToInt(U(15))), alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0), border = new RectOffset(0, 0, 0, 0),
                clipping = TextClipping.Clip, wordWrap = false,
            };
            nameStyle.normal.background = null; nameStyle.hover.background = null; nameStyle.focused.background = null; nameStyle.active.background = null;
            nameStyle.onNormal.background = null; nameStyle.onHover.background = null; nameStyle.onFocused.background = null; nameStyle.onActive.background = null;
            nameStyle.normal.textColor = nameStyle.hover.textColor = nameStyle.focused.textColor = nameStyle.active.textColor = UiKit.Fg;
            GUI.skin.settings.cursorColor = UiKit.Red;
            GUI.skin.settings.selectionColor = UiKit.A(UiKit.Red, 0.25f);
        }
    }
    void NameFieldDraw(Rect r, string hint)
    {
        bool focused = GUIUtility.keyboardControl != 0; // the only keyboard control on the page (no per-frame string)
        if (focused) UiKit.SlantFrame(r, UiKit.Red, UiKit.Paper, Mathf.Max(2f, Mathf.Round(U(1.4f))));
        else UiKit.Slant(r, UiKit.Chip);
        float sk = UiKit.SlantW(r.height);
        var fr = new Rect(r.x + sk + U(8), r.y, r.width - 2f * sk - U(12), r.height);
        string s = GUI.TextField(fr, nameTyped, 16, nameStyle);
        if (s != nameTyped) { nameTyped = s; MenuProfile.SetName(s.Trim()); }
        if (!focused && nameTyped.Length == 0) UiKit.Text(fr, hint, UiKit.HeavyItalic, 15f, UiKit.InkMuted);
    }
}
