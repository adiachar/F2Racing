// Circuit.cs — the data layer of the game world. Pure C# (no UnityEngine): the game, the AI and the offline
// trainer all read the same data.
//
//  * SurfaceTable: every surface a tyre can touch (asphalt, painted lines, kerbs, astroturf, gravel, grass...)
//    with its grip, rolling drag and bumpiness.
//  * CompoundTable: the tyre compounds (Soft / Medium / Hard).
//  * CircuitDef + Circuits.All: one entry per circuit (shape, width, start line, heights, style, run-off).
//    Adding a circuit means adding one entry here; the world, physics and AI are built from it.
//  * WheelContact: works out which surface each of the four tyres is on, every physics tick.
using System;

namespace FormulaSim
{
    // ------------------------------------------------------------------ surfaces
    public enum SurfaceType : byte { Asphalt, Paint, Kerb, SausageKerb, Astroturf, Gravel, Grass, Concrete, RunoffAsphalt }

    public struct SurfaceDef
    {
        public string name;
        public double mu;    // peak grip relative to clean, dry track asphalt
        public double roll;  // extra rolling resistance, as a share of the weight on that tyre
        public double bump;  // m, height of the surface's bumps (kerb ridges, ruts) — shakes the car, costs grip
    }

    public static class SurfaceTable
    {
        // Grip is relative to dry track asphalt. Measured road values for passenger tyres (BASt, TRL and
        // road-marking studies): dry asphalt and concrete peak friction around 0.7-1.0, cobbles 0.53-0.85,
        // painted markings and kerb paint noticeably lower, grass and gravel far lower. Racing slicks keep the
        // same ratios roughly; the absolute grip level comes from CarConfig.mu.
        public static readonly SurfaceDef[] Defs =
        {
            new SurfaceDef { name = "Asphalt",        mu = 1.00, roll = 0.000, bump = 0.000 },
            new SurfaceDef { name = "Painted line",   mu = 0.88, roll = 0.000, bump = 0.000 },
            new SurfaceDef { name = "Kerb",           mu = 0.90, roll = 0.004, bump = 0.008 },
            new SurfaceDef { name = "Sausage kerb",   mu = 0.70, roll = 0.030, bump = 0.045 },
            new SurfaceDef { name = "Astroturf",      mu = 0.62, roll = 0.020, bump = 0.003 },
            new SurfaceDef { name = "Gravel",         mu = 0.45, roll = 0.550, bump = 0.012 }, // the car sinks in: ~0.5 g of drag
            new SurfaceDef { name = "Grass",          mu = 0.38, roll = 0.060, bump = 0.006 },
            new SurfaceDef { name = "Concrete",       mu = 0.85, roll = 0.002, bump = 0.002 },
            new SurfaceDef { name = "Run-off asphalt",mu = 0.93, roll = 0.000, bump = 0.001 },
        };
        public static SurfaceDef Get(SurfaceType t) => Defs[(int)t];
        public static bool OnTrack(SurfaceType t) => t == SurfaceType.Asphalt || t == SurfaceType.Paint;
    }

    // ------------------------------------------------------------------ tyre compounds
    public enum Compound { Soft, Medium, Hard, Intermediate, Wet }

    public struct CompoundDef
    {
        public string name;
        public double grip;    // peak grip relative to the soft
        public double opt;     // deg C where the compound works best
        public double window;  // deg C away from opt where grip has dropped by CarConfig.tyreLoss
        public double life;    // relative tread life (soft = 1)
    }

    public static class CompoundTable
    {
        // Softer compounds grip more and warm up sooner but wear faster; harder ones need more heat.
        // (the tyre maker quotes softer compounds at roughly 0.5-1 s a lap quicker per step.)
        public static readonly CompoundDef[] Defs =
        {
            new CompoundDef { name = "Soft",   grip = 1.000, opt = 95,  window = 28, life = 1.0 },
            new CompoundDef { name = "Medium", grip = 0.986, opt = 105, window = 30, life = 1.7 },
            new CompoundDef { name = "Hard",   grip = 0.972, opt = 115, window = 32, life = 2.6 },
            // Wet-weather tyres (Adi, Dec 13: "check that intermediate and wet tyres have good grip in the wet"): softer
            // rubber that works cold. On the Soft's window (95 C) they ran at 50-70 C in the rain and lost up to a quarter
            // of their grip to temperature on top of the weather. Their grip against a slick comes from the game's
            // weather table (Weather.TrackFactor), so grip = 1 here. On a dry track they run far above these windows:
            // they overheat and blister. (est.: the tyre maker heats intermediates less than slicks and wets less again.)
            new CompoundDef { name = "Intermediate", grip = 1.000, opt = 70, window = 28, life = 1.0 },
            new CompoundDef { name = "Wet",          grip = 1.000, opt = 60, window = 28, life = 1.0 },
        };
        public static CompoundDef Get(Compound c) => Defs[(int)c];
    }

