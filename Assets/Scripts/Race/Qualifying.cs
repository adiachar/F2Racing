// Qualifying.cs — the qualifying session of a race weekend, and the weekend's session flow (part of GameManager).
//  * Qualifying: a timed session (MenuUI.QualiMinutes, game time). The player drives alone on track with a few
//    rivals running for show; every rival's timing is simulated: runs of out lap + two flying laps, back to the
//    garage, out again; the last run times its flying lap to start just before the flag. A lap's time is the
//    driver's own AI speed profile at this circuit (RacingLine.SpeedProfile with his pace, as AiDriver builds it)
//    with a spread from his consistency, a rare mistake (slow or deleted lap) and track evolution through the session.
//  * The player starts on a flying lap (QualiFlyingStart): at speed 700-1500 m before the line; a 3, 2, 1, GO countdown
//    while an autopilot holds the line (QualiInput), the player drives from GO; timed from the line.
//  * Chequered flag: a lap started before it still counts (the player's too). "END" fast-forwards the session.
//  * Weekend flow: Qualifying -> results -> race from that grid; or skip qualifying and start from the menu's grid
//    position (rivals ordered by pace). Championship rounds use the whole season field (Season.cs); a career race
//    starts from the saved grid (CareerSession.cs: qualifying cannot be retried, skipping it = from the back).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;
using static HudDraw;
using static HudPalette;

public sealed class Qualifying
{
    public sealed class Entry
    {
        public DriverProfile who;            // null = the player
        public bool Player => who == null;
        public string name, team; public Color colour;
        public double best = double.NaN, last = double.NaN, shownAt = -100;
        public bool lastPb, lastDeleted; public int laps;
        // simulated running (rivals), live through the session (Adi, Dec 19: "I want it to happen while I do my
        // qualifying lap"): garage -> out lap -> two flying laps -> in lap -> garage; each sector and lap shows when it
        // would really end. phase: 0 garage, 1 out lap, 2 flying, 3 in lap
        public double baseLap, lapEndAt = double.PositiveInfinity, curLap; public bool curDeleted; public int runLaps;
        public int phase, run, secDone; public double nextAt = double.PositiveInfinity, lapAt, garageUntil = double.PositiveInfinity;
        public readonly double[] curS = new double[3], bestS = { double.NaN, double.NaN, double.NaN };
        public readonly int[] curCol = new int[3], lastCol = new int[3]; // 0 none, 1 yellow, 2 green, 3 purple
    }

    public readonly List<Entry> entries = new List<Entry>();
    public readonly double length; public double clock; public bool flag;
    public readonly string circuit;
    readonly System.Random rng;
    // the share of a clean lap in each sector (from the line's speed profile: SetSectors); the session's best sectors
    // (rivals and the player: ShareSectors)
    readonly double[] secShare = { 1.0 / 3, 1.0 / 3, 1.0 / 3 };
    public readonly double[] sessionS = { double.NaN, double.NaN, double.NaN };
    // what changed, for the HUD: version (any time or sector shown), poleChanges / poleBy (a new provisional pole)
    public int version, poleChanges; public Entry poleBy, lastBy; double fastest = double.NaN;
    const double OutLap = 1.30, InLap = 1.25; // out / in lap in clean laps (2.55 together, as before)

    public Qualifying(double length, string circuit, int seed) { this.length = length; this.circuit = circuit; rng = new System.Random(seed); }

    // the player's place now (0 = no time yet): O(cars), only when a time changed (GameManager.QualiUpdate)
    public int PlayerPos()
    {
        Entry me = null; foreach (var e in entries) if (e.Player) { me = e; break; }
        if (me == null || double.IsNaN(me.best)) return 0;
        int p = 1; foreach (var e in entries) if (!e.Player && !double.IsNaN(e.best) && e.best < me.best) p++;
        return p;
    }

    public double Left => System.Math.Max(0, length - clock);

    public void AddPlayer(string name, string team, Color c) => entries.Add(new Entry { who = null, name = name, team = team, colour = c });

    public void AddRival(DriverProfile who, double baseLap)
    {
        var e = new Entry { who = who, name = who.name, team = who.team, colour = new Color(who.r, who.g, who.b), baseLap = baseLap };
        entries.Add(e);
        double leave = length * (0.03 + 0.4 * rng.NextDouble()); // out of the garage some time in the first part
        e.phase = 0; e.lapAt = leave + baseLap * InLap;           // his first flying lap starts after the out lap
        e.nextAt = leave;
    }

    // the time share of each sector on a clean lap (s0 + s1 + s2 = 1)
    public void SetSectors(double s0, double s1, double s2)
    {
        double t = s0 + s1 + s2; if (!(t > 0)) return;
        secShare[0] = s0 / t; secShare[1] = s1 / t; secShare[2] = s2 / t;
    }

    // the player's best sectors (the HUD's SectorTimer.overall) and the rivals' share one session best both ways, so
    // purple means the fastest of the whole field. No allocation.
    public void ShareSectors(double[] overall)
    {
        for (int k = 0; k < 3; k++)
        {
            double a = overall[k], b = sessionS[k];
            if (double.IsNaN(a)) { if (!double.IsNaN(b)) overall[k] = b; }
            else if (double.IsNaN(b) || a < b) sessionS[k] = a;
            else overall[k] = b;
        }
    }

