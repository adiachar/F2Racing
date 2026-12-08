// GameManagerFormation.cs — the formation lap before a race start (Settings > Race start: Full), another part of
// GameManager (a partial class; the lap itself is the nested Formation class). It follows the garage cinematic
// (PreRace.cs) and the starting-tyres card (TyrePit.cs: the set is picked before the lap) and ends with every car in
// its grid slot and the normal start: GridWait, five red lights.
//  * On a circuit with a pit lane (Adi, Dec 7) the lap starts in the pits: the cars' way out of the pits and one lap
//    back to the grid ARE the formation lap (no reconnaissance lap cut, no second lap). Every rival stands in its
//    team's garage, nose to the lane, two side by side (PitOutLayout); the player's car stands in its box with the crew
//    round it. The card first (the car in its box), then the pit exit opens: the cars leave one after another, the
//    garage furthest down the lane first (so nothing ever drives past a garage still to empty), each 0.6 s after the
//    one before at the earliest. Out of a garage: straight out, then a quarter turn (6 m radius on the rear axle) into
//    the fast lane at 5 m/s, then up to the 80 km/h limiter; the player's car swings out of its box (the lane's own
//    path, PitRun) when the crew's light goes green. Each car keeps 6.5 m + 0.6 s behind the car released before it,
//    measured along its path (a car still in its garage counts as that far behind the lane: cars from different
//    garages may move at the same time, never into each other; checked in a simulation: >= 0.9 m between cars,
//    >= 0.2 m from the garage kit). All of it driven, not simulated (no physics), until the end of the lane, where each
//    car is handed to its physics (the rivals to their AI) at the lane's speed.
//    The lap: in the order the cars came out (no passing), the first car waits for the last one out (down to 40% of
//    the pace). 420 m before the grid a cut to the TV shot from the front of the grid: every car is placed 230 m
//    before its own slot, on its slot's side, in grid order (the order on the lap was not the grid's), and each brakes
//    to a stop on its own slot (no following any more: they arrive together, as a rolling grid). Then the end below.
//  * Without a pit lane: every car drives one lap in grid order from its slot. The pace: 58% of the racing line's speed, 160 km/h at most,
//    gentle braking / accelerating ramps (a table per track point, built once). Each car follows the car ahead of it in
//    grid order at a speed gap (8.6 m + 0.5 s, i.e. a rolling start out of the slots), no passing; over the last 320 m
//    it brakes to a stop on its own slot (3.2 m/s^2) and its aim point moves to the slot's side of the grid.
//  * Rivals: their own AiDriver (steering, race craft) with formation = true and a speed cap (AiDriver.formation /
//    formCap / formLat / formWeave: decision code only; solo pace unchanged). They weave on the straights.
//  * The player drives himself (his own physics, tyres warming with the existing heat model; weaving is up to him),
//    with a 172 km/h limiter and no boost / Overtake Mode. An autopilot (pure pursuit on the racing line + the same
//    speed caps) drives the car out of the slot (until GAS or BRAKE is pressed) and brings it to a stop on its slot over
//    the last 240 m. Passing the car ahead shows "NO OVERTAKING" (the formation keeps the grid order: drop back; the AI
//    drives round a car that has slowed right down); falling far behind shows "CATCH UP".
//  * Nothing is timed or judged: the race clock stays at 0 (StartAfterStep), no lap is counted (LineCheck, AiDriver),
//    no track-limit strikes, contacts not judged, no safety-rating change (all of them wait for lights out).
//  * Cameras: two TV shots as the field pulls away (low at the front of the grid on the player's car, then high behind
//    him), the player's own camera for the lap, a low TV shot from the front of the grid as he comes back to his slot.
//    From the pits: the box under the card, high over the pit lane / the pit exit while the others leave, his release
//    (high from ahead), alongside him down the lane, the pit exit; his own camera from the track on.
//  * The end: every car stopped on (or near) its slot, or 40 s after the leader stopped, or a time-out: a short dip to
//    black, every car snapped exactly onto its slot (tyre temperatures kept), lap state reset, the player's camera,
//    then the lights. "SKIP TO START" (top centre) does the same at once.
//  * Shot mode (DebugShots intro=t past the cinematic): the cars posed along the lap as a function of t (no physics);
//    from the pits the way out is re-driven up to t (the same code), the lap after it posed.
// Cost: the pace table (one double per track point) once per race start; per physics step the player's caps, per AI
// think (60 Hz) each rival's caps; in the pits ~2 lane points per car still in the pits. Nothing allocates per frame
// (texts are made once).
using FormulaSim;
using UnityEngine;

public partial class GameManager
{
    Formation form;
    float formShotBase = -1f;    // shot mode: the intro time where the formation lap starts (PreRace.Total)
    bool FormOn => form != null;

    // after the Full cinematic (PreRace.End), or straight away when it could not run
    void FormBegin()
    {
        FormAbort();
        if (!GridStart || qualiSession || track == null || line == null || car == null || model == null || cam == null || track.N < 8) return;
        try { form = new Formation(this, false); }
        catch (System.Exception e) { Debug.LogWarning("Formation: " + e.Message); var f = form; form = null; if (f != null) f.Finish(false); }
    }
    // the end of the Full cinematic in the pits (PreRace.End): the lap starts in the pits, the card over the car in its
    // box (StartTyresGui while CardWait). Not possible after all: the card, then the lap from the grid.
    void FormBeginPits()
    {
        FormAbort();
        if (!GridStart || qualiSession || track == null || line == null || car == null || model == null || cam == null || track.N < 8) return;
        Formation f = null;
        try { f = new Formation(this, true); form = f; }
        catch (System.Exception e)
        {
            Debug.LogWarning("Formation (pits): " + e.Message); form = null;
            if (f != null) f.Finish(false);
            PitGarage.PitOutClear = false; ParkOnGrid();
            FormAfterTyres();
        }
    }
    bool FormPlayerPosed => form != null && form.PlayerPosed; // in the pits: the car is driven along its path (PreRaceRevs)
    // physics step while the player's car is posed in the pits (PreRaceRevs): the formation's clock, every car in the pits
    void FormPosedStep()
    {
        try { form.PosedStep(); }
        catch (System.Exception e) { Debug.LogWarning("Formation: " + e.Message); FormAbort(); }
    }
    bool FormCardWait => form != null && form.CardWait; // the starting-tyres card over the car in its box (TyrePit.cs)

    // ---------------------------------------------------------------- the pit-out layout
    const double GarageCarIn = 3.4, GarageCarSide = 1.8; // a car in its garage: centre this far inside the garage front, this far off the bay's middle
    // a Full start in the pits (Adi, Dec 7: every car drives out of the pits for the formation lap): every rival in its
    // team's garage, nose to the lane, two side by side (the team's first in grid order on the downstream side, the
    // second upstream; a car of the player's own bay upstream: he walks out past the middle). u, lat: the car centre's
    // lane distance and signed offset (PitLane). false: not here (no pit lane or crew, a rival without a bay, a third car
    // in one bay): the old start from the grid. Also PreRace's picture of the garages.
    bool PitOutLayout(double[] u, double[] lat)
    {
        var lane = Trackside.Lane; var pc = pitCrew;
        if (lane == null || pc == null || !PitLaneOn || u == null || lat == null || u.Length < rivals.Count || lat.Length < rivals.Count) return false;
        int nb = System.Math.Min(lane.bayU.Length, Trackside.Bays.Count), pb = pc.PlayerBay;
        if (pb < 0 || pb >= nb) return false;
        var used = new int[nb]; used[pb] = 1; // (the player's bay: one place left, upstream)
        for (int i = 0; i < rivals.Count; i++)
        {
            int b = rivals[i].pitBay;
            if (b < 0 || b >= nb || used[b] >= 2) return false;
            var bay = Trackside.Bays[b];
            if (bay.garageDist < 1f || bay.garageDist > 40f || lane.bayU[b] < lane.sEntry + 20 || lane.bayU[b] > lane.sExit - 40) return false;
            u[i] = lane.bayU[b] + (used[b]++ == 0 ? GarageCarSide : -GarageCarSide);
            lat[i] = lane.bayLat[b] + lane.side * (bay.garageDist + GarageCarIn);
        }
        return true;
    }
    // the end of the Full cinematic (or straight away when it could not run): the starting-tyres card first, then the
    // lap (Adi, Dec 6: the tyres are picked before the formation lap, so the lap warms the set the car starts on;
    // TyrePit.StartTyresGo begins it). No card (shot mode, qualifying): the lap at once.
    void FormAfterTyres() { if (startTyresOn && !shotIntro) formAfterTyres = true; else FormBegin(); }
    // a new start, a restart, an error: dropped at once (the cars stay where they are; ResetCar places them anyway).
    // snap: every car back onto its slot (shot mode, going back to the cinematic)
    void FormAbort(bool snap = false) { var f = form; form = null; if (f != null) f.Finish(snap); }
    // the end of the lap (under black): every car onto its slot, then the lights
    void FormDone() { var f = form; form = null; if (f != null) f.Finish(true); introPostFade = Formation.Dip; }

