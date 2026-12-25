// FilmCheck: drives the trailer films' scripted driver (FilmDriver.cs) headless, to tune a shot before filming it.
//   dotnet run -c Release -- parkside 1980 7 0.96 [lat] [events as in film=race ev=]
using FormulaSim;
const double H = 1.0 / 240;
string id = args.Length > 0 ? args[0] : "parkside";
FilmDriver.CounterK = double.Parse(System.Environment.GetEnvironmentVariable("CK") ?? "1");
double s0 = args.Length > 1 ? double.Parse(args[1]) : 1980, dur = args.Length > 2 ? double.Parse(args[2]) : 7, pace = args.Length > 3 ? double.Parse(args[3]) : 0.96, lat0 = args.Length > 4 ? double.Parse(args[4]) : 0;
var ev = new List<double[]>();
if (args.Length > 5) foreach (var e in args[5].Split(',')) { var p = e.Split(':'); int k = p[2] == "p" ? 0 : p[2] == "g" ? 1 : p[2] == "l" ? 2 : 3; ev.Add(new[] { double.Parse(p[0]), double.Parse(p[1]), k, double.Parse(p[3]) }); }
var def = Circuits.All.First(d => d.id == id); var t = def.Build(); var cfg = CarConfig.ForClass(0); if (System.Environment.GetEnvironmentVariable("TCOFF") == "1") cfg.tc = TcMode.Off;
var line = RacingLine.Compute(t, cfg);
var c = new FormulaCar(cfg);
int i0 = (int)Math.Round(s0 / t.ds) % t.N; var p0 = t.pts[i0];
c.x = p0.x + p0.nx * (line.off[i0] + lat0); c.y = p0.y + p0.ny * (line.off[i0] + lat0); c.heading = Math.Atan2(p0.ty, p0.tx); c.vx = line.speed[i0];
var top = cfg.gearTopSpeeds; int g = 1; while (g < top.Length && top[g - 1] < c.vx * 3.6 * 1.08) g++; c.gear = g;
double tt = -1; int idx = i0; double maxSlip = 0, worstOff = 0; int step = 0;
while (tt < dur)
{
    var nr = t.Nearest(c.x, c.y, idx); idx = nr.idx;
    if (step % 4 == 0) WheelContact.Update(t, line, c, idx, nr.lateral, 1);
    double pc = pace, lt = lat0, gas = -1, brk = -1;
    foreach (var e in ev) if (tt >= e[0] && tt < e[1]) { if (e[2] == 0) pc *= e[3]; else if (e[2] == 1) gas = e[3]; else if (e[2] == 2) lt += e[3]; else brk = e[3]; }
    var inp = FilmDriver.Drive(t, line, c, idx, pc, lt, gas, brk);
    c.Step(inp, H); Traffic.Wall(c, t.pts[idx], nr.lateral, Traffic.WallOffset(t));
    double slip = Math.Atan2(c.vy, Math.Max(1, c.vx)) * 180 / Math.PI; if (tt > 0) maxSlip = Math.Max(maxSlip, Math.Abs(slip));
    double offW = Math.Abs(nr.lateral) - t.HalfWidth(idx); if (tt > 0) worstOff = Math.Max(worstOff, offW);
    if (step % 48 == 0 && tt >= 0) Console.WriteLine($"t {tt,5:F2} s {t.pts[idx].s,6:F0} v {Math.Sqrt(c.vx*c.vx+c.vy*c.vy)*3.6,5:F0} g{c.gear} lat {nr.lateral,5:F1}/{t.HalfWidth(idx):F1} slip {slip,5:F1} steer {inp.steer,5:F2} thr {inp.throttle:F2} brk {inp.brake:F2}");
    tt += H; step++;
}
Console.WriteLine($"max slip {maxSlip:F1} deg, worst off-track {worstOff:F2} m");
