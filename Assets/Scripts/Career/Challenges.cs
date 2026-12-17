// Challenges.cs — daily and weekly challenges (the CHALLENGES tab, UI/MenuChallenges.cs).
//  * Three daily and three weekly challenges. Which ones is decided by the date alone (a seeded pick), so every player gets the
//    same set on the same day and nothing needs a server; the size of each (how many cars to pass, how many races) follows the
//    driver level when the day starts (tier 0 below level 5, 1 below 15, 2 above). Days roll over at local midnight, weeks on
//    Monday (2024-01-01 was a Monday).
//  * Only a race against rivals counts (MenuProfile.RecordRace calls Record); practice, time trials and a retirement give nothing.
//  * Reward: XP (MenuProfile.AddXp) when the challenge is claimed, plus a streak bonus of 2 % per day (up to 5 days) on the day's
//    claim. The streak counts the days on which a daily challenge was finished; one missed day is forgiven (a rest day), two end
//    it (Yu-kai Chou: design streaks for recovery, cap their pressure).
//  * Saved (Docs/SAVE-KEYS.md): chDay (= day * 4 + tier), chDpool (the day's pool), chDp (the three progress counts, 8 bits
//    each), chDm (claimed bits); chWeek, chWpool, chWp, chWm (the same for the week); chStreak, chStreakDay.
// Nothing here runs per frame except Refresh (a date compare); strings are built when the set or a number changes.
using System;
using UnityEngine;

public static class Challenges
{
    public const int Count = 3;
    // the kinds: what one finished race adds
    const int KOvertake = 0, KClean = 1, KPodium = 2, KFinish = 3, KWin = 4, KFastest = 5, KCleanLaps = 6, KHardWin = 7, Kinds = 8;
    static readonly int[] DailyPool = { KOvertake, KClean, KPodium, KFinish, KFastest, KCleanLaps }, DailyPoolWin = { KOvertake, KClean, KPodium, KFinish, KFastest, KCleanLaps, KWin };
    static readonly int[] WeeklyPool = { KOvertake, KClean, KPodium, KFinish, KWin, KFastest, KCleanLaps }, WeeklyPoolHard = { KOvertake, KClean, KPodium, KFinish, KWin, KFastest, KCleanLaps, KHardWin };
    // targets per kind and tier
    static readonly int[][] DayTarget = { new[] { 3, 5, 8 }, new[] { 1, 1, 1 }, new[] { 1, 1, 1 }, new[] { 2, 2, 3 }, new[] { 1, 1, 1 }, new[] { 1, 1, 1 }, new[] { 3, 5, 8 }, new[] { 1, 1, 1 } };
    static readonly int[][] WeekTarget = { new[] { 10, 16, 25 }, new[] { 2, 3, 4 }, new[] { 2, 3, 4 }, new[] { 4, 6, 8 }, new[] { 1, 2, 3 }, new[] { 1, 2, 2 }, new[] { 10, 16, 25 }, new[] { 1, 1, 2 } };
    static readonly int[] DayXp = { 120, 180, 200, 100, 300, 250, 120, 0 }, WeekXp = { 500, 600, 700, 450, 800, 800, 500, 900 };
    static readonly DateTime Epoch = new DateTime(2024, 1, 1);

    public sealed class Item
    {
        public int kind, target, xp, prog; public bool claimed;
        public string title, sub, count, reward;
        public bool Done => prog >= target;
        public bool Claimable => Done && !claimed;
    }
    public static readonly Item[] Daily = { new Item(), new Item(), new Item() }, Weekly = { new Item(), new Item(), new Item() };

    public static bool HasReward { get { Refresh(); return rewardWaiting; } }
    public static int Streak { get { Refresh(); return streakShown; } }
    public static string StreakStr, StreakBonusStr, DailyLeft = "", WeeklyLeft = "", TodayStr = "";
    public static int DoneToday { get { Refresh(); return doneToday; } }

    static bool loaded, rewardWaiting; static int dayNum = -1, weekNum = -1, streakShown, doneToday, minuteKey = -1, streakStamp = int.MinValue;

    static int Today() => (int)(DateTime.Now.Date - Epoch).TotalDays;
    static int Tier() { int lv = MenuProfile.Level; return lv < 5 ? 0 : lv < 15 ? 1 : 2; }

    // the date compare: a new day or week builds a new set; the minute changes the countdown strings
    public static void Refresh()
    {
        int today = Today();
        if (!loaded || today != dayNum) { MenuProfile.Load(); NewDay(today); }
        long mk = DateTime.Now.Ticks / TimeSpan.TicksPerMinute;
        if ((int)mk != minuteKey) { minuteKey = (int)mk; Left(); }
    }