    // physics step (StartInput): the player's input on the formation lap
    CarInput FormInput(CarInput input)
    {
        try { return form.PlayerStep(input); }
        catch (System.Exception e) { Debug.LogWarning("Formation: " + e.Message); FormAbort(); return input; }
    }
    // physics step (StepRivals): the rivals on the formation lap
    void FormRivals()
    {
        try { form.RivalsStep(); }
        catch (System.Exception e) { Debug.LogWarning("Formation: " + e.Message); FormAbort(); }
    }
    // LateUpdate: true = a formation TV shot placed the camera
    bool FormCamera()
    {
        if (form == null) return false;
        if (ui != null && ui.Showing && !shotFreeze) { FormAbort(); return false; } // left the race (Settings > Leave)
        try { return form.Frame(); }
        catch (System.Exception e) { Debug.LogWarning("Formation: " + e.Message); FormAbort(); return false; }
    }
    // OnGUI before the HUD: true = a TV shot (captions, no HUD)
    bool FormGui()
    {
        if (form == null) return false;
        try { return form.Gui(); } catch (System.Exception e) { Debug.LogWarning("Formation GUI: " + e.Message); return false; }
    }
    // OnGUI after the HUD (the player's own camera): banner, hint, skip, the dip at the end
    void FormHud()
    {
        if (form == null) return;
        try { form.Hud(); } catch (System.Exception e) { Debug.LogWarning("Formation HUD: " + e.Message); }
    }

    sealed class Formation
    {
        public const float Dip = 0.35f;
        const double PaceMax = 160 / 3.6, PaceShare = 0.58, PaceBrake = 3.0, PaceAccel = 3.5, PlayerMax = 172 / 3.6;
        const double Gap0 = 8.6, GapV = 0.5, GapK = 0.8;      // follow: wanted gap Gap0 + GapV v (m), speed + (gap - wanted) GapK
        const double StopA = 3.2, StopZone = 320, AutoDist = 240, LatZone = 300;
        const float ShotA = 3.2f, ShotB = 3.6f, TvEnd = ShotA + ShotB, LeaderWait = 40f, AllHold = 0.8f;
        const float ShotEnd = 30f, ShotParked = 36f;          // shot mode: the end shot from, every car parked from (s)

        readonly GameManager g;
        readonly Track tk; readonly int N, M, pSlot; int userCam; // userCam: the player's view (he may change it on the lap)
        readonly int[] rivalAt;                  // slot -> rival index (-1 = the player)
        readonly AiDriver[] drv;                 // slot -> its driver (null = the player)
        readonly double[] sS, sLat, sX, sY, sH;  // slot: signed lap distance of the car centre, side, pose
        readonly double[] trav, vNow, stopT;     // m driven along the lap, speed, s stopped
        readonly int[] lastI; readonly bool[] parked;
        readonly double[] pace;                  // formation pace per track point (m/s)
        double t, maxT; float leaderParked = -1f, allParked = -1f;
        bool auto = true, autoEnd, ending, tvOn; float endT, shotT;
        int warn;                                // 0 none, 1 passed the car ahead, 2 far behind
        // texts (made once)
        readonly string tTitle, tSub, tSkip, tAutoGo, tAutoStop, tNoPass, tCatch, cEye, cTitle, cSub, eEye, eTitle, eSub;
        float wKey = -1f, wTitle, wSub, wSkip; readonly float[] wChip = new float[5];

        // ---- the pits (a Full start on a circuit with a pit lane: the lap starts in the garages)
        const double ExR = 6.0, RearAx = 1.5, ExV = 5.0, ExA = 2.5, LaneA = 6.0;  // out of a garage: turn radius (rear axle), CG ahead of the rear axle, speed, accel; accel in the lane
        const double PGap0 = 6.5, PGapV = 0.6, PGapK = 0.8;                        // following in the pits (centre to centre, along the path)
        const double RelGap = 0.6, RelStart = 0.8, CrewRun = 1.0, SimDt = 1.0 / 60; // s between releases at least; after the card; his turn: the crew clock runs from; shot mode's step
        const double RegroupAt = 420, RegroupD = 230, WaitFrom = 300, WaitOver = 1200, WaitMin = 0.4;
        const float CrewHeld = 2.0f, PitShotLen = 45f;                              // the crew's clock while the car waits (green 2.12, release 2.4); shot mode: the way out lasts
        readonly bool pits;
        readonly PitLane lane; readonly int side, bay; readonly double boxU;
        readonly int[] slotOf;                    // rival index -> slot
        readonly int[] relOrder, relPos;          // the release order (slots; the garage furthest down the lane first), slot -> its place in it
        readonly double[] pu0, pq0, pqF, pL1, pL12; // garage car: start centre u, centre |lat|; the fast lane's |lat| at its turn's end; its straight, straight + turn (m)
        readonly double[] sig, pv, relAt, handU, handAt; // m along its way out, speed, released at, handed to its physics at (lane u, time)
        readonly bool[] inPit;
        PitRun boxRun;                            // the player's car in its box / on its way out (posed only)
        int nextRel, inPitN, pitShot = -1; float pitShotT0;
        double lastRel = -9, relT0 = -1, pTurnAt = -1, pMoveAt = -1, handT = -1, tailAt, tvEndT = TvEnd;
        bool crewOn, regrouped; float crewT = CrewHeld; readonly System.Func<float> crewClock;
        readonly string pEye, pTitle, pSub, oEye, oTitle, oSub;

        bool Shot => g.shotIntro;
        float Clock => Shot ? shotT : (float)t;
        // the player's car is posed in the pits (no physics step: PreRaceRevs, FormPosedStep)
        public bool PlayerPosed => pits && inPit[pSlot];
        // the starting-tyres card is up over the car in its box (the releases wait for START)
        public bool CardWait => pits && g.startTyresOn && !g.shotIntro;