    // ------------------------------------------------------------------ circuits
    public enum CircuitStyle { Test, Street, Parkland }

    public class CircuitDef
    {
        public string id, name;
        public double[,] lonlat;         // centreline (lon, lat); null = the built-in test track
        public double[,] metric;         // or: centreline in metres with widths (TUM format: x, y, w_right, w_left)
        public double width = 12;        // m; TUM circuits: the corrected mean width (see Circuits.Tum)
        // where the pole car stands at the start: metres BEFORE the timing line (s = 0); negative = the grid lies past
        // the timing line (true at most circuits here: the 2026 race lap-1 positions put pole 26-287 m past it).
        // Track.GridIndex(k) turns it into the track point of grid slot k. 30 = the old fixed grid (N - 15 points).
        public double gridOffset = 30;
        public double startAt;           // m along the raw data where the real start/finish line is
        public double curveSigma;        // m, curvature spreading for a coarse outline (see Track.SmoothedCurvature)
        public double[,] curveFit;       // per corner {distance from start (m), curvature window (m)}, fitted offline
        public double[,] realCorners;    // per corner {distance from start (m), real minimum speed (km/h)}; the fit target
        public double[,] elev;           // {distance from the start line, height}; null = flat
        public double[,] bank;           // banked corners {from s, to s, degrees} (see Track.SetBanking); null = none
        public CircuitStyle style = CircuitStyle.Parkland;
        public double barrier = 9.3;     // m from the track edge to the barriers
        public double realPole;          // (display names: CircuitDef.name is the player-visible name; ids stay real-world keys)
        // s, real pole lap for comparison (0 = none)
        // which road this id carries: 0 = the first data, 1+ = the game's own layout that replaced it (Dec 17). Saved lap
        // records, ghosts and corner-training bests are kept per layout (SaveId), so an old road's times never show on a new one.
        public int layout;
        public string SaveId => layout > 0 ? id + "-L" + layout : id;
        // water: the track from waterFrom to waterTo (m from the start line) runs along a quay; the water lies on the
        // side towards (waterX, waterY) (track coordinates) and stretches out to sea
        public double waterFrom, waterTo, waterX, waterY;
        // tunnel: covered from tunnelFrom to tunnelTo (m from the start line)
        public double tunnelFrom, tunnelTo;
        public double forest = 0.3;      // 0 = open land, 1 = dense forest round the circuit (Greenwood)
        public int pitSide;              // side of the start straight the real pit lane is on: +1 left, -1 right of the direction of travel; 0 = let the world builder choose

        public Track Build()
        {
            var t = metric != null ? Track.LocalFit(Track.Build(TrackDataTum.Centre(metric), width), curveFit)
                  : lonlat == null ? Track.Build(null, width) : Track.FromLonLat(lonlat, width, startAt, elev, curveSigma, curveFit);
            if (metric != null && elev != null) t.SetElevation(elev);
            if (metric != null && Track.VariableWidth)
            {   // the TUM per-point widths, scaled by the same factor as the mean width
                t.halfW = TrackDataTum.HalfWidths(metric, t); double k = width / TrackDataTum.MeanWidth(metric);
                for (int i = 0; i < t.N; i++) t.halfW[i] *= k;
            }
            if (bank != null) t.SetBanking(bank);
            t.def = this;
            Layout(t);
            return t;
        }

        // kerbs and run-off for each side of each track point
        void Layout(Track t)
        {
            int N = t.N;
            t.kerbL = new float[N]; t.kerbR = new float[N];
            t.runL = new SurfaceType[N]; t.runR = new SurfaceType[N];
            var baseRun = style == CircuitStyle.Street ? SurfaceType.Concrete : SurfaceType.Grass;
            var curvy = new bool[N];
            for (int i = 0; i < N; i++) curvy[i] = Math.Abs(t.pts[i].curv) > 1.0 / 280;
            for (int i = 0; i < N; i++)
            {
                bool on = false;
                for (int j = -8; j <= 8 && !on; j++) on = curvy[(i + j + N) % N];
                t.kerbL[i] = t.kerbR[i] = on ? (float)Track.KerbWidth : 0f;
                t.runL[i] = t.runR[i] = baseRun;
            }
            RaisedKerbs(t);
            if (style != CircuitStyle.Parkland) return;
            Sausages(t);
            // gravel traps on the outside of slower corners, from a little before the apex to well after it
            int before = (int)Math.Round(20 / t.ds), after = (int)Math.Round(90 / t.ds);
            for (int i = 0; i < N; i++)
            {
                double c = t.pts[i].curv;
                if (Math.Abs(c) < 1.0 / 160) continue;
                var arr = c > 0 ? t.runR : t.runL; // left-hand corner: the outside is on the right
                for (int k = -before; k <= after; k++) arr[((i + k) % N + N) % N] = SurfaceType.Gravel;
            }
            // the real run-offs where they are mapped (Runoffs.cs) replace the generic grass and gravel
            var real = Runoffs.Of(id);
            if (real != null) Runoffs.Apply(t, real);
        }