    static void NewDay(int today)
    {
        loaded = true; dayNum = today; weekNum = today / 7;
        // the day
        // (Dec 17: the list's pool is saved with the day / week, chDpool / chWpool, so passing level 3 or 5 mid-day no longer
        //  reshuffles the list under its saved progress and claimed marks; a save from before: the pool as it shows now)
        int saved = PlayerPrefs.GetInt("chDay", -1), tier, pool;
        if (saved >= 0 && saved / 4 == today) { tier = saved & 3; pool = PoolOf("chDpool", MenuProfile.Level >= 5); }
        else { tier = Tier(); pool = MenuProfile.Level >= 5 ? 1 : 0; PlayerPrefs.SetInt("chDay", today * 4 + tier); PlayerPrefs.SetInt("chDpool", pool); PlayerPrefs.SetInt("chDp", 0); PlayerPrefs.SetInt("chDm", 0); PlayerPrefs.Save(); }
        Build(Daily, false, today, tier, pool == 1, PlayerPrefs.GetInt("chDp", 0), PlayerPrefs.GetInt("chDm", 0));
        // the week
        saved = PlayerPrefs.GetInt("chWeek", -1);
        if (saved >= 0 && saved / 4 == weekNum) { tier = saved & 3; pool = PoolOf("chWpool", MenuProfile.Level >= 3); }
        else { tier = Tier(); pool = MenuProfile.Level >= 3 ? 1 : 0; PlayerPrefs.SetInt("chWeek", weekNum * 4 + tier); PlayerPrefs.SetInt("chWpool", pool); PlayerPrefs.SetInt("chWp", 0); PlayerPrefs.SetInt("chWm", 0); PlayerPrefs.Save(); }
        Build(Weekly, true, weekNum, tier, pool == 1, PlayerPrefs.GetInt("chWp", 0), PlayerPrefs.GetInt("chWm", 0));
        Totals();
        minuteKey = -1; // the countdown strings
    }

    // the saved pool of the running day / week (1 = the bigger pool); none saved yet (an older save): the pool shown now
    static int PoolOf(string key, bool now)
    {
        int p = PlayerPrefs.GetInt(key, -1);
        if (p < 0) { p = now ? 1 : 0; PlayerPrefs.SetInt(key, p); PlayerPrefs.Save(); }
        return p;
    }

    // the set for a day or week: three different kinds picked by a seeded shuffle of the pool
    static void Build(Item[] set, bool weekly, int seedNum, int tier, bool big, int packed, int mask)
    {
        int[] pool = weekly ? (big ? WeeklyPoolHard : WeeklyPool) : (big ? DailyPoolWin : DailyPool);
        var order = new int[pool.Length]; for (int i = 0; i < order.Length; i++) order[i] = i;
        uint s = (uint)(seedNum * 2654435761u + (weekly ? 7919u : 104729u));
        for (int i = order.Length - 1; i > 0; i--) { s = s * 1664525u + 1013904223u; int j = (int)((s >> 8) % (uint)(i + 1)); int t = order[i]; order[i] = order[j]; order[j] = t; }
        for (int i = 0; i < Count; i++)
        {
            var it = set[i]; it.kind = pool[order[i]];
            it.target = (weekly ? WeekTarget : DayTarget)[it.kind][tier]; it.xp = (weekly ? WeekXp : DayXp)[it.kind];
            it.prog = Mathf.Min(it.target, (packed >> (8 * i)) & 255); it.claimed = (mask & (1 << i)) != 0;
            Strings(it);
        }
    }

    static void Strings(Item it)
    {
        int n = it.target;
        switch (it.kind)
        {
            case KOvertake: it.title = "Overtake " + n + " cars"; it.sub = "In races against rivals"; break;
            case KClean: it.title = n == 1 ? "Finish a clean race" : "Finish " + n + " clean races"; it.sub = "No contact, no cutting"; break;
            case KPodium: it.title = n == 1 ? "Finish on the podium" : "Finish on the podium " + n + " times"; it.sub = "Top 3 against rivals"; break;
            case KFinish: it.title = "Finish " + n + " races"; it.sub = "Against rivals"; break;
            case KWin: it.title = n == 1 ? "Win a race" : "Win " + n + " races"; it.sub = "Against rivals"; break;
            case KFastest: it.title = n == 1 ? "Set the fastest lap of a race" : "Set the fastest lap in " + n + " races"; it.sub = "Against rivals"; break;
            case KCleanLaps: it.title = "Drive " + n + " clean laps"; it.sub = "Laps without contact or cutting"; break;
            default: it.title = n == 1 ? "Win a race on Hard or above" : "Win " + n + " races on Hard or above"; it.sub = "Hard, Pro or Master"; break;
        }
        it.count = it.prog + " / " + n;
        it.reward = "+" + it.xp + " XP";
    }