        public Formation(GameManager owner, bool fromPits)
        {
            g = owner; tk = g.track; N = tk.N;
            M = g.rivals.Count + 1; pSlot = Mathf.Clamp(g.playerSlot, 0, M - 1);
            userCam = g.camMode == TvMode ? TvMode : Mathf.Clamp(g.camMode, 0, 3);
            rivalAt = new int[M]; drv = new AiDriver[M];
            sS = new double[M]; sLat = new double[M]; sX = new double[M]; sY = new double[M]; sH = new double[M];
            trav = new double[M]; vNow = new double[M]; stopT = new double[M]; lastI = new int[M]; parked = new bool[M];
            double L = tk.length;
            for (int s = 0; s < M; s++)
            {
                int k = s == pSlot ? -1 : s < pSlot ? s : s - 1;
                rivalAt[s] = k; drv[s] = k >= 0 && k < g.rivals.Count ? g.rivals[k] : null;
                double ss = StartGrid.SlotS(tk, s); ss -= System.Math.Floor(ss / L) * L; if (ss > L * 0.5) ss -= L;
                sS[s] = ss; sLat[s] = StartGrid.SlotLat(tk, s);
                StartGrid.Pose(tk, s, out sX[s], out sY[s], out sH[s], out lastI[s]);
            }
            // the pace table: a share of the racing line's speed (wet: less), capped, with gentle ramps either way
            pace = new double[N];
            var ln = g.line; bool ok = ln != null && ln.speed != null && ln.N == N;
            double wet = System.Math.Sqrt(Mathf.Clamp01((float)Weather.TrackFactor(g.carSet, 1)));
            for (int i = 0; i < N; i++) pace[i] = ok ? System.Math.Min(PaceMax, System.Math.Max(9, PaceShare * ln.speed[i] * wet)) : 30;
            double ds = tk.ds;
            for (int r = 0; r < 2; r++) for (int i = N - 1; i >= 0; i--) { int j = (i + 1) % N; pace[i] = System.Math.Min(pace[i], System.Math.Sqrt(pace[j] * pace[j] + 2 * PaceBrake * ds)); }
            for (int r = 0; r < 2; r++) for (int i = 0; i < N; i++) { int j = (i + 1) % N; pace[j] = System.Math.Min(pace[j], System.Math.Sqrt(pace[i] * pace[i] + 2 * PaceAccel * ds)); }
            double avg = 0; for (int i = 0; i < N; i++) avg += pace[i]; avg = System.Math.Max(10, avg / N);
            maxT = 60 + 2.2 * L / avg; // a time-out (the lap takes about L / avg + the start and the stop)
            slotOf = new int[g.rivals.Count];
            for (int s = 0; s < M; s++) if (rivalAt[s] >= 0 && rivalAt[s] < slotOf.Length) slotOf[rivalAt[s]] = s;

            // the pits: every rival's garage, the player's box, the release order
            relOrder = new int[M]; relPos = new int[M];
            pu0 = new double[M]; pq0 = new double[M]; pqF = new double[M]; pL1 = new double[M]; pL12 = new double[M];
            sig = new double[M]; pv = new double[M]; relAt = new double[M]; handU = new double[M]; handAt = new double[M]; inPit = new bool[M];
            for (int s = 0; s < M; s++) { relOrder[s] = s; relPos[s] = s; }
            if (fromPits)
            {
                lane = Trackside.Lane; var pc = g.pitCrew;
                if (lane == null || pc == null || !g.PitLaneOn) throw new System.Exception("no pit lane");
                side = lane.side; bay = pc.PlayerBay;
                if (bay < 0 || bay >= lane.bayU.Length) throw new System.Exception("no pit box");
                boxU = lane.bayU[bay];
                var ou = new double[g.rivals.Count]; var ol = new double[g.rivals.Count];
                if (!g.PitOutLayout(ou, ol)) throw new System.Exception("no garage for every car");
                var key = new double[M];
                for (int s = 0; s < M; s++)
                {
                    if (s == pSlot) { key[s] = -boxU - 1e-6; continue; } // (his box before a garage car level with it)
                    int k = rivalAt[s];
                    pu0[s] = ou[k]; pq0[s] = side * ol[k]; pqF[s] = side * lane.BaseLat(pu0[s] + ExR);
                    pL1[s] = pq0[s] + RearAx - (pqF[s] + ExR);
                    if (pL1[s] < 0.5 || pu0[s] + ExR + 20 > lane.sExit) throw new System.Exception("garage too near the lane");
                    pL12[s] = pL1[s] + 0.5 * System.Math.PI * ExR;
                    key[s] = -pu0[s];
                }
                System.Array.Sort(key, relOrder); // the garage furthest down the lane first
                for (int k = 0; k < M; k++) relPos[relOrder[k]] = k;
                pits = true;
                crewClock = () => crewT;
                tvEndT = 1e9; maxT += 90; // (the way out of the pits first)
            }
            // texts
            tTitle = "FORMATION LAP"; tSub = "KEEP YOUR POSITION  ·  WARM YOUR TYRES"; tSkip = "SKIP TO START";
            tAutoGo = "AUTO  ·  PRESS GAS TO DRIVE"; tAutoStop = "AUTO  ·  STOPPING ON YOUR GRID SLOT"; tCatch = "CATCH UP WITH THE FIELD";
            int pp = Pred(pSlot);
            tNoPass = pp >= 0 && drv[pp] != null ? "NO OVERTAKING  ·  LET " + Code(drv[pp].who) + " BY" : "NO OVERTAKING";
            cEye = UiKit.Caps("Race start"); cTitle = "FORMATION LAP"; cSub = "KEEP YOUR POSITION  ·  WARM YOUR TYRES";
            eEye = UiKit.Caps("Formation lap"); eTitle = "BACK TO THE GRID"; eSub = "EVERY CAR TO ITS GRID SLOT";
            pEye = UiKit.Caps("Race start"); pTitle = "PIT EXIT OPEN"; pSub = "THE FIELD HEADS OUT FOR THE FORMATION LAP";
            oEye = UiKit.Caps("Formation lap"); oTitle = "OUT OF THE PITS"; oSub = "PIT LIMITER  ·  80 KM/H";
            g.ClearRecording();
            for (int s = 0; s < M; s++) if (drv[s] != null) { var d = drv[s]; d.formation = true; d.formCap = 0; d.formLat = sLat[s]; d.formLatW = 1; d.formWeave = 0; }
            if (pits)
            {
                // (last: everything above may throw; from here the cars move)
                PitReset();
            }
        }

        // ---------------------------------------------------------------- the lap
        double Pos(int s) => sS[s] + trav[s];
        // m to go to its slot: along the lap, exact (along the slot's heading) over the last metres
        double Rem(int s, FormulaCar c)
        {
            double rem = tk.length - trav[s];
            if (trav[s] > tk.length * 0.5 && rem < 30) rem = (sX[s] - c.x) * System.Math.Cos(sH[s]) + (sY[s] - c.y) * System.Math.Sin(sH[s]);
            return rem;
        }
        void Advance(int s, int i)
        {
            if (i < 0) return;
            int d = i - lastI[s]; if (d > N / 2) d -= N; else if (d < -N / 2) d += N;
            trav[s] += d * tk.ds; lastI[s] = i;
        }
        // the car this one follows: the one ahead in grid order; out of the pits the one released before it (none after
        // the regroup: every car to its own slot)
        int Pred(int s) => pits ? (regrouped ? -1 : relPos[s] > 0 ? relOrder[relPos[s] - 1] : -1) : s - 1;
        // where a car is along the lap (still in the pits: along its way out, as far behind as its garage is from the lane)
        double At(int s) => pits && inPit[s] ? XiPit(s) : Pos(s);
        double V(int s) => pits && inPit[s] ? pv[s] : vNow[s];
        // the speed this car may do now: the pace, the car ahead (grid order / out of the pits), its own slot at the end
        double Cap(int s, int i, double v, double rem)
        {
            if (parked[s]) return 0;
            double cap = pace[(i + 2) % N];
            int p = Pred(s);
            if (p >= 0)
            {
                double gap = At(p) - Pos(s), want = Gap0 + GapV * v;
                if (!pits && rem < StopZone && trav[s] > tk.length * 0.5) { double wEnd = sS[p] - sS[s] - 1.0; want = wEnd + (want - wEnd) * Mathf.Clamp01((float)(rem / StopZone)); }
                if (gap > want + 25) cap *= 1.12; // catching up
                cap = System.Math.Min(cap, System.Math.Max(0, V(p) + (gap - want) * GapK));
            }
            else if (pits && !regrouped)
            {
                // the first car out waits for the last one: down to 40% of the pace while the field is strung out
                double spread = Pos(s) - tailAt;
                cap *= System.Math.Max(WaitMin, System.Math.Min(1, 1 - (spread - WaitFrom) / WaitOver));
            }
            if (trav[s] > tk.length * 0.5) cap = System.Math.Min(cap, rem <= 0 ? 0 : System.Math.Sqrt(2 * StopA * System.Math.Max(0, rem - 0.1)));
            return cap;
        }
        // the last car of the field (the pits: still on its way out)
        void Tail() { double m = double.MaxValue; for (int s = 0; s < M; s++) m = System.Math.Min(m, At(s)); tailAt = m; }
        // stopped on (or near) its slot at the end of the lap
        void Park(int s, double v, double rem, double dt)
        {
            if (parked[s] || trav[s] < tk.length * 0.5) return;
            stopT[s] = v < 0.35 ? stopT[s] + dt : 0;
            if (v < 0.35 && (rem < 1.6 || (rem < 14 && stopT[s] > 2.0))) parked[s] = true;
        }
        // the slot's side of the grid: leaving it (first 40 m) and coming back (last LatZone m)
        double LatW(int s, double rem)
        {
            if (regrouped) return 1; // (placed on the slot's side)
            if (trav[s] < 40) return 1 - Mathf.Clamp01((float)(trav[s] / 40));
            if (trav[s] > tk.length * 0.5 && rem < LatZone) return Smooth01((float)((LatZone - rem) / 220));
            return 0;
        }

