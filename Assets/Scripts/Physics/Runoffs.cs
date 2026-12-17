// Runoffs.cs — the real run-offs of a circuit, where they are mapped. Pure C# (no UnityEngine).
//
// The generic layout (CircuitDef.Layout) gives every Parkland circuit grass beside the track and a gravel trap on
// the outside of each slower corner. A circuit with a table here gets its real run-offs instead: plain grass
// everywhere, then each zone's surface on its side of the lap. The tyres read it through Track.SurfaceAt (runL /
// runR, beyond the 2 m strip behind the kerb, which stays as it is) and the world draws it: the gravel ribbons
// (WorldBuilder) follow runL / runR, and Trackside paints each zone (its Paint: plain tarmac, stripes, stars...).
// Circuits without a table are not touched (their layout is byte for byte the generic one).
//
// Sources: satellite imagery for what is where and how it is painted, and Sentinel-2 L2A (10 m) NDVI sampled 4-8 m
// beyond the track edge along the game's own centreline for where the ground beside the track is paved (bare) rather
// than grass (Tools/RealWorld/runoff_ndvi.py prints those runs for a circuit; pit lane and service roads show too). Zones are in metres along the lap from the start line, as the game builds
// the circuit (Track.ds steps), side +1 = left, -1 = right in the direction of travel.
namespace FormulaSim
{
    public enum RunoffPaint : byte
    {
        Plain,    // light grey tarmac, a white line along the strip behind the kerb
        Dark,     // dark tarmac (a newer surface), painted sponsor names where it is wide
        Stripes,  // bands along the lap: blue, white, red, white (COTA's flag colours)
        Stars,    // the stripes with big painted stars over them
        RedWhite, // red and white blocks across the run-off, ~4 m each (Austria's colours)
    }

    public struct RunoffZone
    {
        public double s0, s1;        // m along the lap (s1 > s0; may run past the lap's end)
        public int side;             // +1 left, -1 right
        public SurfaceType surface;  // what the tyres feel (Track.SurfaceAt) beyond the strip behind the kerb
        public RunoffPaint paint;    // how it looks (Trackside)
        public RunoffZone(double s0, double s1, int side, SurfaceType surface, RunoffPaint paint)
        { this.s0 = s0; this.s1 = s1; this.side = side; this.surface = surface; this.paint = paint; }
    }

    public static class Runoffs
    {
        const SurfaceType Tar = SurfaceType.RunoffAsphalt;
        const int L = 1, R = -1;

        // The game's own layouts (Dec 17; Tools/TrackLayouts) keep each site's run-off style on the new road, one zone on
        // the outside of every corner below 235 km/h on the AI line, from 50 m before its apex to 100 m after it.
        // Texas hill country (Bluestem Ridge): wide paved run-offs painted in blue / white / red bands and big stars,
        // dark tarmac at the four hairpins; grass along the straights; no gravel traps.
        static readonly RunoffZone[] Austin =
        {
            new RunoffZone(  444,   594, L, Tar, RunoffPaint.Stripes),  // T1 (120 km/h), outside
            new RunoffZone(  564,   714, R, Tar, RunoffPaint.Stars),    // T2 (120 km/h), outside
            new RunoffZone(  706,   856, L, Tar, RunoffPaint.Dark),     // T3 (70 km/h), outside
            new RunoffZone( 1064,  1214, R, Tar, RunoffPaint.Dark),     // T4 (80 km/h), outside
            new RunoffZone( 1362,  1512, L, Tar, RunoffPaint.Plain),    // T5 (130 km/h), outside
            new RunoffZone( 1808,  1958, R, Tar, RunoffPaint.Stripes),  // T6 (130 km/h), outside
            new RunoffZone( 1966,  2178, R, Tar, RunoffPaint.Stars),    // T7-T8 (200-230 km/h), outside
            new RunoffZone( 2568,  2718, L, Tar, RunoffPaint.Stripes),  // T9 (170 km/h), outside
            new RunoffZone( 2702,  2852, R, Tar, RunoffPaint.Stars),    // T10 (170 km/h), outside
            new RunoffZone( 2788,  2938, L, Tar, RunoffPaint.Dark),     // T11 (60 km/h), outside
            new RunoffZone( 2932,  3082, R, Tar, RunoffPaint.Plain),    // T12 (160 km/h), outside
            new RunoffZone( 3692,  3842, L, Tar, RunoffPaint.Stripes),  // T13 (140 km/h), outside
            new RunoffZone( 3934,  4084, L, Tar, RunoffPaint.Stars),    // T14 (220 km/h), outside
            new RunoffZone( 4112,  4262, R, Tar, RunoffPaint.Plain),    // T15 (130 km/h), outside
            new RunoffZone( 4280,  4430, L, Tar, RunoffPaint.Stripes),  // T16 (110 km/h), outside
            new RunoffZone( 4478,  4628, R, Tar, RunoffPaint.Stars),    // T17 (220 km/h), outside
            new RunoffZone( 4736,  4886, L, Tar, RunoffPaint.Plain),    // T18 (140 km/h), outside
            new RunoffZone( 4876,  5026, R, Tar, RunoffPaint.Stripes),  // T19 (160 km/h), outside
            new RunoffZone( 5198,  5348, L, Tar, RunoffPaint.Dark),     // T20 (50 km/h), outside
        };

        // Alpine valley (Edelgrat Ring): paved run-offs painted in red and white blocks at the slow corners, gravel
        // traps outside the fast ones (a narrow paved strip behind the kerb, then gravel to the wall).
        static readonly RunoffZone[] Spielberg =
        {
            new RunoffZone(  632,   782, R, SurfaceType.Gravel, RunoffPaint.Plain), // T2 (180 km/h), outside
            new RunoffZone(  720,   870, L, Tar, RunoffPaint.RedWhite), // T3 (110 km/h), outside
            new RunoffZone( 1330,  1480, L, Tar, RunoffPaint.RedWhite), // T5 (110 km/h), outside
            new RunoffZone( 1744,  1894, R, SurfaceType.Gravel, RunoffPaint.Plain), // T6 (180 km/h), outside
            new RunoffZone( 1848,  1998, L, SurfaceType.Gravel, RunoffPaint.Plain), // T7 (210 km/h), outside
            new RunoffZone( 2348,  2498, R, Tar, RunoffPaint.RedWhite), // T8 (110 km/h), outside
            new RunoffZone( 2962,  3112, L, Tar, RunoffPaint.RedWhite), // T9 (70 km/h), outside
            new RunoffZone( 3360,  3510, L, SurfaceType.Gravel, RunoffPaint.Plain), // T10 (210 km/h), outside
            new RunoffZone( 3904,  4054, L, Tar, RunoffPaint.RedWhite), // T11 (120 km/h), outside
        };

        // the table of a circuit (null: the generic layout)
        public static RunoffZone[] Of(string id) => id == "austin" ? Austin : id == "spielberg" ? Spielberg : null;

        // CircuitDef.Layout, at its end (Parkland circuits with a table only): grass, then the zones
        internal static void Apply(Track t, RunoffZone[] z)
        {
            int N = t.N;
            for (int i = 0; i < N; i++) t.runL[i] = t.runR[i] = SurfaceType.Grass;
            foreach (var zn in z)
            {
                var arr = zn.side > 0 ? t.runL : t.runR;
                int i0 = (int)System.Math.Round(zn.s0 / t.ds), i1 = (int)System.Math.Round(zn.s1 / t.ds);
                for (int i = i0; i <= i1; i++) arr[(i % N + N) % N] = zn.surface;
            }
        }
    }
}
