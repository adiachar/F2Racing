// TrackGuide.cs — the track guide's numbers (Adi, Dec 17: "every turn's details a racer needs"): built once when the guide
// opens, from the circuit and the same racing line and speed profile the race uses (RacingLine.Compute), so whatever
// layout a circuit has, the guide is right for it. Pure C# (System.Math only), like the physics, so Tools can check it.
//
// A turn: where the line bends tighter than a 230 m radius (and somewhere under 170 m), same-direction bends closer than
// 45 m being one turn (CornerCoach's rule). For each: the braking zone before it (the profile's own braking points), the
// board to brake at (the 200 / 150 / 100 / 50 boards stand at those distances before the end of braking, Scenery.Boards),
// the speeds in, at the apex and out, the gear at the apex, the lateral g, the line's side at entry, apex and exit, the
// turn's angle and what kind of turn it is.
using System;

namespace FormulaSim
{
    public sealed class TrackGuide
    {
        public const int KindHairpin = 0, KindSlow = 1, KindMedium = 2, KindFast = 3, KindKink = 4;
        public const int BrakeNone = 0, BrakeLift = 1, BrakeLight = 2, BrakeMedium = 3, BrakeHeavy = 4;

        public struct Turn
        {
            public int entry, apex, exit;       // track points: turn-in, the slowest point, the end of the bend
            public int brakeAt, brakeEnd;       // the braking zone (-1: none)
            public int powerAt;                 // full throttle again (first accelerating point after the apex)
            public int dir;                     // +1 left, -1 right
            public int kind, brake, gear, board;// board: 200 / 150 / 100 / 50, 0 none
            public double angle;                // degrees turned
            public double vIn, vApex, vOut;     // km/h
            public double brakeLen, decelG, latG, radius; // m, g, g, m
            public double grade;                // the braking zone's slope (rise per metre, + uphill)
            public double crest;                // vertical curvature at the apex (- = over a crest, the car goes light)
            public double straightAfter;        // m of full throttle after the turn
            public int sideIn, sideApex, sideOut; // the line's side: +1 left, -1 right, 0 middle
            public bool chicane;                // the next turn bends the other way straight after this one
        }

        public int N;
        public double length, lapTime, topSpeed, fullPct, brakePct;
        public float[] x, y;        // the line's points (m, the track's frame)
        public float[] cx, cy;      // the centreline's points
        public float[] nx, ny;      // the centreline's normals
        public float[] halfW;       // track half width (m)
        public float[] v;           // km/h
        public float[] t;           // s from the line, cumulative
        public sbyte[] phase;       // +1 power, 0 at the limit, -1 braking
        public float[] thr, brk;    // a driver's pedals along the lap (0..1), from the speed profile
        public int[] gearAt;        // the gear at every point
        public int[] turnAt;        // which turn a point belongs to (from its braking point to its exit), -1 none
        public Turn[] turns;

