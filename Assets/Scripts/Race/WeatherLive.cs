// WeatherLive.cs — the Random weather (Adi, Dec 17: "in a race of more than 3 laps I need random weather, not too
// random, slightly realistic: the weather changing to damp or wet, rain coming"). Another part of GameManager.
//  * The setting Random (Weather.Choice) picks the session's weather from the circuit's climate (Greenwood and Airfield
//    see rain most, Red Sun and Red Hill least). Practice, qualifying and races of up to 3 laps keep it steady.
//  * A race of more than 3 laps (not online) may change: rain arriving (a forecast from the pit wall a lap or two
//    before, a drizzle first, then a light shower that stops or heavy rain that may stop later), or a wet or damp start
//    that dries. Most races stay as they started. The same weather again on a restart (the session's seed).
//  * The model: Weather.Rain is what falls (a few key points, eased); the water on the track (Weather.Level 0 dry ..
//    1 damp .. 2 wet) follows it: it fills in about a third of a lap under heavy rain, settles at damp under a
//    drizzle, and dries about 1.4 laps a step once the rain stops. Grip (Weather.TrackFactor / Apply) follows the level
//    for every car; Weather.Index, the kind of tyre that is best now (slicks, inters, wets), moves only once the other
//    kind is 1 % faster, and that is what the rivals box for and the radio calls (RcFrame, TeamRadio).
//  * Cheap: a few float operations a frame. The look (_Wet, the sky) and the rivals' speed plans move in eight steps of
//    the level (a quarter of dry -> damp each), never per frame; the reflections are baked again only at dry, damp and
//    wet (Sky.SetWeather(w, reflections): Lighting lane); the drops follow the rain.
// Nothing here allocates per frame (the plan is fixed arrays, filled at the race's reset).
using FormulaSim;
using UnityEngine;
using static HudPalette;

public static class WeatherLive
{
    // which kind of tyre (0 slick, 1 inter, 2 wet) is best at a water level; cur is kept unless another is 1 % faster
    public static int KindAt(float level, int cur)
    {
        double g0 = Weather.FactorAt(0, 1, level), g1 = Weather.FactorAt(Weather.Inter, 1, level), g2 = Weather.FactorAt(Weather.Full, 1, level);
        int best = g0 >= g1 && g0 >= g2 ? 0 : g1 >= g2 ? 1 : 2;
        if (best == cur) return cur;
        double gc = cur == 0 ? g0 : cur == 1 ? g1 : g2, gb = best == 0 ? g0 : best == 1 ? g1 : g2;
        return gb > gc * 1.01 ? best : cur;
    }

    // how often a circuit sees rain (0..1, est. from its climate and race history)
    public static float Climate(string id)
    {
        if (string.IsNullOrEmpty(id)) return 0.3f;
        id = id.ToLowerInvariant();
        if (id.Contains("greenwood")) return 0.55f;
        if (id.Contains("airfield")) return 0.5f;
        if (id.Contains("sanddunes") || id.Contains("thunderhills")) return 0.45f;
        if (id.Contains("alpinering") || id.Contains("ring")) return 0.4f;
        if (id.Contains("marina") || id.Contains("parkside")) return 0.3f;
        return 0.25f; // Red Sun, Red Hill and the rest
    }

    // shots only (DebugShots wxfast= / wxforce=): the weather's clock x Fast; Force 1 = rain arrives and turns heavy at
    // 20 % of the race, 2 = a wet start that dries (on the device: 1 and 0)
    public static float Fast = 1f; public static int Force;

    // the water the rain leaves on the track when it keeps falling (0 none)
    public static float Settle(float rain) => rain <= 0.02f ? 0f : Mathf.Min(2f, 0.55f + 1.6f * rain);
}

public partial class GameManager
{
    const int WxKeys = 8;
    readonly double[] wxT = new double[WxKeys]; readonly float[] wxR = new float[WxKeys];   // the rain's key points (s from lights out, 0..1)
    int wxN, wxSeed, wxStep = -1, wxStartIdx; bool wxLive, wxHeavy; float wxStartLevel, wxStartRain;
    double wxForecastT = -1, wxStartT = -1, wxStopT = -1; bool wxSaidForecast, wxSaidStart, wxSaidStop;

    // StartSession, before the world is built: the Random setting's weather for this session (its start; the changes
    // are planned at the race's reset, once the laps are known)
    void WxSession()
    {
        wxLive = false; wxN = 0;
        if (CareerMode.Now != null) { Weather.Index = 0; wxStartLevel = wxStartRain = 0f; wxStartIdx = 0; return; } // a career event: dry, so its targets are fair
        if (Weather.Choice != Weather.Random || online) return;
        wxSeed = System.Environment.TickCount ^ (mapIdx * 7919);
        var rng = new System.Random(wxSeed);
        float rainy = WeatherLive.Climate(mapIdx >= 0 && mapIdx < Circuits.All.Length ? Circuits.All[mapIdx].id : null);
        bool race = raceLaps > 0 && !qualiSession, longRace = race && (raceLaps > 3 || raceDistIdx > 0);
        double r = rng.NextDouble();
        int start = 0; float lvl = 0f, rain = 0f;
        if (WeatherLive.Force > 0 && longRace) r = WeatherLive.Force == 1 ? 0 : rainy * 0.8f;
        if (longRace && r < rainy * 0.75) { wxLive = true; }                                     // dry start, rain arrives
        else if (longRace && r < rainy) { wxLive = true; bool wet = rng.NextDouble() < 0.6; lvl = wet ? 2f : 1f; rain = wet ? 0.6f : 0.2f; } // a wet / damp start that dries
        else if (r < rainy * 0.35) { lvl = 2f; rain = 1f; }                                       // steady: wet
        else if (r < rainy * 0.6) { lvl = 1f; }                                                   // steady: damp
        start = WeatherLive.KindAt(lvl, lvl >= 1.5f ? 2 : lvl >= 0.5f ? 1 : 0);
        wxStartLevel = lvl; wxStartRain = rain; wxStartIdx = start;
        Weather.SetLive(lvl, start, rain);
    }

