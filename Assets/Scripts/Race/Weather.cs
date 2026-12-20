// Weather.cs — Dry / Damp / Wet, all on the game side (the physics in Assets/Scripts/Physics is not touched):
//  * the setting itself (saved as "weather"), and the global shader value _Wet (0 dry, 0.5 damp, 1 wet) that the
//    road (Road.cginc) and the car paint (CarPaint.shader) read, so the wet look costs no extra draw call;
//  * grip: after WheelContact.Update has set each wheel's grip from its surface, Apply scales car.wMu for the
//    weather and the tyre fitted. In the damp the racing line has dried, so wheels on it grip more; in the wet the
//    rubber laid on the racing line turns slick, so wheels on it grip WetLine (6 %) less than a car width off it
//    (Adi, Dec 7, from a sim racer's video: the rough track off the line bites better in the rain);
//  * aquaplaning in the wet (Aqua): above a speed that depends on the tread, the tyres ride on the water;
//  * the tyre sets: the three slick compounds of CompoundTable plus Intermediate and Wet. Since Dec 14 CompoundTable
//    has both (their own colder temperature window: 70 and 60 C against the Soft's 95; before, they ran on the Soft's
//    and lost up to a quarter of their grip to cold in the rain). Their grip against a slick comes from the table
//    below (the tyre's weather factor relative to a dry slick).
//
// Grip factors (share of a dry slick's grip on dry asphalt):
//   tyre          Dry    Damp (off line / dry line)   Wet
//   slick         1.00   0.78 / 0.86                  0.62
//   intermediate  0.88   0.84 / 0.88                  0.72
//   full wet      0.78   0.78 / 0.79                  0.77
// Paint and kerbs lose more when wet (x0.82 damp, x0.80 wet: a slick on a wet kerb is at ~0.50), grass and
// astroturf more still, gravel a little.
// Basis: slicks at about 0.80 of dry grip when damp and 0.60-0.65 when wet (the brief); the tyre maker's rule of thumb
// that the slick -> intermediate crossover comes when the lap time is 110-112 % of the dry lap, and the same again
// from intermediates to full wets (lap time goes roughly with grip^-0.5..-1 for a downforce car, so ~0.8 of the grip
// at the first crossover). The crossovers in this table: dry = slicks, damp = inters (best on the dry line too, by a
// little; off it slicks are far behind), wet = full wets > inters > slicks.
// Ideal lap (RacingLine at mu x factor), Parkside: dry slick 85.2 s, inter 89.0 (+3.8), full wet 93.3 (+8.1); damp on the
// line: inter 89.0, slick 89.8, wet ~93; wet: wet 93.8, inter 96.5, slick 102.8 (+9).
// A wet-weather tyre on a dry track also overheats and wears fast (DryRunning: the player's car only, the rivals never
// fit one there): at x3 wear an inter runs ~105 C (the Soft's window is 95 +- 28) and is at the cliff in ~4 laps, a full
// wet runs 110+ C and is there in ~2-3 (a Soft: ~8).
// (2026-11-25: damp was slicks 0.78 / 0.88, inters 0.84 / 0.86, so slicks were the best set on the dry line.)
using FormulaSim;
using UnityEngine;

public static class Weather
{
    public static readonly string[] Names = { "Dry", "Damp", "Wet" };
    // the setting (saved as "weather"): one of the three, or Random (WeatherLive.cs: a realistic start, and in a race of
    // more than 3 laps sometimes rain arriving or a wet track drying during the race)
    public const int Random = 3;
    public static readonly string[] ChoiceNames = { "Dry", "Damp", "Wet", "Random" };
    public static int Choice;
    public static string ChoiceName => ChoiceNames[Mathf.Clamp(Choice, 0, ChoiceNames.Length - 1)];
    // the weather now. Index: 0 dry, 1 damp, 2 wet (the tyres' and the AI's view: the kind of tyre that is best now).
    // Level: the water on the track, 0 dry .. 1 damp .. 2 wet, in between while it changes (grip and the look follow it).
    // Rain: what is falling, 0..1 (the drops; it leads the track's water when rain comes and stops before it dries).
    // Setting Index (menus, films, shots) sets a steady weather: Level = Index, rain only in the wet.
    static int index; static float level;
    public static int Index { get => index; set { index = Mathf.Clamp(value, 0, 2); level = index; Rain = index == 2 ? 1f : 0f; } }
    public static float Level => level;
    public static float Rain;
    public static float Wetness => level * 0.5f;
    // WeatherLive: the changing weather (the index only moves once the other kind of tyre is clearly faster)
    public static void SetLive(float lvl, int idx, float rain) { level = Mathf.Clamp(lvl, 0f, 2f); index = Mathf.Clamp(idx, 0, 2); Rain = Mathf.Clamp01(rain); }