    double Gauss() { double u = 1 - rng.NextDouble(), v = rng.NextDouble(); return System.Math.Sqrt(-2 * System.Math.Log(u)) * System.Math.Cos(2 * System.Math.PI * v); }

    // a flying lap starting at "at" (no lap starts after the flag). Push model: the first run is a banker lap (a
    // little slower, fewer mistakes), the second lap of a run is on used tyres, the last chance before the flag is the
    // hardest push (quicker, more mistakes); track evolution through the session; a spread from his consistency.
    void StartLap(Entry e, double at)
    {
        if (at >= length) { e.phase = 0; e.lapEndAt = e.nextAt = double.PositiveInfinity; return; }
        double cons = Mathf.Clamp01((float)e.who.consistency);
        double spread = 0.0015 + 0.009 * (1 - cons);
        double evo = 1 - 0.006 * System.Math.Min(1, at / length); // more rubber, faster track
        bool second = e.runLaps % 2 == 1, banker = e.run == 0 && !second, last = at > length - e.baseLap * 1.5;
        double push = (banker ? 1.002 : 1) * (second ? 1.0025 : 1) * (last ? 0.9985 : 1);
        double risk = (banker ? 0.6 : 1) * (last ? 1.3 : 1);
        double clean = e.baseLap * evo * push * (1 + spread * Gauss());
        // sectors: the clean lap split by the circuit's shares with a little noise of their own
        double sum = 0;
        for (int k = 0; k < 3; k++) { e.curS[k] = secShare[k] * (1 + 0.004 * Gauss()); sum += e.curS[k]; }
        for (int k = 0; k < 3; k++) e.curS[k] *= clean / sum;
        double t = clean;
        e.curDeleted = false;
        if (rng.NextDouble() < (0.03 + 0.22 * (1 - cons)) * risk)
        {
            if (rng.NextDouble() < 0.4) e.curDeleted = true;              // track limits
            else { double m = e.baseLap * (0.01 + 0.04 * rng.NextDouble()); t += m; e.curS[rng.Next(3)] += m; } // a mistake in one sector
        }
        e.curLap = t; e.lapAt = at; e.lapEndAt = at + t; e.phase = 2; e.secDone = 0;
        for (int k = 0; k < 3; k++) e.curCol[k] = 0;
        e.nextAt = at + e.curS[0];
    }

    void Sector(Entry e, int k)
    {
        double s = e.curS[k]; e.secDone = k + 1;
        bool pb = double.IsNaN(e.bestS[k]) || s < e.bestS[k];
        if (e.curDeleted && k == 2) { e.curCol[k] = 1; version++; return; }
        if (pb) e.bestS[k] = s;
        if (double.IsNaN(sessionS[k]) || s <= sessionS[k]) { sessionS[k] = s; e.curCol[k] = 3; }
        else e.curCol[k] = pb ? 2 : 1;
        version++;
    }

    void Complete(Entry e)
    {
        e.laps++; e.last = e.curLap; e.lastDeleted = e.curDeleted; e.shownAt = e.lapEndAt;
        e.lastPb = !e.curDeleted && (double.IsNaN(e.best) || e.curLap < e.best);
        if (e.lastPb) e.best = e.curLap;
        for (int k = 0; k < 3; k++) e.lastCol[k] = e.curCol[k];
        if (e.lastPb) lastBy = e;
        Pole(e);
        version++;
    }

    void Pole(Entry e)
    {
        if (!e.lastPb || !(double.IsNaN(fastest) || e.best < fastest - 1e-9)) return;
        fastest = e.best; poleBy = e; poleChanges++;
    }

    // every rival's events up to "until", in order: each is one comparison a frame until it is due (no allocation)
    void Advance(double until)
    {
        foreach (var e in entries)
        {
            if (e.Player) continue;
            int guard = 0;
            while (e.nextAt <= until && guard++ < 500) // (500: END fast-forwards a whole session at once)
            {
                double now = e.nextAt;
                switch (e.phase)
                {
                    case 0: // leaves the garage: the out lap
                        e.phase = 1; e.nextAt = e.lapAt; version++;
                        break;
                    case 1: // the out lap ends at the line: a flying lap
                        StartLap(e, now); version++;
                        break;
                    case 2:
                        if (e.secDone < 2)
                        {
                            Sector(e, e.secDone); // sector 1 or 2 done: the next split, or the line
                            e.nextAt = e.secDone == 1 ? e.lapAt + e.curS[0] + e.curS[1] : e.lapEndAt;
                            break;
                        }
                        Sector(e, 2); Complete(e); e.runLaps++;
                        if (e.runLaps % 2 == 1) { StartLap(e, now); break; } // second flying lap straight on
                        // in lap, time in the garage, out lap; the last run is timed to start its lap just before the flag
                        e.run++;
                        double inOut = e.baseLap * (InLap + OutLap), next = now + inOut + 60 + 90 * rng.NextDouble(), earliest = now + inOut + 30;
                        if (next >= length && earliest < length) next = System.Math.Max(earliest, length - 2 - 15 * rng.NextDouble());
                        e.phase = 3; e.lapAt = next; e.nextAt = now + e.baseLap * InLap; e.lapEndAt = double.PositiveInfinity;
                        e.garageUntil = next < length ? next - e.baseLap * OutLap : double.PositiveInfinity;
                        break;
                    case 3: // back in the garage
                        e.phase = 0; e.nextAt = e.garageUntil; version++;
                        break;
                    default: e.nextAt = double.PositiveInfinity; break;
                }
            }
        }
    }