        // physics step: the player (time, his caps, the autopilot or his own input under the limiter)
        public CarInput PlayerStep(CarInput input)
        {
            if (!(Shot && pits)) t += H; // (shot mode out of the pits: the clock is ShotPose's)
            if (pits && !regrouped && !Shot)
            {
                Tail(); PitTick(H);
                if (inPitN == 0 && Pos(relOrder[0]) >= sS[0] + tk.length - RegroupAt) Regroup();
            }
            var c = g.car; int s = pSlot;
            Advance(s, g.idx);
            double v = System.Math.Sqrt(c.vx * c.vx + c.vy * c.vy); vNow[s] = v;
            double rem = Rem(s, c);
            Park(s, v, rem, H);
            c.boostOn = false; c.otOn = false;
            // the autopilot: out of the slot until the player takes over after the TV shots, and over the last metres
            if (!autoEnd && trav[s] > tk.length * 0.5 && rem < AutoDist) { autoEnd = true; auto = true; }
            if (auto && !autoEnd && t > tvEndT && (g.pedalGas > 0.1f || g.pedalBrake > 0.1f)) auto = false;
            // warnings
            warn = 0;
            int pr = Pred(s);
            if (!auto && pr >= 0) { double ahead = Pos(s) - At(pr); warn = ahead > 2 ? 1 : ahead < -160 ? 2 : 0; }
            Ends();
            if (auto || parked[s] || ending)
            {
                c.gridHold = true; // (no reverse at rest)
                if (parked[s] || g.idx < 0) return new CarInput(0, 0, 1);
                return Autopilot(Cap(s, g.idx, v, rem), sLat[s], LatW(s, rem), v);
            }
            c.gridHold = false;
            double k = (PlayerMax - v) / (PlayerMax * 0.04 + 0.5); // the formation limiter: the throttle fades out over the last ~3 km/h
            if (k < 1) input.throttle *= k > 0 ? k : 0;
            return input;
        }
        // pure pursuit on the racing line (towards a lateral offset by weight latW), pedals to the speed cap, gently
        CarInput Autopilot(double cap, double lat, double latW, double v)
        {
            var c = g.car; int i = g.idx;
            double Ld = 5 + 0.22 * v; int ia = (i + System.Math.Max(1, (int)System.Math.Round(Ld / tk.ds))) % N;
            double room = tk.HalfWidth(ia) - 1.0;
            double off = System.Math.Max(-room, System.Math.Min(room, g.line.off[ia]));
            if (latW > 0) off += (System.Math.Max(-room, System.Math.Min(room, lat)) - off) * System.Math.Min(1, latW);
            var pa = tk.pts[ia];
            double tx = pa.x + pa.nx * off - c.x, ty = pa.y + pa.ny * off - c.y;
            double ch = System.Math.Cos(c.heading), sh = System.Math.Sin(c.heading);
            double fx = ch * tx + sh * ty, fy = -sh * tx + ch * ty;
            double d2 = System.Math.Max(1.0, fx * fx + fy * fy);
            double delta = System.Math.Atan(c.cfg.wheelbase * 2 * fy / d2);
            double lockNow = c.lockAngle > 1e-4 ? c.lockAngle : c.cfg.maxLockDeg * System.Math.PI / 180;
            double steer = System.Math.Max(-1, System.Math.Min(1, -delta / lockNow));
            double err = cap - v;
            double thr = System.Math.Max(0, System.Math.Min(v < 12 ? 0.35 : 0.6, err * 0.35)), brk = System.Math.Max(0, System.Math.Min(1, -err * 0.45));
            if (cap < 0.05 && v < 0.6) brk = 1;
            if (brk > 0.02) thr = 0;
            return new CarInput(steer, thr, brk);
        }

        // physics step (instead of StepRivals' race code): think at 60 Hz with the formation caps, step every car
        public void RivalsStep()
        {
            var rv = g.rivals;
            if (g.aiTick++ % 4 == 0)
            {
                for (int s = 0; s < M; s++)
                {
                    var d = drv[s]; if (d == null || InPit(s)) continue;
                    var c = d.car; double v = System.Math.Sqrt(c.vx * c.vx + c.vy * c.vy); vNow[s] = v;
                    double rem = Rem(s, c);
                    Park(s, v, rem, 4 * H);
                    int i = d.idx >= 0 ? d.idx : lastI[s];
                    d.formCap = Cap(s, i, v, rem);
                    d.formLat = sLat[s]; d.formLatW = LatW(s, rem);
                    bool straight = g.line != null && i >= 0 && i < g.line.N && System.Math.Abs(g.line.curv[i]) < 0.0025;
                    double wv = straight && v > 18 && rem > 450 && t > TvEnd ? 0.9 * System.Math.Sin(t * 2.3 + s * 1.9) : 0;
                    d.formWeave += (wv - d.formWeave) * 0.1;
                }
                for (int k = 0; k < rv.Count; k++)
                {
                    var d = rv[k]; if (InPitR(k)) continue; // (in the pits: driven along its way out, PitTick)
                    d.Think(4 * H, g.simTime, rv, g.PsAiSees(), g.idx, g.playerLat);
                    var rc = d.car; rc.grade = WorldBuilder.Height != null ? WorldBuilder.Height.GradeAlong(rc.x, rc.y, rc.heading, d.idx) : 0;
                    if (d.idx >= 0) Traffic.Wall(rc, g.track.pts[d.idx], d.lateral, g.wallAt);
                }
                for (int s = 0; s < M; s++) if (drv[s] != null && !InPit(s)) Advance(s, drv[s].idx);
                bool pPosed = PlayerPosed;
                for (int i = 0; i < rv.Count; i++)
                {
                    if (InPitR(i)) continue;
                    for (int j = i + 1; j < rv.Count; j++) if (!InPitR(j)) g.RivalContact(i, j); // (not judged before lights out)
                    if (g.pRun == null && !pPosed) g.PlayerContact(i);
                }
            }
            for (int s = 0; s < M; s++)
            {
                var d = drv[s]; if (d == null || InPit(s)) continue;
                if (g.aiTick % 4 == 1) { WheelContact.Update(g.track, g.line, d.car, d.idx, d.lateral, g.rubber, g.marbles); Weather.Apply(g.track, g.line, d.car, d.idx, d.lateral, d.tyreSet); }
                var li = d.LastInput; double v = vNow[s];
                if (parked[s]) { d.car.gridHold = true; d.car.Step(new CarInput(0, 0, 1), H); }
                else { d.car.gridHold = v < 0.5 && li.throttle < 0.05; d.car.Step(li, H); }
            }
        }

        // ---------------------------------------------------------------- the pits: the way out (driven, not simulated)
        // every car back in its garage / box, nothing released (the start, and shot mode going back in time)
        void PitReset()
        {
            PitGarage.PitOutClear = true; // the idle crews and the walkers off the garage fronts (PitGarage, PeoplePits)
            t = 0; nextRel = 0; lastRel = -9; relT0 = pTurnAt = pMoveAt = handT = -1; crewT = CrewHeld; inPitN = M; regrouped = false;
            if (boxRun == null) boxRun = PitRun.InBox(lane, bay, g.playerPitKey, 0);
            for (int s = 0; s < M; s++)
            {
                sig[s] = pv[s] = 0; relAt[s] = handAt[s] = -1; inPit[s] = true; parked[s] = false; stopT[s] = 0;
                var d = drv[s]; if (d != null) { d.idx = -1; d.car.gridHold = true; } // (idx -1: the others' race craft does not see it)
                PosePit(s, 0, false);
            }
            var c = g.car; c.gridHold = true; g.idx = -1; g.prevIdx = -1;
            g.SnapDrawn();
        }

        // physics step while the player's car is posed in the pits (PreRaceRevs)
        public void PosedStep()
        {
            if (Shot || !pits) return;
            t += H;
            if (!regrouped) Tail();
            PitTick(H);
        }

        // one step of the pits: the card, the next release, every released car along its way out (each after the one
        // released before it), the hand-over to its physics at the end of the lane
        void PitTick(double dt)
        {
            if (!pits || inPitN == 0 || CardWait) return;
            if (relT0 < 0) relT0 = t + RelStart;
            if (nextRel < M && t >= relT0 && t - lastRel >= RelGap)
            {
                int s = relOrder[nextRel]; bool go = true;
                if (s == pSlot)
                {
                    // his turn: the crew's clock runs on from where it was held, the light goes green, then he goes
                    if (pTurnAt < 0) { pTurnAt = t; pMoveAt = t + CrewRun + (PitCrew.ReleaseT - CrewHeld); }
                    go = t >= pMoveAt;
                }
                if (go) { relAt[s] = t; lastRel = t; nextRel++; }
            }
            if (pTurnAt >= 0) crewT = Mathf.Min(CrewHeld + Mathf.Max(0f, (float)(t - pTurnAt - CrewRun)), PitCrew.ReleaseT + 1.9f);
            for (int k = 0; k < nextRel; k++)
            {
                int s = relOrder[k]; if (!inPit[s]) continue;
                bool box = s == pSlot, exit = !box && sig[s] < pL12[s];
                double a = box ? PitLane.AOut : exit ? ExA : LaneA, vmax = exit ? ExV : PitLane.Limiter;
                double v = System.Math.Min(vmax, pv[s] + a * dt);
                if (k > 0)
                {
                    int p = relOrder[k - 1];
                    double gap = At(p) - XiPit(s);
                    if (p == pSlot && inPit[p] && !box) gap = System.Math.Min(gap, boxU + sig[p] - CentreU(s)); // (out of a garage past his box: the real distance)
                    v = System.Math.Min(v, System.Math.Max(0, V(p) + (gap - PGap0 - PGapV * v) * PGapK));
                }
                bool accel = v > pv[s] + 1e-6;
                pv[s] = v; sig[s] += v * dt;
                if (CentreU(s) >= lane.sExit - 0.3) HandBack(s); else PosePit(s, v, accel);
            }
        }

