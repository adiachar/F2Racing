// CornerCoach.cs — the corner coach (Practice): after a lap, compares it with a reference lap (the best lap's recording,
// LapRecords.GhostLap, the same data the ghost car and the medals use) and says where time went in the biggest corners:
// brake point, apex speed, exit speed. Pure maths on the finished lap's pose samples: NOTHING runs during the lap.
//  * corners: runs of tight racing-line curvature (RacingLine.curv), found once per line
//  * a lap's samples (time, x, z; 10 per second) are mapped onto the track points (Track.Nearest with a hint), speed from
//    the samples' own movement, then resampled to speed and time at every track point
//  * per corner: brake point = where speed first falls 3 km/h under the straight's top speed before the apex, apex =
//    slowest point, exit = speed 30 m after the corner; time lost = lap time through the corner's window vs the reference
// Runs once at the line (about a millisecond; buffers reused, a few strings made once per lap). No Unity types here, so
// Tools/PhysicsCheck can run it on every circuit.
using System;

namespace FormulaSim
{
    public static class CornerCoach
    {
        public const int MaxRows = 3;
        public struct Corner { public int entry, apex, exit; }

        // result of the last Analyse (read by the HUD card)
        public static double lapDelta;                      // s, this lap minus the reference (negative = faster)
        public static int rowN;
        public static readonly string[] rowName = new string[MaxRows], rowLoss = new string[MaxRows], rowWhy = new string[MaxRows];
        public static readonly bool[] rowGain = new bool[MaxRows];
        public static string title;

        static Corner[] corners = new Corner[0]; static int cornerN;
        static RacingLine cornersFor; static Track cornersTrack;
        static double[] vP, tP, vR, tR;                     // km/h and s at every track point: this lap, the reference
        static double[] bufD, bufV, bufT; static int bufCap;
        static double[] lossC = new double[64]; static int[] orderC = new int[64];

        // ------------------------------------------------------------ corners
        public static Corner[] Corners => corners;
        public static int CornerCount => cornerN;

        public static void Detect(Track t, RacingLine line)
        {
            if (ReferenceEquals(line, cornersFor) && ReferenceEquals(t, cornersTrack)) return;
            cornersFor = line; cornersTrack = t; cornerN = 0;
            int N = t.N; double ds = t.ds;
            const double kEnter = 1.0 / 230, kPeak = 1.0 / 170;     // radius under 230 m, tightest under 170 m
            int gap = Math.Max(1, (int)Math.Round(45 / ds)), minLen = Math.Max(2, (int)Math.Round(18 / ds));
            var list = new System.Collections.Generic.List<Corner>();
            int i = 0;
            while (i < N)
            {
                if (Math.Abs(line.curv[i]) < kEnter) { i++; continue; }
                int s = i, e = i, last = i; double peak = 0; int pk = i; int sign = Math.Sign(line.curv[i]);
                while (e < N)
                {
                    double k = line.curv[e];
                    if (Math.Abs(k) >= kEnter && Math.Sign(k) == sign) { last = e; if (Math.Abs(k) > peak) { peak = Math.Abs(k); pk = e; } }
                    else if (e - last > gap || (Math.Abs(k) >= kEnter && Math.Sign(k) != sign)) break;
                    e++;
                }
                if (last - s >= minLen && peak >= kPeak) list.Add(new Corner { entry = s, apex = pk, exit = last });
                i = Math.Max(e, last + 1);
            }
            corners = list.ToArray(); cornerN = corners.Length;
            if (lossC.Length < cornerN) { lossC = new double[cornerN]; orderC = new int[cornerN]; }
        }

