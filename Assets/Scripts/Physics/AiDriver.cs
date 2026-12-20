// AiDriver.cs — computer-controlled drivers. Pure C# (no UnityEngine), so the same code runs in the game
// and in the headless trainer (Tools/PhysicsCheck, "train"), which drives thousands of laps per minute.
//
// How a driver works:
//  * every rival drives the SAME physics as the player (FormulaCar), with pedals and a steering wheel;
//  * it follows the racing line (pure-pursuit steering) and the speed profile (when to brake, how fast in corners);
//  * skill = how much of the tyre grip and braking the driver dares to use, how steady he is lap after lap,
//    and how often he brakes too late. That is what separates real drivers too.
//  * the control gains below were found by the trainer (an evolution search over full simulated laps).
//  * race craft (AiRacecraft.cs): what he does about the other cars (and the player): follows without running into
//    them, leaves room side by side, attacks, defends. With nobody near it changes nothing.
using System;
using System.Collections.Generic;

namespace FormulaSim
{
    // controller gains, found by the trainer (see Tools/PhysicsCheck/Program.cs, "train")
    public class AiTuning
    {
        public double look0 = 5.0;     // m, steering look-ahead at standstill
        public double lookV = 0.20;    // s, extra look-ahead per m/s
        public double preview = 0.12;  // s, how far ahead the speed target is read
        public double kThr = 0.40;     // throttle per m/s below target
        public double kBrk = 0.45;     // brake per m/s above target
        public double grip = 0.90;     // share of tyre grip used by a perfect driver
        public double brakeUse = 0.85; // share of braking used by a perfect driver

        public double[] ToArray() => new[] { look0, lookV, preview, kThr, kBrk, grip, brakeUse };
        public static AiTuning From(double[] a) => new AiTuning { look0 = a[0], lookV = a[1], preview = a[2], kThr = a[3], kBrk = a[4], grip = a[5], brakeUse = a[6] };

        // trained values per circuit (index: 0 test track, 1 Monaco, 2 Spa)
        public static AiTuning For(int circuit) => circuit >= 0 && circuit < Trained.Length ? From(Trained[circuit]) : new AiTuning();

        // The game's cars run at a share of the real car's downforce (Settings > Downforce: 36 % for every car). The gains
        // above were trained on the real car; at 36 % the drivers brake about 3 % later and corner about 1.5 % faster than
        // the car holds on some circuits (Austin's esses: 30 spins in 126 solo laps). LowAero36: the grip and braking shares
        // (x grip, x brakeUse) that keep them on the road there, per car class (0 Premier, 1 Challenger, 2 Rookie) and
        // circuit, from Tools/PhysicsCheck "traffic lowaero2" (the fastest pair with at most 2 resets in 126 solo laps;
        // 1 = unchanged, so most circuits keep their exact pace). Between 36 % and 100 % it blends to 1; at 100 % (the
        // calibration and the trainer) it changes nothing. Solo spins over the 3 classes: 166 -> 36 (Dec 5 2026).
        static readonly double[][][] LowAero36 =
        {
            // (Dec 18, the shorter laps: "traffic solo" CLASS 0-2 at DF 0.36 on the six trimmed circuits, the grip of each
            // class x circuit that reset on the new road x the fastest TGRIP with no reset in 63 solo laps: Parkside x 0.92 /
            // 0.90 / 0.90 (its new fast sweep off the start), Greenwood x 1 / 0.97 / 0.95, Airfield and Thunder Hills
            // Challenger x 0.97, Thunder Hills Premier x 0.97)
            // (Premier, Dec 13, with the apex-kerb line: Adi "I am way faster than them at Monza". "traffic solo" with TGRIP /
            // TBRAKE: the fastest pair that still gave no reset and no more offs in 63 solo laps; over 1 = more than the trained share)
            new[] { new[] { 0.975, 0.96 }, new[] { 1.0, 1.0 }, new[] { 0.985, 1.050526 }, new[] { 0.895591, 1.08 }, new[] { 1.0, 1.067 }, new[] { 0.9506, 1.0 }, new[] { 1.005155, 1.056 }, new[] { 0.954, 1.0 }, new[] { 1.0, 1.0 }, new[] { 0.969072, 0.998 }, new[] { 0.96, 1.008 } },
            // (Challenger and Rookie, Dec 13, Adi: "the drivers must be as good in every car, only the car differs": the same
            // search as the Premier row, "traffic solo" with CLASS and TGRIP x TBRAKE, the fastest pair with no more resets
            // or offs in 63 solo laps, one step back where the next step ran off. Rookie laps 0.7 to 1.2 % quicker on 9 circuits)
            // (Dec 17: the last column is Duinwind, the game's own layout on the North Sea dunes site, searched again the same way:
            // its fast right into the tightening right at 700-850 m spun the drivers at the old values. Later on Dec 17 the
            // columns of the other eight permanent circuits too, now the game's own layouts (Sylvane, Verdano, Wexmoor, Kaminari,
            // Bluestem, Arany, Sol Roig, Edelgrat): each class x circuit that spun at the old values searched again, the old
            // pair x the fastest TGRIP/TBRAKE with no reset in 63 solo laps (Arany's Rookies: one late-braking mistake at every
            // pair tried); Bluestem and Sol Roig kept theirs)
            // (Dec 17, Builds lane's gate "traffic solo" at the real car's downforce: the trained grip of Verdano, Bluestem and
            // Edelgrat x 0.98 / 0.97 / 0.97 and the trained braking of Sylvane and Arany x 0.95, the fastest with no reset or off
            // in 21 solo laps there; their columns here divided by the same factors, so the game's 36 % gains are unchanged)
            new[] { new[] { 0.985, 0.97 }, new[] { 1.0, 1.0 }, new[] { 0.97, 1.126316 }, new[] { 0.899082, 1.07 }, new[] { 0.97, 0.97 }, new[] { 0.97485, 1.038 }, new[] { 1.015464, 1.07 }, new[] { 0.978, 1.052632 }, new[] { 1.02, 1.0 }, new[] { 0.989691, 1.0 }, new[] { 0.97, 1.0 } },
            new[] { new[] { 1.004, 0.96 }, new[] { 1.0, 1.0 }, new[] { 0.969, 1.052632 }, new[] { 0.936734, 1.017 }, new[] { 1.0, 1.038 }, new[] { 1.03, 0.95 }, new[] { 1.025258, 0.96 }, new[] { 0.989, 0.968421 }, new[] { 1.02, 1.07 }, new[] { 0.969072, 0.97 }, new[] { 0.9785, 1.0 } },
        };
        // the gains for a game session: circuit, car class (CarConfig.ForClass index), downforce in % of the real car's
        public static AiTuning ForGame(int circuit, int carClass, double aeroPct)
        {
            var t = For(circuit);
            if (carClass < 0 || carClass >= LowAero36.Length || circuit < 0 || circuit >= LowAero36[carClass].Length) return t;
            double s = Math.Max(0, Math.Min(1, (100 - aeroPct) / (100 - 36.0)));
            var k = LowAero36[carClass][circuit];
            t.grip *= 1 - (1 - k[0]) * s; t.brakeUse *= 1 - (1 - k[1]) * s;
            return t;
        }
        public static readonly double[][] Trained =
        {
            /*TRAINED*/
            new[] { 4.480, 0.135, 0.112, 0.385, 0.144, 0.984, 0.789 },
            new[] { 6.888, 0.166, 0.109, 0.723, 0.485, 0.931, 0.891 },
            new[] { 4.286, 0.161, 0.082, 0.560, 0.180, 0.923, 0.8379 },
            new[] { 4.882, 0.175, 0.106, 0.601, 0.321, 0.94668, 0.838 },
            new[] { 5.651, 0.193, 0.053, 0.669, 0.160, 0.924, 0.873 },
            new[] { 5.958, 0.165, 0.112, 0.614, 0.242, 0.931, 0.874 },
            new[] { 5.879, 0.158, 0.103, 0.884, 0.238, 0.91956, 0.880 },
            new[] { 7.495, 0.217, 0.040, 0.695, 0.302, 0.899, 0.88445 },
            new[] { 3.257, 0.195, 0.082, 0.507, 0.321, 0.927, 0.795 },
            new[] { 6.208, 0.156, 0.130, 0.753, 0.156, 0.92247, 0.936 },
            new[] { 2.384, 0.128, 0.091, 0.599, 0.146, 0.902, 0.896 },
            /*END*/
        };
    }

    // A fictional driver. The spread of ability follows a real grid, team by team (Adi Dec 8; the same at every rival
    // level, DiffScale scales them all): Tavrin on top with two close drivers, Kovari and Ostrel level for second, Brevane,
    // Maldris and Ixion level, Lorken, Eskar and Sandrel in the midfield fight, then Verrick and Auriel; team-mates always
    // within 0.03 of pace (about 0.2 s a lap). Never reorder the list: a career roster id is its index + 1 (saves).
    public class DriverProfile
    {
        public string name, team;
        public double pace;        // 0..1 raw speed (grip and braking he dares to use)
        public double consistency; // 0..1 how steady from lap to lap, how rarely he makes mistakes
        public double aggression;  // 0..1 how close he follows and how readily he pulls out to pass
        public float r, g, b;      // team colour