    public void Tick(double dt) { if (dt > 0) { clock += dt; Advance(clock); } }

    public void SetPlayerBest(double? best)
    {
        foreach (var e in entries)
        {
            if (!e.Player || !best.HasValue) continue;
            if (double.IsNaN(e.best) || best.Value < e.best - 1e-9) { e.best = best.Value; e.last = best.Value; e.lastPb = true; e.shownAt = clock; e.laps++; Pole(e); version++; }
        }
    }

    // the flag has fallen and the player is in: every lap still running completes, the session is over
    public void Finish() { if (clock < length) clock = length; Advance(double.PositiveInfinity); }

    public double Fastest { get { double b = double.NaN; foreach (var e in entries) if (!double.IsNaN(e.best) && (double.IsNaN(b) || e.best < b)) b = e.best; return b; } }

    // the classification: fastest first; drivers without a time at the back (rivals by pace, then the player)
    public List<Entry> Classified() { var l = new List<Entry>(entries.Count); ClassifiedInto(l); return l; }
    // the same into a list the caller keeps (the live timing HUD: no new list every frame)
    public void ClassifiedInto(List<Entry> l) { l.Clear(); l.AddRange(entries); l.Sort(ByTime); }
    static readonly System.Comparison<Entry> ByTime = (a, b) =>
    {
        bool na = double.IsNaN(a.best), nb = double.IsNaN(b.best);
        if (na != nb) return na ? 1 : -1;
        if (!na) return a.best.CompareTo(b.best);
        if (a.Player != b.Player) return a.Player ? 1 : -1;
        return a.baseLap.CompareTo(b.baseLap);
    };

    public static string Fmt(double t)
    {
        if (double.IsNaN(t) || double.IsInfinity(t) || t <= 0) return "—";
        int m = (int)(t / 60); return $"{m}:{t - m * 60:00.000}";
    }
    public static string Clock(double t) { int s = Mathf.CeilToInt((float)t); return $"{s / 60}:{s % 60:00}"; }
}

public partial class GameManager
{
    // ---------------------------------------------------------------- weekend session flow (hooks in StartSession,
    // SetupRivals, ChooseGridSlot, Update, OnGUI and FinishRace)
    Qualifying quali;                    // the running qualifying session (null = none)
    bool qualiSession;                   // the session being started / running is qualifying
    int sessionMode;                     // MenuUI mode of the running weekend: 0 quick race, 1 weekend, 2 championship
    List<DriverProfile> raceField;       // rivals in grid order for the race (null = the quick race's spread of the grid)
    int gridSlotOverride = -1;           // the player's slot from qualifying (-1 = the start menu's "Grid position")
    bool pendingGrid;                    // the next race start uses raceField / gridSlotOverride from qualifying
    int qFlagLap = -1; double qPrevTime;
    const int QualiOnTrack = 0;          // rivals driven on track during qualifying (for show). 0 since Dec 20 (Adi: "it's better if you don't have any other rivals on the lap while I am qualifying ... traffic"): a clear track for his laps, as practice; the field still runs live in the timing (5 before)

    bool InSeasonRound => sessionMode == MenuUI.ModeChampionship && Season.Active && !Season.Over;

    // StartSession, before the circuit is built
    void PrepareSession()
    {
        sessionMode = ui.mode;
        if (sessionMode == MenuUI.ModeChampionship && Season.Active && !Season.Over) { mapIdx = Season.CircuitIndex(Season.Data.round); playground = false; } // (LoadMap sets it again)
        if (CareerMode.Now != null) { CareerEventSession(); return; } // a career event: its circuit, laps and field (CareerSession.cs)
        qualiSession = ui.quali && !playground;
        quali = null;
        if (qualiSession) raceLaps = 0;
        CareerSession(); // the tier's car, difficulty, no-retry rules, the round's progress saved (CareerSession.cs)
        if (!qualiSession && raceLaps > 0)
        {
            if (!pendingGrid) { raceField = sessionMode == MenuUI.ModeQuick ? null : PaceOrder(WeekendField()); gridSlotOverride = -1; if (InSeasonRound) CareerGrid(); }
            pendingGrid = false;
        }
        ui.quali = false;
    }