    // ---- tyre sets: 0..2 = CompoundTable's slicks, 3 = Intermediate, 4 = Wet
    public const int Inter = 3, Full = 4, Sets = 5;
    public static string TyreName(int set) => set < CompoundTable.Defs.Length && set < 3 ? CompoundTable.Defs[set].name : set == Inter ? "Intermediate" : "Wet";
    public static string[] TyreNames() { var n = new string[Sets]; for (int i = 0; i < Sets; i++) n[i] = TyreName(i); return n; }
    // The physics compound the set runs on: its own once CompoundTable has Intermediate and Wet (indices 3, 4),
    // until then the Soft (the coolest-running slick).
    public static Compound PhysicsCompound(int set) => set < CompoundTable.Defs.Length ? (Compound)set : Compound.Soft;
    static int Kind(int set) => set == Inter ? 1 : set == Full ? 2 : 0; // 0 slick, 1 inter, 2 wet
    public static Color Stripe(int set) => set == Inter ? new Color(0.15f, 0.70f, 0.20f) : set == Full ? new Color(0.10f, 0.35f, 0.90f)
        : CarModel.StripeFor(PhysicsCompound(set));

    //                                          dry   damp off  damp line  wet
    static readonly double[,] Asphalt = { { 1.00, 0.78, 0.86, 0.62 },   // slick
                                          { 0.88, 0.84, 0.88, 0.72 },   // intermediate
                                          { 0.78, 0.78, 0.79, 0.77 } }; // full wet

    // the wet: the share of grip the rubbered racing line loses against the track a car width off it (est.: no
    // published figure; drivers leave the line in the rain for the rougher, cleaner surface beside it)
    public const double WetLine = 0.06;

    // Aquaplaning, the wet only (Adi, Dec 10): above a speed the tread cannot clear the water any more and the tyre starts
    // to ride on it. A slick has no tread (from 130 km/h), an intermediate clears about 30 l/s (from 200), a full wet
    // about 85 l/s (from 290: the rivals, who fit it in the wet, only meet it at the end of the longest straights). The
    // loss grows to AquaMax over the next AquaSpan of speed. The front tyres meet the water first and clear a path for
    // the rears (AquaRear of the loss), so an aquaplaning car goes straight on. (est.: the onset speeds and the size;
    // the tyre maker publishes the water the wet tyres clear at 300 km/h.) One multiply per wheel when it is wet, nothing else.
    static readonly double[] AquaFrom = { 130 / 3.6, 200 / 3.6, 290 / 3.6 }; // m/s: slick, intermediate, full wet
    public const double AquaSpan = 120 / 3.6, AquaMax = 0.35, AquaRear = 0.6;
    public static double Aqua(int set, double speed)
    {
        if (level <= 1f) return 0;
        double d = speed - AquaFrom[Kind(set)];
        double a = d <= 0 ? 0 : d >= AquaSpan ? AquaMax : AquaMax * d / AquaSpan;
        return level >= 2f ? a : a * (level - 1f);   // standing water only as the track gets wet
    }

    // grip factor of a set on track asphalt, onLine 0..1: how much of the tyre is on the racing line (the damp: the
    // dried line grips more; the wet: the rubbered line grips less; dry: no effect). The AI drives the line: 1.
    public static double TrackFactor(int set, double onLine = 0) => FactorAt(set, onLine, level);
    // the same at another water level (WeatherLive: which kind of tyre is best at a level)
    public static double FactorAt(int set, double onLine, float level)
    {
        int k = Kind(set);
        if (level <= 0f) return Asphalt[k, 0];
        double damp = Asphalt[k, 1] + (Asphalt[k, 2] - Asphalt[k, 1]) * onLine;
        if (level >= 2f) return Asphalt[k, 3] * (1 - WetLine * onLine);
        if (level == 1f) return damp;
        // a changing track (WeatherLive): between the columns by the water on it
        if (level < 1f) return Asphalt[k, 0] + (damp - Asphalt[k, 0]) * level;
        return damp + (Asphalt[k, 3] * (1 - WetLine * onLine) - damp) * (level - 1f);
    }