        static DriverProfile D(string n, string t, double p, double c, double a, float r, float g, float b) =>
            new DriverProfile { name = n, team = t, pace = p, consistency = c, aggression = a, r = r, g = g, b = b };
        // invented names and teams (no real drivers, teams or liveries)
        public static readonly DriverProfile[] Grid =
        {
            D("K. Arden",      "Tavrin",    1.00, 0.95, 0.70, 0.52f, 0.28f, 0.90f),
            D("M. Voss",       "Kovari",    0.95, 0.97, 0.95, 0.92f, 0.68f, 0.00f),
            D("L. Hartwell",   "Ostrel",    0.94, 0.96, 0.75, 0.00f, 0.62f, 0.62f),
            D("N. Lindqvist",  "Brevane",   0.91, 0.93, 0.60, 0.62f, 0.10f, 0.28f),
            D("G. Rowe",       "Tavrin",    0.98, 0.94, 0.65, 0.52f, 0.28f, 0.90f),
            D("O. Pascoe",     "Brevane",   0.90, 0.90, 0.55, 0.62f, 0.10f, 0.28f),
            D("I. Haddad",     "Kovari",    0.93, 0.82, 0.80, 0.92f, 0.68f, 0.00f),
            D("C. Salazar-Rey", "Maldris",   0.83, 0.92, 0.60, 0.88f, 0.10f, 0.55f),
            D("A. Albrecht",   "Maldris",   0.81, 0.90, 0.50, 0.88f, 0.10f, 0.55f),
            D("F. Alvaro",     "Ixion",     0.82, 0.96, 0.85, 0.00f, 0.66f, 0.92f),
            D("P. Garnier",    "Lorken",    0.74, 0.88, 0.65, 0.72f, 0.40f, 0.16f),
            D("N. Holz",       "Eskar",     0.73, 0.93, 0.45, 0.05f, 0.60f, 0.46f),
            D("E. Okafor",     "Sandrel",   0.74, 0.85, 0.70, 0.56f, 0.57f, 0.59f),
            D("Y. Tanaka",     "Verrick",   0.62, 0.80, 0.75, 0.30f, 0.28f, 0.88f),
            D("O. Bergman",    "Sandrel",   0.71, 0.78, 0.80, 0.56f, 0.57f, 0.59f),
            D("G. Bastos",     "Eskar",     0.72, 0.80, 0.55, 0.05f, 0.60f, 0.46f),
            D("F. Colombo",    "Lorken",    0.72, 0.70, 0.75, 0.72f, 0.40f, 0.16f),
            D("A. Lindahl",    "Verrick",   0.60, 0.72, 0.60, 0.30f, 0.28f, 0.88f),
            D("S. Paredes",    "Auriel",    0.50, 0.84, 0.50, 0.16f, 0.17f, 0.19f),
            D("V. Bergstrom",  "Auriel",    0.48, 0.86, 0.35, 0.16f, 0.17f, 0.19f),
            D("L. Strand",     "Ixion",     0.81, 0.80, 0.55, 0.00f, 0.66f, 0.92f),
        };
    }

    public partial class AiDriver
    {
        public readonly FormulaCar car;
        public readonly DriverProfile who;
        public int idx = -1;              // nearest track point
        public double lateral;            // m from the centreline (+ = left)
        public int lap; public double lapStart = double.NaN, lastLap = double.NaN, bestLap = double.NaN;
        public double progress;           // laps + fraction, for race positions
        public double offset;             // current sideways offset from the racing line (traffic)
        public bool recovered;
        public double target;             // the speed target of the last Think (m/s), for diagnostics
        // pit stops for damage: a heavily damaged car boxes at the next crossing of the line for a new wing (and
        // tyres). The time lost is taken off its race distance in progress, as for the player's stops.
        public const double PitLoss = 22, WingChange = 8;   // s: pit lane and stop (as GameManager.PitLoss), + nose change
        public int pitStops; public double pitLoss; public bool boxing;
        // race craft (RaceControl.cs). All optional: with rc and strat null the driver races exactly as before.
        public RaceControl rc; public int slot = -1;   // flags, VSC / safety car, blue flags (slot = this car in rc.cars)
        public TyreStrategy strat; public int raceLaps; // tyre plan for a race of raceLaps laps
        public int tyreSet; public int setSerial;       // set on the car (TyreSets numbering), +1 at every change of set
        public double paceScale = 1;                    // the game's grip factor of the set fitted against the set planned for
        public int boxReason;                           // 0 plan, 1 damage, 2 cheap stop under the safety car, 3 weather
        // pit calls against the cars around (PitCall, at the line; the plan itself stays TyreStrategy's): pitCall = why the
        // coming stop is when it is (0 the plan, 1 undercut, 2 cover, 3 overcut: stayed out); lastCall / lastBoxReason: of the last stop
        public int pitCall, lastCall, lastBoxReason, undercuts, covers, overcuts;
        object heldRef; double heldLap;                 // the car that held him up this lap (race craft's capRef) and for how long
        AiDriver coverRef; int coverStops;              // the car right behind at the last line, and his stops then
        bool scChecked;
        // the pit lane (PitLane.cs, set by the game): with it a stop is driven down the lane into the team's box (pitBay)
        // instead of the instant stop at the line; without it (the headless tools) everything is as before
        public PitLane pitLane; public int pitBay = -1; public PitRun pit; int pitLapAfter;
        // set by the game: the box this car stops in is busy (the player's team-mate, who shares his box: the player has BOX
        // armed or is in the pit lane). A stop then waits a lap at the pit entry (Drivers lane / Adi, Dec 9)
        public bool boxHeld;
        public bool InPit => pit != null;
        // the formation lap (set by the game; formation false = everything exactly as before): no lap is counted, no pit
        // entry, no passing, no ERS buttons, never "stuck" while it waits in the queue. formCap caps the speed (m/s: the
        // pace, the gap to the car ahead in grid order, the stop on its grid slot); formLat (m from the centreline, + = left)
        // pulls the aim point towards its grid slot's side by weight formLatW (0..1); formWeave (m) weaves on the straights
        public bool formation; public double formCap = double.MaxValue, formLat, formLatW, formWeave;
        // the set the next stop will most likely fit (for the crew's tyres)
        public int PredictedSet => strat != null && strat.next + 1 < strat.sets.Count ? strat.sets[strat.next + 1] : tyreSet;

        // Plan the race (call once, after the constructor): returns the start set and fits its compound
        public int PlanRace(int laps, int wet, int seed)
        {
            string cid = track.def != null ? track.def.id : "test";
            raceLaps = laps; strat = new TyreStrategy(seed, cid);
            // the game's "Tyre wear" setting scales the wear (CarConfig.tyreLife): the plan starts from that rate
            double rate = car.cfg.tyreLife != 1 || TyreRules.Strong ? TyreStrategy.BaseSoftRate(cid) / Math.Max(1e-3, TyreRules.Strong ? car.cfg.tyreLife0 : car.cfg.tyreLife) * (TyreRules.Strong ? TyreRules.PlanWear * TyreRules.CarWear : 1) : 0;
            tyreSet = strat.Plan(laps, wet, cid, RefLap, rate);
            TyreRules.Fit(car.cfg, tyreSet); setSerial++;
            return tyreSet;
        }
        public void SetWeather(int wet) { if (strat != null) strat.WeatherChanged(wet, lap); }

        readonly Track track; readonly RacingLine line; readonly AiTuning tune;
        double[] speed;                   // this driver's own target speeds
        public double PlanSpeed(int i) => speedFull == null ? speed[i] : speed[i] + (speedFull[i] - speed[i]) * (double.IsNaN(car.fuel) ? 1 : Math.Max(0, Math.Min(1, car.fuel / car.cfg.fuelStart)));   // (test tools)
        double[] speedFull;               // the same on a full tank (null when the car starts in qualifying trim)
        double[] deploy;                  // this driver's MGU-K deploy map (RacingLine.deploy for his own profile), or null
        readonly Random rng;
        const double OffLaneM = 2.0, OffLaneS = 6;   // m off his own lane, within this long (s) of driving one off the line: the speed of the arc back to it (Think)
        const double ShedK = 0.8, ArcMin = 0.75;   // early braking from over the profile: this share of its braking; the arc back: not under this x his speed
        double offLaneT = -99;
        public double missS, offLaneS;   // s driven that far off his lane / slowed for the arc back (diagnostics)
        double offsetTarget, lapPace = 1, mistakeT, stuckT, offT, speedCap = double.MaxValue;
        bool chaseFlat;                   // held only by the player just ahead on a straight (AiRacecraft: ChaseGap): flat out up to that cap
        bool wasBraking; int prevIdx = -1;
        CarInput input;
        // Overtake Mode and boost (FormulaCar.otOn / boostOn). Own dice, so the driving's random sequence (lap pace,
        // mistakes) is the same as without them. aheadGap / behindGap: m along the track to the nearest car (this Think).
        readonly Random ersRng;
        bool otSave, otWasArmed, boostWant, wasStraight;
        double aheadGap, behindGap;

        // difficulty scales every rival (1 = real pace)
        const double LatFlatOn = 6, LatFlatOff = 7.5; bool latFlat = true;   // m/s^2: the flat-out rules' sideways limit (Think)
        const double ThrBend = 0.3, ThrLat = 14;   // m/s under the profile; m/s^2 sideways (flat out in a bend, Think)
        public const double RivalTyreLoss = 0.5;
        public AiDriver(Track track, RacingLine line, CarConfig cfg, DriverProfile who, AiTuning tune, double difficulty = 1, int seed = 1)
        {
            this.track = track; this.line = line; this.who = who; this.tune = tune;
            rng = new Random(seed * 7919 + 13); ersRng = new Random(seed * 104729 + 7); craftRng = new Random(seed * 92821 + 101);
            var c = cfg.Clone(); c.tc = TcMode.High; c.abs = true; c.autoShift = true; c.steerSpeed = 14; c.steerReturn = 16;
            // Adi, Dec 13 (Parco, Rookie car: his best lap 1:47.2, every rival 1:51+): a rival drives without sliding, so with
            // the game's tyre temperature rules (TyreRules.Strong) his Rookie tyres sit at 66-80 C all race (best 95 C) and lose
            // up to 12 % grip, 4.8 s a lap at Parco; a player slides them warm. A rival keeps his tyres working: half the loss
            // (the value without the rules). Tools/PhysicsCheck: GAMETYRES=0,2,6.7 traffic solo. Not the Premier car: its tyres
            // reach 84-91 C by themselves and with more grip than planned it left the road more (solo resets 1 -> 5).
            if (TyreRules.Strong && c.ersPower <= 0) c.tyreLoss *= RivalTyreLoss;
            car = new FormulaCar(c); car.SeedDamage(seed);
            planGrip = tune.grip * difficulty * (0.86 + 0.14 * who.pace); planBrake = tune.brakeUse * difficulty * (0.84 + 0.16 * who.pace);
            BuildPlan(planGrip, planBrake);
            // a late-braking dive (race craft only) brakes nearer the car's real limit instead
            // of his everyday share (up to 98 %), more of the gap for the bold (never less than his own profile)
            diveK = Math.Max(1, Math.Min(DiveK0 + DiveKA * who.aggression, 0.98 / Math.Max(0.5, planBrake)));
        }