    // StartSession, after the car is reset: the qualifying timing and the player's livery
    void SessionStarted()
    {
        if (model != null)
        {
            // the car and his suit: the team's in a career round, else the team he picked (MenuTeams.cs, Dec 12) or his own livery
            int qt = QuickTeamNow;
            model.SetLivery(PlayerSuit.ForSession(InSeasonRound || qt >= 0, InSeasonRound ? Season.Data.team : qt, liveryIdx));
        }
        if (!qualiSession || line == null) { qualiSession = false; return; }
        bestLap = lastLap = null; lapNo = 1;
        quali = new Qualifying(MenuUI.QualiMinutes[ui.qualiIdx] * 60.0, MapNames[mapIdx], System.Environment.TickCount);
        quali.AddPlayer(Season.PlayerName, InSeasonRound ? Season.Teams[Season.Data.team] : "", InSeasonRound ? Season.TeamColour(Season.Data.team) : new Color(1f, 0.25f, 0.2f));
        CalibrateQualiPace(); // the AI's real lap vs its profile, once per session (QualiPace.cs)
        foreach (var who in WeekendField()) quali.AddRival(who, BaseLap(who));
        quali.SetSectors(SectorShare(0), SectorShare(1), SectorShare(2)); // the rivals' sector splits (once per session)
        qFlagLap = -1; qPrevTime = raceTime; qPoleSeen = 0; qMyPos = 0; qPosVer = -1;
        float qShot = DebugShots.GetF(DebugShots.Query(), "qtime", 0f); if (qShot > 0) quali.Tick(qShot); // screenshots: the session qtime= s on (WebGL shot mode only)
        Flash($"Qualifying  ·  {MenuUI.QualiMinutes[ui.qualiIdx]} min");
    }

    // the share of a clean lap's time in sector k here: the racing line's speed profile over the sector's points
    // (SectorMap's splits, as the HUD's timing). Once per session.
    double SectorShare(int k)
    {
        SectorMap.Ends(track.def, out double f1, out double f2);
        int N = track.N, a = k == 0 ? 0 : (int)System.Math.Round((k == 1 ? f1 : f2) * N), b = k == 2 ? N : (int)System.Math.Round((k == 0 ? f1 : f2) * N);
        double t = 0;
        for (int i = a; i < b && i < line.speed.Length; i++) t += track.ds / System.Math.Max(5.0, line.speed[i]);
        return t;
    }

    // the rivals of this weekend
    List<DriverProfile> WeekendField()
    {
        if (InSeasonRound) return Season.Field();
        return QuickField(RivalCounts[rivalIdx], null);   // whole teams, front to back, and his team-mate (as the quick race: GameManagerMate.cs)
    }
    static List<DriverProfile> PaceOrder(List<DriverProfile> l) { var o = new List<DriverProfile>(l); o.Sort((a, b) => b.pace.CompareTo(a.pace)); return o; }

    // a rival's clean qualifying lap here: his own speed profile on this line, as AiDriver builds it, scaled by how much
    // slower the AI really drives than its profile (QualiPace.cs: measured once per session)
    readonly double[] qRatios = { 1.03, 1.03, 1.03 };
    CarConfig QualiCar()
    {
        var rc = CarConfig.ForClass(classIdx); ScaleAero(rc); rc.compound = Weather.PhysicsCompound(Weather.BestSet());
        return rc;
    }
    AiTuning QualiTune() { var tune = AiTuning.ForGame(Circuits.At(builtFor), classIdx, AeroPct); tune.grip *= Weather.TrackFactor(Weather.BestSet(), 1); return tune; } // as the race's rivals (GameManager.SetupRivals)
    void CalibrateQualiPace()
    {
        var tune = QualiTune(); double diff = DiffScale[diffIdx];
        QualiPace.Measure(track, line, QualiCar, tune, diff, qRatios, WorldBuilder.Height);
    }
    double BaseLap(DriverProfile who)
    {
        double t = QualiPace.ProfileLap(line, QualiCar(), QualiTune(), RivalLevel(who), who.pace); // (Easy: the top two at EasyTopPace's level, GameManager.RivalLevel)
        return t > 0 ? QualiPace.Lap(t, who.pace, qRatios) : RefLap() * 1.03;
    }

    // SetupRivals: the field for this session (null = the quick race's own picks). May change the car count.
    List<DriverProfile> SessionField(ref int count)
    {
        if (playground || line == null) return null;
        if (qualiSession)
        {
            var f = WeekendField(); var l = new List<DriverProfile>();
            int n = Mathf.Min(QualiOnTrack, f.Count);
            for (int k = 0; k < n; k++) l.Add(f[n == 1 ? 0 : Mathf.RoundToInt(k * (f.Count - 1) / (float)(n - 1))]);
            count = l.Count; return l;
        }
        if (raceLaps > 0 && raceField != null) { count = Mathf.Min(raceField.Count, StartGrid.Slots - 1); return raceField; }
        return null;
    }

    // SetupRivals, after the cars are made: in qualifying the show cars are spread round the lap, already rolling
    void AfterSetupRivals()
    {
        if (!qualiSession || track == null || line == null) return;
        int n = rivals.Count;
        for (int k = 0; k < n; k++)
        {
            int i = (track.N - 30 + (k + 1) * track.N / (n + 1)) % track.N;
            rivals[k].Place(i, line.off[i], System.Math.Min(line.speed[i], 22));
        }
        rivalReact.Clear(); for (int k = 0; k < n; k++) rivalReact.Add(0); // rolling already: no start reaction
    }

