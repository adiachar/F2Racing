// Career.cs — the career's goals (Season.cs keeps the save; Story.cs tells the story; SeasonUI.cs shows both).
//  * Round goals: two per round, scripted per calendar round (finish in the top N, qualify in the top N, finish higher
//    than you start; and team goals: you and your team-mate together score N points that weekend; Adi: "both of us work
//    on winning the championship"). No goal is about beating another team or a named driver (Adi: "let it be not about
//    beating or hating another team"). Positional targets adapt to the player's form (the average finish of the last
//    three rounds, never easier than the script). They are frozen when the round is first shown (Season.Data.goals),
//    judged when the race is recorded (+50 XP each, x the difficulty). Goals frozen by older builds (GoalAhead, and
//    GoalTeam with n = 0: outscore team `who`) keep their old text and rule.
//  * Season goals: lift your team one place above where its pace puts it in the teams' table; finish in the top three
//    (junior tiers: promotion) or win the world title (Premier); stand on a podium (junior) / win a race (Premier).
// Runs on the menu only (strings are made when goals are frozen or the hub refreshes), never in a race.
using System.Collections.Generic;
using UnityEngine;

public static class Career
{
    // GoalTeam: n > 0 = score n+ points with the team-mate (n = 0: an old save's "outscore team `who`"); GoalAhead: old saves only
    public const int GoalFinish = 0, GoalQuali = 1, GoalAhead = 2, GoalTeam = 3, GoalGain = 4;
    // season goal states
    public const int Open = 0, OnCourse = 1, Done = 2, Failed = 3;

    // ------------------------------------------------------------ people
    public static int TeammateId()
    {
        var d = Season.Data; if (d == null) return -1;
        for (int id = 1; id < Season.RosterCount; id++) if (Season.TeamOf(id) == d.team) return id;
        return -1;
    }
    // the fastest driver of team t (roster id, -1 = none)
    public static int LeadOf(int t)
    {
        int best = -1;
        for (int id = 1; id < Season.RosterCount; id++) if (Season.TeamOf(id) == t && (best < 0 || Season.Pace(id) > Season.Pace(best))) best = id;
        return best;
    }
    public static string TeamName(int t) => t >= 0 && t < Season.Teams.Count ? Season.Teams[t] : "";
    // "C. Salazar-Rey" -> "Salazar-Rey" (how the story and the goals name a driver)
    public static string Surname(string n) { if (string.IsNullOrEmpty(n)) return ""; int i = n.IndexOf(". ", System.StringComparison.Ordinal); return i >= 0 && i + 2 < n.Length ? n.Substring(i + 2) : n; }
    public static string MateName => TeammateId() > 0 ? Surname(Season.Name(TeammateId())) : "";

    // where team t's driver pace puts it in the teams' table (1 = the strongest)
    public static int PredictedTeamRank(int t)
    {
        int n = Season.Teams.Count; if (t < 0 || t >= n) return n;
        var str = new double[n];
        for (int id = 0; id < Season.RosterCount; id++) { int tt = Season.TeamOf(id); if (tt >= 0 && tt < n) str[tt] += Season.Pace(id); }
        int r = 1; for (int k = 0; k < n; k++) if (k != t && (str[k] > str[t] || (str[k] == str[t] && k < t))) r++;
        return r;
    }
    // the weekend's points target for both cars of the player's team (from where its pace puts it)
    static int TeamTarget() { int p = PredictedTeamRank(Season.Data.team); return p <= 2 ? 25 : p <= 4 ? 12 : p <= 6 ? 6 : 2; }

    // ------------------------------------------------------------ round goals
    // the player's average finish over the last three rounds (99 = none yet)
    static float RecentAverage()
    {
        var d = Season.Data; int n = 0; float sum = 0;
        for (int r = d.results.Count - 1; r >= 0 && n < 3; r--, n++)
        {
            int p = Season.FinishOf(r); if (d.results[r].dnf || p <= 0) p = d.results[r].order != null ? d.results[r].order.Length : 22;
            sum += p;
        }
        return n > 0 ? sum / n : 99f;
    }
    static int Adapt(int baseN)
    {
        float avg = RecentAverage();
        return avg >= 98f ? baseN : Mathf.Clamp(Mathf.Min(baseN, Mathf.CeilToInt(avg)), 1, baseN);
    }
    // within reach of the title before the last round
    public static bool TitleFight()
    {
        var d = Season.Data; if (d == null) return false;
        var st = Season.Standings();
        return d.points[st[0]] - d.points[0] <= 25;
    }

    static CareerGoal Finish(int n) => new CareerGoal { kind = GoalFinish, n = n };
    static CareerGoal Quali(int n) => new CareerGoal { kind = GoalQuali, n = n };
    static CareerGoal Gain() => new CareerGoal { kind = GoalGain };
    static CareerGoal Team() => new CareerGoal { kind = GoalTeam, who = Season.Data.team, n = TeamTarget() };