    // ResetCar, before the rivals are set up: back to the session's start weather, and the race's plan
    void WxReset()
    {
        wxStep = -1; wxN = 0; wxForecastT = wxStartT = wxStopT = -1; wxSaidForecast = wxSaidStart = wxSaidStop = false;
        if (Weather.Choice != Weather.Random || online) return;
        bool moved = Weather.Level != wxStartLevel || Weather.Index != wxStartIdx;
        Weather.SetLive(wxStartLevel, wxStartIdx, wxStartRain);
        if (moved) { wxStep = -1; WxLook(); }
        if (!wxLive || raceLaps <= 3 || line == null) return;
        var rng = new System.Random(wxSeed + 1);
        rng.NextDouble();
        double lapT = line.lapTime * 1.07 / WeatherLive.Fast, laps = raceLaps;
        if (wxStartLevel <= 0f)
        {
            // rain arrives between 20 % and 60 % of the race; the pit wall says so 1.5-2 laps before
            double u = laps * (0.2 + 0.4 * rng.NextDouble());
            wxHeavy = rng.NextDouble() < 0.55;
            if (WeatherLive.Force == 1) { u = laps * 0.2; wxHeavy = true; }
            Key(0, 0f); Key(u * lapT, 0f); Key((u + 0.3) * lapT, 0.35f);
            if (wxHeavy)
            {
                Key((u + 0.8) * lapT, 0.4f); Key((u + 1.2) * lapT, 0.95f);
                if (rng.NextDouble() < 0.5) { double e = u + 1.2 + 3 + 3 * rng.NextDouble(); Key(e * lapT, 0.9f); Key((e + 0.5) * lapT, 0f); wxStopT = (e + 0.5) * lapT; }
            }
            else { double e = u + 0.3 + 1.5 + 1.5 * rng.NextDouble(); Key(e * lapT, 0.35f); Key((e + 0.3) * lapT, 0f); wxStopT = (e + 0.3) * lapT; }
            wxStartT = (u + 0.15) * lapT;
            double ahead = 1.5 + 0.5 * rng.NextDouble();
            if (u >= ahead) wxForecastT = (u - ahead) * lapT;
        }
        else
        {
            // a wet / damp start: the rain eases off within 0.5-2 laps, then the track dries
            double s1 = 0.5 + 1.5 * rng.NextDouble();
            Key(0, wxStartRain); Key(s1 * lapT, wxStartRain * 0.6f); Key((s1 + 0.5) * lapT, 0f); wxStopT = (s1 + 0.5) * lapT;
        }
    }
    void Key(double t, float r) { if (wxN < WxKeys) { wxT[wxN] = t; wxR[wxN] = r; wxN++; } }

    // the rain now: the key points, eased
    float WxRainAt(double t)
    {
        if (wxN == 0) return Weather.Rain;
        if (t <= wxT[0]) return wxR[0];
        for (int i = 1; i < wxN; i++)
            if (t < wxT[i]) { float a = (float)((t - wxT[i - 1]) / System.Math.Max(1e-3, wxT[i] - wxT[i - 1])); return Mathf.Lerp(wxR[i - 1], wxR[i], a * a * (3f - 2f * a)); }
        return wxR[wxN - 1];
    }

    // every frame (Update, before RcFrame)
    void WxTick(float dt)
    {
        if (wxN == 0 || Paused || replaying || line == null || dt <= 0f) return;
        double t = raceTime - (GridStart ? Countdown : 0);
        if (t < 0) return;
        double lapT = line.lapTime * 1.07 / WeatherLive.Fast;
        float rain = WxRainAt(t), lvl = Weather.Level, want = WeatherLive.Settle(rain);
        if (want > lvl) lvl += (want - lvl) * Mathf.Min(1f, dt / (float)(0.35 * lapT));
        else lvl = Mathf.Max(want, lvl - dt / (float)(1.4 * lapT));
        int kind = WeatherLive.KindAt(lvl, Weather.Index);
        Weather.SetLive(lvl, kind, rain);
        int step = Mathf.RoundToInt(lvl * 4f);
        if (step != wxStep) { wxStep = step; WxLook(); RcWeatherGrip(); }
        // the pit wall: the forecast, the rain coming, the rain stopping
        if (!wxSaidForecast && wxForecastT >= 0 && t >= wxForecastT) { wxSaidForecast = true; Banner("RAIN EXPECTED", "IN ABOUT TWO LAPS", HudCyan); }
        if (!wxSaidStart && wxStartT >= 0 && t >= wxStartT) { wxSaidStart = true; Banner("RAIN", wxHeavy ? "LIGHT NOW  ·  HEAVIER SOON" : "LIGHT RAIN FALLING", HudCyan); }
        if (!wxSaidStop && wxStopT >= 0 && t >= wxStopT) { wxSaidStop = true; Banner("RAIN STOPPED", "THE TRACK IS DRYING", HudCyan); }
    }

    // the look at the level's step: the road and paint (_Wet), the sky and the cars' reflections, the engine sound
    void WxLook()
    {
        // the reflections (probe and the cars' cube maps: the heavy part) only at dry, damp and wet (Lighting lane)
        Weather.PushGlobals(); Sky.SetWeather(Weather.Wetness, wxStep < 0 || wxStep % 4 == 0);
        if (audioEngine != null) audioEngine.wet = Weather.Wetness;
    }
}