        // Raised kerbs (Track.KerbLift): at some of the medium and slow corners (apex radius RaiseRmin-RaiseRmax m)
        // the kerb inside the apex (20 m before it to 15 m after) and the kerb outside the exit (5-45 m after the
        // apex) slope up to Track.KerbRise at the outer lip, easing in and out over 6 m; every other kerb stays flat.
        // Which corners: RaiseShare % of all the kerbed corners (rounded), taken from the medium and slow ones in an
        // order fixed per circuit (a hash of the circuit id and the corner's number along the lap).
        public const double RaiseRmin = 25, RaiseRmax = 200, RaiseShare = 0.4;
        // the circuit's fixed hash (FNV-1a of its id). The ids changed on Dec 20 (LapRecords.cs); each circuit keeps the
        // hash of the id it had before, so its raised kerbs, scenery and everything else seeded from it stay exactly as they were.
        public static uint IdSeed(string id)
        {
            switch (id)
            {
                case "marina": return 1028011234u; case "greenwood": return 3712052917u; case "parkside": return 3246976896u; case "airfield": return 3545103845u; case "thunderhills": return 1019385656u; case "redhill": return 2743400475u; case "goldvalley": return 1530576823u; case "redsun": return 3623051267u; case "alpinering": return 111608382u; case "sanddunes": return 1431138288u;
            }
            uint seed = 2166136261; foreach (char ch in id ?? "") { seed ^= ch; seed *= 16777619; }
            return seed;
        }
        void RaisedKerbs(Track t)
        {
            int N = t.N, W = (int)Math.Round(40 / t.ds);
            uint seed = IdSeed(id);
            var cand = new System.Collections.Generic.List<(uint h, int apex)>();
            int corners = 0;
            for (int i = 0; i < N; i++)
            {
                double c = Math.Abs(t.pts[i].curv);
                if (c < 1.0 / 280) continue; // (the kerbs' own threshold)
                bool peak = true; // the tightest point within 40 m (the first of equals)
                for (int k = -W; k <= W && peak; k++)
                {
                    if (k == 0) continue;
                    double c2 = Math.Abs(t.pts[((i + k) % N + N) % N].curv);
                    if (c2 > c || (c2 == c && k < 0)) peak = false;
                }
                if (!peak) continue;
                corners++;
                if (1 / c < RaiseRmin || 1 / c > RaiseRmax) continue;
                uint h = seed ^ ((uint)corners * 0x9E3779B1u); h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
                cand.Add((h, i));
            }
            cand.Sort((x, y) => x.h != y.h ? x.h.CompareTo(y.h) : x.apex.CompareTo(y.apex));
            int take = Math.Min(cand.Count, (int)Math.Round(RaiseShare * corners));
            t.kerbCorners = corners; t.raisedCorners = take;
            if (take == 0) return;
            var rl = new float[N]; var rr = new float[N];
            for (int q = 0; q < take; q++)
            {
                int i = cand[q].apex; bool leftTurn = t.pts[i].curv > 0; // the inside of a left-hander is on the left
                Raise(t, leftTurn ? rl : rr, i, -20, 15);
                Raise(t, leftTurn ? rr : rl, i, 5, 45);
            }
            for (int i = 0; i < N; i++) { if (t.kerbL[i] <= 0) rl[i] = 0; if (t.kerbR[i] <= 0) rr[i] = 0; }
            t.raiseL = rl; t.raiseR = rr;
        }
        // Sausage kerbs (Track.SausageLift): on the inside of every kerbed corner tighter than 45 m, from 20 m before
        // its apex to 20 m after it (the apex: the tightest point within 40 m, the nearest of equals, as WorldBuilder
        // has always placed the yellow humps; it now draws them from these arrays). Parkland circuits only.
        void Sausages(Track t)
        {
            int N = t.N; double ds = t.ds; int W = Math.Max(1, (int)Math.Round(40 / ds));
            byte[] sl = null, sr = null;
            for (int i = 0; i < N; i++)
            {
                int best = 0; double bc = 0;
                for (int k = -W; k <= W; k++)
                {
                    double c = Math.Abs(t.pts[((i + k) % N + N) % N].curv);
                    if (c > bc + 1e-9 || (c > bc - 1e-9 && Math.Abs(k) < Math.Abs(best))) { bc = c; best = k; }
                }
                if (bc <= 1e-6 || 1 / bc >= 45 || Math.Abs(best * ds) >= 20) continue;
                bool left = t.pts[((i + best) % N + N) % N].curv > 0; // left-hand bend: the inside is on the left
                if ((left ? t.kerbL[i] : t.kerbR[i]) <= 0) continue;
                if (sl == null) { sl = new byte[N]; sr = new byte[N]; }
                (left ? sl : sr)[i] = 1;
            }
            t.sausL = sl; t.sausR = sr;
        }
        static void Raise(Track t, float[] a, int apex, double from, double to)
        {
            const double Ease = 6;
            int i0 = (int)Math.Floor((from - Ease) / t.ds), i1 = (int)Math.Ceiling((to + Ease) / t.ds);
            for (int k = i0; k <= i1; k++)
            {
                double s = k * t.ds, w = Math.Min(1, Math.Min(s - (from - Ease), to + Ease - s) / Ease);
                if (w <= 0) continue;
                w = w * w * (3 - 2 * w);
                int j = ((apex + k) % t.N + t.N) % t.N;
                a[j] = Math.Max(a[j], (float)w);
            }
        }
    }

