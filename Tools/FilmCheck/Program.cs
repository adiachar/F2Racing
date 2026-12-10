// FilmCheck: runs a film=race scene headless (the same scripted drivers, FilmDriver.cs, and the rivals' AI) to tune
// a shot before filming it. Prints every car's place along the lap and side, gaps and contacts.
//   dotnet run -c Release -- monza 1900 7 pace=0.97 plat=-1 "ev=4.0:4.6:g:1" "rv=1:3.6:0;30:0:0" "r0=1.02|3.5|2:3:l:-4" ck=0.4 tcoff=1
using FormulaSim;
const double H = 1.0 / 240;
string id = args[0]; double s0 = double.Parse(args[1]), dur = double.Parse(args[2]);
var q = new Dictionary<string, string>();
foreach (var a in args.Skip(3)) { int e = a.IndexOf('='); if (e > 0) q[a.Substring(0, e)] = a.Substring(e + 1); }
string G(string k, string d) => q.TryGetValue(k, out var v) ? v : d;
double D(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
var def = Circuits.All.First(d => d.id == id); var t = def.Build(); var cfg = CarConfig.ForClass(0);
if (G("tcoff", "0") == "1") cfg.tc = TcMode.Off;
FilmDriver.CounterK = D(G("ck", "0.6"));
var line = RacingLine.Compute(t, cfg); int N = t.N;
var ps = new FilmScript { pace = D(G("pace", "0.97")), lat = D(G("plat", "0")) }; ps.AddEvents(G("ev", ""));
int i0 = (int)Math.Round(s0 / t.ds) % N; double v0 = line.speed[i0];
void Gear(FormulaCar c) { var top = c.cfg.gearTopSpeeds; int g = 1; while (g < top.Length && top[g - 1] < c.vx * 3.6 * 1.08) g++; c.gear = g; }
void Put(FormulaCar c, int i, double lat, double v) { var p = t.pts[i]; c.x = p.x + p.nx * lat; c.y = p.y + p.ny * lat; c.heading = Math.Atan2(p.ty, p.tx); c.vx = v; Gear(c); }
var me = new FormulaCar(cfg); Put(me, i0, line.off[i0] + ps.lat, v0);
var rivals = new List<AiDriver>(); var scripts = new List<FilmScript>();
var tune = AiTuning.For(Array.IndexOf(Circuits.All, def));
var rv = G("rv", "").Split(';', StringSplitOptions.RemoveEmptyEntries);
for (int k = 0; k < rv.Length; k++)
{
    var p = rv[k].Split(':'); double ahead = D(p[0]), lat = D(p[1]), dk = p.Length > 2 ? D(p[2]) : 0;
    var ai = new AiDriver(t, line, cfg, new DriverProfile { name = "r" + k, pace = p.Length > 3 ? D(p[3]) : 0.9, consistency = 1, aggression = 0.5 }, tune, 1, k + 1);
    int j = ((i0 + (int)Math.Round(ahead / t.ds)) % N + N) % N;
    ai.Place(j, line.off[j] + lat, v0 + dk / 3.6); Gear(ai.car);
    rivals.Add(ai); scripts.Add(q.ContainsKey("r" + k) ? FilmScript.Parse(q["r" + k]) : null);
}
double tt = 0; int idx = i0, step = 0, contacts = 0; double minGap = 99;
string Where(FormulaCar c, int hint) { var n = t.Nearest(c.x, c.y, hint); return $"{t.pts[n.idx].s,5:F0}/{n.lateral,5:F1} {Math.Sqrt(c.vx * c.vx + c.vy * c.vy) * 3.6,3:F0}"; }
while (tt < dur)
{
    var nr = t.Nearest(me.x, me.y, idx); idx = nr.idx;
    if (step % 4 == 0) WheelContact.Update(t, line, me, idx, nr.lateral, 1);
    me.Step(ps.Input(t, line, me, idx, tt), H); Traffic.Wall(me, t.pts[idx], nr.lateral, Traffic.WallOffset(t));
    for (int k = 0; k < rivals.Count; k++)
    {
        var r = rivals[k];
        if (step % 4 == 0) { r.Think(4 * H, tt, rivals, me, idx, nr.lateral); WheelContact.Update(t, line, r.car, r.idx, r.lateral, 1); }
        var inp = scripts[k] != null ? scripts[k].Input(t, line, r.car, r.idx, tt) : r.LastInput;
        r.car.Step(inp, H);
        if (Traffic.Collide(me, r.car)) contacts++;
        for (int m = k + 1; m < rivals.Count; m++) if (Traffic.Collide(r.car, rivals[m].car)) contacts++;
        double dx = r.car.x - me.x, dy = r.car.y - me.y; minGap = Math.Min(minGap, Math.Sqrt(dx * dx + dy * dy));
    }
    if (step % 48 == 0)
    {
        double slip = Math.Atan2(me.vy, Math.Max(1, me.vx)) * 180 / Math.PI;
        Console.Write($"t {tt,4:F1} me {Where(me, idx)} slip {slip,5:F1} |");
        foreach (var r in rivals) Console.Write($" {Where(r.car, r.idx)} |");
        Console.WriteLine();
    }
    tt += H; step++;
}
Console.WriteLine($"contacts {contacts} steps, closest centre gap {minGap:F2} m (cars touch below ~1.9 m side by side)");