    // ResetCar: qualifying starts with a flying lap (Adi, Dec 18: "the car should feel like it had already done one lap
    // and is giving me control, far behind the line; starting from zero near the line wastes the first lap"). The car
    // is put on the racing line 700-1500 m before the timing line, on a straight where the line accelerates, already
    // at the line's speed there (x0.95) in the matching gear. Only the car's starting state is set: its physics and the
    // rules are unchanged, and the lap is timed from the first crossing of the line as before. false: not qualifying.
    const double QualiRunIn = 700, QualiRunInMax = 1500;
    bool QualiFlyingStart()
    {
        if (!qualiSession || track == null || line == null || line.N != track.N) return false;
        int N = track.N, back = Mathf.Max(1, (int)(QualiRunIn / track.ds)), max = Mathf.Min(N / 2, (int)(QualiRunInMax / track.ds));
        int at = (N - back) % N;
        for (int k = back; k <= max; k++)
        {
            int i = (N - k) % N; bool ok = true;
            // a straight: the line accelerates here and for the next ~120 m, with little curvature
            for (int j = 0; j * track.ds < 120 && ok; j++) { int q = (i + j) % N; ok = line.phase[q] > 0 && System.Math.Abs(line.curv[q]) < 0.004; }
            if (ok) { at = i; break; }
        }
        var p = track.pts[at]; double off = line.off[at];
        car.x = p.x + p.nx * off; car.y = p.y + p.ny * off; car.heading = System.Math.Atan2(p.ty, p.tx);
        float v = (float)(line.speed[at] * 0.95);
        car.vx = v; car.vy = 0; car.r = 0; car.gear = NetGear(car, v); car.wR = double.NaN;
        qHandOn = true; qCount = -1; // the countdown: the car drives itself until GO (QualiInput)
        return true;
    }

    // The hand-over (Adi, Dec 18: "add the timer before handing over the control"): for QualiHand seconds a countdown
    // (3, 2, 1, GO) shows while an autopilot holds the car on the racing line at 95 % of its speed; at GO the player
    // drives. Only the car's input is set (pure pursuit, as the formation lap's autopilot); nothing allocates.
    const double QualiHand = 3.6; // (the "3" pops in at 0.6 s, as the loading page's 0.7 s dissolve ends: SessionFade.cs)
    bool qHandOn; int qCount = -1;
    static readonly string[] QCountText = { "GO", "1", "2", "3" };
    CarInput QualiInput(CarInput input)
    {
        if (!qHandOn) return input;
        bool demo = CareerDemo.Now.Driving; // a career task's demo and count use this autopilot too (CareerSession.cs: CareerDemoRun ends it)
        if (track == null || line == null || (!demo && (!qualiSession || raceTime >= QualiHand))) { qHandOn = false; qCount = demo ? -1 : 0; steerReset = true; return input; }
        if (demo)
        {
            if (CareerDemo.Now.Kind == CareerKind.Launch) return new CarInput(0, raceTime < Countdown ? LaunchControl.Mid : 1, 0); // the revs in the band, then the floor (StartInput makes the launch of it)
            var drv = CareerDemo.Now.driver; // a rival's driver at the wheel of the car shown (CareerDemoDrive): a whole corner needs more than this pursuit
            if (drv != null && ReferenceEquals(drv.car, car)) return drv.Think(H, simTime, rivals, null, -1, 0);
        }
        int N = track.N, i = idx >= 0 ? idx : track.Nearest(car.x, car.y).idx;
        double v = System.Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
        double Ld = 5 + 0.22 * v; int ia = (i + System.Math.Max(1, (int)System.Math.Round(Ld / track.ds))) % N;
        var pa = track.pts[ia]; double off = line.off[ia];
        double tx = pa.x + pa.nx * off - car.x, ty = pa.y + pa.ny * off - car.y;
        double ch = System.Math.Cos(car.heading), sh = System.Math.Sin(car.heading);
        double fx = ch * tx + sh * ty, fy = -sh * tx + ch * ty;
        double delta = System.Math.Atan(car.cfg.wheelbase * 2 * fy / System.Math.Max(1.0, fx * fx + fy * fy));
        double lockNow = car.lockAngle > 1e-4 ? car.lockAngle : car.cfg.maxLockDeg * System.Math.PI / 180;
        double steer = System.Math.Max(-1, System.Math.Min(1, -delta / lockNow));
        double err = line.speed[i] * 0.95 - v;
        double thr = System.Math.Max(0, System.Math.Min(1, err * 0.5 + 0.6)), brk = System.Math.Max(0, System.Math.Min(1, -err * 0.3));
        if (brk > 0.02) thr = 0;
        return new CarInput(steer, thr, brk);
    }
    // every frame (QualiUpdate): which number shows (3, 2, 1, then GO for GoShow seconds; -1 none)
    const double GoShow = 0.9;
    void QualiCountdown()
    {
        if (CareerDemo.Now.Phase != CareerDemo.None) { if (qHandOn || qCount >= 0) qCount = CareerDemo.Now.Phase == CareerDemo.Count ? CareerDemo.Now.Number : CareerDemo.Now.Phase == CareerDemo.Go ? 0 : -1; } // a career task's own count (CareerSession.cs)
        else if (qHandOn) qCount = Mathf.Clamp(Mathf.CeilToInt((float)(QualiHand - raceTime)), 1, 3);
        else if (qCount >= 0) qCount = raceTime < QualiHand + GoShow ? 0 : -1;
    }
    // RaceHud (OnGUI): the number, big in the middle of the screen, popping in each second; the line under it
    void DrawQualiCountdown()
    {
        if (qCount < 0 || Event.current.type != EventType.Repaint) return;
        float f = (float)(qCount > 0 ? 1.0 - (QualiHand - raceTime - (qCount - 1)) : (raceTime - QualiHand) / GoShow); // 0..1 within its second
        bool demo = CareerDemo.Now.Phase != CareerDemo.None; // (a plain count until the career's own drawing is in: UI/CareerBrief.cs)
        if (demo) f = qCount > 0 ? CareerDemo.Now.Frac : CareerDemo.Now.T;
        f = Mathf.Clamp01(f);
        float a = qCount > 0 ? Mathf.Clamp01(f * 6f) * Mathf.Clamp01((1f - f) * 5f + 0.3f) : 1f - f;
        float size = (qCount > 0 ? 56f : 46f) * (1.25f - 0.25f * Mathf.Clamp01(f * 4f));
        var old = Fade(a);
        float cy = Screen.height * 0.27f; // above the banners and flashes (Flash: 0.43 of the height), so they never overlap
        TF(new Rect(0, cy - S(40), Screen.width, S(60)), QCountText[qCount], UiKit.Black, size, qCount > 0 ? HudYellow : HudGreen, TextAnchor.MiddleCenter);
        TF(new Rect(0, cy + S(18), Screen.width, S(18)), demo ? "" : qCount > 0 ? "FLYING LAP  ·  YOU TAKE OVER AT GO" : "YOUR CAR  ·  TIMING STARTS AT THE LINE", UiKit.Semi, 9f, Color.white, TextAnchor.MiddleCenter);
        GUI.color = old;
    }

