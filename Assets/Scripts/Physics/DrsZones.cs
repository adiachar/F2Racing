// DrsZones.cs - each circuit's fixed DRS zones (Adi, Dec 18: "we will have the DRS zone, etc. perfectly defined").
// Pure C# (no UnityEngine). Per circuit: {detection point, zone start, zone end} in m along the lap from the timing
// line (the end may run past the lap's end). From the approved plan (Tools/TrackLayouts/trim.py, the 2 longest
// straights of each lap; Marina one, its start straight), each zone ending where the racing line brakes
// (Tools/PhysicsCheck "drszones"), its detection point 250 m before it.
// OvertakeRule takes the detection points from here for the DRS cars, and in a race their wing opens only inside a zone.
namespace FormulaSim
{
    public static class DrsZones
    {
        static readonly double[,] Marina = { { 2668, 2918, 3374 } };
        static readonly double[,] Greenwood = { { 1620, 1870, 2762 }, { 6048, 6298, 6902 } };
        static readonly double[,] Parkside = { { 1676, 1926, 2464 }, { 3327, 3577, 4299 } };
        static readonly double[,] Airfield = { { 3959, 4209, 4538 }, { 4600, 4850, 5522 } };
        static readonly double[,] ThunderHills = { { 475, 725, 1340 }, { 4434, 4684, 5172 } };
        static readonly double[,] RedHill = { { 2281, 2531, 3012 }, { 4480, 4730, 5288 } };
        static readonly double[,] RedSun = { { 2912, 3162, 3763 }, { 3770, 3917, 4521 } };
        static readonly double[,] GoldValley = { { 215, 465, 766 }, { 3920, 4170, 4496 } };
        static readonly double[,] AlpineRing = { { 3267, 3517, 3818 }, { 3830, 4062, 4528 } };
        static readonly double[,] SandDunes = { { 1232, 1482, 1860 }, { 2693, 2943, 3316 } };

        // Start / finish straights (Adi, Dec 20: "the starting line comes in the middle of the straight line. That can't be
        // the detection point"): a zone that runs over the timing line starts where the straight starts (the racing line's
        // flat-out run, PhysicsCheck drszones, + 30 m) with its detection point 250 m before, at the corner before it
        // (Red Sun / Alpine Ring: just after their first zone ends, so it never changes mid-zone). Its detection on lap 1
        // counts (OvertakeRule.Update lapOne): the straight that opens lap 2 has DRS.
        // the zones of a circuit (null: none defined, the old rule: every long flat-out run)
        public static double[,] Of(string id)
        {
            switch (id)
            {
                case "monaco": return Marina;
                case "spa": return Greenwood;
                case "monza": return Parkside;
                case "silverstone": return Airfield;
                case "suzuka": return ThunderHills;
                case "austin": return RedHill;
                case "catalunya": return RedSun;
                case "budapest": return GoldValley;
                case "spielberg": return AlpineRing;
                case "zandvoort": return SandDunes;
                default: return null;
            }
        }
    }
}