        // a garage car's rear axle on its way out at m g along it: lane distance, |lat|, direction (du, dq). Straight out of
        // the garage, a quarter turn of ExR into the fast lane, then the lane's own path
        void Rear(int s, double gm, out double u, out double q, out double du, out double dq)
        {
            if (gm <= pL1[s]) { u = pu0[s]; q = pq0[s] + RearAx - gm; du = 0; dq = -1; return; }
            if (gm <= pL12[s])
            {
                double p = (gm - pL1[s]) / ExR, cp = System.Math.Cos(p), sp = System.Math.Sin(p);
                u = pu0[s] + ExR - ExR * cp; q = pqF[s] + ExR - ExR * sp; du = sp; dq = -cp; return;
            }
            u = pu0[s] + ExR + (gm - pL12[s]); q = side * lane.BaseLat(u);
            dq = side * lane.BaseLat(u + 1) - q; double l = System.Math.Sqrt(1 + dq * dq); du = 1 / l; dq /= l;
        }
        // where a car in the pits counts along the lane for the one behind it (a garage car: as far behind its turn's end
        // as it still has to go; the same as its real place once in the lane)
        double XiPit(int s)
        {
            if (s == pSlot) return boxU + sig[s];
            return pu0[s] + ExR + RearAx + (sig[s] - pL12[s]);
        }
        // a car's real centre along the lane
        double CentreU(int s)
        {
            if (s == pSlot) return boxU + sig[s];
            Rear(s, sig[s], out double u, out _, out double du, out _);
            return u + RearAx * du;
        }
        // a garage car's pose: the rear axle on its path, the car along it; k = the path's curvature (+ = left)
        void GaragePose(int s, out double x, out double y, out double h, out double k)
        {
            Rear(s, sig[s], out double u, out double q, out double du, out double dq);
            lane.Pos(u, side * q, out double rx, out double ry);
            lane.Pos(u + du * 0.2, side * (q + dq * 0.2), out double fx, out double fy);
            h = System.Math.Atan2(fy - ry, fx - rx);
            x = rx + RearAx * System.Math.Cos(h); y = ry + RearAx * System.Math.Sin(h);
            k = sig[s] > pL1[s] && sig[s] < pL12[s] ? side / ExR : 0; // (out of a garage on the left of the lane: a left turn)
        }
        // the car where its way out has it: pose, speed, steering, pedals, revs (sound, dash, wheels)
        void PosePit(int s, double v, bool accel)
        {
            if (s == pSlot) { PoseBox(v, accel); return; }
            var c = drv[s].car;
            GaragePose(s, out double x, out double y, out double h, out double k);
            c.x = x; c.y = y; c.heading = h; c.vx = v; c.vy = 0; c.r = v * k; c.delta = System.Math.Atan(c.cfg.wheelbase * k);
            c.ax = c.axLong = accel ? (sig[s] < pL12[s] ? ExA : LaneA) : 0; c.ay = v * v * k;
            c.throttle = accel ? 0.35 : v > 0.5 ? 0.12 : 0; c.brake = v > 0.3 ? 0 : 1;
            Revs(c, v);
        }
        // the player's car: in its box, then out of it on the lane's own path (PitRun, posed: as PreRace.PoseBox)
        void PoseBox(double v, bool accel)
        {
            var r = boxRun; var c = g.car; if (r == null) return;
            double u = System.Math.Min(boxU + sig[pSlot], lane.sExit - 0.3);
            r.phase = relAt[pSlot] >= 0 ? 2 : 1;
            r.u = u + 1; r.Step(0); double h1 = r.heading;
            r.u = u - 1; r.Step(0); double h0 = r.heading;
            r.u = u; r.v = v; r.Step(0);
            r.ApplyTo(c);
            double k = System.Math.Atan2(System.Math.Sin(h1 - h0), System.Math.Cos(h1 - h0)) / 2;
            c.delta = v > 0.3 ? System.Math.Atan(c.cfg.wheelbase * k) : 0; c.r = v * k;
            c.throttle = accel ? 0.5 : v > 1 ? 0.18 : 0; c.brake = v > 0.3 ? 0 : 1; c.axLong = accel ? PitLane.AOut : 0;
        }
        static void Revs(FormulaCar c, double v)
        {
            var tops = c.cfg.gearTopSpeeds; int gr = 1;
            if (tops != null && tops.Length > 0)
            {
                while (gr < tops.Length && v * 3.6 > tops[gr - 1] * 0.8) gr++;
                c.rpm = System.Math.Max(c.cfg.idleRpm, c.cfg.redline * v * 3.6 / System.Math.Max(1, tops[gr - 1]));
            }
            c.gear = gr; c.wR = v / c.cfg.wheelRadius;
        }

        // the end of the lane: the car to its physics (a rival to its AI) at the lane's speed and heading
        void HandBack(int s)
        {
            inPit[s] = false; inPitN--; handAt[s] = t;
            double v = pv[s], u = System.Math.Min(CentreU(s), lane.sExit);
            int i = lane.TrackIdx(u);
            handU[s] = u; lastI[s] = i; trav[s] = u - sS[s]; vNow[s] = v;
            if (s == pSlot)
            {
                var r = boxRun; var c = g.car;
                if (r != null) { r.phase = 2; r.u = u; r.v = v; r.Step(0); r.HandBack(c); r.Cancel(); boxRun = null; }
                c.delta = 0; c.gridHold = false; c.brake = 0;
                g.idx = -1; g.prevIdx = -1; g.steerReset = true; handT = t; tvEndT = t + 1.6;
                return;
            }
            var d = drv[s]; var rc = d.car;
            GaragePose(s, out double x, out double y, out double h, out _);
            d.Place(i, lane.BaseLat(u), v);
            rc.x = x; rc.y = y; rc.heading = h; rc.delta = 0; rc.r = 0; rc.gridHold = false; rc.brake = 0;
            Revs(rc, v); rc.wR = double.NaN;
            d.formCap = Cap(s, i, v, Rem(s, rc)); d.formLat = sLat[s]; d.formLatW = 0; d.formWeave = 0;
            if (!Shot) d.Think(4 * H, g.simTime, g.rivals, g.PsAiSees(), g.idx, g.playerLat); // (its own steering and pedals from this step)
        }

        // 420 m before the grid (under a cut to the TV shot from the front of the grid): every car 230 m before its own
        // slot, on the slot's side, in grid order, at the speed of the stop profile; from here each stops on its own slot
        void Regroup()
        {
            regrouped = true; PitGarage.PitOutClear = false; StopCrew();
            if (boxRun != null) { boxRun.Cancel(); boxRun = null; }
            double L = tk.length;
            for (int s = 0; s < M; s++)
            {
                inPit[s] = false;
                int i = Idx(sS[s] + L - RegroupD); var p = tk.pts[i];
                double v = System.Math.Min(pace[i], System.Math.Sqrt(2 * StopA * (RegroupD - 0.1)));
                double x = p.x + p.nx * sLat[s], y = p.y + p.ny * sLat[s], head = System.Math.Atan2(p.ty, p.tx);
                trav[s] = L - RegroupD; lastI[s] = i; vNow[s] = v; parked[s] = false; stopT[s] = 0;
                var d = drv[s]; var c = d != null ? d.car : g.car;
                if (d != null) d.Place(i, sLat[s], v);
                c.x = x; c.y = y; c.heading = head; c.vx = v; c.vy = 0; c.r = 0; c.delta = 0; c.gridHold = false;
                Revs(c, v); c.wR = double.NaN;
                if (d == null) { g.idx = -1; g.prevIdx = -1; g.steerReset = true; g.SnapDrawn(); }
            }
            inPitN = 0;
            for (int s = 0; s < M; s++)
            {
                var d = drv[s]; if (d == null) continue;
                d.formCap = Cap(s, d.idx, vNow[s], Rem(s, d.car)); d.formLat = sLat[s]; d.formLatW = 1; d.formWeave = 0;
            }
            if (!Shot) for (int s = 0; s < M; s++) if (drv[s] != null) drv[s].Think(4 * H, g.simTime, g.rivals, g.PsAiSees(), g.idx, g.playerLat);
            autoEnd = true; auto = true; warn = 0;
        }

        // the crew round his car in its box (from the start to just after his release): its stop clock held, then running
        void Crew(bool want)
        {
            var pc = g.pitCrew; if (pc == null) return;
            if (want && !crewOn) crewOn = pc.Begin(-1, bay, PlayerSuit.Current, Weather.Stripe(g.carSet), Weather.Stripe(g.carSet), 0f, g.PlayerPitModel, crewClock);
            else if (!want && crewOn) StopCrew();
        }
        void StopCrew() { if (!crewOn) return; crewOn = false; var pc = g.pitCrew; if (pc != null && pc.Owns(-1)) pc.Stop(); }

        bool InPit(int s) => pits && inPit[s];
        bool InPitR(int k) => pits && k >= 0 && k < slotOf.Length && inPit[slotOf[k]];

        // the end: every car parked (a moment later), the leader parked for long enough, a time-out
        void Ends()
        {
            if (ending) return;
            float tf = (float)t;
            bool all = true; for (int s = 0; s < M; s++) if (!parked[s]) { all = false; break; }
            if (parked[0] && leaderParked < 0f) leaderParked = tf;
            if (all && allParked < 0f) allParked = tf;
            if ((allParked >= 0f && tf - allParked > AllHold) || (leaderParked >= 0f && tf - leaderParked > LeaderWait) || t > maxT) Skip();
        }
        void Skip() { if (!ending) { ending = true; endT = 0f; } }

