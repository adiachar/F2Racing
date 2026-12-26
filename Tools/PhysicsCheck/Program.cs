// Physics check: (1) replays the scenarios and compares with golden.csv from the JS version,
// (2) re-runs the calibration against the published FIA F2 figures.
using System.Globalization;
using System.Text.Json;
using FormulaSim;

const double H = 1.0 / 240;
// VARWIDTH=1: build the measured circuits with their per-point widths (Track.VariableWidth)
if (Environment.GetEnvironmentVariable("VARWIDTH") == "1") Track.VariableWidth = true;
if (Environment.GetEnvironmentVariable("KERBIN") is string kin) RacingLine.KerbIn = double.Parse(kin, CultureInfo.InvariantCulture);
if (Environment.GetEnvironmentVariable("KERBOUT") is string kout) RacingLine.KerbOut = double.Parse(kout, CultureInfo.InvariantCulture);
if (Environment.GetEnvironmentVariable("MAPMAX") != null) RacingLine.MapMax = double.Parse(Environment.GetEnvironmentVariable("MAPMAX"), CultureInfo.InvariantCulture);
Track[] Circuits() => FormulaSim.Circuits.All.Select(d => d.Build()).ToArray();
string[] CircuitNames = FormulaSim.Circuits.All.Select(c => c.name).ToArray();

// ---- circuit list guard: dotnet run -- circuitlist (Tools/Guards/circuit_order.sh, in the cloud build) ----
// Prints the circuits in order with each one's AI gains; the guard compares that with its lock file. Since structure
// step 4 a circuit carries its own gains (CircuitDef.aiGains / aiLowAero, set in Tracks/Circuits.cs), so the AI no longer
// finds them by a circuit's place. The place still matters to an online room's track and to a "map" setting saved before
// its id was saved: a circuit moved or removed would load another track there. And a gain changed by accident changes
// the rivals' pace (CLAUDE.md: solo AI pace must stay identical), so the numbers are locked too. Reads only.
if (args.Length > 0 && args[0] == "circuitlist")
{
    var allDefs = FormulaSim.Circuits.All; var inv = CultureInfo.InvariantCulture; bool listOk = allDefs.Select(d => d.id).Distinct().Count() == allDefs.Length;
    for (int i = 0; i < allDefs.Length; i++) Console.WriteLine($"circuit {i} {allDefs[i].id}");
    foreach (var d in allDefs)
    {
        bool ok = d.aiGains != null && d.aiGains.Length == new AiTuning().ToArray().Length && d.aiLowAero != null && d.aiLowAero.Length == 3 && d.aiLowAero.All(k => k != null && k.Length == 2);
        listOk &= ok;
        Console.WriteLine(!ok ? $"AiTuning.gains {d.id} MISSING (.Ai(7 gains, 3 x {{ grip, brakeUse }}) in Tracks/Circuits.cs)"
            : $"AiTuning.gains {d.id} " + string.Join(" ", d.aiGains.Select(x => x.ToString("R", inv))) + " | " + string.Join(" | ", d.aiLowAero.Select(k => k[0].ToString("R", inv) + " " + k[1].ToString("R", inv))));
    }
    Console.WriteLine(listOk ? "circuitlist: OK (every circuit has its id once and its own AI gains)" : "circuitlist: FAIL (every circuit needs its own id and its .Ai(...) gains in Tracks/Circuits.cs)");
    System.Environment.Exit(listOk ? 0 : 1);
}
// the player's steering hands for Match grip (PlayerSteer.Hands, one per car as the game keeps one for the player)
var handsTable = new System.Runtime.CompilerServices.ConditionalWeakTable<FormulaCar, PlayerSteer.Hands>();
PlayerSteer.Hands HandsOf(FormulaCar c) => handsTable.GetValue(c, _ => new PlayerSteer.Hands());

// ---- power oversteer check: dotnet run -- spin ----
// A steady corner on flat ground at a set speed and radius (steering held by a yaw-rate controller, throttle holding
// the speed), then FULL throttle with the steering frozen for 2.5 s: does the rear step out (body slip angle grows),
// and how fast. Per class, TC Off / Low, rear grip 100 / 94 / 88 %. Pure check, changes nothing.
AiDriver.RivalChase = Environment.GetEnvironmentVariable("RCHASE") != "0";
if (args.Length > 0 && args[0] == "coolpilot") // the after-race autopilot (PostRace.PlayerStep, copied): old and new, from the flag at racing speed, off the line
{
    double SafeK = double.Parse(Environment.GetEnvironmentVariable("SAFEK") ?? "0.7", CultureInfo.InvariantCulture), A0 = double.Parse(Environment.GetEnvironmentVariable("A0") ?? "10", CultureInfo.InvariantCulture), AV = double.Parse(Environment.GetEnvironmentVariable("AV") ?? "0.002", CultureInfo.InvariantCulture);
    const double Hc = 1.0 / 240, CoolMax = 150 / 3.6, CoolShare = 0.6, CoolDecel = 5.5, CoolBrake = 3.0, CoolAccel = 3.5;
    foreach (bool nw in new[] { false, true })
    {
        int spins = 0, offs = 0, runs = 0; double worst = 0;
        foreach (var def in FormulaSim.Circuits.All)
        foreach (double latO in new[] { -4.0, 0.0, 4.0 })
        foreach (double vK in new[] { 1.0, 0.8 })
        {
            var t = def.Build(); var cc = CarConfig.ForClass(0); cc.clA *= 0.36; cc.clAX *= 0.36; cc.abs = true; cc.tc = TcMode.High;
            var line = RacingLine.Compute(t, cc); int N = t.N; double ds = t.ds;
            var pace = new double[N]; var safeV = new double[N];
            for (int i = 0; i < N; i++) { pace[i] = Math.Min(CoolMax, Math.Max(9, CoolShare * line.speed[i])); safeV[i] = SafeK * line.speed[i]; }
            for (int r = 0; r < 2; r++) for (int i = N - 1; i >= 0; i--) { int j = (i + 1) % N; pace[i] = Math.Min(pace[i], Math.Sqrt(pace[j] * pace[j] + 2 * CoolBrake * ds)); safeV[i] = Math.Min(safeV[i], Math.Sqrt(safeV[j] * safeV[j] + 2 * CoolDecel * ds)); }
            for (int r = 0; r < 2; r++) for (int i = 0; i < N; i++) { int j = (i + 1) % N; pace[j] = Math.Min(pace[j], Math.Sqrt(pace[i] * pace[i] + 2 * CoolAccel * ds)); }
            var d = new AiDriver(t, line, cc, DriverProfile.Grid[0], AiTuning.ForGame(def, 0, 36), 1, 1);
            int i0 = 0; double hw0 = t.HalfWidth(i0) - 1.0, lat0 = Math.Max(-hw0, Math.Min(hw0, line.off[i0] + latO)), vFlag = vK * line.speed[i0];
            d.Place(i0, lat0, vFlag); var c = d.car; int idx = i0; double lat = lat0, latFlag = lat0 - line.off[i0], time = 0, maxSlip = 0; bool off = false; int steps = 0;
            while (time < 22)
            {
                // where the car is
                double bd = 1e18; int bi = idx;
                for (int k = -5; k <= 25; k++) { int j = ((idx + k) % N + N) % N; double dx = c.x - t.pts[j].x, dy = c.y - t.pts[j].y, q = dx * dx + dy * dy; if (q < bd) { bd = q; bi = j; } }
                idx = bi; lat = (c.x - t.pts[idx].x) * t.pts[idx].nx + (c.y - t.pts[idx].y) * t.pts[idx].ny;
                if (steps++ % 4 == 0) WheelContact.Update(t, line, c, idx, lat, 1);
                double v = Math.Sqrt(c.vx * c.vx + c.vy * c.vy); int i3 = (idx + 3) % N;
                double ramp = vFlag - CoolDecel * time, safe = nw ? safeV[i3] : 0.9 * line.speed[i3];
                double cap = Math.Max(pace[i3], Math.Min(ramp, safe));
                if (nw) latFlag = latFlag > 0 ? Math.Max(0, latFlag - 1.2 * Hc) : Math.Min(0, latFlag + 1.2 * Hc);
                double Ld = nw ? 6 + 0.45 * v : 5 + 0.22 * v; int ia = (idx + Math.Max(1, (int)Math.Round(Ld / ds))) % N;
                double room = t.HalfWidth(ia) - 1.0, offA = Math.Max(-room, Math.Min(room, line.off[ia] + (nw ? latFlag : 0)));
                var pa = t.pts[ia]; double tx = pa.x + pa.nx * offA - c.x, ty = pa.y + pa.ny * offA - c.y, ch = Math.Cos(c.heading), sh = Math.Sin(c.heading);
                double fx = ch * tx + sh * ty, fy = -sh * tx + ch * ty, d2 = Math.Max(1.0, fx * fx + fy * fy), delta = Math.Atan(c.cfg.wheelbase * 2 * fy / d2);
                if (nw) { double dMax = Math.Atan(c.cfg.wheelbase * (A0 + AV * v * v) / Math.Max(25, v * v)); delta = Math.Max(-dMax, Math.Min(dMax, delta)); }
                double lockNow = c.lockAngle > 1e-4 ? c.lockAngle : c.cfg.maxLockDeg * Math.PI / 180, steer = Math.Max(-1, Math.Min(1, -delta / lockNow)), err = cap - v;
                double thr = Math.Max(0, Math.Min(v < 12 ? 0.35 : 0.6, err * 0.35)), brk = Math.Max(0, Math.Min(0.7, -err * 0.45)); if (brk > 0.02) thr = 0;
                c.Step(new CarInput(steer, thr, brk), Hc); time += Hc;
                if (v > 5) maxSlip = Math.Max(maxSlip, Math.Abs(Math.Atan2(c.vy, Math.Max(1, c.vx))) * 57.3);
                if (Math.Abs(lat) > t.HalfWidth(idx) + 0.95) off = true;
            }
            runs++; if (maxSlip > 20) spins++; if (off) offs++; worst = Math.Max(worst, maxSlip);
            if (maxSlip > 20 || off) Console.WriteLine($"    {(nw ? "new" : "old")} {def.id,-11} lat {latO,4:F0} v {vFlag * 3.6,3:F0}: max slide {maxSlip,5:F1} deg{(off ? ", off the track" : "")}");
        }
        Console.WriteLine($"COOLPILOT {(nw ? "new" : "old")}: {runs} runs, spins (slide over 20 deg) {spins}, off the track {offs}, worst slide {worst:F1} deg");
    }
    return;
}
if (args.Length > 0 && args[0] == "linedump") // linedump <circuit id> [step m]: the racing line against the track, every step
{
    var def = FormulaSim.Circuits.All.First(d => d.id == args[1]); var t = def.Build(); var cc = CarConfig.ForClass(0); cc.clA *= 0.36; cc.clAX *= 0.36;
    var line = RacingLine.Compute(t, cc); int st = (int)Math.Round((args.Length > 2 ? double.Parse(args[2], CultureInfo.InvariantCulture) : 20) / t.ds);
    Console.WriteLine($"{def.id}: lap {line.lapTime:F2} s, N {t.N}, ds {t.ds:F2}");
    for (int i = 0; i < t.N; i += st)
    {
        double kt = t.pts[i].curv, kl = line.curv[i];
        Console.WriteLine($"  s {t.pts[i].s,5:F0} trackR {(Math.Abs(kt) < 1e-4 ? 9999 : 1 / kt),6:F0} lineR {(Math.Abs(kl) < 1e-4 ? 9999 : 1 / kl),6:F0} off {line.off[i],5:F1} / {t.HalfWidth(i):F1} kerb {(t.kerbL[i] > 0 ? "L" : "-")}{(t.kerbR[i] > 0 ? "R" : "-")} v {line.speed[i] * 3.6,4:F0} ph {line.phase[i]}");
    }
    return;
}
if (args.Length > 0 && args[0] == "drszones") // the flat-out runs of every circuit (Rookie car, 36 % downforce) and the DRS / Overtake detection points
{
    foreach (var def in FormulaSim.Circuits.All)
    {
        var t = def.Build(); var cc = CarConfig.ForClass(2); cc.clA *= 0.36; cc.clAX *= 0.36; var line = RacingLine.Compute(t, cc); int N = t.N;
        var rule = new OvertakeRule(t, line); var ph = line.phase;
        int s0 = -1; for (int i = 0; i < N && s0 < 0; i++) if (ph[i] <= 0) s0 = i;
        var runs = new List<(int start, int len)>(); int bridge = (int)Math.Round(40 / t.ds), st = -1, en = -1;
        for (int k = 1; k <= N; k++) { int i = (s0 + k) % N; if (ph[i] > 0) { if (st < 0) st = k; else if (k - en > bridge) { runs.Add((st, en - st + 1)); st = k; } en = k; } }
        if (st >= 0) runs.Add((st, en - st + 1));
        Console.WriteLine($"{def.id}: lap {t.length:F0} m; Overtake Mode points at {string.Join(", ", rule.points.Select(q => $"{t.pts[q].s:F0} m"))}; DRS points at {string.Join(", ", rule.drsPoints.Select(q => $"{t.pts[q].s:F0} m"))}");
        foreach (var r in runs.Where(r => r.len * t.ds >= 250).OrderBy(r => r.start))
        {
            int a0 = (s0 + r.start) % N, a1 = (s0 + r.start + r.len - 1) % N;
            // which detection point arms this run: the last one before its end
            int best = -1, bd = int.MaxValue; foreach (int q in rule.drsPoints) { int d = ((a1 - q) % N + N) % N; if (d < bd) { bd = d; best = q; } }
            int toStart = ((a0 - best) % N + N) % N; if (toStart > N / 2) toStart -= N;
            Console.WriteLine($"   flat-out run {t.pts[a0].s,5:F0} to {t.pts[a1].s,5:F0} m ({r.len * t.ds,5:F0} m), top {line.speed[a1] * 3.6,3:F0} km/h: armed by the point {toStart * t.ds,6:F0} m before its start");
        }
    }
    return;
}
if (args.Length > 0 && args[0] == "lengths") // each circuit's length and the race laps of every race-distance setting (Commentary.cs: the voiced lap counts)
{
    var pct = new[] { 10.0, 25, 50, 100 }; var all = new SortedSet<int> { 1, 3, 5, 10 };
    foreach (var def in FormulaSim.Circuits.All)
    {
        if (def.id == "test") continue;
        var t = def.Build(); var laps = new List<int>();
        foreach (var p in pct) { int n = Math.Max(1, (int)Math.Ceiling(305000.0 * p / 100 / t.length)); laps.Add(n); all.Add(n); }
        Console.WriteLine($"{def.id,-12} {t.length,7:F0} m  laps {string.Join(" ", laps)}");
    }
    Console.WriteLine("all lap counts: " + string.Join(" ", all));
    return;
}
if (args.Length > 0 && args[0] == "boost") // guard: the BOOST button must deploy and must add power at speed (run: dotnet run -c Release -- boost)
{
    double Run(bool boost, out int act)
    {
        var car = new FormulaCar(new CarConfig { fuelStart = 70 }) { vx = 60 / 3.6 }; car.gear = 2; car.standingStart = false; act = 0;
        for (int i = 0; i < (int)(6.0 / H); i++) { car.boostOn = boost; car.Step(new CarInput(0, 1, 0), H); if (car.boostActive) act++; }
        return car.x;
    }
    double d0 = Run(false, out int a0), d1 = Run(true, out int a1);
    Console.WriteLine($"boost off: {d0:F1} m ({a0} active steps); boost on: {d1:F1} m ({a1} active steps)");
    if (a0 != 0 || a1 < 100 || d1 <= d0) { Console.WriteLine("BOOST GUARD FAILED"); System.Environment.Exit(1); }
    Console.WriteLine("boost guard ok"); return;
}
if (args.Length > 0 && args[0] == "spin")
{
    foreach (int cls in new[] { 0 })
    foreach (var (kmh, glat) in new[] { (70.0, 1.6), (100.0, 1.8), (130.0, 2.0), (170.0, 2.2) })
    foreach (var tc in new[] { TcMode.Off, TcMode.Low })
    foreach (double rg in new[] { 1.00, 0.94, 0.88 })
    {
        var cfg = CarConfig.ForClass(cls); cfg.tc = tc; cfg.rearGrip *= rg;
        var car = new FormulaCar(cfg);
        double v0 = kmh / 3.6, R = v0 * v0 / (glat * 9.81);
        car.vx = v0; double steer = 0.1;
        for (int i = 0; i < 240 * 6; i++)
        {
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
            steer = Math.Clamp(steer + 1.5 * (v / R - car.r) * H, -1, 1);
            double thr = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
            car.Step(new CarInput(steer, thr, brk), H);
        }
        double b0 = Math.Atan2(car.vy, car.vx) * 180 / Math.PI, maxB = 0, tSpin = double.NaN, r0 = car.r; int g0 = car.gear;
        for (int i = 0; i < 240 * 25 / 10; i++)
        {
            car.Step(new CarInput(steer, 1, 0), H);
            double b = Math.Atan2(car.vy, car.vx) * 180 / Math.PI;
            if (Math.Abs(b) > Math.Abs(maxB)) maxB = b;
            if (double.IsNaN(tSpin) && Math.Abs(b - b0) > 12) tSpin = i * H;
        }
        double vEnd = Math.Sqrt(car.vx * car.vx + car.vy * car.vy) * 3.6;
        Console.WriteLine($"{CarConfig.ClassNames[cls],-15} {kmh,4:F0} km/h R {R,5:F0} m {glat:F1} g gear {g0} TC {tc,-4} rear {rg * 100,3:F0}%: slip {b0,6:F1} -> max {maxB,6:F1} deg, {(double.IsNaN(tSpin) ? "holds" : $"steps out >12 deg after {tSpin:F2} s")}, end {vEnd,4:F0} km/h");
    }
    return;
}

// ---- DRS gain: dotnet run -- drsgain ----
// The game's cars (36 % downforce) flat out on a straight from 140 km/h: speed after 300 / 600 / 900 / 1200 m with the
// rear wing shut and open, and in a rival's tow (TOW = 0..1 share of the drag taken away, default 0.25); top speed.
// Env CDX1 / CDX2: try other open-wing drag areas for the Challenger / Rookie cars. Pure check, changes nothing.
if (args.Length > 0 && args[0] == "drsgain")
{
    double tow = double.Parse(Environment.GetEnvironmentVariable("TOW") ?? "0.25", CultureInfo.InvariantCulture);
    foreach (int cls in new[] { 1, 2 })
    {
        var cfg = CarConfig.ForClass(cls); cfg.tc = TcMode.High; cfg.abs = true; cfg.clA *= 0.36; cfg.clAX *= 0.36; cfg.fuel = false;
        string ev = Environment.GetEnvironmentVariable(cls == 1 ? "CDX1" : "CDX2");
        if (ev != null) cfg.cdAX = double.Parse(ev, CultureInfo.InvariantCulture);
        double[] Run(bool open, double towK, double v0, out double top)
        {
            var c = cfg.Clone(); c.activeAero = open; if (towK > 0) { c.cdA *= 1 - towK; c.cdAX *= 1 - towK; }
            var car = new FormulaCar(c) { vx = v0 / 3.6, gear = 3 };
            var r = new double[4]; double x = 0; int k = 0;
            for (int i = 0; i < 240 * 90; i++)
            {
                car.Step(new CarInput(0, 1, 0), H); x += car.vx * H;
                while (k < 4 && x >= 300 * (k + 1)) r[k++] = car.vx * 3.6;
            }
            top = car.vx * 3.6; return r;
        }
        var a = Run(false, 0, 140, out double tA); var b = Run(true, 0, 140, out double tB);
        var ct = Run(false, tow, 140, out double tC); var d = Run(true, tow, 140, out double tD);
        string R(double[] q) => $"{q[0]:F0} / {q[1]:F0} / {q[2]:F0} / {q[3]:F0}";
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} cdA {cfg.cdA:F2} -> open {cfg.cdAX:F2} (-{(1 - cfg.cdAX / cfg.cdA) * 100:F0} %), km/h at 300/600/900/1200 m from 140:");
        Console.WriteLine($"     shut {R(a)} top {tA:F0} | open {R(b)} top {tB:F0} | gain at 600 m {b[1] - a[1]:+0.0;-0.0} at 900 m {b[2] - a[2]:+0.0;-0.0} top {tB - tA:+0.0;-0.0}");
        Console.WriteLine($"     in tow {tow:F2}: shut {R(ct)} | open {R(d)} | open+tow vs shut alone at 900 m {d[2] - a[2]:+0.0;-0.0}");
    }
    { // Premier: Overtake Mode (no DRS on that car: its wings open on every straight)
        var cfg = CarConfig.ForClass(0); cfg.tc = TcMode.High; cfg.abs = true; cfg.clA *= 0.36; cfg.clAX *= 0.36; cfg.fuel = false;
        double[] RunP(bool ot, double towK, out double top)
        {
            var c = cfg.Clone(); if (towK > 0) { c.cdA *= 1 - towK; c.cdAX *= 1 - towK; }
            var car = new FormulaCar(c) { vx = 140 / 3.6, gear = 3, otArmed = ot, otOn = ot, ersEnergy = c.ersCapacity * 0.8 };
            var r = new double[4]; double x = 0; int k = 0;
            for (int i = 0; i < 240 * 25; i++) { car.Step(new CarInput(0, 1, 0), H); x += car.vx * H; while (k < 4 && x >= 300 * (k + 1)) r[k++] = car.vx * 3.6; }
            top = car.vx * 3.6; return r;
        }
        var a = RunP(false, 0, out double tA); var b = RunP(true, 0, out double tB); var d = RunP(true, tow, out double tD);
        string R(double[] q) => $"{q[0]:F0} / {q[1]:F0} / {q[2]:F0} / {q[3]:F0}";
        Console.WriteLine($"  {CarConfig.ClassNames[0],-15} Overtake Mode, km/h at 300/600/900/1200 m from 140: off {R(a)} | on {R(b)} | gain at 600 m {b[1] - a[1]:+0.0;-0.0} at 900 m {b[2] - a[2]:+0.0;-0.0} | on + tow {R(d)}");
    }
    return;
}

// ---- traction control Off really is off: dotnet run -- tcoff ----
// Guard for Adi's "TC is off but the game still controls the gas" (Dec 4 and Dec 5). The player's whole throttle chain,
// pedal -> PlayerThrottle.Apply (Assets/Scripts/Core/PlayerThrottle.cs, every game-side throttle aid) -> FormulaCar, with
// the game's car (36 % downforce, launch clutch) and every aid that could cut power switched on (Handling test, slide
// control 10 deg, throttle curve). Full pedal out of a slow corner (steering frozen) and from 50 km/h in a straight line:
//   TC Off:   the throttle reaching the physics is the pedal at every step, the physics' TC never acts, the rears
//             spin up (slip ratio > 0.5) and the car steps out (> 12 deg) — nothing holds it.
//   TC Low / High: the car holds (< 12 deg), the TC acts.
// Prints FAIL lines and exits 1 if any of that breaks. Pure check, changes nothing.
if (args.Length > 0 && args[0] == "tcoff")
{
    if (Environment.GetEnvironmentVariable("CSR") is string csr) PlayerSteer.CsReserve = double.Parse(csr, CultureInfo.InvariantCulture);
    int fails = 0;
    CarConfig GameCar(int cls, TcMode tc)
    {
        var c = CarConfig.ForClass(cls); c.tc = tc; c.abs = true;
        c.clA *= 0.36; c.clAX *= 0.36;                                          // GameManagerSettings.ScaleAero (36 %)
        if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; // GameManagerSettings.Launch
        return c;
    }
    void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("  FAIL: " + what); } }
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (var tc in new[] { TcMode.Off, TcMode.Low, TcMode.High })
    {
        string name = $"{CarConfig.ClassNames[cls],-15} TC {tc,-4}";
        // (1) out of a slow corner: 70 km/h at 1.4 g, then the pedal flat for 2 s with the steering held
        var car = new FormulaCar(GameCar(cls, tc));
        double v0 = 70 / 3.6, R = v0 * v0 / (1.4 * 9.81), steer = 0.1;
        car.vx = v0;
        for (int i = 0; i < 240 * 6; i++)
        {
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
            steer = Math.Clamp(steer + 1.5 * (v / R - car.r) * H, -1, 1);
            double thr = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
            car.Step(new CarInput(steer, thr, brk), H);
        }
        double b0 = Math.Atan2(car.vy, car.vx) * 180 / Math.PI, maxB = 0, minSent = 1, maxK = 0; int tcSteps = 0;
        for (int i = 0; i < 240 * 2; i++)
        {
            float sent = PlayerThrottle.Apply(1f, tc, true, 10f, 40f, car.alphaR);
            minSent = Math.Min(minSent, sent);
            car.Step(new CarInput(steer, sent, 0), H);
            if (car.tcActive) tcSteps++;
            maxK = Math.Max(maxK, car.slipRatioR);
            double b = Math.Abs(Math.Atan2(car.vy, car.vx) * 180 / Math.PI - b0);
            if (b > maxB) maxB = b;
        }
        // (2) straight line from 50 km/h, the pedal flat for 2 s
        var st = new FormulaCar(GameCar(cls, tc)); st.vx = 50 / 3.6;
        for (int i = 0; i < 24; i++) st.Step(new CarInput(0, 0.3, 0), H);
        double maxKs = 0, minSentS = 1; int tcS = 0;
        for (int i = 0; i < 240 * 2; i++)
        {
            float sent = PlayerThrottle.Apply(1f, tc, true, 10f, 40f, st.alphaR);
            minSentS = Math.Min(minSentS, sent);
            st.Step(new CarInput(0, sent, 0), H);
            maxKs = Math.Max(maxKs, st.slipRatioR); if (st.tcActive) tcS++;
        }
        Console.WriteLine($"{name}: corner exit: throttle sent >= {minSent:F2}, slide +{maxB,5:F1} deg, rear slip ratio {maxK,5:F2}, TC acted {tcSteps * H:F2} s | straight: throttle >= {minSentS:F2}, slip ratio {maxKs,5:F2}, TC acted {tcS * H:F2} s");
        if (tc == TcMode.Off)
        {
            Check(minSent == 1 && minSentS == 1, $"{name}: a game-side aid cut the throttle (PlayerThrottle.Apply must return the pedal with TC Off)");
            Check(tcSteps == 0 && tcS == 0, $"{name}: the physics' traction control acted with TC Off");
            Check(maxB > 12, $"{name}: the car held the corner exit at full throttle (+{maxB:F1} deg): something still limits the power");
            Check(maxK > 0.5 || maxKs > 0.5, $"{name}: the rears never spun up");
        }
        else
        {
            Check(maxB < 12, $"{name}: the car stepped out (+{maxB:F1} deg): traction control did not hold it");
            Check(tcSteps > 0, $"{name}: traction control never acted");
        }
    }
    Console.WriteLine(fails == 0 ? "tcoff: PASS (TC Off = nothing cuts the power; TC Low / High hold the car)" : $"tcoff: {fails} FAIL");
    System.Environment.Exit(fails == 0 ? 0 : 1); // (top-level statements return void here)
}

// ---- steering that matches grip: dotnet run -- steergrip ----
// Settings > Steering at speed > Match grip (Assets/Scripts/Game/PlayerSteer.cs, input side only). The game's car (36 %
// downforce, TC High, the game's steering rack speed, speedSens 0), a steady corner at a set speed with the driver's
// input held for 3 s (throttle holds the speed): the lateral g over the last second and the front tyres' slip against
// their peak-grip angle. For each speed: the best g any input gets; with "Off" (full lock at every speed) the thumb
// travel at which 98 % of it is reached and what a full thumb gives; with Match grip what a full thumb gives.
// Then a catch: a power slide (TC Off, 100 km/h) countersteered by a driver who reacts after 0.25 s with a thumb
// proportional to the slide. Pure check, changes nothing.
if (args.Length > 0 && args[0] == "steergrip")
{
    CarConfig GameCar(int cls, TcMode tc)
    {
        var c = CarConfig.ForClass(cls); c.tc = tc; c.abs = true;
        c.clA *= 0.36; c.clAX *= 0.36;                                          // GameManagerSettings.ScaleAero (36 %)
        if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; // GameManagerSettings.Launch
        c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;                  // GameManagerSettings.SteerRate / steerRet; Match grip runs full lock
        return c;
    }
    int GearFor(CarConfig c, double kmh) { for (int gi = 0; gi < c.gearTopSpeeds.Length; gi++) if (c.gearTopSpeeds[gi] > kmh * 1.08) return gi + 1; return c.gearTopSpeeds.Length; }
    double SlipK(FormulaCar car)
    {
        var c = car.cfg; double lr = Math.Clamp(car.fzF / (c.mass * 9.81 * c.frontWeight), 0.3, 6);
        return Math.Abs(car.alphaF) / (PlayerSteer.PeakBa(c) / (c.tireB * Math.Pow(lr, -c.slipGrowth)));
    }
    (double g, double fk, bool ok) Hold(int cls, double kmh, double s, bool grip)
    {
        var cfg = GameCar(cls, TcMode.High);
        var car = new FormulaCar(cfg) { vx = kmh / 3.6, gear = GearFor(cfg, kmh) };
        double v0 = kmh / 3.6, sum = 0, fk = 0; int n = 0; bool ok = true;
        for (int i = 0; i < 240 * 3; i++)
        {
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
            double sIn = s * Math.Min(1, i / 48.0);                                 // the thumb moves over 0.2 s
            double thr = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
            car.Step(new CarInput(grip ? PlayerSteer.Grip(car, sIn, HandsOf(car)) : sIn, thr, brk), H);
            if (Math.Abs(Math.Atan2(car.vy, car.vx)) > 0.25) { ok = false; break; }
            if (i >= 240 * 2) { sum += Math.Abs(car.ay) / 9.81; fk += SlipK(car); n++; }
        }
        double vEnd = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
        if (vEnd < 0.92 * v0) ok = false;                                       // (300 km/h: the car cannot hold that speed in a corner)
        return n > 0 ? (sum / n, fk / n, ok) : (0, 0, false);
    }
    int sgFails = 0;
    foreach (int cls in new[] { 0, 1, 2 })
    {
        Console.WriteLine($"{CarConfig.ClassNames[cls]} (36 % downforce, TC High): steady corner, input held");
        foreach (double kmh in new[] { 60.0, 100, 150, 200, 250, 300 })
        {
            double best = 0; var offG = new double[51]; var gripG = new double[51];
            for (int k = 1; k <= 50; k++)
            {
                var o = Hold(cls, kmh, k / 50.0, false); offG[k] = o.ok ? o.g : 0;
                var q = Hold(cls, kmh, k / 50.0, true); gripG[k] = q.ok ? q.g : 0;
                best = Math.Max(best, Math.Max(offG[k], gripG[k]));
            }
            int off98 = 0, grip98 = 0;
            for (int k = 50; k >= 1; k--) { if (offG[k] >= 0.98 * best) off98 = k; if (gripG[k] >= 0.98 * best) grip98 = k; }
            var oF = Hold(cls, kmh, 1, false); var gF = Hold(cls, kmh, 1, true);
            string Res((double g, double fk, bool ok) r) => r.ok ? $"{r.g,4:F2} g (fronts at {r.fk,4:F2}x peak slip)" : "  --  (spun or lost speed)";
            Console.WriteLine($"  {kmh,3:F0} km/h: best {best:F2} g | Off: 98 % at {(off98 > 0 ? $"{off98 * 2,3}" : " --")} % thumb, full thumb {Res(oF)} | Match grip: 98 % at {(grip98 > 0 ? $"{grip98 * 2,3}" : " --")} % thumb, full thumb {Res(gF)}");
            // guard: where the car can hold the speed, a full thumb with Match grip gets (nearly) the best grip, fronts at their peak
            if (kmh >= 100 && kmh <= 200 && !(gF.ok && gF.g >= 0.97 * best && gF.fk > 0.9 && gF.fk < 1.15))
            { sgFails++; Console.WriteLine($"  FAIL: {CarConfig.ClassNames[cls]} {kmh:F0} km/h: Match grip at full thumb is not at the front's peak grip"); }
        }
    }
    // turn-in: straight at a speed, the thumb to a level in 0.1 s and held: time to 90 % of the settled g, yaw-rate overshoot
    Console.WriteLine("Turn-in (Apex Premier): thumb to the level in 0.1 s, held 3 s: time to 90 % of the settled g, yaw-rate overshoot");
    foreach (double kmh in new[] { 100.0, 200 })
    foreach (var (sv, grip) in new[] { (0.15, false), (1.0, false), (0.6, true), (1.0, true) })
    {
        var cfg = GameCar(0, TcMode.High); var car = new FormulaCar(cfg) { vx = kmh / 3.6, gear = GearFor(cfg, kmh) };
        double v0 = kmh / 3.6; var ayL = new double[240 * 3]; var rL = new double[240 * 3];
        for (int i = 0; i < 240 * 3; i++)
        {
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
            double sIn = sv * Math.Min(1, i / 24.0), thr = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
            car.Step(new CarInput(grip ? PlayerSteer.Grip(car, sIn, HandsOf(car)) : sIn, thr, brk), H);
            ayL[i] = Math.Abs(car.ay) / 9.81; rL[i] = Math.Abs(car.r);
        }
        double gSet = 0, rSet = 0, rMax = 0; for (int i = 480; i < 720; i++) { gSet += ayL[i] / 240; rSet += rL[i] / 240; }
        int t90 = -1; for (int i = 0; i < 720; i++) { if (t90 < 0 && ayL[i] >= 0.9 * gSet) t90 = i; rMax = Math.Max(rMax, rL[i]); }
        Console.WriteLine($"  {kmh,3:F0} km/h {(grip ? "Match grip" : "Off       ")} thumb {sv * 100,3:F0} %: settled {gSet:F2} g, 90 % after {t90 * H:F2} s, yaw overshoot {(rSet > 0 ? (rMax / rSet - 1) * 100 : 0),4:F0} %");
    }
    // the catch: a 100 km/h left-hander at 1.5 g, TC Off, the pedal to 80 % (the rear lets go); the driver reacts after
    // 0.3 s with a quick thumb (full countersteer at 5 deg of slide, as a startled thumb on glass does) and the pedal back
    // to 40 %. Max slide, and how far the car then swings back the other way (an over-correction, the tank slapper).
    Console.WriteLine("Catch: TC Off power slide at 100 km/h, countersteer after 0.3 s (full thumb at 5 deg of slide), pedal 80 % -> 40 %");
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (bool grip in new[] { false, true })
    {
        var cfg = GameCar(cls, TcMode.Off); var car = new FormulaCar(cfg) { vx = 100 / 3.6, gear = GearFor(cfg, 100) };
        double v0 = 100 / 3.6, R = v0 * v0 / (1.5 * 9.81), steer = -0.1;
        for (int i = 0; i < 240 * 6; i++)
        {
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
            steer = Math.Clamp(steer - 1.5 * (v / R - car.r) * H, -1, 1);           // a left-hander (input < 0 = left)
            double thr = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1);
            car.Step(new CarInput(grip ? PlayerSteer.Grip(car, steer, HandsOf(car)) : steer, thr, 0), H);
        }
        double b0 = Math.Atan2(car.vy, car.vx), maxB = 0, maxBack = 0, tBack = double.NaN, hold = steer;
        bool spun = false;
        for (int i = 0; i < 240 * 4; i++)
        {
            double t = i * H, beta = Math.Atan2(car.vy, car.vx) - b0;                   // extra slide (rad): the tail out to the right = beta < 0
            double sIn = hold, thr = 0.8;
            if (t >= 0.3) { sIn = Math.Clamp(-beta / (5 * Math.PI / 180), -1, 1); thr = 0.4; } // towards the slide
            car.Step(new CarInput(grip ? PlayerSteer.Grip(car, sIn, HandsOf(car)) : sIn, thr, 0), H);
            double bd = -beta * 180 / Math.PI;
            if (bd > maxB) maxB = bd;
            if (-bd > maxBack) maxBack = -bd;
            if (Math.Abs(bd) > 90) { spun = true; break; }
            if (t > 0.5 && double.IsNaN(tBack) && Math.Abs(bd) < 3) tBack = t;
            if (Math.Abs(bd) > 3) tBack = double.NaN;
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {(grip ? "Match grip" : "Off       ")}: max slide {maxB,5:F1} deg, swing back {maxBack,5:F1} deg, {(spun ? "SPUN" : double.IsNaN(tBack) ? "not settled in 4 s" : $"settled (< 3 deg) from {tBack:F2} s")}");
        if (grip && (spun || double.IsNaN(tBack))) { sgFails++; Console.WriteLine($"  FAIL: {CarConfig.ClassNames[cls]}: Match grip did not catch the slide"); }
    }
    Console.WriteLine(sgFails == 0 ? "steergrip: PASS (Match grip: full thumb = peak grip at 100-200 km/h, slides caught)" : $"steergrip: {sgFails} FAIL");
    System.Environment.Exit(sgFails == 0 ? 0 : 1);
}

// ---- catchable slides: dotnet run -- catch [variant] ----
// TC Off corner exits, the way a player meets them: a steady corner (speed, g), then the pedal goes to a level with the
// steering held; after a reaction time the driver countersteers (thumb / tilt towards the slide, full at 10 deg of
// slide, through Match grip) and either lifts to 40 % or keeps the pedal. Caught = back under 3 deg and staying there;
// SPUN = past 60 deg. The game's car (36 % downforce, auto gearbox). Variants: side0 (no slide side grip, the model
// before Dec 5), side0.3, ... (CarConfig.slideSideGrip), kpk15, izz13, diff08. Pure check, changes nothing.
// ---- hands: dotnet run -- hands ---- (Adi, Dec 6: "with TC off the car is trying to control the spin using steering")
// TC Off, a steady left-hander, then full throttle with the thumb held still (no correction): does the steering move by
// itself? Match grip (as the game) / Match grip without the turn-in yaw damping / the wheels held still (a real wheel).
// ---- grasscool: dotnet run -- grasscool ---- (Adi, Dec 6: "reduce the tyre temperature when it is on grass")
// Premier at 150 km/h with warm tyres: 3 s with two / four wheels on the grass, then back on the track. Front tyre surface
// and carcass temperature, and the grip the temperature gives (dirt not counted), grassCool off -> on.
if (args.Length > 0 && args[0] == "grasscool")
{
    var cmp = CompoundTable.Get(new CarConfig().compound);
    foreach (int onGrass in new[] { 2, 4 })
    {
        var parts = new List<string>();
        foreach (double gc in new[] { 0.0, new CarConfig().grassCool })
        {
            var cfg = new CarConfig { grassCool = gc }; if (Environment.GetEnvironmentVariable("GAME") == "1") cfg.tyreHeatCap *= TyreRules.HeatCapK; var car = new FormulaCar(cfg) { vx = 150 / 3.6, gear = 5 };
            car.tyreTF = car.tyreTR = cmp.opt; car.tyreSF = car.tyreSR = cmp.opt;
            var dg = SurfaceTable.Get(SurfaceType.Grass); var da = SurfaceTable.Get(SurfaceType.Asphalt);
            double K(FormulaCar f) { double g = f.tyreTF + cfg.tyreSurfGrip * (f.tyreSF - f.tyreTF), e = (g - cmp.opt) / cmp.window; return Math.Max(0.75, 1 - cfg.tyreLoss * e * e); }
            var marks = new List<string>();
            for (int i = 0; i < 240 * 16; i++)
            {
                double t = i * H; bool grass = t >= 1 && t < 4;
                for (int w = 0; w < 4; w++) { bool g = grass && (onGrass == 4 || w % 2 == 0); var d = g ? dg : da; car.SetWheelSurface(w, g ? SurfaceType.Grass : SurfaceType.Asphalt, d.mu, d.roll, d.bump); }
                car.vx = 150 / 3.6; car.vy = 0; car.r = 0; car.Step(new CarInput(0, 0.5, 0), H);
                if (i == 240 * 2 - 1 || i == 240 * 3 - 1 || i == 240 * 4 - 1 || i == 240 * 6 - 1 || i == 240 * 14 - 1) marks.Add($"{(i + 1) * H - 4:F0}s {car.tyreSF:F0}/{car.tyreTF:F0} C {Math.Round((K(car) - 1) * 100, 1) + 0.0:+0.0;-0.0;0.0}%");
            }
            parts.Add($"{(gc > 0 ? "on" : "off")}: {string.Join(", ", marks)}");
        }
        Console.WriteLine($"{onGrass} wheels on grass 3 s (front surface/carcass, temperature grip; at leaving the grass, then 2 s and 10 s on the track) {string.Join(" | ", parts)}");
    }
    return;
}

// ---- after: dotnet run -- after ---- (Adi, Dec 6: "after the small slide stops it pushes me straight or the opposite way")
// A steady left-hander, thumb held still all the way: a small slide (power with TC Off, a lock-up with ABS Off, a lift)
// for 0.3 s, then back to the steady pedals. Yaw rate against the steady one before (100 % = turning as before; below 0 =
// turning the other way) from the slide's end: lowest, and the heading lost against the steady turn after 2 s.
// steer: Match grip (the game) / the wheel held still (the same wheel angle, no mapping).
if (args.Length > 0 && args[0] == "wetline")
{
    // Weather.WetLine (game side): in the wet the racing line grips 6 % less than a car width off it. The ideal lap
    // (RacingLine) at the full wet's grip (0.77 of a dry slick) on the line, with and without the slick line, and dry.
    foreach (var def in FormulaSim.Circuits.All)
    {
        var t = def.Build(); var parts = new List<string>();
        foreach (var (lab, f) in new[] { ("dry", 1.0), ("wet before", 0.77), ("wet on the line now", 0.77 * 0.94) })
        {
            var cc = new CarConfig(); cc.clA *= 0.36; cc.clAX *= 0.36; cc.mu *= f;
            parts.Add($"{lab} {RacingLine.Compute(t, cc).lapTime:F2} s");
        }
        Console.WriteLine($"  {def.id,-12} {string.Join(" | ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "flatspot")
{
    // flat spots (FormulaCar.flatF / flatR): full pedal from 200 km/h, ABS on (none) and ABS off (the wheels lock)
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (bool abs in new[] { true, false })
    foreach (double secs in new[] { 0.5, 1.0, 3.0 })
    {
        var c = CarConfig.ForClass(cls); c.abs = abs; c.clA *= 0.36; c.clAX *= 0.36;
        var car = new FormulaCar(c) { vx = 200 / 3.6 };
        for (int i = 0; i < 240; i++) car.Step(new CarInput(0, 0.5, 0), H);
        double g0 = car.gripF;
        for (int i = 0; i < (int)(secs * 240) && car.vx > 3; i++) car.Step(new CarInput(0, 0, 1), H);
        double fl = car.flatF, fr = car.flatR;
        for (int i = 0; i < 240 * 4; i++) { car.Step(new CarInput(0, car.vx < 150 / 3.6 ? 1 : 0.3, 0), H); }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-13} ABS {(abs ? "on " : "off")} full brake {secs:F1} s from 200 km/h: flat spot front {fl * 100:F0} % rear {fr * 100:F0} %, shake at {car.vx * 3.6:F0} km/h {car.vib * 100:F0} %, front grip {g0:F3} -> {car.gripF:F3}");
    }
    return;
}

if (args.Length > 0 && args[0] == "grain")
{
    // graining and blistering (FormulaCar.grainF/R, blistF/R). 3 AI laps of Parkside per compound: off the blankets (70 C),
    // and without blankets (40 C). Then a TC Off slide held on the throttle: the rears overheat and blister.
    var def = FormulaSim.Circuits.All[0]; var t = def.Build(); int N = t.N;
    foreach (Compound cp in new[] { Compound.Soft, Compound.Medium, Compound.Hard })
    foreach (double start in new[] { 70.0, 40.0 })
    {
        var cc = CarConfig.ForClass(int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0")); cc.clA *= 0.36; cc.clAX *= 0.36; cc.compound = cp; cc.tyreStart = start; cc.mu *= double.Parse(Environment.GetEnvironmentVariable("WETF") ?? "1");
        var line = RacingLine.Compute(t, cc);
        var d = new AiDriver(t, line, cc, new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.ForGame(FormulaSim.Circuits.At(0), int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0"), 36));
        d.Place(N - 30, line.off[N - 30]); double tt = 0, gF = 0, gR = 0; int st = 0, lap = 0; var laps = new List<string>();
        while (d.lap < 4 && tt < 900)
        {
            if (st % 4 == 0) { d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); }
            d.car.Step(d.LastInput, H); st++; tt += H; gF = Math.Max(gF, d.car.grainF); gR = Math.Max(gR, d.car.grainR);
            if (d.lap != lap) { lap = d.lap; if (lap > 1) laps.Add($"{d.lastLap:F2} (grain {d.car.grainF * 100:F0}/{d.car.grainR * 100:F0} %)"); }
        }
        Console.WriteLine($"  {cp,-6} start {start:F0} C: worst graining front {gF * 100:F0} % rear {gR * 100:F0} %, blisters {d.car.blistF * 100:F0}/{d.car.blistR * 100:F0} %, laps {string.Join(", ", laps)}, tyres {d.car.tyreTF:F0}/{d.car.tyreTR:F0} C");
    }
    foreach (double secs in new[] { 5.0, 15.0, 30.0 })
    {
        var c = CarConfig.ForClass(int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0")); c.clA *= 0.36; c.clAX *= 0.36; c.tc = 0;
        var car = new FormulaCar(c) { vx = 80 / 3.6 };
        for (int i = 0; i < (int)(secs * 240); i++) car.Step(new CarInput(0.6, 1, 0), H);
        Console.WriteLine($"  TC Off, full throttle and lock held {secs:F0} s: rear carcass {car.tyreTR:F0} C, blisters rear {car.blistR * 100:F0} %, rear grip {car.gripR:F3}");
    }
    return;
}

if (args.Length > 0 && args[0] == "aqua")
{
    // Weather.Aqua (game side; the same numbers here): aquaplaning in the wet. Rivals on full wets, 3 laps with and
    // without it (lap, widest off the line); then a stop from 300 km/h on each tyre, with and without.
    double[] from = { 130 / 3.6, 200 / 3.6, 290 / 3.6 }; double[] wetF = { 0.62, 0.72, 0.77 };
    double Aq(int kind, double v) { double d = v - from[kind]; return d <= 0 ? 0 : d >= 120 / 3.6 ? 0.35 : 0.35 * d / (120 / 3.6); }
    foreach (var def in FormulaSim.Circuits.All)
    {
        var t = def.Build(); int ci = Array.IndexOf(FormulaSim.Circuits.All, def); int N = t.N; var parts = new List<string>();
        var cc = CarConfig.ForClass(int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0")); cc.clA *= 0.36; cc.clAX *= 0.36;
        var line = RacingLine.Compute(t, cc);
        foreach (bool on in new[] { false, true })
        {
            var c = CarConfig.ForClass(int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0")); c.clA *= 0.36; c.clAX *= 0.36; c.compound = Compound.Soft;
            var tune = AiTuning.ForGame(FormulaSim.Circuits.At(ci), int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0"), 36); tune.grip *= 0.77 * 0.94;
            var d = new AiDriver(t, line, c, new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, tune);
            d.Place(N - 30, line.off[N - 30]); double tt = 0, off = 0, vmax = 0; int st = 0;
            while (d.lap < 3 && tt < 900)
            {
                if (st % 4 == 0)
                {
                    d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1);
                    double aq = on ? Aq(2, Math.Abs(d.car.vx)) : 0;
                    for (int w = 0; w < 4; w++) d.car.wMu[w] *= 0.77 * 0.94 * (1 - (w < 2 ? aq : aq * 0.6));
                }
                d.car.Step(d.LastInput, H); st++; tt += H; vmax = Math.Max(vmax, d.car.vx);
                if (d.lap >= 1) off = Math.Max(off, Math.Abs(d.lateral - line.off[d.idx]));
            }
            parts.Add($"{(on ? "with" : "without")}: lap {d.lastLap:F2} s, off the line {off:F2} m, top {vmax * 3.6:F0} km/h");
        }
        Console.WriteLine($"  {def.id,-12} {string.Join(" | ", parts)}");
    }
    for (int kind = 0; kind < 3; kind++)
    {
        var parts = new List<string>();
        foreach (bool on in new[] { false, true })
        {
            var c = CarConfig.ForClass(int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0")); c.clA *= 0.36; c.clAX *= 0.36;
            var car = new FormulaCar(c) { vx = 300 / 3.6 }; double x0 = car.x; var sd = SurfaceTable.Get(SurfaceType.Asphalt);
            while (car.vx > 1)
            {
                double aq = on ? Aq(kind, car.vx) : 0;
                for (int w = 0; w < 4; w++) car.SetWheelSurface(w, SurfaceType.Asphalt, sd.mu * wetF[kind] * (1 - (w < 2 ? aq : aq * 0.6)), sd.roll, sd.bump);
                car.Step(new CarInput(0, 0, 1), H);
            }
            parts.Add($"{(on ? "with" : "without")} {car.x - x0:F0} m");
        }
        Console.WriteLine($"  stop from 300 km/h in the wet, {(kind == 0 ? "slick" : kind == 1 ? "intermediate" : "full wet")}: {string.Join(", ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "bias")
{
    // brake bias with ABS off (Adi, Dec 10): which axle locks, and how the car turns while braking into a corner.
    // 200 km/h, the wheel turned in and held (steering as the wheel: no mapping), brake pedal 60 % and 100 % for 1.5 s.
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (double pedal in new[] { 0.6, 1.0 })
    foreach (double bias in new[] { 0.50, 0.54, 0.58, 0.62, 0.66, 0.70 })
    {
        var c = CarConfig.ForClass(cls); c.abs = false; c.tc = TcMode.Off; c.clA *= 0.36; c.clAX *= 0.36; c.brakeBias = bias; c.speedSens = 0;
        var car = new FormulaCar(c) { vx = 200 / 3.6 };
        for (int i = 0; i < 240; i++) { car.vx = 200 / 3.6; car.Step(new CarInput(0.04, 0.4, 0), H); }
        double h0 = car.heading, maxB = 0; int lf = 0, lr = 0, n = 0;
        for (int i = 0; i < 360 && car.vx > 5; i++)
        {
            car.Step(new CarInput(0.04, 0, pedal), H); n++;
            if (car.lockF) lf++; if (car.lockR) lr++;
            double b = Math.Abs(Math.Atan2(car.vy, Math.Max(0.1, car.vx))) * 180 / Math.PI; if (b > maxB) maxB = b;
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-13} pedal {pedal * 100,3:F0} % bias {bias * 100:F0} % front: locked front {lf * 100.0 / n,3:F0} % rear {lr * 100.0 / n,3:F0} % of the time, turned {(car.heading - h0) * 180 / Math.PI,6:F1} deg, slide {maxB,5:F1} deg, speed {car.vx * 3.6:F0} km/h{(maxB > 15 ? "  SPUN" : "")}");
    }
    return;
}

if (args.Length > 0 && args[0] == "lockturn")
{
    // Adi, Dec 10: turning left, braking, a lock-up: which way does the car head? A steady left-hander at 160 km/h with
    // the wheel held, then the full brake pedal for 2 s (wheel still held): ABS on / ABS off / no brake (the corner's
    // line). Writes /tmp/lock_<case>.csv (t, x, y, heading, tail, wheel angle, km/h, front locked, rear locked).
    int cls = int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0"); double st = double.Parse(Environment.GetEnvironmentVariable("ST") ?? "-0.06", CultureInfo.InvariantCulture);
    foreach (string kind in new[] { "abs", "lock", "none" })
    {
        var c = CarConfig.ForClass(cls); c.abs = kind == "abs"; c.clA *= 0.36; c.clAX *= 0.36; c.speedSens = 0; if (Environment.GetEnvironmentVariable("LOCKDIR") == "0") c.lockDir = false;
        var car = new FormulaCar(c) { vx = 160 / 3.6 };
        for (int i = 0; i < 240 * 3; i++) { car.vx = 160 / 3.6; car.Step(new CarInput(st, 0.4, 0), H); }
        double x0 = car.x, y0 = car.y, h0 = car.heading, r0 = car.r, ay0 = car.vx * car.r / 9.81; var rows = new List<string>(); int lf = 0, lr = 0;
        double ch = Math.Cos(-h0), sh = Math.Sin(-h0);
        for (int i = 0; i < 240 * 2 + 120 && car.vx > 3; i++)
        {
            bool braking = i >= 120 && kind != "none";
            if (!braking) car.vx = 160 / 3.6;
            car.Step(braking ? new CarInput(st, 0, 1) : new CarInput(st, 0.4, 0), H);
            if (car.lockF) lf++; if (car.lockR) lr++;
            double dx = car.x - x0, dy = car.y - y0;
            if (kind == "lock" && Environment.GetEnvironmentVariable("TR") == "1" && i >= 96 && i % 24 == 0) Console.WriteLine($"    t{(i - 120) * H,5:F2} v{car.vx * 3.6,4:F0} r{car.r / r0 * 100,5:F0}% slip{Math.Atan2(car.vy, Math.Max(0.1, car.vx)) * 180 / Math.PI,6:F1} FyF{car.FyFNow / 1000,6:F1} FyR{car.FyRNow / 1000,6:F1} FxF{car.FxFNow / 1000,6:F1} FxR{car.FxRNow / 1000,6:F1} DF{car.DFNow / 1000,5:F1} Mzdiff{car.MzDiff / 1000,5:F1} lock{(car.lockF ? "F" : "-")}{(car.lockR ? "R" : "-")}");
            if (i % 8 == 0) rows.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1:F2},{2:F3},{3:F3},{4:F4},{5:F1},{6:F4},{7:F0},{8},{9}", i, i * H, dx * ch - dy * sh, dx * sh + dy * ch, car.heading - h0, Math.Atan2(car.vy, Math.Max(0.1, car.vx)) * 180 / Math.PI, car.delta, car.vx * 3.6, car.lockF ? 1 : 0, car.lockR ? 1 : 0));
        }
        File.WriteAllLines($"/tmp/lock_{kind}.csv", rows);
        Console.WriteLine($"  {CarConfig.ClassNames[cls]} {kind,-4}: corner {ay0:F2} g before; after: turned {(car.heading - h0) * 180 / Math.PI:F1} deg, yaw rate {car.r / r0 * 100:F0} % of the corner's, body slip {Math.Atan2(car.vy, Math.Max(0.1, car.vx)) * 180 / Math.PI:F1} deg, locked front {lf} rear {lr} ticks, {car.vx * 3.6:F0} km/h");
    }
    return;
}

if (args.Length > 0 && args[0] == "stops")
{
    // Adi, Dec 10: "the car is not stopping ... even at low speed it is getting tire lock". Full pedal in a straight line
    // (and 60 % pedal), all classes, ABS on / off, downforce 36 % (the game) and 100 %: distance to stop, locked share.
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (double df in new[] { 0.36, 1.0 })
    foreach (bool abs in new[] { true, false })
    {
        var parts = new List<string>();
        foreach (double kmh in new[] { 50.0, 100.0, 200.0, 300.0 })
        foreach (double pedal in new[] { 1.0, 0.6 })
        {
            var c = CarConfig.ForClass(cls); c.abs = abs; c.clA *= df; c.clAX *= df;
            if (Environment.GetEnvironmentVariable("LOCKDIR") == "0") c.lockDir = false;
            var car = new FormulaCar(c) { vx = kmh / 3.6 };
            if (Environment.GetEnvironmentVariable("DMG") is string dm) { double v = double.Parse(dm, CultureInfo.InvariantCulture); car.damage.suspFL = v; car.damage.wingFL = v; c.damage = true; }
            for (int i = 0; i < 240; i++) { car.vx = kmh / 3.6; car.Step(new CarInput(0, 0.3, 0), H); }
            double x0 = car.x, y0 = car.y, h0 = car.heading; int n = 0, lk = 0;
            while (car.vx > 0.3 && n < 240 * 20) { car.Step(new CarInput(0, 0, pedal), H); n++; if (car.lockF || car.lockR) lk++; }
            parts.Add($"{kmh:F0}{(pedal < 1 ? "@60%" : "")} {Math.Sqrt((car.x - x0) * (car.x - x0) + (car.y - y0) * (car.y - y0)):F0}m{(lk > 0 ? $"/L{lk * 100 / Math.Max(1, n)}%" : "")}{(Math.Abs(car.heading - h0) > 0.05 ? $"/turned{(car.heading - h0) * 57.3:F0}" : "")}");
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} DF {df * 100,3:F0}% ABS {(abs ? "on " : "off")}: {string.Join("  ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "threshold")
{
    // ABS off, a driver at the threshold: the pedal eased each tick to just below the lock point (a skilled foot), vs
    // full pedal locked, vs ABS. All classes, 36 % downforce, from 100 / 200 km/h.
    foreach (int cls in new[] { 0, 1, 2 })
    {
        var parts = new List<string>();
        foreach (double kmh in new[] { 100.0, 200.0 })
        foreach (string mode in new[] { "abs", "locked", "threshold" })
        {
            var c = CarConfig.ForClass(cls); c.abs = mode == "abs"; c.clA *= 0.36; c.clAX *= 0.36;
            var car = new FormulaCar(c) { vx = kmh / 3.6 };
            for (int i = 0; i < 240; i++) { car.vx = kmh / 3.6; car.Step(new CarInput(0, 0.3, 0), H); }
            double x0 = car.x, p = 1; int n = 0;
            while (car.vx > 0.3 && n < 240 * 20)
            {
                car.Step(new CarInput(0, 0, mode == "threshold" ? p : 1), H); n++;
                if (mode == "threshold") p = car.lockF || car.lockR ? p * 0.97 : Math.Min(1, p * 1.004);
            }
            parts.Add($"{kmh:F0} {mode} {car.x - x0:F1}m");
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {string.Join("  ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "regrip")
{
    // Adi, Dec 10: "if the rear tire slows down, the grip should come to stop the car from sliding more". A steady
    // left-hander (wheel held), TC Off: full gas for GAS s (the rears spin up and step out), then the pedal fully off.
    // Every 0.1 s: wheel spin (slip ratio), the rear's side force against the steady corner's, body slip, yaw rate.
    double gas = double.Parse(Environment.GetEnvironmentVariable("GAS") ?? "0.8", CultureInfo.InvariantCulture);
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (double kmh in new[] { 90.0, 140.0 })
    {
        var c = CarConfig.ForClass(cls); c.tc = TcMode.Off; c.clA *= 0.36; c.clAX *= 0.36; c.speedSens = 0; if (Environment.GetEnvironmentVariable("FLOOR") is string fl) c.slideFloor = double.Parse(fl, CultureInfo.InvariantCulture);
        var car = new FormulaCar(c) { vx = kmh / 3.6 };
        double st = -(kmh < 100 ? 0.16 : 0.07);
        for (int i = 0; i < 240 * 3; i++) { car.vx = kmh / 3.6; car.Step(new CarInput(st, 0.35, 0), H); }
        double fy0 = Math.Abs(car.FyRNow), r0 = car.r; var rows = new List<string>(); double tGrip = -1, maxSlip = 0, slipAtLift = 0;
        for (int i = 0; i < 240 * 4; i++)
        {
            double t = i * H; car.Step(new CarInput(st, t < gas ? 1 : 0, 0), H);
            double kap = (car.wR * c.wheelRadius - car.vx) / Math.Max(1, Math.Abs(car.vx)), slip = -Math.Atan2(car.vy, Math.Max(0.1, car.vx)) * 180 / Math.PI;
            double fy = Math.Abs(car.FyRNow) / fy0;
            if (t < gas) slipAtLift = slip; maxSlip = Math.Max(maxSlip, Math.Abs(slip));
            if (t >= gas && tGrip < 0 && Math.Abs(kap) < 0.05) tGrip = t - gas;
            if (i % 24 == 0 && t <= gas + 1.5) rows.Add($"t{t - gas,5:F1} spin{kap * 100,4:F0}% sideF{fy * 100,4:F0}% slip{slip,5:F1} yaw{car.r / r0 * 100,5:F0}% FyR{car.FyRNow / 1000,5:F1} FxR{car.FxRNow / 1000,5:F1} FyF{car.FyFNow / 1000,5:F1} gear{car.gear} useR{car.useR:F2}");
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {kmh:F0} km/h: tail out {slipAtLift:F1} deg at the lift, worst {maxSlip:F1} deg; wheels stop spinning {tGrip:F2} s after the lift{(maxSlip > 45 ? "  SPUN" : "")}");
        if (Environment.GetEnvironmentVariable("TR") == "1") foreach (var r in rows) Console.WriteLine("      " + r);
    }
    return;
}

if (args.Length > 0 && args[0] == "slidestop")
{
    // Adi, Dec 10: "why is the car not having that sudden shake after coming to a stop by sudden last second grip".
    // The car sliding sideways (and at 45 deg) at 50 km/h, pedals off, wheel straight: the deceleration, body roll and
    // pitch every 0.05 s over the last second before it stops, and just after.
    int cls = int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0");
    foreach (double ang in new[] { 90.0, 45.0 })
    {
        var c = CarConfig.ForClass(cls); c.tc = TcMode.Off; c.clA *= 0.36; c.clAX *= 0.36; if (Environment.GetEnvironmentVariable("FLOOR") is string fl) c.slideFloor = double.Parse(fl, CultureInfo.InvariantCulture);
        var car = new FormulaCar(c); double v0 = 50 / 3.6;
        for (int i = 0; i < 120; i++) car.Step(new CarInput(0, 0, 0), H);
        car.vx = v0 * Math.Cos(ang * Math.PI / 180); car.vy = v0 * Math.Sin(ang * Math.PI / 180); car.r = 0;
        var log = new List<(double t, double v, double g, double roll, double pitch, double r)>(); double pv = v0;
        for (int i = 0; i < 240 * 6; i++)
        {
            car.Step(new CarInput(0, 0, 0), H);
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
            if (i % 12 == 11) { log.Add((i * H, v, (pv - v) / (12 * H) / 9.81, car.bodyRoll * 180 / Math.PI, Environment.GetEnvironmentVariable("ALL") == "1" ? Math.Atan2(car.vy, car.vx) * 180 / Math.PI : car.pitch * 180 / Math.PI, car.r)); pv = v; }
        }
        int stop = log.FindIndex(l => l.v < 0.05); if (stop < 0) stop = log.Count - 8;
        Console.WriteLine($"  {CarConfig.ClassNames[cls]} sliding at {ang:F0} deg from 50 km/h, stops after {log[stop].t:F2} s:");
        if (Environment.GetEnvironmentVariable("ALL") == "1") { for (int k = 0; k < log.Count; k += 2) Console.WriteLine($"      t{log[k].t,5:F2} v{log[k].v * 3.6,5:F1} decel {log[k].g,5:F2} g roll {log[k].roll,6:F2} yaw {log[k].r,6:F2} slip {log[k].pitch:F0}"); continue; }
        for (int k = Math.Max(0, stop - 12); k < Math.Min(log.Count, stop + 8); k++)
            Console.WriteLine($"      t{log[k].t - log[stop].t,6:F2} v{log[k].v * 3.6,5:F1} km/h  decel {log[k].g,5:F2} g  roll {log[k].roll,6:F2} deg  pitch {log[k].pitch,6:F2} deg  yaw {log[k].r,6:F2}");
    }
    return;
}

if (args.Length > 0 && args[0] == "stoptime")
{
    // Adi, Dec 10: a real F1 car: 322 km/h to 0 in about 4 s, 200 to 0 in 2-2.5 s, 100 to 0 in under 15 m.
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (double df in new[] { 0.36, 1.0 })
    {
        var parts = new List<string>();
        foreach (double kmh in new[] { 322.0, 200.0, 100.0 })
        {
            var c = CarConfig.ForClass(cls); c.abs = true; c.clA *= df; c.clAX *= df;
            var car = new FormulaCar(c) { vx = kmh / 3.6 };
            for (int i = 0; i < 240; i++) { car.vx = kmh / 3.6; car.Step(new CarInput(0, 0.3, 0), H); }
            double x0 = car.x, pk = 0; int n = 0;
            while (car.vx > 0.3 && n < 240 * 20) { car.Step(new CarInput(0, 0, 1), H); n++; pk = Math.Max(pk, -car.ax / 9.81); }
            parts.Add($"{kmh:F0}-0: {n * H:F2} s, {car.x - x0:F0} m, peak {pk:F1} g");
        }
        {
            // the brake maker, Parkside 2022, Turn 1: 334 -> 76 km/h in 139 m and 2.81 s, 4.3 g
            var c = CarConfig.ForClass(cls); c.abs = true; c.clA *= df; c.clAX *= df;
            var car = new FormulaCar(c) { vx = 334 / 3.6 };
            for (int i = 0; i < 240; i++) { car.vx = 334 / 3.6; car.Step(new CarInput(0, 0.3, 0), H); }
            double x0 = car.x, pk = 0; int n = 0;
            while (car.vx > 76 / 3.6) { car.Step(new CarInput(0, 0, 1), H); n++; pk = Math.Max(pk, -car.ax / 9.81); }
            parts.Add($"334-76: {n * H:F2} s, {car.x - x0:F0} m, peak {pk:F1} g");
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} downforce {df * 100,3:F0} %: {string.Join(" | ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "levels")
{
    // Traffic.OtherLevel (Adi, Dec 12: cars on Thunder Hills' bridge crashed into cars under it). Every pair of track points
    // within 7 m on the map: pairs on the same stretch of road must count as the same level, the bridge / underpass
    // pairs as different levels. Also the closest two different parts of each lap come on the map (no bridge needed
    // anywhere else, but it shows the 40 m rule is safe: neighbours along the lap are never split).
    foreach (var def in FormulaSim.Circuits.All)
    {
        var t = def.Build(); var hf = new HeightField(t); int N = t.N, cross = 0, wrong = 0; double minFar = 1e9;
        for (int i = 0; i < N; i++)
        for (int j = i + 1; j < N; j++)
        {
            double dx = t.pts[i].x - t.pts[j].x, dy = t.pts[i].y - t.pts[j].y, d2 = dx * dx + dy * dy;
            int dd = Math.Min(j - i, N - (j - i)); bool far = dd * t.ds > 60;
            if (far && d2 < minFar) minFar = d2;
            if (d2 > 49) continue;
            bool other = Traffic.OtherLevel(t, i, j), deckDiff = hf.HasBridges && hf.OnDeck(i) != hf.OnDeck(j);
            if (other) cross++;
            if (other && !far) wrong++;           // split two points of the same stretch
            if (other && !hf.HasBridges) wrong++; // no bridge: nothing may be split
            if (deckDiff && dd * t.ds > 60 && !other) wrong++; // a bridge pair not split
        }
        Console.WriteLine($"  {def.id,-12} bridge {(hf.HasBridges ? "yes" : "no "),-3} pairs within 7 m on different levels: {cross,5}, wrong: {wrong}, two different parts of the lap come within {Math.Sqrt(minFar):F1} m");
    }
    return;
}

if (args.Length > 0 && args[0] == "weave")
{
    // Adi, Dec 12: does weaving (zig-zag) on the formation lap heat the front tyres? 20 s at 100 km/h from 60 C tyres:
    // straight, a gentle weave, and a hard weave (full understeer), all classes.
    foreach (int cls in new[] { 0, 1, 2 })
    {
        var parts = new List<string>();
        foreach (var (lab, amp) in new[] { ("straight", 0.0), ("gentle weave", 0.25), ("hard weave", 1.0) })
        {
            var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; c.tyreStart = 60;
            var car = new FormulaCar(c) { vx = 100 / 3.6 }; double sMax = 0;
            for (int i = 0; i < 240 * 20; i++)
            {
                double st = amp * Math.Sin(2 * Math.PI * i * H / 2.0);
                car.Step(new CarInput(st, car.vx < 100 / 3.6 ? 0.6 : 0.1, 0), H); sMax = Math.Max(sMax, car.tyreSF);
            }
            parts.Add($"{lab}: front surface up to {sMax:F0} C, inside {car.tyreTF:F0} C, rear inside {car.tyreTR:F0} C");
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {string.Join(" | ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "wetsets")
{
    // Adi, Dec 13: do intermediates and wets grip well in the wet, clearly better than slicks, player and rivals?
    // 3 laps per tyre set and weather with the game's tyre rules (TyreRules.Strong) and the game's wet grip
    // (Weather.TrackFactor on the racing line and Weather.Aqua; the same numbers here, WETTAB= to try others):
    // third lap, the tyres' temperature and what the temperature leaves of the grip, graining.
    string id = Environment.GetEnvironmentVariable("CIRCUIT") ?? "parkside";
    double[,] tab = { { 1.00, 0.78, 0.86, 0.62 }, { 0.88, 0.84, 0.88, 0.72 }, { 0.78, 0.78, 0.79, 0.77 } };
    if (Environment.GetEnvironmentVariable("WETTAB") is string wt) { var q = wt.Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray(); for (int k = 0; k < 12; k++) tab[k / 4, k % 4] = q[k]; }
    double[] from = { 130 / 3.6, 200 / 3.6, 290 / 3.6 };
    double Aq(int kind, double v) { double d = v - from[kind]; return d <= 0 ? 0 : d >= 120 / 3.6 ? 0.35 : 0.35 * d / (120 / 3.6); }
    var def = FormulaSim.Circuits.All.First(d => d.id == id); int ci = Array.IndexOf(FormulaSim.Circuits.All, def); var t = def.Build(); int N = t.N;
    bool strong0 = TyreRules.Strong; TyreRules.Strong = Environment.GetEnvironmentVariable("STRONG") != "0";
    foreach (int cls in (Environment.GetEnvironmentVariable("CLS") ?? "0,1,2").Split(',').Select(int.Parse))
    {
        var cc = CarConfig.ForClass(cls); cc.clA *= 0.36; cc.clAX *= 0.36; var line = RacingLine.Compute(t, cc);
        foreach (int wx in new[] { 0, 1, 2 })
        {
            var parts = new List<string>();
            foreach (int set in new[] { 0, 3, 4 })
            {
                int kind = set == 3 ? 1 : set == 4 ? 2 : 0;
                double f = wx == 0 ? tab[kind, 0] : wx == 1 ? tab[kind, 2] : tab[kind, 3] * 0.94; // on the line (damp: dried; wet: WetLine)
                var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; TyreRules.Apply(c, 2, TyreRules.Strong); TyreRules.Fit(c, set);
                if (kind > 0 && wx == 0) { c.tyreLife *= kind == 1 ? 0.5 : 0.35; c.tyreHeatShare = kind == 1 ? 0.55 : 0.65; } // Weather.DryRunning (the player's car)
                if (kind == 2 && wx == 1) { c.tyreLife *= 0.6; c.tyreHeatShare = 0.5; }
                var tune = AiTuning.ForGame(FormulaSim.Circuits.At(ci), cls, 36); tune.grip *= f;
                var d = new AiDriver(t, line, c, new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, tune);
                d.Place(N - 30, line.off[N - 30]); double tt = 0; int st = 0, resets = 0, lastIdx = d.idx; double gMin = 9, gSum = 0; int gn = 0;
                while (d.lap < 3 && tt < 900)
                {
                    if (st % 4 == 0)
                    {
                        d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1);
                        double aq = wx == 2 ? Aq(kind, Math.Abs(d.car.vx)) : 0;
                        if (wx > 0 || kind > 0) for (int w = 0; w < 4; w++) d.car.wMu[w] *= f * (1 - (w < 2 ? aq : aq * 0.6));
                    }
                    d.car.Step(d.LastInput, H); st++; tt += H;
                    if (d.lap == 2) { double g = Math.Min(d.car.gripF, d.car.gripR); gMin = Math.Min(gMin, g); gSum += g; gn++; }
                }
                parts.Add($"{(kind == 0 ? "slick" : kind == 1 ? "inter" : "wet  ")} {(d.lap >= 3 ? d.lastLap.ToString("F1") : "DNF"),6} s ({d.car.tyreTF:F0}/{d.car.tyreTR:F0} C, grip x{gSum / Math.Max(1, gn):F2}, grain {d.car.grainF * 100:F0} %, blisters {Math.Max(d.car.blistF, d.car.blistR) * 100:F0} %, wear {Math.Max(d.car.wearF, d.car.wearR) * 100:F0} %)");
            }
            Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {(wx == 0 ? "dry " : wx == 1 ? "damp" : "wet "),-4}: {string.Join(" | ", parts)}");
        }
    }
    TyreRules.Strong = strong0;
    return;
}

if (args.Length > 0 && args[0] == "tyreheat")
{
    // Adi, Dec 14: "my tyres stay at 60 to 70 for the whole race". A rival's 4 laps per class, slick and circuit with
    // the game's tyre rules: the carcass temperature front / rear at the end, its hottest surface, and what the
    // temperature leaves of the grip on the last lap (1 = in the window). HEATK=<class 0>,<1>,<2> scales the heat.
    bool strong0 = TyreRules.Strong; TyreRules.Strong = true;
    double[] hk = (Environment.GetEnvironmentVariable("HEATK") ?? "x").Split(',').Select(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN).ToArray();
    string[] ids = (Environment.GetEnvironmentVariable("CIRCUITS") ?? "parkside,thunderhills,goldvalley,marina").Split(',');
    foreach (int cls in (Environment.GetEnvironmentVariable("CLS") ?? "0,1,2").Split(',').Select(int.Parse))
    foreach (int set in new[] { 0, 1, 2 })
    {
        var parts = new List<string>();
        foreach (string id in ids)
        {
            var def = FormulaSim.Circuits.All.First(d => d.id == id); int ci = Array.IndexOf(FormulaSim.Circuits.All, def); var t = def.Build(); int N = t.N;
            var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; var line = RacingLine.Compute(t, c);
            TyreRules.Apply(c, 2, true); TyreRules.Fit(c, set);
            if (hk.Length == 3 && !double.IsNaN(hk[cls])) c.tyreHeatShare = TyreRules.HeatShare[set] * hk[cls];
            var d = new AiDriver(t, line, c, new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.ForGame(FormulaSim.Circuits.At(ci), cls, 36));
            d.Place(N - 30, line.off[N - 30]); double tt = 0, gSum = 0, sMax = 0; int st = 0, gn = 0;
            while (d.lap < 4 && tt < 1200)
            {
                if (st % 4 == 0) { d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); }
                d.car.Step(d.LastInput, H); st++; tt += H;
                if (d.lap == 3) { gSum += Math.Min(d.car.gripF, d.car.gripR) / CompoundTable.Get(c.compound).grip; gn++; sMax = Math.Max(sMax, Math.Max(d.car.tyreSF, d.car.tyreSR)); }
            }
            parts.Add($"{id} {d.car.tyreTF:F0}/{d.car.tyreTR:F0} C (surface to {sMax:F0}) grip x{gSum / Math.Max(1, gn):F2} lap {d.lastLap:F1}");
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {CompoundTable.Defs[set].name,-6} (best at {CompoundTable.Defs[set].opt:F0} C): {string.Join(" | ", parts)}");
    }
    TyreRules.Strong = strong0;
    return;
}

if (args.Length > 0 && args[0] == "stints")
{
    // Adi, Dec 14: "in a 15 lap race we should be doing 3 pit stops ... each tyre its own advantages". A rival's stint
    // per class and set from the blankets with the game's tyre rules at 36 % downforce: lap time / worse-axle wear % /
    // carcass C front-rear per lap, until the tyre is gone. LAPS=15, CIRCUITS, CLS, WET=0|1|2 (sets I and W too),
    // MULT=<x> (else Auto), LIFEK=a,b,c,d,e and HS=a,b,c,d,e override TyreRules.LifeK / HeatShare.
    var inv = CultureInfo.InvariantCulture; bool strong0 = TyreRules.Strong; TyreRules.Strong = true;
    if (Environment.GetEnvironmentVariable("LIFEK") is string lk) { var v = lk.Split(','); for (int k = 0; k < v.Length; k++) TyreRules.LifeK[k] = double.Parse(v[k], inv); }
    if (Environment.GetEnvironmentVariable("HS") is string hs) { var v = hs.Split(','); for (int k = 0; k < v.Length; k++) TyreRules.HeatShare[k] = double.Parse(v[k], inv); }
    if (Environment.GetEnvironmentVariable("HC") is string hcs) TyreRules.HeatCapK = double.Parse(hcs, inv);
    int laps = int.Parse(Environment.GetEnvironmentVariable("LAPS") ?? "15"); int wx = int.Parse(Environment.GetEnvironmentVariable("WET") ?? "0");
    string[] ids = (Environment.GetEnvironmentVariable("CIRCUITS") ?? "parkside,thunderhills").Split(',');
    foreach (string id in ids)
    {
        var def = FormulaSim.Circuits.All.First(d => d.id == id); int ci = Array.IndexOf(FormulaSim.Circuits.All, def); var t = def.Build(); int N = t.N;
        foreach (int cls in (Environment.GetEnvironmentVariable("CLS") ?? "0,1,2").Split(',').Select(int.Parse))
        {
            double mult = Environment.GetEnvironmentVariable("MULT") is string ms ? double.Parse(ms, inv) : TyreRules.Mult(TyreRules.Auto, laps, id, cls);
            Console.WriteLine($"{id} {CarConfig.ClassNames[cls]} {laps} laps, wear x{mult:F1}{(wx == 0 ? "" : wx == 1 ? ", damp" : ", wet")}: lap s / wear % / front-rear C");
            foreach (int set in wx == 0 ? new[] { 0, 1, 2 } : new[] { 0, 3, 4 })
            {
                var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; var line = RacingLine.Compute(t, c);
                if (Environment.GetEnvironmentVariable("FUEL") == null) c.fuelFlow = 0; TyreRules.Apply(c, mult, true); TyreRules.Fit(c, set);
                var d = new AiDriver(t, line, c, new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.ForGame(FormulaSim.Circuits.At(ci), cls, 36));
                d.tyreSet = set; d.Place(N - 30, line.off[N - 30], line.speed[N - 30] * 0.7); double tt = 0; int st = 0, seen = d.lap, cliff = 0; var sb = new System.Text.StringBuilder(); double sum = 0; int n = 0;
                while (tt < 2400)
                {
                    if (st % 4 == 0)
                    {
                        d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1);
                        if (d.lap != seen)
                        {
                            double w = Math.Max(d.car.wearF, d.car.wearR);
                            if (seen >= 1) { sb.Append($"  {d.lastLap:F1}/{w * 100:F0}/{d.car.tyreTF:F0}-{d.car.tyreTR:F0}/f{d.car.fuelLastLap:F2}kg"); if (cliff == 0) { if (w >= TyreStrategy.CliffWear) cliff = seen; else { sum += d.lastLap; n++; } } }
                            seen = d.lap; if (w > 0.95 || seen > 12) break;
                        }
                    }
                    d.car.Step(d.LastInput, H); st++; tt += H;
                }
                Console.WriteLine($"  {TyreSets.Letter[set]} cliff on lap {cliff}, mean before it {sum / Math.Max(1, n):F2} s:{sb}");
            }
        }
    }
    TyreRules.Strong = strong0;
    return;
}

if (args.Length > 0 && args[0] == "deadtyre")
{
    // Adi, Dec 17: a tyre worn to the cords fails (CarConfig.deadPunctDist). Parkside, damage on, both axles at wear 1:
    // metres to the first puncture over 12 seeds, and which tyre went; with wear 0.97 none in 10 km.
    var def = FormulaSim.Circuits.All.First(d => d.id == "parkside"); int ci = Array.IndexOf(FormulaSim.Circuits.All, def); var t = def.Build(); int N = t.N;
    foreach (double w0 in new[] { 1.0, 0.97 })
    {
        var parts = new List<string>();
        for (int seed = 1; seed <= 12; seed++)
        {
            var c = CarConfig.ForClass(0); c.clA *= 0.36; c.clAX *= 0.36; c.damage = true; c.fuel = false; var line = RacingLine.Compute(t, c);
            var d = new AiDriver(t, line, c, new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.ForGame(FormulaSim.Circuits.At(ci), 0, 36), 1, seed);
            d.Place(N - 30, line.off[N - 30], line.speed[N - 30] * 0.7); double tt = 0, dist = 0; int st = 0;
            while (dist < 10000 && !d.car.damage.Punctured)
            {
                d.car.wearF = d.car.wearR = w0;
                if (st % 4 == 0) { d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); }
                d.car.Step(d.LastInput, H); st++; tt += H; dist += Math.Sqrt(d.car.vx * d.car.vx + d.car.vy * d.car.vy) * H;
            }
            int wp = -1; for (int w = 0; w < 4; w++) if (d.car.damage.Punct(w) > 0) wp = w;
            parts.Add(wp < 0 ? "none" : $"{dist:F0} m {(new[] { "FL", "FR", "RL", "RR" })[wp]}");
        }
        Console.WriteLine($"  wear {w0 * 100:F0} %: {string.Join(", ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "thumbg")
{
    // Adi, Dec 19 ("in the easy mode the car is not turning"): lateral g and time to 90 % for a part thumb held at a steady
    // speed: easy driving (grip mapping; EXP=2: PlayerSteer.EasyCurve, the game's) vs the raw lock (speedSens 0 / 0.25).
    // Grip alone: a quarter thumb 0.32 g at 60 km/h against 0.83 g raw; with EasyCurve 0.69 g.
    double EXP = double.Parse(Environment.GetEnvironmentVariable("EXP") ?? "2", CultureInfo.InvariantCulture);
    foreach (int cls in new[] { 0, 2 })
    foreach (double kmh in new[] { 60.0, 120.0, 200.0 })
    {
        string row = "";
        foreach (int mode in new[] { 0, 1, 2 }) // 0 grip, 1 raw speedSens 0, 2 raw speedSens 0.25
        {
            row += mode == 0 ? " grip" : mode == 1 ? " | raw" : " | raw .25";
            foreach (double th in new[] { 0.25, 0.5, 0.75, 1.0 })
            {
                var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; c.tc = TcMode.High; c.fuel = false;
                c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = mode == 2 ? 0.25 : 0;
                var car = new FormulaCar(c) { vx = kmh / 3.6 }; car.standingStart = false;
                car.gear = 1; while (car.gear < c.gearTopSpeeds.Length && kmh > c.gearTopSpeeds[car.gear - 1] * 0.85) car.gear++;
                var hands = new PlayerSteer.Hands(); double t = 0, gSum = 0, n = 0, t90 = double.NaN; var gs = new List<double>();
                for (; t < 3.0; t += H)
                {
                    double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                    double thumb = Math.Min(1, t / 0.2) * th; double tm = EXP == 1 ? thumb : EXP == 2 ? PlayerSteer.EasyCurve(thumb) : Math.Sign(thumb) * (1 - Math.Pow(1 - Math.Abs(thumb), EXP));
                    double s = mode == 0 ? PlayerSteer.Grip(car, tm, hands, H) : thumb;
                    double thr = Math.Clamp(0.3 + (kmh / 3.6 - car.vx) * 0.5, 0, 1), brk = car.vx > kmh / 3.6 + 1 ? 0.3 : 0;
                    car.Step(new CarInput(s, thr, brk), H);
                    double g = Math.Abs(car.r * v) / 9.81; gs.Add(g);
                    if (t > 2) { gSum += g; n++; }
                }
                double gss = gSum / n; for (int k = 0; k < gs.Count; k++) if (gs[k] >= 0.9 * gss) { t90 = k * H; break; }
                row += $" {th:F2}:{gss:F2}g/{t90:F2}s";
            }
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {kmh,3:F0}:{row}");
    }
    return;
}

if (args.Length > 0 && args[0] == "arrowlet")
{
    // Adi, Dec 22: "when I turn right and leave the right arrow for just a second, it is making the car move to the
    // opposite side". The game's arrow path, copied (GameManagerArrows.ArrowSteer, AssistSteer, SteerFilter, EasyCurve,
    // Grip): on a wide flat plane the right arrow is held 1.5 s, then let go for 1 s, the gas holding the speed (GAS=1:
    // flat out). After the release: the assist's largest opposite input, the largest wheel angle and yaw rate to the
    // LEFT (yaw as a share of the turn's own), and how far the nose swings back left. EASY=0: TC High but not easy driving
    // (raw lock, uneased assist); AST=0: no steering assist; NEW=0: before the fix (yaw left up to
    // 204 % of the turn's own at 150-250 km/h; now 0-1 %); KICK=0.3..1: a real slide at the release, still caught.
    // FPS: 30 / 60 / 120; BRK=0.4: on the brakes from just before the release. DBG=class:kmh traces one case.
    bool easy = Environment.GetEnvironmentVariable("EASY") != "0", ast = Environment.GetEnvironmentVariable("AST") != "0", crv = Environment.GetEnvironmentVariable("ECURVE") != "0", flat = Environment.GetEnvironmentVariable("GAS") == "1";
    string dbg = Environment.GetEnvironmentVariable("DBG") ?? ""; int fps = int.Parse(Environment.GetEnvironmentVariable("FPS") ?? "60"); double brakeIn = double.Parse(Environment.GetEnvironmentVariable("BRK") ?? "0", CultureInfo.InvariantCulture); bool fix = Environment.GetEnvironmentVariable("NEW") != "0";
    double kick = double.Parse(Environment.GetEnvironmentVariable("KICK") ?? "0", CultureInfo.InvariantCulture); // rad/s of yaw into the turn at the release: a real slide to catch
    if (Environment.GetEnvironmentVariable("CSFROM") is string csf) PlayerSteer.CsFrom = double.Parse(csf, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("YAW0") is string yw0) PlayerSteer.YawFrom = double.Parse(yw0, CultureInfo.InvariantCulture); if (Environment.GetEnvironmentVariable("YAWK") is string ywk) PlayerSteer.YawGain = double.Parse(ywk, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("COST") == "1")
    {
        // AssistSteer in easy driving, old and new, ns a call (best of 9), on a straight and gentle bends (0-0.9 m/s sideways); once a frame
        double e = 0;
        double Tail(double vx, double vy, double beta) => Math.Sign(beta) * Math.Max(0, Math.Abs(beta) - 0.04);
        double OldA(double vx, double vy)
        {
            double v = Math.Sqrt(vx * vx + vy * vy), tg = 0;
            if (v >= 8) { double b = Math.Atan2(vy, Math.Max(Math.Abs(vx), 1)), k = 0.7 * Math.Clamp((v - 8) / 10, 0, 1); tg = Math.Clamp(Tail(vx, vy, b) / 0.10, -1, 1) * k; }
            e += (tg - e) * 0.117; return Math.Clamp(0.3 - e, -1, 1);
        }
        double NewA(double vx, double vy)
        {
            double v = Math.Sqrt(vx * vx + vy * vy), tg = 0, b = 0, k = 0, fx = Math.Max(Math.Abs(vx), 1);
            if (v >= 8 && Math.Abs(vy) > 0.04 * fx) { b = Math.Atan2(vy, fx); k = 0.7 * Math.Clamp((v - 8) / 10, 0, 1); tg = Math.Clamp(Tail(vx, vy, b) / 0.10, -1, 1) * k; }
            e += (tg - e) * 0.117; return PlayerSteer.EasyCounter(0.3, e, b, vy * 0.1, k);
        }
        double bo = 1e9, bn = 1e9, sink = 0; const int M = 4000000;
        for (int rep = 0; rep < 9; rep++)
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < M; i++) sink += OldA(28 + (i & 63), (i & 15) * 0.06); bo = Math.Min(bo, w.Elapsed.TotalMilliseconds * 1e6 / M);
            w.Restart(); for (int i = 0; i < M; i++) sink += NewA(28 + (i & 63), (i & 15) * 0.06); bn = Math.Min(bn, w.Elapsed.TotalMilliseconds * 1e6 / M);
        }
        long b0 = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 1000; i++) sink += PlayerSteer.EasyCounter(0.1, 0.2, 0.1, 0.1, 0.7); long b1 = GC.GetAllocatedBytesForCurrentThread();
        Console.WriteLine($"  AssistSteer: old {bo:F2} ns, new {bn:F2} ns once a frame ({(bn - bo) / 8.33e6 * 100:F7} % of an 8.33 ms frame), {b1 - b0} bytes ({sink:F0})"); return;
    }
    double hold = double.Parse(Environment.GetEnvironmentVariable("HOLD") ?? "1.5", CultureInfo.InvariantCulture); // s the arrow is held (HOLD=0.2: a tap)
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (double kmh in new[] { 60.0, 100, 150, 200, 250 })
    {
        var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; c.tc = TcMode.High; c.abs = true; c.fuel = false; c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;
        var car = new FormulaCar(c) { vx = kmh / 3.6, gear = kmh < 90 ? 2 : kmh < 130 ? 3 : kmh < 180 ? 4 : kmh < 220 ? 5 : 6 };
        var hands = new PlayerSteer.Hands(); var filt = new SteerFilter(); filt.Reset(0);
        double arrow = 0, cs = 0, rTurn = 0, rOpp = 0, inOpp = 0, wOpp = 0, hRel = 0, hMin = 0, hMax = 0, bRel = 0, bMax = 0, gMin = 1, gEase = 1, gRel = 1, gLow = 0, aRel = 0, aBack = 0;
        for (int f = 0; f < fps * 3; f++)
        {
            double t = f / (double)fps, dt = 1.0 / fps, v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy); bool held = t < hold;
            double tgt = held ? 1 / (1 + 0.25 * (v / 30) * (v / 30)) : 0;
            arrow = PlayerSteer.ArrowRamp((float)arrow, (float)tgt, 3, (float)dt); if (!held && arrow > 0.1 * aRel) aBack = t - hold; if (held) aRel = arrow;
            double beta = Math.Atan2(car.vy, Math.Max(Math.Abs(car.vx), 1)), over = Math.Sign(beta) * Math.Max(0, Math.Abs(beta) - 0.04);
            double target = ast && v >= 8 ? Math.Clamp(over / 0.10, -1, 1) * 0.7 * Math.Clamp((v - 8) / 10, 0, 1) : 0;
            if (easy) cs += (target - cs) * Math.Min(1, dt * 7); else cs = target;
            double steer = easy && fix ? PlayerSteer.EasyCounter(arrow, cs, beta, car.r, 0.7 * Math.Clamp((v - 8) / 10, 0, 1)) : Math.Clamp(arrow - cs, -1, 1);
            if (f == (int)Math.Round(fps * hold) && kick != 0) car.r -= kick;
            filt.BeginFrame(steer, 240 / fps, H);
            for (int k = 0; k < 240 / fps; k++)
            {
                double s = filt.Step(H);
                if (easy) s = PlayerSteer.Grip(car, crv ? PlayerSteer.EasyCurve(s) : s, hands, H);
                double g = flat ? 1 : Math.Clamp(0.3 + (kmh / 3.6 - car.vx) * 0.5, 0, 1), bk = brakeIn; if (bk > 0) g = 0;
                if (easy) { gEase = PlayerThrottle.EaseGas((float)gEase, PlayerThrottle.Easy((float)g, car.alphaR, car.alphaF, !held), (float)H); g = gEase; }
                if (held) gMin = Math.Min(gMin, g); else { gRel = Math.Min(gRel, g); if (g < 0.9) gLow += H; }
                car.Step(new CarInput(s, g, t > 1.2 ? bk : 0), H);
                if (held) { rTurn = Math.Min(rTurn, car.r); hRel = car.heading; hMin = hRel; bRel = car.vy / Math.Max(1, car.vx); }
                else
                {
                    rOpp = Math.Max(rOpp, car.r); inOpp = Math.Min(inOpp, steer); wOpp = Math.Max(wOpp, car.delta);
                    if (car.heading < hMin) { hMin = car.heading; hMax = hMin; } hMax = Math.Max(hMax, car.heading);
                }
                bMax = Math.Max(bMax, Math.Abs(car.vy / Math.Max(1, car.vx)));
            }
            if (dbg == $"{cls}:{kmh:F0}" && f % 3 == 0 && t > 1.2) Console.WriteLine($"    t {t:F2} arrow {arrow:F2} cs {cs:F2} steer {steer:F2} wheel {car.delta * 57.3:F1} r {car.r * 57.3:F1} beta {beta * 57.3:F1} v {v * 3.6:F0} slipF {car.alphaF * 57.3:F1} slipR {car.alphaR * 57.3:F1} gas {gEase:F2}");
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {kmh,3:F0} km/h: slide at release {bRel * 57.3,5:F1} deg (max {bMax * 57.3:F0}, end {Math.Atan2(car.vy, Math.Max(1, car.vx)) * 57.3:F0}), assist opposite {-inOpp * 100,3:F0} %, wheels left {wOpp * 57.3,4:F1} deg, yaw left {rOpp * 57.3,5:F1} deg/s = {rOpp / Math.Max(1e-6, -rTurn) * 100,3:F0} % of the turn's, nose back left {(hMax - hMin) * 57.3,5:F1} deg{(flat ? $", lowest gas in the turn {gMin * 100:F0} %, after letting go {gRel * 100:F0} % (under 90 % for {gLow:F2} s), arrow 90 % back in {aBack:F2} s" : "")}");
    }
    return;
}

if (args.Length > 0 && args[0] == "easydrive")
{
    // Adi, Dec 18: a new player (all assists High: TC, Steering assist, Braking assist; Steering at speed Off) who holds
    // the throttle all the time and never brakes. The game's input path, copied: braking assist High (GameManagerSettings
    // .AssistBrake: the line's speed 0.3 s ahead x 1.02, full at 4 m/s over; gas 0 while it brakes), the pedal ramps,
    // TC High, the thumb through PlayerSteer.Grip (AssistGrip). The "player" steers by eye at the racing line (pure
    // pursuit 5 m + 0.3 s ahead, 0.1 s hands; LOOKV, HANDS) and never brakes; the steering assist's eased countersteer and
    // easy driving's gas (PlayerThrottle.Easy) and 10 % braking margin (BK) as in the game. 3 laps: wheels off the road (s),
    // spins, lap times. OLD=1: as before Dec 18 (margin 1.02, no easy gas: 19 of 27 races spun); GRIP=0: the raw lock,
    // BRAKE=0: no braking assist, AST=0: no steering assist; EDSPIN=1 / EDDBG=1 EDT0=t: where it goes off / a trace.
    // Dec 19 (Adi: "smooth gas"): the gas eased (PlayerThrottle.EaseGas, EasyLimit); "gas swings" = turns of 0.15 or more
    // per minute (before 413-767/min, after 21-46/min); SMOOTH=0 / LIM=0: without them. The brake eased too
    // (PlayerThrottle.EaseBrake): brake swings 28-88/min -> 19-48/min; BUP / BDN: other rates.
    double LOOKV = double.Parse(Environment.GetEnvironmentVariable("LOOKV") ?? "0.3", CultureInfo.InvariantCulture), HANDS = double.Parse(Environment.GetEnvironmentVariable("HANDS") ?? "0.1", CultureInfo.InvariantCulture);
    double SLIDE = double.Parse(Environment.GetEnvironmentVariable("SLIDE") ?? "0", CultureInfo.InvariantCulture), CAP = double.Parse(Environment.GetEnvironmentVariable("CAP") ?? "0", CultureInfo.InvariantCulture);
    bool ARROWS = Environment.GetEnvironmentVariable("ARROWS") == "1"; double ANT = double.Parse(Environment.GetEnvironmentVariable("ANT") ?? "0.05", CultureInfo.InvariantCulture), REACT = double.Parse(Environment.GetEnvironmentVariable("REACT") ?? "0.1", CultureInfo.InvariantCulture); // ARROWS=1: the player steers with the arrow buttons (a choice every REACT s, ANT s ahead); HANDS=0.02 LOOKV=0.15-0.2 drives them cleanly
    double EDT0 = double.Parse(Environment.GetEnvironmentVariable("EDT0") ?? "0", CultureInfo.InvariantCulture), SCURV = double.Parse(Environment.GetEnvironmentVariable("SCURV") ?? "0.006", CultureInfo.InvariantCulture), SBK = double.Parse(Environment.GetEnvironmentVariable("SBK") ?? "9", CultureInfo.InvariantCulture);
    double BK = double.Parse(Environment.GetEnvironmentVariable("BK") ?? (Environment.GetEnvironmentVariable("OLD") == "1" ? "1.02" : "0.90"), CultureInfo.InvariantCulture);
    double BREL = double.Parse(Environment.GetEnvironmentVariable("BREL") ?? "0", CultureInfo.InvariantCulture); bool AST = Environment.GetEnvironmentVariable("AST") != "0"; bool EASYGAS = Environment.GetEnvironmentVariable("OLD") != "1"; double BUP = double.Parse(Environment.GetEnvironmentVariable("BUP") ?? "0", CultureInfo.InvariantCulture), BDN = double.Parse(Environment.GetEnvironmentVariable("BDN") ?? "4", CultureInfo.InvariantCulture); bool ECURVE = Environment.GetEnvironmentVariable("ECURVE") != "0"; bool LIM = Environment.GetEnvironmentVariable("LIM") != "0"; bool SMOOTH = Environment.GetEnvironmentVariable("OLD") != "1" && Environment.GetEnvironmentVariable("SMOOTH") != "0";
    if (Environment.GetEnvironmentVariable("CSFROM") is string csf) PlayerSteer.CsFrom = double.Parse(csf, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("YAW0") is string yw0) PlayerSteer.YawFrom = double.Parse(yw0, CultureInfo.InvariantCulture); if (Environment.GetEnvironmentVariable("YAWK") is string ywk) PlayerSteer.YawGain = double.Parse(ywk, CultureInfo.InvariantCulture); // CSNEW=0: the countersteer as before Dec 22
    bool useGrip = Environment.GetEnvironmentVariable("GRIP") != "0", useBrake = Environment.GetEnvironmentVariable("BRAKE") != "0";
    string[] ids = (Environment.GetEnvironmentVariable("CIRCUITS") ?? "parkside,thunderhills,marina,hungaroring,greenwood").Split(',');
    foreach (int cls in (Environment.GetEnvironmentVariable("CLS") ?? "0,1,2").Split(',').Select(int.Parse))
    foreach (string id in ids)
    {
        var def = FormulaSim.Circuits.All.FirstOrDefault(d => d.id == id); if (def == null) continue;
        var t = def.Build(); int N = t.N;
        var lc = CarConfig.ForClass(cls); lc.clA *= 0.36; lc.clAX *= 0.36; var line = RacingLine.Compute(t, lc);
        var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; c.tc = TcMode.High; c.abs = true; c.fuel = false;
        c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;
        var car = new FormulaCar(c); var hands = new PlayerSteer.Hands();
        int i0 = N - 30; var p0 = t.pts[i0]; car.x = p0.x; car.y = p0.y; car.heading = Math.Atan2(p0.ty, p0.tx); car.vx = 20; car.gear = 2;
        float arrowV = 0; int aHeld = 0; double aWait = 0, aRate = 0, aLast = 0;
        double tt = 0, offT = 0, steerIn = 0, pedalB = 0, pedalG = 0, lapStart = double.NaN, maxBeta = 0; int idx = i0, laps = 0, spins = 0; bool spun = false, wasOff = false;
        double bendT = 0, bendBr = 0, bendLow = 0; var lapT = new List<double>(); double frame = 0, aCs = 0, easyG = 0, gasTV = 0, turnT = 0, cutT = 0, cutSum = 0; int cutN = 0; bool cutOn = false; int gasRev = 0, gasDir = 0, brRev = 0, brDir = 0; double gasExt = 0, brExt = 0, brTV = 0, brPrev = 0;
        // the game's EasyCap (GameManagerSettings; ECAP=0: before Dec 19, 0.90 everywhere) (Dec 19): the margin only where the line is not flat out on a straight, joined by the line's own braking
        // (v^2 falls as the line's does), so the straights are free and the braking into each corner aims at its 0.90 speed
        double[] ecap = null;
        if (Environment.GetEnvironmentVariable("ECAP") != "0" && Environment.GetEnvironmentVariable("OLD") != "1")
        {
            ecap = new double[N];
            for (int i = 0; i < N; i++) ecap[i] = line.speed[i] * (line.phase[i] > 0 && Math.Abs(line.curv[i]) < SCURV ? SBK : BK);
            for (int pass = 0; pass < 2; pass++)
                for (int k = 2 * N - 1; k >= 0; k--)
                {
                    int i = k % N, j = (i + 1) % N;
                    double dv2 = line.speed[i] * line.speed[i] - line.speed[j] * line.speed[j]; // the line's own braking here (> 0)
                    double lim = Math.Sqrt(ecap[j] * ecap[j] + Math.Max(dv2, 0));
                    if (lim < ecap[i]) ecap[i] = lim;
                }
        }
        bool[] drsZ = Environment.GetEnvironmentVariable("EDDRS") == "1" ? new OvertakeRule(t, line).drsZone : null; double zT = 0, zLow = 0, zOpen = 0, zCap = 0; // EDDRS=1: inside the DRS zones, the flap held open (Dec 19)
        CarInput inp = new CarInput(0, 0, 0);
        while (laps < 3 && tt < 900)
        {
            var nr = t.Nearest(car.x, car.y, idx); int prev = idx; idx = nr.idx;
            if (prev > N * 0.8 && idx < N * 0.2) { if (!double.IsNaN(lapStart)) { lapT.Add(tt - lapStart); laps++; } lapStart = tt; }
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
            bool offNow = Math.Abs(nr.lateral) > t.HalfWidth(idx) + 0.9;
            if (offNow) { if (!wasOff && Environment.GetEnvironmentVariable("EDSPIN") == "1") Console.WriteLine($"    off t {tt:F1} idx {idx} v {v * 3.6:F0} line {line.speed[idx] * 3.6:F0} lat {nr.lateral:F1} line {line.off[idx]:F1} beta {Math.Atan2(car.vy, Math.Max(Math.Abs(car.vx), 1)) * 57.3:F0} thr {inp.throttle:F2} brk {inp.brake:F2} in {inp.steer:F2}"); offT += H; }
            wasOff = offNow;
            double beta0 = Math.Abs(Math.Atan2(car.vy, Math.Max(Math.Abs(car.vx), 1))); double beta = beta0; maxBeta = Math.Max(maxBeta, beta);
            if (beta > 0.35 && v > 5) { if (!spun) { spins++; if (Environment.GetEnvironmentVariable("EDSPIN") == "1") Console.WriteLine($"    spin t {tt:F1} idx {idx} v {v * 3.6:F0} line {line.speed[idx] * 3.6:F0} lat {nr.lateral:F1}/{t.HalfWidth(idx):F1} thr {inp.throttle:F2} brk {inp.brake:F2} in {inp.steer:F2} surf {car.wType[2]}"); } spun = true; } else if (beta < 0.1) spun = false;
            frame += H;
            if (frame >= 1.0 / 60) // the game's input, once a frame
            {
                double dt = frame; frame = 0;
                // the player's eye: the racing line 0.6 s ahead
                int ahead = (idx + Math.Max(1, (int)((5 + LOOKV * v) / t.ds))) % N; var pa = t.pts[ahead];
                double tx = pa.x + pa.nx * line.off[ahead], ty = pa.y + pa.ny * line.off[ahead];
                double dx = tx - car.x, dy = ty - car.y, ch = Math.Cos(car.heading), sh = Math.Sin(car.heading);
                double lx = dx * ch + dy * sh, ly = -dx * sh + dy * ch, ld2 = lx * lx + ly * ly;
                double want = Math.Atan(c.wheelbase * 2 * ly / Math.Max(1, ld2)); // + = left
                // the thumb that puts the wheels at that angle (a player learns his car's steering): raw = a share of the
                // full lock; with the grip mapping, the input whose mapped angle it is (bisection, a full thumb at most)
                double full = c.maxLockDeg * Math.PI / 180, thumb;
                if (!useGrip) thumb = Math.Clamp(-want / full, -1, 1);
                else
                {
                    double lo = -1, hi = 1; // input + = right = wheel angle -: decreasing in s
                    var tmp = new PlayerSteer.Hands();
                    for (int it = 0; it < 14; it++)
                    {
                        double mid = 0.5 * (lo + hi);
                        tmp.slow = hands.slow; tmp.heldL = hands.heldL; tmp.heldR = hands.heldR; tmp.heldA = hands.heldA; tmp.hold = hands.hold; tmp.cs = hands.cs; tmp.sPrev = hands.sPrev; tmp.side = hands.side;
                        if (-PlayerSteer.Grip(car, ECURVE ? PlayerSteer.EasyCurve(mid) : mid, tmp, H) * full > want) lo = mid; else hi = mid;
                    }
                    thumb = 0.5 * (lo + hi);
                }
                steerIn += (thumb - steerIn) * Math.Min(1, dt / HANDS);
                if (ARROWS) // the arrow buttons: on or off, decided at most every REACT s; held while more steering is wanted than the ramp has
                {
                    aRate += ((steerIn - aLast) / dt - aRate) * Math.Min(1, dt / 0.05); aLast = steerIn;
                    if ((aWait -= dt) <= 0) { double w = steerIn + ANT * aRate; int press = Math.Abs(w) < 0.08 || Math.Abs(arrowV) > Math.Abs(w) && arrowV * w > 0 ? 0 : Math.Sign(w); if (press != aHeld) { aHeld = press; aWait = REACT; } }
                    arrowV = PlayerSteer.ArrowRamp(arrowV, (float)(aHeld / (1 + 0.25 * (v / 30) * (v / 30))), 3, (float)dt);
                }
                // steering assist High with easy driving (GameManagerSettings.AssistSteer): countersteer, eased
                double stIn = ARROWS ? arrowV : steerIn;
                if (AST && v >= 8)
                {
                    double bb = Math.Atan2(car.vy, Math.Max(Math.Abs(car.vx), 1)), over = Math.Sign(bb) * Math.Max(0, Math.Abs(bb) - 0.04);
                    double tgt = Math.Clamp(over / 0.10, -1, 1) * 0.7 * Math.Clamp((v - 8) / 10, 0, 1);
                    aCs += (tgt - aCs) * Math.Min(1, dt * 7);
                    stIn = Environment.GetEnvironmentVariable("CSNEW") != "0" ? PlayerSteer.EasyCounter(stIn, aCs, bb, car.r, 0.7 * Math.Clamp((v - 8) / 10, 0, 1)) : Math.Clamp(stIn - aCs, -1, 1);
                }
                // braking assist High (AssistBrake)
                float auto = 0; double vt = double.MaxValue;
                if (useBrake && car.vx >= 8)
                {
                    int ah = (int)(car.vx * 0.3 / t.ds);
                    bool sfree = Environment.GetEnvironmentVariable("STRFREE") == "1"; // Dec 19 test: no margin on the straights (DRS)
                    for (int k = 0; k <= ah; k++) { int q = (idx + k) % N; vt = Math.Min(vt, ecap != null ? ecap[q] : line.speed[q] * (sfree && line.phase[q] > 0 && Math.Abs(line.curv[q]) < SCURV ? SBK : BK)); }
                    auto = (float)Math.Clamp((car.vx - vt) / 4.0, 0, 1);
                    if (BREL > 0) { double bb = Math.Abs(Math.Atan2(car.vy, Math.Max(Math.Abs(car.vx), 1))); auto *= (float)Math.Clamp(1 - (bb - 0.04) / BREL, 0, 1); }
                }
                double gasT = auto > (SMOOTH && LIM ? 0.25f : 0.05f) ? 0 : 1, brkT = auto;
                if (SMOOTH && LIM) gasT = Math.Min(gasT, PlayerThrottle.EasyLimit(car.vx, vt));
                if (SLIDE > 0) gasT = PlayerThrottle.Apply((float)gasT, TcMode.High, true, (float)SLIDE, 0, car.alphaR);
                if (CAP > 0 && car.vx > 8) { double vc = line.speed[idx] * CAP; if (car.vx > vc) gasT = Math.Min(gasT, Math.Max(0, 1 - (car.vx - vc) / 2)); }
                pedalG = gasT > pedalG ? Math.Min(gasT, pedalG + 12 * dt) : Math.Max(gasT, pedalG - 10 * dt);
                if (SMOOTH && BUP <= 0) pedalB = PlayerThrottle.EaseBrake((float)pedalB, (float)brkT, (float)dt);
                else if (BUP > 0) pedalB = brkT > pedalB ? Math.Min(brkT, pedalB + BUP * dt) : Math.Max(brkT, pedalB - BDN * dt);
                else pedalB = brkT > pedalB ? Math.Min(brkT, pedalB + 8 * dt) : Math.Max(brkT, pedalB - 12 * dt);
                if (brDir >= 0) { if (pedalB > brExt) brExt = pedalB; else if (pedalB < brExt - 0.15) { brRev++; brDir = -1; brExt = pedalB; } }
                else { if (pedalB < brExt) brExt = pedalB; else if (pedalB > brExt + 0.15) { brRev++; brDir = 1; brExt = pedalB; } }
                brTV += Math.Abs(pedalB - brPrev); brPrev = pedalB;
                double gOut = EASYGAS ? PlayerThrottle.Easy((float)pedalG, car.alphaR, car.alphaF, ARROWS && aHeld == 0) : pedalG;
                if (car.vx > 15 && Math.Abs(car.r * car.vx) > 5) { turnT += dt; cutSum += Math.Max(0, pedalG - gOut) * dt; if (pedalG - gOut > 0.15) { cutT += dt; if (!cutOn) { cutN++; cutOn = true; } } else if (pedalG - gOut < 0.05) cutOn = false; } // in a turn: what the slide easing takes off the gas
                if (SMOOTH) { easyG = PlayerThrottle.EaseGas((float)easyG, (float)gOut, (float)dt); gOut = easyG; }
                if (car.vx > 15 && Math.Abs(car.r * car.vx) > 3 && Math.Abs(car.r) < 0.01 * car.vx) { bendT += dt; if (pedalB > 0.05) bendBr += dt; else if (gOut < 0.9) bendLow += dt; } // slight bends (radius over 100 m)
                double dG = gOut - inp.throttle; gasTV += Math.Abs(dG);
                if (gasDir >= 0) { if (gOut > gasExt) gasExt = gOut; else if (gOut < gasExt - 0.15) { gasRev++; gasDir = -1; gasExt = gOut; } }
                else { if (gOut < gasExt) gasExt = gOut; else if (gOut > gasExt + 0.15) { gasRev++; gasDir = 1; gasExt = gOut; } }
                inp = new CarInput(stIn, gOut, pedalB);
            }
            double s = useGrip ? PlayerSteer.Grip(car, ECURVE ? PlayerSteer.EasyCurve(inp.steer) : inp.steer, hands, H) : inp.steer;
            WheelContact.Update(t, line, car, idx, nr.lateral, 1);
            if (Environment.GetEnvironmentVariable("EDDBG") == "1" && ((int)(tt / H)) % 24 == 0 && tt > EDT0 && tt < EDT0 + 3) Console.WriteLine($"    t {tt:F1} v {v * 3.6:F0} lat {nr.lateral:F1} line {line.off[idx]:F1} beta {beta0 * 57.3:F0} arrow {arrowV:F2}/{aHeld} in {inp.steer:F2} aF {car.alphaF*57.3:F1} aR {car.alphaR*57.3:F1} s {s:F2} thr {inp.throttle:F2} brk {inp.brake:F2} line v {line.speed[idx] * 3.6:F0} gL {-PlayerSteer.Grip(car, -1) * c.maxLockDeg:F1} gR {-PlayerSteer.Grip(car, 1) * c.maxLockDeg:F1} delta {car.delta * 57.3:F1} r {car.r * 57.3:F1}");
            if (drsZ != null && drsZ[idx] && laps >= 1) { zT += H; if (inp.throttle <= 0.9) zLow += H; if (car.aeroX > 0.5) zOpen += H; if (v > line.speed[idx] * BK - 1) zCap += H; }
            car.Step(new CarInput(s, inp.throttle, inp.brake), H); tt += H;
        }
        if (drsZ != null) Console.WriteLine($"    DRS zones (laps 2-3): {zT:F1} s, gas at 0.9 or under {zLow / Math.Max(zT, 1e-9) * 100:F0} %, flap open {zOpen / Math.Max(zT, 1e-9) * 100:F0} %, near the braking assist's cap {zCap / Math.Max(zT, 1e-9) * 100:F0} %");
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {id,-12} laps {string.Join(" / ", lapT.Select(x => x.ToString("F1")))} (ideal {line.lapTime:F1}), wheels off {offT:F1} s, spins {spins}, max slide {maxBeta * 180 / Math.PI:F0} deg, gas moved {gasTV / tt:F2}/s, gas swings {gasRev * 60 / tt:F0}/min, gas cut in turns {cutT / Math.Max(1e-9, turnT) * 100:F0} % of the time ({cutN / 3.0:F0} dips a lap), slight bends: part gas {bendLow / Math.Max(1e-9, bendT) * 100:F0} %, braking {bendBr / Math.Max(1e-9, bendT) * 100:F0} %, brake moved {brTV / tt:F2}/s, brake swings {brRev * 60 / tt:F0}/min");
    }
    return;
}

if (args.Length > 0 && args[0] == "gridlaps")
{
    // every grid driver's driven lap at one rival level (LEVEL, default Easy 0.78), slowest last (Adi, Dec 19: Easy's top two)
    double df = double.Parse(Environment.GetEnvironmentVariable("LEVEL") ?? "0.78", CultureInfo.InvariantCulture);
    foreach (int cls in (Environment.GetEnvironmentVariable("CLS") ?? "2").Split(',').Select(int.Parse))
    foreach (string id in (Environment.GetEnvironmentVariable("CIRCUITS") ?? "parkside,thunderhills,greenwood").Split(','))
    {
        var def = FormulaSim.Circuits.All.FirstOrDefault(d => d.id == id); if (def == null) continue;
        var t = def.Build(); int ci = Array.IndexOf(FormulaSim.Circuits.All, def);
        CarConfig Car() { var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; return c; }
        var line = RacingLine.Compute(t, Car()); var tune = AiTuning.ForGame(FormulaSim.Circuits.At(ci), cls, 36);
        var paces = (Environment.GetEnvironmentVariable("PACES") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        var rows = paces.Length > 0 ? paces.Select(p => ($"pace {p:F2}", p)).ToArray() : DriverProfile.Grid.Select(w => ($"{w.name} ({w.team})", w.pace)).ToArray();
        Console.WriteLine($"  {CarConfig.ClassNames[cls]} {id} level {df:F2}");
        foreach (var (n, p) in rows) Console.WriteLine($"    {n,-28} pace {p:F2}  lap {QualiPace.ProfileLap(line, Car(), tune, df, p) * QualiPace.Ratio(t, line, Car, tune, df, p):F2}");
    }
    return;
}

if (args.Length > 0 && args[0] == "easyrivals")
{
    // Adi, Dec 19 ("in the easy mode, other race cars are overtaking me easily"): every grid driver's driven lap at the
    // rival levels in DIFFS (GameManager.DiffScale; Easy was 0.82), as a share of the ideal lap, against easydrive's
    // gas-only easy player (about 1.12-1.13 x ideal). Driven lap = QualiPace.ProfileLap x Ratio (one AI car alone).
    double[] diffs = (Environment.GetEnvironmentVariable("DIFFS") ?? "0.82,0.80,0.78").Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
    string[] ids = (Environment.GetEnvironmentVariable("CIRCUITS") ?? "parkside,thunderhills,greenwood").Split(',');
    foreach (int cls in (Environment.GetEnvironmentVariable("CLS") ?? "0,2").Split(',').Select(int.Parse))
    foreach (string id in ids)
    {
        var def = FormulaSim.Circuits.All.FirstOrDefault(d => d.id == id); if (def == null) continue;
        var t = def.Build(); int ci = Array.IndexOf(FormulaSim.Circuits.All, def);
        CarConfig Car() { var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; return c; }
        var line = RacingLine.Compute(t, Car()); var tune = AiTuning.ForGame(FormulaSim.Circuits.At(ci), cls, 36);
        foreach (double df in diffs)
        {
            var laps = DriverProfile.Grid.Select(w => QualiPace.ProfileLap(line, Car(), tune, df, w.pace) * QualiPace.Ratio(t, line, Car, tune, df, w.pace) / line.lapTime).OrderBy(x => x).ToArray();
            int under112 = laps.Count(x => x < 1.12), under113 = laps.Count(x => x < 1.13);
            Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {id,-10} level {df:F2}: ideal {line.lapTime:F1} s, fastest {laps[0]:F3}, median {laps[laps.Length / 2]:F3}, slowest {laps[^1]:F3} x ideal; faster than 1.12x: {under112}/21, than 1.13x: {under113}/21");
            if (Environment.GetEnvironmentVariable("FULL") == "1") Console.WriteLine("    all " + string.Join(" ", laps.Select(x => x.ToString("F4", CultureInfo.InvariantCulture))));
        }
    }
    return;
}

if (args.Length > 0 && args[0] == "wearsides")
{
    // left / right tyre wear (FormulaCar.WearOf): 3 AI laps of each circuit; a clockwise circuit (mostly right-handers)
    // wears the left tyres more, an anticlockwise one the right tyres
    foreach (var def in FormulaSim.Circuits.All)
    {
        var t = def.Build(); int ci = Array.IndexOf(FormulaSim.Circuits.All, def); int N = t.N;
        var cc = CarConfig.ForClass(int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0")); cc.clA *= 0.36; cc.clAX *= 0.36;
        var line = RacingLine.Compute(t, cc);
        var d = new AiDriver(t, line, cc, new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.ForGame(FormulaSim.Circuits.At(ci), int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0"), 36));
        d.Place(N - 30, line.off[N - 30]); double tt = 0, turn = 0; int st = 0;
        while (d.lap < 3 && tt < 900)
        {
            if (st % 4 == 0) { d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); }
            d.car.Step(d.LastInput, H); st++; tt += H; turn += d.car.r * H;
        }
        var c = d.car;
        Console.WriteLine($"  {def.id,-12} {(turn < 0 ? "clockwise    " : "anticlockwise")} wear % FL {c.WearOf(0) * 100:F1} FR {c.WearOf(1) * 100:F1} | RL {c.WearOf(2) * 100:F1} RR {c.WearOf(3) * 100:F1} | axle F {c.wearF * 100:F1} R {c.wearR * 100:F1}");
    }
    return;
}

if (args.Length > 0 && args[0] == "qualipace")
{
    // guard (CI): a simulated qualifying lap (QualiPace.cs, as Qualifying.BaseLap uses it) must match what the same
    // driver really drives on track (paces between the measured levels). Dec 10: the old profile x 1.012 was 1-6 % too fast, the player qualified last.
    bool ok = true; double sumE = 0; int nE = 0;
    foreach (var def in FormulaSim.Circuits.All)
    {
        var t = def.Build(); int ci = Array.IndexOf(FormulaSim.Circuits.All, def);
        CarConfig Car() { var c = CarConfig.ForClass(0); c.clA *= 0.36; c.clAX *= 0.36; return c; }
        var line = RacingLine.Compute(t, Car());
        var tune = AiTuning.ForGame(FormulaSim.Circuits.At(ci), 0, 36);
        var rr = new double[QualiPace.Paces.Length]; QualiPace.Measure(t, line, Car, tune, 1, rr);
        var outp = new List<string>();
        foreach (double pace in new[] { 0.60, 0.85, 0.95 })
        {
            double sim = QualiPace.Lap(QualiPace.ProfileLap(line, Car(), tune, 1, pace), pace, rr);
            double drv = QualiPace.ProfileLap(line, Car(), tune, 1, pace) * QualiPace.Ratio(t, line, Car, tune, 1, pace);
            double e = (sim / drv - 1) * 100; if (Math.Abs(e) > 2.5) ok = false; sumE += e; nE++;
            outp.Add($"pace {pace:F2}: sim {sim:F2} driven {drv:F2} ({e:+0.0;-0.0}%)");
        }
        Console.WriteLine($"  {def.id,-12} ratios {string.Join("/", rr.Select(r => r.ToString("F3")))}  " + string.Join(" | ", outp));
    }
    // one driver's AI lap is not monotonic in pace (+-1.7 %), so each lap may miss by 2.5 %; on average it must not lean
    if (Math.Abs(sumE / nE) > 0.5) ok = false;
    Console.WriteLine((ok ? "qualipace: PASS" : "qualipace: FAIL") + $" (each simulated lap within 2.5 % of the driven lap, mean {sumE / nE:+0.00;-0.00} %, limit 0.5 %)");
    if (!ok) Environment.Exit(1);
    return;
}

if (args.Length > 0 && args[0] == "coarse")
{
    // Adi, Dec 8: rivals must have the same physics as the player. A rival far from the player and out of view steps
    // at 120 Hz (GameManagerPerf.RivalCoarse: two ticks at once). Solo AI lap at 240 Hz vs 120 Hz, Premier at 36 %.
    foreach (var def in FormulaSim.Circuits.All)
    {
        var t = def.Build(); int ci = Array.IndexOf(FormulaSim.Circuits.All, def); int N = t.N;
        var cc = CarConfig.ForClass(0); cc.clA *= 0.36; cc.clAX *= 0.36;
        var line = RacingLine.Compute(t, cc);
        double Lap(bool coarse)
        {
            var c = CarConfig.ForClass(0); c.clA *= 0.36; c.clAX *= 0.36;
            var d = new AiDriver(t, line, c, new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.ForGame(FormulaSim.Circuits.At(ci), 0, 36));
            int at = N - 30 - (coarse && Environment.GetEnvironmentVariable("JIT") == "1" ? 2 : 0);
            d.Place(at, line.off[at]); double tt = 0; int st = 0;
            while (d.lap < 3 && tt < 900)
            {
                if (st % 4 == 0) { d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); }
                if (!coarse) d.car.Step(d.LastInput, H); else if (st % 2 == 1) d.car.Step(d.LastInput, 2 * H);
                st++; tt += H;
            }
            return d.lastLap;
        }
        bool jit = Environment.GetEnvironmentVariable("JIT") == "1"; double a = Lap(false), b = jit ? LapJ() : Lap(true);
        double LapJ() { var c = CarConfig.ForClass(0); c.clA *= 0.36; c.clAX *= 0.36;
            var d = new AiDriver(t, line, c, new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.ForGame(FormulaSim.Circuits.At(ci), 0, 36));
            d.Place(N - 32, line.off[N - 32]); double tt = 0; int st = 0;
            while (d.lap < 3 && tt < 900) { if (st % 4 == 0) { d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); } d.car.Step(d.LastInput, H); st++; tt += H; }
            return d.lastLap; }
        Console.WriteLine($"  {def.id,-12} 240 Hz {a:F3} s | 120 Hz {b:F3} s ({b - a:+0.000;-0.000})");
    }
    return;
}

if (args.Length > 0 && args[0] == "provoke")
{
    // Adi, Dec 8: "At a speed of 100 to 200 the car is not oversteering. I could not make it oversteer ... the front is
    // not holding the grip and sliding with the rear instead of letting the rear rotate". A left-hander with the thumb
    // at FULL (the fronts at their peak: the car's limit), speed held; then each way a driver provokes the rear, thumb
    // still at full, for 2.5 s. Prints the biggest tail-out angle (SPIN past 60 deg) and, at its biggest yaw rate, the
    // side force each axle still gives (share of its steady force). Variants: SSG, FLOOR (the 0.75 floor), GEARUP=1
    // (one gear higher: more room to the limiter), ABS=0, DSF, TRACE=<move>.
    int[] classes = (Environment.GetEnvironmentVariable("CLS") ?? "0,1,2").Split(',').Select(int.Parse).ToArray();
    int[] speeds = (Environment.GetEnvironmentVariable("SPEEDS") ?? "100,120,140,160,180,200").Split(',').Select(int.Parse).ToArray();
    bool gearUp = Environment.GetEnvironmentVariable("GEARUP") == "1"; string trc = Environment.GetEnvironmentVariable("TRACE");
    string[] moves = { "gas", "lift", "brake30", "brake100", "lift+gas" };
    Console.WriteLine("thumb at full (front tyres at their peak), TC Off; biggest tail-out angle in 2.5 s (deg), SPIN = past 60");
    foreach (int cls in classes)
    {
        Console.WriteLine(CarConfig.ClassNames[cls]);
        foreach (int kmh in speeds)
        {
            var parts = new List<string>(); string head = "";
            foreach (string mv in moves)
            {
                var c = CarConfig.ForClass(cls); c.tc = TcMode.Off; c.abs = Environment.GetEnvironmentVariable("ABS") != "0"; c.clA *= 0.36; c.clAX *= 0.36;
                if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;
                if (Environment.GetEnvironmentVariable("SSG") is string ssg) c.slideSideGrip = double.Parse(ssg, CultureInfo.InvariantCulture);
                if (Environment.GetEnvironmentVariable("DSF") is string dsf) c.diffSlideFade = double.Parse(dsf, CultureInfo.InvariantCulture);
                var car = new FormulaCar(c) { vx = kmh / 3.6 }; var hands = new PlayerSteer.Hands(); double v0 = kmh / 3.6, thrS = 0.3;
                for (int i = 0; i < 240 * 8; i++)
                {
                    double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                    thrS = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1); double brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
                    car.Step(new CarInput(PlayerSteer.Grip(car, -Math.Min(1, i / 240.0), hands), thrS, brk), H);
                }
                if (gearUp) { c.autoShift = false; if (car.gear < c.gearTopSpeeds.Length) car.gear++; for (int i = 0; i < 240; i++) car.Step(new CarInput(PlayerSteer.Grip(car, -1, hands), thrS, 0), H); }
                double fF0 = car.FyFNow, fR0 = car.FyRNow, r0 = car.r, maxTail = 0, maxR = 0, fFat = 1, fRat = 1, maxKap = 0; bool spun = false;
                head = $"{car.ay / 9.81:F1} g, gear {car.gear}, use F {car.useF:F2} R {car.useR:F2}";
                for (int i = 0; i < 600; i++)
                {
                    double t = i * H, thr = thrS, brk = 0;
                    if (mv == "gas") thr = 1; else if (mv == "lift") thr = 0; else if (mv == "brake30") { thr = 0; brk = 0.3; } else if (mv == "brake100") { thr = 0; brk = 1; }
                    else if (mv == "lift+gas") thr = t < 0.4 ? 0 : 1;
                    car.Step(new CarInput(PlayerSteer.Grip(car, -1, hands), thr, brk), H);
                    double tail = -Math.Atan2(car.vy, car.vx) * 180 / Math.PI; maxTail = Math.Max(maxTail, tail); if (tail > 60) spun = true;
                    maxKap = Math.Max(maxKap, Math.Abs(car.slipRatioR));
                    if (car.r > maxR && car.vx > 5) { maxR = car.r; fFat = car.FyFNow / fF0; fRat = car.FyRNow / fR0; }
                    if (trc == mv && Environment.GetEnvironmentVariable("XY") == "1" && i % 8 == 0) Console.WriteLine(FormattableString.Invariant($"XY,{t:F3},{car.x:F3},{car.y:F3},{car.heading:F4},{tail:F1},{car.delta:F4},{Math.Sqrt(car.vx * car.vx + car.vy * car.vy) * 3.6:F0}"));
                    if (trc == mv && i % 24 == 0) Console.WriteLine($"     t{t:F1} v{car.vx * 3.6:F0} g{car.gear} tail{tail:F1} r{car.r / r0 * 100:F0}% F: a{car.alphaF * 180 / Math.PI:F1} Fy{car.FyFNow / fF0 * 100:F0}% use{car.useF:F2} | R: a{car.alphaR * 180 / Math.PI:F1} Fy{car.FyRNow / fR0 * 100:F0}% use{car.useR:F2} kap{car.slipRatioR:F2} rpm{car.rpm:F0}");
                }
                parts.Add($"{mv} {(spun ? "SPIN" : $"{maxTail:F0}")} (F{fFat * 100:F0}/R{fRat * 100:F0}% k{maxKap:F2})");
            }
            Console.WriteLine($"  {kmh} km/h [{head}]: {string.Join(" | ", parts)}");
        }
    }
    return;
}

if (args.Length > 0 && args[0] == "grassrejoin")
{
    // Adi, Dec 7 (a sim racer's video, a classic circuit the downhill right): a right-hander, the car runs wide and both left (outer)
    // tyres go onto the grass; the front left comes back onto the road first while the rear left, the most loaded rear
    // tyre, is still on the grass, the wheel still turned into the corner: the fronts out-grip the rears and the car
    // spins. Here: the same right-hander at USE (0.9) of the grip, steady pedal, TC Off, the wheel held where it was;
    // GRASS s with both left tyres on grass, then the front left back on the road with the rear left still on the
    // grass for 0.1 / 0.25 / 0.5 s, then all on the road. Compared with both back at once and with the rear back first.
    double useT = double.Parse(Environment.GetEnvironmentVariable("USE") ?? "0.9", CultureInfo.InvariantCulture);
    double grassT = double.Parse(Environment.GetEnvironmentVariable("GRASS") ?? "0.5", CultureInfo.InvariantCulture);
    int[] classes = (Environment.GetEnvironmentVariable("CLS") ?? "0,1,2").Split(',').Select(int.Parse).ToArray();
    int[] speeds = (Environment.GetEnvironmentVariable("SPEEDS") ?? "100,140,180").Split(',').Select(int.Parse).ToArray();
    var sg = SurfaceTable.Get(SurfaceType.Grass); var sa = SurfaceTable.Get(SurfaceType.Asphalt);
    CarConfig Cfg(int cls)
    {
        var c = CarConfig.ForClass(cls); c.tc = TcMode.Off; c.abs = true; c.clA *= 0.36; c.clAX *= 0.36;
        if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;
        return c;
    }
    // a right-hander: the yaw rate is negative (+ = left)
    (FormulaCar car, double steer, double thr, double use) Settle(int cls, double R, double v0)
    {
        var car = new FormulaCar(Cfg(cls)) { vx = v0 }; var hands = new PlayerSteer.Hands();
        double steer = 0.05, thr = 0.3, use = 0, outS = 0;
        for (int i = 0; i < 240 * 8; i++)
        {
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
            steer = Math.Clamp(steer - 1.5 * (-v / R - car.r) * H, -1, 1);
            thr = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1); double brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
            outS = PlayerSteer.Grip(car, steer, hands); car.Step(new CarInput(outS, thr, brk), H);
            if (i > 240 * 7) use = Math.Max(use, Math.Max(car.useF, car.useR));
        }
        return (car, outS, thr, use);
    }
    Console.WriteLine($"Right-hander at {useT * 100:F0} % of the grip, TC Off, steady pedal, the wheel held into the turn; both left tyres on grass {grassT:F2} s, then back onto the road");
    Console.WriteLine("  tail out = the rear swinging out to the left (deg); turn = the car's rotation into the corner, peak vs before (%); SPIN = tail past 60 deg");
    foreach (int cls in classes)
    {
        Console.WriteLine(CarConfig.ClassNames[cls]);
        foreach (int kmh in speeds)
        {
            double v0 = kmh / 3.6, lo = Math.Log(8), hi = Math.Log(3000);
            for (int it = 0; it < 18; it++) { double mid = (lo + hi) / 2; if (Settle(cls, Math.Exp(mid), v0).use > useT) lo = mid; else hi = mid; }
            double R0 = Math.Exp(hi);
            var parts = new List<string>();
            // case: (label, front-left back at, rear-left back at), seconds after the grass starts; never = no grass
            foreach (var (lab, fBack, rBack) in new[] { ("never on grass", -1.0, -1.0), ("both back at once", grassT, grassT),
                ("front first, rear 0.1 s later", grassT, grassT + 0.1), ("rear 0.25 s later", grassT, grassT + 0.25), ("rear 0.5 s later", grassT, grassT + 0.5),
                ("rear first, front 0.25 s later", grassT + 0.25, grassT) })
            {
                var (car, held, thrS, _) = Settle(cls, R0, v0);
                double r0 = car.r, maxTail = 0, maxTurn = 0; bool spun = false;
                for (int i = 0; i < 240 * 3; i++)
                {
                    double t = i * H; bool flG = fBack >= 0 && t < fBack, rlG = rBack >= 0 && t < rBack;
                    car.SetWheelSurface(0, flG ? SurfaceType.Grass : SurfaceType.Asphalt, flG ? sg.mu : sa.mu, flG ? sg.roll : sa.roll, flG ? sg.bump : sa.bump);
                    car.SetWheelSurface(2, rlG ? SurfaceType.Grass : SurfaceType.Asphalt, rlG ? sg.mu : sa.mu, rlG ? sg.roll : sa.roll, rlG ? sg.bump : sa.bump);
                    car.Step(new CarInput(held, thrS, 0), H);
                    double tail = Math.Atan2(car.vy, car.vx) * 180 / Math.PI; // + = the tail out to the left in a right-hander
                    maxTail = Math.Max(maxTail, tail); if (tail > 60) spun = true;
                    if (t > grassT - 0.05) maxTurn = Math.Max(maxTurn, car.r / r0);
                }
                parts.Add($"{lab}: {(spun ? "SPIN" : $"tail {maxTail:F1}, turn {maxTurn * 100:F0} %")}");
            }
            Console.WriteLine($"  {kmh} km/h R{R0:F0}: {string.Join(" | ", parts)}");
        }
    }
    return;
}

if (args.Length > 0 && args[0] == "liftsweep")
{
    // Adi, Dec 7: the liftslide test at every speed from 50 to 200 km/h. Each speed gets the left-hander whose radius
    // puts the car at USE (default 0.9) of its grip at that speed, as in a corner taken at race pace (TC Off, 36 %
    // downforce, thumb held as the game holds it). Then full gas for GAS s and the pedal back to the steady throttle.
    double gasT = double.Parse(Environment.GetEnvironmentVariable("GAS") ?? "0.6", CultureInfo.InvariantCulture);
    double useT = double.Parse(Environment.GetEnvironmentVariable("USE") ?? "0.9", CultureInfo.InvariantCulture);
    int[] classes = (Environment.GetEnvironmentVariable("CLS") ?? "0,1,2").Split(',').Select(int.Parse).ToArray();
    int[] speeds = (Environment.GetEnvironmentVariable("SPEEDS") ?? "50,60,70,80,90,100,110,120,130,140,150,160,170,180,190,200").Split(',').Select(int.Parse).ToArray();
    CarConfig Cfg(int cls)
    {
        var c = CarConfig.ForClass(cls); c.tc = TcMode.Off; c.abs = true; c.clA *= 0.36; c.clAX *= 0.36;
        if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;
        if (Environment.GetEnvironmentVariable("DSF") is string dsf) c.diffSlideFade = double.Parse(dsf, CultureInfo.InvariantCulture);
        return c;
    }
    // settles the car on a left-hander of radius R at v0; returns the car, its steering state and the steady throttle
    (FormulaCar car, PlayerSteer.Hands hands, double steer, double thr, double use) Settle(int cls, double R, double v0)
    {
        var car = new FormulaCar(Cfg(cls)) { vx = v0 }; var hands = new PlayerSteer.Hands();
        double steer = -0.05, thr = 0.3, use = 0;
        for (int i = 0; i < 240 * 8; i++)
        {
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
            steer = Math.Clamp(steer - 1.5 * (v / R - car.r) * H, -1, 1);
            thr = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1); double brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
            car.Step(new CarInput(PlayerSteer.Grip(car, steer, hands), thr, brk), H);
            if (i > 240 * 7) use = Math.Max(use, Math.Max(car.useF, car.useR));
        }
        return (car, hands, steer, thr, use);
    }
    Console.WriteLine($"Full gas {gasT:F1} s mid-corner, then back to the steady pedal; corner radius for {useT * 100:F0} % of the grip; TC Off, thumb held");
    Console.WriteLine("  speed | radius | tail out | snap: nose turns | in-pull lowest | felt sideways | outward push | speed after | wider after 1 s / 2 s");
    foreach (int cls in classes)
    {
        Console.WriteLine(CarConfig.ClassNames[cls]);
        foreach (int kmh in speeds)
        {
            double v0 = kmh / 3.6, lo = Math.Log(8), hi = Math.Log(3000);
            for (int it = 0; it < 18; it++) { double mid = (lo + hi) / 2; if (Settle(cls, Math.Exp(mid), v0).use > useT) lo = mid; else hi = mid; }
            double R0 = Math.Exp(hi);
            var dev = new double[2][]; string row = "";
            for (int ev = 0; ev < 2; ev++)
            {
                var (car, hands, steer, thrS, _) = Settle(cls, R0, v0);
                double chi = car.heading + Math.Atan2(car.vy, car.vx), vNow = Math.Sqrt(car.vx * car.vx + car.vy * car.vy), Rp = vNow / Math.Max(1e-3, car.r);
                double cxp = car.x - Math.Sin(chi) * Rp, cyp = car.y + Math.Cos(chi) * Rp, r0 = car.r, ay0 = car.ay;
                dev[ev] = new double[240 * 3];
                double maxBeta = 0, minR = 9, minT = 9, maxFelt = 0, minF = 9, minRr = 9; bool spun = false;
                for (int i = 0; i < 240 * 3; i++)
                {
                    double t = i * H, thr = ev == 0 ? thrS : t < gasT ? 1 : thrS;
                    car.Step(new CarInput(PlayerSteer.Grip(car, steer, hands), thr, 0), H);
                    dev[ev][i] = Math.Sqrt((car.x - cxp) * (car.x - cxp) + (car.y - cyp) * (car.y - cyp)) - Rp;
                    if (ev == 0) continue;
                    double bv = Math.Atan2(car.vy, car.vx), sb = Math.Sin(bv), cb = Math.Cos(bv), mg = car.cfg.mass * 9.81, vv = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                    double nF = (-car.FxFNow * sb + car.FyFNow * cb) / mg, nR = (-car.FxRNow * sb + car.FyRNow * cb) / mg;
                    double nT = nF + nR + car.AirYNow * cb / mg + car.ResistNow * sb / mg, need = vv * vv / Rp / 9.81;
                    maxBeta = Math.Max(maxBeta, -bv * 180 / Math.PI); if (maxBeta > 60) spun = true;
                    if (t > gasT) { minR = Math.Min(minR, car.r / r0); minT = Math.Min(minT, nT / need); maxFelt = Math.Max(maxFelt, car.ay / ay0); minF = Math.Min(minF, nF); minRr = Math.Min(minRr, nR); }
                }
                if (ev == 1)
                {
                    int i1 = (int)((gasT + 1) * 240), i2 = Math.Min(240 * 3 - 1, (int)((gasT + 2) * 240));
                    row = spun ? $"SPUN (tail past 60 deg)" :
                        $"{maxBeta,5:F1} deg | {minR * 100,5:F0} % | {minT * 100,4:F0} % | max {maxFelt * 100,4:F0} % | {(Math.Min(minF, minRr) < 0 ? "YES" : "none")} | {kmh} -> {Math.Sqrt(car.vx * car.vx + car.vy * car.vy) * 3.6,3:F0} km/h | {dev[1][i1] - dev[0][i1],5:F2} / {dev[1][i2] - dev[0][i2],5:F2} m";
                }
            }
            Console.WriteLine($"  {kmh,3} km/h | R{R0,5:F0} m | {row}");
        }
    }
    return;
}

if (args.Length > 0 && args[0] == "liftslide")
{
    // Adi, Dec 7: in a long left-hander, gas makes the rear step out (not enough?), and after the lift, once the rear
    // grips again, the whole car (front too) seems to slide out to the right. A steady left-hander at a real corner's
    // radius and line speed (Greenwood the flat-out left kink / the fast double left, Thunder Hills the climbing left / the double-apex left / the flat-out left; TC Off, 36 % downforce), then full
    // gas for GAS s, then the pedal back (LIFT: 0 = off, else the steady throttle), the thumb held throughout (Match
    // grip, as the game) or the wheel itself held (WH=1). Prints a trace (TR=1) or a summary per corner and class.
    // Variants: DIFF=0 no differential yaw moment, SSG slideSideGrip, HEAT=0 no tyre temperature grip change,
    // RELAX=0 no tyre relaxation.
    var corners = new (string name, double R, double kmh)[] { ("fast left kink", 183, 240), ("fast double left", 111, 177), ("climbing left", 91, 155), ("double-apex left", 64, 123), ("flat-out left", 153, 216) };
    if (Environment.GetEnvironmentVariable("CORNER") is string cn) { var q = cn.Split(','); corners = new[] { ("Custom", double.Parse(q[0], CultureInfo.InvariantCulture), double.Parse(q[1], CultureInfo.InvariantCulture)) }; }
    double gasT = double.Parse(Environment.GetEnvironmentVariable("GAS") ?? "0.6", CultureInfo.InvariantCulture);
    string liftTo = Environment.GetEnvironmentVariable("LIFT") ?? "steady";
    bool fb = Environment.GetEnvironmentVariable("FB") == "1";
    bool tr = Environment.GetEnvironmentVariable("TR") == "1", wheelHeld = Environment.GetEnvironmentVariable("WH") == "1";
    string only = Environment.GetEnvironmentVariable("ONLY");
    int[] classes = (Environment.GetEnvironmentVariable("CLS") ?? "0,2").Split(',').Select(int.Parse).ToArray();
    foreach (var (cname, R0, kmh0) in corners)
    foreach (int cls in classes)
    {
        if (only != null && !cname.Contains(only)) continue;
        var outs = new List<string>(); double[] refDev = null;
        foreach (bool ev in new[] { false, true })
        {
            var c = CarConfig.ForClass(cls); c.tc = TcMode.Off; c.abs = true; c.clA *= 0.36; c.clAX *= 0.36;
            if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;
            if (Environment.GetEnvironmentVariable("DIFF") == "0") { c.diffPower = 0; c.diffCoast = 0; c.diffPreload = 0; }
            if (Environment.GetEnvironmentVariable("DSF") is string dsf) c.diffSlideFade = double.Parse(dsf, CultureInfo.InvariantCulture);
            if (Environment.GetEnvironmentVariable("SSG") is string ssg) c.slideSideGrip = double.Parse(ssg, CultureInfo.InvariantCulture);
            if (Environment.GetEnvironmentVariable("HEAT") == "0") c.tyreLoss = 0;
            if (Environment.GetEnvironmentVariable("RELAX") == "0") c.relaxLen = 0;
            var car = new FormulaCar(c) { vx = kmh0 / 3.6 }; var hands = new PlayerSteer.Hands();
            double v0 = kmh0 / 3.6, steer = -0.05, thrS = 0.3, outS = 0;
            // settle on a circle of radius R0 at v0 (a left-hander: centre to the left)
            for (int i = 0; i < 240 * 8; i++)
            {
                double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                steer = Math.Clamp(steer - 1.5 * (v / R0 - car.r) * H, -1, 1);
                thrS = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1); double brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
                outS = PlayerSteer.Grip(car, steer, hands); car.Step(new CarInput(outS, thrS, brk), H);
            }
            // the circle the car is on now: centre from its position, course and the path radius
            double chi = car.heading + Math.Atan2(car.vy, car.vx), vNow = Math.Sqrt(car.vx * car.vx + car.vy * car.vy), Rp = vNow / Math.Max(1e-3, car.r);
            double cxp = car.x - Math.Sin(chi) * Rp, cyp = car.y + Math.Cos(chi) * Rp;
            double r0 = car.r, ay0 = car.ay, held = outS, liftThr = liftTo == "0" ? 0 : thrS, d0w = car.delta;
            var dev = new double[240 * 4]; var line = new System.Text.StringBuilder();
            double maxBeta = 0, maxDevOut = 0, aFpk = 0, minPathG = 9, minR = 9, vEnd = 0;
            double fbMinF = 9, fbMinR = 9, fbMinT = 9, fbMaxFelt = 0, fbMinFelt = 9;
            for (int i = 0; i < 240 * 4; i++)
            {
                double t = i * H, thr = !ev ? thrS : t < gasT ? 1 : liftThr;
                double sIn = wheelHeld ? held : PlayerSteer.Grip(car, steer, hands);
                car.Step(new CarInput(sIn, thr, 0), H);
                double dist = Math.Sqrt((car.x - cxp) * (car.x - cxp) + (car.y - cyp) * (car.y - cyp)); dev[i] = dist - Rp; // + = outwards (to the right)
                double beta = -Math.Atan2(car.vy, car.vx) * 180 / Math.PI; // + = the tail out to the right
                double aF = car.alphaF * 180 / Math.PI, aR = car.alphaR * 180 / Math.PI;
                if (ev) { maxBeta = Math.Max(maxBeta, beta); if (t > gasT) { maxDevOut = Math.Max(maxDevOut, dev[i] - refDev[i]); minPathG = Math.Min(minPathG, car.ay / ay0); minR = Math.Min(minR, car.r / r0); } vEnd = Math.Sqrt(car.vx * car.vx + car.vy * car.vy) * 3.6; }
                if (ev && fb)
                {
                    // forces across the path (in g, + = towards the corner's centre, the left): what turns the car's path
                    double bv = Math.Atan2(car.vy, car.vx), sb = Math.Sin(bv), cb = Math.Cos(bv), mg = c.mass * 9.81, vv = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                    double nF = (-car.FxFNow * sb + car.FyFNow * cb) / mg, nR = (-car.FxRNow * sb + car.FyRNow * cb) / mg;
                    double nA = car.AirYNow * cb / mg, nD = car.ResistNow * sb / mg, need = vv * vv / Rp / 9.81, nT = nF + nR + nA + nD;
                    if (t > 0.1) { fbMinF = Math.Min(fbMinF, nF); fbMinR = Math.Min(fbMinR, nR); fbMinT = Math.Min(fbMinT, nT / need); fbMaxFelt = Math.Max(fbMaxFelt, car.ay / ay0); fbMinFelt = Math.Min(fbMinFelt, car.ay / ay0); }
                    if (i % 12 == 0)
                        Console.WriteLine($"   t{t:F2} thr{thr:F1} v{vv * 3.6:F0} tail{-bv * 180 / Math.PI:F1} nose turn{car.r / r0 * 100:F0}% | across the path (g, + = in): front {nF:+0.00;-0.00} rear {nR:+0.00;-0.00} air {nA:+0.00;-0.00} drag {nD:+0.00;-0.00} = {nT:F2} of {need:F2} needed ({nT / need * 100:F0}%) | felt sideways {car.ay / ay0 * 100:F0}% | wider {dev[i] - refDev[i]:F2} m");
                }
                if (ev && tr && i % 12 == 0)
                    Console.WriteLine($"   t{t:F2} thr{thr:F2} v{Math.Sqrt(car.vx * car.vx + car.vy * car.vy) * 3.6:F0} wheel{car.delta * 180 / Math.PI:F1} slip{beta:F1} r{car.r / r0 * 100:F0}% g{car.ay / ay0 * 100:F0}% out{dev[i] - refDev[i]:F2}m | F: a{aF:F1} Fy{car.FyFNow / 1000:F1}k use{car.useF:F2} fz{car.fzF / 1000:F1}k | R: a{aR:F1} Fy{car.FyRNow / 1000:F1}k use{car.useR:F2} fz{car.fzR / 1000:F1}k kap{car.slipRatioR:F2} | diff{car.MzDiff / 1000:F1}kNm grip{car.gripF:F3}/{car.gripR:F3} surf{car.tyreSF:F0}/{car.tyreSR:F0}C carc{car.tyreTF:F0}/{car.tyreTR:F0}C");
            }
            if (ev && fb) Console.WriteLine($"   forces across the path, after 0.1 s: front lowest {fbMinF:+0.00;-0.00} g, rear lowest {fbMinR:+0.00;-0.00} g (below 0 = pushing out), all together lowest {fbMinT * 100:F0}% of what the circle needs; felt sideways {fbMinFelt * 100:F0}..{fbMaxFelt * 100:F0}% of steady");
            if (!ev) refDev = dev;
            else outs.Add($"tail out {maxBeta:F1} deg | after the lift: g lowest {minPathG * 100:F0}%, nose turn lowest {minR * 100:F0}%, {kmh0:F0} -> {vEnd:F0} km/h, wider by {maxDevOut:F2} m (1 s {dev[(int)((gasT + 1) * 240)] - refDev[(int)((gasT + 1) * 240)]:F2} m, 2 s {dev[(int)Math.Min(959, (gasT + 2) * 240)] - refDev[(int)Math.Min(959, (gasT + 2) * 240)]:F2} m)");
        }
        Console.WriteLine($"{cname,-16} {CarConfig.ClassNames[cls],-15} R{R0:F0} {kmh0:F0} km/h: {string.Join(" ", outs)}");
    }
    return;
}

if (args.Length > 1 && args[0] == "corners")
{
    // the corners of a circuit's racing line (Premier at the game's 36 % downforce): start, length, tightest radius, speed
    var def = FormulaSim.Circuits.All.First(d => d.id == args[1]); var t = def.Build();
    var cc = CarConfig.ForClass(int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0")); cc.clA *= 0.36; cc.clAX *= 0.36;
    var line = RacingLine.Compute(t, cc); int N = t.N; double sAt = 0; var sArr = new double[N];
    for (int i = 0; i < N; i++) { sArr[i] = sAt; sAt += line.ds[i]; }
    int k = 0; var list = new List<string>();
    while (k < N)
    {
        double cv = line.curv[k];
        if (Math.Abs(cv) < 1.0 / 900) { k++; continue; }
        int sg = Math.Sign(cv), j = k; double rmin = 1e9, vmin = 1e9; int at = k;
        while (j < N && line.curv[j] * sg > 1.0 / 1400) { double r = 1 / Math.Abs(line.curv[j]); if (r < rmin) { rmin = r; at = j; } vmin = Math.Min(vmin, line.speed[j]); j++; }
        double len = (j < N ? sArr[j] : sAt) - sArr[k];
        if (len > 25) list.Add($"{(sg > 0 ? "LEFT " : "RIGHT")} at {sArr[k],5:F0} m, {len,4:F0} m long, tightest R {rmin,4:F0} m at {sArr[at],5:F0}, slowest {vmin * 3.6,3:F0} km/h, line {line.speed[at] * 3.6:F0} km/h at the tightest");
        k = j;
    }
    for (int i = 0; i < list.Count; i++) Console.WriteLine($"  {i + 1,2} (#{list.Count - i} from last) {list[i]}");
    return;
}

if (args.Length > 0 && args[0] == "gravel")
{
    // Adi, Dec 6: "I should be able to move back to the track even if I am in the gravel, but just slow". All four
    // wheels in a gravel trap: full throttle from rest (speed after 2 / 5 / 10 s, metres in 10 s), and how far a car
    // that runs in at 150 / 100 km/h goes, coasting or braking.
    var gd = SurfaceTable.Get(SurfaceType.Gravel);
    FormulaCar InGravel(int cls, TcMode tc, double kmh)
    {
        var c = CarConfig.ForClass(cls); c.tc = tc; c.abs = true; c.clA *= 0.36; c.clAX *= 0.36; c.autoShift = true;
        if (Environment.GetEnvironmentVariable("SDM") is string sdm) c.softDragMin = double.Parse(sdm, CultureInfo.InvariantCulture);
        if (Environment.GetEnvironmentVariable("SDV") is string sdv) c.softDragV = double.Parse(sdv, CultureInfo.InvariantCulture);
        var car = new FormulaCar(c) { vx = kmh / 3.6 };
        for (int w = 0; w < 4; w++) car.SetWheelSurface(w, SurfaceType.Gravel, gd.mu, gd.roll, gd.bump);
        return car;
    }
    foreach (int cls in new[] { 0, 1, 2 })
    {
        var parts = new List<string>();
        foreach (var tc in new[] { TcMode.High, TcMode.Off })
        {
            var car = InGravel(cls, tc, 0); double dist = 0, v2 = 0, v5 = 0;
            for (int i = 0; i < 240 * 10; i++)
            {
                car.Step(new CarInput(0, 1, 0), H); dist += Math.Max(0, car.vx) * H;
                if (i == 240 * 2 - 1) v2 = car.vx * 3.6; if (i == 240 * 5 - 1) v5 = car.vx * 3.6;
            }
            parts.Add($"TC {tc}: {v2:F0}/{v5:F0}/{car.vx * 3.6:F0} km/h, {dist:F0} m in 10 s");
        }
        foreach (double kmh in new[] { 150.0, 100.0 })
        foreach (bool brake in new[] { false, true })
        {
            var car = InGravel(cls, TcMode.High, kmh); double dist = 0;
            for (int i = 0; i < 240 * 20 && car.vx > 0.3; i++) { car.Step(new CarInput(0, 0, brake ? 1 : 0), H); dist += car.vx * H; }
            parts.Add($"{kmh:F0} {(brake ? "brake" : "coast")} {dist:F0} m");
        }
        Console.WriteLine($"{CarConfig.ClassNames[cls],-15} {string.Join(" | ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "sideways")
{
    // Adi, Dec 6: a car sliding fully sideways should scrub speed harder? Compares the speed lost sliding sideways
    // (all four tyres sliding, like a spin) with a straight stop on ABS and with the wheels locked.
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (double kmh in new[] { 100.0, 150.0, 200.0 })
    {
        var parts = new List<string>();
        foreach (string kind in new[] { "ABS", "locked", "side held", "side spin" })
        {
            var c = CarConfig.ForClass(cls); c.abs = kind == "ABS"; c.clA *= 0.36; c.clAX *= 0.36; c.tc = TcMode.Off;
            bool side = kind.StartsWith("side");
            var car = new FormulaCar(c) { vx = side ? 0.3 : kmh / 3.6, vy = side ? kmh / 3.6 : 0 };
            double v0 = kmh / 3.6, dist = 0, v1 = double.NaN, tStop = double.NaN, fz = 0; int n = 0;
            for (int i = 0; i < 240 * 10; i++)
            {
                car.Step(new CarInput(0, 0, 1), H);
                if (kind == "side held") { car.r = 0; double sp = Math.Sqrt(car.vx * car.vx + car.vy * car.vy), bb = Math.Atan2(car.vy, car.vx); if (bb < 1.4) { car.vx = sp * Math.Cos(1.45); car.vy = sp * Math.Sin(1.45); } }
                double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy); dist += v * H;
                if (i < 240) { fz += car.fzF + car.fzR; n++; }
                if (i == 239) v1 = v;
                if (v < 3) { tStop = i * H; break; }
            }
            double g1 = (v0 - v1) / 9.81, load = fz / n / (c.mass * 9.81);
            parts.Add($"{kind} {g1:F2} g, stop {dist:F0} m, load {load:F2}x");
        }
        Console.WriteLine($"{CarConfig.ClassNames[cls],-15} {kmh,3:F0} km/h: {string.Join(" | ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "after")
{
    if (Environment.GetEnvironmentVariable("TM") is string tm) PlayerSteer.ThumbMoving = double.Parse(tm, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("CSR") is string csr) PlayerSteer.CsReserve = double.Parse(csr, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("HR") is string hr) PlayerSteer.HeldRelease = double.Parse(hr, CultureInfo.InvariantCulture);
    foreach (int cls in new[] { 0, 2 })
    foreach (var (kmh, g0) in new[] { (100.0, 1.5), (150.0, 1.7) })
    foreach (var kind in new[] { "power", "lock", "lift" })
    {
        var parts = new List<string>();
        foreach (int mode in new[] { 0, 1 })
        {
            var c = CarConfig.ForClass(cls); c.tc = Environment.GetEnvironmentVariable("ATC") == "high" ? TcMode.High : TcMode.Off; c.abs = kind != "lock"; c.clA *= 0.36; c.clAX *= 0.36; if (Environment.GetEnvironmentVariable("SSG") is string ssg) c.slideSideGrip = double.Parse(ssg, CultureInfo.InvariantCulture);
            if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;
            var car = new FormulaCar(c) { vx = kmh / 3.6 }; var hands = new PlayerSteer.Hands();
            double v0 = kmh / 3.6, R = v0 * v0 / (g0 * 9.81), steer = -0.05, outS = 0, thr0 = 0.3;
            for (int i = 0; i < 240 * 6; i++)
            {
                double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                steer = Math.Clamp(steer - 1.5 * (v / R - car.r) * H, -1, 1);
                thr0 = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1); double brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
                outS = PlayerSteer.Grip(car, steer, hands); car.Step(new CarInput(outS, thr0, brk), H);
            }
            double r0 = car.r, h0 = car.heading, hold = outS, rMin = double.MaxValue, slideMax = 0, b0 = Math.Atan2(car.vy, car.vx), ay0 = car.ay, ayMin = double.MaxValue, p0 = car.heading + b0;
            var tr = new List<string>(); bool trace = Environment.GetEnvironmentVariable("TRACE") == kind + cls + kmh + mode;
            for (int i = 0; i < 240 * 3; i++)
            {
                double t = i * H; bool slide = t < 0.3;
                double thr = slide ? (kind == "power" ? 1 : kind == "lock" ? 0 : 0) : thr0, brk = slide && kind == "lock" ? 1 : 0;
                double sIn = mode == 1 ? hold : PlayerSteer.Grip(car, steer, hands);
                car.Step(new CarInput(sIn, thr, brk), H);
                double bd = -(Math.Atan2(car.vy, car.vx) - b0) * 180 / Math.PI; slideMax = Math.Max(slideMax, Math.Abs(bd));
                if (t >= 0.3) { rMin = Math.Min(rMin, car.r); ayMin = Math.Min(ayMin, car.ay); }
                if (trace && i % 12 == 0) tr.Add($"t{t:F2} r{car.r / r0 * 100:F0}% d{car.delta * 180 / Math.PI:F1} slip{bd:F1} uF{car.useF:F2} uR{car.useR:F2}");
            }
            // heading lost against the steady turn (deg; + = turned less than the steady turn would have)
            double lost = (r0 * 3 - (car.heading - h0)) * 180 / Math.PI, pathLost = (r0 * 3 - (car.heading + Math.Atan2(car.vy, car.vx) - p0)) * 180 / Math.PI;
            parts.Add($"{(mode == 0 ? "Match grip" : "wheel held")}: slide {slideMax:F0}, nose turn lowest {rMin / r0 * 100:F0}%, path g lowest {ayMin / ay0 * 100:F0}%, path {pathLost:+0;-0} deg less");
            if (trace) Console.WriteLine("   " + string.Join(" | ", tr));
        }
        Console.WriteLine($"{CarConfig.ClassNames[cls],-15} {kmh,3:F0} {kind,-5}: {string.Join(" | ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "hands")
{
    if (Environment.GetEnvironmentVariable("TM") is string tm) PlayerSteer.ThumbMoving = double.Parse(tm, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("CSR") is string csr) PlayerSteer.CsReserve = double.Parse(csr, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("HO") is string ho) PlayerSteer.HeldOver = double.Parse(ho, CultureInfo.InvariantCulture);
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (var (kmh, g0) in new[] { (70.0, 1.4), (100.0, 1.5), (150.0, 1.7) })
    {
        var parts = new List<string>();
        foreach (int mode in new[] { 0, 1, 2 })
        {
            var c = CarConfig.ForClass(cls); c.tc = TcMode.Off; c.abs = true; c.clA *= 0.36; c.clAX *= 0.36;
            if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;
            double yd = PlayerSteer.YawDamp; if (mode == 1) PlayerSteer.YawDamp = 0;
            var car = new FormulaCar(c) { vx = kmh / 3.6 }; var hands = new PlayerSteer.Hands();
            double v0 = kmh / 3.6, R = v0 * v0 / (g0 * 9.81), steer = -0.05, outS = 0;
            for (int i = 0; i < 240 * 6; i++)
            {
                double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                steer = Math.Clamp(steer - 1.5 * (v / R - car.r) * H, -1, 1);
                double thr = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
                outS = PlayerSteer.Grip(car, steer, hands); car.Step(new CarInput(outS, thr, brk), H);
            }
            double d0 = car.delta * 180 / Math.PI, dMin = d0, b0 = Math.Atan2(car.vy, car.vx), maxB = 0; bool spun = false; double hold = outS;
            for (int i = 0; i < 240 * 2; i++)
            {
                double sIn = mode == 2 ? hold : PlayerSteer.Grip(car, steer, hands);
                car.Step(new CarInput(sIn, 1, 0), H);
                double bd = -(Math.Atan2(car.vy, car.vx) - b0) * 180 / Math.PI; maxB = Math.Max(maxB, bd);
                if (Environment.GetEnvironmentVariable("TRACE") == "1" && cls == int.Parse(Environment.GetEnvironmentVariable("TCLS") ?? "0") && kmh == double.Parse(Environment.GetEnvironmentVariable("TK") ?? "100") && mode == 0 && i % 12 == 0)
                {
                    double aF = c.wheelbase * (1 - c.frontWeight), thF = Math.Atan2(car.vy + aF * car.r, Math.Max(Math.Abs(car.vx), 4)) * 180 / Math.PI;
                    Console.WriteLine($"   t {i * H:F2} sIn {sIn:F3} steer {steer:F3} delta {car.delta * 180 / Math.PI:F2} thetaF {thF:F2} r {car.r:F3} useR {car.useR:F2} hold {hands.hold:F2} side {hands.side} ex {(car.vx * car.r - car.ay) * Math.Sign(car.r):F1} slide {bd:F1}");
                }
                dMin = Math.Min(dMin, car.delta * 180 / Math.PI);
                if (bd > 60) { spun = true; break; }
            }
            PlayerSteer.YawDamp = yd;
            string[] nm = { "Match grip", "no damping", "wheel held" };
            parts.Add($"{nm[mode]}: wheel {d0:F1} -> {dMin:F1} deg, slide {maxB:F0} deg{(spun ? " SPUN" : "")}");
        }
        Console.WriteLine($"{CarConfig.ClassNames[cls],-16} {kmh,3:F0} km/h: {string.Join(" | ", parts)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "catch")
{
    if (Environment.GetEnvironmentVariable("TM") is string tm) PlayerSteer.ThumbMoving = double.Parse(tm, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("CSR") is string csr) PlayerSteer.CsReserve = double.Parse(csr, CultureInfo.InvariantCulture);
    string variant = args.Length > 1 ? args[1] : "base";
    double LiftTo = args.Length > 2 ? double.Parse(args[2], CultureInfo.InvariantCulture) : 0.4;
    CarConfig Car(int cls)
    {
        var c = CarConfig.ForClass(cls); c.tc = TcMode.Off; c.abs = true; c.clA *= 0.36; c.clAX *= 0.36;
        if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;
        if (variant.StartsWith("side")) c.slideSideGrip = double.Parse(variant.Substring(4), CultureInfo.InvariantCulture); // e.g. side0 = the old model
        if (variant == "kpk15") c.peakRatio = 0.15;
        if (variant == "izz13") c.inertiaZ *= 1.3;
        if (variant == "diff08") c.diffPower = 0.08;
        if (Environment.GetEnvironmentVariable("DSF") is string dsf) c.diffSlideFade = double.Parse(dsf, CultureInfo.InvariantCulture);
        if (Environment.GetEnvironmentVariable("SSG") is string ssgC) c.slideSideGrip = double.Parse(ssgC, CultureInfo.InvariantCulture);
        return c;
    }
    int caughtN = 0, total = 0, spunN = 0, liftSpun = 0, liftN = 0; double sumMax = 0;
    foreach (int cls in new[] { 0, 1, 2 })
    {
        Console.WriteLine($"{CarConfig.ClassNames[cls]} ({variant})");
        foreach (var (kmh, g0) in new[] { (70.0, 1.4), (100.0, 1.5), (150.0, 1.7) })
        {
            var line = new System.Text.StringBuilder($"  {kmh,3:F0} km/h {g0:F1} g:");
            foreach (double u in new[] { 0.7, 1.0 })
            foreach (double tr in new[] { 0.25, 0.4 })
            foreach (bool lift in new[] { true, false })
            {
                var car = new FormulaCar(Car(cls)) { vx = kmh / 3.6 };
                double v0 = kmh / 3.6, R = v0 * v0 / (g0 * 9.81), steer = -0.05;
                for (int i = 0; i < 240 * 6; i++)
                {
                    double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                    steer = Math.Clamp(steer - 1.5 * (v / R - car.r) * H, -1, 1);   // a left-hander: input < 0
                    double thr = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), brk = Math.Clamp((v - v0 - 1) * 0.3, 0, 1);
                    car.Step(new CarInput(PlayerSteer.Grip(car, steer, HandsOf(car)), thr, brk), H);
                }
                double b0 = Math.Atan2(car.vy, car.vx), maxB = 0, hold = steer; int calm = 0; bool spun = false, caught = false;
                for (int i = 0; i < 240 * 4; i++)
                {
                    double t = i * H, beta = Math.Atan2(car.vy, car.vx) - b0, bd = -beta * 180 / Math.PI; // + = tail out
                    double sIn = hold, thr = u;
                    if (t >= tr) { sIn = Math.Clamp(hold + bd / 10, -1, 1); if (lift) thr = LiftTo; }
                    car.Step(new CarInput(PlayerSteer.Grip(car, sIn, HandsOf(car)), thr, 0), H);
                    if (bd > maxB) maxB = bd;
                    if (Math.Abs(bd) > 60) { spun = true; break; }
                    calm = Math.Abs(bd) < 3 ? calm + 1 : 0;
                    if (t > tr && calm > 240) { caught = true; break; }
                }
                total++; if (caught) caughtN++; if (spun) spunN++; if (lift) { liftN++; if (spun) liftSpun++; } sumMax += Math.Min(maxB, 60);
                line.Append($" | {u * 100:F0}% {tr:F2}s {(lift ? "lift" : "hold")}: {(spun ? "SPUN" : caught ? $"{maxB,4:F0}" : "wide")}");
            }
            Console.WriteLine(line.ToString());
        }
    }
    Console.WriteLine($"catch ({variant}): spun {spunN} / {total} (lifting: {liftSpun} / {liftN}), caught {caughtN}, mean max slide {sumMax / total:F1} deg");
    return;
}

// ---- car-to-car contact: dotnet run -c Release -- contact ----
// Scenarios on flat open ground (no walls), two cars of one class at 36 % downforce, Traffic.Collide at 60 Hz as in
// the game. The car that is hit is driven like a player: holds its line, then after 0.3 s countersteers (through
// PlayerSteer.Grip) and lifts. Prints the hit car's peak heading change, SPUN (> 60 deg), speed changes and the
// largest overlap of the two bodies (capsules). Guard (exit 1): bodies never overlap more than 5 cm, a straight-line
// rear tap never spins, an off-centre squeeze or corner tap does turn the car. Before the capsule contact (Dec 5,
// two circles a car, yaw nudge x0.12): side overlap up to 0.62 m, corner taps at ~90 % grip slid A 1-3 deg, a nose on
// the rear wheel turned it 1 deg. Pure check, changes nothing.
if (args.Length > 0 && args[0] == "contact")
{
    const double CR = 0.95;
    double Gap(FormulaCar a, FormulaCar b) => Traffic.Gap(a, b, Math.Cos(a.heading), Math.Sin(a.heading), Math.Cos(b.heading), Math.Sin(b.heading), out _, out _, out _, out _);
    CarConfig Cfg(int cls, TcMode tc)
    {
        var c = CarConfig.ForClass(cls); c.tc = tc; c.abs = true; c.clA *= 0.36; c.clAX *= 0.36; c.damage = false;
        if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; c.steerSpeed = 30; c.steerReturn = 18; c.speedSens = 0;
        return c;
    }
    double Spd(FormulaCar c) => Math.Sqrt(c.vx * c.vx + c.vy * c.vy);
    // the scripted attacker B steers through Match grip without its yaw damping, so its push is the same whatever the
    // player's steering does (only A, the car that is hit, is the player)
    double Scripted(FormulaCar c, double s) { double yd = PlayerSteer.YawDamp; PlayerSteer.YawDamp = 0; double o = PlayerSteer.Grip(c, s); PlayerSteer.YawDamp = yd; return o; }
    double Wrap(double a) { while (a > Math.PI) a -= 2 * Math.PI; while (a < -Math.PI) a += 2 * Math.PI; return a; }
    // a car running straight at kmh, settled for 2 s (gear, slip, wheel speeds)
    FormulaCar Settled(int cls, TcMode tc, double kmh)
    {
        var c = new FormulaCar(Cfg(cls, tc)) { vx = Math.Max(kmh, 1) / 3.6 };
        for (int i = 0; i < 480; i++) { double v = Spd(c); c.Step(new CarInput(0, kmh < 2 ? 0 : Math.Clamp(0.3 + (kmh / 3.6 - v) * 0.6, 0, 1), kmh < 2 ? 1 : 0), H); }
        c.x = 0; c.y = 0; c.heading = 0; return c;
    }
    // one run; returns the hit car's peak heading change (deg), spun, both speed changes 0.5 s after, overlap, A's sideways move
    (double psi, bool spun, double dvA, double dvB, double ovl, double latA) Run(FormulaCar A, FormulaCar B, double headA, double headB, double vA, double vB, bool bSqueeze)
    {
        double hit0 = -1, vA0 = 0, vB0 = 0, maxPsi = 0, ovl = 0, dvA = double.NaN, dvB = double.NaN, yA0 = A.y, holdA = 0; bool spun = false;
        for (int i = 0; i < 240 * 5; i++)
        {
            double t = i * H;
            if (i % 4 == 0)
            {
                if (Traffic.Collide(A, B) && hit0 < 0) { hit0 = t; vA0 = Spd(A); vB0 = Spd(B); }
                double g = Gap(A, B); if (2 * CR - g > ovl) ovl = 2 * CR - g;
            }
            // A: holds its heading, frozen hands for 0.3 s after the first touch, then catches it and lifts
            double psiA = Wrap(A.heading - headA), sA = Math.Clamp(psiA * 57.3 / 10 + A.r * 57.3 / 40, -1, 1), thrA = vA < 0.6 ? 0 : Math.Clamp(0.3 + (vA - Spd(A)) * 0.6, 0, 1), brkA = vA < 0.6 ? 1 : 0;
            if (hit0 >= 0 && t - hit0 < 0.3) sA = holdA; else holdA = sA;
            if (hit0 >= 0 && t - hit0 >= 0.3 && Math.Abs(psiA) > 5 / 57.3) thrA = Math.Min(thrA, 0.3);
            A.Step(new CarInput(PlayerSteer.Grip(A, sA, HandsOf(A)), thrA, brkA), H);
            // B: holds its heading (a squeeze: into A until 0.6 s after the touch), lifts 0.3 s after the touch
            double want = bSqueeze && (hit0 < 0 || t - hit0 < 0.6) ? headB : (bSqueeze ? 0 : headB);
            double psiB = Wrap(B.heading - want), sB = Math.Clamp(psiB * 57.3 / 10 + B.r * 57.3 / 40, -1, 1);
            double thrB = hit0 >= 0 && !bSqueeze && t - hit0 > 0.3 ? 0 : Math.Clamp(0.3 + (vB - Spd(B)) * 0.6, 0, 1);
            B.Step(new CarInput(Scripted(B, sB), thrB, 0), H);
            if (hit0 >= 0)
            {
                double p = Math.Abs(Wrap(A.heading - headA)) * 57.3; if (p > maxPsi) maxPsi = p;
                if (p > 60) spun = true;
                if (double.IsNaN(dvA) && t - hit0 >= 0.5) { dvA = Spd(A) - vA0; dvB = Spd(B) - vB0; }
                if (t - hit0 > 3) break;
            }
        }
        return (maxPsi, spun, dvA, dvB, ovl, A.y - yA0);
    }
    int cls0 = 0, straightSpins = 0; double maxOvl = 0, maxSqueeze = 0, maxCorner = 0;
    foreach (var tc in new[] { TcMode.High, TcMode.Off })
    {
        Console.WriteLine($"=== {CarConfig.ClassNames[cls0]}, hit car TC {tc} ===");
        Console.WriteLine("REAR TAP (B's nose into A's tail; off = B's line left of A's): A's peak heading change / speed change of A, B 0.5 s after (m/s)");
        foreach (double kmh in new[] { 100.0, 200.0 })
        foreach (double dv in new[] { 2.0, 5.0, 10.0 })
        {
            var row = new System.Text.StringBuilder($"  {kmh,3:F0} km/h +{dv,2:F0} m/s:");
            foreach (double off in new[] { 0.0, 0.7, 1.4 })
            {
                var A = Settled(cls0, tc, kmh); var B = Settled(cls0, TcMode.High, kmh + dv * 3.6);
                B.x = -(2.2 + 2.5 + 0.3 + dv * 0.3); B.y = off;
                var r = Run(A, B, 0, 0, kmh / 3.6, kmh / 3.6 + dv, false);
                if (r.spun) straightSpins++; maxOvl = Math.Max(maxOvl, r.ovl);
                row.Append($" | off {off:F1} {(r.spun ? "SPUN" : $"{r.psi,3:F0}d")} {r.dvA:+0.0;-0.0}/{r.dvB:+0.0;-0.0}");
            }
            Console.WriteLine(row.ToString());
        }
        Console.WriteLine("SIDE (B alongside on the left, steering into A; at = B's CG relative to A's, m): A's peak heading / pushed sideways (m) / speed change A, B / max overlap (m)");
        foreach (double kmh in new[] { 100.0, 200.0 })
        foreach (double close in new[] { 1.0, 3.0 })
        {
            var row = new System.Text.StringBuilder($"  {kmh,3:F0} km/h in {close:F0} m/s:");
            foreach (double at in new[] { 0.0, -1.4, -2.6 })
            {
                var A = Settled(cls0, tc, kmh); var B = Settled(cls0, TcMode.High, kmh);
                double th = -Math.Asin(close / (kmh / 3.6));
                B.x = at; B.y = 2 * CR + 0.25; B.heading = th; // vx, vy are in the car frame: the velocity turns with it
                var r = Run(A, B, 0, th, kmh / 3.6, kmh / 3.6, true);
                if (r.spun) straightSpins++; maxOvl = Math.Max(maxOvl, r.ovl);
                if (at < -2) maxSqueeze = Math.Max(maxSqueeze, r.psi);
                row.Append($" | at {at:+0.0;-0.0} {(r.spun ? "SPUN" : $"{r.psi,3:F0}d")} {r.latA:+0.0;-0.0}m {r.dvA:+0.0;-0.0}/{r.dvB:+0.0;-0.0} ov {r.ovl:F2}");
            }
            Console.WriteLine(row.ToString());
        }
    }
    // a tap in a corner: A on a steady left-hander (kmh, g0 = ~90 % of its grip), B on the same arc behind, faster by dv;
    // off = B's line inside (+) of A's; B lifts 0.3 s after the touch. A then catches it like the 'catch' test (body
    // slip, 0.3 s reaction, lifts).
    Console.WriteLine("CORNER TAP (left-hander; A on its line, B behind on the same arc, faster): A's peak body slip change (deg) / SPUN");
    int cornerSpins = 0, cornerN = 0;
    foreach (var tc in new[] { TcMode.High, TcMode.Off })
    foreach (var (kmh, g0) in new[] { (100.0, 1.8), (160.0, 2.0) })
    foreach (double dv in new[] { 3.0, 6.0 })
    {
        var row = new System.Text.StringBuilder($"  TC {tc,-4} {kmh,3:F0} km/h {g0:F1} g +{dv:F0} m/s:");
        foreach (double off in new[] { 1.2, 0.6, 0.0 })
        {
            double R = (kmh / 3.6) * (kmh / 3.6) / (g0 * 9.81);
            FormulaCar OnArc(double v0, TcMode m, out double steer)
            {
                var c = new FormulaCar(Cfg(cls0, m)) { vx = v0 }; double st = -0.05;
                for (int i = 0; i < 240 * 6; i++)
                {
                    double v = Spd(c); st = Math.Clamp(st - 1.5 * (v / R - c.r) * H, -1, 1);
                    c.Step(new CarInput(PlayerSteer.Grip(c, st, HandsOf(c)), Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), Math.Clamp((v - v0 - 1) * 0.3, 0, 1)), H);
                }
                steer = st; return c;
            }
            var A = OnArc(kmh / 3.6, tc, out double stA); var B = OnArc(kmh / 3.6 + dv, TcMode.High, out double stB);
            // A's arc: centre on its left; B behind on the arc by the gap, shifted towards the centre by off
            double cx = A.x - Math.Sin(A.heading) * R, cy = A.y + Math.Cos(A.heading) * R;
            double phi = (2.2 + 2.5 + 0.3 + dv * 0.3) / R, ang0 = Math.Atan2(A.y - cy, A.x - cx) - phi, rr = R - off;
            B.x = cx + Math.Cos(ang0) * rr; B.y = cy + Math.Sin(ang0) * rr; B.heading = A.heading - phi;
            double b0 = Math.Atan2(A.vy, A.vx), maxB = 0, hit0 = -1, holdA = stA, vB0 = kmh / 3.6 + dv; bool spun = false;
            for (int i = 0; i < 240 * 5; i++)
            {
                double t = i * H;
                if (i % 4 == 0 && Traffic.Collide(A, B) && hit0 < 0) hit0 = t;
                double v = Spd(A), bd = -(Math.Atan2(A.vy, A.vx) - b0) * 180 / Math.PI, sA, thrA;
                if (hit0 < 0) { stA = Math.Clamp(stA - 1.5 * (v / R - A.r) * H, -1, 1); sA = stA; holdA = stA; thrA = Math.Clamp(0.3 + (kmh / 3.6 - v) * 0.6, 0, 1); }
                else if (t - hit0 < 0.3) { sA = holdA; thrA = Math.Clamp(0.3 + (kmh / 3.6 - v) * 0.6, 0, 1); }
                else { sA = Math.Clamp(holdA + bd / 10, -1, 1); thrA = 0.4; }
                A.Step(new CarInput(PlayerSteer.Grip(A, sA, HandsOf(A)), thrA, 0), H);
                double vb = Spd(B); stB = Math.Clamp(stB - 1.5 * (vb / (R - off) - B.r) * H, -1, 1);
                B.Step(new CarInput(Scripted(B, stB), hit0 >= 0 && t - hit0 > 0.3 ? 0 : Math.Clamp(0.3 + (vB0 - vb) * 0.6, 0, 1), 0), H);
                if (hit0 >= 0)
                {
                    if (Math.Abs(bd) > maxB) maxB = Math.Abs(bd);
                    if (Math.Abs(bd) > 60) { spun = true; break; }
                    if (t - hit0 > 3) break;
                }
            }
            cornerN++; if (spun) cornerSpins++;
            if (off > 1) maxCorner = Math.Max(maxCorner, spun ? 60 : maxB);
            row.Append($" | off {off:+0.0;-0.0} {(hit0 < 0 ? "miss" : spun ? "SPUN" : $"{maxB,3:F0}d")}");
        }
        Console.WriteLine(row.ToString());
    }
    Console.WriteLine($"  spun {cornerSpins} / {cornerN}");
    // a weighty hit: A stopped across the track (spun), B arrives at speed into A's side at A's nose / middle / tail
    Console.WriteLine("T-BONE (A stopped across the track, B straight into its side): B's speed after / A's speed after / A's yaw rate after (deg/s)");
    foreach (double kmh in new[] { 60.0, 120.0 })
    {
        var row = new System.Text.StringBuilder($"  B at {kmh,3:F0} km/h:");
        foreach (double at in new[] { 1.6, 0.0, -1.6 })
        {
            var A = Settled(cls0, TcMode.High, 0); var B = Settled(cls0, TcMode.High, kmh);
            A.heading = Math.PI / 2; A.x = 0; A.y = -at; B.x = -(CR * 2 + 0.2); B.y = 0;
            for (int i = 0; i < 48; i++) { if (i % 4 == 0) Traffic.Collide(A, B); A.Step(new CarInput(0, 0, 1), H); B.Step(new CarInput(0, 0, 0), H); }
            row.Append($" | A's {(at > 0 ? "nose" : at < 0 ? "tail" : "middle")} {Spd(B) * 3.6,3:F0}/{Spd(A) * 3.6,3:F0} km/h {A.r * 57.3,4:F0}");
        }
        Console.WriteLine(row.ToString());
    }
    // side by side, headings equal to rounding (the AI lane's Dec 5 crash: a slightly negative sin^2 gave NaN)
    bool finite = true;
    {
        var A0 = Settled(cls0, TcMode.High, 200);
        for (int k = 0; k < 4000 && finite; k++)
        foreach (double dh in new[] { 0.0, 2.1e-9, -2.1e-9, 1e-12 })
        {
            var A = new FormulaCar(A0.cfg) { vx = A0.vx, heading = k * 0.00157 }; var B = new FormulaCar(A0.cfg) { vx = A0.vx, heading = A.heading + dh };
            B.x = -Math.Sin(A.heading) * 1.8; B.y = Math.Cos(A.heading) * 1.8;
            Traffic.Collide(A, B);
            foreach (double v in new[] { A.x, A.y, A.vx, A.vy, A.r, B.x, B.y, B.vx, B.vy, B.r }) if (!double.IsFinite(v)) finite = false;
        }
    }
    bool ok = maxOvl <= 0.05 && straightSpins == 0 && maxSqueeze >= 5 && maxCorner >= 5 && finite;
    Console.WriteLine($"contact: max overlap {maxOvl:F2} m, straight-line spins {straightSpins}, squeeze on the rear wheel turns A up to {maxSqueeze:F0} deg, inside corner tap slides A up to {maxCorner:F0} deg, parallel cars {(finite ? "finite" : "NaN")}: {(ok ? "PASS" : "FAIL")}");
    if (!ok) System.Environment.Exit(1);
    return;
}

// ---- turn-in: dotnet run -c Release -- turnin [trace | diag] ----
// How the car rotates on corner entry (36 % downforce, Match grip input, the game's steering rates, TC High). Env
// YD = PlayerSteer.YawDamp for an A/B, CLS = class for (2) and (3), RAMP = thumb ramp time (s). Guard (exit 1).
//  (1) yaw overshoot, every class: the thumb stepped to 30 / 60 / 100 % in 0.1 s at 60-300 km/h, speed held: peak
//      against settled yaw rate, with Match grip's yaw damping off and on (trace: the history every 0.05 s). Guard:
//      on, no step over 45 %, and no steady corner left oscillating that is steady with it off.
//  (2) lift-off mid-corner: a steady corner at ~85 % grip on throttle, the pedal off in 0.1 s, steering held:
//      yaw rate and body slip 0.3 / 0.6 / 1.0 s later (a real car tucks in: a little more yaw, never a snap)
//  (3) trail-brake: the thumb stepped to 50 % at 150 / 220 km/h with the brake pedal held at 0 / 20 / 40 / 60 / 100 %
//      for 0.6 s: heading change after 0.6 s (rotation; path = heading - body slip), peak body slip, axle use, spun
//  diag: raw steering (no Match grip) at small inputs: the car's own damping in the linear range
if (args.Length > 0 && args[0] == "turnin")
{
    if (Environment.GetEnvironmentVariable("TM") is string tm) PlayerSteer.ThumbMoving = double.Parse(tm, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("CSR") is string csr) PlayerSteer.CsReserve = double.Parse(csr, CultureInfo.InvariantCulture);
    bool trace = args.Length > 1 && args[1] == "trace";
    int clsT = int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0");
    if (Environment.GetEnvironmentVariable("RS") == "0") PlayerSteer.RawSlides = false;
    if (Environment.GetEnvironmentVariable("HR") is string hr2) PlayerSteer.HeldRelease = double.Parse(hr2, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("HO") is string ho) PlayerSteer.HeldOver = double.Parse(ho, CultureInfo.InvariantCulture);
    if (Environment.GetEnvironmentVariable("ND") is string nd) PlayerSteer.NoDampOff = nd == "1";
    double yawDamp = Environment.GetEnvironmentVariable("YD") != null ? double.Parse(Environment.GetEnvironmentVariable("YD"), CultureInfo.InvariantCulture) : PlayerSteer.YawDamp;
    PlayerSteer.YawDamp = yawDamp;
    CarConfig Cfg(TcMode tc)
    {
        var c = CarConfig.ForClass(clsT); c.tc = tc; c.abs = true; c.clA *= 0.36; c.clAX *= 0.36;
        if (c.clutchBite > 0) { c.clutchBite = 6500; c.clutchEngage = 20; } c.ersStartRamp = 0.4; c.speedSens = 0;
        c.steerSpeed = 30; c.steerReturn = 18;                                   // the game's (GameManagerSettings.SteerRate)
        if (Environment.GetEnvironmentVariable("ABS") == "0") c.abs = false;
        if (Environment.GetEnvironmentVariable("BIAS") is string bz) c.brakeBias = double.Parse(bz, CultureInfo.InvariantCulture); // the setup's brake bias
        return c;
    }
    double Spd(FormulaCar c) => Math.Sqrt(c.vx * c.vx + c.vy * c.vy);
    FormulaCar Straight(double kmh)
    {
        var c = new FormulaCar(Cfg(Environment.GetEnvironmentVariable("TC") == "off" ? TcMode.Off : TcMode.High)) { vx = kmh / 3.6 };
        for (int i = 0; i < 480; i++) { double v = Spd(c); c.Step(new CarInput(0, Math.Clamp(0.3 + (kmh / 3.6 - v) * 0.6, 0, 1), Math.Clamp((v - kmh / 3.6 - 1) * 0.3, 0, 1)), H); }
        c.heading = 0; c.x = c.y = 0; return c;
    }
    if (args.Length > 1 && args[1] == "diag")
    {
        foreach (double kmh in new[] { 100.0, 200.0, 280.0 })
        foreach (double sv in new[] { 0.005, 0.01, 0.02, 0.04, 0.08 })
        {
            var car = Straight(kmh); double v0 = kmh / 3.6, rMax = 0, rSet = 0; int tPk = 0;
            for (int i = 0; i < 240 * 3; i++)
            {
                double v = Spd(car), sIn = -sv * Math.Min(1, i / 24.0);
                car.Step(new CarInput(sIn, Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), Math.Clamp((v - v0 - 1) * 0.3, 0, 1)), H);
                if (Math.Abs(car.r) > rMax) { rMax = Math.Abs(car.r); tPk = i; }
                if (i >= 480) rSet += Math.Abs(car.r) / 240;
            }
            Console.WriteLine($"  {kmh,3:F0} km/h raw {sv:F3}: {Math.Abs(car.ay) / 9.81:F2} g, overshoot {(rMax / rSet - 1) * 100,4:F0} % at {tPk * H:F2} s");
        }
        return;
    }
    double ramp = Environment.GetEnvironmentVariable("RAMP") != null ? double.Parse(Environment.GetEnvironmentVariable("RAMP"), CultureInfo.InvariantCulture) : 0.1;
    // one step: overshoot (peak / settled yaw rate - 1), settled g, unsteady (settled yaw rate still swinging > 3 %)
    (double ov, double g, bool unsteady) StepIn(double kmh, double sv, System.Text.StringBuilder sb)
    {
        var car = Straight(kmh); double v0 = kmh / 3.6, rMax = 0, rSet = 0, rSq = 0;
        for (int i = 0; i < 240 * 3; i++)
        {
            double v = Spd(car), sIn = -sv * Math.Min(1, i * H / ramp);
            car.Step(new CarInput(PlayerSteer.Grip(car, sIn, HandsOf(car)), Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), Math.Clamp((v - v0 - 1) * 0.3, 0, 1)), H);
            if (Math.Abs(car.r) > rMax) rMax = Math.Abs(car.r);
            if (i >= 480) { rSet += Math.Abs(car.r) / 240; rSq += car.r * car.r / 240; }
            if (sb != null && i % 12 == 0 && i < 240 * 1.5) sb.Append($" {i * H:F2}:{car.r * 57.3:F0}/{Math.Atan2(car.vy, car.vx) * 57.3:F1}/{car.alphaF * 57.3:F1}/{car.alphaR * 57.3:F1}");
        }
        return (rMax / rSet - 1, Math.Abs(car.ay) / 9.81, Math.Sqrt(Math.Max(0, rSq - rSet * rSet)) > 0.03 * rSet);
    }
    Console.WriteLine($"(1) YAW OVERSHOOT: thumb stepped to 30 / 60 / 100 % in {ramp:F2} s, speed held: peak over settled yaw rate, yaw damping off -> on ({yawDamp}); ~ = still swinging");
    double worst = 0; int newSwing = 0;
    for (int cl = 0; cl < 3; cl++)
    {
        clsT = cl; Console.WriteLine($"  {CarConfig.ClassNames[cl]}");
        foreach (double kmh in new[] { 60.0, 100.0, 150.0, 200.0, 250.0, 300.0 })
        {
            var row = new System.Text.StringBuilder($"    {kmh,3:F0} km/h:");
            foreach (double sv in new[] { 0.3, 0.6, 1.0 })
            {
                PlayerSteer.YawDamp = 0; var off = StepIn(kmh, sv, null);
                PlayerSteer.YawDamp = yawDamp; var sb = trace ? new System.Text.StringBuilder() : null; var on = StepIn(kmh, sv, sb);
                worst = Math.Max(worst, on.ov); if (on.unsteady && !off.unsteady) newSwing++;
                row.Append($" | {sv * 100,3:F0} % {off.ov * 100,4:F0}{(off.unsteady ? "~" : " ")}-> {on.ov * 100,3:F0} %{(on.unsteady ? "~" : " ")} {on.g:F2} g");
                if (trace) Console.WriteLine($"      {kmh:F0} km/h {sv * 100:F0} % t:yaw/beta/alphaF/alphaR" + sb);
            }
            Console.WriteLine(row.ToString());
        }
    }
    clsT = int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0");
    bool turnOk = worst <= 0.45 && newSwing == 0;
    Console.WriteLine($"  worst overshoot with damping {worst * 100:F0} %, new swings {newSwing}: {(turnOk ? "PASS" : "FAIL")}");
    Console.WriteLine("(2) LIFT-OFF mid-corner: steady left-hander at g0 on throttle, pedal off in 0.1 s, steering held (the wheel, or the thumb through Match grip): yaw rate change and extra body slip at 0.3 / 0.6 / 1.0 s");
    foreach (bool thumb in new[] { false, true })
    foreach (var tc in new[] { TcMode.High })
    foreach (var (kmh, g0) in new[] { (80.0, 1.6), (150.0, 1.8), (220.0, 2.1) })
    {
        var car = new FormulaCar(Cfg(tc)) { vx = kmh / 3.6 }; double v0 = kmh / 3.6, R = v0 * v0 / (g0 * 9.81), st = -0.05, gOut = 0;
        for (int i = 0; i < 240 * 6; i++)
        {
            double v = Spd(car); st = Math.Clamp(st - 1.5 * (v / R - car.r) * H, -1, 1); gOut = PlayerSteer.Grip(car, st, HandsOf(car));
            car.Step(new CarInput(gOut, Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), Math.Clamp((v - v0 - 1) * 0.3, 0, 1)), H);
        }
        double r0 = car.r, b0 = Math.Atan2(car.vy, car.vx), thr0 = car.throttle, maxB = 0; bool spun = false;
        var row = new System.Text.StringBuilder($"  {(thumb ? "thumb held" : "wheel held")} {kmh,3:F0} km/h {g0:F1} g (pedal {thr0 * 100:F0} %):");
        for (int i = 1; i <= 240; i++)
        {
            car.Step(new CarInput(thumb ? PlayerSteer.Grip(car, st, HandsOf(car)) : gOut, Math.Max(0, thr0 * (1 - i / 24.0)), 0), H);   // the wheel (or the thumb, through Match grip) held where it was
            double db = -(Math.Atan2(car.vy, car.vx) - b0) * 57.3; if (Math.Abs(db) > maxB) maxB = Math.Abs(db); if (Math.Abs(db) > 45) spun = true;
            if (i == 72 || i == 144 || i == 240) row.Append($" | {i * H:F1} s yaw {(car.r / r0 - 1) * 100:+0;-0} % slip {db:+0.0;-0.0}");
        }
        Console.WriteLine(row + (spun ? " SPUN" : ""));
    }
    Console.WriteLine("(3) TRAIL-BRAKE: thumb stepped to 50 % with the brake pedal held 0.6 s: heading change at 0.6 s / peak body slip / axle use F,R at 0.3 s / speed lost");
    foreach (var tc in new[] { TcMode.High })
    foreach (double kmh in new[] { 150.0, 220.0 })
    {
        var row = new System.Text.StringBuilder($"  {kmh,3:F0} km/h:");
        foreach (double bp in new[] { 0.0, 0.2, 0.4, 0.6, 1.0 })
        {
            var car = Straight(kmh); double maxB = 0, uF = 0, uR = 0, v0 = Spd(car); bool spun = false;
            for (int i = 0; i < 144; i++)
            {
                double sIn = -0.5 * Math.Min(1, i / 24.0);
                car.Step(new CarInput(PlayerSteer.Grip(car, sIn, HandsOf(car)), bp > 0 ? 0 : Math.Clamp(0.3 + (v0 - Spd(car)) * 0.6, 0, 1), bp), H);
                double b = Math.Abs(Math.Atan2(car.vy, car.vx)) * 57.3; if (b > maxB) maxB = b; if (b > 45) spun = true;
                if (i == 72) { uF = car.useF; uR = car.useR; }
            }
            row.Append($" | brake {bp * 100,3:F0} %: {(spun ? "SPUN" : $"{car.heading * 57.3,4:F1} deg (path {(car.heading + Math.Atan2(car.vy, car.vx)) * 57.3:F1})")} slip {maxB:F1} use {uF:F2},{uR:F2} -{(v0 - Spd(car)) * 3.6:F0} km/h");
        }
        Console.WriteLine(row.ToString());
    }
    if (!turnOk) System.Environment.Exit(1);
    return;
}

// ---- throttle-steer check: dotnet run -- drift ----
// A steady 100 km/h corner (1.6 g), TC off, then the throttle stepped to a level and the steering frozen: the body slip
// after 0.5 / 1.0 / 1.5 s and the time to pass 12 deg. A car you can steer with the throttle shows slip that grows with
// the throttle level and settles; a snappy one jumps straight to a spin. Variants: game-side CarConfig knobs only.
if (args.Length > 0 && args[0] == "drift")
{
    var variants = new (string name, Action<CarConfig> f)[] {
        ("as is (C 1.6, Izz 1100, diff 0.15)", c => { }),
        ("tyre falloff C 1.45", c => { c.tireC = 1.45; }),
        ("tyre falloff C 1.35", c => { c.tireC = 1.35; }),
        ("yaw inertia x1.4", c => { c.inertiaZ *= 1.4; }),
        ("diff power 0.05", c => { c.diffPower = 0.05; }),
        ("C 1.4 + Izz x1.3 + diff 0.08", c => { c.tireC = 1.4; c.inertiaZ *= 1.3; c.diffPower = 0.08; }),
        ("spin speed 180%", c => { c.inertiaZ *= 1.8; }),
        ("SLIDE CONTROL 10 deg (input assist)", c => { }),
        ("SLIDE CONTROL 10 deg + diff 0.08", c => { c.diffPower = 0.08; }),
    };
    foreach (var (vn, vf) in variants)
    {
        Console.WriteLine(vn);
        foreach (double u in new[] { 0.5, 0.65, 0.8, 1.0 })
        {
            var cfg = CarConfig.ForClass(0); cfg.tc = TcMode.Off; cfg.clA *= 0.6; cfg.clAX *= 0.6; vf(cfg);
            var car = new FormulaCar(cfg);
            double v0 = 100 / 3.6, R = v0 * v0 / (1.5 * 9.81);
            car.vx = v0; double steer = 0.1;
            for (int i = 0; i < 240 * 6; i++)
            {
                double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                steer = Math.Clamp(steer + 1.5 * (v / R - car.r) * H, -1, 1);
                double thr = Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1);
                car.Step(new CarInput(steer, thr, 0), H);
            }
            double b0 = Math.Atan2(car.vy, car.vx) * 180 / Math.PI, b05 = 0, b10 = 0, b15 = 0, t12 = double.NaN;
            for (int i = 0; i < 360; i++)
            {
                double thrIn = u;
                if (vn.StartsWith("SLIDE"))
                {   // the game's slide control: throttle eased back as the rear's slip angle passes the target
                    double aR = Math.Abs(car.alphaR) * 180 / Math.PI, tgt = 10;
                    double k = Math.Clamp(1 - (aR - (tgt - 3)) / 7, 0.15, 1);
                    thrIn = u * k;
                }
                car.Step(new CarInput(steer, thrIn, 0), H);
                double b = Math.Abs(Math.Atan2(car.vy, car.vx) * 180 / Math.PI - b0);
                if (i == 119) b05 = b; if (i == 239) b10 = b; if (i == 359) b15 = b;
                if (double.IsNaN(t12) && b > 12) t12 = i * H;
            }
            Console.WriteLine($"   throttle {u * 100,3:F0}%: extra slip {b05,5:F1} / {b10,5:F1} / {b15,5:F1} deg at 0.5 / 1.0 / 1.5 s, {(double.IsNaN(t12) ? "never past 12 deg" : $"past 12 deg after {t12:F2} s")}");
        }
    }
    return;
}

// ---- straight-line braking stability: dotnet run -- brakes ----
// Full brake on a straight from a speed, with a small disturbance (a 0.03 rad/s yaw kick, or a hint of steering as a
// touch / tilt player gives). Reports the heading change, the body slip and the time the front / rear locked or ABS
// worked. ABS on / off, downforce 100 / 60 %. Pure check, changes nothing.
if (args.Length > 0 && args[0] == "brakes")
{
    foreach (double kmh in new[] { 300.0, 200.0, 120.0 })
    foreach (double df in new[] { 1.0, 0.36 })
    foreach (bool abs in new[] { true, false })
    foreach (var (dname, r0, st) in new[] { ("yaw kick", 0.03, 0.0), ("steer 3%", 0.0, 0.03) })
    {
        var cfg = CarConfig.ForClass(0); cfg.abs = abs; cfg.clA *= df; cfg.clAX *= df;
        var car = new FormulaCar(cfg) { vx = kmh / 3.6, r = r0 };
        // settle 0.5 s at speed on a trickle of throttle, then brake
        for (int i = 0; i < 120; i++) car.Step(new CarInput(0, 0.6, 0), H);
        car.r = r0; double h0 = car.heading, maxB = 0, maxDh = 0; int lf = 0, lr = 0, ab = 0, n = 0; double tStop = 0, pkG = 0;
        for (int i = 0; i < 240 * 8 && car.vx > 15 / 3.6; i++)
        {
            car.Step(new CarInput(st, 0, 1), H); n++;
            double b = Math.Abs(Math.Atan2(car.vy, Math.Max(0.1, car.vx))) * 180 / Math.PI; if (b > maxB) maxB = b;
            double dh = Math.Abs(car.heading - h0) * 180 / Math.PI; if (dh > maxDh) maxDh = dh;
            if (car.lockF) lf++; if (car.lockR) lr++; if (car.absActive) ab++; tStop = i * H; if (-car.ax / 9.81 > pkG) pkG = -car.ax / 9.81;
        }
        Console.WriteLine($"{kmh,4:F0} km/h DF {df * 100,3:F0}% ABS {(abs ? "on " : "off")} {dname,-9}: heading change {maxDh,6:F1} deg, max slip {maxB,5:F1} deg, locked F {lf * 100.0 / n,4:F0}% R {lr * 100.0 / n,4:F0}%, ABS working {ab * 100.0 / n,4:F0}%, to 15 km/h in {tStop:F2} s, peak {pkG:F1} g{(maxB > 15 ? "  ** SPUN **" : maxB > 5 ? "  * slides *" : "")}");
    }
    return;
}

// ---- bridge check: dotnet run -- bridge [circuit id, default thunderhills] ----
// Where the lap crosses itself (Thunder Hills' figure eight) the car's ground height (HeightField.SampleAlong: the car
// model's height, the physics grade) must stay on the leg the car drives along: under the bridge the lower road, on
// it the deck. (1) a scan of both legs through the crossing, every 0.5 m along and every metre across the road, at
// the car's centre and four wheels, heading along the leg: the worst gap to the leg's own road height; (2) an AI lap
// with the wheel heights per tick through the crossing (both ways) and every jump of more than 0.3 m between ticks.
if (args.Length > 0 && args[0] == "bridge")
{
    string id = args.Length > 1 ? args[1] : "thunderhills";
    var def = FormulaSim.Circuits.All.First(d => d.id == id); var t = def.Build(); var hf = new HeightField(t);
    if (!hf.HasBridges) { Console.WriteLine($"{def.name}: no bridges"); return; }
    int N = t.N; var cfg = new CarConfig();
    double bw = cfg.wheelbase * cfg.frontWeight, aw = cfg.wheelbase - bw;
    // the leg's own road height at (x, y) near track point i (the height the car should get)
    double Own(int i, double x, double y)
    {
        var p = t.pts[i]; double al = (x - p.x) * p.tx + (y - p.y) * p.ty;
        int nb = al >= 0 ? (i + 1) % N : (i - 1 + N) % N; double fa = Math.Min(1, Math.Abs(al) / t.ds);
        return t.h[i] + (t.h[nb] - t.h[i]) * fa;
    }
    // the deck points and the lower leg's point under the middle of the deck
    var deckIdx = Enumerable.Range(0, N).Where(i => hf.OnDeck(i)).ToList();
    int up = deckIdx[deckIdx.Count / 2]; int lo = -1; double bd = double.MaxValue;
    for (int i = 0; i < N; i++) { double sep = Math.Abs(i - up) * t.ds; sep = Math.Min(sep, t.length - sep); if (sep < 100) continue; double d = Math.Pow(t.pts[i].x - t.pts[up].x, 2) + Math.Pow(t.pts[i].y - t.pts[up].y, 2); if (d < bd) { bd = d; lo = i; } }
    double ang = Math.Acos(Math.Abs(t.pts[up].tx * t.pts[lo].tx + t.pts[up].ty * t.pts[lo].ty)) * 180 / Math.PI;
    Console.WriteLine($"{def.name}: {deckIdx.Count} deck points ({t.pts[deckIdx[0]].s:F0}-{t.pts[deckIdx[^1]].s:F0} m), upper leg {t.pts[up].s:F0} m at {t.h[up]:F2} m, lower leg {t.pts[lo].s:F0} m at {t.h[lo]:F2} m, crossing angle {ang:F0} deg");
    // headings up to 25 deg off the leg's own direction (a car on the racing line, sliding, catching a slide)
    foreach (var (nm, c0) in new[] { ("lower leg (under the bridge)", lo), ("upper leg (over the bridge)", up) })
        foreach (bool hinted in new[] { false, true })
        {
            double worst = 0; string at = ""; int bad = 0, n = 0;
            for (double s = -60; s <= 60; s += 0.5)
                for (double lat = -t.width / 2 - 1; lat <= t.width / 2 + 1.001; lat += 1)
                    for (double yaw = -25; yaw <= 25.001; yaw += 5)
                    {
                        int i = ((c0 + (int)Math.Floor(s / t.ds)) % N + N) % N; double fr = s / t.ds - Math.Floor(s / t.ds); var p = t.pts[i]; var q = t.pts[(i + 1) % N];
                        double hd = Math.Atan2(p.ty, p.tx) + yaw * Math.PI / 180, ch = Math.Cos(hd), sh = Math.Sin(hd);
                        double cx = p.x + (q.x - p.x) * fr + p.nx * lat, cy = p.y + (q.y - p.y) * fr + p.ny * lat;
                        for (int w = -1; w < 4; w++)
                        {
                            double along = w < 0 ? 0 : w < 2 ? aw : -bw, side = w < 0 ? 0 : (w % 2 == 0 ? 1 : -1) * cfg.track / 2;
                            double x = cx + ch * along - sh * side, y = cy + sh * along + ch * side;
                            var nr = t.Nearest(x, y, c0); int leg = i;
                            double e = Math.Abs((hinted ? hf.SampleAlong(x, y, ch, sh, ref leg) : hf.SampleAlong(x, y, ch, sh)) - Own(nr.idx, x, y)); n++;
                            if (e > 0.25) bad++;
                            if (e > worst) { worst = e; at = $"{s:+0.0;-0.0} m along, lat {lat:+0;-0}, yaw {yaw:+0;-0} deg, wheel {w}"; }
                        }
                    }
            Console.WriteLine($"  scan {nm}, {(hinted ? "leg kept  " : "heading only")}: {bad} of {n} samples off their own road by > 0.25 m; worst {worst:F2} m{(worst > 0.25 ? $" ({at})" : "")}");
        }
    // an AI lap: wheel heights through the crossing, (a) the leg from the heading alone (skid marks), (b) with the
    // car's leg kept (the car model, the physics grade from the car's track index)
    var line = RacingLine.Compute(t, new CarConfig());
    bool verbose = Environment.GetEnvironmentVariable("BRIDGEV") == "1";
    foreach (bool hinted in new[] { false, true })
    {
        var ai = new AiDriver(t, line, new CarConfig(), new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.For(def));
        ai.Place(t.N - 30, line.off[t.N - 30]);
        double tt = 0; int st = 0, jumps = 0; double maxJump = 0, maxGrade = 0; var prev = new double[4]; var legs = new[] { -1, -1, -1, -1 }; bool have = false;
        Console.WriteLine($"  AI lap, {(hinted ? "leg kept (car model, physics grade)" : "leg from the heading only")}:");
        while (ai.lap < 2 && tt < 300)
        {
            if (st++ % 4 == 0) { ai.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, ai.car, ai.idx, ai.lateral, 1); ai.car.grade = hinted ? hf.GradeAlong(ai.car.x, ai.car.y, ai.car.heading, ai.idx) : hf.GradeAlong(ai.car.x, ai.car.y, ai.car.heading); }
            ai.car.Step(ai.LastInput, H); tt += H;
            var c = ai.car; double ch = Math.Cos(c.heading), sh = Math.Sin(c.heading);
            var wh = new double[4];
            for (int w = 0; w < 4; w++)
            {
                double along = w < 2 ? aw : -bw, side = (w % 2 == 0 ? 1 : -1) * cfg.track / 2, x = c.x + ch * along - sh * side, y = c.y + sh * along + ch * side;
                wh[w] = hinted ? hf.SampleAlong(x, y, ch, sh, ref legs[w]) : hf.SampleAlong(x, y, ch, sh);
            }
            double sep1 = Math.Abs(ai.idx - lo) * t.ds, sep2 = Math.Abs(ai.idx - up) * t.ds;
            bool near = Math.Min(sep1, t.length - sep1) < 40 || Math.Min(sep2, t.length - sep2) < 40;
            if (near) maxGrade = Math.Max(maxGrade, Math.Abs(c.grade));
            if (have)
                for (int w = 0; w < 4; w++)
                {
                    double j = Math.Abs(wh[w] - prev[w]); maxJump = Math.Max(maxJump, j);
                    if (j > 0.3) { jumps++; if (jumps <= 12) Console.WriteLine($"    JUMP t {tt:F3} s at {t.pts[ai.idx].s:F0} m lat {ai.lateral:+0.0;-0.0} wheel {w}: {prev[w]:F2} -> {wh[w]:F2} m"); }
                }
            if (near && (verbose || st % 24 == 0)) Console.WriteLine($"    t {tt,7:F3} s {t.pts[ai.idx].s,5:F0} m lat {ai.lateral,5:+0.0;-0.0} own {t.h[ai.idx],6:F2}  wheels FL {wh[0],6:F2} FR {wh[1],6:F2} RL {wh[2],6:F2} RR {wh[3],6:F2}  grade {c.grade * 100,5:F1}%");
            Array.Copy(wh, prev, 4); have = true;
        }
        Console.WriteLine($"    -> {jumps} wheel-height jumps > 0.3 m between ticks (biggest step {maxJump:F3} m), steepest grade at the crossing {maxGrade * 100:F1}%, lap {ai.lastLap:F2} s");
    }
    return;
}

// ---- raised kerbs: dotnet run -- kerbs ----
// Per circuit: the kerbed corners (tightest point within 40 m, R < 280 m), the raised kerb stretches (Track.KerbLift,
// chosen in CircuitDef.Layout), the lift profile across a raised kerb, and an AI lap with and without them (lap time,
// share of the time a tyre rides a raised kerb, highest lift seen).
// ---- split grip: dotnet run -- splitgrip ----
// Each side of an axle brakes and drives with its own grip (CarConfig.splitGrip). Hands off the wheel, the left-hand
// tyres on a slippery surface: how far the car turns (deg, + = left) with split grip off -> on. Braking pulls it to the
// grippy side, power to the slippery side. Then the same on an even road (must not change) and the cost per step.
if (args.Length > 0 && args[0] == "splitgrip")
{
    var surf = new (string name, SurfaceType t)[] { ("kerb", SurfaceType.Kerb), ("sausage", SurfaceType.SausageKerb), ("grass", SurfaceType.Grass), ("gravel", SurfaceType.Gravel) };
    double Run(int cls, bool split, SurfaceType left, bool brake, bool absOn, TcMode tc, double kmh, double secs, out double endKmh)
    {
        var cfg = CarConfig.ForClass(cls); cfg.splitGrip = split; cfg.abs = absOn; cfg.tc = tc; if (System.Environment.GetEnvironmentVariable("SG") is string sg) cfg.splitGain = double.Parse(sg, CultureInfo.InvariantCulture);
        var car = new FormulaCar(cfg) { vx = kmh / 3.6 };
        car.gear = 1; for (int g = 0; g < cfg.gearTopSpeeds.Length; g++) if (cfg.gearTopSpeeds[g] > kmh * 1.15) { car.gear = g + 1; break; }
        var dl = SurfaceTable.Get(left); var da = SurfaceTable.Get(SurfaceType.Asphalt);
        double h0 = car.heading;
        for (int i = 0; i < (int)(secs * 240); i++)
        {
            for (int w = 0; w < 4; w++) { var d = w % 2 == 0 ? dl : da; car.SetWheelSurface(w, w % 2 == 0 ? left : SurfaceType.Asphalt, d.mu, d.roll, d.bump); }
            car.Step(new CarInput(0, brake ? 0 : 1, brake ? 1 : 0), H);
            if (car.vx < 15) break;
        }
        endKmh = car.vx * 3.6;
        return (car.heading - h0) * 180 / Math.PI;
    }
    string[] cls = { "Premier", "Challenger", "Rookie" };
    foreach (int k in new[] { 0, 1, 2 })
    {
        Console.WriteLine($"{cls[k]}:");
        foreach (var (nm, t) in surf)
        {
            var parts = new List<string>();
            foreach (var (lab, brake, abs, tc, v, sec) in new[] { ("brake 200 ABS", true, true, TcMode.High, 200.0, 1.5), ("brake 200 no ABS", true, false, TcMode.High, 200.0, 1.5), ("power 100 TC High", false, true, TcMode.High, 100.0, 1.5), ("power 100 TC Off", false, true, TcMode.Off, 100.0, 1.5) })
            {
                double a0 = Run(k, false, t, brake, abs, tc, v, sec, out _), a1 = Run(k, true, t, brake, abs, tc, v, sec, out double ev);
                parts.Add($"{lab} {a0:+0.0;-0.0} -> {a1:+0.0;-0.0}");
            }
            Console.WriteLine($"  left tyres on {nm,-8}: {string.Join(" | ", parts)}");
        }
    }
    // even road: identical with the flag on or off
    bool same = true;
    foreach (int k in new[] { 0, 1, 2 })
        foreach (var (brake, tc) in new[] { (true, TcMode.High), (false, TcMode.Off) })
        {
            var c0 = CarConfig.ForClass(k); c0.splitGrip = false; var c1 = CarConfig.ForClass(k); c1.splitGrip = true;
            var a = new FormulaCar(c0) { vx = 50, gear = 4 }; var b = new FormulaCar(c1) { vx = 50, gear = 4 };
            for (int i = 0; i < 240 * 3; i++) { var inp = new CarInput(Math.Sin(i * 0.01) * 0.6, brake ? 0.3 : 1, brake ? 0.5 : 0); a.Step(inp, H); b.Step(inp, H); }
            if (a.x != b.x || a.y != b.y || a.heading != b.heading) same = false;
        }
    Console.WriteLine($"even road, split grip off vs on: {(same ? "identical" : "DIFFERENT")}");
    // guard: braking with two wheels on grass turns the car to the track, power turns it to the grass, a flat kerb only tugs
    double gB = Run(0, true, SurfaceType.Grass, true, true, TcMode.High, 200, 1.5, out _), gP = Run(0, true, SurfaceType.Grass, false, true, TcMode.High, 100, 1.5, out _);
    double kB = Run(0, true, SurfaceType.Kerb, true, true, TcMode.High, 200, 1.5, out _);
    bool okSplit = same && gB < -5 && gP > 5 && Math.Abs(kB) < 8;
    // cost: a car with one side on a kerb (the split runs every step), flag off vs on
    double Cost(bool split)
    {
        var cfg = CarConfig.ForClass(0); cfg.splitGrip = split; cfg.splitGain = 0; var car = new FormulaCar(cfg) { vx = 60, gear = 5 }; // gain 0: same path of the car, only the sum's cost differs
        var dk = SurfaceTable.Get(SurfaceType.Kerb); var da = SurfaceTable.Get(SurfaceType.Asphalt);
        var sw = System.Diagnostics.Stopwatch.StartNew(); int n = 0;
        while (sw.ElapsedMilliseconds < 800)
            for (int i = 0; i < 2400; i++, n++)
            {
                for (int w = 0; w < 4; w++) car.SetWheelSurface(w, w % 2 == 0 ? SurfaceType.Kerb : SurfaceType.Asphalt, w % 2 == 0 ? dk.mu : da.mu, 0, w % 2 == 0 ? dk.bump : 0);
                car.Step(new CarInput(Math.Sin(n * 0.002) * 0.3, (n / 2000) % 2 == 0 ? 1 : 0, (n / 2000) % 2 == 0 ? 0 : 0.6), H);
                if (car.vx < 30 || car.vx > 80) { car.vx = 60; car.vy = 0; car.r = 0; }
            }
        return sw.Elapsed.TotalMilliseconds * 1e6 / n;
    }
    Cost(false); Cost(true);
    double bOff = double.MaxValue, bOn = double.MaxValue;
    for (int q = 0; q < 5; q++) { bOff = Math.Min(bOff, Cost(false)); bOn = Math.Min(bOn, Cost(true)); }
    Console.WriteLine($"cost per car step, one side on a kerb (best of 5): off {bOff:F0} ns, on {bOn:F0} ns ({bOn - bOff:+0;-0} ns); on an even road it is skipped");
    Console.WriteLine($"splitgrip: {(okSplit ? "PASS" : "FAIL")} (Premier, hands off 1.5 s: grass braking {gB:+0.0;-0.0} deg, grass power {gP:+0.0;-0.0} deg, kerb braking {kB:+0.0;-0.0} deg)");
    if (!okSplit) System.Environment.Exit(1);
    return;
}

// ---- crests: dotnet run -- crests ---- vertical curvature of each circuit (from Track.h) at the racing line's speed:
// how much lighter (crest) or heavier (compression) the car gets, in g of load (v^2 x curvature / 9.81)
if (args.Length > 0 && args[0] == "crests")
{
    { // the car over a crest / through a dip whose vertical g at 250 km/h is gv: load and grip change, then braking 250 -> 100 km/h on it
        double loadExp = new CarConfig().loadExp; var parts = new List<string>(); bool okC = true;
        foreach (double gv in new[] { -0.5, -0.25, 0.5, 1.0 })
        {
            double v0 = 250 / 3.6, R = v0 * v0 / (9.81 * Math.Abs(gv)), sgn = Math.Sign(gv);
            double Load(bool on) { var car = new FormulaCar(new CarConfig { crestLoad = on }) { vx = v0, gear = 6 }; double s = 0;
                for (int i = 0; i < 240 * 2; i++) { car.grade = sgn * s / R; car.vx = v0; car.Step(new CarInput(0, 0.6, 0), H); s += car.vx * H; } return car.fzF + car.fzR; }
            double Brake(bool on) { var car = new FormulaCar(new CarConfig { crestLoad = on }) { vx = v0, gear = 6 }; double s = 0;
                for (int i = 0; i < 240; i++) { car.grade = 0; car.vx = v0; car.Step(new CarInput(0, 0.6, 0), H); }
                double s0 = 0; for (int i = 0; i < 240 * 2; i++) { car.grade = sgn * s0 / R + 0; car.Step(new CarInput(0, 0, 1), H); s0 += car.vx * H; if (car.vx < 100 / 3.6) break; } return s0; }
            double l0 = Load(false), l1 = Load(true), b0 = Brake(false), b1 = Brake(true);
            if (gv < 0 ? !(l1 < l0 * 0.97 && b1 > b0) : !(l1 > l0 * 1.03 && b1 < b0)) okC = false; // lighter and longer braking over a crest, the other way in a dip
            parts.Add($"{(gv < 0 ? "crest" : "dip")} {gv:+0.00;-0.00} g: load {(l1 / l0 - 1) * 100:+0;-0}%, grip {(Math.Pow(l1 / l0, loadExp) - 1) * 100:+0;-0}%, braking 250->100 {b0:F0} -> {b1:F0} m");
        }
        Console.WriteLine("Premier at 250 km/h (grade only; the brake test starts at the top of the hill): " + string.Join(" | ", parts));
        // a flat road (grade 0) is unchanged
        var f0 = new FormulaCar(new CarConfig { crestLoad = false }) { vx = 60, gear = 6 }; var f1 = new FormulaCar(new CarConfig { crestLoad = true }) { vx = 60, gear = 6 };
        for (int i = 0; i < 240 * 3; i++) { var inp = new CarInput(Math.Sin(i * 0.01) * 0.5, 0.8, i > 480 ? 0.6 : 0); f0.Step(inp, H); f1.Step(inp, H); }
        if (f0.x != f1.x || f0.y != f1.y || f0.heading != f1.heading) okC = false;
        if (args.Length > 1 && args[1] == "guard") { Console.WriteLine($"crests: {(okC ? "PASS" : "FAIL")} (lighter over a crest, heavier in a dip, flat road unchanged)"); if (!okC) System.Environment.Exit(1); return; }
    }
    foreach (var def in FormulaSim.Circuits.All)
    {
        var t = def.Build(); if (t.h == null) { Console.WriteLine($"{def.name}: flat"); continue; }
        var line = RacingLine.Compute(t, new CarConfig()); var line0 = RacingLine.Compute(t, new CarConfig { crestLoad = false }); int N = t.N; int w = Math.Max(1, (int)Math.Round(10 / t.ds));
        double lo = 0, hi = 0; double sLo = 0, sHi = 0, vLo = 0, vHi = 0; var big = new List<string>();
        for (int i = 0; i < N; i++)
        {
            double hp = t.h[(i + w) % N], hm = t.h[((i - w) % N + N) % N], h0 = t.h[i], d = w * t.ds;
            double k = (hp - 2 * h0 + hm) / (d * d); // 1/m, + = dip (compression), - = crest
            double v = line.speed[i], g = v * v * k / 9.81;
            if (g < lo) { lo = g; sLo = t.pts[i].s; vLo = v; }
            if (g > hi) { hi = g; sHi = t.pts[i].s; vHi = v; }
        }
        Console.WriteLine($"{def.name,-28} crest {lo:+0.00;-0.00} g at {sLo:F0} m ({vLo * 3.6:F0} km/h) | compression {hi:+0.00;-0.00} g at {sHi:F0} m ({vHi * 3.6:F0} km/h)");
        // an AI lap with crest load off / on (CarConfig.crestLoad): lap time, what the car felt (g of load from car.vCurv,
        // against the track's own curvature at the car's point), lowest front load
        int ci = Array.IndexOf(FormulaSim.Circuits.All, def); var hf = new HeightField(t);
        (double lap, double gLo, double gHi, double refLo, double refHi, double rms, int offs) Lap(bool on)
        {
            var cfg = new CarConfig { crestLoad = on }; var ln = on ? line : line0;
            var d = new AiDriver(t, ln, cfg, new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.For(FormulaSim.Circuits.At(ci)));
            d.Place(N - 30, ln.off[N - 30]); double tt = 0; int st = 0; double a = 0, b = 0, ra = 0, rb = 0, se = 0; int ne = 0, offs = 0; bool wasOff = false;
            while (d.lap < 3 && tt < 600)
            {
                if (st++ % 4 == 0) { d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, ln, d.car, d.idx, d.lateral, 1); d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); }
                d.car.Step(d.LastInput, H); tt += H;
                if (d.lap >= 1)
                {
                    double v2 = d.car.vx * d.car.vx / 9.81, g = v2 * d.car.vCurv;
                    int i = d.idx; double k = (t.h[(i + w) % N] - 2 * t.h[i] + t.h[((i - w) % N + N) % N]) / (w * t.ds * w * t.ds), rg = v2 * k;
                    a = Math.Min(a, g); b = Math.Max(b, g); ra = Math.Min(ra, rg); rb = Math.Max(rb, rg); if (on) { se += (g - rg) * (g - rg); ne++; }
                    bool off = Math.Abs(d.lateral) > t.HalfWidth(i) + 1; if (off && !wasOff) offs++; wasOff = off;
                }
            }
            return (d.lastLap, a, b, ra, rb, Math.Sqrt(se / Math.Max(1, ne)), offs);
        }
        var l0 = Lap(false); var l1 = Lap(true);
        Console.WriteLine($"    AI lap {l0.lap:F3} -> {l1.lap:F3} s ({l1.lap - l0.lap:+0.000;-0.000}), offs {l0.offs} -> {l1.offs}; felt {l1.gLo:+0.00;-0.00} .. {l1.gHi:+0.00;-0.00} g (track {l1.refLo:+0.00;-0.00} .. {l1.refHi:+0.00;-0.00} g, rms diff {l1.rms:F2} g)");
    }
    return;
}

if (args.Length > 0 && args[0] == "kerbs")
{
    var prof = FormulaSim.Circuits.ThunderHills.Build(); int pi = Array.FindIndex(prof.raiseL, r => r >= 1);
    Console.WriteLine($"lift across a raised kerb (left, full height), m from the road edge: " + string.Join(" ", new[] { -0.2, 0, 0.35, 0.7, 1.05, 1.4, 1.5 }.Select(u => $"{u:F2}:{prof.KerbLift(pi, prof.HalfWidth(pi) + u) * 100:F1}cm")));
    { // the car on it: the most steady cornering g at 150 km/h in a right-hander, the left (outside) tyres on a kerb lifted 0 / 2.5 / 5 cm
        var parts = new List<string>();
        foreach (double lift in new[] { 0.0, 0.025, 0.05 })
        {
            double best = 0, shake = 0;
            for (double stv = 0.05; stv <= 1.0; stv += 0.05)
            {
                var car = new FormulaCar(new CarConfig { tc = TcMode.High }) { vx = 150 / 3.6, gear = 5 }; double gs = 0, vb = 0; int n = 0; bool ok = true;
                for (int i = 0; i < 240 * 3; i++)
                {
                    for (int w = 0; w < 4; w++) car.SetWheelSurface(w, w % 2 == 0 ? SurfaceType.Kerb : SurfaceType.Asphalt, w % 2 == 0 ? 0.9 : 1, w % 2 == 0 ? 0.004 : 0, w % 2 == 0 ? 0.008 : 0);
                    car.wLift[0] = car.wLift[2] = lift;
                    double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                    car.Step(new CarInput(-stv, v < 150 / 3.6 ? 1.0 : 0.2, 0), H);
                    if (Math.Abs(Math.Atan2(car.vy, car.vx)) > 0.3) { ok = false; break; }
                    if (i > 240 * 2) { gs += Math.Abs(car.ay) / 9.81; vb += car.vib; n++; }
                }
                if (ok && n > 0 && gs / n > best) { best = gs / n; shake = vb / n; }
            }
            parts.Add($"{lift * 100:F1} cm: {best:F2} g, shake {shake:F2}");
        }
        Console.WriteLine($"most steady g at 150 km/h, the outside tyres on a kerb lifted: {string.Join(" | ", parts)}");
    }
    double sumDiff = 0;
    for (int ci = 0; ci < FormulaSim.Circuits.All.Length; ci++)
    {
        var def = FormulaSim.Circuits.All[ci]; var t = def.Build(); int N = t.N, W = (int)Math.Round(40 / t.ds);
        int kerbed = 0, slowMed = 0;
        for (int i = 0; i < N; i++)
        {
            double c = Math.Abs(t.pts[i].curv); if (c < 1.0 / 280) continue; bool peak = true;
            for (int k = -W; k <= W && peak; k++) { if (k == 0) continue; double c2 = Math.Abs(t.pts[((i + k) % N + N) % N].curv); if (c2 > c || (c2 == c && k < 0)) peak = false; }
            if (!peak) continue; kerbed++; if (1 / c >= CircuitDef.RaiseRmin && 1 / c <= CircuitDef.RaiseRmax) slowMed++;
        }
        var runs = new List<string>();
        if (t.raiseL != null)
            foreach (var (nm, a) in new[] { ("L", t.raiseL), ("R", t.raiseR) })
            {
                int start = Array.FindIndex(a, r => r <= 0); if (start < 0) start = 0;
                for (int q = 0; q < N; q++)
                {
                    int i = (start + q) % N; if (a[i] <= 0 || a[(i - 1 + N) % N] > 0) continue;
                    int j = i; while (a[(j + 1) % N] > 0) j = (j + 1) % N;
                    runs.Add($"{nm} {t.pts[i].s:F0}-{t.pts[j].s:F0}");
                }
            }
        // AI laps with and without the raised kerbs
        var line = RacingLine.Compute(t, new CarConfig());
        (double lap, double share, double top) Lap(bool raised)
        {
            var rl = t.raiseL; var rr = t.raiseR; if (!raised) { t.raiseL = null; t.raiseR = null; }
            var hf = t.h != null ? new HeightField(t) : null;
            var d = new AiDriver(t, line, new CarConfig(), new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.For(FormulaSim.Circuits.At(ci)));
            d.Place(N - 30, line.off[N - 30]); double tt = 0; int st = 0, on = 0, all = 0; double top = 0;
            while (d.lap < 3 && tt < 600)
            {
                if (st++ % 4 == 0) { d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); }
                d.car.Step(d.LastInput, H); tt += H;
                if (d.lap >= 1) { all++; double m = d.car.wLift.Max(); if (m > 0) on++; top = Math.Max(top, m); }
            }
            t.raiseL = rl; t.raiseR = rr;
            return (d.lastLap, (double)on / Math.Max(1, all), top);
        }
        var a1 = Lap(false); var a2 = Lap(true); sumDiff += Math.Abs(a2.lap - a1.lap);
        Console.WriteLine($"{def.name}: {kerbed} kerbed corners ({t.kerbCorners}), {slowMed} medium/slow, {t.raisedCorners} raised ({100.0 * t.raisedCorners / Math.Max(1, kerbed):F0}%); stretches (side, m from the line): {string.Join(", ", runs)}");
        Console.WriteLine($"    AI lap flat kerbs {a1.lap:F3} s, raised {a2.lap:F3} s ({a2.lap - a1.lap:+0.000;-0.000}); a tyre on a raised kerb {a2.share * 100:F1}% of the time, highest lift {a2.top * 100:F1} cm");
    }
    Console.WriteLine($"sum of |lap change| {sumDiff:F3} s");
    return;
}

// ---- sausage kerbs: dotnet run -- sausages ----
// Per circuit: the sausage stretches (Track.sausL / sausR, set in CircuitDef.Layout, drawn by WorldBuilder) and an
// AI lap with and without them (solo pace must not change: the AI keeps off them). Then the car with its inside
// tyres riding a sausage vs the astroturf behind the kerb: steadiest g at 100 km/h and the shake.
if (args.Length > 0 && args[0] == "sausages")
{
    { var t0 = FormulaSim.Circuits.All.Select(c => c.Build()).First(x => x.sausL != null); int si = Array.FindIndex(t0.sausL ?? new byte[0], b => b != 0); if (si < 0) si = Array.FindIndex(t0.sausR, b => b != 0);
      double e = t0.HalfWidth(si) + (t0.sausL[si] != 0 ? t0.kerbL[si] : t0.kerbR[si]); double sg = t0.sausL[si] != 0 ? 1 : -1;
      Console.WriteLine("across a sausage, m behind the kerb: " + string.Join(" ", new[] { 0.05, 0.12, 0.2, 0.37, 0.55, 0.62, 0.7 }.Select(u => $"{u:F2}:{t0.SurfaceAt(si, sg * (e + u))}/{(t0.SurfaceAt(si, sg * (e + u)) == SurfaceType.SausageKerb ? t0.SausageLift(si, sg * (e + u)) * 100 : 0):F1}cm"))); }
    var parts = new List<string>();
    foreach (var (nm, ty, lift) in new[] { ("astroturf", SurfaceType.Astroturf, 0.0), ("sausage", SurfaceType.SausageKerb, 0.107) })
    {
        double best = 0, shake = 0; var sd = SurfaceTable.Get(ty); var ad = SurfaceTable.Get(SurfaceType.Asphalt);
        for (double stv = 0.05; stv <= 1.0; stv += 0.05)
        {
            var car = new FormulaCar(new CarConfig { tc = TcMode.High }) { vx = 100 / 3.6, gear = 3 }; double gs = 0, vb = 0; int n = 0; bool ok = true;
            for (int i = 0; i < 240 * 3; i++)
            {
                for (int w = 0; w < 4; w++) { var d = w % 2 == 0 ? sd : ad; car.SetWheelSurface(w, w % 2 == 0 ? ty : SurfaceType.Asphalt, d.mu, d.roll, d.bump); }
                car.wLift[0] = car.wLift[2] = lift;
                double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
                car.Step(new CarInput(stv, v < 100 / 3.6 ? 1.0 : 0.2, 0), H); // a left-hander: the left (inside) tyres on it
                if (Math.Abs(Math.Atan2(car.vy, car.vx)) > 0.3) { ok = false; break; }
                if (i > 240 * 2) { gs += Math.Abs(car.ay) / 9.81; vb += car.vib; n++; }
            }
            if (ok && n > 0 && gs / n > best) { best = gs / n; shake = vb / n; }
        }
        parts.Add($"{nm}: {best:F2} g, shake {shake:F2}");
    }
    Console.WriteLine($"most steady g at 100 km/h, the inside tyres on: {string.Join(" | ", parts)}");
    double sumDiff = 0;
    for (int ci = 0; ci < FormulaSim.Circuits.All.Length; ci++)
    {
        var def = FormulaSim.Circuits.All[ci]; var t = def.Build(); int N = t.N;
        var runs = new List<string>();
        if (t.sausL != null)
            foreach (var (nm, a) in new[] { ("L", t.sausL), ("R", t.sausR) })
            {
                int start = Array.FindIndex(a, r => r == 0); if (start < 0) start = 0;
                for (int q = 0; q < N; q++)
                {
                    int i = (start + q) % N; if (a[i] == 0 || a[(i - 1 + N) % N] != 0) continue;
                    int j = i; while (a[(j + 1) % N] != 0) j = (j + 1) % N;
                    runs.Add($"{nm} {t.pts[i].s:F0}-{t.pts[j].s:F0}");
                }
            }
        var line = RacingLine.Compute(t, new CarConfig());
        (double lap, double share) Lap(bool on)
        {
            var sl = t.sausL; var sr = t.sausR; if (!on) { t.sausL = null; t.sausR = null; }
            var hf = t.h != null ? new HeightField(t) : null;
            var d = new AiDriver(t, line, new CarConfig(), new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 }, AiTuning.For(FormulaSim.Circuits.At(ci)));
            d.Place(N - 30, line.off[N - 30]); double tt = 0; int st = 0, hit = 0, all = 0;
            while (d.lap < 3 && tt < 600)
            {
                if (st++ % 4 == 0) { d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); }
                d.car.Step(d.LastInput, H); tt += H;
                if (d.lap >= 1) { all++; for (int w = 0; w < 4; w++) if (d.car.wType[w] == SurfaceType.SausageKerb) { hit++; break; } }
            }
            t.sausL = sl; t.sausR = sr;
            return (d.lastLap, (double)hit / Math.Max(1, all));
        }
        var a1 = Lap(false); var a2 = Lap(true); sumDiff += Math.Abs(a2.lap - a1.lap);
        Console.WriteLine($"{def.name}: {runs.Count} sausages: {string.Join(", ", runs)}");
        Console.WriteLine($"    AI lap without {a1.lap:F3} s, with {a2.lap:F3} s ({a2.lap - a1.lap:+0.000;-0.000}); a tyre on a sausage {a2.share * 100:F2}% of the time");
    }
    Console.WriteLine($"sum of |lap change| {sumDiff:F3} s");
    return;
}

// ---- damage check: dotnet run -- damage ----
// Steady corner at fixed steer and speed with and without damage: lateral g, yaw rate, aero balance (front wing
// damage must understeer = less yaw for the same steer); then a straight line with hands off to show the pull.
if (args.Length > 0 && args[0] == "damage")
{
    (double g, double yaw, double bal, double down, double drag) Corner(Action<FormulaCar> hurt, double kmh, double steer)
    {
        var car = new FormulaCar(new CarConfig { damage = true, fuel = false }) { vx = kmh / 3.6, gear = 6 };
        hurt(car);
        double v0 = kmh / 3.6, gs = 0, ys = 0; int n = 0;
        for (int i = 0; i < 240 * 6; i++)
        {
            double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
            car.Step(new CarInput(steer, Math.Clamp(0.5 + (v0 - v) * 0.5, 0, 1), Math.Clamp((v - v0) * 0.3, 0, 1)), H);
            if (i > 240 * 4) { gs += Math.Abs(car.ay) / 9.81; ys += Math.Abs(car.r); n++; }
        }
        return (gs / n, ys / n * 180 / Math.PI, car.aeroBalance, car.downforce, car.dragForce);
    }
    void Row(string name, Action<FormulaCar> hurt)
    {
        var c = Corner(hurt, 200, 0.10);
        // hands-off straight line at 250 km/h for 2 s: sideways drift
        var car = new FormulaCar(new CarConfig { damage = true, fuel = false }) { vx = 250 / 3.6, gear = 7 }; hurt(car);
        double y0 = car.y;
        for (int i = 0; i < 480; i++) car.Step(new CarInput(0, 0.8, 0), H);
        Console.WriteLine($"  {name,-30} 200 km/h, fixed steer: {c.g:F2} g, yaw {c.yaw:F2} deg/s, balance {c.bal * 100:F1}% front, downforce {c.down / 1000:F1} kN, drag {c.drag / 1000:F2} kN | hands off 2 s at 250: drift {car.y - y0:+0.00;-0.00} m (+ = left), grip left {car.DamageGrip(200 / 3.6) * 100:F0}%");
    }
    Console.WriteLine("Damage (cfg.damage = true):");
    Row("none", c => { });
    Row("front wing left endplate (0.4)", c => c.damage.wingFL = 0.4);
    Row("front wing both sides gone", c => { c.damage.wingFL = 1; c.damage.wingFR = 1; });
    Row("rear wing (1.0)", c => c.damage.wingRear = 1);
    Row("floor (0.5, ~50 points)", c => c.damage.floor = 0.5);
    Row("front-left suspension (1.0)", c => c.damage.suspFL = 1);
    Row("rear-right suspension (1.0)", c => c.damage.suspRR = 1);
    Row("puncture front-right", c => c.damage.punctFR = 1);
    // impacts: what a hit does
    var t = new FormulaCar(new CarConfig { damage = true });
    t.ApplyImpact(6, 2.6, 0.2); Console.WriteLine($"  impact 6 m/s nose (22 km/h): wing L {t.damage.wingFL:F2} R {t.damage.wingFR:F2}");
    t = new FormulaCar(new CarConfig { damage = true }); t.ApplyImpact(12, 1.0, 0.9, true);
    Console.WriteLine($"  wall 12 m/s front-left: wing L {t.damage.wingFL:F2}, susp FL {t.damage.suspFL:F2}, floor {t.damage.floor:F2}, flat {t.damage.Punctured}");
    return;
}

// ---- standstill check: dotnet run -- standstill [csv dir] ----
// The car at rest or creeping (0-3 km/h), throttle zero, brake on or off, the steering held / swept to full lock.
// A real car does not move or turn there (static friction holds it): only the front wheels turn. Prints how far
// the whole car moved and turned; with a directory, writes every step (position, yaw, velocities, wheel speed,
// slip angles, forces) to CSV. Then low-speed turning circles (5-15 km/h) as a check of the transition.
if (args.Length > 0 && args[0] == "standstill")
{
    var inv = CultureInfo.InvariantCulture;
    string csvDir = args.Length > 1 ? args[1] : null; if (csvDir != null) Directory.CreateDirectory(csvDir);
    // steering profiles over time (s): + = right
    var profiles = new (string name, Func<double, double> steer)[]
    {
        ("hold right", t => 1),
        ("hold left", t => -1),
        ("sweep R and back", t => t < 1.5 ? 1 : 0),
        ("saw L-R 1 Hz", t => Math.Sin(2 * Math.PI * t) > 0 ? 1 : -1),
    };
    double worstMove = 0, worstYaw = 0;
    foreach (var cls in new[] { 0, 1, 2 })
        foreach (var kmh in new[] { 0.0, 1.0, 3.0 })
            foreach (var brk in new[] { 0.0, 1.0 })
                foreach (var (pname, steer) in profiles)
                {
                    var car = new FormulaCar(CarConfig.ForClass(cls)) { vx = kmh / 3.6 };
                    double T = 4, x0 = car.x, y0 = car.y, maxVy = 0, maxR = 0, maxAy = 0, maxAF = 0, maxAR = 0, side = 0, yawAtStop = double.NaN;
                    // the brake is held 0.55 s (after 0.6 s at rest the brake pedal selects reverse, as designed), then released
                    StreamWriter w = csvDir != null && cls == 0 ? new StreamWriter(Path.Combine(csvDir, $"standstill_{kmh:F0}kmh_brake{brk:F0}_{pname.Replace(' ', '_')}.csv")) : null;
                    w?.WriteLine("t,x,y,heading_deg,vx,vy,r,delta_deg,steerIn,wR,alphaF_deg,alphaR_deg,ay,ax,Fy_total,useF,useR,reverse");
                    for (int i = 0; i < (int)(T / H); i++)
                    {
                        double t = i * H;
                        car.Step(new CarInput(steer(t), 0, t < 0.55 ? brk : 0), H);
                        // sideways = displacement across the car's starting heading (0): world y
                        maxVy = Math.Max(maxVy, Math.Abs(car.vy)); maxR = Math.Max(maxR, Math.Abs(car.r)); maxAy = Math.Max(maxAy, Math.Abs(car.ay));
                        maxAF = Math.Max(maxAF, Math.Abs(car.alphaF)); maxAR = Math.Max(maxAR, Math.Abs(car.alphaR));
                        if (double.IsNaN(yawAtStop) && Math.Abs(car.vx) < 0.01 && kmh > 0) yawAtStop = car.heading;
                        w?.WriteLine(string.Join(",", new[] { t, car.x, car.y, car.heading * 180 / Math.PI, car.vx, car.vy, car.r, car.delta * 180 / Math.PI, car.steerIn, car.wR, car.alphaF * 180 / Math.PI, car.alphaR * 180 / Math.PI, car.ay, car.ax, car.ay * car.massNow, car.useF, car.useR, car.reverse ? 1 : 0 }.Select(v => v.ToString("G6", inv))));
                    }
                    w?.Dispose();
                    side = car.y - y0;
                    double fwd = car.x - x0, yaw = car.heading * 180 / Math.PI;
                    // at rest: any movement is creep. Creeping in: the car may roll forward a little and turn by the steering
                    // geometry (kinematic arc); report sideways slip of the body (max |vy|) and the yaw after it stopped
                    double yawAfter = double.IsNaN(yawAtStop) ? double.NaN : (car.heading - yawAtStop) * 180 / Math.PI;
                    if (kmh == 0) { worstMove = Math.Max(worstMove, Math.Sqrt(fwd * fwd + side * side)); worstYaw = Math.Max(worstYaw, Math.Abs(yaw)); }
                    else if (!double.IsNaN(yawAfter)) worstYaw = Math.Max(worstYaw, Math.Abs(yawAfter));
                    Console.WriteLine($"  {CarConfig.ClassNames[cls],-9} {kmh,3:F0} km/h brake {brk:F0} {pname,-17}: fwd {fwd * 100,7:F1} cm, side {side * 100,7:F1} cm, yaw {yaw,6:F2} deg (after stop {yawAfter,6:F2}), max |vy| {maxVy,6:F3} m/s, |r| {maxR,6:F3} rad/s, |ay| {maxAy,5:F2} m/s2, |alphaF| {maxAF * 180 / Math.PI,5:F1}, |alphaR| {maxAR * 180 / Math.PI,5:F1} deg, end v {Math.Sqrt(car.vx * car.vx + car.vy * car.vy) * 100:F1} cm/s{(car.reverse ? " [reverse]" : "")}");
                }
    Console.WriteLine($"STANDSTILL worst: movement from rest {worstMove * 100:F2} cm, yaw {worstYaw:F3} deg");
    // a shove at low speed (a nudge from another car, a slow spin): the tyres must stop it like friction, without
    // springing back or ringing
    foreach (var (name, vx0, vy0, r0) in new[] { ("pushed sideways 1 m/s", 0.0, 1.0, 0.0), ("pushed sideways 3 m/s", 0.0, 3.0, 0.0), ("spinning 1 rad/s at rest", 0.0, 0.0, 1.0), ("2 m/s + 1.5 rad/s spin", 2.0, 0.0, 1.5) })
    {
        var car = new FormulaCar(new CarConfig()) { vx = vx0, vy = vy0, r = r0 };
        int flips = 0; double lastVy = vy0, tStop = double.NaN;
        for (int i = 0; i < 240 * 4; i++)
        {
            car.Step(new CarInput(0, 0, 0), H);
            if (Math.Sign(car.vy) != Math.Sign(lastVy) && Math.Abs(car.vy) > 0.01) { flips++; lastVy = car.vy; }
            if (double.IsNaN(tStop) && Math.Sqrt(car.vx * car.vx + car.vy * car.vy) < 0.02 && Math.Abs(car.r) < 0.01) tStop = i * H;
        }
        Console.WriteLine($"  {name,-25}: moved {Math.Sqrt(car.x * car.x + car.y * car.y) * 100,6:F1} cm, turned {car.heading * 180 / Math.PI,6:F2} deg, still after {tStop:F2} s, vy sign flips {flips}, end v {Math.Sqrt(car.vx * car.vx + car.vy * car.vy) * 100:F2} cm/s r {car.r:F4}");
    }
    // the transition: steady full-lock circles at walking to parking speeds (radius from v / r), held speed
    foreach (var kmh in new[] { 2.0, 5.0, 8.0, 10.0, 11.0, 12.0, 15.0, 20.0 })
    {
        var car = new FormulaCar(new CarConfig()) { vx = kmh / 3.6 };
        for (int i = 0; i < 240 * 4; i++) { double v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy); car.Step(new CarInput(1, Math.Clamp((kmh / 3.6 - v) * 0.8, 0, 1), Math.Clamp((v - kmh / 3.6) * 0.8, 0, 1)), H); }
        double sp = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
        Console.WriteLine($"  full lock right at {kmh,4:F0} km/h: radius {(Math.Abs(car.r) > 1e-6 ? sp / Math.Abs(car.r) : 0),7:F3} m, slip angle body {Math.Atan2(car.vy, car.vx) * 180 / Math.PI,7:F3} deg, alphaF {car.alphaF * 180 / Math.PI,7:F3} alphaR {car.alphaR * 180 / Math.PI,7:F3}, x {car.x:F4} y {car.y:F4}");
    }
    return;
}

// ---- race start check: dotnet run -- start [csv dir] ----
// (1) Grid hold: every grid slot of every circuit (the game's StartGrid layout, slope from the HeightField), the car
// held as GameManagerStart holds it (brake 1, throttle 0, ~8 s; rivals the same plus their reaction time) and with no
// input at all. A car must not move: prints the worst roll (cm), whether reverse got selected, the slope.
// (2) Launch: from rest (grid clutch ramp and a plain stop) and from a rolling stop, full and part throttle: speed
// and the drive force over time, so a dead gap ("power drops, then kicks in") shows as a dip in the acceleration.
if (args.Length > 0 && args[0] == "launchctl")
{
    // Adi, Dec 19: the revs held on the grid set the launch (LaunchControl.cs). Each car, TC level and easy driving: the
    // revs held at lights out, then the pedal floored (PEDAL=x: held at x). Distance after 3 s (m) and time to 100 km/h;
    // the band's launch must be the best, over it wheelspin, under it a bog, gentler with TC and easy.
    double LR = 0.35; float PED = float.Parse(Environment.GetEnvironmentVariable("PEDAL") ?? "1", CultureInfo.InvariantCulture);
    bool ok = true;
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (int mode in new[] { 0, 1, 2, 3 })
    {
        var tc = mode == 0 ? TcMode.Off : mode == 1 ? TcMode.Low : TcMode.High; bool easy = mode == 3;
        var sb = new System.Text.StringBuilder(); double best = 0, bestIn = 0, worstOut = 99;
        float h = LaunchControl.Half(tc, easy);
        foreach (float r in new[] { 0.2f, 0.4f, 0.55f, LaunchControl.Mid - h * 0.5f, LaunchControl.Mid, LaunchControl.Mid + h * 0.5f, 0.9f, 1.0f })
        {
            var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; c.tc = tc; c.fuel = false;
            var car = new FormulaCar(c); double t = 0, t100 = double.NaN, d3 = 0;
            var st = LaunchControl.Begin(r, tc, easy);
            while (t < 6)
            {
                float thr = LaunchControl.Throttle(st, (float)t, PED, out bool off);
                car.cfg.tc = off ? TcMode.Off : tc;
                double cl = t >= LR ? 1 : t / LR;
                car.Step(new CarInput(0, thr * cl, 0), H); t += H;
                if (t <= 3) d3 = car.x;
                if (double.IsNaN(t100) && car.vx >= 100 / 3.6) t100 = t;
            }
            bool inBand = Math.Abs(r - LaunchControl.Mid) <= h;
            if (inBand) bestIn = Math.Max(bestIn, d3); else worstOut = Math.Min(worstOut, 0); best = Math.Max(best, d3);
            sb.Append($" {r:F2}{(inBand ? "*" : " ")}{d3,5:F1}m {t100:F2}s |");
        }
        if (tc != TcMode.Off && bestIn < best - 0.05) ok = false; // TC Off: the pedal after lights out is the player's (the physics' own wheelspin decides)
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} {(easy ? "Easy   " : "TC " + tc),-7}{sb}");
    }
    Console.WriteLine(ok ? "launchctl: PASS (with TC Low / High and easy driving the band's launch is the best)" : "launchctl: FAIL (a launch outside the band beat the band)");
    return;
}

if (args.Length > 0 && args[0] == "launchband")
{
    // Adi, Dec 19 (launch control): a standing start, the throttle held at u from lights out (the game's launch clutch
    // ramp, 0.35 s). Time to 100 km/h and distance after 3 s for each car and TC level: where is the best launch?
    double LR = 0.35;
    foreach (int cls in new[] { 0, 1, 2 })
    foreach (var tc in new[] { TcMode.Off, TcMode.Low, TcMode.High })
    {
        var sb = new System.Text.StringBuilder();
        foreach (double u in new[] { 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1.0 })
        {
            var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; c.tc = tc; c.fuel = false;
            var car = new FormulaCar(c); double t = 0, t100 = double.NaN, d3 = 0, maxK = 0;
            while (t < 6)
            {
                double cl = t >= LR ? 1 : t / LR;
                car.Step(new CarInput(0, u * cl, 0), H); t += H;
                if (t <= 3) d3 = car.x;
                if (double.IsNaN(t100) && car.vx >= 100 / 3.6) t100 = t;
                if (t < 2 && car.vx > 1) maxK = Math.Max(maxK, (car.wR * c.wheelRadius - car.vx) / Math.Max(car.vx, 1));
            }
            sb.Append($" {u:F1}: {t100:F2}s {d3:F1}m k{maxK:F2} |");
        }
        Console.WriteLine($"  {CarConfig.ClassNames[cls],-15} TC {tc,-4}{sb}");
    }
    return;
}

if (args.Length > 0 && args[0] == "start")
{
    var inv = CultureInfo.InvariantCulture;
    string csvDir = args.Length > 1 ? args[1] : null; if (csvDir != null) Directory.CreateDirectory(csvDir);
    const double LaunchRamp = 0.35;
    double Clutch(double t) => t <= 0 ? 0 : t >= LaunchRamp ? 1 : t / LaunchRamp;
    // the game's slot pose (StartGrid.Pose; Offset = CircuitDef.gridOffset like Track.GridIndex)
    (double x, double y, double h) SlotPose(Track t, int k, bool useDef)
    {
        double side = 1; int n = Math.Min(t.N, (int)(1500 / t.ds));
        for (int i = 0; i < n; i++) { double c = t.pts[i].curv; if (Math.Abs(c) > 1.0 / 300) { side = c > 0 ? -1 : 1; break; } }
        double off = useDef && t.def != null ? t.def.gridOffset : 0;   // the game: StartGrid.Offset = 0 for now
        double s = t.length - off - k * 8 - 2.5, f = s / t.ds;
        int i0 = (int)Math.Floor(f); double a = f - i0; i0 = ((i0 % t.N) + t.N) % t.N; int i1 = (i0 + 1) % t.N;
        var p = t.pts[i0]; var q = t.pts[i1]; double lat = (k % 2 == 0 ? 1 : -1) * side * 2.5;
        return (p.x + (q.x - p.x) * a + (p.nx + (q.nx - p.nx) * a) * lat, p.y + (q.y - p.y) * a + (p.ny + (q.ny - p.ny) * a) * lat, Math.Atan2(p.ty + (q.ty - p.ty) * a, p.tx + (q.tx - p.tx) * a));
    }
    // (1) grid hold
    Console.WriteLine("Grid hold (8 s on the brakes as GameManagerStart holds the cars, then lights out):");
    double worstHold = 0, worstFree = 0, worstSlope = 0; int reverses = 0;
    var tracks = Circuits();
    for (int ti = 0; ti < tracks.Length; ti++)
    {
        var t = tracks[ti]; var hf = t.h != null || t.bank != null ? new HeightField(t) : null;
        double tHold = 0, tFree = 0, maxG = 0; int rev = 0; string worstSlot = "";
        for (int k = 0; k < 44; k++)
        {
            var (x, y, hd) = SlotPose(t, k % 22, k >= 22);
            double gr = hf != null ? hf.Grade(x, y, hd) : 0; maxG = Math.Max(maxG, Math.Abs(gr));
            foreach (var held in new[] { true, false })
            {
                var car = new FormulaCar(new CarConfig { fuelStart = 70 }) { x = x, y = y, heading = hd };
                bool sawRev = false; double maxV = 0;
                for (int i = 0; i < (int)(8.0 / H); i++)
                {
                    car.grade = hf != null ? hf.Grade(car.x, car.y, car.heading) : 0;
                    car.gridHold = held;
                    car.Step(held ? new CarInput(0, 0, 1) : new CarInput(0, 0, 0), H);
                    sawRev |= car.reverse; maxV = Math.Max(maxV, Math.Abs(car.vx));
                }
                double d = Math.Sqrt((car.x - x) * (car.x - x) + (car.y - y) * (car.y - y));
                if (held) { if (d > tHold) worstSlot = $"slot {k % 22}{(k >= 22 ? " (gridOffset)" : "")} grade {gr * 100:+0.00;-0.00}%: {d * 100:F1} cm max {maxV:F2} m/s"; tHold = Math.Max(tHold, d); if (sawRev) rev++; }
                else tFree = Math.Max(tFree, d);
            }
        }
        worstHold = Math.Max(worstHold, tHold); worstFree = Math.Max(worstFree, tFree); worstSlope = Math.Max(worstSlope, maxG); reverses += rev;
        Console.WriteLine($"  {FormulaSim.Circuits.All[ti].name,-14} grid slope up to {maxG * 100:F2}%: held on brakes worst {tHold * 100:F2} cm ({worstSlot}), reverse selected in {rev}/44 slots (game layout + CircuitDef.gridOffset layout); no input worst {tFree * 100:F1} cm");
    }
    // steep test: the brakes must hold on any slope the tyres can (static friction)
    foreach (var gr in new[] { 0.05, 0.10, 0.20, -0.10 })
    {
        var car = new FormulaCar(new CarConfig()) { grade = gr };
        for (int i = 0; i < (int)(6.0 / H); i++) { car.gridHold = true; car.Step(new CarInput(0, 0, 1), H); }
        var car2 = new FormulaCar(new CarConfig()) { grade = gr };
        for (int i = 0; i < (int)(6.0 / H); i++) car2.Step(new CarInput(0, 0, i * H < 0.5 ? 1 : 0), H);
        Console.WriteLine($"  slope {gr * 100,4:F0}%: brake held 6 s -> moved {car.x * 100:F2} cm; brake 0.5 s then released -> {car2.x * 100:F0} cm");
    }
    Console.WriteLine($"GRID worst: held {worstHold * 100:F2} cm, reverse selected {reverses}x, steepest grid slope {worstSlope * 100:F2}%");

    // (2) launch
    Console.WriteLine("Launch (flat, race fuel 70 kg):");
    void Launch(string name, TcMode tc, double thrSet, bool gridClutch, double startKmh, double brakeHold)
    {
        var car = new FormulaCar(new CarConfig { fuelStart = 70, tc = tc }) { vx = startKmh / 3.6 };
        if (startKmh > 0) { car.gear = 2; car.standingStart = false; }
        StreamWriter w = csvDir != null ? new StreamWriter(Path.Combine(csvDir, $"launch_{new string(name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray())}.csv")) : null;
        w?.WriteLine("t,kmh,wheel_kmh,kap,rpm,gear,boost,thr,fdrive,FxR,ax_g,ersKw,tc,reverse");
        double t = 0, tGo = double.NaN, t100 = double.NaN, minAx = 99, peakAx = 0, axPrev = 0; int dips = 0; double worstDrop = 0, dropAt = 0;
        var trace = new List<string>();
        bool going = false; double axMaxSoFar = 0, minAxMid = 99, kick = 0; var axHist = new Queue<double>();
        for (int i = 0; i < (int)(12.0 / H); i++, t += H)
        {
            // phase: brake to rest (rolling stop) or hold, then go
            double thr = 0, brk = 0;
            if (!going)
            {
                if (startKmh > 0 && car.vx > (brakeHold < 0 ? 5 / 3.6 : 0.4) && double.IsNaN(tGo)) brk = 1;
                else { if (double.IsNaN(tGo)) tGo = t + Math.Max(0, brakeHold); brk = t < tGo ? 1 : 0; if (t >= tGo) going = true; }
            }
            if (going)
            {
                double tg = t - tGo;
                thr = gridClutch ? thrSet * Clutch(tg) : thrSet;
            }
            car.Step(new CarInput(0, thr, brk), H);
            if (!going) continue;
            double tg2 = t - tGo, kmh = car.vx * 3.6, axg = car.ax / 9.81;
            if (double.IsNaN(t100) && kmh >= 100) t100 = tg2;
            // the acceleration should rise and then fall smoothly; a drop of more than 0.25 g below the best so far
            // before 100 km/h, that later recovers, is a power hole
            axHist.Enqueue(axg); if (axHist.Count > 24) axHist.Dequeue();   // 0.1 s window
            if (tg2 > 0.5 && kmh < 100) { kick = Math.Max(kick, axg - axHist.Min()); minAxMid = Math.Min(minAxMid, axg); }
            if (tg2 > 0.4 && kmh < 100) { axMaxSoFar = Math.Max(axMaxSoFar, axg); double drop = axMaxSoFar - axg; if (drop > worstDrop) { worstDrop = drop; dropAt = kmh; } }
            if (i % 12 == 0) w?.WriteLine(string.Join(",", new[] { tg2, kmh, car.wR * car.cfg.wheelRadius * 3.6, car.slipRatioR, car.rpm, car.gear, car.boost, thr, car.Fdrive, car.FxR, axg, car.ersKw, car.tcActive ? 1 : 0, car.reverse ? 1 : 0 }.Select(v => v.ToString("G5", inv))));
            if (Math.Abs(tg2 - Math.Round(tg2 / 0.25) * 0.25) < H / 2 && tg2 <= 3.01) trace.Add($"{kmh,3:F0}/{axg:F2}");
            if (tg2 > 6) break;
        }
        w?.Dispose();
        Console.WriteLine($"  {name,-34} 0-100 {t100,5:F2}s  min {minAxMid:F2} g, kick {kick:F2} g/0.1s | km/h/g every 0.25 s: {string.Join(" ", trace)}");
    }
    foreach (var tc in new[] { TcMode.Low, TcMode.High, TcMode.Off })
    {
        Launch($"grid clutch full TC {tc}", tc, 1.0, true, 0, 0.5);
        Launch($"stop then full TC {tc}", tc, 1.0, false, 0, 1.0);
    }
    Launch("stop then 60% TC Low", TcMode.Low, 0.6, false, 0, 1.0);
    Launch("stop then 30% TC Low", TcMode.Low, 0.3, false, 0, 1.0);
    Launch("stop (0.2 s) then full TC Low", TcMode.Low, 1.0, false, 0, 0.2);
    Launch("60 km/h, brake to rest, full", TcMode.Low, 1.0, false, 60, 0.3);
    Launch("60 km/h, brake to rest 2 s, full", TcMode.Low, 1.0, false, 60, 2.0);
    Launch("60 km/h, brake to rest, 50%", TcMode.Low, 0.5, false, 60, 0.3);
    Launch("60 km/h, brake to 5 km/h, full", TcMode.Low, 1.0, false, 60, -1);
    return;
}

// ---- AI trainer: dotnet run -- train ----
// Evolution search (cross-entropy method) over the controller gains. Every candidate drives full laps in the
// real physics; the score is the flying-lap time, and leaving the track disqualifies it.
// ---- physics lab: dotnet run -- lab <outdir> ----
// Standard vehicle-dynamics tests; writes CSV files that Tools/PhysicsCheck/plot_lab.py turns into charts.
if (args.Length > 0 && args[0] == "lab")
{
    string labDir = args.Length > 1 ? args[1] : "lab"; Directory.CreateDirectory(labDir);
    var inv = CultureInfo.InvariantCulture; const double g = 9.81, rho = 1.225;
    string F(double v) => v.ToString("G6", inv);
    var cfg = new CarConfig();
    // 1) tyre: lateral force coefficient vs slip angle at several loads (the Pacejka "magic formula")
    using (var w = new StreamWriter(Path.Combine(labDir, "tyre.csv")))
    {
        w.WriteLine("alpha_deg,load_ratio,mu_y");
        foreach (var lr in new[] { 0.5, 1.0, 2.0, 3.0 })
            for (double a = 0; a <= 15.001; a += 0.25)
                w.WriteLine($"{F(a)},{F(lr)},{F(cfg.mu * Math.Pow(lr, cfg.loadExp - 1) * FormulaCar.Magic(cfg, a * Math.PI / 180, lr))}");
    }
    // grip model as a formula: total tyre force available at speed v (both axles, straight line)
    double GripN(CarConfig c, double v)
    {
        double down = 0.5 * rho * v * v * c.clA, fz0F = c.mass * g * c.frontWeight, fz0R = c.mass * g * (1 - c.frontWeight);
        double fF = fz0F + down * c.aeroFront, fR = fz0R + down * (1 - c.aeroFront);
        return c.mu * (fz0F * Math.Pow(fF / fz0F, c.loadExp) + c.rearGrip * fz0R * Math.Pow(fR / fz0R, c.loadExp));
    }
    // 2) performance envelope vs speed: simulated and the formula
    using (var w = new StreamWriter(Path.Combine(labDir, "envelope.csv")))
    {
        w.WriteLine("kmh,kind,sim_g,formula_g");
        // braking from 345 km/h to rest, sampled every 5 km/h
        var bc = new FormulaCar(new CarConfig { tc = TcMode.High }) { vx = 345 / 3.6, gear = 8 }; double next = 335;
        for (int i = 0; i < 240 * 10 && bc.vx > 3; i++)
        {
            bc.Step(new CarInput(0, 0, 1), H);
            double k = bc.vx * 3.6;
            if (k <= next && i > 30) { double v = bc.vx; double fg = (Math.Min(GripN(bc.cfg, v), bc.cfg.brakeForce) + 0.5 * rho * v * v * bc.cfg.cdA + bc.cfg.rollRes * bc.cfg.mass * g) / bc.cfg.mass / g; w.WriteLine($"{F(k)},brake,{F(-bc.ax / g)},{F(fg)}"); next -= 5; }
        }
        // acceleration from rest, full throttle
        var ac = new FormulaCar(new CarConfig { tc = TcMode.High }); next = 5;
        for (int i = 0; i < 240 * 60; i++)
        {
            ac.Step(new CarInput(0, 1, 0), H);
            double k = ac.vx * 3.6;
            if (k >= next)
            {
                double v = ac.vx, p = 0;
                for (double rpm = ac.cfg.idleRpm; rpm <= ac.cfg.redline; rpm += 50) p = Math.Max(p, FormulaCar.TorqueAt(ac.cfg, rpm) * rpm * Math.PI / 30);
                double push = (p + (ac.ersEnergy > 0 ? FormulaCar.ErsPowerAt(ac.cfg, v) : 0)) * ac.cfg.driveEff / Math.Max(v, 1);
                double traction = GripN(ac.cfg, v) * (1 - ac.cfg.frontWeight) * 1.08;
                double cd = ac.aeroX > 0.5 ? ac.cfg.cdAX : ac.cfg.cdA;
                double fg = (Math.Min(push, traction) - 0.5 * rho * v * v * cd - ac.cfg.rollRes * ac.cfg.mass * g) / ac.cfg.mass / g;
                w.WriteLine($"{F(k)},accel,{F(ac.ax / g)},{F(fg)}"); next += 5;
            }
        }
        // steady cornering: highest lateral g held for 2 s at each speed
        for (int kmh = 60; kmh <= 320; kmh += 20)
        {
            double best = 0;
            for (double st = 0.04; st <= 1.0; st += 0.03)
            {
                var c2 = new FormulaCar(new CarConfig { tc = TcMode.High }) { vx = kmh / 3.6, gear = 5 };
                bool ok = true; double sum = 0; int n = 0;
                for (int i = 0; i < 240 * 3; i++)
                {
                    double sp = Math.Sqrt(c2.vx * c2.vx + c2.vy * c2.vy);
                    c2.Step(new CarInput(st, Math.Clamp(0.3 + (kmh / 3.6 - sp) * 0.5, 0, 1), 0), H);
                    if (Math.Abs(Math.Atan2(c2.vy, c2.vx)) > 0.25) { ok = false; break; }
                    if (i > 240 * 2) { sum += Math.Abs(c2.ay) / g; n++; }
                }
                if (ok && n > 0) best = Math.Max(best, sum / n);
            }
            double v = kmh / 3.6;
            w.WriteLine($"{kmh},corner,{F(best)},{F(GripN(cfg, v) / cfg.mass / g)}");
        }
    }
    // 3) handling: understeer gradient from a slow steering ramp at constant speed; step-steer yaw response
    using (var w = new StreamWriter(Path.Combine(labDir, "handling.csv")))
    {
        w.WriteLine("test,kmh,x,y");
        foreach (var kmh in new[] { 100, 200, 280 })
        {
            var c3 = new FormulaCar(new CarConfig { tc = TcMode.High }) { vx = kmh / 3.6, gear = 5 };
            double L = c3.cfg.wheelbase;
            for (int i = 0; i < 240 * 12; i++)
            {
                double st = Math.Min(1, i / (240.0 * 10)) * 0.9, sp = Math.Sqrt(c3.vx * c3.vx + c3.vy * c3.vy);
                c3.Step(new CarInput(st, Math.Clamp(0.3 + (kmh / 3.6 - sp) * 0.5, 0, 1), 0), H);
                if (Math.Abs(Math.Atan2(c3.vy, c3.vx)) > 0.2) break;
                if (i % 24 == 0 && Math.Abs(c3.ay) > 0.2)
                {
                    double R = sp * sp / Math.Abs(c3.ay), dAck = L / R;     // Ackermann angle: what a neutral car would need
                    w.WriteLine($"ramp,{kmh},{F(Math.Abs(c3.ay) / g)},{F((Math.Abs(c3.delta) - dAck) * 180 / Math.PI)}");
                }
            }
        }
        foreach (var kmh in new[] { 100, 200 })
        {
            var c4 = new FormulaCar(new CarConfig { tc = TcMode.High, steerSpeed = 1000 }) { vx = kmh / 3.6, gear = 5 };
            for (int i = 0; i < 240 * 2; i++)
            {
                double sp = Math.Sqrt(c4.vx * c4.vx + c4.vy * c4.vy);
                c4.Step(new CarInput(i >= 24 ? 0.12 : 0, Math.Clamp(0.3 + (kmh / 3.6 - sp) * 0.5, 0, 1), 0), H);
                if (i % 2 == 0) w.WriteLine($"step,{kmh},{F(i * H - 0.1)},{F(Math.Abs(c4.r) * 180 / Math.PI)}");
            }
        }
    }
    // 4) a flying lap and a 25-lap stint at Greenwood by the trained AI, against the ideal speed profile
    {
        var t = FormulaSim.Circuits.Greenwood.Build(); var line = RacingLine.Compute(t, new CarConfig());
        var ace = new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 };
        var d = new AiDriver(t, line, new CarConfig(), ace, AiTuning.For(FormulaSim.Circuits.At(2)));
        d.Place(t.N - 30, line.off[t.N - 30]);
        using var wl = new StreamWriter(Path.Combine(labDir, "lap.csv"));
        using var ws = new StreamWriter(Path.Combine(labDir, "stint.csv"));
        wl.WriteLine("s,kmh,ideal_kmh,throttle,brake,gear,lat_g,lon_g");
        ws.WriteLine("lap,time,tyre_f,tyre_r,wear_f,wear_r");
        double time = 0; int steps = 0, lastLap = 0; double sumTF = 0, sumTR = 0; int nT = 0;
        while (d.lap < 27 && time < 4000)
        {
            if (steps++ % 4 == 0) { d.Think(4 * H, time, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); }
            d.car.Step(d.LastInput, H); time += H;
            if (steps % 24 == 0) { sumTF += d.car.tyreTF; sumTR += d.car.tyreTR; nT++; }
            if (d.lap == 2 && steps % 12 == 0 && d.idx >= 0)
                wl.WriteLine($"{F(t.pts[d.idx].s)},{F(Math.Sqrt(d.car.vx * d.car.vx + d.car.vy * d.car.vy) * 3.6)},{F(line.speed[d.idx] * 3.6)},{F(d.car.throttle)},{F(d.car.brake)},{d.car.gear},{F(d.car.ay / g)},{F(d.car.ax / g)}");
            if (d.lap != lastLap)
            {
                if (lastLap >= 1 && !double.IsNaN(d.lastLap)) ws.WriteLine($"{lastLap},{F(d.lastLap)},{F(sumTF / Math.Max(1, nT))},{F(sumTR / Math.Max(1, nT))},{F(d.car.wearF)},{F(d.car.wearR)}");
                lastLap = d.lap; sumTF = sumTR = 0; nT = 0;
            }
        }
    }
    // 5) Marina corner speeds: real, coarse outline as published, outline with fitted corner shapes
    using (var w = new StreamWriter(Path.Combine(labDir, "corners.csv")))
    {
        var def = FormulaSim.Circuits.Marina; var real = def.realCorners;
        string[] names = { "T1", "T3", "T4", "T5", "T6", "T7", "T8", "T10", "T12", "T13", "T14", "T15", "T18" };
        var raw = Track.FromLonLat(def.lonlat, def.width, def.startAt, def.elev); var fit = def.Build();
        var lr = RacingLine.Compute(raw, new CarConfig(), 1.3, 0.97, 0.95); var lf = RacingLine.Compute(fit, new CarConfig(), 1.3, 0.97, 0.95);
        double Min(Track t, RacingLine l, double s0) { double mn = 1e9; for (int i = 0; i < t.N; i++) if (Math.Abs(t.pts[i].s - s0) < 45) mn = Math.Min(mn, l.speed[i]); return mn * 3.6; }
        w.WriteLine("corner,real,raw,fitted");
        for (int c = 0; c < real.GetLength(0); c++) w.WriteLine($"{names[c]},{F(real[c, 1])},{F(Min(raw, lr, real[c, 0]))},{F(Min(fit, lf, real[c, 0]))}");
        w.WriteLine($"LAP,{F(def.realPole)},{F(lr.lapTime)},{F(lf.lapTime)}");
    }
    Console.WriteLine("lab data written to " + labDir);
    return;
}

// ---- centre line radius and ideal speed every 20 m: dotnet run -- profile <circuit id> ----
if (args.Length > 1 && args[0] == "profile")
{
    var def = FormulaSim.Circuits.All.First(d => d.id == args[1]); var t = def.Build(); var line = RacingLine.Compute(t, new CarConfig(), 1.3, 0.97, 0.95);
    int step = (int)Math.Round(20 / t.ds);
    for (int i = 0; i < t.N; i += step)
        Console.WriteLine($"{t.pts[i].s,6:F0} m  radius {(Math.Abs(t.pts[i].curv) > 1e-5 ? 1 / t.pts[i].curv : 99999),8:F0}  line {(Math.Abs(line.curv[i]) > 1e-5 ? 1 / line.curv[i] : 99999),8:F0}  {line.speed[i] * 3.6,4:F0} km/h{(t.bank != null && t.bank[i] != 0 ? $"  bank {t.bank[i] * 180 / Math.PI:F1}" : "")}");
    return;
}

// ---- corner speed minima of the ideal lap: dotnet run -- corners [circuit id] ----
// Lists every local speed minimum (s, km/h) and, where the circuit has real corner speeds, the comparison.
if (args.Length > 0 && args[0] == "corners")
{
    var inv = CultureInfo.InvariantCulture;
    foreach (var def in FormulaSim.Circuits.All.Where(d => d.realPole > 0 && (args.Length < 2 || d.id == args[1])))
    {
        var ccf = new CarConfig(); // DF=0.6: downforce scaled (the in-game "Test: downforce" slider)
        if (Environment.GetEnvironmentVariable("DF") is string dfs) { double df = double.Parse(dfs, inv); ccf.clA *= df; ccf.clAX *= df; }
        var t = def.Build(); var line = RacingLine.Compute(t, ccf, 1.3, 0.97, 0.95);
        var mins = new List<string>(); int w = (int)Math.Round(40 / t.ds);
        for (int i = 0; i < t.N; i++)
        {
            double v = line.speed[i]; bool isMin = true;
            for (int j = -w; j <= w && isMin; j++) if (j != 0 && line.speed[((i + j) % t.N + t.N) % t.N] < v - 1e-9) isMin = false;
            if (isMin && line.speed[(i - 1 + t.N) % t.N] > v && v < line.speed.Max() - 3) mins.Add($"{t.pts[i].s:F0}:{v * 3.6:F0}");
        }
        Console.WriteLine($"{def.name} lap {line.lapTime:F2} (pole {def.realPole:F2}, {(line.lapTime / def.realPole - 1) * 100:+0.0;-0.0}%) minima s:km/h {string.Join(" ", mins)}");
        if (def.realCorners != null)
        {
            var rc = def.realCorners;
            for (int c = 0; c < rc.GetLength(0); c++)
            {
                double mn = 1e9, at = 0; double win = Math.Min(45, rc.GetLength(1) > 2 ? rc[c, 2] : 45);
                for (int i = 0; i < t.N; i++) if (Math.Abs(t.pts[i].s - rc[c, 0]) < win && line.speed[i] < mn) { mn = line.speed[i]; at = t.pts[i].s; }
                Console.WriteLine($"   corner at {rc[c, 0],5:F0}: real {rc[c, 1],3:F0}, ideal {mn * 3.6,3:F0} km/h at {at:F0} m ({(mn * 3.6 / rc[c, 1] - 1) * 100:+0;-0}%)");
            }
        }
    }
    return;
}

// ---- fit corner shapes to real corner speeds: dotnet run -- fitgeo [circuit id, default marina] ----
// For each corner in CircuitDef.realCorners {s, km/h [, reach m]} find the curvature window (Track.SmoothedCurvature)
// that makes the ideal lap's minimum speed there match the real one; writes the table back into Tracks/Circuits.cs.
if (args.Length > 0 && args[0] == "fitgeo")
{
    string fid = args.Length > 1 ? args[1] : "marina";
    var def = FormulaSim.Circuits.All.First(d => d.id == fid); var real = def.realCorners; int nc = real.GetLength(0);
    bool hasReach = real.GetLength(1) > 2; double sigMax = def.metric != null ? 120 : 24;
    var sig = new double[nc]; for (int c = 0; c < nc; c++) sig[c] = def.curveSigma;
    double[,] Table()
    {
        var f = new double[nc, hasReach ? 3 : 2];
        for (int c = 0; c < nc; c++) { f[c, 0] = real[c, 0]; f[c, 1] = sig[c]; if (hasReach) f[c, 2] = real[c, 2]; }
        return f;
    }
    Track Make() => def.metric != null ? Track.LocalFit(Track.Build(TrackDataTum.Centre(def.metric), def.width), Table())
                                       : Track.FromLonLat(def.lonlat, def.width, def.startAt, def.elev, def.curveSigma, Table());
    double maxMove = args.Length > 2 ? double.Parse(args[2], CultureInfo.InvariantCulture) : 5;   // m, how far a corner may move
    var rawT = def.metric != null ? Track.Build(TrackDataTum.Centre(def.metric), def.width) : null;
    double[] moved = new double[nc]; Track loose = null;
    double[] Ratios()
    {
        var t = Make();
        if (def.metric != null && def.elev != null) t.SetElevation(def.elev);
        if (def.bank != null) t.SetBanking(def.bank);
        var line = RacingLine.Compute(t, new CarConfig(), 1.3, 0.97, 0.95);
        var r = new double[nc];
        for (int c = 0; c < nc; c++)
        {
            double mn = 1e9, win = Math.Min(45, hasReach ? real[c, 2] : 45);
            for (int i = 0; i < t.N; i++) if (Math.Abs(t.pts[i].s - real[c, 0]) < win) mn = Math.Min(mn, line.speed[i]);
            r[c] = mn * 3.6 / real[c, 1];
            // the TUM centre lines are measured: the fitted bend may not wander more than maxMove from them
            moved[c] = 0;
            if (rawT != null)
            {
                if (c == 0) loose = Track.LocalFit(rawT, Table(), false); // movement is measured before the lap is scaled back to length
                double span = (hasReach ? real[c, 2] : 60) + 3 * sig[c];
                for (int i = 0; i < loose.N; i++) if (Math.Abs(loose.pts[i].s - real[c, 0]) <= span) moved[c] = Math.Max(moved[c], rawT.Nearest(loose.pts[i].x, loose.pts[i].y).dist);
            }
        }
        return r;
    }
    for (int pass = 0; pass < 3; pass++)
        for (int c = 0; c < nc; c++)
        {
            double lo = 0, hi = sigMax;
            for (int it = 0; it < 8; it++) { sig[c] = (lo + hi) / 2; if (Ratios()[c] < 1 && moved[c] <= maxMove) lo = sig[c]; else hi = sig[c]; }
            sig[c] = lo;
            if (sig[c] < 0.5) sig[c] = 0;
        }
    var rr = Ratios(); double se = 0; foreach (var x in rr) se += Math.Log(x) * Math.Log(x);
    Console.WriteLine($"fitted: RMS corner speed error {Math.Sqrt(se / nc) * 100:F1}%; ratios {string.Join(" ", rr.Select(x => x.ToString("F2", CultureInfo.InvariantCulture)))}");
    if (rawT != null) Console.WriteLine($"moved (m): {string.Join(" ", moved.Select(x => x.ToString("F1", CultureInfo.InvariantCulture)))}");
    if (def.metric != null)
    {
        // how far the fitted centre line moved away from the measured one (nearest-point distance)
        var raw = rawT; var fit = Make();
        double mv = 0, mvAt = 0;
        foreach (var p in fit.pts) { var n = raw.Nearest(p.x, p.y); if (n.dist > mv) { mv = n.dist; mvAt = p.s; } }
        Console.WriteLine($"length {raw.length:F0} -> {fit.length:F0} m; centre line moved at most {mv:F1} m (at {mvAt:F0} m)");
    }
    string rows = string.Join(", ", Enumerable.Range(0, nc).Select(c => "{ " + real[c, 0].ToString(CultureInfo.InvariantCulture) + ", " + sig[c].ToString("F1", CultureInfo.InvariantCulture)
        + (hasReach ? ", " + real[c, 2].ToString(CultureInfo.InvariantCulture) : "") + " }"));
    var path = Path.Combine(AppContext.BaseDirectory.Split("/bin/")[0], "../../Assets/Scripts/Tracks/Circuits.cs");
    var src = File.ReadAllText(path); string marker = "/*CURVEFIT:" + fid + "*/";
    int b = src.IndexOf(marker);
    if (b < 0) Console.WriteLine($"no {marker} marker in Tracks/Circuits.cs; table not written");
    else
    {
        int a = src.LastIndexOf("new double[,]", b), close = src.LastIndexOf('}', b);
        File.WriteAllText(path, src[..a] + "new double[,] { " + rows + " }" + src[(close + 1)..]);
    }
    Console.WriteLine("curveFit = { " + rows + " }");
    return;
}

if (args.Length > 0 && args[0] == "train")
{
    var ace = new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 };
    double Eval(Track t, RacingLine line, double[] p, out double worstLat)
    {
        worstLat = 0;
        var d = new AiDriver(t, line, new CarConfig(), ace, AiTuning.From(p));
        var hf = t.h != null ? new HeightField(t) : null;
        d.Place(t.N - 30, line.off[t.N - 30]);
        double time = 0, limit = t.width / 2 + 0.3; int steps = 0;
        while (time < 400)
        {
            if (steps++ % 4 == 0)
            {
                d.Think(4 * H, time, null, null, -1, 0);
                if (d.recovered) return 5000 - d.progress * 1000;
                if (time > 3) worstLat = Math.Max(worstLat, Math.Abs(d.lateral));
                if (Math.Abs(d.lateral) > limit) return 5000 - d.progress * 1000;
                if (d.lap >= 3) return d.lastLap;
            }
            if (steps % 4 == 1) WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1);
            if (hf != null && steps % 4 == 1) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx);
            d.car.Step(d.LastInput, H); time += H;
        }
        return 6000;
    }
    double[] lo = { 2, 0.05, 0.0, 0.1, 0.1, 0.70, 0.60 }, hi = { 12, 0.5, 0.4, 1.5, 1.5, 1.05, 1.0 };
    var result = new List<double[]>(); var tracks = Circuits(); var swAll = System.Diagnostics.Stopwatch.StartNew(); long laps = 0;
    // dotnet run -- train <circuit id>: retrain only that circuit, keep the others' gains
    string only = args.Length > 1 ? args[1] : null;
    for (int ti = 0; ti < tracks.Length; ti++)
    {
        if (only != null && FormulaSim.Circuits.All[ti].id != only) { result.Add(null); continue; }   // not retrained: its gains are left as they are in Circuits.cs
        var t = tracks[ti]; var line = RacingLine.Compute(t, new CarConfig());
        var rnd = new Random(42 + ti);
        double[] mean = new AiTuning().ToArray(), sig = { 1.5, 0.06, 0.05, 0.15, 0.15, 0.05, 0.06 };
        double[] best = mean; double bestCost = double.MaxValue;
        const int Pop = 40, Elite = 8, Gens = 16;
        for (int gen = 0; gen < Gens; gen++)
        {
            var pop = new double[Pop][]; var cost = new double[Pop];
            for (int k = 0; k < Pop; k++)
            {
                pop[k] = new double[mean.Length];
                for (int j = 0; j < mean.Length; j++)
                {
                    double u1 = 1 - rnd.NextDouble(), u2 = rnd.NextDouble(), n = Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
                    pop[k][j] = Math.Clamp(k == 0 ? mean[j] : mean[j] + sig[j] * n, lo[j], hi[j]);
                }
            }
            Parallel.For(0, Pop, k => { cost[k] = Eval(t, line, pop[k], out _); });
            laps += Pop * 3;
            var order = Enumerable.Range(0, Pop).OrderBy(k => cost[k]).ToArray();
            if (cost[order[0]] < bestCost) { bestCost = cost[order[0]]; best = pop[order[0]]; }
            for (int j = 0; j < mean.Length; j++)
            {
                double m = 0; for (int e = 0; e < Elite; e++) m += pop[order[e]][j]; m /= Elite;
                double var = 0; for (int e = 0; e < Elite; e++) var += (pop[order[e]][j] - m) * (pop[order[e]][j] - m);
                mean[j] = m; sig[j] = Math.Max(Math.Sqrt(var / Elite), sig[j] * 0.35);
            }
            Console.WriteLine($"{CircuitNames[ti]} gen {gen + 1}: best lap {(bestCost < 1000 ? bestCost.ToString("F2") + " s" : "off track")}");
        }
        // back off a little from the knife edge so the gains also hold up in traffic (3 % of grip: with turbo lag and
        // tyre relaxation in the car, 1.5 % left about twice as many resets in the race test)
        best = (double[])best.Clone(); best[5] *= 0.97; best[6] *= 0.97;
        double lapT = Eval(t, line, best, out double wl);
        Console.WriteLine($"{CircuitNames[ti]}: trained lap {lapT:F2} s (max {wl:F2} m from the centre, track half-width {t.width / 2:F1}) gains {string.Join(", ", best.Select(b => b.ToString("F3", CultureInfo.InvariantCulture)))}");
        result.Add(best);
    }
    Console.WriteLine($"Training: {laps} laps driven in {swAll.Elapsed.TotalSeconds:F0} s");
    // Each circuit's gains are the array after its /*AI id*/ mark in Tracks/Circuits.cs (structure step 4): found by id,
    // never by place. Only the circuits trained in this run are written; all or nothing.
    var path = Path.Combine(AppContext.BaseDirectory.Split("/bin/")[0], "../../Assets/Scripts/Tracks/Circuits.cs");
    var src = File.ReadAllText(path);
    for (int ti = 0; ti < result.Count; ti++)
    {
        if (result[ti] == null) continue;
        string id = FormulaSim.Circuits.All[ti].id, mark = "/*AI " + id + "*/ new[] {";
        int a = src.IndexOf(mark), b = a < 0 ? -1 : src.IndexOf('}', a);
        if (a < 0 || b < 0 || src.IndexOf(mark, a + 1) >= 0) { Console.WriteLine($"train: Circuits.cs has no single /*AI {id}*/ array; nothing written"); System.Environment.Exit(1); }
        src = src[..(a + mark.Length)] + " " + string.Join(", ", result[ti].Select(x => x.ToString("F3", CultureInfo.InvariantCulture))) + " " + src[b..];
    }
    File.WriteAllText(path, src);
    return;
}

// ---- diagnostics: dotnet run -- curv <id> <from m> <to m>: raw vs fitted centre-line curvature, line, speeds ----
if (args.Length > 3 && args[0] == "curv")
{
    var inv = CultureInfo.InvariantCulture;
    int ti = Array.FindIndex(FormulaSim.Circuits.All, d => d.id == args[1]); var def = FormulaSim.Circuits.All[ti];
    double s0 = double.Parse(args[2], inv), s1 = double.Parse(args[3], inv);
    var t = def.Build(); var rawT = def.metric != null ? Track.Build(TrackDataTum.Centre(def.metric), TrackDataTum.MeanWidth(def.metric)) : t;
    var line = RacingLine.Compute(t, new CarConfig());
    var tu = AiTuning.For(FormulaSim.Circuits.At(ti)); var ai = (double[])line.SpeedProfile(new CarConfig(), tu.grip, tu.brakeUse).Clone(); line = RacingLine.Compute(t, new CarConfig());
    for (int i = 0; i < t.N; i++) if (t.pts[i].s >= s0 && t.pts[i].s <= s1 && i % 2 == 0)
        Console.WriteLine($"{t.pts[i].s,6:F0}  raw k {rawT.pts[Math.Min(i, rawT.N - 1)].curv * 1000,7:F2}  fit k {t.pts[i].curv * 1000,7:F2}  line k {line.curv[i] * 1000,7:F2}  off {line.off[i],5:F1}  ai {ai[i] * 3.6,4:F0}");
    return;
}

// ---- diagnostics: dotnet run -- kinks [id]: curvature spikes the corner fit leaves at the edges of its windows ----
if (args.Length > 0 && args[0] == "kinks")
{
    foreach (var def in FormulaSim.Circuits.All.Where(d => d.metric != null && d.curveFit != null && (args.Length < 2 || d.id == args[1])))
    {
        var t = def.Build(); var raw = Track.Build(TrackDataTum.Centre(def.metric), TrackDataTum.MeanWidth(def.metric)); var f = def.curveFit;
        var outp = new List<string>();
        for (int c = 0; c < f.GetLength(0); c++)
            foreach (var edge in new[] { f[c, 0] - f[c, 2], f[c, 0] + f[c, 2] })
            {
                // the fitted bend's peak |k| within 20 m of the edge, against the smoothest of the two neighbours 20-40 m away
                double pk = 0, at = 0, nb = 1e9;
                for (int i = 0; i < t.N; i++)
                {
                    double d = t.pts[i].s - edge, k = Math.Abs(t.pts[i].curv);
                    if (Math.Abs(d) <= 20 && k > pk) { pk = k; at = t.pts[i].s; }
                }
                double l = 0, r = 0;
                for (int i = 0; i < t.N; i++) { double d = t.pts[i].s - at; if (d >= -40 && d <= -20) l = Math.Max(l, Math.Abs(t.pts[i].curv)); if (d >= 20 && d <= 40) r = Math.Max(r, Math.Abs(t.pts[i].curv)); }
                nb = Math.Max(l, r);
                if (pk > 1.0 / 400 && pk > 1.2 * nb) outp.Add($"{at:F0} m (edge of {f[c, 0]}): R {1 / pk:F0} m vs {1 / Math.Max(1e-6, nb):F0} m around");
            }
        // how much of the lap the racing line spends pressed against its limit (where any traffic offset hits the aim clamp)
        double AtEdge(Track tt) { var l = RacingLine.Build(tt); double lim = tt.width / 2 - 1.3; return 100.0 * l.off.Count(o => Math.Abs(o) > lim - 0.05) / tt.N; }
        Console.WriteLine($"{def.name}: line at its limit {AtEdge(raw):F0}% of the lap unfitted, {AtEdge(t):F0}% fitted; {(outp.Count == 0 ? "no edge kinks" : string.Join("; ", outp))}");
    }
    return;
}

// ---- diagnostics: dotnet run -- trace <id>: the race test on one circuit; for every reset, the car's state from
// about 0.5 s before it started to slide (body slip over 5 deg) until shortly after ("ofs" = its traffic offset) ----
if (args.Length > 1 && args[0] == "trace")
{
    int ti = Array.FindIndex(FormulaSim.Circuits.All, d => d.id == args[1]);
    var t = FormulaSim.Circuits.All[ti].Build(); var line = RacingLine.Compute(t, new CarConfig());
    var ds = new List<AiDriver>(); int n = DriverProfile.Grid.Length; var hf = t.h != null ? new HeightField(t) : null;
    for (int k = 0; k < n; k++) { var d = new AiDriver(t, line, new CarConfig(), DriverProfile.Grid[k], AiTuning.For(FormulaSim.Circuits.At(ti)), 1, k + 1); d.Place(t.GridIndex(k), (k % 2 == 0 ? 1 : -1) * 1.8); ds.Add(d); } // the game's grid (CircuitDef.gridOffset)
    var hist = new List<string>[n]; for (int k = 0; k < n; k++) hist[k] = new List<string>();
    double time = 0; int steps = 0;
    while (time < 6 * 130 && ds.Min(d => d.lap) < 5)
    {
        if (steps++ % 4 == 0)
            for (int k = 0; k < n; k++)
            {
                var d = ds[k]; var c = d.car;
                double vb = Math.Sqrt(c.vx * c.vx + c.vy * c.vy), slip = Math.Atan2(c.vy, Math.Max(0.1, c.vx)) * 180 / Math.PI;
                d.Think(4 * H, time, ds, null, -1, 0);
                if (d.idx >= 0) { hist[k].Add($"      {time,6:F2}s yaw {c.r,5:F2} delta {c.delta * 180 / Math.PI,5:F1} lock {c.lockAngle * 180 / Math.PI,4:F1} s {t.pts[d.idx].s,5:F0} v {vb * 3.6,4:F0} tgt {d.target * 3.6,4:F0} line {line.speed[d.idx] * 3.6,4:F0} lat {d.lateral,5:F1} lineoff {line.off[d.idx] + d.offset,5:F1} ofs {d.offset,5:F1} slip {slip,5:F1} steer {d.LastInput.steer,5:F2} thr {d.LastInput.throttle:F2} brk {d.LastInput.brake:F2} lap {d.lap} grip {c.gripF:F3}/{c.gripR:F3} T {c.tyreTF:F0}/{c.tyreTR:F0} brakeT {c.brakeTF:F0}/{c.brakeTR:F0} bias {c.biasNow:F2}"); if (hist[k].Count > 300) hist[k].RemoveAt(0); }
                if (d.recovered) { Console.WriteLine($"RESET {d.who.name} (pace {d.who.pace:F2}) at {t.pts[d.idx].s:F0} m, t {time:F1}"); { int on = hist[k].FindIndex(h => { var w = h.Split("slip")[1].Trim().Split(' ')[0]; return Math.Abs(double.Parse(w, CultureInfo.InvariantCulture)) > 5; }); if (on < 0) on = hist[k].Count - 1; for (int q = Math.Max(0, on - 30); q < Math.Min(hist[k].Count, on + 12); q += 2) Console.WriteLine(hist[k][q]); } hist[k].Clear(); }
            }
        if (steps % 4 == 1) for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) Traffic.Collide(ds[i].car, ds[j].car);
        foreach (var d in ds) { if (steps % 4 == 1) WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null && steps % 4 == 1) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); d.car.Step(d.LastInput, H); }
        time += H;
    }
    return;
}

// ---- energy / brakes / tyres audit of the trained AI's flying lap: dotnet run -- audit [circuit ids] ----
// ERS deployed and harvested (by source), seconds flat out on an empty battery, end-of-straight speeds (peak on the
// straight / speed at the brake point), peak braking g, peak brake temperatures, average tyre temperatures.
if (args.Length > 0 && args[0] == "audit")
{
    var ids = args.Length > 1 ? args.Skip(1).ToArray() : new[] { "marina", "greenwood", "parkside" };
    {   // no ABS from 200 km/h: which axle locks first as the brake balance moves forward
        var outp = new List<string>();
        for (double bb = 0.50; bb <= 0.645; bb += 0.02)
        {
            string first = "none"; double atV = 0;
            for (double pedal = 0.2; pedal <= 1.001 && first == "none"; pedal += 0.02)
            {
                var b2 = new FormulaCar(new CarConfig { tc = TcMode.High, abs = false, brakeBias = bb }) { vx = 200 / 3.6, gear = 6 }; int n = 0;
                while (b2.vx > 15 && n++ < 240 * 6) { b2.Step(new CarInput(0, 0, pedal), H); if (b2.lockR) { first = "R"; atV = b2.vx * 3.6; break; } if (b2.lockF) { first = "F"; atV = b2.vx * 3.6; break; } }
            }
            outp.Add($"{bb * 100:F0}%:{first}@{atV:F0}");
        }
        Console.WriteLine("  first lock (no ABS, 200 km/h, pedal raised): " + string.Join(" ", outp));
    }
    foreach (var e0 in new[] { 4e6, 2e6, 1e6, 0 })
    {   // flat out from 250 km/h on a straight: distance to 300 / 320 / 330 / 340 km/h with this much in the battery
        var c = new FormulaCar(new CarConfig { tc = TcMode.High }) { vx = 250 / 3.6, gear = 6, ersEnergy = e0, deployMap = 2 }; double x0 = c.x, tt = 0; var marks = new List<string>(); double nx = 300;
        while (tt < 40 && nx <= 340) { c.Step(new CarInput(0, 1, 0), H); tt += H; if (c.vx * 3.6 >= nx) { marks.Add($"{nx:F0}:{c.x - x0:F0}m"); nx += nx < 320 ? 20 : 10; } }
        Console.WriteLine($"  from 250 km/h with {e0 / 1e6:F0} MJ: {string.Join(" ", marks)}; after {tt:F0} s {c.vx * 3.6:F0} km/h, {c.x - x0:F0} m, battery {c.ersEnergy / 1e6:F2} MJ");
    }
    foreach (var id in ids)
    {
        int ti = Array.FindIndex(FormulaSim.Circuits.All, d => d.id == id); if (ti < 0) continue;
        var t = FormulaSim.Circuits.All[ti].Build(); var line = RacingLine.Compute(t, new CarConfig());
        var ace = new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 };
        var tuA = AiTuning.For(FormulaSim.Circuits.At(ti)); if (Environment.GetEnvironmentVariable("AUDITBRAKE") != null) tuA.brakeUse = double.Parse(Environment.GetEnvironmentVariable("AUDITBRAKE"), CultureInfo.InvariantCulture);
        var d = new AiDriver(t, line, new CarConfig(), ace, tuA); var hf = t.h != null ? new HeightField(t) : null;
        d.Place(t.N - 30, line.off[t.N - 30]);
        double time = 0; int steps = 0; double dep = 0, hB = 0, hC = 0, hL = 0, hP = 0, flat = 0, empty = 0, peakG = 0, bF = 0, bR = 0, tF = 0, tR = 0, nT = 0, bot = 0, eMin = 9e9;
        var ends = new List<string>(); double vPk = 0; bool onStraight = false; double flatT = 0;
        while (d.lap < 3 && time < 600)
        {
            if (steps++ % 4 == 0) { d.Think(4 * H, time, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); }
            var c = d.car; c.Step(d.LastInput, H); time += H;
            if (d.lap != 2) continue;
            double v = Math.Sqrt(c.vx * c.vx + c.vy * c.vy) * 3.6, kw = c.ersKw;
            if (Environment.GetEnvironmentVariable("AUDITTRACE") == "1" && steps % (c.brake > 0 ? 12 : 60) == 0) Console.WriteLine($"   {t.pts[Math.Max(0, d.idx)].s,5:F0} m {v,4:F0} km/h tgt {d.target * 3.6,4:F0} thr {c.throttle:F2} brk {c.brake:F2} g{c.gear} rpm {c.rpm,6:F0} aero {c.aeroX:F1} ers {kw,5:F0} kW batt {c.ersEnergy / 1e6:F2} map {c.deployMap:F2} ax {c.ax / 9.81,5:F2}");
            if (kw > 0) dep += kw * 1000 * H; else if (kw < 0) { double j = -kw * 1000 * H; if (c.brake > 0) hB += j; else if (c.throttle > 0.9) hC += j; else if (c.throttle < 0.05) hL += j; else hP += j; }
            if (c.throttle > 0.95) { flat += H; if (c.ersEnergy <= 1) empty += H; flatT += H; }
            if (c.brake < 0.3) { vPk = Math.Max(vPk, v); if (c.throttle > 0.95) onStraight = flatT > 4; }
            else if (c.brake > 0.05 && onStraight) { ends.Add($"{vPk:F0}/{v:F0}"); onStraight = false; vPk = 0; flatT = 0; }
            else if (c.brake > 0.05) { vPk = 0; flatT = 0; }
            if (c.brake > 0.3) peakG = Math.Max(peakG, -c.ax / 9.81);
            bF = Math.Max(bF, c.brakeTF); bR = Math.Max(bR, c.brakeTR); tF += c.tyreTF; tR += c.tyreTR; nT++; if (c.bottoming) bot += H; eMin = Math.Min(eMin, c.ersEnergy);
        }
        if (Environment.GetEnvironmentVariable("AUDITTRACE") == "2") { var pl = RacingLine.Compute(t, new CarConfig(), 1.3, 0.97, 0.95); for (int i = 0; i < t.N; i += 25) Console.WriteLine($"   plan {t.pts[i].s,5:F0} m {pl.speed[i] * 3.6,4:F0} km/h soc {pl.soc[i]:F2} map {pl.deploy[i]:F1} phase {pl.phase[i]}"); }
        Console.WriteLine($"{id}: lap {d.lastLap:F2} s; ERS deployed {dep / 1e6:F2} MJ, harvested {(hB + hC + hL + hP) / 1e6:F2} MJ (brakes {hB / 1e6:F2}, superclip {hC / 1e6:F2}, partial {hP / 1e6:F2}, lift {hL / 1e6:F2}); battery low {eMin / 1e6:F2} MJ, empty {empty:F1} of {flat:F1} s flat out");
        Console.WriteLine($"   straights peak/brake-point km/h: {string.Join(" ", ends)}; peak braking {peakG:F2} g; brakes peak F {bF:F0} R {bR:F0} C; tyres average F {tF / nT:F0} R {tR / nT:F0} C; bottoming {bot:F1} s");
    }
    return;
}

// ---- compounds: dotnet run -c Release -- tyres [circuit] [wear mult] ----
// One AI car alone per compound on fixed fuel with the game's "Tyre wear" setting applied (TyreRules.Apply):
//  pace: the best of laps 2-3 on fresh tyres (no wear), the gap to the Soft;
//  out-lap: lap 1 from a rolling start on cold tyres (the blanket temperature) against the same lap on tyres at their
//  best temperature; then a stint at the wear multiplier until the tyres are gone: lap times, wear, carcass temperature
//  and the lowest grip factor of each lap (temperature x compound x wear).
// ---- tyre feel: dotnet run -- tyrefeel [circuit] ----
// Pure check, changes nothing. With the game's "Strong" tyre rules (TyreRules.Apply(strong): tyreLoss x1.5, heat
// capacity x0.6, heat share per set), (a) the grip factor against the carcass temperature for S / M / H and the lap
// time at a held temperature (heat capacity made huge so the temperature stays put; an AI "ace" lap, the 2nd of 2);
// (b) tread worn per second (x1 wear, Soft) rolling normally, cornering, a racing lap's mean, heavy wheelspin, a
// front lock-up, an understeer scrub and a power slide, on flat ground (the friction-power wear of FormulaCar).
if (args.Length > 0 && args[0] == "tyrefeel")
{
    string cid = args.Length > 1 ? args[1] : "thunderhills";
    int ti = Array.FindIndex(FormulaSim.Circuits.All, d => d.id == cid); var def = FormulaSim.Circuits.All[ti]; var t2 = def.Build();
    var line = RacingLine.Compute(t2, new CarConfig()); var hf = t2.h != null ? new HeightField(t2) : null;
    var ace = new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 };
    TyreRules.Strong = true;
    CarConfig Cfg(int s, double mult)
    {
        var c = new CarConfig { fuelStart = 30, fuelFlow = 0, compound = (Compound)s };
        TyreRules.Apply(c, mult, true); TyreRules.Fit(c, s);
        return c;
    }
    // laps from a rolling start: (lap time, wear gained in the lap, mean tyre C)
    double slideShare = 0;
    List<(double t, double w, double tc)> Drive(CarConfig c, int laps, bool scrub = false)
    {
        double baseJ = c.wearPerJ; int slideN = 0, allN = 0;
        var d = new AiDriver(t2, line, c, ace, AiTuning.For(FormulaSim.Circuits.At(ti))); var res = new List<(double, double, double)>();
        int i0 = t2.N - 40; d.Place(i0, line.off[i0], line.speed[i0] * 0.7);
        double tt = 0, w0 = 0; int st = 0, lapSeen = d.lap;
        while (d.lap <= laps && tt < laps * 200)
        {
            if (st++ % 4 == 0)
            {
                d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t2, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.Grade(d.car.x, d.car.y, d.car.heading);
                if (d.lap != lapSeen) { double w = Math.Max(d.car.wearF, d.car.wearR); if (lapSeen >= 1) res.Add((d.lastLap, w - w0, 0.5 * (d.car.tyreTF + d.car.tyreTR))); w0 = w; lapSeen = d.lap; }
            }
            if (d.lap >= laps) { allN++; if (TyreRules.SlideWear(d.car) > 1) slideN++; }
            if (scrub) d.car.cfg.wearPerJ = baseJ * TyreRules.SlideWear(d.car); // (AiDriver drives a clone of c)
            d.car.Step(d.LastInput, H); tt += H;
        }
        slideShare = allN > 0 ? (double)slideN / allN : 0;
        return res;
    }
    var cs = Cfg(0, 1);
    Console.WriteLine($"{def.name}: Strong rules: tyreLoss {cs.tyreLoss:F3} (x{TyreRules.TempLossK}), heat cap {cs.tyreHeatCap:F0} J/K, blanket {cs.tyreStart:F0} C, grip floor 0.75");
    Console.WriteLine("(a) grip factor (compound grip x temperature factor, Soft at its best = 1.000) and AI lap time with the tyres held at that temperature");
    double[] temps = { 50, 70, 85, 95, 105, 115, 130, 145 };
    Console.WriteLine("  set  window       " + string.Join("", temps.Select(t => $"{t,8:F0}C")));
    double softBest = double.NaN;
    for (int s = 0; s < 3; s++)
    {
        var cmp = CompoundTable.Defs[s];
        string g = "", lt = "";
        double best = double.NaN; var times = new double[temps.Length];
        for (int k = 0; k < temps.Length; k++)
        {
            double e = (temps[k] - cmp.opt) / cmp.window, f = cmp.grip * Math.Max(0.75, 1 - cs.tyreLoss * e * e);
            g += $"{f,9:F3}";
            var c = Cfg(s, 1e-3); c.tyreStart = temps[k]; c.tyreHeatCap = 1e15; c.tyreSurface = false;
            var r = Drive(c, 2); times[k] = r.Count > 1 ? r[1].t : double.NaN;
        }
        var cOpt = Cfg(s, 1e-3); cOpt.tyreStart = cmp.opt; cOpt.tyreHeatCap = 1e15; cOpt.tyreSurface = false;
        var ro = Drive(cOpt, 2); best = ro.Count > 1 ? ro[1].t : double.NaN; if (s == 0) softBest = best;
        for (int k = 0; k < temps.Length; k++) lt += $"{times[k] - best,+9:+0.00;-0.00}";
        Console.WriteLine($"  {TyreSets.Letter[s]}    {cmp.opt - cmp.window:F0}-{cmp.opt + cmp.window:F0} C  grip " + g.TrimStart() );
        Console.WriteLine($"       at {cmp.opt:F0} C {best:F2} s ({best - softBest:+0.00;-0.00} vs S)  lap s vs best " + lt.TrimStart());
    }

    Console.WriteLine("(b) tread worn per second at x1 wear (Soft, Strong heat; %/s of the tread, the worse axle; multiply by the race's wear setting)");
    double lastScrub = 0, steerC = 0.1;
    double Rate(Func<FormulaCar, CarInput> setup, Func<FormulaCar, CarInput> act, CarConfig c, double settle, double dur, out string note)
    {
        double r0 = Rate1(setup, act, c, settle, dur, false, out note);
        lastScrub = Rate1(setup, act, c, settle, dur, true, out _);
        return r0;
    }
    double Rate1(Func<FormulaCar, CarInput> setup, Func<FormulaCar, CarInput> act, CarConfig c, double settle, double dur, bool scrub, out string note)
    {
        double baseJ = c.wearPerJ; double steer0 = steerC;
        var car = new FormulaCar(c);
        for (int i = 0; i < (int)(settle / H); i++) car.Step(setup(car), H);
        double wF = car.wearF, wR = car.wearR, tMax = Math.Max(car.tyreTF, car.tyreTR); int lockN = 0, spinN = 0, n = (int)(dur / H);
        for (int i = 0; i < n; i++) { if (scrub) c.wearPerJ = baseJ * TyreRules.SlideWear(car); car.Step(act(car), H); if (car.lockF || car.lockR) lockN++; if (car.spinR) spinN++; tMax = Math.Max(tMax, Math.Max(car.tyreTF, car.tyreTR)); }
        double rF = (car.wearF - wF) / dur * 100, rR = (car.wearR - wR) / dur * 100;
        c.wearPerJ = baseJ; steerC = steer0;
        note = $"ay {car.ay / 9.81:F2} g, slip angle F {car.alphaF * 57.3:F1} R {car.alphaR * 57.3:F1} deg, front {rF:F4} rear {rR:F4} %/s, locked {lockN * 100 / n}% spin {spinN * 100 / n}% of the time, tyres up to {tMax:F0} C, end {Math.Sqrt(car.vx * car.vx + car.vy * car.vy) * 3.6:F0} km/h";
        return Math.Max(rF, rR);
    }
    var lapS = Drive(Cfg(0, 1), 3, true); double lapRateS = lapS.Count > 2 ? lapS[2].w / lapS[2].t * 100 : double.NaN;
    var lap = Drive(Cfg(0, 1), 3); double lapRate = lap.Count > 2 ? lap[2].w / lap[2].t * 100 : double.NaN;
    var rows = new List<(string name, double rate, double scrub, string note)>();
    rows.Add(("racing lap mean (AI ace, lap 3)", lapRate, lapRateS, lap.Count > 2 ? $"{lap[2].t:F1} s lap, {lap[2].w * 100:F2}% worn, tyres {lap[2].tc:F0} C, sliding {slideShare * 100:F1}% of the lap" : ""));
    // cruise: hold 200 km/h on a straight
    CarInput Hold(FormulaCar car, double v0) { double v = car.vx; return new CarInput(0, Math.Clamp(0.4 + (v0 - v) * 0.5, 0, 1), Math.Clamp((v - v0 - 1) * 0.3, 0, 1)); }
    { var c = Cfg(0, 1); double r = Rate(car => { if (car.vx < 1) car.vx = 200 / 3.6; return Hold(car, 200 / 3.6); }, car => Hold(car, 200 / 3.6), c, 4, 5, out string nt); rows.Add(("rolling straight 200 km/h", r, lastScrub, nt)); }
    // steady corner at (kmh, g): a yaw-rate controller holds the radius, throttle holds the speed
    CarInput Corner(FormulaCar car, double v0, double glat)
    {
        double R = v0 * v0 / (glat * 9.81), v = Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
        steerC = Math.Clamp(steerC + 1.5 * (v / R + car.r) * H, -1, 1); // (steer + = right turns r negative)
        return new CarInput(steerC, Math.Clamp(0.3 + (v0 - v) * 0.6, 0, 1), Math.Clamp((v - v0 - 1) * 0.3, 0, 1));
    }
    foreach (var (kmh, gl) in new[] { (130.0, 1.5), (130.0, 2.2) })
    { var c = Cfg(0, 1); steerC = 0.1; double r = Rate(car => { if (car.vx < 1) car.vx = kmh / 3.6; return Corner(car, kmh / 3.6, gl); }, car => Corner(car, kmh / 3.6, gl), c, 4, 4, out string nt); rows.Add(($"steady corner {kmh:F0} km/h {gl:F1} g", r, lastScrub, nt)); }
    // heavy wheelspin: 60 km/h in 2nd, TC off, full throttle for 1.5 s
    { var c = Cfg(0, 1); c.tc = TcMode.Off; double r = Rate(car => { if (car.vx < 1) car.vx = 60 / 3.6; return Hold(car, 60 / 3.6); }, car => new CarInput(0, 1, 0), c, 2, 1.5, out string nt); rows.Add(("wheelspin: full throttle 60 km/h, TC off", r, lastScrub, nt)); }
    // traction control on: the same launch
    { var c = Cfg(0, 1); c.tc = TcMode.Low; double r = Rate(car => { if (car.vx < 1) car.vx = 60 / 3.6; return Hold(car, 60 / 3.6); }, car => new CarInput(0, 1, 0), c, 2, 1.5, out string nt); rows.Add(("same launch, TC Low", r, lastScrub, nt)); }
    // lock-up: full brake from 200 km/h, ABS off, 1.2 s
    { var c = Cfg(0, 1); c.abs = false; double r = Rate(car => { if (car.vx < 1) car.vx = 200 / 3.6; return Hold(car, 200 / 3.6); }, car => new CarInput(0, 0, 1), c, 3, 1.2, out string nt); rows.Add(("lock-up: full brake 200 km/h, ABS off", r, lastScrub, nt)); }
    { var c = Cfg(0, 1); c.abs = true; double r = Rate(car => { if (car.vx < 1) car.vx = 200 / 3.6; return Hold(car, 200 / 3.6); }, car => new CarInput(0, 0, 1), c, 3, 1.2, out string nt); rows.Add(("same stop, ABS on", r, lastScrub, nt)); }
    // understeer scrub: steady 100 km/h 1.8 g, then full lock for 1.5 s (throttle holding speed)
    { var c = Cfg(0, 1); steerC = 0.1; double r = Rate(car => { if (car.vx < 1) car.vx = 100 / 3.6; return Corner(car, 100 / 3.6, 1.8); }, car => new CarInput(1, Math.Clamp(0.3 + (100 / 3.6 - car.vx) * 0.6, 0, 1), 0), c, 4, 1.5, out string nt); rows.Add(("understeer scrub: full lock at 100 km/h", r, lastScrub, nt)); }
    // power slide: steady 100 km/h 1.8 g, then full throttle with the steering held, TC off, 1.5 s
    { var c = Cfg(0, 1); c.tc = TcMode.Off; steerC = 0.1; double held = 0; double r = Rate(car => { if (car.vx < 1) car.vx = 100 / 3.6; var u = Corner(car, 100 / 3.6, 1.8); held = steerC; return u; }, car => new CarInput(held, 1, 0), c, 4, 1.5, out string nt); rows.Add(("power slide: full throttle mid-corner, TC off", r, lastScrub, nt)); }
    double norm = rows[0].rate, roll = rows[1].rate;
    Console.WriteLine($"  {"",-44} {"physics",8}        x lap  x roll | with the player's scrub rule (x{TyreRules.SlideWearK} while sliding)");
    foreach (var (name, rate, scrub, note) in rows) Console.WriteLine($"  {name,-44} {rate,8:F4} %/s {rate / norm,6:F1} {rate / roll,6:F1} | {scrub,8:F4} %/s {scrub / norm,6:F1} x lap   ({note})");
    return;
}

if (args.Length > 0 && args[0] == "tyres")
{
    var inv = CultureInfo.InvariantCulture;
    string cid = args.Length > 1 ? args[1] : "thunderhills";
    double mult = args.Length > 2 ? double.Parse(args[2], inv) : 6;
    int ti = Array.FindIndex(FormulaSim.Circuits.All, d => d.id == cid); var def = FormulaSim.Circuits.All[ti]; var t2 = def.Build();
    var line = RacingLine.Compute(t2, new CarConfig()); var hf = t2.h != null ? new HeightField(t2) : null;
    var ace = new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 };
    TyreRules.Strong = true;
    // exploring: TLK=2 (temperature loss x), HS=0.39,0.45,0.51 (heat share S,M,H)
    if (System.Environment.GetEnvironmentVariable("TLK") is string tlk) TyreRules.TempLossK = double.Parse(tlk, inv);
    if (System.Environment.GetEnvironmentVariable("HC") is string hc) TyreRules.HeatCapK = double.Parse(hc, inv);
    if (System.Environment.GetEnvironmentVariable("HS") is string hs) { var v = hs.Split(','); for (int k = 0; k < 3; k++) TyreRules.HeatShare[k] = double.Parse(v[k], inv); }
    CarConfig Cfg(int s, double m, double start)
    {
        var c = new CarConfig { fuelStart = 30, fuelFlow = 0, compound = (Compound)s };
        TyreRules.Apply(c, m, true); TyreRules.Fit(c, s); if (!double.IsNaN(start)) c.tyreStart = start;
        return c;
    }
    // drive laps from a rolling start just before the line: (lap time, worse-axle wear, mean carcass C, lowest grip)
    List<(double t, double w, double tc, double g)> Drive(int s, double m, double start, int maxLaps)
    {
        var d = new AiDriver(t2, line, Cfg(s, m, start), ace, AiTuning.For(FormulaSim.Circuits.At(ti))); var res = new List<(double, double, double, double)>();
        int i0 = t2.N - 40; d.Place(i0, line.off[i0], line.speed[i0] * 0.7);
        double tt = 0, gMin = 2; int st = 0, lapSeen = d.lap;
        while (d.lap <= maxLaps && tt < maxLaps * 200)
        {
            if (st++ % 4 == 0)
            {
                d.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t2, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.Grade(d.car.x, d.car.y, d.car.heading);
                if (d.lap != lapSeen) { if (lapSeen >= 1) res.Add((d.lastLap, Math.Max(d.car.wearF, d.car.wearR), 0.5 * (d.car.tyreTF + d.car.tyreTR), gMin)); lapSeen = d.lap; gMin = 2; if (Math.Max(d.car.wearF, d.car.wearR) > 0.97) break; }
                if (d.lap >= 1) gMin = Math.Min(gMin, Math.Min(d.car.gripF, d.car.gripR));
            }
            d.car.Step(d.LastInput, H); tt += H;
        }
        return res;
    }
    var c0 = Cfg(0, mult, double.NaN);
    Console.WriteLine($"{def.name}: ideal lap {line.lapTime:F2} s, wear x{mult:0.#} (Soft {TyreStrategy.BaseSoftRate(cid) * mult * 100:F0}%/lap), tyreLoss {c0.tyreLoss:F3}, blanket {c0.tyreStart:F0} C");
    Console.WriteLine($"  set  pace (gap)        out-lap cold/warm (cost)  | stint at x{mult:0.#}: lap time / wear % / carcass C / min grip");
    double soft = 0;
    for (int s = 0; s < 3; s++)
    {
        var cmp = CompoundTable.Defs[s];
        var fresh = Drive(s, 1e-3, cmp.opt, 3); double pace = Math.Min(fresh[1].t, fresh[2].t); if (s == 0) soft = pace;
        var cold = Drive(s, 1e-3, double.NaN, 1); var warm = Drive(s, 1e-3, cmp.opt, 1);
        var run = Drive(s, mult, double.NaN, 40);
        if (System.Environment.GetEnvironmentVariable("TYREDEBUG") == "1") Console.WriteLine("      fresh: " + string.Join("  ", fresh.Select(r => $"{r.t:F2}/{r.tc:F0}/{r.g:F3}")));
        int cliff = run.FindIndex(r => r.w >= TyreStrategy.CliffWear) + 1;
        Console.WriteLine($"  {TyreSets.Letter[s]}   {pace,6:F2} ({pace - soft:+0.00;-0.00})   {cold[0].t,6:F2}/{warm[0].t,6:F2} ({cold[0].t - warm[0].t:+0.00})  | cliff L{cliff}: " +
            string.Join("  ", run.Select(r => $"{r.t:F1}/{r.w * 100:F0}/{r.tc:F0}/{r.g:F2}")));
    }
    return;
}

// ---- tyre strategy plans: dotnet run -- race strat (no driving: the plans the rivals make, per race length) ----
if (args.Length > 1 && args[0] == "race" && args[1] == "strat")
{
    var tracks = Circuits();
    int Cnt0(AiDriver d, string f) => d.GetType().GetField(f)?.GetValue(d) is int i ? i : 0;   // (by reflection: builds against the old AiDriver too)
    // race strat <mult | auto>: the game's "Tyre wear" setting (TyreRules): plans for short races, then a driven 10-lap race
    if (args.Length > 2)
    {
        bool auto = args[2] == "auto"; double mx = auto ? 0 : double.Parse(args[2], CultureInfo.InvariantCulture);
        TyreRules.Strong = true;
        foreach (var id in new[] { "greenwood", "marina", "parkside", "thunderhills" })
        {
            int ti = Array.FindIndex(FormulaSim.Circuits.All, d => d.id == id); var t = tracks[ti]; var line = RacingLine.Compute(t, new CarConfig());
            foreach (int laps in new[] { 3, 5, 8, 10, 15, 20 })
            {
                double m = auto ? TyreRules.Mult(TyreRules.Auto, laps, id) : mx;
                var plans = new List<string>(); var stops = new int[4];
                for (int k = 0; k < 10; k++) { var st = new TyreStrategy(k + 1, id); st.Plan(laps, 0, id, line.lapTime, TyreStrategy.BaseSoftRate(id) * m * TyreRules.PlanWear * TyreRules.ClassWear[0]); plans.Add(st.Describe()); stops[Math.Min(3, st.StopsPlanned)]++; }
                Console.WriteLine($"{id,-7} {laps,2} laps x{m,4:F1} (S/M/H ~{TyreRules.LifeLaps(0, m, id):F0}/{TyreRules.LifeLaps(1, m, id):F0}/{TyreRules.LifeLaps(2, m, id):F0} laps): stops 0/1/2/3+ = {stops[0]}/{stops[1]}/{stops[2]}/{stops[3]}  e.g. {string.Join(" | ", plans.Take(5))}");
            }
        }
        foreach (var id in new[] { "parkside", "thunderhills" })
        {
            int ti = Array.FindIndex(FormulaSim.Circuits.All, d => d.id == id); var t = tracks[ti]; var line = RacingLine.Compute(t, new CarConfig());
            int n = 10, laps = int.Parse(Environment.GetEnvironmentVariable("LAPS") ?? "10"); TyreRules.CarWear = TyreRules.ClassWear[0]; double m = auto ? TyreRules.Mult(TyreRules.Auto, laps, id) : mx;
            var ds = new List<AiDriver>(); var rcs = new RaceControl(t, line, 5) { totalLaps = laps }; rcs.Init(n);
            for (int k = 0; k < n; k++)
            {
                var cfg = new CarConfig { fuelStart = 0.23 * t.length / 1000 * (laps + 0.5) + 2 }; TyreRules.Apply(cfg, m, true);
                var d = new AiDriver(t, line, cfg, DriverProfile.Grid[k * 2], AiTuning.For(FormulaSim.Circuits.At(ti)), 1, k + 1); d.Place(t.GridIndex(k), (k % 2 == 0 ? 1 : -1) * 1.8); d.rc = rcs; d.slot = k; d.PlanRace(laps, 0, k + 1); ds.Add(d);
            }
            var plan0 = ds.Select(d => d.strat.Describe()).ToArray();
            var log = ds.Select(_ => new List<string>()).ToArray(); var setSeen = ds.Select(d => d.setSerial).ToArray();
            double time = 0; int steps = 0;
            while (time < laps * 160 && ds.Min(d => d.lap) <= laps)
            {
                if (steps++ % 4 == 0)
                {
                    for (int k = 0; k < n; k++)
                    {
                        double wr = Math.Max(ds[k].car.wearF, ds[k].car.wearR); int lp = ds[k].lap;
                        ds[k].Think(4 * H, time, ds, null, -1, 0);
                        if (ds[k].setSerial != setSeen[k]) { setSeen[k] = ds[k].setSerial; int call = Cnt0(ds[k], "lastCall"); log[k].Add($"L{lp}:{TyreSets.Letter[ds[k].tyreSet]}(worn {wr * 100:F0}%){(call == 1 ? " undercut" : call == 2 ? " cover" : call == 3 ? " overcut" : "")}"); }
                    }
                    for (int k = 0; k < n; k++) rcs.Feed(k, ds[k]); rcs.Update(4 * H, time, time > 2);
                    for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) Traffic.Collide(ds[i].car, ds[j].car);
                }
                foreach (var d in ds) { if (steps % 4 == 1) WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); d.car.Step(d.LastInput, H); }
                time += H;
            }
            Console.WriteLine($"{id} {laps} laps x{m:F1} driven ({time:F0} s), finishing order (pit calls: undercuts {ds.Sum(d => Cnt0(d, "undercuts"))}, covers {ds.Sum(d => Cnt0(d, "covers"))}, overcuts {ds.Sum(d => Cnt0(d, "overcuts"))}):");
            foreach (int k in Enumerable.Range(0, n).OrderByDescending(k => ds[k].progress))
                Console.WriteLine($"  {ds[k].who.name,-13} plan {plan0[k],-26} stops: {string.Join(" ", log[k]),-44} wear at the flag {Math.Max(ds[k].car.wearF, ds[k].car.wearR) * 100:F0}%");
        }
        return;
    }
    foreach (var id in new[] { "greenwood", "marina", "parkside" })
    {
        int ti = Array.FindIndex(FormulaSim.Circuits.All, d => d.id == id); var t = tracks[ti]; var line = RacingLine.Compute(t, new CarConfig());
        foreach (int laps in new[] { 3, 8, 12, 22, 44, 78 })
            foreach (int wet in new[] { 0, 2 })
            {
                if (wet == 2 && laps != 22) continue;
                var plans = new List<string>(); var stops = new int[4];
                for (int k = 0; k < 10; k++) { var st = new TyreStrategy(k + 1); st.Plan(laps, wet, id, line.lapTime); plans.Add(st.Describe()); stops[Math.Min(3, st.StopsPlanned)]++; }
                Console.WriteLine($"{id,-7} {laps,2} laps {(wet == 2 ? "WET" : "dry")}: stops 0/1/2/3+ = {stops[0]}/{stops[1]}/{stops[2]}/{stops[3]}  e.g. {string.Join(" | ", plans.Take(4))}");
            }
    }
    // a driven check: Greenwood, 24 laps, 8 cars, plans and live wear
    {
        int ti = Array.FindIndex(FormulaSim.Circuits.All, d => d.id == "greenwood"); var t = tracks[ti]; var line = RacingLine.Compute(t, new CarConfig());
        int n = 8, laps = 24; var ds = new List<AiDriver>(); var rcs = new RaceControl(t, line, 5) { totalLaps = laps }; rcs.Init(n);
        for (int k = 0; k < n; k++) { var d = new AiDriver(t, line, new CarConfig { fuelStart = 0.23 * t.length / 1000 * (laps + 0.5) + 2 }, DriverProfile.Grid[k * 2], AiTuning.For(FormulaSim.Circuits.At(ti)), 1, k + 1); d.Place(t.GridIndex(k), (k % 2 == 0 ? 1 : -1) * 1.8); d.rc = rcs; d.slot = k; d.PlanRace(laps, 0, k + 1); ds.Add(d); }
        var plan0 = ds.Select(d => d.strat.Describe()).ToArray();
        var log = ds.Select(_ => new List<string>()).ToArray(); var setSeen = ds.Select(d => d.setSerial).ToArray();
        double time = 0; int steps = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
        while (time < laps * 140 && ds.Min(d => d.lap) <= laps)
        {
            if (steps++ % 4 == 0)
            {
                for (int k = 0; k < n; k++)
                {
                    double wr = Math.Max(ds[k].car.wearF, ds[k].car.wearR); int lp = ds[k].lap;
                    ds[k].Think(4 * H, time, ds, null, -1, 0);
                    if (ds[k].setSerial != setSeen[k]) { setSeen[k] = ds[k].setSerial; log[k].Add($"L{lp}:{TyreSets.Letter[ds[k].tyreSet]}(worn {wr * 100:F0}%)"); }
                }
                for (int k = 0; k < n; k++) rcs.Feed(k, ds[k]); rcs.Update(4 * H, time, time > 2);
                for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) Traffic.Collide(ds[i].car, ds[j].car);
            }
            foreach (var d in ds) { if (steps % 4 == 1) WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); d.car.Step(d.LastInput, H); }
            time += H;
        }
        Console.WriteLine($"Greenwood {laps} laps driven ({time:F0} s in {sw.Elapsed.TotalSeconds:F0} s):");
        for (int k = 0; k < n; k++) Console.WriteLine($"  {ds[k].who.name,-13} plan {plan0[k],-22} stops: {string.Join(" ", log[k])}  wear at the flag {Math.Max(ds[k].car.wearF, ds[k].car.wearR) * 100:F0}%");
    }
    return;
}

// ---- racecraft (traffic) test: dotnet run -c Release -- traffic [scen | race] ----
// The "player" is an AiDriver that drives the racing line BLIND (it never looks at another car, as a careless
// player would): it never yields, brakes for nobody and turns in on whoever is there. The rivals see it as the game
// passes the player's car (Think's player / playerIdx / playerLateral).
//  scen: one rival against the player: (a) slower on the line ahead, (b) brakes early (same speed elsewhere),
//        (c) side by side, rival on either side; Parkside, Greenwood, Marina with three drivers (aggression 0.95 / 0.60 / 0.45).
//  race: 21 rivals + the player on the grid in P5 (slower than the top rivals), 5 laps, with the game's tow and Overtake
//        Mode rule (armed from lap 2).
// Contacts are counted as events (a pair starts touching) and blamed on the car that caused them: nose to tail, the car
// behind; side by side, the car moving across into the other one (track-frame lateral speed). Overtakes: a pair swaps
// order by more than 4 m along the race (a reset or a pit stop re-seeds the pair without counting).
// DAMAGE=full: damage on, as in the race test; RACEONLY=parkside,greenwood: race on just these circuits.
if (args.Length > 0 && args[0] == "traffic")
{
    string what = args.Length > 1 ? args[1] : "all";
    bool dmgFull = (Environment.GetEnvironmentVariable("DAMAGE") ?? "").ToLowerInvariant() == "full";
    // DF=0.36: every car and the line at the game's downforce (Settings > Downforce, 36 % for every car); default 1 = the real car
    double tDf = double.Parse(Environment.GetEnvironmentVariable("DF") ?? "1", CultureInfo.InvariantCulture);
    // CLASS=1 / 2: the Apex Challenger / Rookie car (CarConfig.ForClass, as the game builds every car of that class); default the Premier car
    int tCls = int.Parse(Environment.GetEnvironmentVariable("CLASS") ?? "0");
    bool tDrs = Environment.GetEnvironmentVariable("DRS") == "1";
    bool tPlSees = false;
    // GAMETYRES=set,wear,fuel (0,2,6.7: Soft, wear x2, 6.7 kg): the game's tyre temperature rules (TyreRules.Strong) and a race fuel load
    // the rivals' gains as the game sets them for this downforce (AiTuning.ForGame); NOLOWAERO=1: the plain trained gains
    // WET=0.724: a wet track as the game makes it for the rivals (Weather.cs: the full wet's grip on the racing line): the tyre grip of every car and the rivals' planned grip x this
    // CUTIN=6.5: passed2 / fightback: the player moves back to the line this far ahead (m, centre to centre; default 9; a car is 5.6 m)
    double cutIn = double.Parse(Environment.GetEnvironmentVariable("CUTIN") ?? "9", CultureInfo.InvariantCulture);
    double tWet = double.Parse(Environment.GetEnvironmentVariable("WET") ?? "1", CultureInfo.InvariantCulture);
    AiTuning TTune(int ti) { var tu = Environment.GetEnvironmentVariable("NOLOWAERO") == "1" ? AiTuning.For(FormulaSim.Circuits.At(ti)) : AiTuning.ForGame(FormulaSim.Circuits.At(ti), tCls, tDf * 100); if (tWet != 1) tu.grip *= tWet; return tu; }
    CarConfig TCfg(bool dmg) { var c = tCls > 0 ? CarConfig.ForClass(tCls) : new CarConfig(); c.damage = dmg; c.clA *= tDf; c.clAX *= tDf; if (tWet != 1) c.mu *= tWet; if (Environment.GetEnvironmentVariable("ACTIVEAERO") == "0") c.activeAero = false; if (Environment.GetEnvironmentVariable("GAMETYRES") is string gt) { var q = gt.Split(','); TyreRules.Strong = true; TyreRules.Apply(c, double.Parse(q[1], CultureInfo.InvariantCulture), true); TyreRules.Fit(c, int.Parse(q[0])); if (q.Length > 2) c.fuelStart = double.Parse(q[2], CultureInfo.InvariantCulture); } return c; }
    var only = Environment.GetEnvironmentVariable("RACEONLY")?.Split(',');
    var defs = FormulaSim.Circuits.All;
    double LatV(Track t, FormulaCar c, int i)
    {
        var p = t.pts[i]; double ch = Math.Cos(c.heading), sh = Math.Sin(c.heading);
        double wx = c.vx * ch - c.vy * sh, wy = c.vx * sh + c.vy * ch; return wx * p.nx + wy * p.ny;
    }
    // the race craft's state (by reflection, so this test also builds against the old AiDriver for the before / after)
    string Dbg(AiDriver d) => d.GetType().GetProperty("CraftDebug")?.GetValue(d) as string ?? "";
    int Cnt(AiDriver d, string f) => d.GetType().GetField(f)?.GetValue(d) is int i ? i : 0;
    TrafficTally Run(Track t, RacingLine line, List<AiDriver> ais, AiDriver pl, double tMax, int laps, Func<double, bool> hook = null)
    {
        var tl = new TrafficTally(); var hf = t.h != null ? new HeightField(t) : null;
        int n = ais.Count, m = n + (pl != null ? 1 : 0), N = t.N;
        AiDriver C(int k) => k < n ? ais[k] : pl;
        var touching = new bool[m, m]; var order = new int[m, m]; var lastReset = new double[m]; var pitL = new double[m];
        for (int k = 0; k < m; k++) lastReset[k] = -99;
        var otr = new OvertakeRule(t, line); double wall = Traffic.WallOffset(t);
        var tows = new double[m]; var offNow = new bool[m];
        Queue<string>[] offHist = (Environment.GetEnvironmentVariable("OFFLOG") ?? "") is "2" or "3" ? Enumerable.Range(0, m).Select(_ => new Queue<string>()).ToArray() : null; var offLprev = new double[m]; double histAt = double.Parse(Environment.GetEnvironmentVariable("HISTAT") ?? "0"), histLast = -99;
        bool plSees = tPlSees || Environment.GetEnvironmentVariable("PLSEES") == "1";
        bool diveLog = Environment.GetEnvironmentVariable("DIVELOG") == "1"; var diveWas = new bool[m];
        bool atkLog = Environment.GetEnvironmentVariable("ATKLOG") == "1"; var atkWas = new int[m]; var endWas = new int[m]; var atkEnd = new int[m][];
        bool nanDbg = Environment.GetEnvironmentVariable("NANDBG") == "1"; var nb = new (double, double, double, double, double, double)[m];
        double time = 0; int steps = 0;
        while (time < tMax)
        {
            if (laps > 0) { int mx = 0; for (int k = 0; k < m; k++) mx = Math.Max(mx, C(k).lap); if (mx > laps) break; }
            if (steps++ % 4 == 0)
            {
                // the game's tow (GameManager.UpdateTow) and Overtake Mode detection (RaceHud.OvertakeTick, from lap 2)
                for (int k = 0; k < m; k++)
                {
                    var me = C(k); double best = 0; if (me.idx < 0) { tows[k] = 0; continue; }
                    for (int j = 0; j < m; j++)
                    {
                        if (j == k || C(j).idx < 0) continue;
                        int d = C(j).idx - me.idx; if (d > N / 2) d -= N; else if (d < -N / 2) d += N;
                        double gap = d * t.ds; if (gap < 2 || gap > 60) continue;
                        double side = Math.Abs(C(j).lateral - me.lateral); if (side > 2.5) continue;
                        best = Math.Max(best, (1 - gap / 60) * (1 - side / 2.5));
                    }
                    tows[k] = best;
                }
                for (int k = 0; k < m; k++) { C(k).car.tow = tows[k]; otr.Update(C(k).car, C(k).idx, time, C(k).lap >= 2); }
                // DRS=1 (the junior classes): the straight-mode wings only when armed (within 1 s at a detection point), as the game
                if (tDrs && tCls > 0) for (int k = 0; k < m; k++) OvertakeRule.Drs(C(k).car, true, 4 * H);
                if (hook != null && hook(time)) break;   // (door: the player's own lane; true = done)
                if (pl != null) pl.Think(4 * H, time, plSees ? ais : null, null, -1, 0);   // (PLSEES / defend: the "player" races the rivals as an AI does)
                for (int k = 0; k < n; k++) ais[k].Think(4 * H, time, ais, pl?.car, pl != null ? pl.idx : -1, pl != null ? pl.lateral : 0);
                if (Environment.GetEnvironmentVariable("TOPTRACE") is string ttr && (steps / 4) % 8 == 0)
                {
                    var tp = ttr.Split(','); double tf = double.Parse(tp[1], CultureInfo.InvariantCulture), tt = double.Parse(tp[2], CultureInfo.InvariantCulture);
                    if (time >= tf && time <= tt) foreach (var q in ais) if (q.who.name == tp[0] && q.idx >= 0)
                    {
                        AiDriver ah = null; double bg = 1e9;
                        foreach (var o in ais) { if (o == q || o.idx < 0) continue; double dg = (o.idx - q.idx) * t.ds; if (dg < -t.length / 2) dg += t.length; if (dg > 0 && dg < bg && Math.Abs(o.lateral - q.lateral) < 3) { bg = dg; ah = o; } }
                        double vq = Math.Sqrt(q.car.vx * q.car.vx + q.car.vy * q.car.vy);
                        Console.WriteLine($"   T {time,6:F1} s {t.pts[q.idx].s,5:F0} v {vq * 3.6,4:F0} ln {line.speed[q.idx] * 3.6,4:F0} tgt {q.target * 3.6,4:F0} thr {q.LastInput.throttle:F2} br {q.LastInput.brake:F2} tow {q.car.tow:F2} ot {(q.car.otOn ? 1 : 0)} bo {(q.car.boostOn ? 1 : 0)} | ahead {(ah == null ? "-" : ah.who.name.Split(' ')[1]),-10} g {bg,5:F1} dv {(ah == null ? 0 : (vq - Math.Sqrt(ah.car.vx * ah.car.vx + ah.car.vy * ah.car.vy)) * 3.6),5:F1} km/h his tow {(ah == null ? 0 : ah.car.tow):F2} ot {(ah != null && ah.car.otOn ? 1 : 0)} bo {(ah != null && ah.car.boostOn ? 1 : 0)} | {q.CraftDebug}");
                    }
                }
                if (atkLog && pl != null)
                    for (int k = 0; k < n; k++)
                    {
                        var ae = ais[k].attackEnds; int am = ais[k].attacksMade, es = 0; for (int e = 0; e < ae.Length; e++) es += ae[e] * 100 + e;
                        if (am != atkWas[k] || es != endWas[k])
                        {
                            int why = -1; if (es != endWas[k] && atkEnd[k] != null) for (int e = 0; e < ae.Length; e++) if (ae[e] != atkEnd[k][e]) why = e;
                            int gp = pl.idx - ais[k].idx; if (gp > N / 2) gp -= N; else if (gp < -N / 2) gp += N;
                            Console.WriteLine($"      ATK{(am != atkWas[k] ? "+" : $"-{why}")} {ais[k].who.name} t {time:F2} s {t.pts[ais[k].idx].s:F0} gap {gp * t.ds:F0} lat {ais[k].lateral:F1}/{pl.lateral:F1} v {Math.Sqrt(ais[k].car.vx * ais[k].car.vx + ais[k].car.vy * ais[k].car.vy) * 3.6:F0}/{Math.Sqrt(pl.car.vx * pl.car.vx + pl.car.vy * pl.car.vy) * 3.6:F0} ax {ais[k].car.aeroX:F1}/{pl.car.aeroX:F1} tow {ais[k].car.tow:F2} | {Dbg(ais[k])}");
                            atkWas[k] = am; endWas[k] = es; atkEnd[k] = (int[])ae.Clone();
                        }
                    }
                if (diveLog && pl != null)
                    for (int k = 0; k < n; k++)
                    {
                        string db = Dbg(ais[k]); bool dv = db.Contains("DIVE");
                        if (dv != diveWas[k]) { int gp = pl.idx - ais[k].idx; if (gp > N / 2) gp -= N; else if (gp < -N / 2) gp += N; Console.WriteLine($"      DIVE{(dv ? "+" : "-")} {ais[k].who.name} t {time:F2} s {t.pts[ais[k].idx].s:F0} gap {gp * t.ds:F0} lat {ais[k].lateral:F1}/{pl.lateral:F1} v {Math.Sqrt(ais[k].car.vx * ais[k].car.vx + ais[k].car.vy * ais[k].car.vy) * 3.6:F0}/{Math.Sqrt(pl.car.vx * pl.car.vx + pl.car.vy * pl.car.vy) * 3.6:F0} | {db}"); diveWas[k] = dv; }
                    }
                if (Environment.GetEnvironmentVariable("TRACEDRV") != null && time > double.Parse(Environment.GetEnvironmentVariable("TFROM")) && time < double.Parse(Environment.GetEnvironmentVariable("TFROM")) + 3)
                    foreach (var q in ais) if (q.who.name == Environment.GetEnvironmentVariable("TRACEDRV"))
                        Console.WriteLine($"   t {time:F2} s {t.pts[q.idx].s:F0} lat {q.lateral:F2} hw {t.HalfWidth(q.idx):F1} lineoff {line.off[q.idx]:F2} curv {line.curv[q.idx]:F4} v {Math.Sqrt(q.car.vx * q.car.vx + q.car.vy * q.car.vy) * 3.6:F0} tgt {q.target * 3.6:F0} line {line.speed[q.idx] * 3.6:F0} thr {q.LastInput.throttle:F2} brk {q.LastInput.brake:F2} st {q.LastInput.steer:F2} tow {q.car.tow:F2} ax {q.car.aeroX:F2} rv {q.car.r * Math.Sqrt(q.car.vx * q.car.vx + q.car.vy * q.car.vy):F1} slip {Math.Atan2(q.car.vy, Math.Max(1, q.car.vx)) * 57.3:F1} {Dbg(q)}");
                if (Environment.GetEnvironmentVariable("RDEBUG") == "1" && pl != null && steps % 120 == 1)
                {
                    AiDriver bk = null; double bg = 1e9;
                    foreach (var q in ais) { int dg = pl.idx - q.idx; if (dg > N / 2) dg -= N; else if (dg < -N / 2) dg += N; if (dg > 0 && dg * t.ds < bg) { bg = dg * t.ds; bk = q; } }
                    if (bk != null) Console.WriteLine($"   t {time:F1} s {t.pts[pl.idx].s:F0} behind {bk.who.name} gap {bg:F0} lat {bk.lateral:F1}/{pl.lateral:F1} v {Math.Sqrt(bk.car.vx * bk.car.vx + bk.car.vy * bk.car.vy) * 3.6:F0}/{Math.Sqrt(pl.car.vx * pl.car.vx + pl.car.vy * pl.car.vy) * 3.6:F0} tow {bk.car.tow:F2} ax {bk.car.aeroX:F2}/{pl.car.aeroX:F2} ot {bk.car.otArmed}/{bk.car.otOn} {Dbg(bk)} lap {bk.lap}");
                }
                if (Environment.GetEnvironmentVariable("TDEBUG") == "1" && pl != null && (steps % 60 == 1 || (time > double.Parse(Environment.GetEnvironmentVariable("TFROM") ?? "1e9") && time < double.Parse(Environment.GetEnvironmentVariable("TFROM") ?? "1e9") + 2.5))) { var a0 = ais[0]; int dg = pl.idx - a0.idx; if (dg > N / 2) dg -= N; else if (dg < -N / 2) dg += N; Console.WriteLine($"   t {time:F1} s {t.pts[a0.idx].s:F0} gap {dg * t.ds:F1} lat {a0.lateral:F1}/{pl.lateral:F1} v {Math.Sqrt(a0.car.vx * a0.car.vx + a0.car.vy * a0.car.vy) * 3.6:F0}/{Math.Sqrt(pl.car.vx * pl.car.vx + pl.car.vy * pl.car.vy) * 3.6:F0} tgt {a0.target * 3.6:F0} {Dbg(a0)} lap {a0.lap}/{pl.lap}"); }
                for (int k = 0; k < m; k++)
                {
                    var d = C(k);
                    if (d.recovered) { tl.resets++; lastReset[k] = time; if (k == n) tl.plResets++; if (Environment.GetEnvironmentVariable("RESETLOG") == "1") Console.WriteLine($"      RESET {d.who.name} at {(d.idx >= 0 ? t.pts[d.idx].s : -1):F0} m, t {time:F1} s"); }
                    if (d.idx >= 0) Traffic.Wall(d.car, t.pts[d.idx], d.lateral, wall);
                    if (offHist != null && k < n && d.idx >= 0 && (steps / 4) % 15 == 0) { var hq = offHist[k]; hq.Enqueue($"t{time:F1} v{Math.Sqrt(d.car.vx * d.car.vx + d.car.vy * d.car.vy) * 3.6:F0} tg{d.target * 3.6:F0} ln{line.speed[d.idx] * 3.6:F0} dev{d.lateral - line.off[d.idx]:F1} b{Math.Atan2(d.car.vy, Math.Max(5, d.car.vx)) * 57.3:F0} br{d.LastInput.brake:F1} th{d.LastInput.throttle:F1} {(d.car.boostActive ? "B" : "")}{(d.car.otActive ? "O" : "")} m{d.CraftMode} L{d.offLaneS:F1} {System.Text.RegularExpressions.Regex.Match(Dbg(d), "path.*?/[-0-9.]+").Value} k{line.curv[d.idx] * 1000:F0} lo{line.off[d.idx]:F1}"); if (hq.Count > 36) hq.Dequeue(); }
                    if (offHist != null && Environment.GetEnvironmentVariable("OFFLOG") == "3" && k < n && d.offLaneS - offLprev[k] > 0.5) { offLprev[k] = d.offLaneS + 5; Console.WriteLine($"      ARC {d.who.name}\n        " + string.Join(" | ", offHist[k])); }
                    if (offHist != null && histAt > 0 && k < n && d.idx >= 0 && Math.Abs(t.pts[d.idx].s - histAt) < 3 && time - histLast > 5) { histLast = time; Console.WriteLine($"      AT {d.who.name} curv {line.curv[d.idx]:F4} lat {d.lateral:F1} hw {t.HalfWidth(d.idx):F1}\n        " + string.Join(" | ", offHist[k])); }
                    if (k < n && d.idx >= 0 && Math.Abs(d.lateral) > t.HalfWidth(d.idx) + 0.95)
                    {
                        if (offHist != null && !offNow[k] && steps % 1 == 0) Console.WriteLine("        " + string.Join(" | ", offHist[k]));
                        tl.aiOffT += 4 * H; // all four wheels past the edge
                        if (!offNow[k]) { tl.offEvents++; if (Environment.GetEnvironmentVariable("OFFLOG") != null) Console.WriteLine($"      OFF {d.who.name} t {time:F1} s {t.pts[d.idx].s:F0} lat {d.lateral:F1} v {Math.Sqrt(d.car.vx * d.car.vx + d.car.vy * d.car.vy) * 3.6:F0} tgt {d.target * 3.6:F0} tow {d.car.tow:F2} curv {line.curv[d.idx]:F4} {Dbg(d)}"); }
                        offNow[k] = true;
                    }
                    else if (k < n) offNow[k] = false;
                }
                for (int i = 0; i < m; i++)
                    for (int j = i + 1; j < m; j++)
                    {
                        var a = C(i); var b = C(j);
                        double dx = a.car.x - b.car.x, dy = a.car.y - b.car.y;
                        if (dx * dx + dy * dy > 49) { touching[i, j] = false; continue; }
                        // blame from the state before the contact response
                        int dI = b.idx - a.idx; if (dI > N / 2) dI -= N; else if (dI < -N / 2) dI += N;
                        double g = dI * t.ds, side = b.lateral - a.lateral;
                        double va = a.idx >= 0 ? LatV(t, a.car, a.idx) * Math.Sign(side) : 0, vb = b.idx >= 0 ? -LatV(t, b.car, b.idx) * Math.Sign(side) : 0;
                        double closeV = Math.Sqrt((a.car.vx - b.car.vx) * (a.car.vx - b.car.vx) + (a.car.vy - b.car.vy) * (a.car.vy - b.car.vy));
                        var sa = (a.car.x, a.car.y, a.car.vx, a.car.vy, a.car.r, a.car.heading); var sb = (b.car.x, b.car.y, b.car.vx, b.car.vy, b.car.r, b.car.heading);
                        bool hit = Traffic.Collide(a.car, b.car);
                        if (nanDbg && double.IsNaN(a.car.x + a.car.y + a.car.vx + a.car.vy + a.car.r + b.car.x + b.car.y + b.car.vx + b.car.vy + b.car.r)) { Console.WriteLine($"   NAN after Collide: {a.who.name} {sa} / {b.who.name} {sb} t {time:F3}"); nanDbg = false; }
                        if (hit && !touching[i, j])
                        {
                            int fault; bool rear = false;
                            if ((Math.Abs(side) < 1.3 && Math.Abs(va - vb) < 1.5) || (Math.Max(va, vb) < 0.5 && Math.Abs(g) > 2.5)) { fault = g > 0 ? i : j; rear = Math.Abs(side) < 1.3; }
                            else fault = va >= vb ? i : j;
                            tl.events++;
                            bool withPl = j == n || i == n;
                            if (fault == n) tl.plFault++; else { tl.aiFault++; if (rear) tl.aiRear++; if (withPl) tl.aiOnPlFault++; if (C(fault).lap <= 1) tl.aiFaultL1++; }
                            if (withPl) tl.plEvents++;
                            if (fault != n && tl.log.Count < (Environment.GetEnvironmentVariable("LOGALL") == "1" ? 100000 : 12)) tl.log.Add($"{time:F0}s {(rear ? "rear" : "side")} {C(fault).who.name}->{C(fault == i ? j : i).who.name} at {(a.idx >= 0 ? t.pts[a.idx].s : 0):F0} m g {g:F1} side {side:F1} latv {va:F1}/{vb:F1} | {Dbg(C(fault))}");
                        }
                        touching[i, j] = hit;
                    }
                // overtakes
                for (int k = 0; k < m; k++) if (C(k).pitLoss != pitL[k] || C(k).InPit) { pitL[k] = C(k).pitLoss; for (int j = 0; j < m; j++) order[k, j] = order[j, k] = 0; }
                for (int i = 0; i < m; i++)
                    for (int j = i + 1; j < m; j++)
                    {
                        if (time - lastReset[i] < 3 || time - lastReset[j] < 3) { order[i, j] = 0; continue; }
                        double dd = (C(i).progress - C(j).progress) * t.length;
                        int s = dd > 4 ? 1 : dd < -4 ? -1 : 0; if (s == 0) continue;
                        if (order[i, j] != 0 && s != order[i, j])
                        {
                            tl.overtakes++;
                            if (j == n) { if (s > 0) { tl.aiOnPl++; if (tl.firstPass == 0) tl.firstPass = time; } else tl.plOnAi++; }
                            if (j == n && Environment.GetEnvironmentVariable("PASSLOG") == "1") { var qa = C(i); var qp = C(j); Console.WriteLine($"      {(s > 0 ? "PASS" : "REPASS")} t {time:F1} s {t.pts[qp.idx].s:F0} {qa.who.name} lat {qa.lateral:F1}/{qp.lateral:F1} v {Math.Sqrt(qa.car.vx * qa.car.vx + qa.car.vy * qa.car.vy) * 3.6:F0}/{Math.Sqrt(qp.car.vx * qp.car.vx + qp.car.vy * qp.car.vy) * 3.6:F0} curv {line.curv[qp.idx]:F4} | {Dbg(qa)}"); }
                        }
                        order[i, j] = s;
                    }
            }
            for (int k = 0; k < m; k++)
            {
                var d = C(k);
                if (d.InPit) { d.PitStep(H, time); continue; }
                if (steps % 4 == 1) WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1);
                if (hf != null && steps % 4 == 1) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx);
                if (nanDbg) { nb[k] = (d.car.x, d.car.y, d.car.vx, d.car.vy, d.car.r, d.car.heading); }
                d.car.Step(d.LastInput, H);
                if (nanDbg && (double.IsNaN(d.car.x + d.car.y + d.car.vx + d.car.vy + d.car.r) || double.IsInfinity(d.car.vx + d.car.vy + d.car.r))) { Console.WriteLine($"   NAN after Step: {d.who.name} t {time:F3} before {nb[k]} idx {d.idx} lat {d.lateral:F2} recovered {d.recovered} | {Dbg(d)}"); nanDbg = false; }
            }
            time += H;
        }
        for (int k = 0; k < m; k++) tl.impacts += C(k).car.damage.hits;
        for (int k = 0; k < n; k++) tl.defMoves += Cnt(ais[k], "defMoves");
        tl.time = time;
        return tl;
    }
    if (what == "all" || what == "scen")
    {
        var drivers = new[] { 1, 3, 11 };   // M. Voss (aggression 0.95), N. Lindqvist (0.60), N. Holz (0.45)
        var total = new TrafficTally[3]; for (int q = 0; q < 3; q++) total[q] = new TrafficTally();
        string[] scName = { "(a) slower player on the line ahead", "(b) player brakes early", "(c) player alongside" };
        foreach (var id in (Environment.GetEnvironmentVariable("SCENONLY") ?? "parkside,greenwood,marina").Split(','))
        {
            int ti = Array.FindIndex(defs, d => d.id == id); var t = defs[ti].Build(); var line = RacingLine.Compute(t, TCfg(false));
            int N = t.N, p0 = t.GridIndex(0);
            for (int scn = 0; scn < 3; scn++)
            {
                if (Environment.GetEnvironmentVariable("SCENNO") != null && Environment.GetEnvironmentVariable("SCENNO") != scn.ToString()) continue;
                var tally = new TrafficTally();
                foreach (int dv in Environment.GetEnvironmentVariable("SCENDRV") != null ? new[] { int.Parse(Environment.GetEnvironmentVariable("SCENDRV")) } : drivers)
                    foreach (int sideSel in scn == 2 ? new[] { 1, -1 } : new[] { 0 })
                    {
                        var plWho = new DriverProfile { name = "PLAYER", pace = 0.85, consistency = 1, aggression = 0.5 };
                        var tuP = TTune(ti); double diff = 0.97;
                        if (scn == 0) diff = 0.95;                    // slower everywhere (and paceScale below)
                        if (scn == 1) { tuP.brakeUse *= 0.72; diff = 1.0; plWho.pace = 1; }   // brakes early and soft, as fast elsewhere
                        var pl = new AiDriver(t, line, TCfg(dmgFull), plWho, tuP, diff, 99);
                        if (scn == 0) pl.paceScale = 0.97;            // 3 % slower on the straights too
                        var ai = new AiDriver(t, line, TCfg(dmgFull), DriverProfile.Grid[dv], TTune(ti), 1, dv + 1);
                        int pIdx = p0, aIdx = scn == 2 ? p0 : (p0 - (int)Math.Round((scn == 0 ? 60 : 20) / t.ds) + N) % N;
                        double v0 = Math.Min(line.speed[pIdx], line.speed[aIdx]) * 0.9;
                        pl.Place(pIdx, line.off[pIdx], v0);
                        double aLat = line.off[aIdx];
                        if (scn == 2) { double room = t.HalfWidth(aIdx) - 1.0; aLat = Math.Max(-room, Math.Min(room, line.off[aIdx] + sideSel * 2.6)); if (Math.Abs(aLat - line.off[aIdx]) < 2.3) aLat = line.off[aIdx] - sideSel * 2.6; }
                        ai.Place(aIdx, aLat, v0); ai.lap += 2; pl.lap += 2;   // past lap 1: Overtake Mode can arm
                        var r = Run(t, line, new List<AiDriver> { ai }, pl, scn == 2 ? 40 : 150, 0);
                        tally.Add(r);
                    }
                total[scn].Add(tally);
                Console.WriteLine($"  {id,-7} {scName[scn],-36} contacts {tally.events,2} (AI-caused {tally.aiFault}, rear-end by AI {tally.aiRear}, player-caused {tally.plFault}); AI passes on the player {tally.aiOnPl}, re-passed by him {tally.plOnAi}; resets {tally.resets}");
                foreach (var s in tally.log) Console.WriteLine("        " + s);
            }
        }
        for (int scn = 0; scn < 3; scn++) Console.WriteLine($"SCENARIO {scName[scn]}: contacts {total[scn].events}, AI-caused {total[scn].aiFault}, player-caused {total[scn].plFault}, AI passes {total[scn].aiOnPl}, resets {total[scn].resets}");
    }
    if (what == "all" || what == "duel")
    {
        // duel: one rival right behind the blind player (0.6 s back, flying, Overtake Mode armed), the player's pace set
        // so that the rival is DELTA s a lap faster alone (bisection on the player's difficulty, same profile and tuning);
        // 5 laps. Does a faster rival get by a player who just holds the racing line, and cleanly?
        double SoloLap(Track t, RacingLine line, DriverProfile w, int ti, double diff, int seed)
        {
            var d = new AiDriver(t, line, TCfg(false), w, TTune(ti), diff, seed); var hf = t.h != null ? new HeightField(t) : null;
            d.Place(t.N - 30, line.off[t.N - 30]); double time = 0; int steps = 0;
            while (d.lap < 3 && time < 600)
            {
                if (steps++ % 4 == 0) { d.Think(4 * H, time, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); }
                d.car.Step(d.LastInput, H); time += H;
            }
            return d.lastLap;
        }
        var deltas = (Environment.GetEnvironmentVariable("DELTA") ?? "0.3,0.5").Split(',').Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        var duelIds = (Environment.GetEnvironmentVariable("DUELONLY") ?? string.Join(",", defs.Select(d => d.id))).Split(',');
        var drivers = new[] { 1, 3, 11 };   // M. Voss (aggression 0.95), N. Lindqvist (0.60), N. Holz (0.45)
        Console.WriteLine($"traffic duel: one rival 0.6 s behind the blind player, faster by {string.Join(" / ", deltas)} s a lap alone; 5 laps; damage {(dmgFull ? "FULL" : "off")}");
        foreach (double delta in deltas)
        {
            var sum = new TrafficTally(); int duels = 0, passedOnce = 0; double tFirst = 0; int nFirst = 0;
            foreach (var id in duelIds)
            {
                int ti = Array.FindIndex(defs, d => d.id == id); if (ti < 0) continue;
                var t = defs[ti].Build(); var line = RacingLine.Compute(t, TCfg(false)); int N = t.N;
                var row = new List<string>(); var rowT = new TrafficTally();
                foreach (int dv in drivers)
                {
                    var w = DriverProfile.Grid[dv];
                    var plWho = new DriverProfile { name = "PLAYER", pace = w.pace, consistency = 1, aggression = 0.5 };
                    double aiLap = SoloLap(t, line, new DriverProfile { name = w.name, pace = w.pace, consistency = 1, aggression = w.aggression }, ti, 1, dv + 1);
                    // secant on the player's difficulty: his solo lap - the rival's = delta
                    double d0 = 1.0, f0 = SoloLap(t, line, plWho, ti, d0, 99) - aiLap - delta, d1 = 0.985, f1 = SoloLap(t, line, plWho, ti, d1, 99) - aiLap - delta;
                    for (int it = 0; it < 3 && Math.Abs(f1) > 0.02 && Math.Abs(f1 - f0) > 1e-6; it++)
                    {
                        double d2 = Math.Max(0.9, Math.Min(1.02, d1 - f1 * (d1 - d0) / (f1 - f0)));
                        d0 = d1; f0 = f1; d1 = d2; f1 = SoloLap(t, line, plWho, ti, d1, 99) - aiLap - delta;
                    }
                    double diff = d1; if (Environment.GetEnvironmentVariable("DUELDBG") == "1") Console.WriteLine($"      {w.name} solo {aiLap:F2} player diff {diff:F4} gap {f1 + delta:F2}");
                    var pl = new AiDriver(t, line, TCfg(dmgFull), plWho, TTune(ti), diff, 99);
                    var ai = new AiDriver(t, line, TCfg(dmgFull), w, TTune(ti), 1, dv + 1);
                    int pIdx = t.GridIndex(0); double v0 = line.speed[pIdx] * 0.9;
                    int aIdx = (pIdx - (int)Math.Round(Math.Max(15, 0.6 * v0) / t.ds) + N) % N;
                    pl.Place(pIdx, line.off[pIdx], v0); ai.Place(aIdx, line.off[aIdx], v0);
                    ai.lap += 2; pl.lap += 2;   // past lap 1: Overtake Mode can arm
                    var r = Run(t, line, new List<AiDriver> { ai }, pl, 5 * 200, Math.Max(ai.lap, pl.lap) + 4);
                    rowT.Add(r); duels++; if (r.aiOnPl > 0) passedOnce++;
                    if (r.firstPass > 0) { tFirst += r.firstPass; nFirst++; }
                    row.Add($"{w.name.Split(' ')[1]} {r.aiOnPl}/{r.plOnAi}{(r.aiFault > 0 ? $" c{r.aiFault}" : "")}{(Environment.GetEnvironmentVariable("DUELDBG") == "1" ? $" a{Cnt(ai, "attacksMade")} d{Cnt(ai, "divesMade")} e[{string.Join(",", (int[])ai.GetType().GetField("attackEnds").GetValue(ai))}]" : "")}");
                }
                sum.Add(rowT);
                Console.WriteLine($"  {defs[ti].name,-28} passes on the player / re-passed: {string.Join(", ", row),-40} contacts {rowT.events} (AI-caused {rowT.aiFault}, player-caused {rowT.plFault}); AI 4-wheels-off {rowT.aiOffT:F1} s");
                foreach (var s in rowT.log.Take(Environment.GetEnvironmentVariable("LOGALL") == "1" ? 100000 : 3)) Console.WriteLine("        " + s);
            }
            Console.WriteLine($"DUEL TOTAL (rival {delta:F1} s/lap faster, {duels} duels of 5 laps): passes on the player {sum.aiOnPl} ({(double)sum.aiOnPl / Math.Max(1, duels):F2} per duel; at least one in {passedOnce} of {duels}; first after {(nFirst > 0 ? tFirst / nFirst : 0):F0} s on average), re-passed {sum.plOnAi}; contacts {sum.events}, AI-caused {sum.aiFault} (rear-ends {sum.aiRear}), player-caused {sum.plFault}; AI 4-wheels-off {sum.aiOffT:F1} s ({sum.offEvents} times)");
        }
    }
    if (what == "door")
    {
        // Adi, Dec 8: "the rivals are crashing my car to get the normal racing line instead of leaving gap if I am already
        // half to their side". Every corner of every circuit that brakes by 20 m/s or more, 120 m before its braking point,
        // both at the same speed: (in) the rival on the racing line (the outside of the corner), the player 2.6 m to the
        // inside of him; (out) the player on the racing line, the rival 2.6 m to the inside. The rival's centre 1.0 / 2.5 /
        // 3.4 m ahead of the player's (the player's front wheels at the rival's cockpit / sidepod / rear wheels). The player
        // keeps his lane as a player does (not the racing line's shape): on the inside to the braking point, then eases to
        // the apex; on the outside he stays out to the apex; then the racing line. Rivals: Voss (aggression 0.95), Holz
        // (0.45). Counted to 120 m past the apex: contacts by who caused them, and who leads.
        var drv = new[] { 1, 11 }; double[] gaps = { 1.0, 2.5, 3.4 }; string[] sideName = { "in", "out" };
        var tot = new TrafficTally(); int runs = 0, skipped = 0;
        var nRun = new int[2, 3]; var nAiC = new int[2, 3]; var nPlC = new int[2, 3]; var nPlAhead = new int[2, 3];
        bool dlog = Environment.GetEnvironmentVariable("DOORLOG") == "1";
        foreach (var cd in defs)
        {
            if (only != null && !only.Contains(cd.id)) continue;
            int ti = Array.IndexOf(defs, cd); var t = cd.Build(); var line = RacingLine.Compute(t, TCfg(false)); int N = t.N;
            for (int i = 0; i < N; i++)
            {
                int i0 = (i - 1 + N) % N, i1 = (i + 1) % N;
                if (!(line.speed[i1] < line.speed[i] - 0.05) || line.speed[i] < line.speed[i0] - 0.05) continue;   // braking starts at i
                int ap = i; for (int k = 1; k < N / 4; k++) { int j = (i + k) % N; if (line.speed[j] > line.speed[ap] + 0.05) break; if (line.speed[j] <= line.speed[ap]) ap = j; }
                int cin = Math.Sign(line.curv[ap]); if (line.speed[i] - line.speed[ap] < 20 || cin == 0) continue;
                int aIdx = (i - (int)Math.Round(120 / t.ds) + N) % N, toAp = (ap - i + N) % N;
                for (int sd = 0; sd < 2; sd++)
                {
                    double room = t.HalfWidth(aIdx) - 1.0, onL = line.off[aIdx], offL = onL + cin * 2.6;
                    if (Math.Abs(offL) > room) { skipped++; continue; }
                    double plLat = sd == 0 ? offL : onL, aiLat = sd == 0 ? onL : offL;
                    for (int gi = 0; gi < gaps.Length; gi++)
                        foreach (int dv in drv)
                        {
                            int pIdx = (aIdx - (int)Math.Round(gaps[gi] / t.ds) + N) % N;
                            double v0 = Math.Min(line.speed[aIdx], line.speed[pIdx]) * 0.97;
                            var tuP = TTune(ti);
                            var pl = new AiDriver(t, line, TCfg(dmgFull), new DriverProfile { name = "PLAYER", pace = 1, consistency = 1, aggression = 0.5 }, tuP, 1.0, 99);
                            var ai = new AiDriver(t, line, TCfg(dmgFull), DriverProfile.Grid[dv], TTune(ti), 1, dv + 1);
                            pl.Place(pIdx, plLat, v0); ai.Place(aIdx, aiLat, v0); pl.lap += 2; ai.lap += 2;
                            bool released = false; double hold = plLat; int endIdx = (ap + (int)Math.Round(120 / t.ds)) % N;
                            Func<double, bool> hook = tm =>
                            {
                                if (pl.idx < 0) return false;
                                int past = (pl.idx - endIdx + N) % N; if (past < N / 2 && tm > 1) return true;   // 120 m past the apex
                                if (released) return false;
                                int rel = (pl.idx - i + N) % N; double f = rel > N / 2 ? 0 : rel >= toAp ? 1 : rel / (double)toAp;
                                if (f >= 1) { released = true; return false; }
                                double tgt = sd == 0 ? hold + (line.off[ap] - hold) * f * f * (3 - 2 * f) : hold;
                                double v = Math.Sqrt(pl.car.vx * pl.car.vx + pl.car.vy * pl.car.vy);
                                int j = (pl.idx + Math.Max(1, (int)Math.Round((tuP.look0 + tuP.lookV * v) / t.ds))) % N; double rm = t.HalfWidth(j) - 1.0;
                                pl.offset = Math.Max(-rm, Math.Min(rm, tgt)) - line.off[j];
                                return false;
                            };
                            var r = Run(t, line, new List<AiDriver> { ai }, pl, 30, 0, hook);
                            tot.Add(r); runs++; nRun[sd, gi]++;
                            if (r.aiFault > 0) nAiC[sd, gi]++;
                            if (r.plFault > 0) nPlC[sd, gi]++;
                            bool pAhead = pl.progress > ai.progress; if (pAhead) nPlAhead[sd, gi]++;
                            if (dlog && r.events > 0) Console.WriteLine($"    {cd.id} {t.pts[i].s:F0} m ({sideName[sd]}, {gaps[gi]:F1} m, {DriverProfile.Grid[dv].name}): contacts {r.events} (rival {r.aiFault}, player {r.plFault}); {(pAhead ? "player" : "rival")} ahead | {string.Join(" / ", r.log)}");
                        }
                }
            }
        }
        for (int sd = 0; sd < 2; sd++)
            for (int gi = 0; gi < gaps.Length; gi++)
                Console.WriteLine($"  player on the {(sd == 0 ? "inside " : "outside")}, rival {gaps[gi]:F1} m ahead: {nRun[sd, gi],4} runs; rival-caused contact in {nAiC[sd, gi],3}, player-caused in {nPlC[sd, gi],3}; player ahead after the corner in {nPlAhead[sd, gi],4}");
        Console.WriteLine($"DOOR TOTAL ({runs} runs, {skipped} corners x sides with no room to start): contacts {tot.events}, rival-caused {tot.aiFault}, player-caused {tot.plFault}; resets {tot.resets}");
    }
    if (what == "all" || what == "race")
    {
        var sum = new TrafficTally(); int races = 0;
        double plDiff = double.Parse(Environment.GetEnvironmentVariable("PLDIFF") ?? "0.97", CultureInfo.InvariantCulture);   // the player's pace (AiDriver difficulty)
        Console.WriteLine($"traffic race: 21 rivals + blind scripted player (P5, difficulty {plDiff:F2}: slower than the top rivals), 5 laps, tow + Overtake Mode, damage {(dmgFull ? "FULL" : "off")}");
        int seeds = int.Parse(Environment.GetEnvironmentVariable("SEEDS") ?? "1");   // SEEDS=n: every race n times with other dice (1: as before)
        // PACEGRID=1: the rivals line up by pace (as after qualifying) instead of in the Grid's list order
        var order = Enumerable.Range(0, DriverProfile.Grid.Length).ToList();
        if (Environment.GetEnvironmentVariable("PACEGRID") == "1") order = order.OrderByDescending(i => DriverProfile.Grid[i].pace).ThenBy(i => i).ToList();
        // TOP11=1: the grid by pace, but the fastest rival starts 11th: where does he finish? (Adi, Dec 13)
        bool top11 = Environment.GetEnvironmentVariable("TOP11") == "1"; string topName = null; double top11Sum = 0; int top11N = 0;
        if (top11) { order = order.OrderByDescending(i => DriverProfile.Grid[i].pace).ThenBy(i => i).ToList(); int top = order[0]; order.RemoveAt(0); order.Insert(9, top); topName = DriverProfile.Grid[top].name; }
        var teamPos = new Dictionary<string, double>(); var teamN = new Dictionary<string, int>(); int tmPairs = 0, tmUpsets = 0;
        for (int ti = 0; ti < defs.Length; ti++)
        for (int sd = 0; sd < seeds; sd++)
        {
            if (only != null && !only.Contains(defs[ti].id)) continue;
            var t = defs[ti].Build(); var line = RacingLine.Compute(t, TCfg(false));
            var ais = new List<AiDriver>(); int slot = 0, plSlot = 4; AiDriver pl = null;
            for (int g = 0; g < 22; g++)
            {
                int gi = t.GridIndex(g); double lat = (g % 2 == 0 ? 1 : -1) * 1.8;
                if (g == plSlot)
                {
                    pl = new AiDriver(t, line, TCfg(dmgFull), new DriverProfile { name = "PLAYER", pace = 0.85, consistency = 1, aggression = 0.5 }, TTune(ti), plDiff, 99 + 1000 * sd);
                    pl.Place(gi, lat); continue;
                }
                if (g == 0 && Environment.GetEnvironmentVariable("PACEGRID") == "3")
                {
                    // PACEGRID=3: as the game's quick race (RivalField.Pick with grid dice): team by team, team-mates in either order
                    var q = RivalField.Pick(DriverProfile.Grid.Length, new Random(7 + 31 * ti + 1000 * sd));
                    order = q.Select(p => Array.IndexOf(DriverProfile.Grid, p)).ToList();
                }
                var d = new AiDriver(t, line, TCfg(dmgFull), DriverProfile.Grid[order[slot]], TTune(ti), 1, slot + 1 + 1000 * sd); d.Place(gi, lat); ais.Add(d); slot++;
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int rl = int.Parse(Environment.GetEnvironmentVariable("RACELAPS") ?? "5"); var posLog = new List<int>(); double posNext = 0;
            Func<double, bool> posHook = !top11 ? null : tm => { if (tm >= posNext) { posNext += 30; var td0 = ais.First(d => d.who.name == topName); posLog.Add(1 + ais.Count(d => d.progress > td0.progress) + (pl.progress > td0.progress ? 1 : 0)); } return false; };
            var r = Run(t, line, ais, pl, (rl + 1) * 130, rl, posHook); races++; // RACELAPS: race length (default 5)
            int plPos = 1 + ais.Count(d => d.progress > pl.progress);
            if (top11) { var td = ais.First(d => d.who.name == topName); int tp11 = 1 + ais.Count(d => d.progress > td.progress) + (pl.progress > td.progress ? 1 : 0); top11Sum += tp11; top11N++; Console.WriteLine($"  TOP11 {defs[ti].name}: {topName} started 11th, finished {tp11} after {rl} laps (player finished {plPos}); best lap {td.bestLap:F2} (field best {ais.Min(d => d.bestLap):F2}); attacks {Cnt(td, "attacksMade")}, dives {Cnt(td, "divesMade")}, passes {Cnt(td, "overtakesMade")}, ended [past {td.attackEnds[0]}, door {td.attackEnds[1]}, not gaining {td.attackEnds[2]}, dive no overlap {td.attackEnds[3]}, gave way {td.attackEnds[4]}, lost {td.attackEnds[5]}]; place every 30 s: {string.Join(" ", posLog)}"); }
            {
                // the teams' finishing places, and team-mates: how often the slower one (pace) finished ahead
                var fin = ais.OrderByDescending(d => d.progress).ToList();
                for (int a = 0; a < fin.Count; a++) { var tm = fin[a].who.team; teamPos[tm] = (teamPos.TryGetValue(tm, out var tp) ? tp : 0) + a + 1; teamN[tm] = (teamN.TryGetValue(tm, out var tn) ? tn : 0) + 1; }
                for (int a = 0; a < fin.Count; a++) for (int b2 = a + 1; b2 < fin.Count; b2++)
                    if (fin[a].who.team == fin[b2].who.team && fin[a].who.pace != fin[b2].who.pace) { tmPairs++; if (fin[a].who.pace < fin[b2].who.pace) tmUpsets++; }
            }
            Console.WriteLine($"  {defs[ti].name,-28} {r.time,4:F0} s ({sw.Elapsed.TotalSeconds,4:F1} s): contacts {r.events,3} (AI-caused {r.aiFault,3}, of them rear-ends {r.aiRear,2}; with the player {r.plEvents,2}: AI-caused {r.aiOnPlFault}, player-caused {r.plFault}); overtakes {r.overtakes,3}, on the player {r.aiOnPl,2} (he re-passed {r.plOnAi}); player P{plPos}; defensive moves {r.defMoves}; resets {r.resets} (player {r.plResets}); impacts {r.impacts}; AI 4-wheels-off {r.aiOffT:F1} s ({r.offEvents} times); wings damaged at the flag {ais.Count(d => d.car.damage.WingsDamaged)}/{ais.Count} (any damage {ais.Count(d => d.car.damage.Any)})");
            Console.WriteLine($"      race craft: attacks {ais.Sum(d => Cnt(d, "attacksMade"))}, dives {ais.Sum(d => Cnt(d, "divesMade"))}; cutbacks planned {ais.Sum(d => Cnt(d, "cutbacksPlanned"))}, tried {ais.Sum(d => Cnt(d, "cutbacksMade"))}, passes {ais.Sum(d => Cnt(d, "cutbackPasses"))}; exits covered {ais.Sum(d => Cnt(d, "exitCovers"))}");
            if (Environment.GetEnvironmentVariable("LAPS") == "1") Console.WriteLine($"      best laps: player {pl.bestLap:F2}; " + string.Join(" ", ais.OrderByDescending(d => d.progress).Select(d => $"{d.who.name.Split(' ')[1]} {d.bestLap:F2}")));
            foreach (var s in r.log.Take(Environment.GetEnvironmentVariable("LOGALL") == "1" ? 100000 : 4)) Console.WriteLine("        " + s);
            sum.Add(r);
        }
        if (top11 && top11N > 0) Console.WriteLine($"TOP11 TOTAL: started 11th, average finish {top11Sum / top11N:F1} over {top11N} races");
        Console.WriteLine("TEAMS by average finish (AI order): " + string.Join(", ", teamPos.Keys.OrderBy(k => teamPos[k] / teamN[k]).Select(k => $"{k} {teamPos[k] / teamN[k]:F1}")) + $"; team-mates: the slower one ahead in {tmUpsets} of {tmPairs}");
        Console.WriteLine("TEAMRAW " + string.Join(" ", teamPos.Keys.Select(k => $"{k}={teamPos[k]}/{teamN[k]}")) + $" upsets={tmUpsets}/{tmPairs}");
        Console.WriteLine($"TRAFFIC RACE TOTAL ({races} races): contacts {sum.events}, AI-caused {sum.aiFault} (rear-ends {sum.aiRear}, on lap 1 {sum.aiFaultL1}), with the player {sum.plEvents} (AI-caused {sum.aiOnPlFault}, player-caused {sum.plFault}); overtakes {sum.overtakes}, on the player {sum.aiOnPl} ({(double)sum.aiOnPl / Math.Max(1, races):F1} per race), player re-passes {sum.plOnAi}; defensive moves {sum.defMoves}; resets {sum.resets}; impacts {sum.impacts}; AI 4-wheels-off {sum.aiOffT:F1} s ({sum.offEvents} times)");
    }
    if (what == "lowaero")
    {
        // the rivals' grip share at the game's downforce (DF=, default 0.36), per car class and circuit: the largest factor on
        // AiTuning.grip (1, 0.995, ... 0.97) with which every grid driver alone does 3 laps (two seeds) with no reset and at
        // most one 4-wheels-off. Prints the table for AiTuning.LowAero.
        double dfL = Environment.GetEnvironmentVariable("DF") != null ? tDf : 0.36;
        var classes = (Environment.GetEnvironmentVariable("CLASSES") ?? "0,1,2").Split(',').Select(int.Parse).ToArray();
        foreach (int cls in classes)
        {
            var row = new List<string>();
            for (int ti = 0; ti < defs.Length; ti++)
            {
                if (only != null && !only.Contains(defs[ti].id)) { row.Add("1.000"); continue; }
                var t = defs[ti].Build();
                CarConfig Cf() { var c = cls > 0 ? CarConfig.ForClass(cls) : new CarConfig(); c.clA *= dfL; c.clAX *= dfL; return c; }
                var line = RacingLine.Compute(t, Cf());
                double pick = 0.97; string note = "";
                for (double f = 1.0; f > 0.9699; f -= 0.005)
                {
                    int G = DriverProfile.Grid.Length; var res = new TrafficTally[2 * G]; var best = new double[2 * G];
                    Parallel.For(0, 2 * G, k =>
                    {
                        int g = k % G, seed = k < G ? g + 1 : g + 101;
                        var tu = AiTuning.For(FormulaSim.Circuits.At(ti)); tu.grip *= f;
                        var d = new AiDriver(t, line, Cf(), DriverProfile.Grid[g], tu, 1, seed); int gi = t.GridIndex(0); d.Place(gi, line.off[gi]);
                        res[k] = Run(t, line, new List<AiDriver> { d }, null, 4 * 200, 3); best[k] = d.bestLap;
                    });
                    int resets = res.Sum(r => r.resets), offs = res.Sum(r => r.offEvents);
                    double mb = best.Where(b => !double.IsNaN(b)).DefaultIfEmpty(0).Average();
                    note += $" {f:F3}:{resets}/{offs}/{mb:F2}";
                    if (resets == 0 && offs <= 1) { pick = f; break; }
                }
                row.Add($"{pick:F3}");
                Console.WriteLine($"  class {cls} {defs[ti].name,-28} pick {pick:F3}  (factor:resets/offs/mean best lap){note}");
            }
            Console.WriteLine($"LOWAERO class {cls} DF {dfL:F2}: {{ {string.Join(", ", row)} }}");
        }
    }
    if (what == "lowaero2")
    {
        // per car class and circuit at the game's downforce (DF, default 0.36): the rivals' grip and braking shares
        // (AiTuning grip x g, brakeUse x b) over a few pairs; every grid driver alone, 3 laps, two seeds (126 laps).
        // Pick: the fastest pair with at most MAXRES (2) resets; else the fewest resets (then the fastest).
        double dfL = Environment.GetEnvironmentVariable("DF") != null ? tDf : 0.36;
        var classes = (Environment.GetEnvironmentVariable("CLASSES") ?? "0,1,2").Split(',').Select(int.Parse).ToArray();
        var pairs = new (double g, double b)[] { (1, 1), (1, 0.97), (0.985, 1), (0.985, 0.97), (0.975, 0.96) };
        int maxRes = int.Parse(Environment.GetEnvironmentVariable("MAXRES") ?? "2");   // resets in 126 laps (about one race of 21 cars x 6 laps)
        foreach (int cls in classes)
        {
            var row = new List<string>();
            for (int ti = 0; ti < defs.Length; ti++)
            {
                if (only != null && !only.Contains(defs[ti].id)) { row.Add("1, 1"); continue; }
                var t = defs[ti].Build();
                CarConfig Cf() { var c = cls > 0 ? CarConfig.ForClass(cls) : new CarConfig(); c.clA *= dfL; c.clAX *= dfL; return c; }
                var line = RacingLine.Compute(t, Cf());
                int bi = -1, bRes = int.MaxValue; double bLap = 1e9; string note = "";
                for (int pi = 0; pi < pairs.Length; pi++)
                {
                    var pr = pairs[pi]; int G = DriverProfile.Grid.Length; var res = new TrafficTally[2 * G]; var best = new double[2 * G];
                    Parallel.For(0, 2 * G, k =>
                    {
                        int g = k % G, seed = k < G ? g + 1 : g + 101;
                        var tu = AiTuning.For(FormulaSim.Circuits.At(ti)); tu.grip *= pr.g; tu.brakeUse *= pr.b;
                        var d = new AiDriver(t, line, Cf(), DriverProfile.Grid[g], tu, 1, seed); int gi = t.GridIndex(0); d.Place(gi, line.off[gi]);
                        res[k] = Run(t, line, new List<AiDriver> { d }, null, 4 * 200, 3); best[k] = d.bestLap;
                    });
                    int resets = res.Sum(r => r.resets);
                    double mb = best.Where(b => !double.IsNaN(b)).DefaultIfEmpty(0).Average();
                    note += $" ({pr.g:F3},{pr.b:F2}):{resets}/{mb:F2}";
                    bool ok = resets <= maxRes, bOk = bRes <= maxRes;
                    if (bi < 0 || (ok && (!bOk || mb < bLap)) || (!ok && !bOk && (resets < bRes || (resets == bRes && mb < bLap)))) { bi = pi; bRes = resets; bLap = mb; }
                }
                row.Add($"{pairs[bi].g:0.###}, {pairs[bi].b:0.###}");
                Console.WriteLine($"  class {cls} {defs[ti].name,-28} pick ({pairs[bi].g:F3}, {pairs[bi].b:F2})  (grip,brake):resets/mean best lap{note}");
            }
            Console.WriteLine($"LOWAERO2 class {cls} DF {dfL:F2}: {{ {string.Join(", ", row.Select(r => "{ " + r + " }"))} }}");
        }
    }
    if (what == "follow")
    {
        // Adi, Dec 9: "after my car overtaking a rival car, the rival car is falling too behind me". The blind player
        // just ahead of one rival (0.6 s), the player's pace set DELTA s a lap faster than the rival's alone (default 0:
        // as fast); 4 laps. The rival's laps behind him against his laps alone from the same start (no car ahead): the
        // time a car ahead costs him. Rivals: Voss (aggression 0.95), Lindqvist (0.60), Holz (0.45).
        double SoloLapF(Track t, RacingLine line, DriverProfile w, int ti, double diff, int seed)
        {
            var d = new AiDriver(t, line, TCfg(false), w, TTune(ti), diff, seed); var hf = t.h != null ? new HeightField(t) : null;
            d.Place(t.N - 30, line.off[t.N - 30]); double time = 0; int steps = 0;
            while (d.lap < 3 && time < 600)
            {
                if (steps++ % 4 == 0) { d.Think(4 * H, time, null, null, -1, 0); WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); }
                d.car.Step(d.LastInput, H); time += H;
            }
            return d.lastLap;
        }
        double delta = double.Parse(Environment.GetEnvironmentVariable("DELTA") ?? "0", CultureInfo.InvariantCulture);
        bool flog = Environment.GetEnvironmentVariable("FOLLOWLOG") == "1";
        var drivers = new[] { 1, 3, 11 };
        double lossSum = 0; int lossN = 0; var tot = new TrafficTally();
        Console.WriteLine($"traffic follow: the player 0.6 s ahead of one rival, {delta:F1} s a lap faster alone; the rival's laps 2-4 behind him vs alone");
        foreach (var cd in defs)
        {
            if (only != null && !only.Contains(cd.id)) continue;
            int ti = Array.IndexOf(defs, cd); var t = cd.Build(); var line = RacingLine.Compute(t, TCfg(false)); int N = t.N;
            var row = new List<string>();
            foreach (int dv in drivers)
            {
                var w = DriverProfile.Grid[dv];
                var plWho = new DriverProfile { name = "PLAYER", pace = w.pace, consistency = 1, aggression = 0.5 };
                var aiWho = new DriverProfile { name = w.name, pace = w.pace, consistency = 1, aggression = w.aggression };
                double aiLap = SoloLapF(t, line, aiWho, ti, 1, dv + 1);
                double d0 = 1.0, f0 = SoloLapF(t, line, plWho, ti, d0, 99) - aiLap + delta, d1 = 0.985, f1 = SoloLapF(t, line, plWho, ti, d1, 99) - aiLap + delta;
                for (int it = 0; it < 3 && Math.Abs(f1) > 0.02 && Math.Abs(f1 - f0) > 1e-6; it++)
                {
                    double d2 = Math.Max(0.9, Math.Min(1.05, d1 - f1 * (d1 - d0) / (f1 - f0)));
                    d0 = d1; f0 = f1; d1 = d2; f1 = SoloLapF(t, line, plWho, ti, d1, 99) - aiLap + delta;
                }
                int pIdx = t.GridIndex(0); double v0 = line.speed[pIdx] * 0.9;
                int aIdx = (pIdx - (int)Math.Round(Math.Max(15, 0.6 * v0) / t.ds) + N) % N;
                double[] Laps(bool withPl, out TrafficTally tl)
                {
                    var pl = withPl ? new AiDriver(t, line, TCfg(dmgFull), plWho, TTune(ti), d1, 99) : null;
                    var ai = new AiDriver(t, line, TCfg(dmgFull), aiWho, TTune(ti), 1, dv + 1);
                    if (pl != null) { pl.Place(pIdx, line.off[pIdx], v0); pl.lap += 2; }
                    ai.Place(aIdx, line.off[aIdx], v0); ai.lap += 2;
                    var laps = new List<double>(); int lapWas = ai.lap;
                    tl = Run(t, line, new List<AiDriver> { ai }, pl, 5 * 200, ai.lap + 4, tm => { if (ai.lap != lapWas) { lapWas = ai.lap; if (!double.IsNaN(ai.lastLap)) laps.Add(ai.lastLap); } return false; });
                    return laps.ToArray();
                }
                var alone = Laps(false, out _); var behind = Laps(true, out var r); tot.Add(r);
                double loss = 0; int n = 0; var parts = new List<string>();
                for (int k = 1; k < Math.Min(alone.Length, behind.Length); k++) { loss += behind[k] - alone[k]; n++; parts.Add($"{behind[k] - alone[k]:+0.00;-0.00}"); }
                if (n > 0) { lossSum += loss / n; lossN++; }
                row.Add($"{w.name.Split(' ')[1]} {(n > 0 ? loss / n : double.NaN):+0.00;-0.00}{(r.aiOnPl > 0 ? $" passed{r.aiOnPl}" : "")}{(r.aiFault > 0 ? $" c{r.aiFault}" : "")}{(flog ? " [" + string.Join(" ", parts) + "]" : "")}");
            }
            Console.WriteLine($"  {cd.name,-28} s a lap lost behind the player: {string.Join(", ", row)}");
        }
        Console.WriteLine($"FOLLOW TOTAL: {lossSum / Math.Max(1, lossN):F2} s a lap lost behind the player on average ({lossN} runs); contacts {tot.events}, AI-caused {tot.aiFault}; passes on the player {tot.aiOnPl}");
    }
    if (what == "slowpl")
    {
        // Adi, Dec 9: "rivals car are being stuck behind me when i stop or slow at normal racing line instead of cleanly
        // overtaking me using the available space". The player stopped (0) or crawling (SLOWQ x the line's speed there,
        // default 0.35) on the racing line, every SPOTSTEP m (default 300) round the lap; one rival 150 m behind at race
        // speed. Counted: does he get by within 25 s, how long from 40 m behind him to past him, contacts.
        const double CarLenT = 4.7;
        double stepM = double.Parse(Environment.GetEnvironmentVariable("SPOTSTEP") ?? "300", CultureInfo.InvariantCulture);
        double slowQ = double.Parse(Environment.GetEnvironmentVariable("SLOWQ") ?? "0.35", CultureInfo.InvariantCulture);
        bool slog = Environment.GetEnvironmentVariable("SLOWLOG") == "1";
        var drv = new[] { 1, 11 };
        var tot = new TrafficTally(); int runs = 0, passed = 0; double tSum = 0, tMaxAll = 0; var stuckList = new List<string>();
        int[] runsK = new int[2], passK = new int[2]; double[] tK = new double[2];
        foreach (var cd in defs)
        {
            if (only != null && !only.Contains(cd.id)) continue;
            int ti = Array.IndexOf(defs, cd); var t = cd.Build(); var line = RacingLine.Compute(t, TCfg(false)); int N = t.N; double L = t.length;
            int cRuns = 0, cPass = 0; double cT = 0; var cTally = new TrafficTally();
            for (double sp = 100; sp < L - 50; sp += stepM)
            {
                int pIdx = (int)Math.Round(sp / t.ds) % N;
                for (int kind = 0; kind < 2; kind++)
                    foreach (int dv in drv)
                    {
                        double vSlow = kind == 0 ? 0 : slowQ * line.speed[pIdx];
                        var pl = new AiDriver(t, line, TCfg(dmgFull), new DriverProfile { name = "PLAYER", pace = 1, consistency = 1, aggression = 0.5 }, TTune(ti), 1.0, 99);
                        var ai = new AiDriver(t, line, TCfg(dmgFull), DriverProfile.Grid[dv], TTune(ti), 1, dv + 1);
                        int aIdx = (pIdx - (int)Math.Round(150 / t.ds) + N) % N;
                        pl.Place(pIdx, line.off[pIdx], vSlow); pl.formation = true; pl.formCap = vSlow;
                        ai.Place(aIdx, line.off[aIdx], line.speed[aIdx] * 0.95); pl.lap += 2; ai.lap += 2;
                        double tNear = -1, tPast = -1; string trace = "";
                        var r = Run(t, line, new List<AiDriver> { ai }, pl, 25, 0, tm =>
                        {
                            if (pl.idx < 0 || ai.idx < 0) return false;
                            double g = (pl.progress - ai.progress) * L;
                            if (tNear < 0 && g < 40) tNear = tm;
                            if (slog && tNear >= 0 && tPast < 0 && ((int)(tm * 60)) % 15 == 0 && trace.Length < 1600) trace += $"\n          t {tm:F2} g {g:F0} lat {ai.lateral:F1}/{pl.lateral:F1} v {Math.Sqrt(ai.car.vx * ai.car.vx + ai.car.vy * ai.car.vy) * 3.6:F0} b {ai.LastInput.brake:F2} | {Dbg(ai).Substring(0, Math.Min(Dbg(ai).Length, 100))}";
                            if (tPast < 0 && g < -CarLenT) tPast = tm;
                            return tPast >= 0 && tm > tPast + 2;
                        });
                        runs++; cRuns++; runsK[kind]++; tot.Add(r); cTally.Add(r);
                        if (tPast >= 0 && tNear >= 0) { double dt0 = tPast - tNear; passed++; cPass++; passK[kind]++; tSum += dt0; tK[kind] += dt0; cT += dt0; tMaxAll = Math.Max(tMaxAll, dt0); if (dt0 > 6) stuckList.Add($"{cd.id} {sp:F0} m {(kind == 0 ? "stopped" : "slow")} {DriverProfile.Grid[dv].name}: {dt0:F1} s"); }
                        else stuckList.Add($"{cd.id} {sp:F0} m {(kind == 0 ? "stopped" : "slow")} {DriverProfile.Grid[dv].name}: never by{(slog ? trace : "")}");
                    }
            }
            Console.WriteLine($"  {cd.name,-28} {cPass}/{cRuns} got by, {cT / Math.Max(1, cPass):F1} s on average from 40 m behind; contacts {cTally.events} (rival-caused {cTally.aiFault})");
        }
        foreach (var x in stuckList.Take(Environment.GetEnvironmentVariable("LOGALL") == "1" ? 10000 : 25)) Console.WriteLine("    " + x);
        if (Environment.GetEnvironmentVariable("CONTACTLOG") == "1") foreach (var x in tot.log) Console.WriteLine("    C " + x);
        Console.WriteLine($"SLOWPL TOTAL: {passed}/{runs} got by (stopped {passK[0]}/{runsK[0]} in {tK[0] / Math.Max(1, passK[0]):F1} s, slow {passK[1]}/{runsK[1]} in {tK[1] / Math.Max(1, passK[1]):F1} s; longest {tMaxAll:F1} s); contacts {tot.events}, rival-caused {tot.aiFault}, player-caused {tot.plFault}");
    }
    if (what == "passed2")
    {
        // Adi, Dec 9 (the pass itself, every straight): the player alongside one rival on a straight, his nose 2 m ahead and
        // 4 m/s faster, 2.9 m to the side, then back to the racing line in front of the rival once 9 m ahead (over 1.2 s),
        // at full pace; the rival at difficulty 0.975. Over the next 12 s: the rival's time lost against the same start
        // alone, his seconds braking (over 30 %) with a traffic cap on, his hardest such braking; contacts.
        double defT = double.Parse(Environment.GetEnvironmentVariable("DEFT") ?? "40", CultureInfo.InvariantCulture); int aheadEnd = 0, nose = 0; var plEnds = new int[6];
        var drv = new[] { 1, 11 }; var tot = new TrafficTally(); int runs = 0; double lossSum = 0, brkSum = 0, hardSum = 0; int hardN = 0;
        foreach (var cd in defs)
        {
            if (only != null && !only.Contains(cd.id)) continue;
            int ti = Array.IndexOf(defs, cd); var t = cd.Build(); var line = RacingLine.Compute(t, TCfg(false)); int N = t.N; double L = t.length;
            int cRuns = 0; double cLoss = 0, cBrk = 0; var cT = new TrafficTally(); int lastSpot = -100000;
            for (int i = 0; i < N; i++)
            {
                if ((i - lastSpot) * t.ds < 250 || line.speed[i] < 50) continue;
                bool ok = true; for (int k = 0; k * t.ds < 200 && ok; k++) if (Math.Abs(line.curv[(i + k) % N]) > 0.003) ok = false;
                if (!ok) continue;
                double room = t.HalfWidth(i) - 1.0; int side = line.off[i] > 0 ? -1 : 1; double plLat = line.off[i] + side * 2.9;
                if (Math.Abs(plLat) > room) continue;
                lastSpot = i;
                foreach (int dv in drv)
                {
                    var aiWho = DriverProfile.Grid[dv]; double v0 = line.speed[i] * 0.97;
                    var alone = new List<double>();
                    { var a1 = new AiDriver(t, line, TCfg(dmgFull), aiWho, TTune(ti), 0.975, dv + 1); a1.Place(i, line.off[i], v0); a1.lap += 2; Run(t, line, new List<AiDriver> { a1 }, null, 12, 0, tm => { alone.Add(a1.progress * L); return false; }); }
                    var pl = new AiDriver(t, line, TCfg(dmgFull), new DriverProfile { name = "PLAYER", pace = 1, consistency = 1, aggression = 0.5 }, TTune(ti), 1.0, 99);
                    var ai = new AiDriver(t, line, TCfg(dmgFull), aiWho, TTune(ti), 0.975, dv + 1);
                    int pIdx = (i + 1) % N; pl.Place(pIdx, plLat, Math.Max(v0 + 4, line.speed[pIdx])); ai.Place(i, line.off[i], v0); pl.lap += 2; ai.lap += 2;
                    bool done = false; double relT = 0, offStart = 0, brkT = 0, hard = 0, progEnd = 0; var tuP = TTune(ti);
                    var r = Run(t, line, new List<AiDriver> { ai }, pl, 12, 0, tm =>
                    {
                        if (pl.idx < 0 || ai.idx < 0) return false;
                        double gapM = (pl.progress - ai.progress) * L, v = Math.Sqrt(pl.car.vx * pl.car.vx + pl.car.vy * pl.car.vy);
                        int j = (pl.idx + Math.Max(1, (int)Math.Round((tuP.look0 + tuP.lookV * v) / t.ds))) % N; double rm = t.HalfWidth(j) - 1.0;
                        if (!done) { pl.offset = Math.Max(-rm - line.off[j], Math.Min(rm - line.off[j], ai.offset + side * 2.9)); if (gapM > cutIn) { done = true; relT = tm; offStart = pl.offset; } }
                        else if (tm - relT < 1.2) pl.offset = offStart * (1 - (tm - relT) / 1.2);
                        double b = ai.LastInput.brake;
                        if (b > 0.3 && !Dbg(ai).Contains("cap -1")) { brkT += 4 * H; hard = Math.Max(hard, b); if (Environment.GetEnvironmentVariable("P2LOG") == "1") Console.WriteLine($"      {cd.id} {t.pts[i].s:F0} {aiWho.name} t {tm:F2} g {gapM:F1} lat {ai.lateral:F1}/{pl.lateral:F1} v {Math.Sqrt(ai.car.vx * ai.car.vx + ai.car.vy * ai.car.vy) * 3.6:F0}/{v * 3.6:F0} b {b:F2} ax {pl.car.ax:F1} | {Dbg(ai).Substring(0, Math.Min(Dbg(ai).Length, 90))}"); }
                        progEnd = ai.progress * L;
                        return false;
                    });
                    int ka = alone.FindIndex(x => x >= progEnd); double lost = ka < 0 ? 0 : 12 - ka * 4 * H;
                    runs++; cRuns++; lossSum += lost; cLoss += lost; brkSum += brkT; cBrk += brkT; if (hard > 0) { hardSum += hard; hardN++; } tot.Add(r); cT.Add(r);
                }
            }
            Console.WriteLine($"  {cd.name,-28} {cRuns} passes: the rival lost {cLoss / Math.Max(1, cRuns):F2} s, braking for traffic {cBrk / Math.Max(1, cRuns):F2} s; contacts {cT.events} (rival-caused {cT.aiFault})");
        }
        Console.WriteLine($"PASSED2 TOTAL: {runs} passes; the rival lost {lossSum / Math.Max(1, runs):F2} s in the 12 s after, braking for traffic {brkSum / Math.Max(1, runs):F2} s (hardest {hardSum / Math.Max(1, hardN):F2} on average where he did); contacts {tot.events}, rival-caused {tot.aiFault}, player-caused {tot.plFault}");
    }
    if (what == "fightback")
    {
        // Adi, Dec 10: "a rival slows down after being overtaken instead of fighting back". The pass of passed2 (the player
        // alongside on a straight, 4 m/s faster, back to the line 9 m ahead), but the player is then SLOWER than the rival
        // (difficulty PLD, default 0.94, against the rival's 0.975): a rival that fights back gets the place back. Over the
        // next 45 s: how often he attacks, how soon after the pass, how often he is back ahead; contacts.
        double pld = double.Parse(Environment.GetEnvironmentVariable("PLD") ?? "0.94", CultureInfo.InvariantCulture);
        double defT = double.Parse(Environment.GetEnvironmentVariable("DEFT") ?? "40", CultureInfo.InvariantCulture); int aheadEnd = 0, nose = 0; var plEnds = new int[6];
        var drv = new[] { 1, 11 }; var tot = new TrafficTally(); int runs = 0, back = 0, tried = 0; double firstSum = 0, backSum = 0, gapSum = 0, nearSum = 0, closeSum = 0; var ends = new int[6]; int atkSum = 0, diveSum = 0; bool fblog = Environment.GetEnvironmentVariable("FBLOG") == "1";
        foreach (var cd in defs)
        {
            if (only != null && !only.Contains(cd.id)) continue;
            int ti = Array.IndexOf(defs, cd); var t = cd.Build(); var line = RacingLine.Compute(t, TCfg(false)); int N = t.N; double L = t.length;
            int cRuns = 0, cBack = 0, cTried = 0; var cT = new TrafficTally(); int lastSpot = -100000;
            for (int i = 0; i < N; i++)
            {
                if ((i - lastSpot) * t.ds < 250 || line.speed[i] < 50) continue;
                bool ok = true; for (int k = 0; k * t.ds < 200 && ok; k++) if (Math.Abs(line.curv[(i + k) % N]) > 0.003) ok = false;
                if (!ok) continue;
                double room = t.HalfWidth(i) - 1.0; int side = line.off[i] > 0 ? -1 : 1; double plLat = line.off[i] + side * 2.9;
                if (Math.Abs(plLat) > room) continue;
                lastSpot = i;
                foreach (int dv in drv)
                {
                    var aiWho = DriverProfile.Grid[dv]; double v0 = line.speed[i] * 0.97;
                    var pl = new AiDriver(t, line, TCfg(dmgFull), new DriverProfile { name = "PLAYER", pace = 1, consistency = 1, aggression = 0.5 }, TTune(ti), pld, 99);
                    var ai = new AiDriver(t, line, TCfg(dmgFull), aiWho, TTune(ti), 0.975, dv + 1);
                    int pIdx = (i + 1) % N; pl.Place(pIdx, plLat, Math.Max(v0 + 4, line.speed[pIdx])); ai.Place(i, line.off[i], v0); pl.lap += 2; ai.lap += 2;
                    bool done = false; double relT = 0, offStart = 0, firstAtk = -1, backT = -1, gapEnd = 0; var tuP = TTune(ti); int atk0 = 0;
                    var r = Run(t, line, new List<AiDriver> { ai }, pl, 45, 0, tm =>
                    {
                        if (pl.idx < 0 || ai.idx < 0) return false;
                        double gapM = (pl.progress - ai.progress) * L, v = Math.Sqrt(pl.car.vx * pl.car.vx + pl.car.vy * pl.car.vy);
                        int j = (pl.idx + Math.Max(1, (int)Math.Round((tuP.look0 + tuP.lookV * v) / t.ds))) % N; double rm = t.HalfWidth(j) - 1.0;
                        if (!done) { pl.offset = Math.Max(-rm - line.off[j], Math.Min(rm - line.off[j], ai.offset + side * 2.9)); if (gapM > cutIn) { done = true; relT = tm; offStart = pl.offset; atk0 = Cnt(ai, "attacksMade"); } }
                        else
                        {
                            pl.offset = tm - relT < 1.2 ? offStart * (1 - (tm - relT) / 1.2) : 0;
                            if (firstAtk < 0 && Cnt(ai, "attacksMade") > atk0) firstAtk = tm - relT;
                            if (backT < 0 && gapM < -6) backT = tm - relT;
                        }
                        gapEnd = gapM;
                        if (done && backT < 0) { if (gapM < 25) nearSum += 4 * H; if (gapM < 9) closeSum += 4 * H; }
                        if (fblog && done && backT < 0 && ((int)(tm * 60)) % 12 == 0) Console.WriteLine($"      {cd.id} {aiWho.name.Split(' ')[1]} t {tm - relT:F1} g {gapM:F1} lat {ai.lateral:F1}/{pl.lateral:F1} v {Math.Sqrt(ai.car.vx * ai.car.vx + ai.car.vy * ai.car.vy) * 3.6:F0}/{v * 3.6:F0} ph {line.phase[ai.idx]} thr {ai.LastInput.throttle:F2} brk {ai.LastInput.brake:F2} tgt {ai.target * 3.6:F0} plan {ai.PlanSpeed(ai.idx) * 3.6:F0} | {Dbg(ai).Substring(0, Math.Min(Dbg(ai).Length, 110))}");
                        return false;
                    });
                    if (!done) continue;
                    { var ae = (int[])ai.GetType().GetField("attackEnds").GetValue(ai); for (int e = 0; e < 6; e++) ends[e] += ae[e]; atkSum += Cnt(ai, "attacksMade") - atk0; diveSum += Cnt(ai, "divesMade"); }
                    if (fblog) Console.WriteLine($"    == {cd.id} {t.pts[i].s:F0} {aiWho.name}: first {firstAtk:F1} back {backT:F1} gapEnd {gapEnd:F1}");
                    runs++; cRuns++; tot.Add(r); cT.Add(r); gapSum += gapEnd;
                    if (firstAtk >= 0) { tried++; cTried++; firstSum += firstAtk; }
                    if (backT >= 0) { back++; cBack++; backSum += backT; }
                }
            }
            Console.WriteLine($"  {cd.name,-28} {cRuns} passes: the rival attacked back in {cTried}, was back ahead in {cBack}; contacts {cT.events} (rival-caused {cT.aiFault})");
        }
        Console.WriteLine($"FIGHTBACK TOTAL (player {pld:F3}): {runs} passes; attacked back {tried} ({100.0 * tried / Math.Max(1, runs):F0} %, first after {firstSum / Math.Max(1, tried):F1} s); back ahead {back} ({100.0 * back / Math.Max(1, runs):F0} %, after {backSum / Math.Max(1, back):F1} s); gap at the end {gapSum / Math.Max(1, runs):F1} m; behind within 25 m {nearSum / Math.Max(1, runs):F1} s, within 9 m {closeSum / Math.Max(1, runs):F1} s a run; attacks {atkSum}, dives {diveSum}, ended [past {ends[0]}, door {ends[1]}, not gaining {ends[2]}, dive no overlap {ends[3]}, gave way {ends[4]}, lost {ends[5]}]; contacts {tot.events}, rival-caused {tot.aiFault}, player-caused {tot.plFault}");
    }
    if (what == "defend")
    {
        // Adi, Dec 10: "rivals defending their position". The "player" here sees the rival and attacks him as an AI does
        // (difficulty 1, Voss's aggression), from 0.5 s behind a rival at difficulty RVD (default 0.94: slower in the
        // corners and on the brakes) on every straight of passed2; 40 s. Counted: how often and how soon the player gets
        // by, the rival's defensive moves and exit covers, contacts.
        tPlSees = true;
        double rvd = double.Parse(Environment.GetEnvironmentVariable("RVD") ?? "0.94", CultureInfo.InvariantCulture);
        double defT = double.Parse(Environment.GetEnvironmentVariable("DEFT") ?? "40", CultureInfo.InvariantCulture); int aheadEnd = 0, nose = 0; var plEnds = new int[6];
        var drv = new[] { 1, 11 }; var tot = new TrafficTally(); int runs = 0, by = 0, defs0 = 0, exits = 0, plAtk = 0; double bySum = 0; double missSum = 0, offLSum = 0, distSum = 0;
        foreach (var cd in defs)
        {
            if (only != null && !only.Contains(cd.id)) continue;
            int ti = Array.IndexOf(defs, cd); var t = cd.Build(); var line = RacingLine.Compute(t, TCfg(false)); int N = t.N; double L = t.length;
            int cRuns = 0, cBy = 0, cDef = 0; var cT = new TrafficTally(); int lastSpot = -100000;
            for (int i = 0; i < N; i++)
            {
                if ((i - lastSpot) * t.ds < 250 || line.speed[i] < 50) continue;
                bool ok = true; for (int k = 0; k * t.ds < 200 && ok; k++) if (Math.Abs(line.curv[(i + k) % N]) > 0.003) ok = false;
                if (!ok) continue;
                lastSpot = i;
                foreach (int dv in drv)
                {
                    var aiWho = DriverProfile.Grid[dv]; double v0 = line.speed[i] * 0.97;
                    var pl = new AiDriver(t, line, TCfg(dmgFull), new DriverProfile { name = "PLAYER", pace = 1, consistency = 1, aggression = 0.95 }, TTune(ti), 1.0, 99);
                    var ai = new AiDriver(t, line, TCfg(dmgFull), aiWho, TTune(ti), rvd, dv + 1);
                    int pIdx = (i - (int)Math.Round(Math.Max(12, 0.5 * v0) / t.ds) + N) % N;
                    pl.Place(pIdx, line.off[pIdx], v0); ai.Place(i, line.off[i], v0); pl.lap += 2; ai.lap += 2;
                    double byT = -1, prog0 = ai.lap + (double)i / N;
                    double endGap = 0; bool everAhead = false;
                    var r = Run(t, line, new List<AiDriver> { ai }, pl, defT, 0, tm =>
                    {
                        if (pl.idx < 0 || ai.idx < 0) return false;
                        double gapM = (pl.progress - ai.progress) * L; endGap = gapM;
                        if (gapM > 0.5) everAhead = true;
                        if (byT < 0 && gapM > 6) byT = tm;
                        return false;
                    });
                    if (endGap > 6) aheadEnd++; if (everAhead) nose++; for (int e = 0; e < 6; e++) plEnds[e] += pl.attackEnds[e];
                    missSum += ai.missS; offLSum += ai.offLaneS; distSum += (ai.progress - prog0) * L; runs++; cRuns++; tot.Add(r); cT.Add(r); defs0 += Cnt(ai, "defMoves"); cDef += Cnt(ai, "defMoves"); exits += Cnt(ai, "exitCovers"); plAtk += Cnt(pl, "attacksMade");
                    if (byT >= 0) { by++; cBy++; bySum += byT; }
                }
            }
            Console.WriteLine($"  {cd.name,-28} {cRuns} runs: the player got by in {cBy}; defensive moves {cDef}; contacts {cT.events} (rival-caused {cT.aiFault})");
        }
        Console.WriteLine($"DEFEND PASSES ({defT:F0} s runs): nose ahead at some point {nose} of {runs}, clear ahead at some point {by}, clear ahead at the end {aheadEnd}; the attacker's attacks ended [past {plEnds[0]}, door {plEnds[1]}, not gaining {plEnds[2]}, dive no overlap {plEnds[3]}, gave way {plEnds[4]}, lost {plEnds[5]}]");
        Console.WriteLine($"DEFEND TOTAL (rival {rvd:F3}): {runs} runs; the player got by in {by} ({100.0 * by / Math.Max(1, runs):F0} %, after {bySum / Math.Max(1, by):F1} s); the player's attacks {plAtk}; the rival's defensive moves {defs0}, exits covered {exits}; contacts {tot.events}, rival-caused {tot.aiFault}, player-caused {tot.plFault}; the rival off the track {tot.offEvents} times ({tot.aiOffT:F1} s), resets {tot.resets - tot.plResets}; 2 m off his lane {missSum:F0} s, slowed for the arc back {offLSum:F0} s; the rival went {distSum / Math.Max(1, runs):F0} m a run");
        tPlSees = false;
    }
    if (what == "solo")
    {
        // every grid driver alone for 3 laps (no traffic): resets and 4-wheels-off of the solo driving itself (DF= as above)
        var sum = new TrafficTally();
        if (Environment.GetEnvironmentVariable("PACELOSS") is string plz)
        {
            for (int ti = 0; ti < defs.Length; ti++)
            {
                if (only != null && !only.Contains(defs[ti].id)) continue;
                var t = defs[ti].Build(); var line = RacingLine.Compute(t, TCfg(false)); int g = int.Parse(plz);
                var tu = TTune(ti); string ev(string k) => Environment.GetEnvironmentVariable(k); if (ev("TGRIP") != null) tu.grip *= double.Parse(ev("TGRIP"), CultureInfo.InvariantCulture); if (ev("TLOOK0") != null) tu.look0 *= double.Parse(ev("TLOOK0"), CultureInfo.InvariantCulture); if (ev("TLOOKV") != null) tu.lookV *= double.Parse(ev("TLOOKV"), CultureInfo.InvariantCulture);
                var d = new AiDriver(t, line, TCfg(false), DriverProfile.Grid[g], tu, 1, g + 1); int gi = t.GridIndex(0); d.Place(gi, line.off[gi]);
                int N = t.N; var va = new double[N]; var vp = new double[N]; var le = new double[N]; var th = new double[N]; var bk = new double[N];
                Run(t, line, new List<AiDriver> { d }, null, 4 * 200, 3, tm => { if (d.idx >= 0) { int k = d.idx; va[k] = Math.Sqrt(d.car.vx * d.car.vx + d.car.vy * d.car.vy); vp[k] = d.PlanSpeed(k); le[k] = d.lateral - line.off[k]; th[k] = d.LastInput.throttle; bk[k] = d.LastInput.brake; } return false; });
                for (int k = 0; k < N; k++) if (va[k] <= 0) { va[k] = va[(k + N - 1) % N]; vp[k] = vp[(k + N - 1) % N]; }
                var ta = new double[4]; var tp = new double[4]; var ln = new double[4]; double leS = 0, leM = 0; var thS = new double[4];
                for (int k = 0; k < N; k++)
                {
                    int k2 = (k + 5) % N, k0 = (k + N - 5) % N; double sl = (vp[k2] - vp[k0]) / (10 * t.ds);
                    int c = sl < -0.03 ? 0 : sl > 0.03 ? (Math.Abs(line.curv[k]) < 0.003 ? 2 : 1) : 3;   // 0 brake, 1 exit (accelerating in a bend), 2 straight, 3 corner / flat
                    ta[c] += line.ds[k] / Math.Max(5, va[k]); tp[c] += line.ds[k] / Math.Max(5, vp[k]); ln[c] += line.ds[k]; thS[c] += th[k] * line.ds[k];
                    leS += le[k] * le[k]; leM = Math.Max(leM, Math.Abs(le[k]));
                }
                if (Environment.GetEnvironmentVariable("PACEDUMP") != null) for (int k = 0; k < N; k += 5) Console.WriteLine($"    s {t.pts[k].s,5:F0} R {(Math.Abs(line.curv[k]) < 1e-4 ? 9999 : 1 / line.curv[k]),6:F0} off {line.off[k],5:F2} err {le[k],5:F2} plan {vp[k] * 3.6,4:F0} v {va[k] * 3.6,4:F0} d {(va[k] - vp[k]) * 3.6,5:F1} thr {th[k]:F2} brk {bk[k]:F2}");
                string[] nm = { "braking", "exit", "straight", "corner" }; double A = ta.Sum(), P = tp.Sum();
                Console.WriteLine($"  {defs[ti].name,-28} {DriverProfile.Grid[g].name}: best lap {d.bestLap:F2}, driven {A:F2} s vs his plan {P:F2} s ({100 * (A / P - 1):F2} %); line error rms {Math.Sqrt(leS / N):F2} m, max {leM:F2} m; tyres F {d.car.tyreTF:F0} R {d.car.tyreTR:F0} C, wear {d.car.wearF:F2}/{d.car.wearR:F2}");
                for (int c = 0; c < 4; c++) Console.WriteLine($"      {nm[c],-9} {ln[c],5:F0} m: driven {ta[c],6:F2} s, plan {tp[c],6:F2} s, loss {ta[c] - tp[c],5:F2} s, mean throttle {thS[c] / Math.Max(1, ln[c]):F2}");
            }
            return;
        }
        for (int ti = 0; ti < defs.Length; ti++)
        {
            if (only != null && !only.Contains(defs[ti].id)) continue;
            var t = defs[ti].Build(); var line = RacingLine.Compute(t, TCfg(false)); var row = new TrafficTally(); double bestSum = 0; int bestN = 0;
            for (int g = 0; g < DriverProfile.Grid.Length; g++)
            {
                var tu = TTune(ti); string ev(string k) => Environment.GetEnvironmentVariable(k);
                if (ev("TGRIP") != null) tu.grip *= double.Parse(ev("TGRIP"), CultureInfo.InvariantCulture);
                if (ev("TLOOK0") != null) tu.look0 *= double.Parse(ev("TLOOK0"), CultureInfo.InvariantCulture);
                if (ev("TLOOKV") != null) tu.lookV *= double.Parse(ev("TLOOKV"), CultureInfo.InvariantCulture);
                if (ev("TPREV") != null) tu.preview *= double.Parse(ev("TPREV"), CultureInfo.InvariantCulture);
                if (ev("TBRAKE") != null) tu.brakeUse *= double.Parse(ev("TBRAKE"), CultureInfo.InvariantCulture);
                var d = new AiDriver(t, line, TCfg(false), DriverProfile.Grid[g], tu, 1, g + 1); int gi = t.GridIndex(0); d.Place(gi, line.off[gi]); if (ev("PSCALE") != null) d.paceScale = double.Parse(ev("PSCALE"), CultureInfo.InvariantCulture);
                row.Add(Run(t, line, new List<AiDriver> { d }, null, 4 * 200, 3)); if (!double.IsNaN(d.bestLap)) { bestSum += d.bestLap; bestN++; }
            }
            Console.WriteLine($"  {defs[ti].name,-28} solo x{DriverProfile.Grid.Length}: resets {row.resets}, AI 4-wheels-off {row.aiOffT:F1} s ({row.offEvents} times), mean best lap {bestSum / Math.Max(1, bestN):F3} s");
            sum.Add(row);
        }
        Console.WriteLine($"SOLO TOTAL: resets {sum.resets}, AI 4-wheels-off {sum.aiOffT:F1} s ({sum.offEvents} times)");
    }
    return;
}

// ---- race test: dotnet run -- race [fuel | sc] ("fuel": start on a 70 kg race fuel load instead of qualifying trim;
// "sc": force a safety car on lap 2 and check the queue, no overtaking and the restart). RC=on: race control and
// tyre strategy on in the plain race test too (default off: the legacy race test).
// ---- load-time parts that are pure C#: dotnet run -c Release -- loadperf ----
if (args.Length > 0 && args[0] == "loadperf")
{
    double tb = 0, tl = 0, th = 0, ts = 0; double chk = 0;
    foreach (var def in FormulaSim.Circuits.All)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew(); var t = def.Build(); double a = sw.Elapsed.TotalMilliseconds;
        var line = RacingLine.Compute(t, new CarConfig()); double b = sw.Elapsed.TotalMilliseconds;
        var hf = new HeightField(t); double c = sw.Elapsed.TotalMilliseconds;
        // the world builder samples the ground for every terrain / scenery vertex: 200k samples as a stand-in
        var bb = t.Bounds(); var rng = new Random(1); double s0 = sw.Elapsed.TotalMilliseconds;
        for (int i = 0; i < 200000; i++) chk += hf.Sample(bb.minX + (bb.maxX - bb.minX) * rng.NextDouble(), bb.minY + (bb.maxY - bb.minY) * rng.NextDouble());
        for (int i = 0; i < 100000; i++) { var p = t.pts[i % t.N]; chk += hf.Sample(p.x + p.nx * (i % 13 - 6), p.y + p.ny * (i % 13 - 6)); }
        double d = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"  {def.name,-28} track {a,6:F0} ms  racing line {b - a,6:F0} ms  height field {c - b,6:F0} ms  300k samples {d - s0,5:F0} ms");
        tb += a; tl += b - a; th += c - b; ts += d - s0;
    }
    Console.WriteLine($"  total: track {tb:F0} ms, racing line {tl:F0} ms, height field {th:F0} ms, samples {ts:F0} ms (checksum {chk:R})");
    return;
}

// ---- CPU cost per 240 Hz tick: dotnet run -c Release -- perf [circuit] ----
// The game's loop for 22 cars (car 0 = "player": Nearest + WheelContact every tick; 21 rivals: Think, wall and
// contact at 60 Hz, WheelContact at 60 Hz, Step at 240 Hz). Prints ms per tick by part and bytes allocated per tick.
// LOD=1: the rivals' level of detail (AiLod) on, as the game runs them.
if (args.Length > 0 && args[0] == "perf")
{
    string cid = args.Length > 1 ? args[1] : "parkside"; int ti = Array.FindIndex(FormulaSim.Circuits.All, d => d.id == cid);
    var t = FormulaSim.Circuits.All[ti].Build(); var line = RacingLine.Compute(t, new CarConfig()); var hf = t.h != null ? new HeightField(t) : null;
    bool lod = Environment.GetEnvironmentVariable("LOD") == "1";
    int n = 22; var ds = new List<AiDriver>();
    for (int k = 0; k < n; k++) { var d = new AiDriver(t, line, new CarConfig(), DriverProfile.Grid[k % DriverProfile.Grid.Length], AiTuning.For(FormulaSim.Circuits.At(ti)), 1, k + 1); d.Place(t.GridIndex(k), (k % 2 == 0 ? 1 : -1) * 1.8); ds.Add(d); }
    double wall = Traffic.WallOffset(t); var lods = new AiLod[n]; var want = new int[n]; for (int k = 0; k < n; k++) { lods[k] = new AiLod(); want[k] = 1; }
    var sw = new System.Diagnostics.Stopwatch[5]; for (int k = 0; k < 5; k++) sw[k] = new System.Diagnostics.Stopwatch();
    string[] part = { "Think+wall (60 Hz)", "contact + LOD pick (60 Hz)", "Nearest+WheelContact", "car.Step", "grade (HeightField)" };
    long alloc0 = 0; double time = 0; int steps = 0, ticks = 240 * 180, warm = 240 * 20, pIdx = ds[0].idx;
    var all = new System.Diagnostics.Stopwatch();
    for (int s = 0; s < ticks + warm; s++)
    {
        if (s == warm) { foreach (var w in sw) w.Reset(); all.Restart(); alloc0 = GC.GetAllocatedBytesForCurrentThread(); }
        if (steps++ % 4 == 0)
        {
            sw[0].Start(); for (int k = 0; k < n; k++) { ds[k].Think(4 * H, time, ds, null, -1, 0); if (ds[k].idx >= 0) Traffic.Wall(ds[k].car, t.pts[ds[k].idx], ds[k].lateral, wall); } sw[0].Stop();
            sw[1].Start(); for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) Traffic.Collide(ds[i].car, ds[j].car);
            if (lod) for (int k = 1; k < n; k++) want[k] = time > 60 ? AiLod.WantFor(t, pIdx, k, ds) : 1; sw[1].Stop();
            sw[4].Start(); if (hf != null) for (int k = 1; k < n; k++) ds[k].car.grade = hf.GradeAlong(ds[k].car.x, ds[k].car.y, ds[k].car.heading, ds[k].idx); sw[4].Stop();
        }
        sw[2].Start();
        { var c0 = ds[0].car; var nr = t.Nearest(c0.x, c0.y, pIdx); pIdx = nr.idx; WheelContact.Update(t, line, c0, nr.idx, nr.lateral, 0.5, 0); }
        if (steps % 4 == 1) for (int k = 1; k < n; k++) WheelContact.Update(t, line, ds[k].car, ds[k].idx, ds[k].lateral, 0.5, 0);
        sw[2].Stop();
        sw[4].Start(); if (hf != null) ds[0].car.grade = hf.GradeAlong(ds[0].car.x, ds[0].car.y, ds[0].car.heading, ds[0].idx); sw[4].Stop();
        sw[3].Start();
        ds[0].car.Step(ds[0].LastInput, H);
        for (int k = 1; k < n; k++)
        {
            var d = ds[k];
            if (lod && lods[k].Tick(d.car, d.LastInput, H, want[k])) continue;
            d.car.Step(d.LastInput, H);
        }
        sw[3].Stop();
        time += H;
    }
    all.Stop(); long bytes = GC.GetAllocatedBytesForCurrentThread() - alloc0;
    Console.WriteLine($"perf {FormulaSim.Circuits.All[ti].name}, {n} cars, {ticks / 240} s at 240 Hz{(lod ? ", AI LOD on" : "")}: {all.Elapsed.TotalMilliseconds * 1000 / ticks:F1} us per tick ({all.Elapsed.TotalMilliseconds * 1000 / ticks / n:F2} us per car-tick), {all.Elapsed.TotalMilliseconds * 1000 / ticks * 4:F0} us per 60 fps frame");
    for (int k = 0; k < 5; k++) Console.WriteLine($"  {part[k],-24} {sw[k].Elapsed.TotalMilliseconds * 1000 / ticks,7:F2} us/tick");
    Console.WriteLine($"  allocated {bytes} bytes in {ticks} ticks ({(double)bytes / ticks:F1} B/tick)");
    return;
}

// ---- VSC delta check: dotnet run -c Release -- vsc ----
// A 22-car race with race control; when the leader starts lap 2 a VSC is forced. The 8th car becomes the "player":
// from then on it is driven by a stand-in for a human keeping RaceControl's VSC delta just above 0 (pure pursuit on
// the racing line, speed = the delta's own reference speed, nudged by the delta). Prints the distance and time gap to
// the car ahead at the VSC start and at the green flag, and the same for the AI pairs (they should keep theirs).
// RACEONLY=parkside,greenwood: circuits; DIFF=0.89: the rivals' difficulty (the game's DiffScale; default 1); TARGET=0.1: the
// delta the stand-in keeps (s).
if (args.Length > 0 && args[0] == "vsc")
{
    var only = Environment.GetEnvironmentVariable("RACEONLY")?.Split(',') ?? new[] { "parkside", "greenwood", "airfield", "marina", "test" };
    double diff = double.Parse(Environment.GetEnvironmentVariable("DIFF") ?? "1", CultureInfo.InvariantCulture);
    double target = double.Parse(Environment.GetEnvironmentVariable("TARGET") ?? "0.1", CultureInfo.InvariantCulture);
    Console.WriteLine($"VSC delta check: rivals' difficulty {diff:F2}, the player keeps the delta at +{target:F1} s");
    var tracks = Circuits(); double sumPl = 0, sumAi = 0; int nPl = 0, nAi = 0;
    for (int ti = 0; ti < tracks.Length; ti++)
    {
        if (!only.Contains(FormulaSim.Circuits.All[ti].id)) continue;
        var t = tracks[ti]; var line = RacingLine.Compute(t, new CarConfig()); int N = t.N;
        var hf = t.h != null ? new HeightField(t) : null;
        var ds = new List<AiDriver>(); int n = DriverProfile.Grid.Length;
        for (int k = 0; k < n; k++) { var d = new AiDriver(t, line, new CarConfig(), DriverProfile.Grid[k], AiTuning.For(FormulaSim.Circuits.At(ti)), diff, k + 1); d.Place(t.GridIndex(k), (k % 2 == 0 ? 1 : -1) * 1.8); ds.Add(d); }
        var rcx = new RaceControl(t, line, ti + 1) { totalLaps = 12 }; rcx.Init(n);
        for (int k = 0; k < n; k++) { ds[k].rc = rcx; ds[k].slot = k; }
        double Dist(int k) => ds[k].lap + (double)ds[k].idx / N;
        int[] Order() => Enumerable.Range(0, n).OrderByDescending(Dist).ToArray();
        int P = -1; double time = 0, deployAt = -1, endAt = -1; int steps = 0;
        int[] ord0 = null; double[] gap0 = null, gapT0 = null; double vscSumPl = 0, vscSumRef = 0, aiSumV = 0, aiSumRef = 0;
        // time gaps: when each car last passed each track point (the car behind passing the same point later)
        var passT = new double[n, N]; var lastIdx = new int[n]; for (int k = 0; k < n; k++) lastIdx[k] = -1;
        double GapT(int behind, int ahead) { int i = ds[behind].idx; return i < 0 ? double.NaN : time - passT[ahead, i]; }
        CarInput Follow(AiDriver me, double vt)
        {
            var c = me.car; int i = me.idx; double v = Math.Sqrt(c.vx * c.vx + c.vy * c.vy);
            double Ld = 5 + 0.22 * v; int ia = (i + Math.Max(1, (int)Math.Round(Ld / t.ds))) % N;
            double room = t.HalfWidth(ia) - 1.0, off = Math.Max(-room, Math.Min(room, line.off[ia]));
            var pa = t.pts[ia]; double tx = pa.x + pa.nx * off - c.x, ty = pa.y + pa.ny * off - c.y;
            double ch = Math.Cos(c.heading), sh = Math.Sin(c.heading), fx = ch * tx + sh * ty, fy = -sh * tx + ch * ty;
            double delta = Math.Atan(c.cfg.wheelbase * 2 * fy / Math.Max(1.0, fx * fx + fy * fy));
            double lockNow = c.lockAngle > 1e-4 ? c.lockAngle : c.cfg.maxLockDeg * Math.PI / 180;
            double err = vt - v, thr = Math.Max(0, Math.Min(1, err * 0.5)), brk = Math.Max(0, Math.Min(1, -err * 0.3));
            if (brk > 0.02) thr = 0;
            return new CarInput(Math.Max(-1, Math.Min(1, -delta / lockNow)), thr, brk);
        }
        CarInput plIn = default;
        while (time < 1200 && endAt < 0)
        {
            if (steps++ % 4 == 0)
            {
                for (int k = 0; k < n; k++) ds[k].Think(4 * H, time, ds, null, -1, 0);
                var before = rcx.flag;
                for (int k = 0; k < n; k++) rcx.Feed(k, ds[k]);
                rcx.Update(4 * H, time, time > 2);
                if (deployAt < 0 && ds.Max(d => d.lap) >= 2)
                {
                    var o = Order(); P = o[7]; rcx.playerSlot = P; rcx.ForceVsc(); deployAt = time; ord0 = o;
                    gap0 = new double[n]; gapT0 = new double[n];
                    for (int r = 1; r < n; r++) { gap0[o[r]] = (Dist(o[r - 1]) - Dist(o[r])) * t.length; gapT0[o[r]] = GapT(o[r], o[r - 1]); }
                }
                if (deployAt >= 0 && before != FormulaSim.Flag.Green && rcx.flag == FormulaSim.Flag.Green) endAt = time;
                if (P >= 0 && endAt < 0)
                {
                    // the stand-in driver: the delta's reference speed (RaceControl.VscRef) a little ahead, nudged by the delta
                    var me = ds[P]; double v = Math.Sqrt(me.car.vx * me.car.vx + me.car.vy * me.car.vy);
                    int ip = (me.idx + (int)Math.Round(0.35 * v / t.ds)) % N;
                    double vRef = Math.Min(rcx.VscRef(ip), rcx.VscRef(me.idx) + 1.5);
                    double vt = vRef * Math.Max(0.85, Math.Min(1.2, 1 + 0.3 * (rcx.vscDelta - target)));
                    plIn = Follow(me, vt); vscSumPl += v; vscSumRef += rcx.VscRef(me.idx);
                    // the rivals against the same reference at their own points (after the first 3 s of slowing down)
                    if (time > deployAt + 3)
                        for (int k = 0; k < n; k++) { if (k == P || ds[k].idx < 0) continue; var c = ds[k].car; aiSumV += Math.Sqrt(c.vx * c.vx + c.vy * c.vy); aiSumRef += rcx.VscRef(ds[k].idx); }
                }
            }
            for (int k = 0; k < n; k++)
            {
                var d = ds[k];
                if (steps % 4 == 1) WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1);
                if (hf != null && steps % 4 == 1) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx);
                d.car.Step(k == P && endAt < 0 ? plIn : d.LastInput, H);
            }
            time += H;
            for (int k = 0; k < n; k++)
            {
                int i = ds[k].idx; if (i < 0 || i == lastIdx[k]) continue;
                if (lastIdx[k] >= 0) for (int j = (lastIdx[k] + 1) % N, g = 0; g < 40; j = (j + 1) % N, g++) { passT[k, j] = time; if (j == i) break; }
                else passT[k, i] = time;
                lastIdx[k] = i;
            }
        }
        if (P < 0 || endAt < 0) { Console.WriteLine($"  {CircuitNames[ti]}: no VSC run"); continue; }
        var o1 = ord0; int A = -1; for (int r = 1; r < n; r++) if (o1[r] == P) A = o1[r - 1];
        double g1 = (Dist(A) - Dist(P)) * t.length, gt1 = GapT(P, A);
        double aiD = 0, aiT = 0; int aiN = 0;
        for (int r = 1; r < n; r++)
        {
            int k = o1[r], a = o1[r - 1]; if (k == P || a == P) continue;
            double gd = (Dist(a) - Dist(k)) * t.length; if (gap0[k] > 300 || ds[k].recovered) continue; // close pairs only
            aiD += gd - gap0[k]; aiT += GapT(k, a) - gapT0[k]; aiN++;
        }
        Console.WriteLine($"  {CircuitNames[ti],-28} VSC {endAt - deployAt:F0} s: player (P8) to the car ahead {gap0[P]:F0} m / {gapT0[P]:F2} s -> {g1:F0} m / {gt1:F2} s "
                        + $"({g1 - gap0[P]:+0;-0} m, {gt1 - gapT0[P]:+0.00;-0.00} s), delta at the end {rcx.vscDelta:+0.00;-0.00} s, speed {vscSumPl / Math.Max(1, vscSumRef) * 100:F1}% of the reference, pen {rcx.penalty:F0} s; rivals {aiSumV / Math.Max(1, aiSumRef) * 100:F1}% of it; AI pairs: mean {aiD / Math.Max(1, aiN):+0;-0} m / {aiT / Math.Max(1, aiN):+0.00;-0.00} s");
        sumPl += g1 - gap0[P]; nPl++; sumAi += aiD / Math.Max(1, aiN); nAi++;
    }
    Console.WriteLine($"VSC: player's gap to the car ahead grew {sumPl / Math.Max(1, nPl):+0;-0} m on average (AI pairs {sumAi / Math.Max(1, nAi):+0;-0} m)");
    return;
}

// the game's slipstream (GameManager.UpdateTow): each car's tow from the nearest car 2-60 m ahead within 2.5 m sideways
void GameTow(Track t, IList<AiDriver> cs)
{
    int N = t.N, m = cs.Count;
    for (int k = 0; k < m; k++)
    {
        var me = cs[k]; double best = 0; if (me.idx < 0) { me.car.tow = 0; continue; }
        for (int j = 0; j < m; j++)
        {
            if (j == k || cs[j].idx < 0) continue;
            int d = cs[j].idx - me.idx; if (d > N / 2) d -= N; else if (d < -N / 2) d += N;
            double gap = d * t.ds; if (gap < 2 || gap > 60) continue;
            double side = Math.Abs(cs[j].lateral - me.lateral); if (side > 2.5) continue;
            best = Math.Max(best, (1 - gap / 60) * (1 - side / 2.5));
        }
        me.car.tow = best;
    }
}

if (args.Length > 0 && args[0] == "duo")
{
    // Adi, Dec 19: two cars only. The P11 driver (LEAD, default L. Strand) starts just ahead, Arden (CHASER) right behind
    // him; LAPS laps (DRS / OT, tow, contact, no damage). Does the faster car pass, how soon, and how did his attacks end?
    int laps = int.Parse(Environment.GetEnvironmentVariable("LAPS") ?? "10"), cls = int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "2");
    double lvl = double.Parse(Environment.GetEnvironmentVariable("LEVEL") ?? "1", CultureInfo.InvariantCulture);
    var grid = DriverProfile.Grid;
    int iL = Array.FindIndex(grid, g => g.name == (Environment.GetEnvironmentVariable("LEAD") ?? "Strand")), iC = Array.FindIndex(grid, g => g.name == (Environment.GetEnvironmentVariable("CHASER") ?? "Arden"));
    CarConfig Car() { var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; c.fuel = false; return c; }
    string[] endNames = { "past", "door closed", "not gaining", "dive no overlap", "gave way", "lost sight" };
    Console.WriteLine($"duo: {grid[iC].name} (pace {grid[iC].pace:F2}) behind {grid[iL].name} (pace {grid[iL].pace:F2}), {laps} laps, level {lvl:F2}");
    foreach (var id in (Environment.GetEnvironmentVariable("CIRCUITS") ?? "parkside,greenwood,airfield,redsun,redhill").Split(','))
    {
        var def = FormulaSim.Circuits.All.First(d => d.id == id); int ci = Array.IndexOf(FormulaSim.Circuits.All, def);
        var t = def.Build(); var line = RacingLine.Compute(t, Car()); var tune = AiTuning.ForGame(FormulaSim.Circuits.At(ci), cls, 36); var hf = t.h != null ? new HeightField(t) : null;
        var ot = new OvertakeRule(t, line);
        var L = new AiDriver(t, line, Car(), grid[iL], tune, lvl, 11); L.Place(t.GridIndex(0), 1.8); L.PlanRace(laps, 0, 11);
        var C = new AiDriver(t, line, Car(), grid[iC], tune, lvl, 12); C.Place(t.GridIndex(1), -1.8); C.PlanRace(laps, 0, 11);   // (the same tyre plan as the leader)
        var list = new List<AiDriver> { L, C }; double time = 0, firstPass = -1, flip = 0, close = 0, raceT = 0; int steps = 0, changes = 0, recC = 0, recL = 0, hits = 0; bool cAhead = false;
        var gapLap = new List<string>(); int lastLap = C.lap;
        string dumpDir = Environment.GetEnvironmentVariable("DUMP"); StreamWriter dw = null;
        if (dumpDir != null)
        {
            Directory.CreateDirectory(dumpDir);
            using (var tw = new StreamWriter(Path.Combine(dumpDir, id + "_track.csv")))
            { tw.WriteLine("s,x,y,nx,ny,half,lineoff,linev"); for (int k = 0; k < t.N; k++) { var pp = t.pts[k]; tw.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{pp.s:F1},{pp.x:F2},{pp.y:F2},{pp.nx:F4},{pp.ny:F4},{t.HalfWidth(k):F2},{line.off[k]:F2},{line.speed[k] * 3.6:F1}")); } }
            dw = new StreamWriter(Path.Combine(dumpDir, id + "_cars.csv"));
            dw.WriteLine("t,car,x,y,hd,kmh,thr,brk,steer,lap,s,lat,lineoff,plan,drs,tow,mode,cap,path,rv,vy");
        }
        while (time < 200 * (laps + 2) && Math.Max(L.lap, C.lap) <= laps)
        {
            if (steps++ % 4 == 0)
            {
                L.Think(4 * H, time, list, null, -1, 0); C.Think(4 * H, time, list, null, -1, 0);
                if (L.recovered) recL++; if (C.recovered) recC++;
                GameTow(t, list);
                foreach (var d in list) { ot.Update(d.car, d.idx, time, d.lap >= 2); ot.DrsIn(d.car, true, 4 * H); }
                if (Traffic.Collide(L.car, C.car)) hits++;
                bool now = C.progress > L.progress;
                if (now != cAhead) { if (flip == 0) flip = time; if (time - flip > 3) { cAhead = now; changes++; if (now && firstPass < 0) firstPass = time; flip = 0; } } else flip = 0;
                double v = Math.Max(10, Math.Sqrt(C.car.vx * C.car.vx + C.car.vy * C.car.vy)), g = (L.progress - C.progress) * t.length / v;
                if (C.lap >= 2) { raceT += 4 * H; if (g > 0 && g < 1.0) close += 4 * H; }
                if (C.lap != lastLap) { lastLap = C.lap; gapLap.Add($"{g:+0.0;-0.0}"); }
                if (dw != null && (steps / 4) % 2 == 0)
                    for (int q2 = 0; q2 < 2; q2++)
                    {
                        var d = q2 == 0 ? C : L; if (d.idx < 0) continue; var cd = d.CraftDebug; int mi = cd.IndexOf("mode "); string md = mi >= 0 ? cd.Substring(mi + 5, 1) : "?"; string Tok(string k) { int a2 = cd.IndexOf(" " + k + " "); if (a2 < 0) return "-1"; a2 += k.Length + 2; int b2 = cd.IndexOf(' ', a2); return b2 < 0 ? cd.Substring(a2) : cd.Substring(a2, b2 - a2); }
                        dw.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{time:F3},{q2},{d.car.x:F2},{d.car.y:F2},{d.car.heading:F4},{Math.Sqrt(d.car.vx * d.car.vx + d.car.vy * d.car.vy) * 3.6:F1},{d.LastInput.throttle:F2},{d.LastInput.brake:F2},{d.LastInput.steer:F2},{d.lap},{t.pts[d.idx].s:F1},{d.lateral:F2},{line.off[d.idx]:F2},{d.PlanSpeed(d.idx) * 3.6:F1},{(d.car.aeroX > 0.5 ? 1 : 0)},{d.car.tow:F2},{md},{Tok("cap")},{Tok("path")},{d.car.r * Math.Sqrt(d.car.vx * d.car.vx + d.car.vy * d.car.vy):F2},{d.car.vy:F2}"));
                    }
            }
            foreach (var d in list)
            {
                if (steps % 4 == 1) { WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); }
                d.car.Step(d.LastInput, H);
            }
            time += H;
        }
        dw?.Dispose();
        var ends = string.Join(", ", Enumerable.Range(0, 6).Where(e => C.attackEnds[e] > 0).Select(e => $"{endNames[e]} {C.attackEnds[e]}"));
        Console.WriteLine($"  {def.name,-14} {(cAhead ? "PASSED" : "stuck ")} first pass {(firstPass < 0 ? "never" : $"{firstPass:F0} s (lap {1 + firstPass / (line.lapTime * 1.12):F0})")}, lead changes {changes}, within 1 s for {100 * close / Math.Max(1e-9, raceT):F0} % of laps 2+, his attacks {C.attackEnds.Sum()} ({ends}), dives {C.divesMade}, contacts {hits}, resets {recC}/{recL}");
        Console.WriteLine($"     gap to the leader each lap (s, + = behind): {string.Join(" ", gapLap)}");
    }
    return;
}

if (args.Length > 0 && args[0] == "solopace")
{
    // Adi, Dec 19 ("the lap time of the drivers at 11th place compared to Arden, how much speed he can get without any
    // traffic"): every grid driver alone on the track in the race car (36 % downforce, Real level), LAPS laps from a
    // rolling start; laps 2.. averaged. The grid order is the climb's qualifying (ProfileLap x Ratio).
    int laps = int.Parse(Environment.GetEnvironmentVariable("LAPS") ?? "4"), cls = int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "2");
    double lvl = double.Parse(Environment.GetEnvironmentVariable("LEVEL") ?? "1", CultureInfo.InvariantCulture);
    var grid = DriverProfile.Grid; int n = grid.Length;
    CarConfig Car() { var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; c.fuel = false; return c; }
    var sumGap = new double[n]; int nc = 0;
    foreach (var id in (Environment.GetEnvironmentVariable("CIRCUITS") ?? "parkside,greenwood,thunderhills,airfield,redsun").Split(','))
    {
        var def = FormulaSim.Circuits.All.First(d => d.id == id); int ci = Array.IndexOf(FormulaSim.Circuits.All, def);
        var t = def.Build(); var line = RacingLine.Compute(t, Car()); var tune = AiTuning.ForGame(FormulaSim.Circuits.At(ci), cls, 36); var hf = t.h != null ? new HeightField(t) : null;
        var q = new double[n]; for (int k = 0; k < n; k++) q[k] = QualiPace.ProfileLap(line, Car(), tune, lvl, grid[k].pace) * QualiPace.Ratio(t, line, Car, tune, lvl, grid[k].pace, hf);
        var order = Enumerable.Range(0, n).OrderBy(k => q[k]).ToArray();
        var avg = new double[n]; var best = new double[n];
        Par.For(0, n, k =>
        {
            var d = new AiDriver(t, line, Car(), grid[k], tune, lvl, k + 1); d.Place(t.GridIndex(0), 0); d.PlanRace(laps, 0, k + 1);
            var list = new List<AiDriver> { d }; double time = 0, lapStart = -1; int steps = 0, lastLap = d.lap; var lt = new List<double>();
            while (time < 200 * (laps + 1) && lt.Count < laps)
            {
                if (steps++ % 4 == 0) d.Think(4 * H, time, list, null, -1, 0);
                if (steps % 4 == 1) { WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); }
                d.car.Step(d.LastInput, H); time += H;
                if (d.lap != lastLap) { if (lapStart >= 0) lt.Add(time - lapStart); lapStart = time; lastLap = d.lap; }
            }
            var fl = lt.Skip(1).ToList(); avg[k] = fl.Count > 0 ? fl.Average() : double.NaN; best[k] = fl.Count > 0 ? fl.Min() : double.NaN;
        });
        int star = 0; Console.WriteLine($"  {def.name} ({id}): alone, laps 2-{laps} average, gap to {grid[star].name}");
        for (int pos = 0; pos < n; pos++) { int k = order[pos]; Console.WriteLine($"    Q{pos + 1,-2} {grid[k].name,-15} {grid[k].team,-9} pace {grid[k].pace:F2}  quali-sim {q[k]:F2}  avg {avg[k]:F2}  best {best[k]:F2}  {(k == star ? "" : $"+{avg[k] - avg[star]:F2} s/lap")}"); sumGap[k] += avg[k] - avg[star]; }
        nc++;
    }
    Console.WriteLine("AVERAGE gap to Arden per lap: " + string.Join(", ", Enumerable.Range(0, n).OrderBy(k => sumGap[k]).Select(k => $"{grid[k].name} {(sumGap[k] / nc):+0.00;-0.00}")));
    return;
}

if (args.Length > 0 && args[0] == "climb")
{
    // Adi, Dec 19: "what happens when we put our top driver at the 11th place and race? how much overtakes can he do, how
    // much can he defend? how much through DRS or slipstream?" The game's rivals at Real level (36 % downforce, damage,
    // race control, the game's detection points: DRS for Rookie / Challenger, Overtake Mode for Premier), grid by
    // qualifying except driver STAR (default 0, K. Arden) on slot SLOT (default 10 = 11th). Each pass by him (he moves
    // ahead of a car and stays ahead 5 s; not within 40 s of either car's pit stop, a re-pass of the same car within 20 s once) is counted as: DRS / Overtake Mode (wing open or OT on in the last 2 s),
    // slipstream (tow over 0.15 in the last 2 s), else on the brakes / in a corner. Attacks on him: a car within 0.6 s
    // behind for 2 s or more; held = the attack ended without the pass.
    int laps = int.Parse(Environment.GetEnvironmentVariable("LAPS") ?? "10"), star = int.Parse(Environment.GetEnvironmentVariable("STAR") ?? "0"), slotS = int.Parse(Environment.GetEnvironmentVariable("SLOT") ?? "10");
    int cls = int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "2"), seedX = int.Parse(Environment.GetEnvironmentVariable("SEED") ?? "0"); int meRec = 0; var lastHit = Enumerable.Repeat(-99.0, 30).ToArray(); var maxSlip = new double[30]; var maxSlipT = new double[30]; var relLat = new double[30]; var offLineT = new double[30]; var resWhy = new Dictionary<string, int>(); var allSnaps = Enumerable.Range(0, 30).Select(_ => new Queue<string>()).ToArray(); var allRec = new int[DriverProfile.Grid.Length]; var slotRec = new int[DriverProfile.Grid.Length]; var snaps = new Queue<string>(); double lvl = double.Parse(Environment.GetEnvironmentVariable("LEVEL") ?? "1", CultureInfo.InvariantCulture);
    var ids = (Environment.GetEnvironmentVariable("CIRCUITS") ?? "marina,greenwood,parkside,airfield,thunderhills,redhill,redsun,goldvalley,alpinering,sanddunes").Split(',');
    var grid = DriverProfile.Grid; int n = grid.Length;
    CarConfig Car() { var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; c.fuel = false; c.damage = true; return c; }
    int tDrs = 0, tTow = 0, tBrake = 0, tLost = 0, tAtt = 0, tHeld = 0, tSum = 0; var finishes = new List<int>();
    Console.WriteLine($"climb: {grid[star].name} from P{slotS + 1}, {CarConfig.ClassNames[cls]}, level {lvl:F2}, {laps} laps");
    for (int r = 0; r < ids.Length; r++)
    {
        var def = FormulaSim.Circuits.All.First(d => d.id == ids[r]); int ci = Array.IndexOf(FormulaSim.Circuits.All, def);
        var t = def.Build(); var line = RacingLine.Compute(t, Car()); var tune = AiTuning.ForGame(FormulaSim.Circuits.At(ci), cls, 36); var hf = t.h != null ? new HeightField(t) : null;
        var q = new double[n];
        for (int k = 0; k < n; k++) q[k] = QualiPace.ProfileLap(line, Car(), tune, lvl, grid[k].pace) * QualiPace.Ratio(t, line, Car, tune, lvl, grid[k].pace, hf);
        var rest = Enumerable.Range(0, n).Where(k => k != star).OrderBy(k => q[k]).ToList(); rest.Insert(Math.Min(slotS, rest.Count), star); var order = rest.ToArray();
        var rcx = new RaceControl(t, line, r + 1 + seedX * 31) { totalLaps = laps }; rcx.Init(n); var ot = new OvertakeRule(t, line);
        var ds = new AiDriver[n];
        for (int slot = 0; slot < n; slot++) { int k = order[slot]; var d = new AiDriver(t, line, Car(), grid[k], tune, lvl, k + 1 + r * 97 + seedX * 7919); d.Place(t.GridIndex(slot), (slot % 2 == 0 ? 1 : -1) * 1.8); d.rc = rcx; d.slot = k; d.PlanRace(laps, 0, k + 1 + r * 97 + seedX * 7919); ds[k] = d; }
        var list = ds.ToList(); double time = 0; int steps = 0;
        var ahead = new bool[n]; for (int k = 0; k < n; k++) ahead[k] = Array.IndexOf(order, k) < slotS; // car k is ahead of the star
        var flipT = new double[n]; var lastDrs = -99.0; var lastTow = -99.0; var attT = new double[n]; var attOn = new bool[n];
        int drs = 0, tow = 0, brk = 0, lost = 0, att = 0, held = 0; double trT = 0, trFol = 0, trStrF = 0, trStrFLift = 0, trStrFBrk = 0, trStrFBrkAheadNot = 0, trStrFAheadFaster = 0, trStrA = 0, trStrALift = 0, trStrABrk = 0; var gapAs = new List<double>(); var gapBs = new List<double>(); var prevBk = new double[n]; int epK = -1; double epT = 0, epGap0 = 0, epMin = 0, epMeB = double.NaN; bool epAlong = false; var bkDiff = new List<double>(); var bkClose = new List<double>(); int epAIdx = 0, epN = 0, epAlongN = 0, epEarly = 0, epNoBrake = 0; var pitT = new double[n]; var lastEv = new double[n]; var stops0 = new int[n];
        for (int k = 0; k < n; k++) { pitT[k] = -99; lastEv[k] = -99; }
        double limit = q.Min() * (laps + 3) + 120;
        while (time < limit && list.Max(d => d.lap) <= laps)
        {
            if (steps++ % 4 == 0)
            {
                for (int k = 0; k < n; k++) { ds[k].Think(4 * H, time, list, null, -1, 0); if (ds[k].recovered) { string why = time - lastHit[k] < 4 ? "contact" : maxSlip[k] > 25 && time - maxSlipT[k] < 4 ? "spin" : "wide"; resWhy[why] = resWhy.GetValueOrDefault(why) + 1; if (Environment.GetEnvironmentVariable("RESALL") == "2") Console.WriteLine("      " + string.Join("\n      ", allSnaps[k])); if (Environment.GetEnvironmentVariable("RESALL") != null) Console.WriteLine($"    reset {grid[k].name} {why} at {t.pts[Math.Max(0, ds[k].idx)].s:F0} m lap {ds[k].lap} t {time:F0} (off the line since {time - offLineT[k]:F1} s, phase {line.phase[Math.Max(0, ds[k].idx)]})"); allRec[k]++; slotRec[Array.IndexOf(order, k)]++; } if (k == star && ds[k].recovered) { meRec++; if (Environment.GetEnvironmentVariable("RESDBG") == "1") { Console.WriteLine($"    RESET t {time:F0} lap {ds[k].lap} at {t.pts[ds[k].idx].s:F0} m | {string.Join(" || ", snaps)}"); } } }
                if (Environment.GetEnvironmentVariable("RESALL") == "2" && steps % 60 == 1) for (int k = 0; k < n; k++) { var dk = ds[k]; if (dk.idx < 0) continue; double nb = 1e9, nl = 0; for (int kk = 0; kk < n; kk++) if (kk != k && ds[kk].idx >= 0) { int dd = ds[kk].idx - dk.idx; if (dd > t.N / 2) dd -= t.N; else if (dd < -t.N / 2) dd += t.N; if (Math.Abs(dd * t.ds) < Math.Abs(nb)) { nb = dd * t.ds; nl = ds[kk].lateral - dk.lateral; } }
                    allSnaps[k].Enqueue($"{time:F1}s {t.pts[dk.idx].s:F0}m v {Math.Sqrt(dk.car.vx * dk.car.vx + dk.car.vy * dk.car.vy) * 3.6:F0} plan {dk.PlanSpeed(dk.idx) * 3.6:F0} lat {dk.lateral:F1} line {line.off[dk.idx]:F1} slip {Math.Atan2(dk.car.vy, Math.Max(5, dk.car.vx)) * 57.3:F0} steer {dk.LastInput.steer:F2} thr {dk.LastInput.throttle:F1} brk {dk.LastInput.brake:F1} near {nb:F0}m/{nl:F1} | {dk.CraftDebug}"); if (allSnaps[k].Count > 14) allSnaps[k].Dequeue(); }
                if (steps % 60 == 1) { var me0 = ds[star]; double nb = 1e9; for (int kk = 0; kk < n; kk++) if (kk != star && ds[kk].idx >= 0 && me0.idx >= 0) { int dd = ds[kk].idx - me0.idx; if (dd > t.N / 2) dd -= t.N; else if (dd < -t.N / 2) dd += t.N; if (Math.Abs(dd * t.ds) < Math.Abs(nb)) nb = dd * t.ds; }
                    snaps.Enqueue($"{time:F1}s {(me0.idx >= 0 ? t.pts[me0.idx].s : -1):F0}m v {Math.Sqrt(me0.car.vx * me0.car.vx + me0.car.vy * me0.car.vy) * 3.6:F0} lat {me0.lateral:F1} slip {Math.Atan2(me0.car.vy, Math.Max(5, me0.car.vx)) * 57.3:F0}deg steer {me0.LastInput.steer:F2} curv {line.curv[Math.Max(0, me0.idx)] * 1000:F1} r {me0.car.r:F2} thr {me0.LastInput.throttle:F1} brk {me0.LastInput.brake:F1} near {nb:F0}m dmg {(me0.car.damage.Any ? "Y" : "n")} {me0.CraftDebug}"); if (snaps.Count > 16) snaps.Dequeue(); }
                for (int k = 0; k < n; k++) rcx.Feed(k, ds[k]);
                rcx.Update(4 * H, time, time > 2);
                GameTow(t, list);
                bool race = !rcx.NoOvertaking;
                for (int k = 0; k < n; k++) { ot.Update(ds[k].car, ds[k].idx, time, race && ds[k].lap >= 2); ot.DrsIn(ds[k].car, true, 4 * H); }
                for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) if (Traffic.Collide(ds[i].car, ds[j].car)) { lastHit[i] = time; lastHit[j] = time; }
                for (int k = 0; k < n; k++) { var dk = ds[k]; if (dk.idx < 0) continue; double sl = Math.Abs(Math.Atan2(dk.car.vy, Math.Max(5, dk.car.vx))) * 57.3; if (sl > maxSlip[k] || time - maxSlipT[k] > 3) { maxSlip[k] = sl; maxSlipT[k] = time; } double rl = dk.lateral - line.off[dk.idx]; if (Math.Abs(rl) > 2.5 && Math.Abs(relLat[k]) <= 2.5) offLineT[k] = time; relLat[k] = rl; }
                var me = ds[star];
                // TRACE: the car ahead of him in his lane (within 2.1 m sideways, 150 m), the car behind; his inputs on the straights
                if (me.idx >= 0 && me.lap >= 2 && !me.InPit && !rcx.NoOvertaking)
                {
                    int N = t.N; double bestA = 1e9, bestB = 1e9; int ka = -1;
                    for (int k = 0; k < n; k++)
                    {
                        if (k == star || ds[k].idx < 0 || ds[k].InPit) continue;
                        int dd = ds[k].idx - me.idx; if (dd > N / 2) dd -= N; else if (dd < -N / 2) dd += N; double gm = dd * t.ds;
                        if (gm > 0 && gm < bestA && Math.Abs(ds[k].lateral - me.lateral) < 2.1) { bestA = gm; ka = k; }
                        if (gm < 0 && -gm < bestB) bestB = -gm;
                    }
                    double vme = Math.Sqrt(me.car.vx * me.car.vx + me.car.vy * me.car.vy);
                    bool str = line.phase[me.idx] > 0 && Math.Abs(line.curv[me.idx]) < 0.004;
                    var inp = me.LastInput;
                    trT += 4 * H;
                    if (bestA < 150) { trFol += 4 * H; double gs = bestA / Math.Max(10, vme); gapAs.Add(gs); }
                    if (bestB < 150) gapBs.Add(bestB / Math.Max(10, vme));
                    if (str)
                    {
                        if (bestA < 80 && ka >= 0)
                        {
                            trStrF += 4 * H; if (inp.throttle < 0.9) trStrFLift += 4 * H; if (inp.brake > 0.05) trStrFBrk += 4 * H;
                            if (inp.brake > 0.05 && ds[ka].LastInput.brake < 0.05) trStrFBrkAheadNot += 4 * H;
                            if (ds[ka].car.vx > me.car.vx) trStrFAheadFaster += 4 * H;
                        }
                        else if (bestA > 200 || ka < 0) { trStrA += 4 * H; if (inp.throttle < 0.9) trStrALift += 4 * H; if (inp.brake > 0.05) trStrABrk += 4 * H; }
                    }
                }
                // TRACE, corners: each braking zone of a car just ahead of him (0-60 m, within 4 m sideways): where he starts
                // braking against it (+ later, - earlier, m), how much he closes up in it, and whether he gets alongside
                if (me.idx >= 0 && me.lap >= 2 && !me.InPit && !rcx.NoOvertaking)
                {
                    int N = t.N;
                    double GapTo(int k) { int dd = ds[k].idx - me.idx; if (dd > N / 2) dd -= N; else if (dd < -N / 2) dd += N; return dd * t.ds; }
                    if (epK < 0)
                    {
                        for (int k = 0; k < n; k++)
                        {
                            if (k == star || ds[k].idx < 0 || ds[k].InPit) continue;
                            double gm = GapTo(k);
                            if (ds[k].LastInput.brake >= 0.3 && prevBk[k] < 0.3 && gm > 0 && gm < 60 && Math.Abs(ds[k].lateral - me.lateral) < 4 && me.LastInput.brake < 0.3)
                            { epK = k; epAIdx = ds[k].idx; epT = time; epGap0 = gm; epMin = gm; epMeB = double.NaN; epAlong = false; break; }
                        }
                    }
                    else
                    {
                        double gm = GapTo(epK);
                        if (double.IsNaN(epMeB) && me.LastInput.brake >= 0.3) { int db = me.idx - epAIdx; if (db > N / 2) db -= N; else if (db < -N / 2) db += N; epMeB = db * t.ds; }
                        epMin = Math.Min(epMin, gm);
                        if (Math.Abs(ds[epK].lateral - me.lateral) > 1.8 && gm < 6.5) epAlong = true;
                        if ((ds[epK].LastInput.brake < 0.05 && ds[epK].LastInput.throttle > 0.5) || time - epT > 8 || gm < -2)
                        {
                            epN++; if (epAlong || gm < -2) epAlongN++; bkClose.Add(epGap0 - epMin);
                            if (double.IsNaN(epMeB)) epNoBrake++; else { bkDiff.Add(epMeB); if (epMeB < -5) epEarly++; }
                            epK = -1;
                        }
                    }
                }
                for (int k = 0; k < n; k++) prevBk[k] = ds[k].LastInput.brake;
                for (int k = 0; k < n; k++) if (ds[k].pitStops != stops0[k]) { stops0[k] = ds[k].pitStops; pitT[k] = time; }
                if (me.car.aeroX > 0.5 && cls != 0 || me.car.otOn) lastDrs = time;
                if (me.car.tow > 0.15) lastTow = time;
                double v = Math.Max(10, Math.Sqrt(me.car.vx * me.car.vx + me.car.vy * me.car.vy));
                for (int k = 0; k < n; k++)
                {
                    if (k == star) continue;
                    bool nowAhead = ds[k].progress > me.progress;
                    if (nowAhead != ahead[k]) { if (double.IsNaN(flipT[k]) || flipT[k] == 0) flipT[k] = time; if (time - flipT[k] >= 5)
                    {
                        bool real = !ds[k].InPit && !me.InPit && Math.Abs(ds[k].progress - me.progress) < 0.5 // not a pit stop, not lapping
                            && time - pitT[k] > 40 && time - pitT[star] > 40 && time - lastEv[k] > 20; // a stop's places, a back-and-forth battle: once
                        lastEv[k] = time;
                        if (Environment.GetEnvironmentVariable("CLDBG") == "1") Console.WriteLine($"    t {time:F0} lap {me.lap} {(nowAhead ? "LOST to" : "passed")} {grid[k].name} {(real ? "" : "(pit / lap)")} drs {time - lastDrs:F1} tow {time - lastTow:F1} pit {ds[k].InPit}/{me.InPit} pitStops {ds[k].pitStops}/{me.pitStops}");
                        if (real) { if (!nowAhead) { if (time - lastDrs < 5) drs++; else if (time - lastTow < 5) tow++; else brk++; }
                        else lost++; }
                        ahead[k] = nowAhead; flipT[k] = 0;
                        if (attOn[k] && nowAhead) { attOn[k] = false; } // the attack ended with the pass
                    } }
                    else flipT[k] = 0;
                    // attacks on the star: k behind him, within 0.6 s
                    double gapS = (me.progress - ds[k].progress) * t.length / v;
                    if (!ahead[k] && gapS > 0 && gapS < 0.6) { attT[k] += 4 * H; if (attT[k] >= 2 && !attOn[k]) { attOn[k] = true; att++; } }
                    else if (!ahead[k]) { if (attOn[k] && gapS > 1.0) { held++; attOn[k] = false; } if (gapS > 0.6) attT[k] = 0; }
                }
            }
            for (int k = 0; k < n; k++)
            {
                var d = ds[k];
                if (steps % 4 == 1) { WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); }
                d.car.Step(d.LastInput, H);
            }
            time += H;
        }
        int fpos = 1 + Enumerable.Range(0, n).Count(k => k != star && ds[k].progress > ds[star].progress);
        finishes.Add(fpos);
        if (Environment.GetEnvironmentVariable("TRACE") == "1")
        {
            gapAs.Sort(); gapBs.Sort(); double P(List<double> l, double f) => l.Count == 0 ? double.NaN : l[(int)(f * (l.Count - 1))];
            Console.WriteLine($"    behind a car (in his lane, within 150 m) {100 * trFol / Math.Max(trT, 1e-9):F0} % of the race; gap to it: median {P(gapAs, 0.5):F2} s, 10 % {P(gapAs, 0.1):F2} s, 90 % {P(gapAs, 0.9):F2} s; car behind him median {P(gapBs, 0.5):F2} s");
            Console.WriteLine($"    on the straights within 80 m behind a car ({trStrF:F0} s): lifting {100 * trStrFLift / Math.Max(trStrF, 1e-9):F0} %, braking {100 * trStrFBrk / Math.Max(trStrF, 1e-9):F0} % (while the car ahead is not braking {100 * trStrFBrkAheadNot / Math.Max(trStrF, 1e-9):F0} %), the car ahead faster than him {100 * trStrFAheadFaster / Math.Max(trStrF, 1e-9):F0} %");
            bkDiff.Sort(); bkClose.Sort();
            Console.WriteLine($"    braking zones behind a car (0-60 m ahead, {epN}): his brake point vs the car ahead's median {P(bkDiff, 0.5):+0;-0} m (10 % {P(bkDiff, 0.1):+0;-0}, 90 % {P(bkDiff, 0.9):+0;-0}; + = later), earlier by 5 m+ {100.0 * epEarly / Math.Max(1, epN):F0} %, no braking {epNoBrake}; closed up median {P(bkClose, 0.5):F1} m (90 % {P(bkClose, 0.9):F1}); alongside / ahead {100.0 * epAlongN / Math.Max(1, epN):F0} %");
            Console.WriteLine($"    on the straights alone ({trStrA:F0} s): lifting {100 * trStrALift / Math.Max(trStrA, 1e-9):F0} %, braking {100 * trStrABrk / Math.Max(trStrA, 1e-9):F0} %");
        }
        Console.WriteLine($"  {def.name,-14} P{slotS + 1} -> P{fpos,-2}  passes {drs + tow + brk,2} (DRS/OT {drs}, slipstream {tow}, braking/corner {brk}), passed by {lost}, attacks on him {att} (held {held}), his resets {meRec}, stops {ds[star].pitStops}"); meRec = 0;
        tDrs += drs; tTow += tow; tBrake += brk; tLost += lost; tAtt += att; tHeld += held; tSum += drs + tow + brk;
    }
    Console.WriteLine("resets by cause: " + string.Join(", ", resWhy.Select(kv => $"{kv.Key} {kv.Value}")));
    Console.WriteLine("resets by driver: " + string.Join(", ", Enumerable.Range(0, n).Where(k => allRec[k] > 0).OrderByDescending(k => allRec[k]).Select(k => $"{grid[k].name} {allRec[k]}")) + " | by grid slot: " + string.Join(" ", slotRec.Select((x, i2) => $"P{i2 + 1}:{x}")));
    Console.WriteLine($"TOTAL {ids.Length} races: average finish P{finishes.Average():F1} (best P{finishes.Min()}, worst P{finishes.Max()}); passes {tSum} ({tSum / (double)ids.Length:F1} a race): DRS/OT {tDrs}, slipstream {tTow}, braking/corner {tBrake}; passed by {tLost}; attacks on him {tAtt}, held {tHeld}");
    return;
}

if (args.Length > 0 && args[0] == "season")
{
    // Adi, Dec 19 ("do the simulation for 20 races; which driver wins the championship, which team"): a season of the
    // game's rivals as they are (Real level, the game's car at 36 % downforce, damage and race control on): every circuit
    // twice (RACES, default 20), LAPS laps (default 10). Grid from a qualifying lap (QualiPace: the driver's own solo lap)
    // with a small per-weekend spread (less for a consistent driver); each race its own random seeds. F1 points 25-18-...-1.
    int races = int.Parse(Environment.GetEnvironmentVariable("RACES") ?? "20"), laps = int.Parse(Environment.GetEnvironmentVariable("LAPS") ?? "10");
    int cls = int.Parse(Environment.GetEnvironmentVariable("CLS") ?? "0"); double lvl = double.Parse(Environment.GetEnvironmentVariable("LEVEL") ?? "1", CultureInfo.InvariantCulture);
    var ids = (Environment.GetEnvironmentVariable("CIRCUITS") ?? "marina,greenwood,parkside,airfield,thunderhills,redhill,redsun,goldvalley,alpinering,sanddunes").Split(',');
    var grid = DriverProfile.Grid; int n = grid.Length;
    int[] pts = { 25, 18, 15, 12, 10, 8, 6, 4, 2, 1 };
    var drvPts = new int[n]; var wins = new int[n]; var pods = new int[n]; var poles = new int[n]; var dnfs = new int[n]; var resetsAll = new int[n];
    var rng = new Random(int.Parse(Environment.GetEnvironmentVariable("SEED") ?? "2026"));
    int gfN = 0, gfSame = 0, gfNear = 0, poleWins = 0, top3Same = 0; double gfMove = 0;
    CarConfig Car() { var c = CarConfig.ForClass(cls); c.clA *= 0.36; c.clAX *= 0.36; c.fuel = false; c.damage = true; return c; }
    for (int r = 0; r < races; r++)
    {
        var def = FormulaSim.Circuits.All.First(d => d.id == ids[r % ids.Length]); int ci = Array.IndexOf(FormulaSim.Circuits.All, def);
        var t = def.Build(); var line = RacingLine.Compute(t, Car()); var tune = AiTuning.ForGame(FormulaSim.Circuits.At(ci), cls, 36); var hf = t.h != null ? new HeightField(t) : null;
        // qualifying
        var q = new double[n];
        for (int k = 0; k < n; k++)
        {
            double lap = QualiPace.ProfileLap(line, Car(), tune, lvl, grid[k].pace) * QualiPace.Ratio(t, line, Car, tune, lvl, grid[k].pace, hf);
            q[k] = lap * (1 + (rng.NextDouble() * 2 - 1) * 0.004 * (1.3 - grid[k].consistency));
        }
        var order = Enumerable.Range(0, n).OrderBy(k => q[k]).ToArray(); poles[order[0]]++;
        if (Environment.GetEnvironmentVariable("QDBG") == "1") foreach (int k in order) Console.WriteLine($"    Q {grid[k].name,-15} pace {grid[k].pace:F2} {q[k]:F3}  profile {QualiPace.ProfileLap(line, Car(), tune, lvl, grid[k].pace):F3}");
        var rcx = new RaceControl(t, line, r + 1) { totalLaps = laps }; rcx.Init(n); var sot = new OvertakeRule(t, line);
        var ds = new AiDriver[n];
        for (int slot = 0; slot < n; slot++)
        {
            int k = order[slot];
            var d = new AiDriver(t, line, Car(), grid[k], tune, lvl, k + 1 + r * 97); d.Place(t.GridIndex(slot), (slot % 2 == 0 ? 1 : -1) * 1.8);
            d.rc = rcx; d.slot = k; d.PlanRace(laps, 0, k + 1 + r * 97); ds[k] = d;
        }
        var list = ds.ToList(); double time = 0; int steps = 0; var rec = new int[n];
        double limit = q.Min() * (laps + 3) + 120;
        while (time < limit && list.Max(d => d.lap) <= laps)
        {
            if (steps++ % 4 == 0)
            {
                for (int k = 0; k < n; k++) { ds[k].Think(4 * H, time, list, null, -1, 0); if (ds[k].recovered) rec[k]++; }
                for (int k = 0; k < n; k++) rcx.Feed(k, ds[k]);
                rcx.Update(4 * H, time, time > 2);
                GameTow(t, list); // slipstream, DRS / Overtake Mode as the game (from Dec 19)
                for (int k = 0; k < n; k++) { sot.Update(ds[k].car, ds[k].idx, time, !rcx.NoOvertaking && ds[k].lap >= 2); sot.DrsIn(ds[k].car, true, 4 * H); }
                for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) Traffic.Collide(ds[i].car, ds[j].car);
            }
            for (int k = 0; k < n; k++)
            {
                var d = ds[k];
                if (steps % 4 == 1) { WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx); }
                d.car.Step(d.LastInput, H);
            }
            time += H;
        }
        // the flag falls when the leader completes the distance: the order on track then
        var fin = Enumerable.Range(0, n).OrderByDescending(k => ds[k].progress).ToArray();
        var lead = ds[fin[0]].progress;
        // grid vs finish (Adi, Dec 19: "the rate of ending the race with the position same as the qualifying")
        for (int p = 0; p < n; p++) { int k = fin[p], g = Array.IndexOf(order, k); gfN++; if (g == p) gfSame++; if (Math.Abs(g - p) <= 1) gfNear++; gfMove += Math.Abs(g - p); }
        if (fin[0] == order[0]) poleWins++;
        { var top3g = order.Take(3).OrderBy(x => x).ToArray(); var top3f = fin.Take(3).OrderBy(x => x).ToArray(); if (top3g.SequenceEqual(top3f)) top3Same++; }
        var res = new List<string>();
        for (int p = 0; p < n; p++)
        {
            int k = fin[p]; bool dnf = ds[k].progress < lead - 1.5; // more than a lap and a half down: counted as out
            if (dnf) dnfs[k]++;
            else if (p < pts.Length) drvPts[k] += pts[p];
            if (p == 0) wins[k]++; if (p < 3) pods[k]++;
            resetsAll[k] += rec[k];
            if (p < 5) res.Add($"{p + 1}. {grid[k].name}");
        }
        Console.WriteLine($"R{r + 1,2} {def.name,-14} pole {grid[order[0]].name,-15} | {string.Join("  ", res)}   ({rcx.scCount} SC, {rcx.vscCount} VSC, {rec.Sum()} spins/offs)");
    }
    Console.WriteLine("\nDRIVERS");
    foreach (var (k, i) in Enumerable.Range(0, n).OrderByDescending(k => drvPts[k]).ThenByDescending(k => wins[k]).Select((k, i) => (k, i)))
        Console.WriteLine($"  {i + 1,2}. {grid[k].name,-15} {grid[k].team,-9} {drvPts[k],4} pts  wins {wins[k],2}  podiums {pods[k],2}  poles {poles[k],2}  offs {resetsAll[k],2}  out {dnfs[k]}");
    Console.WriteLine($"\nGRID vs FINISH: same place {100.0 * gfSame / gfN:F0} % of finishes, within one place {100.0 * gfNear / gfN:F0} %, places moved on average {gfMove / gfN:F1}; pole won {poleWins} of {races}; the same three on the podium as the front row three {top3Same} of {races}");
    Console.WriteLine("\nTEAMS");
    foreach (var (tm, i) in grid.Select((g, k) => (g.team, k)).GroupBy(x => x.team).Select(gp => (gp.Key, gp.Sum(x => drvPts[x.k]), gp.Sum(x => wins[x.k]))).OrderByDescending(x => x.Item2).Select((x, i) => (x, i)))
        Console.WriteLine($"  {i + 1,2}. {tm.Key,-9} {tm.Item2,4} pts  wins {tm.Item3}");
    return;
}

if (args.Length > 0 && args[0] == "race")
{
    bool scTest = args.Length > 1 && args[1] == "sc";
    bool rcOn = scTest || (Environment.GetEnvironmentVariable("RC") ?? "").ToLowerInvariant() == "on";
    int scPass = 0, scRuns = 0;
    var tracks = Circuits(); double raceFuel = args.Length > 1 && args[1] == "fuel" ? 70 : new CarConfig().fuelStart;
    var only = Environment.GetEnvironmentVariable("RACEONLY")?.Split(',') ?? (scTest ? new[] { "test", "marina", "greenwood", "parkside", "airfield" } : null);   // RACEONLY=marina,parkside: just these circuits
    // DAMAGE=full: damage physics on (CarConfig.damage), as the game's "Damage: Full". Default off (the legacy race test).
    bool dmgFull = (Environment.GetEnvironmentVariable("DAMAGE") ?? "").ToLowerInvariant() == "full";
    Console.WriteLine($"race test, damage {(dmgFull ? "FULL" : "off")}, race control {(rcOn ? "on" : "off")}{(scTest ? ", forced safety car" : "")}");
    int totalResets = 0, totalStops = 0, totalHits = 0;
    bool coarse = Environment.GetEnvironmentVariable("COARSE") == "1";
    static bool Coarse(Track t, AiDriver me, AiDriver d)
    {
        if (me.idx < 0 || d.idx < 0) return false;
        int g = Math.Abs(d.idx - me.idx); g = Math.Min(g, t.N - g);
        return g * t.ds > 150;
    }
    if (coarse) Console.WriteLine("COARSE: cars more than 150 m from car 0 stepped at 120 Hz");
    // LOD=1: the game's rival level of detail (AiLod: 120 Hz beyond 150 m, 60 Hz beyond 400 m when alone) with car 0
    // standing in for the player; prints the share of rival steps saved
    bool lodOn = Environment.GetEnvironmentVariable("LOD") == "1"; long lodSteps = 0, lodTicks = 0;
    if (lodOn) Console.WriteLine($"LOD: AiLod, {AiLod.Gap2} m -> 120 Hz, {AiLod.Gap4} m and alone ({AiLod.Alone} m) -> 60 Hz");
    for (int ti = 0; ti < tracks.Length; ti++)
    {
        if (only != null && !only.Contains(FormulaSim.Circuits.All[ti].id)) continue;
        var t = tracks[ti]; var line = RacingLine.Compute(t, new CarConfig());
        var ds = new List<AiDriver>(); int n = DriverProfile.Grid.Length;
        var hf = t.h != null ? new HeightField(t) : null;
        for (int k = 0; k < n; k++) { var d = new AiDriver(t, line, new CarConfig { fuelStart = raceFuel, damage = dmgFull }, DriverProfile.Grid[k], AiTuning.For(FormulaSim.Circuits.At(ti)), 1, k + 1); d.Place(t.GridIndex(k), (k % 2 == 0 ? 1 : -1) * 1.8); ds.Add(d); } // the game's grid (CircuitDef.gridOffset)
        RaceControl rcx = null;
        if (rcOn) { rcx = new RaceControl(t, line, ti + 1) { totalLaps = scTest ? 12 : 5 }; rcx.Init(n); for (int k = 0; k < n; k++) { ds[k].rc = rcx; ds[k].slot = k; ds[k].PlanRace(rcx.totalLaps, 0, k + 1); } }
        bool forced = false; double greenAt = -1, deployAt = -1; int greenLap = 0; double formedGap = double.NaN, spreadIn = double.NaN; string orderRestart = null, orderGreen = null; int ovAtGreen = -1, scLapsRun = 0; double leadV10 = double.NaN;
        string Order() => string.Join(",", Enumerable.Range(0, n).OrderByDescending(k => ds[k].lap + (double)ds[k].idx / t.N).Select(k => k.ToString()));
        double time = 0; int steps = 0, recov = 0, hits = 0; var rec = new int[n]; var where = new List<string>();
        double tMin = 999, tMaxF = 0, tMaxR = 0, tSumF = 0, tSumR = 0; int tN = 0;
        var lagged = new bool[n]; // COARSE: car k is one 240 Hz tick behind
        var lods = new AiLod[n]; var want = new int[n]; for (int k = 0; k < n; k++) { lods[k] = new AiLod(); want[k] = 1; }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (scTest ? time < 3000 && (greenAt < 0 || ds.Max(d => d.lap) <= greenLap) : time < 6 * 130 && ds.Min(d => d.lap) < 5)
        {
            if (steps++ % 4 == 0)
            {
                for (int k = 0; k < n; k++) { ds[k].Think(4 * H, time, ds, null, -1, 0); if (ds[k].recovered) { recov++; rec[k]++; var dm = ds[k].car.damage; where.Add($"{(ds[k].idx >= 0 ? t.pts[ds[k].idx].s : -1):F0}{(ds[k].lap <= 1 ? "*" : "")}{(Environment.GetEnvironmentVariable("RESETT") == "1" ? $"@{time:F0}s{(rcx != null ? "/" + rcx.flag : "")}" : "")}{(dm.Any ? $"[d fw {dm.wingFL:F1}/{dm.wingFR:F1} rw {dm.wingRear:F1} su {dm.suspFL:F1}/{dm.suspFR:F1}/{dm.suspRL:F1}/{dm.suspRR:F1} fl {dm.floor:F1}{(dm.Punctured ? " flat" : "")}]" : "")}"); } }
                if (rcx != null)
                {
                    var before = rcx.flag;
                    for (int k = 0; k < n; k++) rcx.Feed(k, ds[k]);
                    rcx.Update(4 * H, time, time > 2);
                    if (scTest)
                    {
                        if (!forced && ds.Max(d => d.lap) >= 2) { forced = true; rcx.ForceSc(); deployAt = time; }
                        if (before == FormulaSim.Flag.Sc && rcx.flag == FormulaSim.Flag.ScIn) { formedGap = rcx.maxQueueGapS; scLapsRun = rcx.scLapsDone; }
                        if (Environment.GetEnvironmentVariable("SCDEBUG") == "1" && rcx.ScOnTrack && steps % 2400 == 1) Console.WriteLine($"   t {time:F0} sc laps {rcx.scLapsDone} gaps " + string.Join(" ", Enumerable.Range(0, n).OrderBy(k => rcx.rank[k]).Select(k => $"{k}:{rcx.gapAhead[k]:F0}/{ds[k].car.vx * 3.6:F0}")));
                        if (before == FormulaSim.Flag.ScIn && rcx.flag == FormulaSim.Flag.Restart) { orderRestart = Order(); spreadIn = rcx.queueSpread; }
                        if (before == FormulaSim.Flag.Restart && rcx.flag == FormulaSim.Flag.Green && greenAt < 0) { greenAt = time; greenLap = ds.Max(d => d.lap); orderGreen = Order(); ovAtGreen = rcx.overtakes; }
                        if (greenAt > 0 && double.IsNaN(leadV10) && time > greenAt + 10) leadV10 = ds.Max(d => d.car.vx);
                    }
                }
                for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) if (Traffic.Collide(ds[i].car, ds[j].car)) hits++;
                if (lodOn) for (int k = 1; k < n; k++) want[k] = time > 60 ? AiLod.WantFor(t, ds[0].idx, k, ds) : 1;
            }
            if (steps % 240 == 0) { var c0 = ds[0].car; tMin = Math.Min(tMin, Math.Min(c0.tyreTF, c0.tyreTR)); tMaxF = Math.Max(tMaxF, c0.tyreTF); tMaxR = Math.Max(tMaxR, c0.tyreTR); if (time > 60) { tSumF += c0.tyreTF; tSumR += c0.tyreTR; tN++; } }
            for (int k = 0; k < n; k++)
            {
                var d = ds[k];
                if (steps % 4 == 1) WheelContact.Update(t, line, d.car, d.idx, d.lateral, 1); if (hf != null && steps % 4 == 1) d.car.grade = hf.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx);
                // COARSE=1: the game's far-rival saving (GameManagerPerf.cs) with car 0 standing in for the player and camera
                // (as RivalCoarse: skip a tick, then 2 ticks at once; a car leaving 120 Hz while a tick behind catches up)
                bool cs = coarse && k > 0 && time > 60 && Coarse(t, ds[0], d);
                if (lodOn && k > 0) { lodTicks++; if (lods[k].Tick(d.car, d.LastInput, H, want[k])) { if (lods[k].lag == 0) lodSteps++; continue; } lodSteps++; d.car.Step(d.LastInput, H); continue; }
                if (lagged[k]) { d.car.Step(d.LastInput, 2 * H); lagged[k] = false; }
                else if (cs) lagged[k] = true;
                else d.car.Step(d.LastInput, H);
            }
            time += H;
        }
        Console.WriteLine($"  tyres after the race (leader): front {ds[0].car.tyreTF:F0} C, rear {ds[0].car.tyreTR:F0} C; ride at the end F {ds[0].car.rideF * 1000:F0} mm R {ds[0].car.rideR * 1000:F0} mm; over the race: average F {tSumF / Math.Max(1, tN):F0} R {tSumR / Math.Max(1, tN):F0}, peak F {tMaxF:F0} R {tMaxR:F0}; wear after {ds[0].lap} laps F {ds[0].car.wearF * 100:F1}% R {ds[0].car.wearR * 100:F1}%; fuel {ds[0].car.fuel:F1} kg left, {ds[0].car.fuelLastLap:F2} kg last lap");
        Console.WriteLine($"{CircuitNames[ti]}: {n} cars, {time:F0} s raced in {sw.Elapsed.TotalSeconds:F1} s, {recov} resets, {hits} contact ticks");
        Console.WriteLine($"  resets at (m from the line, * = first racing lap): {string.Join(" ", where)}");
        if (rcx != null) Console.WriteLine($"  race control: {rcx.incidents} incidents, {rcx.vscCount} VSC, {rcx.scCount} SC, flag now {rcx.flag}, tyres {string.Join(" ", ds.Select(d => TyreSets.Letter[d.tyreSet]))}");
        if (scTest)
        {
            bool ok = greenAt > 0 && ovAtGreen == 0 && formedGap < 1.2 && orderRestart == orderGreen && leadV10 > 40;
            scRuns++; if (ok) scPass++;
            Console.WriteLine($"  SC: out at {deployAt:F0} s, {scLapsRun + 1} laps behind it, queue formed (biggest gap {formedGap:F2} s, {spreadIn:F0} m long), green at {greenAt:F0} s; overtakes while neutralised {ovAtGreen}; order kept to the line {(orderRestart == orderGreen ? "yes" : "NO")}; leader {leadV10 * 3.6:F0} km/h 10 s after the restart -> {(ok ? "PASS" : "FAIL")}");
        }
        {
            int dmgCars = ds.Count(d => d.car.damage.Any), stops = ds.Sum(d => d.pitStops), imp = ds.Sum(d => d.car.damage.hits);
            double fw = ds.Max(d => Math.Max(d.car.damage.wingFL, d.car.damage.wingFR)), su = ds.Max(d => Math.Max(Math.Max(d.car.damage.suspFL, d.car.damage.suspFR), Math.Max(d.car.damage.suspRL, d.car.damage.suspRR)));
            Console.WriteLine($"  damage: {imp} impacts, {dmgCars} cars damaged at the end, worst front wing {fw:F2}, worst suspension {su:F2}, floor {ds.Max(d => d.car.damage.floor):F2}, {ds.Count(d => d.car.damage.Punctured)} flat tyres now, {stops} pit stops, {ds.Sum(d => d.car.damage.punctures)} punctures ({ds.Sum(d => d.car.damage.kerbPunctures)} from kerbs)");
            totalResets += recov; totalStops += stops; totalHits += imp;
        }
        int pos = 1;
        foreach (var d in ds.OrderByDescending(d => d.progress))
            Console.WriteLine($"  P{pos++,-2} {d.who.name,-13} pace {d.who.pace:F2} best {d.bestLap:F2} resets {rec[ds.IndexOf(d)]}");
    }
    if (lodOn) Console.WriteLine($"LOD: rivals stepped {lodSteps} times in {lodTicks} car-ticks ({100.0 * lodSteps / Math.Max(1, lodTicks):F1}%; 100% = all at 240 Hz)");
    if (scTest) Console.WriteLine($"SAFETY CAR: {scPass} of {scRuns} circuits PASS");
    Console.WriteLine($"TOTAL (damage {(dmgFull ? "full" : "off")}, race control {(rcOn ? "on" : "off")}): {totalResets} resets, {totalHits} damaging impacts, {totalStops} pit stops");
    return;
}

var dir = AppContext.BaseDirectory.Split("/bin/")[0];
var sc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "scenarios.json"))).RootElement;
// golden.csv came from the old JS prototype; without it the JS comparison is skipped and the calibration still runs
if (!File.Exists(Path.Combine(dir, "golden.csv"))) Console.WriteLine("golden.csv missing: JS comparison skipped");
else {
var golden = File.ReadAllLines(Path.Combine(dir, "golden.csv")).Select(l => l.Split(',')).ToList();
int row = 0; double worstPos = 0, worstVel = 0; string worstAt = "";
var perScenario = new Dictionary<string, (double pos, double vel)>();
foreach (var s in sc.EnumerateArray())
{
    var cfg = CarConfig.LegacyF2();
    if (s.GetProperty("cfg").TryGetProperty("tc", out var tc)) cfg.tc = tc.GetString() switch { "off" => TcMode.Off, "high" => TcMode.High, _ => TcMode.Low };
    if (s.GetProperty("cfg").TryGetProperty("abs", out var ab)) cfg.abs = ab.GetBoolean();
    var car = new FormulaCar(cfg) { vx = s.GetProperty("vx0").GetDouble(), gear = s.GetProperty("gear0").GetInt32() };
    string name = s.GetProperty("name").GetString();
    int n = 0; double sp = 0, sv = 0;
    foreach (var seg in s.GetProperty("segs").EnumerateArray())
    {
        var v = seg.EnumerateArray().Select(e => e.GetDouble()).ToArray();
        int steps = (int)Math.Round(v[0] / H);
        for (int i = 0; i < steps; i++)
        {
            double f = (double)i / steps;
            car.Step(new CarInput(v[1] + (v[4] - v[1]) * f, v[2] + (v[5] - v[2]) * f, v[3] + (v[6] - v[3]) * f), H);
            if (++n % 12 == 0)
            {
                var g = golden[row++];
                double P(int k) => double.Parse(g[k], CultureInfo.InvariantCulture);
                double dp = Math.Max(Math.Abs(car.x - P(2)), Math.Abs(car.y - P(3)));
                double dv = Math.Max(Math.Abs(car.vx - P(5)), Math.Abs(car.vy - P(6)));
                sp = Math.Max(sp, dp); sv = Math.Max(sv, dv);
                if (dp > worstPos) { worstPos = dp; worstAt = $"{name} step {n}"; }
                worstVel = Math.Max(worstVel, dv);
            }
        }
    }
    perScenario[name] = (sp, sv);
}
Console.WriteLine($"JS vs C# over {row} samples:");
foreach (var (k, v) in perScenario) Console.WriteLine($"  {k,-18} max position diff {v.pos:E2} m, max speed diff {v.vel:E2} m/s");
Console.WriteLine($"  worst {worstPos:E2} m at {worstAt}; {(worstPos < 1e-3 ? "MATCH" : "DIFFERENT")}");
}

// ---- 2026 F1 car against real-world figures ----
{
    const double g = 9.81;
    CarConfig F1() => new CarConfig { tc = TcMode.High };
    // standing start, full throttle: times to 100 / 200 / 300 km/h and the top speed
    (double t100, double t200, double t300, double top) Acc(CarConfig cc)
    {
        var car = new FormulaCar(cc); double t = 0, t100 = 0, t200 = 0, t300 = 0, top = 0;
        while (t < 60) { car.Step(new CarInput(0, 1, 0), H); t += H; double k = car.vx * 3.6; top = Math.Max(top, k); if (t100 == 0 && k >= 100) t100 = t; if (t200 == 0 && k >= 200) t200 = t; if (t300 == 0 && k >= 300) t300 = t; }
        return (t100, t200, t300, top);
    }
    // real standing starts are race starts: full tank, no MGU-K below 50 km/h, no traction control (TC Low is the
    // nearest to a driver feathering the throttle; High = perfect traction, Off = foot flat with wheelspin)
    var race = Acc(new CarConfig { fuelStart = 70 }); var raceHi = Acc(new CarConfig { fuelStart = 70, tc = TcMode.High }); var raceOff = Acc(new CarConfig { fuelStart = 70, tc = TcMode.Off });
    var (t100, t200, t300, top) = Acc(F1());
    var c0 = new CarConfig { tc = TcMode.High, ersPower = 0 }; var noK = new FormulaCar(c0); for (int i = 0; i < 240 * 60; i++) noK.Step(new CarInput(0, 1, 0), H);
    var bc = new FormulaCar(F1()) { vx = 320 / 3.6, gear = 8 }; double peakB = 0;
    for (int i = 0; i < 240 * 2; i++) { bc.Step(new CarInput(0, 0, 1), H); if (i > 60) peakB = Math.Min(peakB, bc.ax / g); }
    double Stop(double kmh) { var b2 = new FormulaCar(F1()) { vx = kmh / 3.6, gear = 3 }; double x0 = b2.x; int n = 0; while (b2.vx > 0.3 && n++ < 240 * 20) b2.Step(new CarInput(0, 0, 1), H); return b2.x - x0; }
    var lat = new List<string>();
    foreach (var kmh in new[] { 80, 150, 220, 280 })
    {
        double best = 0;
        for (double st = 0.05; st <= 1.0; st += 0.05)
        {
            var c2 = new FormulaCar(F1()) { vx = kmh / 3.6, gear = 5 };
            bool ok = true; double sum = 0; int n = 0;
            for (int i = 0; i < 240 * 3; i++)
            {
                double sp = Math.Sqrt(c2.vx * c2.vx + c2.vy * c2.vy);
                c2.Step(new CarInput(st, sp < kmh / 3.6 ? 1.0 : 0.2, 0), H); // full throttle below the target: with the MGU-K faded out, 60 % no longer holds 280 km/h at 4-5 g
                if (Math.Abs(Math.Atan2(c2.vy, c2.vx)) > 0.3) { ok = false; break; }
                if (i > 240 * 2) { sum += Math.Abs(c2.ay) / g; n++; }
            }
            if (ok && n > 0) best = Math.Max(best, sum / n);
        }
        lat.Add($"{kmh}:{best:F2}");
    }
    foreach (var mode in new[] { TcMode.Low, TcMode.Off })
    {
        var l = new FormulaCar(new CarConfig { tc = mode }); double tt = 0, a100 = 0, a200 = 0;
        while (tt < 12 && a200 == 0) { l.Step(new CarInput(0, 1, 0), H); tt += H; if (a100 == 0 && l.vx * 3.6 >= 100) a100 = tt; if (l.vx * 3.6 >= 200) a200 = tt; }
        Console.WriteLine($"  launch TC {mode}: 0-100 {a100:F2}s, 0-200 {a200:F2}s");
    }
    { // brake temperature through a Parkside turn 1 style stop (340 -> 80 km/h) and the straight after it
        var bt = new FormulaCar(F1()) { vx = 340 / 3.6, gear = 8 }; double t0 = bt.brakeTF; bt.Step(new CarInput(0, 0, 0), H); t0 = bt.brakeTF;
        while (bt.vx * 3.6 > 80) bt.Step(new CarInput(0, 0, 1), H);
        double peakF = bt.brakeTF, peakR = bt.brakeTR; for (int i = 0; i < 240 * 12; i++) bt.Step(new CarInput(0, 1, 0), H);
        var cold = new FormulaCar(F1() ) { vx = 200 / 3.6, gear = 6, brakeTF = 40, brakeTR = 40 }; double xc = cold.x; while (cold.vx > 0.3) cold.Step(new CarInput(0, 0, 1), H);
        var warm = new FormulaCar(F1()) { vx = 200 / 3.6, gear = 6 }; double xw = warm.x; while (warm.vx > 0.3) warm.Step(new CarInput(0, 0, 1), H);
        Console.WriteLine($"  brakes: {t0:F0} C -> front {peakF:F0} C, rear {peakR:F0} C after 340->80 km/h (the brake maker: ~1000 C), {bt.brakeTF:F0} C after 12 s flat out; 200-0 cold brakes {cold.x - xc:F0} m vs warm {warm.x - xw:F0} m");
    }
    Console.WriteLine("F1 2026 car vs real figures:");
    Console.WriteLine($"  race start (70 kg fuel, TC Low): 0-100 {race.t100:F2}s (real 2026 W17 / MCL40: 2.8-2.9) | 0-200 {race.t200:F2}s (4.7-4.9) | 100-200 {race.t200 - race.t100:F2}s (2.0-2.1) | 0-300 {race.t300:F2}s (~9.9) | 200-300 {race.t300 - race.t200:F2}s (~5) | top {race.top:F0} km/h (344-347)");
    Console.WriteLine($"    same start, TC High (perfect traction): {raceHi.t100:F2} / {raceHi.t200:F2} / {raceHi.t300:F2}s; TC Off (foot flat): {raceOff.t100:F2} / {raceOff.t200:F2} / {raceOff.t300:F2}s");
    Console.WriteLine($"  qualifying trim (15 kg), TC High: 0-100 {t100:F2}s | 0-200 {t200:F2}s | 0-300 {t300:F2}s | top {top:F0} km/h, engine only {noK.vx * 3.6:F0}");
    foreach (var (k, real) in new[] { (1, "real F2: 0-100 2.9, 0-200 6.6"), (2, "real F3: 0-100 3.1, 0-200 7.8") })
    {
        var lo = CarConfig.ForClass(k); var hi = CarConfig.ForClass(k); hi.tc = TcMode.High; var a = Acc(lo); var b = Acc(hi);
        Console.WriteLine($"  {CarConfig.ClassNames[k]}: 0-100 {a.t100:F2}s, 0-200 {a.t200:F2}s (TC Low); {b.t100:F2} / {b.t200:F2}s (TC High); top {a.top:F0} km/h ({real})");
    }
    Console.WriteLine($"  braking from 320: peak {peakB:F2} g (real 5-6) | 200-0 in {Stop(200):F0} m | 100-0 in {Stop(100):F0} m (real 15-17)");
    Console.WriteLine($"  cornering g at km/h {string.Join(" ", lat)} (real: ~2 slow, 4-5 fast)");
    Console.WriteLine($"  {"circuit",-14} {"ideal",8} {"pole",8} {"error",7}  speed km/h  length  elev");
    var errs = new List<double>();
    foreach (var def in FormulaSim.Circuits.All.Where(d => d.realPole > 0))
    {
        var t2 = def.Build(); var r = RacingLine.Compute(t2, new CarConfig(), 1.3, 0.97, 0.95);
        double e = (r.lapTime / def.realPole - 1) * 100; errs.Add(e);
        string elevTxt = t2.h == null ? "flat" : $"{t2.h.Max() - t2.h.Min():F0} m";
        Console.WriteLine($"  {def.name,-14} {r.lapTime,8:F2} {def.realPole,8:F2} {e,6:+0.0;-0.0}%  {r.speed.Min() * 3.6,4:F0}-{r.speed.Max() * 3.6,3:F0}  {t2.length,6:F0}  {elevTxt}");
    }
    Console.WriteLine($"  mean error {errs.Average():+0.0;-0.0}%, spread (sd) {Math.Sqrt(errs.Select(x => (x - errs.Average()) * (x - errs.Average())).Average()):F1}%");

    // ---- race detail checks: fuel, tyre surface, brake bias, wind ----
    Console.WriteLine("Race detail vs real figures:");
    { // fuel: burn per lap by the AI on a full tank, and the lap-time cost of weight on the ideal lap
        var ace = new DriverProfile { name = "ace", pace = 1, consistency = 1, aggression = 0.5 };
        var rows = new List<string>();
        foreach (var (ti, raceLaps) in new[] { (1, 78), (2, 44), (3, 53) })
        {
            var def = FormulaSim.Circuits.All[ti]; var t2 = def.Build(); var line = RacingLine.Compute(t2, new CarConfig());
            var d = new AiDriver(t2, line, new CarConfig { fuelStart = 70 }, ace, AiTuning.For(FormulaSim.Circuits.At(ti)));
            var hf = t2.h != null ? new HeightField(t2) : null;
            double Drive(AiDriver dd, int laps)
            {
                double tt = 0; int st = 0;
                dd.Place(t2.N - 30, line.off[t2.N - 30]);
                while (dd.lap < laps && tt < 600)
                {
                    if (st++ % 4 == 0) { dd.Think(4 * H, tt, null, null, -1, 0); WheelContact.Update(t2, line, dd.car, dd.idx, dd.lateral, 1); if (hf != null) dd.car.grade = hf.GradeAlong(dd.car.x, dd.car.y, dd.car.heading, dd.idx); }
                    dd.car.Step(dd.LastInput, H); tt += H;
                }
                return dd.lastLap;
            }
            Drive(d, 4);
            double light = Drive(new AiDriver(t2, line, new CarConfig { fuelStart = 15, fuelFlow = 0 }, ace, AiTuning.For(FormulaSim.Circuits.At(ti))), 3);
            double full = Drive(new AiDriver(t2, line, new CarConfig { fuelStart = 65, fuelFlow = 0 }, ace, AiTuning.For(FormulaSim.Circuits.At(ti))), 3);
            var c15 = new CarConfig(); double solver = (RacingLine.Compute(t2, c15.WithFuel(65), 1.3, 0.97, 0.95).lapTime - RacingLine.Compute(t2, c15, 1.3, 0.97, 0.95).lapTime) / 50;
            rows.Add($"{def.name} {d.car.fuelLastLap:F2} kg/lap (real 70 kg / {raceLaps} laps = {70.0 / raceLaps:F2}); 15 vs 65 kg: AI {light:F2} vs {full:F2} s = {(full - light) / 50:F3} s/kg, ideal lap {solver:F3} s/kg");
        }
        Console.WriteLine($"  fuel (real weight cost 0.03-0.04 s/kg):");
        foreach (var r in rows) Console.WriteLine("    " + r);
    }
    { // tyre surface: a locked front wheel (no ABS) spikes the surface temperature; grip comes back once it soaks in
        var lk = new FormulaCar(new CarConfig { tc = TcMode.High, abs = false }) { vx = 200 / 3.6, gear = 6, tyreTF = 95, tyreTR = 95 };
        for (int i = 0; i < 240; i++) lk.Step(new CarInput(0, 0.4, 0), H);
        double g0 = lk.gripF, s0 = lk.tyreSF;
        for (int i = 0; i < 120; i++) lk.Step(new CarInput(0, 0, 1), H);         // 0.5 s locked
        double gLock = lk.gripF, sLock = lk.tyreSF, cLock = lk.tyreTF;
        for (int i = 0; i < 240 * 2; i++) lk.Step(new CarInput(0, 0.3, 0), H);
        Console.WriteLine($"  lock-up 0.5 s at 200 km/h: front surface {s0:F0} -> {sLock:F0} C (carcass {cLock:F0} C), grip {g0:F3} -> {gLock:F3}, 2 s later surface {lk.tyreSF:F0} C grip {lk.gripF:F3}; pressure {lk.tyrePF:F1}/{lk.tyrePR:F1} psi at {lk.tyreTF:F0}/{lk.tyreTR:F0} C");
    }
    { // brake bias, no ABS, 200 km/h: raise a steady pedal until a wheel locks; which axle goes first, and is the car stable
        var parts = new List<string>();
        foreach (var (bb, eb) in new[] { (0.50, 1.0), (0.57, 1.0), (0.57, 3.0), (0.64, 1.0) })
        {
            string first = "none"; double okPedal = 0; double yaw = 0, eff = 0;
            for (double pedal = 0.20; pedal <= 1.001 && first == "none"; pedal += 0.02)
            {
                var bc2 = new FormulaCar(new CarConfig { tc = TcMode.High, abs = false, brakeBias = bb, engineBrake = eb }) { vx = 200 / 3.6, gear = 6 }; int n = 0; double y = 0;
                while (bc2.vx > 15 && n++ < 240 * 6)
                {
                    bc2.Step(new CarInput(0, 0, pedal), H); y = Math.Max(y, Math.Abs(bc2.heading));
                    if (bc2.lockR) { first = "rears"; yaw = y; break; }
                    if (bc2.lockF) { first = "fronts"; yaw = y; break; }
                    if (n == 120) eff = bc2.biasNow;
                }
                if (first == "none") okPedal = pedal;
            }
            parts.Add($"{bb * 100:F0}%{(eb != 1 ? " EB x3" : "")}: {(first == "rears" ? "REARS" : first)} lock above {okPedal * 100:F0}% pedal, road bias {eff * 100:F0}%");
        }
        Console.WriteLine($"  brake bias, no ABS from 200 km/h: {string.Join(" | ", parts)}");
    }
    { // wind: top speed with a 20 km/h head / tail wind; drift on a 250 km/h straight in a 30 km/h crosswind
        double Top(double wx) { var w = new FormulaCar(F1()) { windX = wx }; for (int i = 0; i < 240 * 60; i++) w.Step(new CarInput(0, 1, 0), H); return w.vx * 3.6; }
        var cw = new FormulaCar(F1()) { vx = 250 / 3.6, gear = 7, windY = -30 / 3.6 }; var cw0 = new FormulaCar(F1()) { vx = 250 / 3.6, gear = 7 };
        for (int i = 0; i < 240; i++) { cw.Step(new CarInput(0, 0.75, 0), H); cw0.Step(new CarInput(0, 0.75, 0), H); }
        Console.WriteLine($"  wind: top speed still air {Top(0):F0}, 20 km/h headwind {Top(-20 / 3.6):F0}, tailwind {Top(20 / 3.6):F0} km/h; 30 km/h crosswind at 250 km/h: drift {cw.y - cw0.y:F2} m and heading {cw.heading * 180 / Math.PI:F2} deg after 1 s, downforce {cw.downforce / cw0.downforce * 100 - 100:F1}%");
    }
}

// track port check against the web track.js (point count, length, a few samples)
{
    var t = Track.Build();
    Console.WriteLine($"Track: N {t.N}, length {t.length:F3} m, p[100] ({t.pts[100].x:F4},{t.pts[100].y:F4}) curv {t.pts[100].curv:E4}, nearest(300,5) lateral {t.Nearest(300, 5).lateral:F4}");
}

// real circuits
foreach (var (nm, data, w) in new[] { ("Marina", TrackData.Marina, TrackData.MarinaWidth) }) // (the real Greenwood outline went with its layout, Dec 17)
{
    var t = Track.FromLonLat(data, w); double minR = double.MaxValue; var bb = t.Bounds();
    foreach (var p in t.pts) if (Math.Abs(p.curv) > 1e-6) minR = Math.Min(minR, 1 / Math.Abs(p.curv));
    Console.WriteLine($"{nm}: length {t.length:F0} m, {t.N} points, tightest radius {minR:F1} m, size {bb.maxX - bb.minX:F0} x {bb.maxY - bb.minY:F0} m");
}

// racing line + speed profile (port of racingline.js): parity with the JS on the default track, then the real circuits
{
    var cfg = CarConfig.LegacyF2();
    var gpath = Path.Combine(dir, "racingline_golden.csv");
    var rl = RacingLine.Compute(Track.Build(), cfg);
    if (File.Exists(gpath))
    {
        var rows = File.ReadAllLines(gpath).Select(l => l.Split(',').Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray()).ToArray();
        double dOff = 0, dPos = 0, dV = 0;
        if (rows.Length != rl.N) Console.WriteLine($"Racing line: point count differs, JS {rows.Length} vs C# {rl.N}");
        else for (int i = 0; i < rl.N; i++)
        {
            dOff = Math.Max(dOff, Math.Abs(rl.off[i] - rows[i][0]));
            dPos = Math.Max(dPos, Math.Max(Math.Abs(rl.x[i] - rows[i][1]), Math.Abs(rl.y[i] - rows[i][2])));
            dV = Math.Max(dV, Math.Abs(rl.speed[i] - rows[i][3]));
        }
        Console.WriteLine($"Racing line JS vs C# (default track, {rows.Length} pts): max offset diff {dOff:E2} m, position {dPos:E2} m, speed {dV:E2} m/s; {(dOff < 1e-6 && dPos < 1e-6 && dV < 1e-4 ? "MATCH" : "DIFFERENT")}");
    }
    foreach (var (nm, t) in new[] { ("Test track", FormulaSim.Circuits.Test.Build()), ("Marina", FormulaSim.Circuits.Marina.Build()), ("Greenwood", FormulaSim.Circuits.Greenwood.Build()) })
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = RacingLine.Compute(t, new CarConfig());
        double ms = sw.Elapsed.TotalMilliseconds;
        double vmin = r.speed.Min() * 3.6, vmax = r.speed.Max() * 3.6, offMax = r.off.Max(o => Math.Abs(o));
        int nb = r.phase.Count(p => p < 0), nc = r.phase.Count(p => p == 0), na = r.phase.Count(p => p > 0);
        var lt = TimeSpan.FromSeconds(r.lapTime);
        Console.WriteLine($"{nm,-10} line: lap {(int)lt.TotalMinutes}:{lt.Seconds:00}.{lt.Milliseconds:000}, speed {vmin:F0}-{vmax:F0} km/h, max offset {offMax:F2} m (limit {t.width / 2 - 1.3:F2}), " +
                          $"brake/coast/throttle {100.0 * nb / r.N:F0}/{100.0 * nc / r.N:F0}/{100.0 * na / r.N:F0}%, {ms:F0} ms");
    }
}

// tallies of the racecraft test (traffic)
sealed class TrafficTally
{
    public int defMoves, offEvents, events, aiFault, aiRear, plFault, aiOnPlFault, plEvents, aiOnPl, plOnAi, overtakes, resets, plResets, impacts, aiFaultL1;
    public double aiOffT, time, firstPass;
    public List<string> log = new List<string>();
    public void Add(TrafficTally o)
    {
        defMoves += o.defMoves; offEvents += o.offEvents; events += o.events; aiFault += o.aiFault; aiRear += o.aiRear; plFault += o.plFault; aiOnPlFault += o.aiOnPlFault; plEvents += o.plEvents;
        aiOnPl += o.aiOnPl; plOnAi += o.plOnAi; overtakes += o.overtakes; resets += o.resets; plResets += o.plResets; impacts += o.impacts; aiFaultL1 += o.aiFaultL1; aiOffT += o.aiOffT; time += o.time;
        foreach (var s in o.log) if (log.Count < (Environment.GetEnvironmentVariable("LOGALL") == "1" ? 100000 : 12)) log.Add(s);
    }
}