        // The weather changed during the race (the game: Settings > Weather): the speed plan again for the grip of the new
        // weather's tyres, k = that grip / the grip the driver was made with (tune.grip holds it). Before, a rival kept his
        // dry plan on a wet track (and after his stop drove faster than it). Once per change, not per frame.
        double planGrip, planBrake, planK = 1;
        public void Regrip(double k) { if (Math.Abs(k - planK) < 1e-6) return; planK = k; BuildPlan(planGrip * k, planBrake); }

        void BuildPlan(double grip, double brake)
        {
            var c = car.cfg;
            // SpeedProfile stores its result in the line object; keep a private copy and leave the line as it was
            var keepS = line.speed; var keepB = line.braking; var keepP = line.phase; var keepC = line.vCorner; double keepT = line.lapTime;
            var keepD = line.deploy; var keepE = line.soc;
            if (c.fuel && c.fuelStart != c.fuelRef)
            {
                // a race start with more fuel than the reference trim: one profile for the full tank, one for empty,
                // and Think blends them by the fuel left (the heavy car brakes earlier and corners a little slower)
                speedFull = (double[])line.SpeedProfile(c.WithFuel(c.fuelStart), grip, brake).Clone();
                speed = (double[])line.SpeedProfile(c.WithFuel(0), grip, brake).Clone();
            }
            else speed = (double[])line.SpeedProfile(c, grip, brake).Clone();
            deploy = line.deploy != null ? (double[])line.deploy.Clone() : null;
            line.speed = keepS; line.braking = keepB; line.phase = keepP; line.vCorner = keepC; line.lapTime = keepT; line.deploy = keepD; line.soc = keepE;
            FitGrip();   // race craft: the grip this driver uses (AiRacecraft.cs; changes nothing when he drives alone)
        }

        public void Place(int trackIdx, double lateralOffset, double v = 0)
        {
            int N = track.N; trackIdx = ((trackIdx % N) + N) % N;
            var p = track.pts[trackIdx];
            car.x = p.x + p.nx * lateralOffset; car.y = p.y + p.ny * lateralOffset; car.heading = Math.Atan2(p.ty, p.tx);
            car.vx = v; car.vy = 0; car.r = 0; car.gear = 1; car.wR = double.NaN;
            idx = prevIdx = trackIdx; offset = offsetTarget = lateralOffset - line.off[trackIdx];
            // a grid slot past the timing line (CircuitDef.gridOffset < 0) is already on lap 1: the car will not cross
            // the line at the start, so it counts as if it had (keeps race positions right across a grid that spans the line)
            lap = trackIdx < N / 2 ? 1 : 0; progress = lap + (double)trackIdx / N;
        }

        // Decide pedals and steering. Call about 60 times a second; then step the car with Input.
        public CarInput Think(double dt, double simTime, IList<AiDriver> others, FormulaCar player, int playerIdx, double playerLateral)
        {
            int N = track.N;
            if (pit != null) { recovered = false; car.otOn = car.boostOn = false; input = new CarInput(0, 0, 0); return input; } // in the pit lane: PitStep drives the car
            var near = track.Nearest(car.x, car.y, idx);
            prevIdx = idx < 0 ? near.idx : idx; idx = near.idx; lateral = near.lateral;
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);

            // laps (none on the formation lap: the game puts the car back in its grid slot after it)
            if (formation) { }
            else if (prevIdx > N * 0.8 && idx < N * 0.2)
            {
                if (!double.IsNaN(lapStart)) { lastLap = simTime - lapStart; if (double.IsNaN(bestLap) || lastLap < bestLap) bestLap = lastLap; }
                lapStart = simTime; lap++; car.NewLap();
                if (boxing && pitLane == null)
                {
                    pitLoss += (rc != null ? rc.PitLoss(PitLoss) : PitLoss) + (car.damage.WingsDamaged ? WingChange : 0);
                    Service(lap);
                }
                if (strat != null && raceLaps > 0 && !boxing) PitCall(others);
                if (strat != null && raceLaps > 0 && !boxing && strat.BoxThisLap(lap, Math.Max(car.wearF, car.wearR))) { boxing = true; boxReason = 0; }
                lapPace = 1 + (rng.NextDouble() - 0.5) * 0.02 * (1 - who.consistency); // good laps and bad laps
            }
            else if (prevIdx < N * 0.2 && idx > N * 0.8) lap--;
            if (car.cfg.damage && car.damage.NeedsPit && !boxing) { boxing = true; boxReason = 1; }
            // race control: no overtaking under VSC / SC, blue flags, a cheap stop under the safety car
            bool noPass = formation, blueFlag = false;
            if (rc != null)
            {
                noPass = noPass || rc.NoOvertaking; blueFlag = rc.Blue(slot);
                if (rc.ScOnTrack) { if (!scChecked && strat != null && !boxing) { scChecked = true; if (strat.CheapStop(lap, Math.Max(car.wearF, car.wearR))) { boxing = true; boxReason = 2; } } }
                else scChecked = false;
            }
            // boxing, at the pit entry (and not on the last lap): into the pit lane
            if (boxing && !boxHeld && !formation && pitLane != null && raceLaps > 0 && lap >= 1 && lap < raceLaps && prevIdx >= 0 && v > 3)
            {
                double u0 = PitLane.RelS(track, prevIdx), u1 = PitLane.RelS(track, idx);
                if (u0 < pitLane.sEntry && u1 >= pitLane.sEntry && u1 - u0 < 30)
                {
                    pit = new PitRun(pitLane, pitBay, this, u1, v, lateral, car.damage.WingsDamaged ? WingChange : 0);
                    pitLapAfter = lap + 1;
                    progress = lap + (double)idx / N - pitLoss / RefLap;
                    recovered = false; input = new CarInput(0, 0, 0); return input;
                }
            }
            progress = lap + (double)idx / N - pitLoss / RefLap;
            if (deploy != null) car.deployMap = deploy[idx];   // the same energy rule as the player's car, with its own map

            // ---- traffic: every car around, the player too (race craft: AiRacecraft.cs) ----
            speedCap = double.MaxValue; capDec = -1; aheadGap = behindGap = 1e9; chaseFlat = false;
            // overtaking needs a straight: no pulling out where the line is curving
            bool straight = Math.Abs(line.curv[idx]) < 0.004 && Math.Abs(line.curv[(idx + 15) % N]) < 0.006;
            if (!Racecraft(dt, v, straight, noPass, blueFlag, others, player, playerIdx, playerLateral, simTime))
            {
                // nobody within reach: back to the racing line.
                // The aim point is clamped to the track (room, below), and the racing line already runs within 0.3 m of
                // that clamp at most apexes. A sideways offset (traffic) carried into a bend therefore pins the aim point
                // to the track edge, whose bends are much tighter than the line's: at racing-line speed the car snaps
                // round or runs wide. So the offset may only use the room the line leaves over the next 1.5 s (40 m at
                // least) and is wound back in time before the bend, keeping the path a parallel copy of the line.
                // (In traffic the race craft drives an off-line lane at the speed its own curvature allows: PathCap.)
                offsetTarget *= Math.Max(0, 1 - dt * 0.8);
                WindowClamp(v);
                offset += Clamp(offsetTarget - offset, -2.2 * dt, 2.2 * dt);
            }

            // ---- steering: aim at a point on the line ahead (pure pursuit) ----
            double Ld = tune.look0 + tune.lookV * v;
            int ia = (idx + Math.Max(1, (int)Math.Round(Ld / track.ds))) % N;
            double room = Room(ia);
            double offA = Clamp(line.off[ia] + offset, -room, room);
            if (bounds > 0) offA = ApplyBounds(ia, offA, Ld / Math.Max(5, v), room);   // leave room for the cars beside
            if (formation) { if (formLatW > 0) offA += (Clamp(formLat, -room, room) - offA) * Math.Min(1, formLatW); offA = Clamp(offA + formWeave, -room, room); }
            var pa = track.pts[ia];
            double tx = pa.x + pa.nx * offA - car.x, ty = pa.y + pa.ny * offA - car.y;
            double ch = Math.Cos(car.heading), sh = Math.Sin(car.heading);
            double fx = ch * tx + sh * ty, fy = -sh * tx + ch * ty; // target in the car frame (fy + = left)
            double d2 = Math.Max(1.0, fx * fx + fy * fy);
            double delta = Math.Atan(car.cfg.wheelbase * 2 * fy / d2);
            double lockNow = car.lockAngle > 1e-4 ? car.lockAngle : car.cfg.maxLockDeg * Math.PI / 180;
            double steer = Clamp(-delta / lockNow, -1, 1);