    // A wet-weather tyre on a track without the water to cool it (game side: the player's car, after TyreRules.Apply and
    // Fit; the rivals never fit one there). It runs on the Soft's model, so: more of the sliding energy goes into it
    // (TyreRules.HeatShare: Soft 0.39) and it wears faster (life x). Dry: inter and full wet; damp: the full wet, milder.
    public static double DryLife(int set) { int k = Kind(set); return k == 0 ? 1 : Index == 0 ? (k == 1 ? 0.5 : 0.35) : Index == 1 && k == 2 ? 0.6 : 1; }
    static double DryHeat(int set) { int k = Kind(set); return k == 0 ? 0 : Index == 0 ? (k == 1 ? 0.55 : 0.65) : Index == 1 && k == 2 ? 0.5 : 0; }
    public static void DryRunning(CarConfig c, int set)
    {
        c.tyreLife *= DryLife(set);
        double h = DryHeat(set); if (h > 0) c.tyreHeatShare = h;
    }

    // extra loss on other surfaces when wet (multiplies TrackFactor)
    static double SurfaceExtra(SurfaceType t)
    {
        if (level <= 0f) return 1;
        double d, w;
        switch (t)
        {
            case SurfaceType.Paint: case SurfaceType.Kerb: case SurfaceType.SausageKerb: d = 0.82; w = 0.80; break;
            case SurfaceType.Grass: case SurfaceType.Astroturf: d = 0.80; w = 0.70; break;
            case SurfaceType.Gravel: d = w = 0.95; break;
            default: return 1; // asphalt, concrete, run-off asphalt
        }
        return level < 1f ? 1 + (d - 1) * level : d + (w - d) * System.Math.Min(1f, level - 1f);
    }

    // the best set for the weather on the racing line (the rivals' choice)
    public static int BestSet()
    {
        int best = 0; double g = 0;
        for (int s = 0; s < Sets; s++) { double f = TrackFactor(s, 1); if (f > g + 1e-6) { g = f; best = s; } }
        return best;
    }

    // Call right after WheelContact.Update(track, line, car, idx, lat, ...) with the same arguments.
    public static void Apply(Track t, RacingLine line, FormulaCar car, int idx, double lat, int set)
    {
        if (level <= 0f && Kind(set) == 0) return;              // dry slicks: exactly as before
        if (idx < 0 || t.kerbL == null) return;                 // WheelContact did nothing: do not scale twice
        var c = car.cfg; var p = t.pts[idx];
        double bw = c.wheelbase * c.frontWeight, aw = c.wheelbase - bw;
        double ch = System.Math.Cos(car.heading), sh = System.Math.Sin(car.heading);
        double aq = Aqua(set, System.Math.Abs(car.vx));
        for (int w = 0; w < 4; w++)
        {
            double dry = 0; // how much of the tyre is on the racing line (TrackFactor)
            if (level > 0f && line != null)
            {
                // the same wheel position as WheelContact: lateral offset and track point under the tyre
                double along = w < 2 ? aw : -bw, side = (w % 2 == 0 ? 1 : -1) * c.track / 2;
                double dx = ch * along - sh * side, dy = sh * along + ch * side;
                double wl = lat + dx * p.nx + dy * p.ny;
                int wi = ((idx + (int)System.Math.Round((dx * p.tx + dy * p.ty) / t.ds)) % t.N + t.N) % t.N;
                double off = System.Math.Abs(wl - line.off[wi]);
                dry = System.Math.Max(0, System.Math.Min(1, (2.2 - off) / 1.2)); // on it within ~1 m of the line, off it by 2.2 m
            }
            car.wMu[w] *= TrackFactor(set, dry) * SurfaceExtra(car.wType[w]) * (1 - (w < 2 ? aq : aq * AquaRear));
        }
    }

    // the playground (no track data): one surface for all wheels, 0 asphalt, 1 kerb, 2 grass
    public static double PadFactor(int surface, int set) =>
        TrackFactor(set) * SurfaceExtra(surface == 0 ? SurfaceType.Asphalt : surface == 1 ? SurfaceType.Kerb : SurfaceType.Grass);

    // ---------------------------------------------------------------- look
    static readonly int WetId = Shader.PropertyToID("_Wet");
    public static void PushGlobals() { Shader.SetGlobalFloat(WetId, Wetness); }

    // the setting: Random starts dry here; WeatherLive picks the session's start before the world is built
    public static void Load() { Choice = Mathf.Clamp(PlayerPrefs.GetInt("weather", 0), 0, Random); Index = Choice < Random ? Choice : 0; PushGlobals(); }
    public static void Save() { PlayerPrefs.SetInt("weather", Choice); }
    // the menus' Weather tile: the setting, and the steady weather it shows (Random: dry until the session picks)
    public static void Choose(int c) { Choice = Mathf.Clamp(c, 0, Random); Index = Choice < Random ? Choice : 0; }
}