        public static TrackGuide Build(Track tr, RacingLine line, CarConfig cfg)
        {
            var g = new TrackGuide();
            int N = tr.N; double ds = tr.ds;
            g.N = N; g.length = tr.length; g.lapTime = line.lapTime;
            g.x = new float[N]; g.y = new float[N]; g.cx = new float[N]; g.cy = new float[N]; g.nx = new float[N]; g.ny = new float[N];
            g.halfW = new float[N]; g.v = new float[N]; g.t = new float[N + 1]; g.phase = new sbyte[N];
            g.thr = new float[N]; g.brk = new float[N]; g.gearAt = new int[N]; g.turnAt = new int[N];
            double tt = 0; int full = 0, brk = 0;
            for (int i = 0; i < N; i++)
            {
                var p = tr.pts[i];
                g.x[i] = (float)line.x[i]; g.y[i] = (float)line.y[i];
                g.cx[i] = (float)p.x; g.cy[i] = (float)p.y; g.nx[i] = (float)p.nx; g.ny[i] = (float)p.ny;
                g.halfW[i] = (float)tr.HalfWidth(i);
                double vi = line.speed[i] * 3.6; g.v[i] = (float)vi; if (vi > g.topSpeed) g.topSpeed = vi;
                g.phase[i] = line.phase[i];
                g.t[i] = (float)tt; tt += line.ds[i] / Math.Max(1.0, line.speed[i]);
                g.gearAt[i] = GearFor(cfg, vi);
                g.turnAt[i] = -1;
                if (line.phase[i] > 0) full++; else if (line.phase[i] < 0) brk++;
            }
            g.t[N] = (float)tt; if (g.lapTime <= 0) g.lapTime = tt;
            g.fullPct = 100.0 * full / N; g.brakePct = 100.0 * brk / N;
            // the pedals: full throttle where the car accelerates, the brake by how hard the profile slows, a part throttle
            // at the cornering limit
            for (int i = 0; i < N; i++)
            {
                int j = (i + 1) % N;
                if (line.phase[i] > 0) { g.thr[i] = 1f; continue; }
                if (line.phase[i] == 0) { g.thr[i] = 0.35f; continue; }
                double vi = line.speed[i], vj = line.speed[j], dec = (vi * vi - vj * vj) / (2 * Math.Max(0.1, line.ds[i])) / 9.81;
                g.brk[i] = (float)Math.Max(0.15, Math.Min(1.0, dec / 4.5));
            }

            // ---- the turns
            const double kEnter = 1.0 / 230, kPeak = 1.0 / 170;
            int gap = Math.Max(1, (int)Math.Round(45 / ds)), minLen = Math.Max(2, (int)Math.Round(18 / ds));
            var list = new System.Collections.Generic.List<Turn>();
            // start where the line is straight, so no turn is cut in two by the start line
            int i0 = 0; while (i0 < N && Math.Abs(line.curv[i0]) >= kEnter) i0++;
            int c = 0;
            while (c < N)
            {
                int i = (i0 + c) % N;
                if (Math.Abs(line.curv[i]) < kEnter) { c++; continue; }
                int sign = Math.Sign(line.curv[i]), e = c, last = c; double peak = 0;
                while (e < N + gap)
                {
                    double k = line.curv[(i0 + e) % N];
                    if (Math.Abs(k) >= kEnter && Math.Sign(k) == sign) { last = e; if (Math.Abs(k) > peak) peak = Math.Abs(k); }
                    else if (e - last > gap || (Math.Abs(k) >= kEnter && Math.Sign(k) != sign)) break;
                    e++;
                }
                if (last - c >= minLen && peak >= kPeak)
                {
                    var T = new Turn { entry = i, exit = (i0 + last) % N, dir = sign };
                    // the apex: the slowest point of the bend
                    double vmin = double.MaxValue; int ap = i;
                    for (int q = c; q <= last; q++) { int k = (i0 + q) % N; if (line.speed[k] < vmin) { vmin = line.speed[k]; ap = k; } }
                    T.apex = ap; T.vApex = vmin * 3.6;
                    double ang = 0; for (int q = c; q <= last; q++) ang += line.curv[(i0 + q) % N] * line.ds[(i0 + q) % N];
                    T.angle = Math.Abs(ang) * 180 / Math.PI;
                    T.radius = 1.0 / Math.Max(1e-4, peak);
                    list.Add(T);
                }
                c = Math.Max(e, last + 1);
            }
            // in lap order from the start line
            list.Sort((a, b) => a.entry.CompareTo(b.entry));
            var turns = list.ToArray(); int n = turns.Length;
            for (int k = 0; k < n; k++)
            {
                ref var T = ref turns[k];
                int ap = T.apex;
                // the braking zone: back from the apex while the speed keeps rising (the run-up to the turn, its top speed
                // at the start), then the braking points inside that stretch, first to last. (Walking back over the
                // braking points alone missed zones with a short throttle blip in them: Porto Reale's chicane after the
                // tunnel read as "a lift" from 141 km/h.)
                int j = ap, steps = 0, maxBack = (int)(450 / ds);
                while (steps < maxBack && line.speed[W(j - 1, N)] >= line.speed[j] - 0.02) { j = W(j - 1, N); steps++; }
                int bEnd = -1, bAt = -1;
                for (int q = 0, m = Dist(j, ap, N); q <= m; q++)
                {
                    int i2 = W(j + q, N);
                    if (line.phase[i2] < 0) { if (bAt < 0) bAt = i2; bEnd = i2; }
                }
                // a braking zone belongs to the previous turn if it starts before that turn's exit (a chicane's second part)
                int prevExit = k > 0 ? turns[k - 1].exit : -1;
                if (bAt >= 0 && k > 0 && Dist(prevExit, bAt, N) > N / 2) bAt = W(prevExit + 1, N);
                T.brakeAt = bAt; T.brakeEnd = bEnd;
                int from = bAt >= 0 ? bAt : T.entry;
                double vin = 0; for (int q = 0; q < 4; q++) vin = Math.Max(vin, line.speed[W(from - q, N)]);
                T.vIn = Math.Max(vin, line.speed[T.entry]) * 3.6;
                if (bAt >= 0)
                {
                    T.brakeLen = Dist(bAt, bEnd, N) * ds + ds;
                    double v0 = line.speed[bAt], v1 = line.speed[W(bEnd + 1, N)];
                    T.decelG = (v0 * v0 - v1 * v1) / (2 * Math.Max(1, T.brakeLen)) / 9.81;
                    double drop = (v0 - v1) * 3.6;
                    T.brake = drop >= 110 ? BrakeHeavy : drop >= 50 ? BrakeMedium : drop >= 14 ? BrakeLight : BrakeLift;
                    if (T.brake == BrakeLift && T.vIn - T.vApex > 25) T.brake = BrakeLight;   // a short press, but a big slow-down into the bend: say brake, not lift
                    // the board (Scenery.Boards: only for zones that drop 14 km/h or more over 35 m or more; a board stands
                    // at its distance before the end of braking): the nearest one at or after the braking point
                    if (drop >= 14 && T.brakeLen >= 35)
                    {
                        int[] boards = { 200, 150, 100, 50 };
                        for (int q = 0; q < 4; q++) if (boards[q] <= T.brakeLen + 12) { T.board = boards[q]; break; }
                    }
                    double gs = 0; int gn = 0;
                    if (line.grade != null) for (int q = 0; q <= Dist(bAt, bEnd, N); q++) { gs += line.grade[W(bAt + q, N)]; gn++; }
                    T.grade = gn > 0 ? gs / gn : 0;
                }
                else
                {
                    double drop = (line.speed[T.entry] - line.speed[ap]) * 3.6;
                    T.brake = drop >= 5 ? BrakeLift : BrakeNone;
                }
                // back on full power, and the speed out: where the turn ends or the throttle is full, whichever is later
                int pw = ap; steps = 0; while (steps < maxBack && line.phase[pw] <= 0) { pw = W(pw + 1, N); steps++; }
                T.powerAt = pw;
                int outAt = Dist(ap, T.exit, N) >= Dist(ap, pw, N) ? T.exit : pw;
                T.vOut = line.speed[outAt] * 3.6;
                T.gear = GearFor(cfg, T.vApex);
                double kap = Math.Abs(line.curv[ap]), va = line.speed[ap];
                T.latG = va * va * kap / 9.81;
                T.crest = line.vcurv != null ? line.vcurv[ap] : 0;
                // the line's side (the track half width, the line's offset: > 40 % of it to one side)
                T.sideIn = Side(line, tr, W(T.entry - (int)(25 / ds), N));
                T.sideApex = Side(line, tr, ap);
                T.sideOut = Side(line, tr, W(T.exit + (int)(25 / ds), N));
                T.kind = T.brake <= BrakeLift && T.angle < 35 ? KindKink
                       : T.angle >= 120 && T.vApex < 110 ? KindHairpin
                       : T.vApex < 120 ? KindSlow : T.vApex < 195 ? KindMedium : KindFast;
            }
            for (int k = 0; k < n; k++)
            {
                ref var T = ref turns[k];
                var nxT = turns[(k + 1) % n];
                T.chicane = n > 1 && nxT.dir != T.dir && Dist(T.exit, nxT.entry, N) * ds < 70;
                // full throttle after the turn: from the power point to the next braking (or lift) point
                int stop = nxT.brakeAt >= 0 ? nxT.brakeAt : nxT.entry;
                T.straightAfter = n > 1 ? Dist(T.powerAt, stop, N) * ds : g.length;
                if (T.straightAfter > g.length * 0.9) T.straightAfter = 0;
                // the points that belong to this turn (its braking point to its exit or full power, whichever is later)
                int a = T.brakeAt >= 0 ? T.brakeAt : W(T.entry - (int)(30 / ds), N);
                int b = Dist(T.apex, T.exit, N) >= Dist(T.apex, T.powerAt, N) ? T.exit : T.powerAt;
                int len = Dist(a, b, N);
                for (int q = 0; q <= len; q++) g.turnAt[W(a + q, N)] = k;
            }
            g.turns = turns;
            return g;
        }