            // ---- speed: follow this driver's own speed profile ----
            double dmgScale = 1;   // damage: share of the profile's speed the car can carry now (below)
            int ip = (idx + (int)Math.Round(tune.preview * v / track.ds)) % N;
            double V(int i) => speedFull == null ? speed[i] : speed[i] + (speedFull[i] - speed[i]) * (double.IsNaN(car.fuel) ? 1 : Clamp(car.fuel / car.cfg.fuelStart, 0, 1));
            bool brakingZone = V((ip + 1) % N) < V(ip) - 0.05;
            if (brakingZone && !wasBraking && rng.NextDouble() < 0.10 * (1 - who.consistency)) { mistakeT = 0.9; offLaneT = simTime + 2; } // brakes too late now and then (and gathers it up: the off-lane rule below)
            wasBraking = brakingZone;
            if (mistakeT > 0) mistakeT -= dt;
            double vt = Math.Min(V(ip), V(idx) + 3) * lapPace * (mistakeT > 0 ? 1.07 : 1);
            // a late-braking dive (race craft, AiRacecraft.cs): the braking zone at the car's real limit
            if (diveOn && brakingZone) vt = Math.Max(vt, Math.Min(DiveSpeed(ip), DiveSpeed(idx) + 3) * lapPace);
            if (Math.Abs(offset) > 0.8 && !diveOn) vt *= 0.985;   // off the ideal line: a little slower (not in a dive: that is the point of it)
            // off the line in a bend (traffic only: alone the offset is 0): no running ahead of the profile out of the bend,
            // and with the car already sliding, no more speed until it grips (an off-line lane is not what the profile is for)
            double slideHold = double.MaxValue;
            if (Math.Abs(offset) > 0.3 && Math.Abs(line.curv[idx]) > 0.004)
            {
                vt = Math.Min(vt, (diveOn ? DiveSpeed(idx) : V(idx)) * lapPace);
                // hold the speed it has (applied after the grip factors below: scaling the held speed again every think
                // braked the car down to a crawl while it slid)
                if (Math.Abs(Math.Atan2(car.vy, Math.Max(5, car.vx))) > 0.045) slideHold = v;
            }
            // drive to the grip the tyres have now (cold, overheated or worn tyres). Without downforce corner speed goes
            // with grip^(1/2); with it the load itself grows with speed, so corner speed reacts more strongly:
            // m v^2 k = mu (W + D v^2)^e gives v ~ mu^(1 / (2 - 2 e s)), s = the downforce share of the load: about
            // mu^0.6 at 100 km/h, mu^0.8 at 200, mu^1.1 at 300 (with a plain sqrt the AI overdrove fast bends on cold tyres).
            {
                double down = 0.5 * 1.225 * car.cfg.clA * vt * vt, share = down / (down + car.cfg.mass * 9.81);
                vt *= Math.Pow(Clamp(Math.Min(car.gripF, car.gripR), 0.8, 1.0), 1 / (2 - 2 * car.cfg.loadExp * share));
                // dirty air (the game's tow: downforce lost right behind another car): a bend is taken that much slower
                if (car.tow > 0 && Math.Max(Math.Abs(line.curv[ip]), Math.Abs(line.curv[idx])) > 0.003) vt *= Math.Pow(1 - car.cfg.towDown * car.tow * share, 1 / (2 - 2 * car.cfg.loadExp * share));
                // damage (lost downforce, bent suspension, a flat tyre): the same rule, from the grip the damage leaves
                if (car.cfg.damage && car.damage.Any) { dmgScale = Math.Pow(Clamp(car.DamageGrip(vt), 0.3, 1.0), 1 / (2 - 2 * car.cfg.loadExp * share)); vt *= dmgScale; }
            }
            vt = Math.Min(vt, slideHold);
            // over his own profile's speed with a braking zone coming (the tow, the boost, a defence on the battery): the
            // profile brakes from ITS speed at its braking point, so from a higher one the car is still too fast at the
            // turn-in and slides wide of the lane it holds (Adi Dec 12: a rival on the inside line ran wide, then slowed far
            // too much to come back). Brake earlier, from the speed he has. In traffic only (alone: the driving is untouched)
            bool shed = false;
            if ((seen > 0 || simTime - offLaneT < OffLaneS) && !diveOn && !formation && v > 20 && v > V(idx) * lapPace + 1.0)
            {
                // backwards from 3 s ahead: the highest speed at each point from which braking at 80 % of the profile's own
                // rate (on the straight before the zone: of the zone's first, hardest braking) still meets the profile
                int stB = Math.Max(1, (int)Math.Round(4 / track.ds)), nB = (int)(v * 3.0 / track.ds) / stB;
                double u2 = V((idx + nB * stB) % N), aZ = 0, vNext = u2; u2 *= u2; bool zone = false;
                for (int k = nB - 1; k >= 0; k--)
                {
                    double vk = V((idx + k * stB) % N), d2v = vk * vk - vNext * vNext;
                    if (d2v > 0.2 * stB * track.ds) { aZ = d2v; zone = true; u2 += ShedK * d2v; }   // the profile brakes here
                    else if (zone) u2 += ShedK * aZ;                                                  // before it: he may brake already
                    else u2 = vk * vk;                                                                // no braking beyond: the profile itself
                    vNext = vk;
                }
                double uNow = Math.Sqrt(u2) * lapPace;
                if (zone && uNow < v && uNow < vt) { vt = uNow; shed = true; }
            }
            // off his lane (run wide, pushed out, the defended corner's exit missed): the arc from where the car is to its aim
            // point is tighter than the line's, and the profile's speed is the line's. The speed that arc allows with the grip
            // he uses on the line, and no flat-out rule until he is back (Adi Dec 12: rivals ran off the track after
            // defending; PhysicsCheck traffic defend at 1.00: a chicane's second part missed at the profile's speed)
            bool offLane = false;
            if (Math.Abs(offset) > 0.3 || bounds > 0) offLaneT = simTime;   // (alone the offset is 0: never, the solo driving is untouched)
            if (simTime - offLaneT < OffLaneS && muLat > 0 && v > 15 && !formation && Math.Abs(lateral - Clamp(line.off[idx] + offset, -track.HalfWidth(idx), track.HalfWidth(idx))) > OffLaneM)
            {
                double kArc = 2 * Math.Abs(fy) / d2, den = kArc - muLat * 0.6125 * car.cfg.clA / car.cfg.mass;
                double vArc = den <= 1e-6 ? 1e9 : Math.Sqrt(muLat * 9.81 / den);
                missS += dt; if (vArc < vt) { vt = Math.Max(vArc, ArcMin * vt); offLane = true; offLaneS += dt; }
            }
            double vtFree = vt;
            vt = Math.Min(vt, Math.Min(speedCap, pathCap));   // traffic and the own lane's curvature (both off when alone)
            held = vt < vtFree - 0.3;
            // held up by a car (not by his own lane): for the undercut call at the line (PitCall)
            if (held && capRef != null && speedCap <= pathCap)
            {
                if (capRef == heldRef) heldLap += dt;
                else if (heldLap < 2) { heldRef = capRef; heldLap = dt; }
            }
            bool capped = false;   // held below its own speed by race control: no feed-forward braking, no flat-out rule
            if (paceScale != 1) vt *= paceScale;
            if (rc != null)
            {
                // under the VSC every car keeps to ONE reference, like the real minimum sector times: VscFactor of the
                // racing line's speed (RaceControl.VscRef, the same as the player's delta), not of this driver's own profile
                // (that was 3 % faster than the delta on Real and 5 % slower on Easy: the player's gap to the car ahead grew
                // or shrank). x 1.01: the throttle control sits ~1 % under its target (PhysicsCheck vsc: rivals at 100 %)
                bool vsc = rc.flag == Flag.Vsc || rc.flag == Flag.VscEnding;
                double cap = rc.Cap(slot, (vsc ? Math.Min(line.speed[ip], line.speed[idx] + 3) * 1.01 : Math.Min(V(ip), V(idx) + 3)) * dmgScale);
                if (blueFlag && straight) cap = Math.Min(cap, vt * 0.9);   // blue flag: lift on the straight and let him by
                if (cap < vt) { vt = cap; capped = true; }
            }
            if (formation && formCap < vt) { vt = Math.Max(0, formCap); capped = true; }   // the formation lap's pace / queue / grid slot
            target = vt;
            // held by traffic whose cap says what it needs (capDec, AiRacecraft): the throttle goes by the cap (a lift), the
            // brakes by his own profile and that need only, not by the gap to the cap (Adi Dec 9: braking hard for every
            // small gap behind the player). Alone, or held otherwise, as before
            bool soft = held && capDec >= 0 && !capped && speedCap <= pathCap && car.cfg.brakeForce > 0;
            double err = vt - v, errB = soft ? Math.Min(vtFree, pathCap) * paceScale - v : err;
            double thr = Clamp(err * tune.kThr, 0, 1), brk = Clamp(-errB * tune.kBrk, 0, 1);
            if (brakingZone && !capped && car.cfg.brakeFullGrip && car.cfg.brakeForce > 0)
            {
                // feed-forward: the pedal the profile's deceleration needs (less drag), corrected by the speed error, so
                // the car brakes as hard as its profile says (5 g and more at speed) instead of only on an error
                int iq = (ip + 1) % N; double dsq = Math.Max(0.1, track.ds);
                double vb0 = diveOn ? DiveSpeed(ip) : V(ip), vb1 = diveOn ? DiveSpeed(iq) : V(iq);   // a dive brakes harder, later
                double aReq = Math.Max(0, (vb0 * vb0 - vb1 * vb1) / (2 * dsq)) * lapPace * lapPace * (mistakeT > 0 ? 0.85 : 1) * dmgScale * dmgScale;
                double ff = (car.massNow > 0 ? car.massNow : car.cfg.mass) * aReq - 0.5 * 1.225 * car.cfg.cdA * v * v;
                brk = Clamp(ff / car.cfg.brakeForce - errB * tune.kBrk, 0, 1);
            }
            if (soft && v > vt)
            {
                // that need, and back to the cap over SoftT s (the old speed-error gain was full braking for 2 m/s over it)
                double fT = (car.massNow > 0 ? car.massNow : car.cfg.mass) * (capDec + (v - vt) / SoftT) - 0.5 * 1.225 * car.cfg.cdA * v * v;
                brk = Math.Max(brk, Clamp(fT / car.cfg.brakeForce, 0, 1)); thr = 0;
            }
            if (brk > 0.02) thr = 0;
            // held back by a car in the lane (or a tight off-line lane): brake for it, not only on the profile's error
            if (!soft && held && v > vt + 0.3) { brk = Math.Max(brk, Clamp((v - vt) * 0.3, 0, 1)); thr = 0; }
            // flat-out rules' sideways limit with a margin (Adi Dec 19, the Catalunya duel: on the gently curving main straight
            // the car sat at 6.0-6.3 m/s^2 and the rules flipped on and off, 15 % throttle for one think every 0.3 s): on
            // below LatFlatOn, off only above LatFlatOff
            double latNow = Math.Abs(car.r * v);
            if (latNow < LatFlatOn) latFlat = true; else if (latNow > LatFlatOff) latFlat = false;
            ErsButtons(v, (straight || (ersAttack && line.phase[idx] > 0)) && !noPass && !blueFlag && !capped, brakingZone);   // attacking: from the exit
            // (pulling out to pass on a straight swings the car across at up to 1.5 g: still flat there. A lift shut the
            // junior wings, the brakes shed the tow's speed and the run was gone: PhysicsCheck Dec 5, duel passes 5 -> 24)
            bool pullOut = seen > 0 && mode == 1 && !noPass && !blueFlag && line.phase[idx] > 0;
            if (!formation && !capped && (car.otOn || car.boostOn || car.tow > 0.15 || (seen > 0 && (mode == 1 || prepPass) && !noPass && !blueFlag)) && !held && !offLane && !shed && !brakingZone && v > 40 && (pullOut ? latNow < 16 : latFlat))
            {
                // the extra power (or the slipstream's lower drag) takes the car over its own speed profile: stay flat
                // while the profile does not fall within the next 0.6 s (then the normal control sheds the extra speed
                // before the brake point). Pulling out of the tow to pass, the speed it carried is the pass: no lifting
                // back to the profile when the tow is gone (race craft only)
                bool clear = true; int nL = (int)Math.Round(v * 0.6 / track.ds); double vIp = V(ip);
                for (int k = 0; k <= nL && clear; k += 4) clear = V((ip + k) % N) >= vIp - 0.5;
                if (clear) { thr = 1; brk = 0; }
            }
            // on a straight, below target, with the line accelerating here and ahead: flat out (a feathered 90-97 %
            // throttle keeps the 2026 wings half shut and spends the battery at part throttle)
            if (!capped && !held && !offLane && err > -1.5 && brk <= 0.02 && v > 40 && latFlat && line.phase[idx] > 0)
            {
                bool flat = true; int nF = (int)Math.Round(v / track.ds);   // the next second: a straight being accelerated on
                for (int k = 0; k <= nF && flat; k += 4) { int j = (idx + k) % N; flat = line.phase[j] > 0 && v * v * Math.Abs(line.curv[j]) < 6; }
                if (flat) thr = 1;
            }
            // in a bend, clearly under his own profile where it accelerates: flat out as well (Dec 13, Adi "they are too slow":
            // the speed-error throttle left the best driver 5 to 7 km/h under his plan on 70 % throttle through every fast
            // bend, 0.5 s a lap at Monza). Not while the car slides, above ThrLat m/s^2 sideways (slow corners: the rear
            // steps out), held up by a car or in the lap-1 crowd
            if (!capped && !held && !offLane && !(lap < 2 && seen > 2) && err > ThrBend && brk <= 0.02 && v > 40
                && line.phase[idx] > 0 && Math.Abs(car.vy) < 0.045 * Math.Max(5, car.vx) && Math.Abs(car.r * v) < ThrLat) thr = 1;
            // superclip zone: stay flat while the MGU-K slows the car (the profile already has the speed it loses)
            // in the player's tow on a straight: flat out up to the cap, not the speed-error throttle (it left him 9 km/h
            // under a cap he needs full power to reach, so the player who had just passed him pulled away; Adi, Dec 13)
            if (chaseFlat && held && !capped && !offLane && err > 0.3 && brk <= 0.02 && line.phase[idx] > 0 && Math.Abs(car.r * v) < ThrLat) thr = 1;
            if (!capped && !held && !offLane && deploy != null && deploy[idx] < 0 && err > -5 && latFlat) { thr = 1; brk = 0; }
            // trail-braking stability: braking or lifting deep in a long bend shifts load off the rear, and the hot,
            // fully loaded rear tyres step out (the car yaws faster than the line turns). Ease off the brake and hold
            // a whiff of throttle (cancels engine braking and the MGU-K's lift drag) until the rear grips again.
            if (v > 20 && err < 0)
            {
                // only in a bend that keeps turning the same way (in esses the yaw rate leads the line's curvature) and
                // only with the body sliding out (slip angle past what a gripping car shows; at turn-in the car yaws
                // ahead of the line under it, but does not slide)
                double kL = line.curv[idx], kA = line.curv[(idx + (int)Math.Round(0.5 * v / track.ds)) % N];
                double yawExcess = car.r * Math.Sign(kL) - Math.Abs(v * kL), beta = -Math.Atan2(car.vy, Math.Max(5, car.vx)) * Math.Sign(kL) * 180 / Math.PI;
                if (Math.Abs(kL) > 0.003 && kA * Math.Sign(kL) > 0.5 * Math.Abs(kL) && yawExcess > 0.05 && beta > 3.2)
                {
                    double ease = Clamp((beta - 3.2) / 1.3, 0, 1);
                    brk *= 1 - ease; thr = brk > 0.02 ? 0 : 0.12 * ease;
                }
            }

