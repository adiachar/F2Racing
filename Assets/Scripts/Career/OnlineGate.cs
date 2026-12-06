// OnlineGate.cs — the Online mode's unlock rules. Adi, Dec 7: put the Online entry in the game now, with no backend;
// the backend comes later, once enough players use the game (the "F2Racing multiplayer plan" doc has the full plan).
//  * Online opens when all three hold: level >= 10, safety rating A (>= 75), driver rating D (>= 2,000 points).
//  * Once open it stays open while the safety rating is B or better (>= 60). Below that it locks again until all
//    three hold again; the gap stops it flipping open and shut after one bad race. Level never drops, and a driver
//    rating that later falls below D does not lock it.
//  * Saved in PlayerPrefs "onlineOpen": 0 never opened, 1 open, 2 locked again. Written only when it changes.
//  * No network yet (Live = false): an open Online says "coming soon". With a backend, Live becomes true.
// For the menus: call Refresh() on a menu frame (cheap: a few values compared; the strings are rebuilt only when one
// changed, so a steady frame allocates nothing), then read Open / Relocked / Status / Hint and, per rule r (0 level,
// 1 safety, 2 driver rating), Label[r], Value[r] ("7 / 10", "B 72 / A 75", "E 1,600 / D 2,000"), Met[r], Frac[r].
using UnityEngine;

public static class OnlineGate
{
    public const int NeedLevel = 10, NeedDr = 2000;        // level 10, driver rating D
    public const float NeedSr = 75f, KeepSr = 60f;         // opens at safety A, locks again below B
    public const string OpenKey = "onlineOpen";
    public static readonly bool Live = false;              // a backend exists (not yet)

    public const int RuleLevel = 0, RuleSafety = 1, RuleDr = 2, Rules = 3;
    public static readonly string[] Label = { "Level", "Safety", "Driver rating" };
    public static readonly string[] Value = { "1 / 10", "B 70 / A 75", "E 1,000 / D 2,000" };
    public static readonly bool[] Met = new bool[Rules];
    public static readonly float[] Frac = new float[Rules];  // 0..1, for the bars
    public static bool Open { get; private set; }
    public static bool Relocked { get; private set; }       // was open; the safety rating fell below B
    public static string Status = "Locked";                 // one word for a tile: "Locked" / "Coming soon" / "Open"
    public static string Hint = "Race to reach level 10";   // one line: what to do next
    // previews and screenshots only (never saved): -1 = the real state, 0 = show locked, 1 = show open
    public static int Force = -1;

    static readonly string SafetyNeed = " / " + Progression.Grades[1] + " " + Mathf.RoundToInt(NeedSr);
    static readonly string DrNeed = " / " + DriverRating.Grades[DriverRating.GradeOf(NeedDr)] + " " + DriverRating.Pts(NeedDr);
    static readonly string LevelNeed = " / " + NeedLevel;

    static bool loaded;
    static int saved, lastLevel = -1, lastDr = -1, lastForce = -2;
    static float lastSr = -1f, lastXpFrac = -1f;

    public static void Refresh()
    {
        MenuProfile.Load();
        if (!loaded) { loaded = true; saved = Mathf.Clamp(PlayerPrefs.GetInt(OpenKey, 0), 0, 2); }
        int level = MenuProfile.Level, dr = MenuProfile.Dr;
        float sr = MenuProfile.Sr, xpFrac = MenuProfile.XpFrac;
        if (level == lastLevel && dr == lastDr && sr == lastSr && xpFrac == lastXpFrac && Force == lastForce) return;
        lastLevel = level; lastDr = dr; lastSr = sr; lastXpFrac = xpFrac; lastForce = Force;

        Met[RuleLevel] = level >= NeedLevel;
        Met[RuleSafety] = sr >= NeedSr;
        Met[RuleDr] = dr >= NeedDr;
        Frac[RuleLevel] = Mathf.Clamp01((level - 1 + xpFrac) / (NeedLevel - 1));
        Frac[RuleSafety] = Mathf.Clamp01(sr / NeedSr);
        Frac[RuleDr] = Mathf.Clamp01(dr / (float)NeedDr);

        // the open state, with the gap between opening (A) and locking again (below B)
        int state = saved;
        if (state == 1) { if (sr < KeepSr) state = 2; }
        else if (Met[RuleLevel] && Met[RuleSafety] && Met[RuleDr]) state = 1;
        if (state != saved) { saved = state; PlayerPrefs.SetInt(OpenKey, state); PlayerPrefs.Save(); }
        Open = Force >= 0 ? Force == 1 : state == 1;
        Relocked = Force < 0 && state == 2;

        Value[RuleLevel] = level + LevelNeed;
        Value[RuleSafety] = Progression.Grades[Progression.GradeOf(sr)] + " " + Mathf.FloorToInt(sr) + SafetyNeed;
        Value[RuleDr] = DriverRating.Grades[DriverRating.GradeOf(dr)] + " " + DriverRating.Pts(dr) + DrNeed;

        Status = Open ? (Live ? "Open" : "Coming soon") : "Locked";
        if (Open) Hint = Live ? "Find a race against real drivers" : "You're in. Online races are coming soon.";
        else if (Relocked && !Met[RuleSafety]) Hint = "Safety fell below B. Race clean to reach A again.";
        else
        {
            // the missing rule closest to done
            int best = -1;
            for (int r = 0; r < Rules; r++) if (!Met[r] && (best < 0 || Frac[r] > Frac[best])) best = r;
            Hint = best == RuleLevel ? "Race to reach level " + NeedLevel
                 : best == RuleSafety ? "Race clean to reach safety A"
                 : best == RuleDr ? "Beat rivals to reach driver rating D"
                 : "Online opens after your next race";
        }
    }
}