    public static class Circuits
    {
        public static readonly CircuitDef Test = new CircuitDef { id = "test", name = "Test track", width = 14, style = CircuitStyle.Parkland };
        public static readonly CircuitDef Marina = new CircuitDef
        {
            id = "marina", name = "Marina", lonlat = TrackData.Marina, width = TrackData.MarinaWidth, startAt = TrackData.MarinaStart,
            elev = TrackData.MarinaElev, style = CircuitStyle.Street, barrier = 2.65, realPole = 72.051, forest = 0.1, pitSide = -1,
            waterFrom = 1540, waterTo = 2890, waterX = 400, waterY = -100,   // the harbour and the sea
            tunnelFrom = 1560, tunnelTo = 1880,                               // the tunnel under the hotel
            // real minimum corner speeds (km/h) from published corner guides (F1 Chronicle, Honda, circuit guides);
            // the outline is too coarse (a point every 20 m) to give the true bend shapes, so each bend's curvature
            // spread is fitted offline (dotnet run -- fitgeo) until the ideal lap matches these speeds
            realCorners = new double[,] { { 168, 112 }, { 770, 157 }, { 862, 139 }, { 1084, 75 }, { 1216, 44 }, { 1310, 81 }, { 1398, 82 }, { 2056, 69 }, { 2338, 169 }, { 2492, 223 }, { 2688, 122 }, { 2886, 60 }, { 2974, 83 } },
            curveSigma = 4,
            curveFit = new double[,] { { 168, 13.5 }, { 770, 12.6 }, { 862, 22.0 }, { 1084, 7.5 }, { 1216, 0.0 }, { 1310, 10.8 }, { 1398, 11.2 }, { 2056, 3.5 }, { 2338, 16.5 }, { 2492, 23.9 }, { 2688, 10.0 }, { 2886, 5.0 }, { 2974, 3.2 } }, /*CURVEFIT:marina*/
        };
        // Sylvane Forest Circuit (Adi, Dec 17: the real layout replaced by the game's own): the Ardennes forest site with a new road built from
        // real-style corners of the circuits in a new order (Tools/TrackLayouts, TrackDataOriginal.cs). 7000 m, 23 corners,
        // about 86 m of climb: fast forest sweepers, two hilltop hairpins, a long downhill run back to the start; anticlockwise.
        // The timing line 200 m down the main straight, pole 20 m past it
        // so the whole grid (168 m) stands on the straight.
        public static readonly CircuitDef Greenwood = Tum("greenwood", "Greenwood", TrackDataOriginal.Sylvane, 1, elev: TrackDataOriginal.SylvaneElev, pit: 1, width: 12, grid: -20, layout: 2);
        // Helpers for TUM-format centre lines ({x, y, w_right, w_left} rows; the real-world TUM layouts and their measured
        // height profiles were removed Dec 17, the circuits below use the game's own layouts in TrackDataOriginal.cs).
        // A new piece of track: rows from+1 .. to-1 of a TUM centre line are replaced by a smooth cubic (Hermite) curve
        // that leaves row from and joins row to along the old directions; a row about every 5 m, widths blended.
        static double[,] Bypass(double[,] d, int from, int to)
        {
            int n = d.GetLength(0);
            double Dir(int i, int k) { double dx = d[i + 1, 0] - d[i - 1, 0], dy = d[i + 1, 1] - d[i - 1, 1], l = Math.Sqrt(dx * dx + dy * dy); return (k == 0 ? dx : dy) / l; }
            double x0 = d[from, 0], y0 = d[from, 1], x1 = d[to, 0], y1 = d[to, 1];
            double chord = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            double t0x = Dir(from, 0) * chord, t0y = Dir(from, 1) * chord, t1x = Dir(to, 0) * chord, t1y = Dir(to, 1) * chord;
            (double x, double y) H(double u)
            {
                double h00 = 2 * u * u * u - 3 * u * u + 1, h10 = u * u * u - 2 * u * u + u, h01 = -2 * u * u * u + 3 * u * u, h11 = u * u * u - u * u;
                return (h00 * x0 + h10 * t0x + h01 * x1 + h11 * t1x, h00 * y0 + h10 * t0y + h01 * y1 + h11 * t1y);
            }
            const int M = 2000; var cum = new double[M + 1]; var prev = H(0);
            for (int k = 1; k <= M; k++) { var q = H((double)k / M); cum[k] = cum[k - 1] + Math.Sqrt((q.x - prev.x) * (q.x - prev.x) + (q.y - prev.y) * (q.y - prev.y)); prev = q; }
            int m = Math.Max(2, (int)Math.Round(cum[M] / 5));
            var rows = new System.Collections.Generic.List<double[]>();
            for (int i = 0; i <= from; i++) rows.Add(new[] { d[i, 0], d[i, 1], d[i, 2], d[i, 3] });
            for (int j = 1, k = 0; j < m; j++)
            {
                double target = cum[M] * j / m; while (cum[k + 1] < target) k++;
                var q = H((k + (target - cum[k]) / Math.Max(1e-9, cum[k + 1] - cum[k])) / M); double w = (double)j / m;
                rows.Add(new[] { q.x, q.y, d[from, 2] + (d[to, 2] - d[from, 2]) * w, d[from, 3] + (d[to, 3] - d[from, 3]) * w });
            }
            for (int i = to; i < n; i++) rows.Add(new[] { d[i, 0], d[i, 1], d[i, 2], d[i, 3] });
            var r = new double[rows.Count, 4];
            for (int i = 0; i < rows.Count; i++) for (int c = 0; c < 4; c++) r[i, c] = rows[i][c];
            return r;
        }
        // A corrected piece of track: rows from+1 .. to-1 of a TUM centre line are replaced by a smooth curve (centripetal
        // Catmull-Rom spline) through the given points (x, y in the centre line's own coordinates), leaving row from
        // and joining row to along the old directions; a row about every 5 m, widths blended.
        static double[,] Reroute(double[,] d, int from, int to, double[,] via)
        {
            int n = d.GetLength(0), nv = via.GetLength(0);
            var c = new System.Collections.Generic.List<(double x, double y)> { (d[from - 3, 0], d[from - 3, 1]), (d[from, 0], d[from, 1]) };
            for (int i = 0; i < nv; i++) c.Add((via[i, 0], via[i, 1]));
            c.Add((d[to, 0], d[to, 1])); c.Add((d[to + 3, 0], d[to + 3, 1]));
            var fine = new System.Collections.Generic.List<(double x, double y)>();
            for (int k = 1; k + 2 < c.Count; k++)
            {
                var (p0, p1, p2, p3) = (c[k - 1], c[k], c[k + 1], c[k + 2]);
                double Kn((double x, double y) a, (double x, double y) b) => Math.Sqrt(Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y)));
                double t0 = 0, t1 = t0 + Kn(p0, p1), t2 = t1 + Kn(p1, p2), t3 = t2 + Kn(p2, p3);
                for (int j = 0; j < 200; j++)
                {
                    double t = t1 + (t2 - t1) * j / 200;
                    (double x, double y) L((double x, double y) a, (double x, double y) b, double ta, double tb) => (a.x + (b.x - a.x) * (t - ta) / (tb - ta), a.y + (b.y - a.y) * (t - ta) / (tb - ta));
                    var a1 = L(p0, p1, t0, t1); var a2 = L(p1, p2, t1, t2); var a3 = L(p2, p3, t2, t3);
                    var b1 = L(a1, a2, t0, t2); var b2 = L(a2, a3, t1, t3);
                    fine.Add(L(b1, b2, t1, t2));
                }
            }
            fine.Add((d[to, 0], d[to, 1]));
            int M = fine.Count - 1; var cum = new double[M + 1];
            for (int k = 1; k <= M; k++) cum[k] = cum[k - 1] + Math.Sqrt((fine[k].x - fine[k - 1].x) * (fine[k].x - fine[k - 1].x) + (fine[k].y - fine[k - 1].y) * (fine[k].y - fine[k - 1].y));
            int m = Math.Max(2, (int)Math.Round(cum[M] / 5));
            var rows = new System.Collections.Generic.List<double[]>();
            for (int i = 0; i <= from; i++) rows.Add(new[] { d[i, 0], d[i, 1], d[i, 2], d[i, 3] });
            for (int j = 1, k = 0; j < m; j++)
            {
                double target = cum[M] * j / m; while (cum[k + 1] < target) k++;
                double u = (target - cum[k]) / Math.Max(1e-9, cum[k + 1] - cum[k]), w = (double)j / m;
                rows.Add(new[] { fine[k].x + (fine[k + 1].x - fine[k].x) * u, fine[k].y + (fine[k + 1].y - fine[k].y) * u, d[from, 2] + (d[to, 2] - d[from, 2]) * w, d[from, 3] + (d[to, 3] - d[from, 3]) * w });
            }
            for (int i = to; i < n; i++) rows.Add(new[] { d[i, 0], d[i, 1], d[i, 2], d[i, 3] });
            var r = new double[rows.Count, 4];
            for (int i = 0; i < rows.Count; i++) for (int q = 0; q < 4; q++) r[i, q] = rows[i][q];
            return r;
        }
        // The same centre line begun k rows later (moves the start/finish line k x 5 m along the lap).
        static double[,] StartAtRow(double[,] d, int k)
        {
            int n = d.GetLength(0); var r = new double[n, 4];
            for (int i = 0; i < n; i++) for (int q = 0; q < 4; q++) r[i, q] = d[(i + k) % n, q];
            return r;
        }
        // Height keys {s, h} for a start line moved d metres on: every key d earlier, the ones that fall before the
        // line wrapped round to the end of the lap (period = last key + key spacing).
        static double[,] Shift(double[,] k, double d)
        {
            int n = k.GetLength(0); double period = k[n - 1, 0] + (k[1, 0] - k[0, 0]);
            var rows = new System.Collections.Generic.List<(double s, double h)>();
            for (int i = 0; i < n; i++) { double x = k[i, 0] - d; rows.Add((x < 0 ? x + period : x, k[i, 1])); }
            rows.Sort((a, b) => a.s.CompareTo(b.s));
            var r = new double[n, 2]; for (int i = 0; i < n; i++) { r[i, 0] = rows[i].s; r[i, 1] = rows[i].h; }
            return r;
        }
        // The same centre line with its x and y multiplied by f (widths unchanged): brings the lap length to the official one.
        static double[,] Scaled(double[,] d, double f)
        {
            int n = d.GetLength(0); var r = new double[n, 4];
            for (int i = 0; i < n; i++) { r[i, 0] = d[i, 0] * f; r[i, 1] = d[i, 1] * f; r[i, 2] = d[i, 2]; r[i, 3] = d[i, 3]; }
            return r;
        }
        // Corner shapes: the TUM centre lines make many bends far tighter than the real road (the fast right 193 km/h on the
        // ideal lap, Loop 47). Each circuit lists real minimum speeds for its main corners (realCorners: ESTIMATES
        // for a 2026 car from 2024-25 pole-lap speed traces and corner guides, rounded to 5 km/h, not measured), and
        // dotnet run -- fitgeo <id> [max move m] fits each bend's curvature window (Track.LocalFit) to them, with no
        // bend allowed to move more than 6 m from the measured centre line.
        // real: realCorners {s, km/h, reach m}; fit: the fitted curveFit {s, window m, reach m} (dotnet run -- fitgeo <id>)
        // pit: the pit lane's side of the start straight (-1 right, +1 left); the game's own layouts put it on the inside
        // of the lap (right on a clockwise lap, left on an anticlockwise one).
        static CircuitDef Tum(string id, string name, double[,] d, double forest, double pole = 0, double[,] elev = null, double[,] real = null, double[,] fit = null, double[,] bank = null, int pit = -1, double width = 0, double grid = 30, int layout = 0) =>
            new CircuitDef { id = id, name = name, metric = d, width = width > 0 ? width : TrackDataTum.MeanWidth(d), gridOffset = grid, style = CircuitStyle.Parkland, forest = forest, realPole = pole, elev = elev, realCorners = real, curveFit = fit, bank = bank, pitSide = pit, layout = layout };
        // Autodromo Verdano (Adi, Dec 17: the real layout replaced by the game's own): the royal park site with a new road built from
        // real-style corners of the circuits in a new order (Tools/TrackLayouts, TrackDataOriginal.cs). 5794 m, 12 corners,
        // about 20 m of climb: long flat-out straights, chicanes, fast sweeping corners; clockwise.
        // The timing line 200 m down the main straight, pole 20 m past it
        // so the whole grid (168 m) stands on the straight.
        public static readonly CircuitDef Parkside = Tum("parkside", "Parkside", TrackDataOriginal.Verdano, 0.8, elev: TrackDataOriginal.VerdanoElev, pit: -1, width: 12, grid: -20, layout: 2);
        // Wexmoor Airfield Circuit (Adi, Dec 17: the real layout replaced by the game's own): the old airfield site with a new road built from
        // real-style corners of the circuits in a new order (Tools/TrackLayouts, TrackDataOriginal.cs). 5886 m, 17 corners,
        // about 10 m of climb: snaking esses, a tight hairpin, a long fast loop in the south; anticlockwise.
        // The timing line 200 m down the main straight, pole 20 m past it
        // so the whole grid (168 m) stands on the straight.
        public static readonly CircuitDef Airfield = Tum("airfield", "Airfield", TrackDataOriginal.Wexmoor, 0.15, elev: TrackDataOriginal.WexmoorElev, pit: 1, width: 13, grid: -20, layout: 2);
        // Kaminari Hills Circuit (Adi, Dec 17: the real layout replaced by the game's own): the bay hills site with a new road built from
        // real-style corners of the circuits in a new order (Tools/TrackLayouts, TrackDataOriginal.cs). 5804 m, 23 corners,
        // about 43 m of climb: a long straight, a twisty west loop, fast esses and a hairpin in the east; clockwise.
        // The timing line 200 m down the main straight, pole 20 m past it
        // so the whole grid (168 m) stands on the straight.
        public static readonly CircuitDef ThunderHills = Tum("thunderhills", "Thunder Hills", TrackDataOriginal.Kaminari, 0.5, elev: TrackDataOriginal.KaminariElev, pit: -1, width: 12, grid: -20, layout: 2);
        // Bluestem Ridge Circuit (Adi, Dec 17: the real layout replaced by the game's own): the hill country site with a new road built from
        // real-style corners of the circuits in a new order (Tools/TrackLayouts, TrackDataOriginal.cs). 5512 m, 20 corners,
        // about 30 m of climb: a hairpin start, long fast straights, a tight twisty middle section; clockwise.
        // The timing line 200 m down the main straight, pole 20 m past it
        // so the whole grid (168 m) stands on the straight.
        public static readonly CircuitDef RedHill = Tum("redhill", "Red Hill", TrackDataOriginal.Bluestem, 0.1, elev: TrackDataOriginal.BluestemElev, pit: -1, width: 13, grid: -20, layout: 2);
        // Arany Valley Ring (Adi, Dec 17: the real layout replaced by the game's own): the valley site with a new road built from
        // real-style corners of the circuits in a new order (Tools/TrackLayouts, TrackDataOriginal.cs). 4372 m, 15 corners,
        // about 38 m of climb: twisty and technical, hairpins at both ends, one long sweeping straight; anticlockwise.
        // The timing line 200 m down the main straight, pole 20 m past it
        // so the whole grid (168 m) stands on the straight.
        public static readonly CircuitDef GoldValley = Tum("goldvalley", "Gold Valley", TrackDataOriginal.Arany, 0.3, elev: TrackDataOriginal.AranyElev, pit: 1, width: 12, grid: -20, layout: 1);
        // Sol Roig Circuit (Adi, Dec 17: the real layout replaced by the game's own): the Valles site with a new road built from
        // real-style corners of the circuits in a new order (Tools/TrackLayouts, TrackDataOriginal.cs). 4654 m, 15 corners,
        // about 30 m of climb: a long main straight, a snaking middle sector, a tight hairpin at the far end; anticlockwise.
        // The timing line 200 m down the main straight, pole 20 m past it
        // so the whole grid (168 m) stands on the straight.
        public static readonly CircuitDef RedSun = Tum("redsun", "Red Sun", TrackDataOriginal.SolRoig, 0.2, elev: TrackDataOriginal.SolRoigElev, pit: 1, width: 12, grid: -20, layout: 2);
        // Edelgrat Ring (Adi, Dec 17: the real layout replaced by the game's own): the alpine valley site with a new road built from
        // real-style corners of the circuits in a new order (Tools/TrackLayouts, TrackDataOriginal.cs). 4318 m, 11 corners,
        // about 50 m of climb: long uphill straights, two hairpins, a quick chicane in the middle; clockwise.
        // The timing line 200 m down the main straight, pole 20 m past it
        // so the whole grid (168 m) stands on the straight.
        public static readonly CircuitDef AlpineRing = Tum("alpinering", "Alpine Ring", TrackDataOriginal.Edelgrat, 0.5, elev: TrackDataOriginal.EdelgratElev, pit: -1, width: 11, grid: -20, layout: 1);
        // Duinwind Circuit (Adi, Dec 17: the real layout replaced by the game's own): the North Sea dunes site with a new
        // road, built from real-style corners of the other circuits in a new order (Tools/TrackLayouts, TrackDataOriginal.cs).
        // 4260 m, 17 corners, about 8 m of climb; clockwise; the timing line 150 m down the 270 m main straight, pole 20 m
        // past it so the whole grid (168 m) stands on the straight, clear of the kink before it.
        public static readonly CircuitDef SandDunes = Tum("sanddunes", "Sand Dunes", TrackDataOriginal.Duinwind, 0.2, elev: TrackDataOriginal.DuinwindElev, width: 12, grid: -20, layout: 1);
        // order matters: the AI tuning table (AiTuning.Trained) uses the same order
        public static readonly CircuitDef[] All = { Test, Marina, Greenwood, Parkside, Airfield, ThunderHills, RedHill, GoldValley, RedSun, AlpineRing, SandDunes };
    }

    // ------------------------------------------------------------------ tyre contact
    public static class WheelContact
    {
        // Set the surface under each tyre (0 FL, 1 FR, 2 RL, 3 RR) from the car's nearest track point and
        // lateral offset. rubber: 0..1 how rubbered-in the circuit is (grip on the asphalt rises with it).
        // marbles: 0..1 how much worn-off rubber lies off the line (builds up through a race as the tyres wear);
        // off the line it adds to the "dirty side" grip loss, up to 4 % + 10 % = 14 % with marbles at 1 (est.).
        public static void Update(Track t, RacingLine line, FormulaCar car, int idx, double lat, double rubber, double marbles = 0)
        {
            if (idx < 0 || t.kerbL == null) return;
            var c = car.cfg; var p = t.pts[idx];
            // banking under the car, as the car sees it (driving the wrong way round, the road leans the other way)
            car.bank = t.bank == null ? 0 : t.bank[idx] * (Math.Cos(car.heading) * p.tx + Math.Sin(car.heading) * p.ty >= 0 ? 1 : -1);
            double bw = c.wheelbase * c.frontWeight, aw = c.wheelbase - bw; // CG to rear, CG to front
            double ch = Math.Cos(car.heading), sh = Math.Sin(car.heading);
            for (int w = 0; w < 4; w++)
            {
                double along = w < 2 ? aw : -bw, side = (w % 2 == 0 ? 1 : -1) * c.track / 2; // + side = left
                double dx = ch * along - sh * side, dy = sh * along + ch * side;
                double wl = lat + dx * p.nx + dy * p.ny;
                int wi = ((idx + (int)Math.Round((dx * p.tx + dy * p.ty) / t.ds)) % t.N + t.N) % t.N;
                var type = t.SurfaceAt(wi, wl);
                var def = SurfaceTable.Get(type);
                double mu = def.mu;
                if (SurfaceTable.OnTrack(type))
                {
                    // the rubbered-in racing line grips best; the session's rubber build-up lifts the whole track
                    mu *= 0.975 + 0.025 * rubber;
                    if (line != null) { double off = Math.Abs(wl - line.off[wi]), u = Math.Min(1, Math.Max(0, (off - 1.5) / 2.5)); mu *= 1 - (0.04 + 0.10 * marbles) * u * u * (3 - 2 * u); }
                }
                car.SetWheelSurface(w, type, mu, def.roll, def.bump);
                car.wLift[w] = type == SurfaceType.Kerb ? t.KerbLift(wi, wl) : type == SurfaceType.SausageKerb ? t.SausageLift(wi, wl) : 0; // a raised kerb or a sausage lifts the tyre (Track.KerbLift / SausageLift)
            }
        }
    }
}