    // ChooseGridSlot: the slot qualifying gave the player (-1 = the menu's choice)
    int GridSlotOverride(int cars) => raceLaps > 0 && raceField != null && gridSlotOverride >= 0 ? Mathf.Min(gridSlotOverride, cars - 1) : -1;

    // Update, every frame: the qualifying clock (game time) and the flag
    void QualiUpdate()
    {
        QualiCountdown(); // the flying start's 3, 2, 1, GO (nothing unless it runs)
        if (quali == null) return;
        double d = raceTime - qPrevTime; qPrevTime = raceTime;
        if (Paused || d <= 0) return;
        quali.SetPlayerBest(bestLap);
        quali.Tick(d);
        if (quali.poleChanges != qPoleSeen && quali.poleBy != null) // a new provisional pole (once per pole, not per frame)
        {
            qPoleSeen = quali.poleChanges; var p = quali.poleBy;
            Banner("PROVISIONAL POLE", (p.Player ? "YOU" : Code(p.who)) + "  " + Qualifying.Fmt(p.best), HudPurple);
            qPoleBanner = true;
        }
        // a rival beat your time (Adi, Dec 19: "to check if anyone is out-qualifying me"): your new place, once per change
        if (quali.version != qPosVer)
        {
            qPosVer = quali.version; int pos = quali.PlayerPos(); var by = quali.lastBy;
            if (qMyPos > 0 && pos > qMyPos && by != null && !by.Player && !qPoleBanner)
                Banner("YOU DROP TO P" + pos, Code(by.who) + " BEATS YOU  ·  " + Qualifying.Fmt(by.best), HudYellow);
            qMyPos = pos;
        }
        qPoleBanner = false;
        if (!quali.flag && quali.clock >= quali.length)
        {
            quali.flag = true; qFlagLap = lapStart.HasValue ? lapNo : -1;
            Flash(qFlagLap >= 0 ? "Chequered flag: finish your lap" : "Chequered flag");
        }
        if (quali.flag && (qFlagLap < 0 || lapNo != qFlagLap || !lapStart.HasValue)) EndQuali();
    }

    void EndQuali()
    {
        if (quali == null) return;
        quali.SetPlayerBest(bestLap);
        quali.Finish();
        ui.season.ShowQuali(quali);
        ui.page = MenuUI.Page.QualiResult;
        quali = null;
    }

    // "START RACE" on the qualifying results: the grid in classified order
    void RaceFromQuali()
    {
        var q = ui.season.lastQuali; if (q == null) return;
        var order = q.Classified();
        raceField = new List<DriverProfile>(); gridSlotOverride = 0;
        for (int i = 0; i < order.Count; i++) { if (order[i].Player) gridSlotOverride = i; else raceField.Add(order[i].who); }
        pendingGrid = true;
        ui.BeginLoading(false);
    }

    // OnGUI: menu choices of the weekend flow
    void SessionChoice(MenuUI.Choice c)
    {
        if (c == MenuUI.Choice.StartRace) RaceFromQuali();
    }