        static int W(int i, int N) => ((i % N) + N) % N;
        // points from a forward to b (0..N-1)
        public static int Dist(int a, int b, int N) => W(b - a, N);
        static int Side(RacingLine line, Track tr, int i)
        {
            double o = line.off[i], hw = tr.HalfWidth(i);
            return o > 0.4 * hw ? 1 : o < -0.4 * hw ? -1 : 0;
        }
        // the gear a driver holds at v km/h: the lowest whose top speed the auto gearbox holds (it shifts down below 86 % of a gear's top speed, FormulaCar)
        public static int GearFor(CarConfig c, double kmh)
        {
            var gs = c.gearTopSpeeds;
            for (int k = 0; k < gs.Length; k++) if (kmh <= gs[k] * 0.86) return k + 1;
            return gs.Length;
        }

        // the time on the line at track point i plus a fraction (s)
        public float TimeAt(float idx)
        {
            int i = (int)idx; float f = idx - i; i = W(i, N);
            return t[i] + (t[i + 1] - t[i]) * f;
        }
        // the point (fractional index) the line reaches at time s (s wraps by the lap)
        public float IndexAt(float s)
        {
            float lap = t[N]; s %= lap; if (s < 0) s += lap;
            int lo = 0, hi = N;
            while (lo < hi - 1) { int mid = (lo + hi) >> 1; if (t[mid] <= s) lo = mid; else hi = mid; }
            float dt = t[lo + 1] - t[lo];
            return lo + (dt > 1e-6f ? (s - t[lo]) / dt : 0f);
        }
    }
}