            // ---- slide catch: with the tail stepping out, steer into the slide and damp the yaw ----
            // body slip angle bet (+ = the car moves to the left of where it points); tail out = moving towards the
            // outside of the way it yaws. A driver points the front wheels along the way the car is going and takes
            // off the lock the excess yaw needs; pure pursuit alone keeps steering into the bend as the tail swings.
            if (v > 12)
            {
                double bet = Math.Atan2(car.vy, Math.Max(5, car.vx)), sr = Math.Sign(car.r);
                double tailOut = -bet * sr, yawEx = Math.Abs(car.r) - Math.Abs(v * line.curv[idx]);
                double catchK = Clamp((tailOut - 0.05) / 0.05, 0, 1);   // from 3 deg, full at 6 deg
                if (catchK > 0 && yawEx > 0)
                {
                    double dCatch = bet - 0.08 * sr * yawEx;           // along the velocity, less the excess yaw
                    double dNow = -steer * lockNow;
                    if (dCatch * sr < dNow * sr) steer = Clamp(-(dNow + (dCatch - dNow) * catchK) / lockNow, -1, 1);
                }
            }

            // ---- stuck, spun or far off the track: put the car back on the line ----
            var pt = track.pts[idx];
            double hd = Math.Atan2(Math.Sin(car.heading - Math.Atan2(pt.ty, pt.tx)), Math.Cos(car.heading - Math.Atan2(pt.ty, pt.tx)));
            stuckT = (v < 2.5 && simTime > 4 && !formation && !(rc != null && rc.InQueue(slot))) || Math.Abs(hd) > 1.6 ? stuckT + dt : 0; // queued behind the safety car (or in the formation queue) is not stuck
            offT = Math.Abs(lateral) > track.HalfWidth(idx) + 3.0 ? offT + dt : 0;
            recovered = false;
            if (stuckT > 2.0 || offT > 1.2)
            {
                double keep = Math.Min(V(idx) * 0.6, 30);
                // a damaged car is put back slower, and well inside the track (never against the barrier); a bent car
                // pulls to one side, so it gets room on the side it pulls to
                double offR = line.off[idx];
                if (car.cfg.damage && car.damage.Any)
                {
                    keep *= Math.Sqrt(Clamp(car.DamageGrip(keep), 0.3, 1));
                    double roomR = Math.Max(0, track.HalfWidth(idx) - 2.0);
                    offR = Clamp(offR - Math.Sign(car.SteerOffsetDeg) * 0.5, -roomR, roomR);
                }
                int keepLap = lap; Place(idx, offR, keep); lap = keepLap; progress = lap + (double)idx / N - pitLoss / RefLap; // a reset is not a new grid slot: the lap count stays
                int g = 1; while (g < car.cfg.gearTopSpeeds.Length && keep * 3.6 > car.cfg.gearTopSpeeds[g - 1] * 0.8) g++;
                car.gear = g; stuckT = offT = 0; offset = offsetTarget = 0; recovered = true; mode = 0; atkRef = null; heldT = 0; diveOn = false; cbRef = null; exRef = null; exOn = false;
            }
            input = new CarInput(steer, thr, brk);
            return input;
        }

        // the stop itself: new set (the strategy's), wings, punctures. lapNow = the lap starting at the line of this stop.
        void Service(int lapNow)
        {
            boxing = false; pitStops++;
            car.RepairWings(); car.FixPunctures();
            car.wearF = car.wearR = 0; car.dirtF = car.dirtR = 0; car.tyreTF = car.tyreTR = car.cfg.tyreStart; car.tyreSF = car.tyreSR = double.NaN;
            if (strat != null) { tyreSet = strat.OnStop(lapNow, boxReason); TyreRules.Fit(car.cfg, tyreSet); setSerial++; }
            lastBoxReason = boxReason; lastCall = pitCall; boxReason = 0; pitCall = 0;
        }