        // ------------------------------------------------------------ lap -> speed and time at every track point
        // t (s into the lap), px / pz (world x / z = track x / y) of n samples. False when the lap does not cover the track.
        static bool Resample(Track tr, double[] outV, double[] outT, float[] t, float[] px, float[] pz, int n)
        {
            if (n < 8) return false;
            int N = tr.N; double ds = tr.ds;
            if (bufCap < n) { bufCap = n + 64; bufD = new double[bufCap]; bufV = new double[bufCap]; bufT = new double[bufCap]; }
            int hint = -1, m = 0; double d0 = 0, prevIdx = 0, cum = 0; bool first = true;
            for (int k = 0; k < n; k++)
            {
                var nr = tr.Nearest(px[k], pz[k], hint); hint = nr.idx;
                double idx = nr.idx;
                if (first) { if (idx > N / 2) idx -= N; d0 = idx; prevIdx = idx; first = false; }
                double dlt = idx - prevIdx; if (dlt > N / 2) dlt -= N; else if (dlt < -N / 2) dlt += N;
                prevIdx = idx; double D = d0 + (cum += dlt);
                if (m > 0 && D <= bufD[m - 1]) continue;                   // standing or going back: keep the first
                int a = Math.Max(0, k - 1), b = Math.Min(n - 1, k + 1);
                double dt = t[b] - t[a]; if (dt < 1e-3) continue;
                double dx = px[b] - px[a], dz = pz[b] - pz[a];
                bufD[m] = D; bufV[m] = Math.Sqrt(dx * dx + dz * dz) / dt * 3.6; bufT[m] = t[k]; m++;
            }
            if (m < 8 || bufD[m - 1] - bufD[0] < N * 0.9) return false;
            double lo = bufD[0], hi = bufD[m - 1]; int c = 0;
            for (int j = 0; j < N; j++)
            {
                double T = j; if (T < lo) T += N;
                if (T > hi) { outV[j] = double.NaN; outT[j] = double.NaN; continue; }
                c = 0; int L = 0, H = m - 1;                                  // last sample at or before T
                while (L < H) { int mid = (L + H + 1) >> 1; if (bufD[mid] <= T) L = mid; else H = mid - 1; }
                c = Math.Min(L, m - 2);
                double u = Math.Max(0, Math.Min(1, (T - bufD[c]) / Math.Max(1e-6, bufD[c + 1] - bufD[c])));
                outV[j] = bufV[c] + (bufV[c + 1] - bufV[c]) * u; outT[j] = bufT[c] + (bufT[c + 1] - bufT[c]) * u;
            }
            // light smoothing of the speed (the samples are 10 Hz, the track points metres apart)
            for (int pass = 0; pass < 2; pass++)
            {
                double prev = outV[0];
                for (int j = 1; j < N - 1; j++)
                {
                    double cur = outV[j]; if (double.IsNaN(prev) || double.IsNaN(cur) || double.IsNaN(outV[j + 1])) { prev = cur; continue; }
                    outV[j] = 0.25 * prev + 0.5 * cur + 0.25 * outV[j + 1]; prev = cur;
                }
            }
            return true;
        }