        // ---------------------------------------------------------------- cameras (LateUpdate)
        // false = the game's own camera (the player's view)
        public bool Frame()
        {
            if (g.model == null || g.cam == null || g.car == null) { g.FormAbort(); return false; }
            if (Shot) { shotT = Mathf.Max(0f, g.shotIntroT - g.formShotBase); ShotPose(shotT); }
            else if (ending && !g.Paused)
            {
                endT += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                if (endT >= Dip) { g.FormDone(); return false; }
            }
            float tc = Clock;
            int shot = pits ? (EndShot ? 2 : -1) : tc < ShotA ? 0 : tc < TvEnd ? 1 : EndShot ? 2 : -1;
            bool pitCams = pits && !regrouped && !(Shot && shotT >= PitShotLen);
            int ps = -1; float pst = 0f;
            if (pitCams)
            {
                ps = PitShot(out pst);
                if (ps != pitShot) { pitShot = ps; pitShotT0 = (float)t; }
                Crew(ps >= 0 && ps <= 3); // (the crew goes under the cut away from his release)
                shot = ps < 0 ? -1 : 3;
            }
            else Crew(false);
            if (shot < 0)
            {
                if (tvOn) Handback(); else userCam = g.camMode;
                return false;
            }
            if (!tvOn) { tvOn = true; g.camMode = TvMode; }
            Vector3 pos; Quaternion rot; float fov;
            Vector3 cp = g.model.transform.position;
            if (shot == 3) PitCam(ps, ps >= 4 ? (float)t - pitShotT0 : pst, cp, out pos, out rot, out fov);
            else if (shot == 0)
            {
                // the field pulls away: low at the track edge 75 m ahead of pole, long lens on the player's car
                Vector3 p = TrackAt(sS[0] + 75, out _, out Vector3 n, out int i);
                float side = sLat[0] >= 0 ? 1f : -1f, edge = Mathf.Min((float)tk.HalfWidth(i) + 1.0f, (float)g.wallAt - 0.6f);
                pos = p + n * (side * edge) + Vector3.up * 0.8f;
                pos = OnGround(pos, i, 0.8f); // (p is the centre line's height: a verge or bank above it would bury the lens)
                Vector3 subj = cp + Vector3.up * 0.5f; float dist = Mathf.Max(5f, (subj - pos).magnitude);
                fov = Fit(Mathf.Clamp(2f * Mathf.Atan(6.5f / dist) * Mathf.Rad2Deg, 5f, 40f));
                rot = Quaternion.LookRotation(subj - pos, Vector3.up) * Shake(0.06f, 0.5f, 3.7f, tc);
            }
            else if (shot == 1)
            {
                // high behind the player's car, the field streaming away ahead of him
                float e = Smooth01((tc - ShotA) / ShotB);
                Vector3 f = Flat(g.model.transform.forward), r = Vector3.Cross(Vector3.up, f);
                pos = cp - f * (30f - 4f * e) + r * (6f - 3f * e) + Vector3.up * (16f + 2f * e);
                pos = Above(pos, 6f);
                fov = Fit(48f);
                rot = Quaternion.LookRotation(cp + f * 40f - pos, Vector3.up) * Shake(0.15f, 0.4f, 8.1f, tc);
            }
            else
            {
                // back to the grid: low from the front of the grid, long lens on the player's car coming to its slot
                Vector3 p = TrackAt(sS[0] + 38, out _, out Vector3 n, out int i);
                float side = sLat[pSlot] >= 0 ? 1f : -1f, edge = Mathf.Min((float)tk.HalfWidth(i) - 0.6f, (float)g.wallAt - 0.6f);
                pos = p + n * (side * edge) + Vector3.up * 0.7f;
                pos = OnGround(pos, i, 0.7f);
                Vector3 subj = cp + Vector3.up * 0.5f; float dist = Mathf.Max(5f, (subj - pos).magnitude);
                fov = Fit(Mathf.Clamp(2f * Mathf.Atan(5f / dist) * Mathf.Rad2Deg, 4f, 40f));
                rot = Quaternion.LookRotation(subj - pos, Vector3.up) * Shake(0.05f, 0.5f, 12.3f, tc);
            }
            g.cam.transform.SetPositionAndRotation(pos, rot);
            g.cam.fieldOfView = fov; g.cam.nearClipPlane = ChaseNear;
            g.camVel = Vector3.zero;
            g.CockpitBits(false); // seen from outside: helmet and halo, the driver's head and hands
            return true;
        }
        bool EndShot => Shot ? ShotLap >= ShotEnd && ShotLap < ShotParked : autoEnd;
        float ShotLap => pits ? shotT - PitShotLen + TvEnd : shotT; // shot mode: the time on the lap (from the pits: after the way out)

        // ---------------------------------------------------------------- the pits' TV shots
        // which one now: 0 his car in its box (under the card), 1 high over the pit lane / 2 the pit exit, in turn while the
        // others leave, 3 his release (high, ahead of the box), 4 alongside him down the lane, 5 the pit exit as he comes
        // out; -1 his own view (from the track on). st: s into it (where it is known from the state alone)
        int PitShot(out float st)
        {
            float tf = (float)t;
            st = tf - pitShotT0;
            if (pTurnAt < 0 && (relT0 < 0 || t < relT0 + 0.7)) { st = tf; return 0; }
            if (pTurnAt < 0) { float w = tf - (float)relT0 - 0.7f; int seg = (int)(w / 4.5f); st = w - seg * 4.5f; return (seg & 1) == 0 ? 1 : 2; }
            if (inPit[pSlot])
            {
                double u = boxU + sig[pSlot];
                if (u < boxU + 12 && t < pMoveAt + 3.5) { st = (float)(t - pTurnAt); return 3; }
                return u < lane.sExit - 60 ? 4 : 5;
            }
            return t < handT + 1.3 ? 5 : -1;
        }
        Vector3 LanePt(double u, double q, float up)
        {
            lane.Pos(u, side * q, out double x, out double y);
            var p = new Vector3((float)x, 0f, (float)y); p.y = WorldBuilder.H(p.x, p.z) + up;
            return p;
        }
        void PitCam(int ps, float st, Vector3 cp, out Vector3 pos, out Quaternion rot, out float fov)
        {
            double qF = side * lane.BaseLat(boxU), qB = side * lane.bayLat[bay];
            float tc = (float)t;
            if (ps == 0)
            {
                // his car in its box from ahead, high on the lane's dividing line: the crew round it, the garage behind
                float e = Smooth01(st / 7f);
                pos = LanePt(boxU + 8.6 - 0.8 * e, qF + 2.3, 2.3f + 0.2f * e);
                Vector3 subj = cp + Vector3.up * 0.45f + (LanePt(boxU, qB + 2.0, 0f) - LanePt(boxU, qB, 0f)) * 0.25f;
                fov = Fit(44f - 3f * e);
                rot = Quaternion.LookRotation(subj - pos, Vector3.up) * Shake(0.15f, 0.5f, 41.3f, tc);
            }
            else if (ps == 1)
            {
                // high over the pit lane behind his box, down the lane: the cars ahead pulling out of their garages
                float e = Smooth01(st / 4.5f);
                pos = LanePt(boxU - 15 + 2.5 * e, qF + 0.9, 8.6f - 0.8f * e);
                fov = Fit(52f);
                rot = Quaternion.LookRotation(LanePt(boxU + 28, qB + 0.5, 0.4f) - pos, Vector3.up) * Shake(0.18f, 0.35f, 43.7f, tc);
            }
            else if (ps == 2 || ps == 5)
            {
                // the pit exit: off the track past the end of the lane, long lens back up the exit (5: on him)
                Vector3 p = TrackAt(lane.sExit + 26, out _, out Vector3 n, out int i);
                float edge = Mathf.Min((float)tk.HalfWidth(i) + 2.2f, (float)g.wallAt - 0.8f);
                pos = OnGround(p + n * (side * edge) + Vector3.up * 1.25f, i, 1.25f);
                Vector3 subj = ps == 5 ? cp + Vector3.up * 0.5f : LanePt(lane.sExit - 28, side * lane.BaseLat(lane.sExit - 28), 0.6f);
                float dist = Mathf.Max(4f, (subj - pos).magnitude);
                fov = Fit(ps == 5 ? Mathf.Clamp(2f * Mathf.Atan(4.8f / dist) * Mathf.Rad2Deg, 9f, 45f) : 26f);
                rot = Quaternion.LookRotation(subj - pos, Vector3.up) * Shake(0.1f, 0.5f, 47.9f, tc);
            }
            else if (ps == 3)
            {
                // his release: high on the dividing line ahead of the box, the car pulling out towards us, the crew behind
                pos = LanePt(boxU + 17, qF + 2.2, 3.4f);
                Vector3 subj = cp + Vector3.up * 0.4f; float dist = Mathf.Max(4f, (subj - pos).magnitude);
                fov = Fit(Mathf.Clamp(2f * Mathf.Atan(5.2f / dist) * Mathf.Rad2Deg, 22f, 46f));
                rot = Quaternion.LookRotation(subj - pos, Vector3.up) * Shake(0.12f, 0.6f, 49.1f, tc);
            }
            else
            {
                // alongside him down the lane: on the garage side of the fast lane, a touch ahead, the pit wall behind him
                double u = boxU + sig[pSlot];
                pos = LanePt(u + 2.5, qF + 3.1, 2.2f);
                fov = Fit(40f);
                rot = Quaternion.LookRotation(cp + Vector3.up * 0.35f - pos, Vector3.up) * Shake(0.2f, 0.9f, 53.3f, tc);
            }
        }

