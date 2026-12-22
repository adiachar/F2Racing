// RaceRetire.cs — "Retire from race" (Adi, Dec 6), another part of GameManager. The button: Settings > Game, shown
// only in a championship race (GameManagerSettings.cs: HiddenWhen(() => !CanRetire), a two-tap confirm, then
// RetireFromRace()).
//  * The player's car is out: a DNF. The race stops there, as at the flag, and the results open with the progress
//    reveal (no post-race film).
//  * Classification: the rivals in their running order at that moment (distance covered less their unserved time
//    penalties, as FinishRace); the player last, "DNF". Before lights out (the intro, the starting-tyres card, the
//    formation lap, the grid): the rivals in grid order.
//  * Championship (Season.Record, dnf = true): each rival scores the points of the place he holds, the player none
//    and no round goals; the season moves on to the next round (as a race left on Hard+, but in the real order).
//  * Profile (MenuProfile.RecordRace, the DNF row): driver rating as last behind every rival minus
//    DriverRating.QuitCost (the same as quitting a race after lights out); the race's safety tally is kept without
//    the clean-race bonus; XP only for the laps, overtakes and clean laps driven (no finish, place or fastest-lap XP);
//    no win or podium.
// Cost: nothing per frame (CanRetire is a few field reads; the rest runs once, on the tap).
using UnityEngine;

public partial class GameManager
{
    // a championship race that is still running (from the pre-race intro to the flag)
    internal bool CanRetire => InSeasonRound && raceLaps > 0 && !qualiSession && !playground && !replaying && post == null
        && car != null && track != null && rivals.Count > 0 && ui != null && !ui.Showing && pLap <= raceLaps
        && mapIdx == Season.CircuitIndex(Season.Data.round);

    // the player retires: DNF, the championship recorded, the results page
    internal void RetireFromRace()
    {
        if (!CanRetire) return;
        raceDone = true; // (recorded once: GameManager.FinishRace)
        if (menuOpen) CloseSettings();
        bool started = !GridStart || (intro == null && form == null && !StartTyresHold && raceTime >= Countdown);
        PreRaceAbort(); FormAbort(); startTyresOn = false; formAfterTyres = false;
        int lap = started ? Mathf.Clamp(pLap, 1, raceLaps) : 0;
        var rows = new MenuUI.Row[rivals.Count + 1];
        rows[0] = new MenuUI.Row { name = "You", colour = new Color(1f, 0.25f, 0.2f), player = true, dnf = true, progress = DnfProgress, best = bestLap ?? double.NaN };
        for (int i = 0; i < rivals.Count; i++)
        {
            var w = rivals[i].who;
            rows[i + 1] = new MenuUI.Row { name = w.name, colour = new Color(w.r, w.g, w.b), progress = started ? rivals[i].progress : -1e-6 * RivalSlot(i), best = RivalBest(i) };   // valid laps only (Dec 17)
        }
        double refLap = RefLap();
        ProgressFinish(rows, true); // rival time penalties into the order; the race's tally to the profile (GameManagerProgress.cs)
        ui.ShowResults(rows, MapNames[mapIdx], raceLaps, (started ? raceTime - Countdown : 0) + pitLoss, refLap, pitStops, PlayerPenaltyTotal());
        PsResults(); // penalties served on track (PenaltyServe.cs)
        RaceFinished(rows, lap); // the championship: a DNF (Qualifying.cs)
        ui.OpenResults(true); // the progress reveal, then the results table (MenuProgress.cs)
    }

    // the retired player's row: behind every car still running
    const double DnfProgress = -1e6;
}