    // this round's two goals, made once and saved
    public static void FreezeGoals()
    {
        var d = Season.Data; if (d == null || Season.Over) return;
        int mate = TeammateId();
        CareerGoal a, b;
        switch (d.round)
        {
            case 0: a = Finish(Adapt(10)); b = Team(); break;
            case 1: a = Quali(Adapt(10)); b = Finish(Adapt(10)); break;
            case 2: a = Team(); b = Finish(Adapt(8)); break;
            case 3: a = Gain(); b = Quali(Adapt(10)); break;
            case 4: a = Finish(Adapt(8)); b = Team(); break;
            case 5: a = Gain(); b = Finish(Adapt(8)); break;
            case 6: a = Quali(Adapt(8)); b = Gain(); break;
            case 7: a = Finish(Adapt(6)); b = Team(); break;
            case 8: a = Gain(); b = Quali(Adapt(6)); break;
            default: a = TitleFight() ? Finish(1) : Finish(Adapt(5)); b = Team(); break;
        }
        // no team-mate (never in a real season): the team goal becomes a points finish
        if (mate <= 0 && a.kind == GoalTeam) a = Finish(Adapt(10));
        if (mate <= 0 && b.kind == GoalTeam) b = Finish(Adapt(8));
        a.text = Text(a, mate); b.text = Text(b, mate);
        d.goals.Clear(); d.goals.Add(a); d.goals.Add(b);
        d.goalsFor = d.round;
        Season.Save();
    }

    static string Text(CareerGoal g, int mate)
    {
        switch (g.kind)
        {
            case GoalFinish: return g.n <= 1 ? "Win the race" : g.n == 3 ? "Finish on the podium" : g.n >= 10 ? "Score points (top 10)" : "Finish in the top " + g.n;
            case GoalQuali: return g.n <= 1 ? "Take pole position" : "Qualify in the top " + g.n;
            case GoalGain: return "Finish higher than you start";
            case GoalTeam:
                if (g.n > 0) return mate > 0 ? "Score " + g.n + "+ points with " + Surname(Season.Name(mate)) : "Score " + g.n + "+ points for " + TeamName(g.who);
                return mate > 0 ? "Outscore " + TeamName(g.who) + " with " + Surname(Season.Name(mate)) : "Outscore " + TeamName(g.who) + " this weekend"; // an old save's goal
            default:
                if (g.who == Season.RivalId) return "Finish ahead of " + Season.RivalShort;
                if (g.who == mate) return "Beat your teammate " + Season.Name(g.who);
                return "Beat " + TeamName(Season.TeamOf(g.who)) + "'s " + Season.Name(g.who);
        }
    }

    // judged on the race result (order: roster ids, finishing order) and the player's qualifying position
    public static bool Met(CareerGoal g, int[] order, int qualiPos)
    {
        int me = System.Array.IndexOf(order, 0) + 1;
        switch (g.kind)
        {
            case GoalFinish: return me > 0 && me <= g.n;
            case GoalQuali: return qualiPos > 0 && qualiPos <= g.n;
            case GoalGain: { int start = qualiPos > 0 ? qualiPos : order.Length; return me > 0 && (me == 1 || me < start); }
            case GoalTeam:
            {
                // the weekend's points of the two cars of the player's team (him and his team-mate)
                var d = Season.Data; if (d == null) return false;
                int ours = 0, theirs = 0;
                for (int i = 0; i < order.Length && i < Season.Points.Length; i++)
                {
                    int t = Season.TeamOf(order[i]);
                    if (t == d.team) ours += Season.Points[i]; else if (t == g.who) theirs += Season.Points[i];
                }
                return g.n > 0 ? ours >= g.n : ours > theirs; // n = 0: an old save's "outscore team `who`"
            }
            default: { int him = System.Array.IndexOf(order, g.who) + 1; return me > 0 && (him <= 0 || me < him); }
        }
    }

    // ------------------------------------------------------------ season goals (3)
    public const int SeasonGoalCount = 3;
    public static void SeasonGoals(string[] text, int[] state)
    {
        var d = Season.Data; if (d == null) return;
        bool over = Season.Over, any = d.results.Count > 0;
        // 1. the teams' table: one place above where the team's pace puts it
        int pr = PredictedTeamRank(d.team), want = Mathf.Max(1, pr - 1), tr = System.Array.IndexOf(Season.TeamStandings(), d.team) + 1;
        bool there = tr > 0 && tr <= want;
        text[0] = want > 1 ? "Lift " + TeamName(d.team) + " to P" + want + " or better in the teams' table"
                : pr == 1 ? "Keep " + TeamName(d.team) + " on top of the teams' table" : "Lift " + TeamName(d.team) + " to the top of the teams' table";
        state[0] = over ? (there ? Done : Failed) : any && there ? OnCourse : Open;
        // 2. promotion / the title
        int rank = Season.Rank(0);
        if (d.tier < Season.TierPremier)
        {
            text[1] = "Top " + Season.PromoteTop + " in the championship: move up to " + Season.TierNames[d.tier + 1];
            state[1] = over ? (rank <= Season.PromoteTop ? Done : Failed) : any && rank <= Season.PromoteTop ? OnCourse : Open;
        }
        else
        {
            text[1] = "Win the world title";
            state[1] = over ? (rank == 1 ? Done : Failed) : any && rank == 1 ? OnCourse : Open;
        }
        // 3. a podium (junior tiers) / a win (Premier), once
        int need = d.tier < Season.TierPremier ? 3 : 1;
        bool got = false;
        for (int r = 0; r < d.results.Count; r++)
        {
            if (d.results[r].dnf) continue;
            int me = Season.FinishOf(r);
            if (me > 0 && me <= need) { got = true; break; }
        }
        text[2] = need == 1 ? "Win a race" : "Stand on a podium";
        state[2] = got ? Done : over ? Failed : Open;
    }

    // points between the player and the nemesis (+ = the player ahead)
    public static int RivalGap() { var d = Season.Data; return d == null ? 0 : d.points[0] - d.points[Season.RivalId]; }
}
