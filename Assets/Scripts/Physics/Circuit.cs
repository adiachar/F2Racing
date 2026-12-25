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
        // The AI drivers' gains on this circuit (AiTuning, AiDriver.cs). They sit in the circuit's own definition, so a
        // circuit is found by what it is and never by its place in a list (structure step 4). aiGains: the seven trained
        // values in AiTuning.ToArray order (Tools/PhysicsCheck "train" writes them); null = the untrained defaults.
        // aiLowAero: per car class (0 Premier, 1 Challenger, 2 Rookie) { x grip, x brakeUse } at the game's 36 % downforce
        // (AiTuning.ForGame); null or a class it does not have = unchanged.
        public double[] aiGains;
        public double[][] aiLowAero;
        public CircuitDef Ai(double[] gains, params double[][] lowAero) { aiGains = gains; aiLowAero = lowAero; return this; }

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
        // the id a circuit had before Dec 20 (the online room version print still hashes these, so old and new builds agree)
        public static string OldId(string id)
        {
            switch (id)
            {
                case "marina": return "monaco"; case "greenwood": return "spa"; case "parkside": return "monza"; case "airfield": return "silverstone"; case "thunderhills": return "suzuka"; case "redhill": return "austin"; case "goldvalley": return "budapest"; case "redsun": return "catalunya"; case "alpinering": return "spielberg"; case "sanddunes": return "zandvoort";
            }
            return id;
        }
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