    // FinishRace, after the results are shown: places gained, fastest lap, and the championship. retiredLap >= 0: the
    // player retired on that lap (0 = before lights out; RaceRetire.cs): a DNF, no points
    void RaceFinished(MenuUI.Row[] rows, int retiredLap = -1)
    {
        int n = rows.Length; if (n == 0) return;
        bool dnf = retiredLap >= 0;
        var order = new List<int>(); for (int i = 0; i < n; i++) order.Add(i);
        order.Sort((a, b) => rows[b].progress.CompareTo(rows[a].progress));
        int finish = order.IndexOf(0) + 1, start = playerSlot + 1;
        int fl = -1; for (int i = 0; i < n; i++) if (!double.IsNaN(rows[i].best) && rows[i].best > 0 && (fl < 0 || rows[i].best < rows[fl].best)) fl = i;
        string note = "";
        if (n > 1)
        {
            int g = start - finish;
            note = dnf ? $"Grid P{start}  ·  " + (retiredLap > 0 ? $"Retired on lap {retiredLap}" : "Retired before the start")
                       : $"Grid P{start} → P{finish} ({(g > 0 ? "+" + g + " places" : g < 0 ? g + " places" : "no change")})";
            if (fl >= 0) note += $"  ·  Fastest lap {rows[fl].name} {Qualifying.Fmt(rows[fl].best)}";
        }
        ui.seasonNext = false;
        if (InSeasonRound && mapIdx == Season.CircuitIndex(Season.Data.round))
        {
            // roster ids: row 0 = the player, row i + 1 = rivals[i]
            int Id(int row) => row == 0 ? 0 : Season.IdOf(rivals[row - 1].who);
            var ids = new int[n]; for (int p = 0; p < n; p++) ids[p] = Id(order[p]);
            var grid = new int[n];
            for (int s = 0, k = 0; s < n; s++) grid[s] = s == playerSlot ? 0 : (k < rivals.Count ? Season.IdOf(rivals[k++].who) : -1);
            var o = Season.Record(ids, grid, fl >= 0 ? Id(fl) : -1, dnf);
            string ch = o.rankBefore == 0 ? $"Championship P{o.rankAfter}" : $"Championship P{o.rankAfter} ({(o.rankBefore > o.rankAfter ? "up " + (o.rankBefore - o.rankAfter) : o.rankBefore < o.rankAfter ? "down " + (o.rankAfter - o.rankBefore) : "same")})";
            note += $"  ·  <b>+{o.pointsGained} pts</b>  ·  {ch}";
            ui.seasonNext = true;
        }
        ui.resultNote = note;
        if (CareerMode.Now != null) CareerMode.Finish(dnf ? double.NaN : finish, dnf ? "Retired" : null); // a career race: its stars (XP: CareerXp)
        CareerXp();
    }

    // HUD during qualifying (top left, in the timing tower's place): the session clock and END in the header, then the
    // live classification. Tap the rows: the whole list or the top three and the cars round you.
    void DrawQualiHud()
    {
        if (quali == null) return;
        // re-sorted only when a time changed (was every frame): the live rivals' events bump quali.version
        if (qFor != quali || qVer != quali.version || qList.Count != quali.entries.Count) { qFor = quali; qVer = quali.version; quali.ClassifiedInto(qList); qBest = quali.Fastest; }
        var list = qList; double best = qBest;
        float x = hudL, y = hudT, w = S(150), rh = S(15), hh = S(24);
        float bottom = tilt ? BrakeRect.y - S(8) : Screen.height - S(48);
        int me = 0; for (int i = 0; i < list.Count; i++) if (list[i].Player) { me = i; break; }
        int fit = Mathf.Max(3, (int)((bottom - y - hh - S(10)) / rh));
        int rows = Mathf.Min(towerFull ? fit : Mathf.Min(fit, 6), list.Count);
        bool meShown = me < rows;
        int show = meShown ? rows : rows - 1, total = show + (meShown ? 0 : 1);
        float rowsTop = y + hh + S(2), height = hh + S(4) + total * rh + (meShown ? 0 : S(5));

        Glass(new Rect(x, y, w, height), 8f);
        // header: red Q tag, session clock (or the chequered flag), END
        float tagW = S(24);
        RR(new Rect(x, y, tagW, hh), HudAccent, 8, 0, 0, 0);
        TF(new Rect(x, y, tagW, hh), "Q", UiKit.Black, 11f, Color.white, TextAnchor.MiddleCenter);
        if (quali.flag)
        {
            float cs = S(3.2f), fx = x + tagW + S(8), fy = y + hh * 0.5f - cs * 2;
            for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) UiKit.Rect(new Rect(fx + i * cs, fy + j * cs, cs, cs), (i + j) % 2 == 0 ? Color.white : new Color(0.08f, 0.08f, 0.1f));
            TF(new Rect(fx + 4 * cs + S(5), y, S(60), hh), "FLAG", UiKit.Black, 10f, Color.white);
        }
        else
        {
            TF(new Rect(x + tagW + S(8), y + S(1), S(60), hh), QualiClockText(quali.Left), UiKit.Black, 12f, quali.Left < 60 ? HudYellow : Color.white);
            TF(new Rect(x + tagW + S(8), y, S(84), hh), "QUALIFYING", UiKit.Semi, 5.6f, HudFaint, TextAnchor.MiddleRight);
        }
        if (PillBtn(new Rect(x + w - S(38), y + S(4), S(34), hh - S(8)), "END", null, HudAccent, false, 6.5f)) { EndQuali(); return; }
        UiKit.Rect(new Rect(x, y + hh, w, Mathf.Max(1f, S(0.5f))), new Color(1f, 1f, 1f, 0.07f));

