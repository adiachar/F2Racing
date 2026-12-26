// GameManagerTrain.cs — corner training (Practice, any map): pick one corner of the circuit and drive it again and again.
// The car is put on the racing line ~330 m before the apex at the line's speed (the same hand-placing the formation lap
// and the screenshots use, SnapDrawn), the run is timed from there to 60 m past the exit, and when it ends a card says
// the time, the difference to your best run of that corner and why (brake point, apex speed, exit speed, as the corner
// coach words it); 2.5 s later the car is back at the start. Best runs are kept per circuit + class + corner (PlayerPrefs).
// HUD: a TRAIN pill in Practice; on, it becomes < T4 / 12 > END. The corners come from CornerCoach.Detect (the racing
// line's curvature). Cost: a few reads a frame while a run is on, nothing otherwise; strings are made once per run.
using FormulaSim;
using UnityEngine;
using static HudDraw;
using static HudPalette;

public partial class GameManager
{
    bool trainOn; int trainC, trainStart, trainLen, trainApex, trainEntryRel, trainExitRel;
    int trainState;                        // 0 off the card, 1 running, 2 result card up
    double trainT0; float trainHold; bool trainBad;
    RacingLine trainLine; float[] trainV; int trainMaxRel;
    string trainTitle, trainMain, trainWhy; bool trainGood;
    int trainRuns;
    float trainBestT, trainBestBrake, trainBestApex, trainBestExit; // the corner's best run (NaN = none)
    string trainKey;
    const float TrainLead = 330f, TrainAfter = 60f;

    void TrainOn(bool on)
    {
        if (!on) { trainOn = false; trainState = 0; Flash("Training off"); if (RestartOk) ResetCar(); return; }
        if (!prOn || line == null || track == null) return;
        CornerCoach.Detect(track, line);
        int n = CornerCoach.CornerCount;
        if (n == 0) { Flash("No corners to train here"); return; }
        var cs = CornerCoach.Corners; int best = 0, cur = Mathf.Max(idx, 0), bd = int.MaxValue;
        for (int k = 0; k < n; k++) { int d = ((cs[k].apex - cur) % track.N + track.N) % track.N; if (d < bd) { bd = d; best = k; } }
        trainOn = true; trainLine = line; trainRuns = 0; coach.coachT = 0f;
        TrainPick(best);
    }

