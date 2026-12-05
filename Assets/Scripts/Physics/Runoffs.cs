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

        // Texas (COTA): wide paved run-offs at almost every corner, painted in the flag's colours (blue / white / red
        // bands, big stars at T3-T4 and T16-T18), dark tarmac at the two hairpins (T1, T11); grass along the straights;
        // no gravel traps. The red band along both track edges is the 2 m strip's paint (WorldBuilder).
        static readonly RunoffZone[] Austin =
        {
            new RunoffZone( 590,  700, R, Tar, RunoffPaint.Dark),    // T1 hairpin, outside
            new RunoffZone( 814, 1068, L, Tar, RunoffPaint.Stripes), // T2, outside (stripes and a star)
            new RunoffZone(1154, 1496, R, Tar, RunoffPaint.Stars),   // T3-T4, outside: the big painted panel with stars
            new RunoffZone(1258, 1638, L, Tar, RunoffPaint.Stripes), // T5-T7, outside
            new RunoffZone(1684, 1840, R, Tar, RunoffPaint.Plain),   // T8
            new RunoffZone(1842, 1936, L, Tar, RunoffPaint.Plain),   // T9
            new RunoffZone(1962, 2402, R, Tar, RunoffPaint.Plain),   // T10 and the run to T11
            new RunoffZone(2500, 2620, R, Tar, RunoffPaint.Dark),    // T11 hairpin, outside
            new RunoffZone(3740, 3900, R, Tar, RunoffPaint.Stars),   // T12, straight on at the end of the back straight
            new RunoffZone(3964, 4140, L, Tar, RunoffPaint.Plain),   // T13-T14
            new RunoffZone(4460, 5000, L, Tar, RunoffPaint.Stars),   // T16-T18, the long right-hander round the tower
            new RunoffZone(5015, 5190, R, Tar, RunoffPaint.Stripes), // T19
            new RunoffZone(5300, 5420, R, Tar, RunoffPaint.Plain),   // T20
        };

        // Austria (Red Bull Ring): paved run-offs painted in red and white blocks at T1, T2, T3, T9 and T10; big
        // gravel traps outside T4, T5-T6, T7 and T8 (a narrow paved strip behind the kerb, then gravel to the wall).
        static readonly RunoffZone[] Spielberg =
        {
            new RunoffZone( 400,  530, L, Tar, RunoffPaint.RedWhite), // T1, outside
            new RunoffZone( 836, 1048, L, Tar, RunoffPaint.Plain),    // up the hill to T2, left
            new RunoffZone( 956, 1114, R, Tar, RunoffPaint.RedWhite), // T2 kink, outside
            new RunoffZone(1180, 1346, R, Tar, RunoffPaint.Plain),    // the run up to T3, right
            new RunoffZone(1348, 1450, L, Tar, RunoffPaint.RedWhite), // T3 hairpin, outside
            new RunoffZone(2190, 2330, L, SurfaceType.Gravel, RunoffPaint.Plain), // T4
            new RunoffZone(2660, 2920, R, SurfaceType.Gravel, RunoffPaint.Plain), // T5-T6
            new RunoffZone(3100, 3230, R, SurfaceType.Gravel, RunoffPaint.Plain), // T7
            new RunoffZone(3180, 3418, L, SurfaceType.Gravel, RunoffPaint.Plain), // T8
            new RunoffZone(3758, 3908, L, Tar, RunoffPaint.RedWhite), // T9, outside
            new RunoffZone(3872, 3934, R, Tar, RunoffPaint.Plain),    // T9-T10, inside
            new RunoffZone(3978, 4086, L, Tar, RunoffPaint.RedWhite), // T10, outside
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
