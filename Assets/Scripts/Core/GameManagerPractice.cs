// GameManagerPractice.cs — Practice (the Play menu's Practice mode, and the free practice of the other modes): solo
// laps with lap records kept per circuit and car class (LapRecords.cs) and a ghost car of the best lap (PracticeGhost.cs).
//  * timing: its own SectorTimer / CarTiming (Sectors.cs), so records are kept with the HUD hidden too
//  * recording: the player's car model pose (root position + rotation) every 0.1 s of lap time, into a preallocated
//    buffer (no allocation per frame). A valid lap faster than the record becomes the record and its recording the
//    ghost (saved to a file once, at the line)
//  * playback: the ghost is at the best lap's pose at the same time into the lap (Catmull-Rom between samples), one
//    draw of one translucent mesh, no physics, no collisions; it fades out when it is right on top of the player's car
// Nothing here touches the physics: it only reads the lap clock and the car model's drawn pose.
using FormulaSim;
using UnityEngine;
using static HudPalette;

public partial class GameManager
{
    const float GhostDt = 0.1f, GhostAlpha = 0.42f;
    bool prOn; string prKey; LapRecord prRec;
    GhostLap prBest, prCur;                // made once, the first time a practice starts (~0.4 MB together)
    bool prCurOk; double prCurStart = double.NaN; float prNext; int prCursor, prWarm;
    SectorTimer prTimer; CarTiming prTime;
    PracticeGhost prView;
    GhostLap prGold; bool prGoldOn; double prGoldT;   // the gold ghost (built from the racing line) and the medal times
    static readonly double[] MedalK = { 1.04, 1.08, 1.14 };   // gold / silver / bronze = the racing line's lap time x this
    static readonly string[] MedalName = { "GOLD", "SILVER", "BRONZE" };
    static readonly Color[] MedalCol = { new Color(1f, 0.78f, 0.2f), new Color(0.8f, 0.83f, 0.88f), new Color(0.8f, 0.5f, 0.25f) };
    string prRecText;                      // the HUD's "REC 1:23.456" (made when the record changes)

    bool PracticeSession => raceLaps == 0 && !qualiSession && !playground && track != null && builtFor >= 0 && builtFor < Circuits.All.Length && line != null;

    // StartSession, after the car and the session are set up (once per session, may read two small files)
    void PracticeBegin()
    {
        prOn = PracticeSession; trainOn = false; trainState = 0;
        if (prView != null) prView.Hide();
        if (!prOn) return;
        prKey = LapRecords.Key(Circuits.All[builtFor].SaveId, classIdx);
        prRec = LapRecords.Get(prKey);
        if (prBest == null) { prBest = new GhostLap(); prCur = new GhostLap(); }
        LapRecords.LoadGhost(prKey, prBest);
        prCur.Clear(); prCurOk = false; prCurStart = double.NaN; prCursor = 0;
        prTimer = new SectorTimer(track); prTime = new CarTiming();
        if (PracticeGhost.On && prView == null) prView = PracticeGhost.Create();
        prGoldT = line.lapTime * MedalK[0];
        prGoldOn = PracticeGhost.Gold && prGoldT > 20;
        if (prGoldOn) BuildGold();
        if (prView != null) prView.SetGold(prGoldOn);
        prWarm = 2; // two frames drawn invisibly at the start: the shader is ready before the ghost first shows
        PracticeRecText();
    }

    // 0 gold, 1 silver, 2 bronze, -1 none
    int Medal(double lap) { if (line == null || line.lapTime <= 0 || double.IsNaN(lap)) return -1; for (int i = 0; i < 3; i++) if (lap <= line.lapTime * MedalK[i]) return i; return -1; }

    void PracticeRecText()
    {
        if (prRec == null || double.IsNaN(prRec.best)) { prRecText = null; return; }
        int m = Medal(prRec.best);
        prRecText = "REC  " + LapRecords.Fmt(prRec.best) + (m >= 0 ? "  " + MedalName[m] : "");
    }

    // the gold ghost: the racing line driven on its speed profile, scaled so the lap takes the gold time (once, ~1000 samples)
    void BuildGold()
    {
        if (prGold == null) prGold = new GhostLap();
        prGold.Clear(); int N = line.N; double k = prGoldT / line.lapTime, t = 0; float next = 0f;
        for (int i = 0; i < N; i++)
        {
            int j = (i + 1) % N, h = (i + 2) % N;
            if (t >= next || i == 0)
            {
                float x = (float)line.x[i], z = (float)line.y[i];
                var fwd = new Vector3((float)(line.x[j] - line.x[i]), 0f, (float)(line.y[j] - line.y[i]));
                if (!prGold.Add((float)t, new Vector3(x, WorldBuilder.H(x, z), z), Quaternion.LookRotation(fwd.sqrMagnitude > 1e-8f ? fwd : Vector3.forward, Vector3.up))) break;
                next = (float)t + GhostDt;
            }
            t += k * line.ds[i] / System.Math.Max(0.1, (line.speed[i] + line.speed[j]) / 2);
        }
        prGold.lapTime = prGoldT;
    }

