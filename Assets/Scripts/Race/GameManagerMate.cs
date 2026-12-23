// GameManagerMate.cs — the player's team-mate (Adi, Dec 8: "need my team mate's car as well for quick race ... in the
// career mode my team mate's garage should be next to mine as the pit stop is same for both of us and as we are in the
// same team"). Another part of GameManager (a partial class).
//  * A quick race (and its weekend's qualifying) has him among the rivals: a midfield driver of the player's team, in
//    the player's livery, one of the chosen number of rivals (the car count, and so the cost, stays the same). On a grid
//    without qualifying he starts beside the player (the slot behind, or ahead when the player starts last).
//  * A career round: the other driver of the player's team (Season.Field), as before.
//  * Outside the career the player may drive for one of the teams (Adi, Dec 12: the team cards, MenuTeams.cs; QuickTeam):
//    his car and suit are the team's, the team's faster driver is his team-mate and its other driver sits the session
//    out (RivalField.Pick skips the team), so the team still has two cars. Not in a room race.
//  * Either way his car wears the player's livery and he shares the player's garage and pit box (PitCrewSetup: his stop
//    is done by the player's crew; the race start parks his car in the player's garage, PitOutLayout); a career team's
//    own box stays shut (PitCrew.Create, PitGarage.SetTeams), so the team has one garage.
// Built once per session (allocates); nothing per frame.
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public partial class GameManager
{
    internal const string QuickMateName = "Varenne"; // (invented)

    // the player's livery this session, as SessionStarted sets it (PlayerSuit.ForSession): the team's in a career round,
    // else the one he picked. (SetupRivals and PitCrewSetup run before SessionStarted.)
    internal Livery SessionLivery()
    {
        if (InSeasonRound) { int t = Season.Data.team; return Livery.ForTeam(t, Season.TeamColour(t)); }
        int qt = QuickTeamNow; if (qt >= 0) return Livery.Teams[qt];
        return Livery.Player[Mathf.Clamp(liveryIdx, 0, Livery.Player.Length - 1)];
    }

    // the team he picked for a session outside the career (-1: his own colours; a room race: always his own)
    internal int QuickTeamNow => !InSeasonRound && !online ? QuickTeam.Index : -1;

    // the player's team-mate: in a career round the other driver of his team, else the quick race's
    internal bool IsMate(DriverProfile who)
    {
        if (who == null) return false;
        if (InSeasonRound) return Season.Data != null && TeamIndex(who) == Season.Data.team && who.team == Season.Teams[Season.Data.team];
        int qt = QuickTeamNow;
        return qt >= 0 ? who.team == Livery.Teams[qt].name : who.name == QuickMateName;
    }

    // a rival's livery (car, pit crew, podium): the player's for his team-mate, else the rival team's
    internal Livery RivalLivery(DriverProfile who) => IsMate(who) ? SessionLivery() : Livery.ForTeam(TeamIndex(who), new Color(who.r, who.g, who.b));

    // a quick race's field (and its weekend's qualifying): the team-mate, then count - 1 rivals (RivalField.Pick)
    List<DriverProfile> QuickField(int count, System.Random grid)
    {
        if (count <= 0) return RivalField.Pick(count, grid);
        int qt = QuickTeamNow;
        if (qt >= 0)
        {
            // he drives for a team: its faster driver is the team-mate, the rest of the field has no car of that team
            string team = Livery.Teams[qt].name; DriverProfile best = null;
            foreach (var g in DriverProfile.Grid) if (g.team == team && (best == null || g.pace > best.pace)) best = g;
            if (best != null) { var tf = RivalField.Pick(count - 1, grid, team); tf.Insert(0, best); return tf; }
        }
        var l = SessionLivery();
        var mate = new DriverProfile { name = QuickMateName, team = PlayerTeam.NameOf(l) ?? "Team", pace = 0.80, consistency = 0.88, aggression = 0.60, r = l.primary.r, g = l.primary.g, b = l.primary.b };
        var f = RivalField.Pick(count - 1, grid); f.Insert(0, mate);
        return f;
    }

    // a quick race without qualifying (after ChooseGridSlot): the team-mate on the slot beside the player's. Rival k takes
    // slot k below the player's slot, else k + 1 (PlaceRival): k = playerSlot is the slot behind him; he starts last: ahead.
    void MateBesidePlayer(List<DriverProfile> field, int count)
    {
        int n = Mathf.Min(count, field.Count), at = -1;
        for (int k = 0; k < n; k++) if (IsMate(field[k])) { at = k; break; }
        if (at < 0) return;
        int want = Mathf.Clamp(playerSlot, 0, n - 1);
        if (want == at) return;
        var m = field[at]; field.RemoveAt(at); field.Insert(want, m);
    }
}