        // the player's own camera back (a clean cut: no chase swoop)
        void Handback()
        {
            tvOn = false;
            g.camMode = userCam; g.tvWasOn = true; g.camVel = Vector3.zero; g.tvCur = -1; g.tvCarIdx = -1;
            if (userCam == 2) g.cam.fieldOfView = g.fovCockpit;
            else if (userCam == 3) g.cam.fieldOfView = g.fovCockpit + 11f + 0.06f * g.haloBackPct;
            else if (userCam != TvMode) g.cam.fieldOfView = Fit(g.fovChase);
        }

        // ---------------------------------------------------------------- the end: everything back
        // snap = the lap is over (the cars onto their slots, lap state reset); false = dropped (a new start, an error)
        public void Finish(bool snap)
        {
            try
            {
                // the pits: the crew away, the box free, the garage fronts back; a car still in the pits goes to its slot
                // whatever the end (it must not stay in a garage)
                StopCrew();
                if (boxRun != null) { boxRun.Cancel(); boxRun = null; }
                bool posed = PlayerPosed;
                if (pits) PitGarage.PitOutClear = false;
                for (int s = 0; s < M; s++)
                {
                    var d = drv[s]; if (d == null) continue;
                    d.formation = false; d.formCap = double.MaxValue; d.formLatW = 0; d.formWeave = 0;
                    if ((!snap && !InPit(s)) || !g.rivals.Contains(d)) continue;
                    StartGrid.Pose(tk, s, out double x, out double y, out double h, out int i);
                    d.Place(i, sLat[s]); d.car.x = x; d.car.y = y; d.car.heading = h; d.car.delta = 0;
                    d.lapStart = d.lastLap = d.bestLap = double.NaN; d.car.gridHold = true;
                }
                if (pits) { for (int s = 0; s < M; s++) inPit[s] = false; inPitN = 0; }
                if (tvOn) Handback(); else g.camMode = userCam;
                if (!snap && posed && g.car != null && g.track == tk) g.ParkOnGrid();
                if (snap && g.car != null && g.track == tk)
                {
                    g.ParkOnGrid();
                    g.lapStart = null; g.pLap = 0; g.lapNo = 1; g.cut = false; g.lastValid = true; g.offTime = g.wrongTime = 0;
                    g.gridThr = 0; g.gridRpm = System.Math.Max(g.car.cfg.idleRpm, g.car.rpm); g.jumped = false; g.raceTime = 0;
                    g.steerReset = true; g.HudReset(false); g.ClearRecording();
                    g.tvWasOn = true; g.camVel = Vector3.zero;
                }
            }
            catch (System.Exception e) { Debug.LogWarning("Formation finish: " + e.Message); }
        }

        // ---------------------------------------------------------------- shot mode: the cars posed along the lap at tf
        bool shotLapped; // shot mode: past the way out of the pits (every car out, the lap posed)
        void ShotPose(float tf)
        {
            if (pits)
            {
                if (tf < PitShotLen)
                {
                    // the way out re-driven up to tf (the same code as the race; from the start again for an earlier time)
                    if (shotLapped || tf < t - 1e-6) { shotLapped = false; PitReset(); }
                    while (t + SimDt * 0.5 < tf) { t += SimDt; Tail(); PitTick(SimDt); }
                    for (int s = 0; s < M; s++) if (!inPit[s]) ShotRun(s, tf);
                    auto = true; autoEnd = false; warn = 0;
                    return;
                }
                if (!shotLapped)
                {
                    shotLapped = true; StopCrew(); PitGarage.PitOutClear = false;
                    if (boxRun != null) { boxRun.Cancel(); boxRun = null; }
                    for (int s = 0; s < M; s++) inPit[s] = false;
                    inPitN = 0;
                }
                tf = ShotLap;
            }
            double L = tk.length;
            for (int s = 0; s < M; s++)
            {
                double along, lat, v; int i;
                if (tf < TvEnd)
                {
                    double go = System.Math.Max(0, tf - 0.55 * s), tr = 0.9 * go * go; v = 1.8 * go;
                    along = sS[s] + tr; i = Idx(along);
                    lat = sLat[s] + (g.line.off[i] - sLat[s]) * Smooth01((float)(tr / 40));
                }
                else if (tf < ShotEnd)
                {
                    v = 36; along = sS[0] + 650 + 36 * (tf - TvEnd) - s * 26; i = Idx(along);
                    lat = g.line.off[i] + 0.8 * System.Math.Sin(tf * 2.3 + s * 1.9);
                }
                else
                {
                    double dt = System.Math.Max(0, 34.5 + 0.35 * s - tf), rem = System.Math.Min(400, 0.5 * StopA * dt * dt); v = StopA * dt;
                    along = sS[s] + L - rem; i = Idx(along);
                    lat = g.line.off[i] + (sLat[s] - g.line.off[i]) * Smooth01((float)((LatZone - rem) / 220));
                }
                PoseLap(s, i, lat, v);
            }
            auto = true; autoEnd = tf >= ShotEnd; warn = 0;
        }
        // shot mode: a car on the lap at track point i, offset lat, speed v (heading along the racing line)
        void PoseLap(int s, int i, double lat, double v)
        {
            double room = tk.HalfWidth(i) - 1.0; lat = System.Math.Max(-room, System.Math.Min(room, lat));
            int a = (i + N - 1) % N, b = (i + 1) % N;
            double head = System.Math.Atan2(g.line.y[b] - g.line.y[a], g.line.x[b] - g.line.x[a]);
            var d = drv[s];
            if (d != null) { d.Place(i, lat, v); d.car.heading = head; d.car.gridHold = false; return; }
            var c = g.car; var p = tk.pts[i];
            c.x = p.x + p.nx * lat; c.y = p.y + p.ny * lat; c.heading = head; c.vx = v; c.vy = 0; c.r = 0; c.delta = 0;
            g.SnapDrawn();
        }
        // shot mode: a car out of the pits, along the track at the lane's speed, from the lane's edge onto the racing line
        void ShotRun(int s, double tf)
        {
            double along = handU[s] + PitLane.Limiter * System.Math.Max(0, tf - handAt[s]); int i = Idx(along);
            double lat0 = lane.BaseLat(handU[s]);
            PoseLap(s, i, lat0 + (g.line.off[i] - lat0) * Smooth01((float)((along - handU[s]) / 150)), PitLane.Limiter);
        }
        int Idx(double along) { int i = (int)System.Math.Round(along / tk.ds); return ((i % N) + N) % N; }