        float ry = rowsTop;
        for (int r = 0; r < total; r++)
        {
            int i = r < show ? r : me;
            if (r == show && !meShown) { UiKit.Rect(new Rect(x + S(8), ry + S(2), w - S(16), Mathf.Max(1f, S(0.6f))), new Color(1f, 1f, 1f, 0.14f)); ry += S(5); }
            var e = list[i];
            bool fresh = quali.clock - e.shownAt < 4;
            int colK = fresh ? (e.lastDeleted ? 1 : !double.IsNaN(e.best) && e.best <= best + 1e-9 && e.lastPb ? 2 : e.lastPb ? 3 : 4) : 0;
            var row = new Rect(x + S(1), ry, w - S(2), rh);
            if (e.Player) UiKit.Gradient(row, MeLeft, MeRight, 0f, true);
            if (fresh && colK > 0) UiKit.Rect(new Rect(x + S(1), ry + S(2), S(2), rh - S(4)), QualiCols[colK], 1f);
            TF(new Rect(x, ry, S(18), rh), HudNum.Int(i + 1), UiKit.Bold, 8.5f, Color.white, TextAnchor.MiddleCenter);
            UiKit.Rect(new Rect(x + S(19), ry + S(3.5f), S(2.2f), rh - S(7)), e.colour, 1f);
            TF(new Rect(x + S(25), ry, S(34), rh), e.Player ? "YOU" : Code(e.who), UiKit.Bold, 8.5f, Color.white);
            if (!e.Player) QualiStatus(x + S(60), ry, rh, e);
            TF(new Rect(x + S(60), ry, w - S(68), rh), QualiRowText(r, i, e.best, best, colK), UiKit.Semi, 7.8f, colK == 0 && double.IsNaN(e.best) ? HudFaint : QualiCols[colK], TextAnchor.MiddleRight);
            ry += rh;
        }
        if (GUI.Button(new Rect(x, rowsTop, w, height - hh), GUIContent.none, GUIStyle.none)) towerFull = !towerFull;
    }
    // live timing strings, rebuilt only when what they show changes (they were made 2+ times a frame per row)
    readonly List<Qualifying.Entry> qList = new List<Qualifying.Entry>(); Qualifying qFor; int qVer = -1; double qBest = double.NaN; int qPoleSeen, qMyPos, qPosVer = -1; bool qPoleBanner;
    // a rival's state on his row, left of the time: three sector bars on a flying lap (held while his lap time shows),
    // else OUT / IN / PIT. Constant strings, no allocation.
    static readonly int[] SecToCol = { 0, 4, 3, 2 }; // Entry colours (1 yellow, 2 green, 3 purple) -> QualiCols
    static readonly Color SecIdle = new Color(1f, 1f, 1f, 0.16f);
    void QualiStatus(float x, float y, float h, Qualifying.Entry e)
    {
        int[] col = null; int n = 0;
        if (e.phase == 2) { col = e.curCol; n = e.secDone; }
        else if (e.laps > 0 && quali.clock - e.shownAt < 4) { col = e.lastCol; n = 3; }
        if (col != null)
        {
            float bw = S(4.5f), gap = S(1.2f), bh = S(2.4f), by = y + (h - bh) * 0.5f;
            for (int k = 0; k < 3; k++) UiKit.Rect(new Rect(x + k * (bw + gap), by, bw, bh), k < n ? QualiCols[SecToCol[col[k]]] : SecIdle, 1f);
            return;
        }
        TF(new Rect(x, y, S(20), h), e.phase == 1 ? "OUT" : e.phase == 3 ? "IN" : "PIT", UiKit.Semi, 5.6f, HudFaint);
    }
    // 0 white, 1 deleted (red), 2 session best (purple), 3 personal best (green), 4 slower (yellow)
    static readonly Color[] QualiCols = { Color.white, new Color(1f, 0.26f, 0.22f), new Color(0.66f, 0.33f, 0.97f), new Color(0.13f, 0.77f, 0.37f), new Color(0.98f, 0.80f, 0.08f) };
    readonly long[] qRowKey = new long[64]; readonly string[] qRowText = new string[64];
    string QualiRowText(int r, int i, double t, double best, int colK)
    {
        long ms = double.IsNaN(t) ? -1 : (long)System.Math.Round((i == 0 ? t : t - best) * 1000);
        long key = ((ms + 2) * 64 + i) * 8 + colK;
        if (r < qRowKey.Length && qRowText[r] != null && qRowKey[r] == key) return qRowText[r];
        string s = double.IsNaN(t) ? "NO TIME" : i == 0 ? Qualifying.Fmt(t) : $"+{t - best:0.000}";
        if (colK == 1) s = "DELETED";
        if (r < qRowKey.Length) { qRowKey[r] = key; qRowText[r] = s; }
        return s;
    }
    int qClockKey = int.MinValue; string qClockText;
    string QualiClockText(double left)
    {
        int s = Mathf.CeilToInt((float)left);
        if (s != qClockKey || qClockText == null) { qClockKey = s; qClockText = Qualifying.Clock(left); }
        return qClockText;
    }
}