    void TrainPick(int c)
    {
        int n = CornerCoach.CornerCount; trainC = ((c % n) + n) % n; trainRuns = 0;
        trainKey = "ct_" + Circuits.All[builtFor].SaveId + "_" + classIdx + "_" + trainC;
        trainBestT = trainBestBrake = trainBestApex = trainBestExit = float.NaN;
        string s = Prefs.GetString(trainKey, "");
        if (s.Length == 0 && LegacyIds.Old("ct_", trainKey) is string oldKey) s = Prefs.GetString(oldKey, "");   // (the id before Dec 20: LapRecords.cs)
        if (s.Length > 0)
        {
            var p = s.Split(';');
            if (p.Length == 4 && float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var a) &&
                float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b) &&
                float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var c2) &&
                float.TryParse(p[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d))
            { trainBestT = a; trainBestBrake = b; trainBestApex = c2; trainBestExit = d; }
        }
        TrainPlace();
    }

    // the car onto the racing line before the corner, at the line's speed
    void TrainPlace()
    {
        int N = track.N; double ds = track.ds;
        var cs = CornerCoach.Corners; var c = cs[trainC];
        int lead = Mathf.RoundToInt(TrainLead / (float)ds);
        int st = c.apex - lead;
        if (trainC > 0) st = Mathf.Max(st, cs[trainC - 1].exit + Mathf.RoundToInt(10 / (float)ds));
        trainStart = ((st % N) + N) % N;
        trainApex = ((c.apex - st) % N + N) % N;
        trainEntryRel = ((c.entry - st) % N + N) % N; trainExitRel = ((c.exit - st) % N + N) % N;
        trainLen = trainExitRel + Mathf.RoundToInt(TrainAfter / (float)ds);
        if (trainV == null || trainV.Length < trainLen + 8) trainV = new float[trainLen + 64];
        int i = trainStart, a = (i + N - 1) % N, b = (i + 1) % N;
        var p = track.pts[i];
        double hw = track.width / 2 - 1.2, lat = System.Math.Max(-hw, System.Math.Min(hw, line.off[i]));
        car.x = p.x + p.nx * lat; car.y = p.y + p.ny * lat;
        car.heading = System.Math.Atan2(line.y[b] - line.y[a], line.x[b] - line.x[a]);
        car.vx = line.speed[i] * 0.97; car.vy = 0; car.r = 0; car.delta = 0; car.wR = double.NaN; car.throttle = 0; car.axLong = 0;
        acc = 0; SnapDrawn();
        idx = prevIdx = -1; lineIdx = -1; lineT = double.NaN; lapStart = null; cut = false; offTime = wrongTime = 0; trainBad = false;
        trainState = 1; trainT0 = simTime; trainMaxRel = 0;
        trainTitle = "T" + (trainC + 1) + "  ·  RUN " + (trainRuns + 1);
    }

    // once a frame from PracticeFrame while training
    void TrainFrame()
    {
        if (prView != null) prView.Hide();
        if (!trainOn) return;
        if (!ReferenceEquals(trainLine, line) || line == null) { trainOn = false; trainState = 0; return; } // the line was rebuilt (class / downforce changed)
        if (ui.Showing || form != null || post != null || replaying || model == null || Paused) return;
        if (trainState == 2) { trainHold -= Time.deltaTime; if (trainHold <= 0f) TrainPlace(); return; }
        if (trainState != 1) return;
        if (cut) { trainBad = true; cut = false; }
        double el = simTime - trainT0;
        if (idx < 0) { if (el > 3) TrainEnd(false); return; }
        int N = track.N, rel = ((idx - trainStart) % N + N) % N;
        double v = System.Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
        if (rel > N / 2 || el > 45 || (el > 3 && v < 2.0)) { TrainEnd(false); return; }  // went back, or stopped: run lost
        if (rel < trainV.Length)
        {
            for (int k = trainMaxRel; k <= rel && k < trainV.Length; k++) trainV[k] = (float)(v * 3.6);
            if (rel > trainMaxRel) trainMaxRel = rel;
        }
        if (rel >= trainLen) TrainEnd(true);
    }

    void TrainEnd(bool done)
    {
        trainState = 2; trainHold = done ? 3.2f : 1.4f; trainRuns++;
        if (!done) { trainTitle = "T" + (trainC + 1) + "  ·  RUN " + trainRuns; trainMain = "Run lost"; trainWhy = "back to the start"; trainGood = false; return; }
        double ds = track.ds; float t = (float)(simTime - trainT0);
        float hi = 0f; for (int k = 0; k <= trainApex; k++) hi = Mathf.Max(hi, trainV[k]);
        int br = 0; for (int k = trainApex; k > 0; k--) if (trainV[k] >= hi - 3f) { br = k; break; }
        float brake = (float)((trainApex - br) * ds);                       // metres before the apex that braking began
        float apexV = 1e9f; for (int k = trainEntryRel; k <= trainExitRel && k < trainV.Length; k++) apexV = Mathf.Min(apexV, trainV[k]);
        float exitV = trainV[Mathf.Min(trainLen - 1, trainExitRel + Mathf.RoundToInt(30 / (float)ds))];
        trainTitle = "T" + (trainC + 1) + "  ·  RUN " + trainRuns + (trainBad ? "  ·  TRACK LIMITS" : "");
        bool first = float.IsNaN(trainBestT);
        if (first) { trainMain = Fmt(t); trainWhy = trainBad ? "run deleted: stay inside the white lines" : "first run: this is your time to beat"; trainGood = !trainBad; }
        else
        {
            float d = t - trainBestT;
            trainMain = Fmt(t) + "   " + (d <= 0 ? "−" : "+") + Mathf.Abs(d).ToString("0.000") + " s";
            trainGood = d < 0 && !trainBad;
            trainWhy = trainBad ? "run deleted: stay inside the white lines" : Mathf.Abs(d) <= 0.02f ? "level with your best" : CornerCoach.Why(-(brake - trainBestBrake), apexV - trainBestApex, exitV - trainBestExit, d < 0);
        }
        if (!trainBad && (first || t < trainBestT))
        {
            if (!first) trainWhy = "NEW BEST  ·  " + trainWhy;
            trainBestT = t; trainBestBrake = brake; trainBestApex = apexV; trainBestExit = exitV;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            Prefs.SetString(trainKey, t.ToString("R", ci) + ";" + brake.ToString("R", ci) + ";" + apexV.ToString("R", ci) + ";" + exitV.ToString("R", ci));
        }
    }

    // ---------------------------------------------------------------- HUD: the pills (Practice) and the result card
    void DrawTrainHud()
    {
        if (!prOn || playground || form != null || post != null) return;
        float b = S(26), g = S(6), y = hudT + S(38), x = btnRight;
        if (CareerMode.Now != null) { if (trainOn) TrainCard(); return; } // a career task: the corner is set, no pills
        if (!trainOn)
        {
            float w = S(60); x -= w;
            if (PillBtn(new Rect(x, y, w, b), "TRAIN", null, HudCyan, false, 8f)) TrainOn(true);
            return;
        }
        float we = S(46); x -= we; if (PillBtn(new Rect(x, y, we, b), "END", null, HudAccent, false, 8f)) { TrainOn(false); return; }
        float wa = S(30); x -= g + wa; if (PillBtn(new Rect(x, y, wa, b), ">", null, HudCyan, false, 9f)) { TrainPick(trainC + 1); return; }
        float wl = S(52); x -= g + wl;
        TF(new Rect(x, y, wl, b), "T" + (trainC + 1) + " / " + CornerCoach.CornerCount, UiKit.Bold, 8.5f, Color.white, TextAnchor.MiddleCenter);
        x -= g + wa; if (PillBtn(new Rect(x, y, wa, b), "<", null, HudCyan, false, 9f)) { TrainPick(trainC - 1); return; }
        TrainCard();
    }
    void TrainCard()
    {
        if (trainState == 2 && trainMain != null)
        {
            float a = Mathf.Clamp01(trainHold / 0.3f), w = S(236), h = S(62), cx = Mathf.Round(Screen.width * 0.5f - w * 0.5f), cy = hudT + S(78);
            var old = Fade(a);
            var r = new Rect(cx, cy, w, h);
            Glass(r, 10f);
            UiKit.Rect(new Rect(r.x, r.y + S(8), S(2.5f), r.height - S(16)), trainGood ? HudGreen : HudAccent, 1f);
            TF(new Rect(cx + S(9), cy + S(3), w - S(18), S(14)), trainTitle, UiKit.Bold, 7.6f, HudGrey);
            TF(new Rect(cx + S(9), cy + S(16), w - S(18), S(22)), trainMain, UiKit.Black, 12f, trainGood ? HudGreen : Color.white);
            TF(new Rect(cx + S(9), cy + S(40), w - S(18), S(16)), trainWhy, UiKit.Semi, 7.2f, HudGrey);
            GUI.color = old;
        }
    }
}
