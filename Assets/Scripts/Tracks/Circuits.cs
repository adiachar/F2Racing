// Circuits.cs — the circuits of the game as data: one definition per circuit (road, pit side, corners, DRS) and the list Circuits.All. A new circuit goes at the END of All (Tools/Guards/circuit_order.sh). Moved out of Circuit.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System;

namespace FormulaSim
{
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
}