        // ---------------------------------------------------------------- overlays
        // TV shots: letterbox, a lower third, SKIP; true = no HUD. The player's own view: false (Hud draws over the HUD).
        public bool Gui()
        {
            if (CardWait || !tvOn) return false; // (the starting-tyres card over the box: TyrePit draws it)
            var et = Event.current.type;
            float W = Screen.width, Hs = Screen.height, lb = UiKit.U(18f);
            g.HudInit(); Measure();
            if (et == EventType.Repaint)
            {
                UiKit.Rect(new Rect(0, 0, W, lb), Color.black); UiKit.Rect(new Rect(0, Hs - lb, W, lb), Color.black);
                bool end = EndShot; float tc = Clock;
                if (pits && !end)
                {
                    // the pits: "pit exit open" while the others leave, "out of the pits" from his turn to the track
                    float tf = (float)t;
                    if (pTurnAt < 0) { float a0 = relT0 < 0 ? 0f : Mathf.Clamp01((tf - (float)relT0 - 1.0f) / 0.4f); if (a0 > 0.01f) Lower(pEye, pTitle, pSub, lb, a0); }
                    else
                    {
                        float a1 = Mathf.Clamp01((tf - (float)pTurnAt - 0.4f) / 0.4f) * (handT >= 0 ? Mathf.Clamp01(((float)handT + 1.2f - tf) / 0.3f) : 1f);
                        if (a1 > 0.01f) Lower(oEye, oTitle, oSub, lb, a1);
                    }
                }
                else
                {
                    float a = end ? 1f : Mathf.Clamp01((tc - 0.3f) / 0.4f) * Mathf.Clamp01((TvEnd - 0.15f - tc) / 0.3f);
                    if (a > 0.01f) Lower(end ? eEye : cEye, end ? eTitle : cTitle, end ? eSub : cSub, lb, a);
                }
            }
            SkipButton(Hs - lb - UiKit.U(12) - UiKit.U(24), true);
            if (et == EventType.Repaint) Black();
            return true;
        }
        // the player's own view: the formation banner, a hint, SKIP and the dip at the end
        public void Hud()
        {
            if (tvOn) return;
            var et = Event.current.type;
            Measure();
            float y = g.hudT + g.S(2);
            if (et == EventType.Repaint)
            {
                // banner: red block + glass, top centre
                float h = g.S(24), tw = wTitle + g.S(20), sw = wSub + g.S(24), w = tw + sw;
                float x = Mathf.Round(Screen.width * 0.5f - w * 0.5f);
                g.RR(new Rect(x, y, tw, h), HudAccent, 8, 0, 0, 8);
                TF(new Rect(x, y, tw, h), tTitle, UiKit.Black, 9.5f, Color.white, TextAnchor.MiddleCenter);
                g.RR(new Rect(x + tw, y, sw, h), HudPanel, 0, 8, 8, 0);
                TF(new Rect(x + tw + g.S(12), y, sw, h), tSub, UiKit.Semi, 7.5f, Color.white);
                // hint / warning chip
                int ci = autoEnd ? 1 : auto ? 0 : warn == 1 ? 2 : warn == 2 ? 3 : -1;
                if (ci >= 0)
                {
                    string ct = ci == 0 ? tAutoGo : ci == 1 ? tAutoStop : ci == 2 ? tNoPass : tCatch;
                    bool hot = ci == 2 && Mathf.Repeat(Time.unscaledTime * 1.6f, 1f) < 0.55f;
                    float cw = wChip[ci] + g.S(26), chh = g.S(18), cx = Mathf.Round(Screen.width * 0.5f - cw * 0.5f), cy = y + h + g.S(36);
                    Color bg = ci == 2 ? (hot ? HudYellow : HudPanel) : ci == 3 ? HudPanel : new Color(0.03f, 0.04f, 0.06f, 0.82f);
                    Color fg = ci == 2 ? (hot ? new Color(0.05f, 0.05f, 0.06f) : HudYellow) : ci == 3 ? HudAmber : HudCyan;
                    Disc(new Rect(cx, cy, cw, chh), bg);
                    TF(new Rect(cx, cy, cw, chh), ct, UiKit.Bold, 6.8f, fg, TextAnchor.MiddleCenter);
                }
            }
            if (!ending) SkipButton(y + g.S(28), false);
            if (et == EventType.Repaint) Black();
        }
        void SkipButton(float y, bool tv)
        {
            if (ending && !Shot) return;
            float w = wSkip + g.S(30), h = g.S(22);
            var r = tv ? new Rect(UiKit.Safe.xMax - UiKit.U(16) - w, y, w, h) : new Rect(Mathf.Round(Screen.width * 0.5f - w * 0.5f), y, w, h);
            if (g.PillBtn(r, tSkip, null, HudAccent, false, 7.5f) && !Shot) Skip();
        }
        void Black()
        {
            if (!ending) return;
            float a = Mathf.Clamp01(endT / Dip);
            if (a > 0.004f) UiKit.Rect(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, a));
        }
        // text widths, once per screen size (measuring allocates)
        void Measure()
        {
            if (wKey == Screen.height) return;
            wKey = Screen.height;
            wTitle = UiKit.Width(tTitle, UiKit.Black, 9.5f); wSub = UiKit.Width(tSub, UiKit.Semi, 7.5f); wSkip = UiKit.Width(tSkip, UiKit.Bold, 7.5f);
            wChip[0] = UiKit.Width(tAutoGo, UiKit.Bold, 6.8f); wChip[1] = UiKit.Width(tAutoStop, UiKit.Bold, 6.8f);
            wChip[2] = UiKit.Width(tNoPass, UiKit.Bold, 6.8f); wChip[3] = UiKit.Width(tCatch, UiKit.Bold, 6.8f);
            wChip[4] = Mathf.Max(Mathf.Max(UiKit.Width(cTitle, UiKit.Black, 12.5f), UiKit.Width(cSub, UiKit.Semi, 7.6f)), Mathf.Max(UiKit.Width(eTitle, UiKit.Black, 12.5f), UiKit.Width(eSub, UiKit.Semi, 7.6f)));
            if (pits) wChip[4] = Mathf.Max(wChip[4], Mathf.Max(Mathf.Max(UiKit.Width(pTitle, UiKit.Black, 12.5f), UiKit.Width(pSub, UiKit.Semi, 7.6f)), Mathf.Max(UiKit.Width(oTitle, UiKit.Black, 12.5f), UiKit.Width(oSub, UiKit.Semi, 7.6f))));
        }
        // the F1-TV lower third, bottom left (eyebrow, title bar, sub bar)
        void Lower(string eye, string title, string sub, float lb, float a)
        {
            var safe = UiKit.Safe;
            float pad = UiKit.U(10), h1 = UiKit.U(27), h2 = UiKit.U(17), eh = UiKit.U(13), gap = UiKit.U(3);
            float w = wChip[4] + 2f * pad + UiKit.U(4);
            float x = safe.x + UiKit.U(18), y0 = safe.yMax - lb - UiKit.U(16) - (eh + gap + h1 + h2);
            UiKit.PushAlpha(a);
            UiKit.Rect(new Rect(x, y0 + UiKit.U(2), UiKit.U(3), eh - UiKit.U(4)), UiKit.AccentHi);
            UiKit.TextShadow(new Rect(x + UiKit.U(7), y0, w, eh), eye, UiKit.Bold, 6.6f, new Color(1f, 1f, 1f, 0.92f));
            float y1 = y0 + eh + gap;
            UiKit.Rect(new Rect(x, y1, w, h1), new Color(0.035f, 0.04f, 0.055f, 0.9f));
            UiKit.Rect(new Rect(x, y1, UiKit.U(3), h1 + h2), UiKit.Accent);
            UiKit.Text(new Rect(x + pad, y1, w - pad, h1), title, UiKit.Black, 12.5f, Color.white);
            UiKit.Rect(new Rect(x, y1 + h1, w, h2), new Color(0.13f, 0.14f, 0.17f, 0.88f));
            UiKit.Text(new Rect(x + pad, y1 + h1, w - pad, h2), sub, UiKit.Semi, 7.6f, new Color(0.86f, 0.88f, 0.92f, 1f));
            UiKit.PopAlpha();
        }

        // ---------------------------------------------------------------- helpers
        Vector3 TrackAt(double s, out Vector3 tangent, out Vector3 normal, out int idx)
        {
            double fi = s / tk.ds;
            int i0 = (int)System.Math.Floor(fi); float a = (float)(fi - i0);
            i0 = ((i0 % N) + N) % N; int i1 = (i0 + 1) % N;
            var p = tk.pts[i0]; var q = tk.pts[i1];
            float x = (float)(p.x + (q.x - p.x) * a), z = (float)(p.y + (q.y - p.y) * a);
            tangent = Flat(new Vector3((float)(p.tx + (q.tx - p.tx) * a), 0f, (float)(p.ty + (q.ty - p.ty) * a)));
            normal = Flat(new Vector3((float)(p.nx + (q.nx - p.nx) * a), 0f, (float)(p.ny + (q.ny - p.ny) * a)));
            idx = a < 0.5f ? i0 : i1;
            return new Vector3(x, WorldBuilder.H(x, z), z);
        }
        float Fit(float fov)
        {
            float asp = Mathf.Max(0.5f, g.cam.aspect);
            return asp > 16f / 9f ? 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * (16f / 9f) / asp) : fov;
        }
        static Quaternion Shake(float amp, float hz, float seed, float time)
        {
            float tt = time * hz;
            return Quaternion.Euler((Mathf.PerlinNoise(tt, seed) - 0.5f) * 2f * amp, (Mathf.PerlinNoise(seed + 13.1f, tt * 0.9f) - 0.5f) * 2.4f * amp, (Mathf.PerlinNoise(tt * 0.7f, seed + 31.7f) - 0.5f) * 1.2f * amp);
        }
        static Vector3 Above(Vector3 p, float clear) { if (WorldBuilder.Height != null) p.y = Mathf.Max(p.y, WorldBuilder.H(p.x, p.z) + clear); return p; }
        // never under the ground where it stands: the surface of the track's own level at point i (under a bridge, the
        // lower leg), the lens at least `clear` over it (Adi: the formation lap's TV shot showed no ground)
        static Vector3 OnGround(Vector3 p, int i, float clear) { if (WorldBuilder.Height != null) p.y = Mathf.Max(p.y, WorldBuilder.HOn(i, p.x, p.z) + clear); return p; }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward; }
        static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
    }
}
