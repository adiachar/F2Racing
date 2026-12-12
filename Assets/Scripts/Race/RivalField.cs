// RivalField.cs — the rivals of a quick race (and of its weekend's qualifying): whole teams, spread over the field
// from the front to the back (Adi Dec 8). With 5 rivals: the top team, a team from the middle and the back; with 10:
// five teams. An odd count takes one car of the last team. A career round uses its own field (Season.Field).
// The quick race's grid (no qualifying): team by team from the front, the two team-mates in either order, so the
// faster one starts behind his team-mate half the time and has to pass him (Dec 8, PhysicsCheck traffic race
// PACEGRID=3: the slower team-mate finished ahead in 12 % of the pairings with the faster one always in front, 30 %
// with this; a wider qualifying-like spread over the whole grid put faster cars behind slow ones and doubled the
// lap-1 pile-ups).
// skipTeam (Dec 12, Menus lane: the player drives for that team, GameManagerMate.cs): no car of it is picked; null = as before.
// Built once per session (allocates; never per frame).
using System;
using System.Collections.Generic;
using FormulaSim;

public static class RivalField
{
    // count rivals in grid order, team by team from the front (the faster team-mate first; with grid dice, either first)
    public static List<DriverProfile> Pick(int count, Random grid = null, string skipTeam = null)
    {
        var l = PickTeams(count, skipTeam);
        if (grid != null)
            for (int k = 0; k + 1 < l.Count; k++)
                if (l[k].team == l[k + 1].team && l[k] != l[k + 1]) { if (grid.NextDouble() < 0.5) { var x = l[k]; l[k] = l[k + 1]; l[k + 1] = x; } k++; }
        return l;
    }

    static List<DriverProfile> PickTeams(int count, string skipTeam)
    {
        var l = new List<DriverProfile>(); if (count <= 0) return l;
        var teams = TeamsByPace(skipTeam); int T = teams.Count, total = 0;
        foreach (var t in teams) total += t.Count;   // (every driver of the grid when no team is skipped)
        if (count >= total)
        {
            foreach (var t in teams) l.AddRange(t);
            for (int k = 0; l.Count < count; k++) l.Add(l[k % total]);   // more cars than drivers (screenshot mode): again from the top
            return l;
        }
        // the fewest teams, spread evenly from the first to the last, that hold count drivers
        for (int m = Math.Max(1, (count + 1) / 2); m <= T; m++)
        {
            l.Clear();
            for (int k = 0; k < m; k++) l.AddRange(teams[m == 1 ? 0 : (int)Math.Floor(k * (T - 1) / (double)(m - 1) + 0.5)]);
            if (l.Count >= count) break;
        }
        if (l.Count > count) l.RemoveRange(count, l.Count - count);
        return l;
    }

    // the grid's teams, the fastest first (their drivers' average pace, then the best driver, then the name), each
    // with its faster driver first
    static List<List<DriverProfile>> TeamsByPace(string skipTeam = null)
    {
        var teams = new List<List<DriverProfile>>();
        foreach (var g in DriverProfile.Grid)
        {
            if (skipTeam != null && g.team == skipTeam) continue;
            List<DriverProfile> t = null;
            foreach (var x in teams) if (x[0].team == g.team) { t = x; break; }
            if (t == null) { t = new List<DriverProfile>(); teams.Add(t); }
            t.Add(g);
        }
        foreach (var t in teams) t.Sort((a, b) => b.pace != a.pace ? b.pace.CompareTo(a.pace) : string.CompareOrdinal(a.name, b.name));
        teams.Sort((a, b) =>
        {
            double ma = Mean(a), mb = Mean(b);
            if (Math.Abs(ma - mb) > 1e-9) return mb.CompareTo(ma);
            if (a[0].pace != b[0].pace) return b[0].pace.CompareTo(a[0].pace);
            return string.CompareOrdinal(a[0].team, b[0].team);
        });
        return teams;
    }

    static double Mean(List<DriverProfile> t) { double s = 0; foreach (var d in t) s += d.pace; return s / t.Count; }
}
