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
        static readonly double[,] Marina = { { 2698, 2948, 3374 } };
        static readonly double[,] Greenwood = { { 1620, 1870, 2762 }, { 6216, 6466, 6902 } };
        static readonly double[,] Parkside = { { 1676, 1926, 2464 }, { 3327, 3577, 4299 } };
        static readonly double[,] Airfield = { { 3959, 4209, 4538 }, { 4905, 5155, 5522 } };
        static readonly double[,] ThunderHills = { { 475, 725, 1340 }, { 4531, 4781, 5172 } };
        static readonly double[,] RedHill = { { 2281, 2531, 3012 }, { 4566, 4816, 5288 } };
        static readonly double[,] RedSun = { { 2912, 3162, 3763 }, { 3762, 4012, 4521 } };
        static readonly double[,] GoldValley = { { 215, 465, 766 }, { 3997, 4247, 4496 } };
        static readonly double[,] AlpineRing = { { 3267, 3517, 3818 }, { 3918, 4168, 4528 } };
        static readonly double[,] SandDunes = { { 1232, 1482, 1860 }, { 2693, 2943, 3316 } };

        // the zones of a circuit (null: none defined, the old rule: every long flat-out run)
        public static double[,] Of(string id)
        {
            switch (id)
            {
                case "marina": return Marina;
                case "greenwood": return Greenwood;
                case "parkside": return Parkside;
                case "airfield": return Airfield;
                case "thunderhills": return ThunderHills;
                case "redhill": return RedHill;
                case "redsun": return RedSun;
                case "goldvalley": return GoldValley;
                case "alpinering": return AlpineRing;
                case "sanddunes": return SandDunes;
                default: return null;
            }
        }
    }
}