    static void Totals()
    {
        rewardWaiting = false; doneToday = 0;
        for (int i = 0; i < Count; i++)
        {
            if (Daily[i].Claimable || Weekly[i].Claimable) rewardWaiting = true;
            if (Daily[i].Done) doneToday++;
        }
        int sd = PlayerPrefs.GetInt("chStreakDay", int.MinValue), st = PlayerPrefs.GetInt("chStreak", 0);
        streakShown = sd >= dayNum - 2 ? st : 0;   // (a rest day keeps it)
        StreakStr = streakShown == 1 ? "1 day" : streakShown + " days";
        StreakBonusStr = StreakPct > 0 ? "+" + StreakPct + "% XP" : "";
        TodayStr = doneToday >= Count ? "All done" : doneToday + " / " + Count;
    }
    public static int StreakPct => Mathf.Min(streakShown, 5) * 2;

    static void Left()
    {
        var now = DateTime.Now; int m = (int)((now.Date.AddDays(1) - now).TotalMinutes);
        DailyLeft = "resets in " + (m / 60) + " h " + (m % 60) + " m";
        int wm = (int)((Epoch.AddDays((weekNum + 1) * 7) - now).TotalMinutes), d = wm / 1440, h = wm / 60 % 24;
        WeeklyLeft = d > 0 ? "resets in " + d + " d " + h + " h" : "resets in " + h + " h " + (wm % 60) + " m";
    }

    // a race finished (MenuProfile.RecordRace): pos 1-based, cars including the player's; rp the race's tally (null in a shot)
    public static void Record(int pos, int cars, bool fastest, bool dnf, RaceProgress rp, float xpMult)
    {
        if (cars < 2 || dnf) return;
        Refresh();
        int ot = rp != null ? rp.overtakes : 0, cl = rp != null ? rp.cleanLaps : 0; bool clean = rp != null && rp.clean;
        bool wasDone = DoneToday > 0;
        Add(Daily, pos, cars, fastest, clean, ot, cl, xpMult);
        Add(Weekly, pos, cars, fastest, clean, ot, cl, xpMult);
        PlayerPrefs.SetInt("chDp", Pack(Daily)); PlayerPrefs.SetInt("chWp", Pack(Weekly));
        PlayerPrefs.Save();
        Totals();
        if (!wasDone && doneToday > 0) MarkDay();
        Totals();
    }
    static void Add(Item[] set, int pos, int cars, bool fastest, bool clean, int ot, int cl, float xpMult)
    {
        for (int i = 0; i < Count; i++)
        {
            var it = set[i]; if (it.Done) continue;
            int d = 0;
            switch (it.kind)
            {
                case KOvertake: d = ot; break;
                case KClean: d = clean ? 1 : 0; break;
                case KPodium: d = pos <= 3 ? 1 : 0; break;
                case KFinish: d = 1; break;
                case KWin: d = pos == 1 ? 1 : 0; break;
                case KFastest: d = fastest ? 1 : 0; break;
                case KCleanLaps: d = cl; break;
                case KHardWin: d = pos == 1 && xpMult >= 1.25f ? 1 : 0; break;
            }
            if (d <= 0) continue;
            it.prog = Mathf.Min(it.target, it.prog + d); it.count = it.prog + " / " + it.target;
        }
    }
    static int Pack(Item[] set) { int v = 0; for (int i = 0; i < Count; i++) v |= (set[i].prog & 255) << (8 * i); return v; }
    // a daily challenge was finished today: the streak goes on (yesterday) or starts (a gap)
    static void MarkDay()
    {
        int sd = PlayerPrefs.GetInt("chStreakDay", int.MinValue), st = PlayerPrefs.GetInt("chStreak", 0);
        if (sd == dayNum) return;
        PlayerPrefs.SetInt("chStreak", sd >= dayNum - 2 ? st + 1 : 1); PlayerPrefs.SetInt("chStreakDay", dayNum); PlayerPrefs.Save();
    }

    // the XP of a claimed challenge (with the streak bonus on the day's challenges and the week's)
    public static bool Claim(bool weekly, int i)
    {
        Refresh();
        var it = (weekly ? Weekly : Daily)[i];
        if (!it.Claimable) return false;
        it.claimed = true;
        if (weekly) PlayerPrefs.SetInt("chWm", PlayerPrefs.GetInt("chWm", 0) | (1 << i));
        else PlayerPrefs.SetInt("chDm", PlayerPrefs.GetInt("chDm", 0) | (1 << i));
        MenuProfile.AddXp(it.xp * (100 + StreakPct) / 100);   // (saves)
        Totals();
        return true;
    }

    public static void ResetAll() { loaded = false; dayNum = -1; }
}