        // At the line, before the plan's own call (TyreStrategy.BoxThisLap): the stop moved for the cars around (Adi, Dec 7).
        //  * undercut: held up a good part of the lap by the car ahead (who is not stopping himself), the stop due within
        //    3 laps: box now, for the new tyres' pace while he is still out on his old ones;
        //  * cover: the car that was right behind (1.5 s) at the last line has stopped since, for tyres: box now, before
        //    his new tyres take the place;
        //  * overcut: the car right ahead (2 s) boxes this lap and so would he: stay out 1-2 laps more in clean air while the
        //    other car's new tyres come in, if his own last that long.
        // Early only while the set after the stop still lasts to the flag before its cliff; never in the last 3 laps. Own dice (craftRng).
        void PitCall(IList<AiDriver> others)
        {
            AiDriver ahead = null, behind = null; double gA = 2.0, gB = 1.5;
            if (others != null)
                for (int i = 0; i < others.Count; i++)
                {
                    var o = others[i]; if (o == this || o.idx < 0) continue;
                    double g = (o.progress - progress) * RefLap;   // s: + ahead in the race
                    if (g > 0 && g < gA) { gA = g; ahead = o; } else if (g < 0 && -g < gB) { gB = -g; behind = o; }
                }
            AiDriver covered = coverRef; int coveredStops = coverStops;
            coverRef = behind; coverStops = behind != null ? behind.pitStops : 0;
            object heldBy = heldRef; double heldS = heldLap; heldRef = null; heldLap = 0;
            int ns = strat.NextStop, left = raceLaps - lap, due = ns - lap;   // due: laps to the planned stop (0: at the end of this one)
            if (ns < 0 || left < 3 || pit != null) return;
            int nextSet = strat.next + 1 < strat.sets.Count ? strat.sets[strat.next + 1] : strat.current;
            bool lastStop = strat.next + 1 >= strat.stopAfter.Count;
            bool lasts = !lastStop || left * strat.softRate / TyreSets.Life(nextSet) <= TyreStrategy.CliffWear - 0.04;   // the next set, from here to the flag, before its cliff
            // short stints (Dec 14, three stops in 15 laps: stints of 3-5 laps): an early call only once half of this stint is
            // run, and at most a third of it early (1 lap in a 4-lap stint, 3 in a 10-lap one). Before, an undercut 2 laps
            // into a 4-lap stint, then another, gave 4-5 stops on sets 14-36 % worn
            int stLen = Math.Max(1, ns - strat.stintStart), stDone = lap - strat.stintStart;
            bool halfRun = stDone >= Math.Max(2, stLen / 2); int earlyU = Math.Max(1, Math.Min(3, stLen / 3)), earlyC = Math.Max(1, Math.Min(4, stLen / 3));
            if (due >= 1 && due <= earlyU && halfRun && lasts && heldBy != null && heldS > Math.Max(6, 0.08 * RefLap) && aheadGap < 80
                && !(heldBy is AiDriver hb && (hb.boxing || hb.InPit)) && craftRng.NextDouble() < 0.45 + 0.45 * who.aggression)
            { boxing = true; boxReason = 0; pitCall = 1; undercuts++; return; }
            if (due >= 1 && due <= earlyC && halfRun && lasts && covered != null && covered.pitStops > coveredStops && covered.lastBoxReason == 0
                && craftRng.NextDouble() < 0.4 + 0.5 * who.consistency)
            { boxing = true; boxReason = 0; pitCall = 2; covers++; return; }
            int done = lap - strat.stintStart; double wear = Math.Max(car.wearF, car.wearR);
            if (due == 0 && ahead != null && ahead.boxing && ahead.boxReason == 0 && done >= 2 && left >= 4 && wear > 0)
            {
                double r = wear / done; int k = wear + 3 * r <= TyreStrategy.CliffWear - 0.02 ? 2 : wear + 2 * r <= TyreStrategy.CliffWear - 0.02 ? 1 : 0;
                if (!lastStop && strat.stopAfter[strat.next + 1] - (ns + k) < 2) k = 0;   // the stint after it keeps 2 laps
                if (k > 0 && left - k >= 2 && craftRng.NextDouble() < 0.35 + 0.5 * who.consistency)
                { strat.stopAfter[strat.next] = ns + k; pitCall = 3; overcuts++; }
            }
        }

        // In the pit lane: call every physics step instead of car.Step. The car follows its PitRun (no time is added: the
        // lane costs what it costs); laps, progress and the line crossing go on from the lane's track distance.
        public void PitStep(double dt, double simTime)
        {
            var r = pit; if (r == null) return;
            int N = track.N, before = idx;
            r.Step(dt); r.ApplyTo(car);
            prevIdx = before < 0 ? r.idx : before; idx = r.idx; lateral = r.lateral;
            if (prevIdx > N * 0.8 && idx < N * 0.2)
            {
                if (!double.IsNaN(lapStart)) { lastLap = simTime - lapStart; if (double.IsNaN(bestLap) || lastLap < bestLap) bestLap = lastLap; }
                lapStart = simTime; lap++; car.NewLap();
                if (strat != null && raceLaps > 0 && !boxing && strat.BoxThisLap(lap, Math.Max(car.wearF, car.wearR))) { boxing = true; boxReason = 0; }
                lapPace = 1 + (rng.NextDouble() - 0.5) * 0.02 * (1 - who.consistency);
            }
            if (r.TakeService()) Service(pitLapAfter);
            progress = lap + (double)idx / N - pitLoss / RefLap;
            if (r.Done)
            {
                // back on the track at pit-lane speed: merge from the edge towards the racing line
                r.HandBack(car); pit = null;
                offset = offsetTarget = lateral - line.off[idx]; stuckT = offT = mistakeT = 0; wasBraking = false;
            }
        }

        // Overtake Mode: used when armed on a straight to attack the car ahead, or (now and then, the calmer drivers)
        // saved to defend against a car close behind. Boost: now and then on a straight with a car close ahead or behind
        // and charge to spare, decided once per straight.
        void ErsButtons(double v, bool racing, bool brakingZone)
        {
            var c = car.cfg;
            if (c.ersPower <= 0 || formation || (rc != null && rc.NoOvertaking)) { car.otOn = car.boostOn = false; otWasArmed = car.otArmed; wasStraight = false; return; }
            bool onStraight = racing && !brakingZone && v > 40 && line.phase != null && line.phase[idx] > 0;
            if (car.otArmed && !otWasArmed) otSave = ersRng.NextDouble() < 0.3 * (1 - who.aggression);
            otWasArmed = car.otArmed;
            // attack: with the race craft lining up or making a pass, or from the exit onto the straight that leads to the
            // place he will pass, within 1 s (ersAttack, AiRacecraft.cs): the lap's allowance is saved for that straight,
            // not spent following 100 m back or on a straight that ends in a fast bend. Overtake Mode only spends the
            // allowance where it gives more than the car's own map, so on from the exit costs nothing until it counts.
            bool attack = seen > 0 ? mode == 1 || prepPass || ersAttack : aheadGap < 30 + 0.8 * v, defend = behindGap < 25;
            // against the player (within 1.2 s of him, AiRacecraft ersVsPlayer) nobody saves it: Overtake Mode on every
            // straight it is armed on, and the battery boost too while there is charge (only when racing the player, so a
            // rival's own pace without him is unchanged)
            if (ersVsPlayer) { attack = true; otSave = false; }
            car.otOn = car.otArmed && onStraight && car.OtLeft > 0 && (otSave ? defend : attack || defend);
            double soc = double.IsNaN(car.ersEnergy) ? 1 : car.ersEnergy / c.ersCapacity;
            if (onStraight && !wasStraight)
                boostWant = ((aheadGap < 30 && seen == 0) || behindGap < 20) && soc > 0.4 && ersRng.NextDouble() < 0.25 + 0.4 * who.aggression;   // attacking: ersPush
            wasStraight = onStraight;
            if (!onStraight || soc < 0.25 || (aheadGap > 60 && behindGap > 40)) boostWant = false;
            // the push for the pass: the last seconds of the attack straight, close behind or alongside (where the car
            // ahead clips or its map ramps down), with charge to spare
            car.boostOn = boostWant || (ersPush && onStraight && soc > 0.35) || (ersVsPlayer && onStraight && soc > 0.25) || (ersDefPl && onStraight && soc > 0.3);   // (the player right behind: defending with it, Dec 10)
        }