        // ------------------------------------------------------------ the analysis
        // lap: the finished lap; reference: the lap to beat. Returns false when either does not cover the track (nothing to say).
        public static bool Analyse(Track tr, RacingLine line, float[] t, float[] px, float[] pz, int n, double lapTime,
                                   float[] rt, float[] rx, float[] rz, int rn, double refTime)
        {
            rowN = 0; title = null;
            if (tr == null || line == null || line.N != tr.N) return false;
            Detect(tr, line);
            int N = tr.N; double ds = tr.ds;
            if (vP == null || vP.Length != N) { vP = new double[N]; tP = new double[N]; vR = new double[N]; tR = new double[N]; }
            if (!Resample(tr, vP, tP, t, px, pz, n) || !Resample(tr, vR, tR, rt, rx, rz, rn)) return false;
            lapDelta = lapTime - refTime;

            int bw = (int)Math.Ceiling(300 / ds), pad = (int)Math.Round(100 / ds), ex = (int)Math.Round(30 / ds);
            int m = Math.Min(cornerN, lossC.Length), cnt = 0;
            for (int ci = 0; ci < m; ci++)
            {
                lossC[ci] = double.NaN;
                var c = corners[ci];
                int w0 = c.entry - pad, w1 = Math.Min(N - 1, c.exit + pad);
                if (w0 < 0 || c.apex - bw < 0) continue;                      // across the line: left out
                if (DipOf(vR, c) < 15) continue;                              // flat out for the reference: nothing to coach
                double dt = (tP[w1] - tP[w0]) - (tR[w1] - tR[w0]);
                if (double.IsNaN(dt)) continue;
                lossC[ci] = dt; orderC[cnt++] = ci;
            }
            bool faster = lapDelta < -0.02;
            // the biggest losses (or, on a faster lap, the biggest gains), insertion sort by size
            for (int a = 1; a < cnt; a++)
            {
                int v = orderC[a]; int b = a - 1;
                while (b >= 0 && (faster ? lossC[orderC[b]] > lossC[v] : lossC[orderC[b]] < lossC[v])) { orderC[b + 1] = orderC[b]; b--; }
                orderC[b + 1] = v;
            }
            for (int a = 0; a < cnt && rowN < MaxRows; a++)
            {
                int ci = orderC[a]; double d = lossC[ci];
                if (faster ? d > -0.04 : d < 0.04) break;
                var c = corners[ci];
                int bP = BrakePoint(vP, c.apex, bw), bR = BrakePoint(vR, c.apex, bw);
                double brake = (bP - bR) * ds;                                // + = later than the reference
                double apex = Min(vP, c.entry, c.exit) - Min(vR, c.entry, c.exit);
                double exit = vP[Math.Min(N - 1, c.exit + ex)] - vR[Math.Min(N - 1, c.exit + ex)];
                rowName[rowN] = "T" + (ci + 1);
                rowLoss[rowN] = (d > 0 ? "+" : "−") + Math.Abs(d).ToString("0.00") + " s";
                rowGain[rowN] = d < 0;
                rowWhy[rowN] = Why(brake, apex, exit, d < 0);
                rowN++;
            }
            title = lapDelta < 0 ? "CORNER COACH  ·  " + Math.Abs(lapDelta).ToString("0.000") + " s faster" : "CORNER COACH  ·  +" + lapDelta.ToString("0.000") + " s";
            if (rowN == 0) { title = null; return true; }                     // nothing worth saying
            return true;
        }

        static double DipOf(double[] v, Corner c)
        {
            int N = v.Length, a = Math.Max(0, c.apex - (int)Math.Ceiling(300 / (cornersTrack.ds))), b = Math.Min(N - 1, c.exit);
            double hi = 0, lo = 1e9;
            for (int j = a; j <= b; j++) { double x = v[j]; if (double.IsNaN(x)) return 0; if (x > hi) hi = x; if (x < lo) lo = x; }
            return hi - lo;
        }

        // first point before the apex where the speed has fallen 3 km/h under the top speed of the run-up
        static int BrakePoint(double[] v, int apex, int bw)
        {
            int a = Math.Max(0, apex - bw); double hi = 0;
            for (int j = a; j <= apex; j++) if (v[j] > hi) hi = v[j];
            for (int j = apex; j > a; j--) if (v[j] >= hi - 3) return j;
            return a;
        }

        static double Min(double[] v, int a, int b) { double lo = 1e9; for (int j = a; j <= b; j++) if (v[j] < lo) lo = v[j]; return lo; }

        // the two most telling differences, in words (strings made once per lap)
        public static string Why(double brake, double apex, double exit, bool gain)
        {
            string s1 = null, s2 = null; double w1 = 0, w2 = 0;
            void Put(string s, double w) { if (w > w1) { s2 = s1; w2 = w1; s1 = s; w1 = w; } else if (w > w2) { s2 = s; w2 = w; } }
            int B = (int)Math.Round(Math.Abs(brake)), A = (int)Math.Round(Math.Abs(apex)), E = (int)Math.Round(Math.Abs(exit));
            if (gain)
            {
                if (brake >= 8) Put("braked " + B + " m later", brake / 10);
                if (apex >= 3) Put("apex " + A + " km/h faster", apex / 3);
                if (exit >= 3) Put("exit " + E + " km/h faster", exit / 3);
            }
            else
            {
                if (brake <= -8) Put("braked " + B + " m too early", -brake / 10);
                if (brake >= 8 && apex <= -2) Put("braked " + B + " m too late", brake / 10 + 0.5);
                if (apex <= -3) Put("apex " + A + " km/h slow", -apex / 3);
                if (exit <= -3) Put("exit " + E + " km/h slow", -exit / 3);
            }
            if (s1 == null) return gain ? "smoother through the corner" : "slower through the corner";
            return s2 == null ? s1 : s1 + "  ·  " + s2;
        }
    }
}