    // once a frame, after the player's car model is placed (Update)
    void PracticeFrame()
    {
        if (shotGhost > 0f) { ShotGhostFrame(); return; }
        if (!prOn) return;
        if (trainOn) { TrainFrame(); return; } // corner training: no laps, records or ghost (GameManagerTrain.cs)
        if (ui.Showing || form != null || post != null || replaying || model == null) { if (prView != null) prView.Hide(); return; }
        double ls = lapStart ?? double.NaN;
        prTime.invalid |= cut;
        prTimer.Update(prTime, idx, simTime, ls, lastLap ?? double.NaN, null);
        if (!double.IsNaN(prTime.evLap)) PracticeLapDone(prTime.evLap, prTime.evLapValid && lastValid, ls);

        double rt = simTime - H + acc; // the moment the car is drawn at (between the last two physics steps)
        var tr = model.transform;
        // record this lap
        if (double.IsNaN(ls)) { prCurOk = false; prCurStart = double.NaN; }
        else if (ls != prCurStart) { prCur.Clear(); prCurStart = ls; prCurOk = true; prNext = 0f; }
        if (prCurOk && !Paused)
        {
            float lt = (float)(rt - ls);
            if (lt >= prNext) { if (!prCur.Add(lt, tr.position, tr.rotation)) prCurOk = false; prNext = lt + GhostDt; }
        }

        // the ghost
        if (prView == null) return;
        var gh = prGoldOn ? prGold : prBest;
        if (!PracticeGhost.On || gh.n < 2) { prView.Hide(); return; }
        if (prWarm > 0) { prWarm--; prView.Show(tr.position, tr.rotation, 0f); return; }
        if (double.IsNaN(ls) || !gh.Sample((float)(rt - ls), ref prCursor, out var gp, out var gq)) { prView.Hide(); return; }
        float d = Vector3.Distance(gp, tr.position);
        float a = GhostAlpha * Mathf.Clamp01((d - 2.5f) / 6f); // see-through ghost fades away when it is on top of you
        if (a < 0.01f) prView.Hide(); else prView.Show(gp, gq, a);
    }

    // a lap finished (lapStart already belongs to the new lap; prCur still holds the finished one)
    void PracticeLapDone(double lap, bool valid, double newStart)
    {
        if (valid && prCurOk && prCur.n >= 8 && prBest.n >= 8 && prCur.t[0] < 0.25f && System.Math.Abs(prCur.Length - lap) < 0.5) coach.CoachLap(prCur, prBest, lap, line, track); // corner coach: this lap vs the best until now, once, at the line (GameManagerCoach.cs)
        else coach.coachT = 0f;
        int before = Medal(prRec.best), mLap = valid ? Medal(lap) : -1;
        bool record = LapRecords.AddLap(prRec, lap, valid, prTime.last[0], prTime.last[1], prTime.last[2]);
        LapRecords.Save(prKey, prRec);
        if (mLap >= 0 && (before < 0 || mLap < before)) { Banner(MedalName[mLap] + " MEDAL", Fmt(lap), MedalCol[mLap]); Flash(MedalName[mLap] + " medal!  " + Fmt(lap)); PracticeRecText(); }
        else if (record) { Flash("New record!  " + Fmt(lap)); Banner("NEW RECORD", Fmt(lap), HudPurple); }
        if (!record) return;
        PracticeRecText();
        // its recording becomes the ghost if it covers the whole lap
        if (prCurOk && prCur.n >= 2 && prCur.t[0] < 0.25f && System.Math.Abs(prCur.Length - lap) < 0.5)
        {
            var tr = model.transform; float end = (float)(lap + (simTime - H + acc - newStart));
            if (end > prCur.Length) prCur.Add(end, tr.position, tr.rotation); // the line itself
            prCur.lapTime = lap;
            var keep = prBest; prBest = prCur; prCur = keep; prCursor = 0;
            LapRecords.SaveGhost(prKey, prBest);
        }
        prCurOk = false; prCurStart = double.NaN; // the next lap records from its start (set in PracticeFrame)
    }

    // screenshots (DebugShots.cs ghost=): the ghost shotGhost metres ahead of the player on the racing line
    float shotGhost;
    void ShotGhostFrame()
    {
        if (prView == null) prView = PracticeGhost.Create();
        if (prView == null || track == null || line == null || car == null) return;
        int N = track.N, i0 = track.Nearest(car.x, car.y, -1).idx;
        int i = (i0 + Mathf.RoundToInt(shotGhost / (float)track.ds)) % N, a = (i + N - 1) % N, b = (i + 1) % N;
        var p = track.pts[i];
        float x = (float)(p.x + p.nx * line.off[i]), z = (float)(p.y + p.ny * line.off[i]);
        var fwd = new Vector3((float)(line.x[b] - line.x[a]), 0f, (float)(line.y[b] - line.y[a]));
        prView.Show(new Vector3(x, WorldBuilder.H(x, z), z), Quaternion.LookRotation(fwd.sqrMagnitude > 1e-6f ? fwd : Vector3.forward, Vector3.up), GhostAlpha);
    }
    internal void ShotPracticeSetup() => ui.mode = MenuUI.ModePractice;
}