        public CarInput LastInput => input;
        double RefLap => line.lapTime > 0 ? line.lapTime : 90;
        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        // how far from the centre line the car's centre may be aimed: 1 m inside the edge, or the racing line itself
        // where it runs over a kerb (RacingLine.KerbIn / KerbOut)
        double Room(int i) { double r = track.HalfWidth(i) - 1.0, l = line.off[i]; if (l < 0) l = -l; return l > r ? l : r; }
    }

    // Car-to-car contact: each car's body is a capsule. Touching cars are pushed apart and get one rigid-body impulse at
    // the contact point (push + rubbing friction, on mass and yaw inertia). Barriers: Wall.
    public static class Traffic
    {
        // Barriers: distance from the centreline to the inner face of the wall (street circuit) or guardrail.
        // Matches where Trackside.cs draws them.
        public static double WallOffset(Track t) => t.width / 2 + (t.def != null ? t.def.barrier : 1.4 + (t.width < 10 ? 1.25 : 7.9));

        // Hitting the barrier: the speed into the wall is lost (a little bounces back), scraping along it
        // costs speed through friction, and a hit with the nose swings the car round.
        // The whole body counts (the same capsule as car-to-car contact), so a car going in nose or tail first stops
        // with its nose at the barrier, not with its centre there and the nose through it. Alongside the wall this
        // is the old test exactly. body = false: the old centre-only test (the pit road's own narrow walls).
        // Inside a tight bend the barrier stands closer (Trackside.Off: 0.8 of the radius); the wall follows it.
        public static bool Wall(FormulaCar c, TrackPoint p, double lateral, double wall, bool body = true)
        {
            const double Half = 0.95, Bounce = 0.2, Scrape = 0.45;
            double a = Math.Abs(lateral), sgn = lateral > 0 ? 1 : -1;
            if (body)
            {
                double k = p.curv * sgn;
                if (k * (wall + 0.05) > 0.8) wall = 0.8 / k - 0.05;
                if (a <= wall - (Half + FrontC)) return false;      // (nearly every call ends here)
            }
            else if (a <= wall - Half) return false;
            double nx = p.nx * sgn, ny = p.ny * sgn; // points out of the track
            double ch = Math.Cos(c.heading), sh = Math.Sin(c.heading);
            double over = a - (wall - Half);
            double fn = ch * nx + sh * ny;                         // how far the nose points at the wall (-1 = tail first)
            if (body) over += fn > 0 ? FrontC * fn : RearC * fn;
            if (over <= 0) return false;
            c.x -= nx * over; c.y -= ny * over;
            double wx = c.vx * ch - c.vy * sh, wy = c.vx * sh + c.vy * ch;
            double vn = wx * nx + wy * ny;
            if (vn <= 0) return true;
            double tx = -ny, ty = nx, vt = wx * tx + wy * ty;
            double J = (1 + Bounce) * vn;                         // impulse per unit mass
            // damage: the closing speed into the wall, landing on the side that faces it (the front corner when the
            // car is moving forwards into it, the rear corner when going backwards or hit tail first)
            {
                double ly = -sh * nx + ch * ny, lxn = ch * nx + sh * ny;
                double lx = c.vx >= 0 && lxn > -0.3 ? c.cfg.wheelbase * (1 - c.cfg.frontWeight) * (lxn > 0.7 ? 1.3 : 0.6) : -c.cfg.wheelbase * c.cfg.frontWeight * (lxn < -0.7 ? 1.3 : 0.6);
                c.ApplyImpact(vn, lx, ly > 0 ? 0.9 : -0.9, true);
            }
            double vt2 = vt - Math.Sign(vt) * Math.Min(Math.Abs(vt), Scrape * J);
            double vn2 = -Bounce * vn;
            wx = nx * vn2 + tx * vt2; wy = ny * vn2 + ty * vt2;
            c.vx = wx * ch + wy * sh; c.vy = -wx * sh + wy * ch;
            // the nose (or tail, in reverse) is what touches: the push acts ahead of the centre of gravity
            // (the tail, too, when the car slides into the wall tail first)
            double arm = c.cfg.wheelbase * (1 - c.cfg.frontWeight) * (c.vx >= 0 && !(body && fn < -0.2) ? 1 : -1);
            double cross = ch * -ny - sh * -nx;
            double dr = 0.35 * arm * J * c.cfg.mass / c.cfg.inertiaZ * cross;
            c.r = c.r * 0.6 + (dr < -3 ? -3 : dr > 3 ? 3 : dr);
            return true;
        }

        // Each car's body is a capsule: a centre segment from RearC to FrontC (m ahead of the CG) swept by R. It covers
        // the sides between the wheels too (two circles left a 0.6 m gap there that cars slid into). Adi OK'd, Dec 5.
        const double R = 0.95, FrontC = 1.55, RearC = -1.25, Len = FrontC - RearC;
        // Spin: share of the true yaw inertia response (1 = a rigid body: a hit off the centre turns the car as much as
        // physics says; the old contact used ~0.12 of a cruder moment). Rub: friction between the bodies (rubbing
        // wheels and sidepods drag each other).
        const double Spin = 1.0, Rub = 0.3, Bounce = 0.15;

        // closest points of the two capsules: la, lb = where along each car (m ahead of its CG); n = from a to b.
        // Also PhysicsCheck's overlap measure.
        internal static double Gap(FormulaCar a, FormulaCar b, double ca, double sa, double cb, double sb, out double la, out double lb, out double nx, out double ny)
        {
            double p1x = a.x + ca * RearC, p1y = a.y + sa * RearC, d1x = ca * Len, d1y = sa * Len;
            double p2x = b.x + cb * RearC, p2y = b.y + sb * RearC, d2x = cb * Len, d2y = sb * Len;
            double rx = p1x - p2x, ry = p1y - p2y, LL = Len * Len;
            double f = d2x * rx + d2y * ry, c = d1x * rx + d1y * ry, bb = d1x * d2x + d1y * d2y;
            double denom = Math.Max(0, LL * LL - bb * bb), sin2 = denom / (LL * LL);
            double s = denom > 1e-9 ? Clamp01((bb * f - c * LL) / denom) : 0, t = (bb * s + f) / LL;
            if (t < 0) { t = 0; s = Clamp01(-c / LL); } else if (t > 1) { t = 1; s = Clamp01((bb - c) / LL); }
            if (sin2 < 0.01)
            {
                // nearly parallel (within ~6 deg): the push acts at the middle of the overlap, blended into the end point
                double s0 = -c / LL, s1 = (bb - c) / LL, lo = Math.Max(0, Math.Min(s0, s1)), hi = Math.Min(1, Math.Max(s0, s1));
                if (lo <= hi) { double sm = 0.5 * (lo + hi); s = sm + (s - sm) * Math.Sqrt(sin2) * 10; t = Clamp01((bb * s + f) / LL); }
            }
            double dx = p2x + d2x * t - p1x - d1x * s, dy = p2y + d2y * t - p1y - d1y * s, d = Math.Sqrt(dx * dx + dy * dy);
            if (d > 1e-6) { nx = dx / d; ny = dy / d; } else { nx = -sa; ny = ca; }
            la = RearC + s * Len; lb = RearC + t * Len;
            return d;
        }
        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        // Touching cars are pushed apart and get one impulse at the contact point: along the normal (a firm, slightly
        // bouncy nudge) and along the surface (rubbing friction, at most Rub x the push). The impulse acts on each car's
        // mass and yaw inertia, so a hit near a car's nose or tail swings it round and a hit at its middle shoves it.
        // A circuit that crosses itself on a bridge (Suzuka): two cars close on the map but far apart along the lap are on
        // different levels, one on the bridge and one under it, and must not touch (Adi, Dec 12). ia, ib = the cars'
        // track points. Call it only for a track with a bridge, and only for cars already close on the map.
        public const double LevelGap = 40; // m along the lap: cars that really touch are within a few metres of lap distance
        public static bool OtherLevel(Track t, int ia, int ib)
        {
            if (ia < 0 || ib < 0) return false;
            int d = ia > ib ? ia - ib : ib - ia; if (d > t.N / 2) d = t.N - d;
            return d * t.ds > LevelGap;
        }

        public static bool Collide(FormulaCar a, FormulaCar b)
        {
            double dx0 = b.x - a.x, dy0 = b.y - a.y;
            if (dx0 * dx0 + dy0 * dy0 > 49) return false;
            double ca = Math.Cos(a.heading), sa = Math.Sin(a.heading), cb = Math.Cos(b.heading), sb = Math.Sin(b.heading);
            double d = Gap(a, b, ca, sa, cb, sb, out double la, out double lb, out double nx, out double ny);
            if (d >= 2 * R) return false;
            // contact point half way between the two centre-line points; arms from each CG
            double px = 0.5 * (a.x + ca * la + b.x + cb * lb), py = 0.5 * (a.y + sa * la + b.y + sb * lb);
            double rAx = px - a.x, rAy = py - a.y, rBx = px - b.x, rBy = py - b.y;
            double ma = a.cfg.mass, mb = b.cfg.mass, pen = 2 * R - d, wa = mb / (ma + mb);
            a.x -= nx * pen * wa; a.y -= ny * pen * wa; b.x += nx * pen * (1 - wa); b.y += ny * pen * (1 - wa);
            // world velocities of the cars and of their bodies at the contact point
            double avx = a.vx * ca - a.vy * sa, avy = a.vx * sa + a.vy * ca, bvx = b.vx * cb - b.vy * sb, bvy = b.vx * sb + b.vy * cb;
            double vrx = (bvx - b.r * rBy) - (avx - a.r * rAy), vry = (bvy + b.r * rBx) - (avy + a.r * rAx);
            double vn = vrx * nx + vry * ny;
            if (vn >= 0) return true;                                // touching but already parting
            double ima = 1 / ma, imb = 1 / mb, iia = Spin / a.cfg.inertiaZ, iib = Spin / b.cfg.inertiaZ;
            double rnA = rAx * ny - rAy * nx, rnB = rBx * ny - rBy * nx;
            double Jn = -(1 + Bounce) * vn / (ima + imb + rnA * rnA * iia + rnB * rnB * iib);
            // damage: each car where its body was touched (car frame), from the closing speed
            a.ApplyImpact(-vn, la + R * (ca * nx + sa * ny), R * (-sa * nx + ca * ny));
            b.ApplyImpact(-vn, lb - R * (cb * nx + sb * ny), -R * (-sb * nx + cb * ny));
            double tx = -ny, ty = nx, vt = vrx * tx + vry * ty, rtA = rAx * ty - rAy * tx, rtB = rBx * ty - rBy * tx;
            double Jt = -vt / (ima + imb + rtA * rtA * iia + rtB * rtB * iib), lim = Rub * Jn;
            if (Jt > lim) Jt = lim; else if (Jt < -lim) Jt = -lim;
            double Jx = Jn * nx + Jt * tx, Jy = Jn * ny + Jt * ty;   // on b; a gets -J
            avx -= Jx * ima; avy -= Jy * ima; bvx += Jx * imb; bvy += Jy * imb;
            a.r -= (rAx * Jy - rAy * Jx) * iia; b.r += (rBx * Jy - rBy * Jx) * iib;
            a.vx = avx * ca + avy * sa; a.vy = -avx * sa + avy * ca; b.vx = bvx * cb + bvy * sb; b.vy = -bvx * sb + bvy * cb;
            return true;
        }
    }
    // 2026 Overtake Mode detection (replaces DRS). Detection points sit Before m ahead of the start of the longest
    // flat-out runs of the racing line (its accelerate phase; at most two a lap, a quarter of a lap apart at least).
    // A car that crosses a point within Window s of the last car to cross it (any car, lapped ones too, as with DRS)
    // is armed until the next point; the new lap's energy allowance is given at the first point after the line.
    // The game calls Update for every car about 60 times a second; the headless tools never do, so nothing is armed there.
    public sealed class OvertakeRule
    {
        public const double Window = 1.0, Before = 150;
        // DRS cars (no battery: Rookie / Challenger): a detection point before every flat-out run of DrsMinRun m or more
        // (Adi, Dec 13: "DRS gives no advantage even within one second": with two points a lap, Monza's two 900 m
        // straights were armed 2 km earlier, so a car that closed up after that point had no DRS for half a lap)
        public const double DrsMinRun = 400; public const int DrsMax = 8;
        public readonly int[] points, drsPoints;
        public readonly bool[] drsWrap;   // per drsPoints: the detection of a zone over the timing line
        public readonly Track track;
        readonly double[] lastT, lastTD;

        public OvertakeRule(Track t, RacingLine line, int maxPoints = 2)
        {
            track = t;
            int N = t.N; var ph = line != null && line.phase != null && line.phase.Length == N ? line.phase : null;
            var found = new List<int>(); var foundD = new List<int>();
            if (ph != null)
            {
                // runs of accelerate phase, short gaps (< 40 m) bridged; start the scan where the line is not accelerating
                int s0 = -1; for (int i = 0; i < N && s0 < 0; i++) if (ph[i] <= 0) s0 = i;
                var runs = new List<(int start, int len)>();
                if (s0 >= 0)
                {
                    int bridge = (int)Math.Round(40 / t.ds), start = -1, end = -1;
                    for (int k = 1; k <= N; k++)
                    {
                        int i = (s0 + k) % N;
                        if (ph[i] > 0)
                        {
                            if (start < 0) start = k;
                            else if (k - end > bridge) { runs.Add((start, end - start + 1)); start = k; }
                            end = k;
                        }
                    }
                    if (start >= 0) runs.Add((start, end - start + 1));
                    runs.Sort((a, b) => b.len.CompareTo(a.len));
                    for (int r = 0; r < runs.Count && found.Count < maxPoints; r++)
                    {
                        if (r > 0 && runs[r].len < 0.45 * runs[0].len) break;
                        int p = (((s0 + runs[r].start - (int)Math.Round(Before / t.ds)) % N) + N) % N;
                        bool apart = true;
                        foreach (int q in found) { int d = Math.Abs(q - p); if (Math.Min(d, N - d) < N / 4) apart = false; }
                        if (apart) found.Add(p);
                    }
                    for (int r = 0; r < runs.Count && foundD.Count < DrsMax; r++)
                    {
                        if (runs[r].len * t.ds < DrsMinRun) break;
                        int p = (((s0 + runs[r].start - (int)Math.Round(Before / t.ds)) % N) + N) % N;
                        bool apart = true;
                        foreach (int q in foundD) { int d = Math.Abs(q - p); if (Math.Min(d, N - d) * t.ds < 300) apart = false; }
                        if (apart) foundD.Add(p);
                    }
                }
            }
            if (found.Count == 0) found.Add(0);   // the line itself
            found.Sort();
            points = found.ToArray(); lastT = new double[points.Length];
            // the circuit's fixed DRS zones (DrsZones.cs, Dec 18): their detection points, and where the wing may open
            var z = t.def != null ? DrsZones.Of(t.def.id) : null;
            if (z != null && N > 0 && t.length > 0)
            {
                foundD.Clear(); drsZone = new bool[N];
                for (int k = 0; k < z.GetLength(0); k++)
                {
                    foundD.Add(At(t, z[k, 0]));
                    int a = At(t, z[k, 1]), n = (int)Math.Round((z[k, 2] - z[k, 1]) / t.length * N);
                    for (int i = 0; i <= n && i < N; i++) drsZone[(a + i) % N] = true;
                }
            }
            if (foundD.Count == 0) foundD.AddRange(found);
            foundD.Sort(); drsPoints = foundD.ToArray(); lastTD = new double[drsPoints.Length];
            // detection points of zones that run over the timing line: they count on lap 1 too (Update, lapOne)
            drsWrap = new bool[drsPoints.Length];
            if (z != null && t.length > 0)
                for (int k = 0; k < z.GetLength(0); k++)
                    if (z[k, 2] > t.length) { int p = At(t, z[k, 0]); for (int j = 0; j < drsPoints.Length; j++) if (drsPoints[j] == p) drsWrap[j] = true; }
            Reset();
        }

        // the track point nearest s m from the timing line
        static int At(Track t, double s)
        {
            s %= t.length; if (s < 0) s += t.length;
            int i = (int)Math.Round(s / t.length * t.N) % t.N, best = i; double bd = double.MaxValue;
            for (int k = -4; k <= 4; k++) { int j = ((i + k) % t.N + t.N) % t.N; double d = Math.Abs(t.pts[j].s - s); if (d < bd) { bd = d; best = j; } }
            return best;
        }
        // per track point: inside a fixed DRS zone (null: the circuit has none, the wing may open on any straight)
        public readonly bool[] drsZone;

        // DRS in a race on a circuit with fixed zones: as Drs, and the wing opens only inside a zone (car.otIdx: the
        // track point Update saw last). Practice and qualifying: free, as before.
        public void DrsIn(FormulaCar car, bool race, double dt)
        {
            if (!race || drsZone == null) { Drs(car, race, dt); return; }
            int i = car.otIdx;
            bool free = car.otArmed && i >= 0 && i < drsZone.Length && drsZone[i];
            car.cfg.activeAero = free;
            if (!free && car.aeroX > 0) car.aeroX = Math.Max(0, car.aeroX - 8 * dt);
        }

        public void Reset() { for (int i = 0; i < lastT.Length; i++) lastT[i] = double.NaN; for (int i = 0; i < lastTD.Length; i++) lastTD[i] = double.NaN; }

        // DRS for the Rookie / Challenger cars (no battery, so no Overtake Mode; Adi, Dec 5): in a race the rear wing
        // may open on the straights only while the car is armed (Update: within Window s of the car ahead at a detection
        // point, from lap 2, never under the safety car); in practice and qualifying it opens freely, as before. The game
        // calls this after Update; dt = s since the last call. The physics still opens and closes the wing by itself
        // (CarConfig.activeAero); a wing that is open when the car stops being armed closes at the physics' own rate.
        public static void Drs(FormulaCar car, bool race, double dt)
        {
            bool free = !race || car.otArmed;
            car.cfg.activeAero = free;
            if (!free && car.aeroX > 0) car.aeroX = Math.Max(0, car.aeroX - 8 * dt);
        }

        // the car is at track point idx at time t. allowed = false: never armed now (lap 1, safety car / VSC, pit lane).
        public void Update(FormulaCar car, int idx, double t, bool allowed) => Update(car, idx, t, allowed, false);
        // lapOne: the car is on lap 1 of a race (green, no safety car): a DRS car crossing the detection point of a zone
        // that runs over the timing line is armed as from lap 2 (Adi, Dec 20: the start straight right after lap 1)
        public void Update(FormulaCar car, int idx, double t, bool allowed, bool lapOne)
        {
            int N = track.N, prev = car.otIdx; car.otIdx = idx;
            if (idx < 0) { car.otArmed = false; return; }
            if (prev < 0) return;
            int step = ((idx - prev) % N + N) % N;
            if (step == 0 || step > N / 2) return;    // standing still or going backwards
            bool drs = car.cfg.ersPower <= 0; var pts = drs ? drsPoints : points; var last = drs ? lastTD : lastT;
            for (int k = 0; k < pts.Length; k++)
            {
                int d = ((pts[k] - prev) % N + N) % N;
                if (d == 0 || d > step) continue;
                // crossed detection point k
                double gap = t - last[k];
                last[k] = t;
                if (car.otRefill || double.IsNaN(car.otEnergy)) car.OtRefill();
                bool ok = allowed || (lapOne && drs && drsWrap[k]);
                car.otArmed = ok && gap <= Window;   // NaN (nobody crossed yet) is not within the window
            }
            if (!allowed && !lapOne) car.otArmed = false;   // (lap 1: only a start-straight detection arms, above)
        }
    }

    // Level of detail for a rival's physics (CPU). A rival far from the player (and away from the camera) is
    // stepped less often with a longer step, as GT / F1 games do for cars you cannot see: 120 Hz beyond Gap2 m along
    // the track, 60 Hz beyond Gap4 m when no other car is within Alone m of it. Time stays exact: the car is `lag`
    // 240 Hz ticks behind the race clock and the next step covers all of them, so it never gains or loses time; when it
    // comes back (closer, in view, near another car) it catches up in one step and runs at 240 Hz again.
    // The player's car is never stepped here. Checked with Tools/PhysicsCheck "race" (LOD=1) and "perf".
    public sealed class AiLod
    {
        public static double Gap2 = 150, Gap4 = 400, Alone = 60;   // m along the track
        public int lag;                                            // 240 Hz ticks behind the race clock
        public int rate = 1;                                       // ticks per step now (1, 2 or 4)
        public object owner;                                       // the driver this belongs to (the game resets on a new one)

        // rate a rival should run at: gap = metres along the track to the player (0 = keep 240 Hz),
        // nearest = metres along the track to the nearest other car
        public static int Want(double gap, double nearest) => gap > Gap4 && nearest > Alone ? 4 : gap > Gap2 ? 2 : 1;

        // one 240 Hz tick of the race clock; true = handled here (stepped with the longer step, or skipped)
        public bool Tick(FormulaCar car, CarInput input, double h, int want)
        {
            rate = want;
            if (want <= 1 && lag == 0) return false;               // the caller steps it at 240 Hz
            lag++;
            if (lag >= want) { car.Step(input, lag * h); lag = 0; }
            return true;
        }
        // the rate for rival `me` (60 Hz is enough to call it): gap to the player's track point and to the nearest other
        // car, both along the track (a car closer than Alone to another one stays at 120 Hz at most, so contacts
        // are resolved on fresh positions). playerIdx < 0 or me.idx < 0: 240 Hz.
        public static int WantFor(Track t, int playerIdx, AiDriver me, IList<AiDriver> cars)
        {
            if (playerIdx < 0 || me.idx < 0) return 1;
            double gap = Gap(t, playerIdx, me.idx);
            if (gap <= Gap2) return 1;
            double nearest = gap;
            if (gap > Gap4)
                for (int j = 0; j < cars.Count && nearest > Alone; j++)
                {
                    var o = cars[j]; if (o == me || o.idx < 0) continue;
                    double g = Gap(t, o.idx, me.idx); if (g < nearest) nearest = g;
                }
            return Want(gap, nearest);
        }
        public static int WantFor(Track t, int playerIdx, int k, IList<AiDriver> cars) => WantFor(t, playerIdx, cars[k], cars);
        static double Gap(Track t, int a, int b) { int g = Math.Abs(a - b); g = Math.Min(g, t.N - g); return g * t.ds; }

        // overload for the bench: gap only
        public bool Tick(FormulaCar car, CarInput input, double h, double gap, double nearest = 1e9) => Tick(car, input, h, Want(gap, nearest));

        public double Behind(double h) => lag * h;                 // s: the car's state is this old (drawn this far ahead)
        public void Reset() { lag = 0; rate = 1; }
    }
}
