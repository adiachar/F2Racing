// Grade.cs — the colour grade of the picture (Assets/Resources/Grade.cginc does the work at the end of every world
// shader; this side picks the values and puts them in shader globals). One grade per circuit (its light and air:
// Monaco warm, Spa fresh green, Austin hot...), changed by the time of day and by the weather (wet = cooler, flatter).
// Every dry circuit is a bright, sunny race day (Real Racing look): the looks only nudge colour, never grey it out.
// Values go in with SetGlobalVector / SetGlobalFloat (not SetGlobalColor: in linear colour space Unity would
// convert a Color from sRGB and exaggerate the tints).
using UnityEngine;

public struct GradeLook
{
    public float exposure, sat, contrast;  // 1 = neutral
    public Vector3 tint;                   // white balance multipliers, 1 = neutral
    public Vector3 lift, gamma, gain;      // 0 / 0 / 1 = neutral (see Grade.cginc)
}

public static class Grade
{
    // global punch on top of every circuit look: richer colour (saturation works in the perceptual space, so 1.08 there
    // is about 1.16 in linear), a little more contrast, much less lifted (hazy) black
    public const float PunchSat = 1.08f, PunchCon = 1.08f, LiftKeep = 0.35f;
    // a bright, sunny broadcast look: sunlit asphalt (sRGB 0.38) reads as a clean mid grey, ~0.51 on screen. The bake now
    // has a stronger, warmer sun and a dimmer sky fill (LightBake / Sky.SunAt), so this is a little higher than before.
    public const float BaseExposure = 1.18f;
    // the filmic tone curve (Grade.cginc F2Tone): y = x (a x + b) / (x (c x + d) + e), fitted (Tools: least squares) to:
    // mid-grey (sunlit asphalt) where it was, deep shade ~0.75 of the old curve's (a gentle toe: ACES' own toe put shade
    // under trees at a third and crushed it to black), upper mids and highlights rolled off over a long shoulder
    // (1.0 -> 0.87, 2 -> 0.96, 10 -> 0.99) so sunlit light surfaces keep their shading. With the exposure at 0.69 of the
    // old curve's (ToneExposure). Shots can try others (DebugShots tone=a,b,c,d,e gexp= gcon= ggam=; ACES' fit is
    // 2.51,0.03,2.43,0.59,0.14).
    public static Vector4 ToneA = new Vector4(1.1027f, 0.2110f, 1.1069f, 0.2041f); public static float ToneE = 0.1987f;
    public static float ToneExposure = 0.69f, ContrastK = 1f, GammaAdd = 0f;
    // the car paint's own highlight roll-off (CarPaint.shader PaintRoll), now that the curve has a shoulder: knee and
    // 1 / (ceiling - knee) for white / grey paint, knee and slope for saturated paint (DebugShots roll=)
    // (0.9 / 1.3 for white: with 1.2 / 1.8, 81 % of a side-lit white flank came out pure white)
    public static Vector4 PaintRoll = new Vector4(0.9f, 1f / 0.4f, 1.0f, 0.3f);
    // The curve's top, fitted to the contrast after it (Grade.cginc: (p - 0.45) * contrast + 0.45, then gain): with the
    // curve heading for 0.996, every value above ~1.1 (contrast 1.10) came out pure white, so a sunlit white car, white
    // lines and concrete lost their shading. Here the curve's ceiling is scaled to exactly the value the contrast step
    // turns into white (highlights now approach white instead of hitting it) and the exposure is raised to keep
    // mid-grey where it was (shade and mid-tones unchanged). Found when the grade is pushed: no shader cost. Not on Low
    // (its grade has no contrast step, so nothing clips there). DebugShots shoulder=0: off.
    public static bool ShoulderFit = true;
    static float toneS = 1f, toneEK = 1f; // the curve's ceiling scale and the matching exposure (Push; Apply mirrors them)

    static readonly int idExp = Shader.PropertyToID("_GradeExposure"), idSat = Shader.PropertyToID("_GradeSat"),
        idTint = Shader.PropertyToID("_GradeTint"), idCon = Shader.PropertyToID("_GradeContrast"),
        idLift = Shader.PropertyToID("_GradeLift"), idGamma = Shader.PropertyToID("_GradeGamma"), idGain = Shader.PropertyToID("_GradeGain"),
        idToneA = Shader.PropertyToID("_GradeToneA"), idToneB = Shader.PropertyToID("_GradeToneB"), idRoll = Shader.PropertyToID("_F2PaintRoll");

    public static GradeLook Neutral => new GradeLook { exposure = 1, sat = 1, contrast = 1, tint = Vector3.one, lift = Vector3.zero, gamma = Vector3.zero, gain = Vector3.one };
    public static GradeLook Last = Neutral;

    // neutral values before anything is drawn (an unset global is 0, which would be black)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init() => Push(Neutral);

    static GradeLook G(float exp, float sat, float con, Vector3 tint, Vector3 lift, Vector3 gamma, Vector3 gain) =>
        new GradeLook { exposure = exp, sat = sat, contrast = con, tint = tint, lift = lift, gamma = gamma, gain = gain };
    static Vector3 V(float r, float g, float b) => new Vector3(r, g, b);

    // per circuit (Track.def.id), dry
    public static GradeLook For(string id)
    {
        switch (id)
        {
            case "monaco":      // warm Mediterranean: golden light, rich colour, clean blue shadows off the sea
                return G(1.02f, 1.06f, 1.06f, V(1.05f, 1.00f, 0.93f), V(0.000f, 0.004f, 0.010f), V(0.03f, 0.01f, -0.02f), V(1.01f, 1.00f, 0.98f));
            case "spa":         // Ardennes on a sunny day: fresh, green, neutral light
                return G(1.00f, 1.00f, 1.03f, V(1.00f, 1.00f, 0.99f), V(0.002f, 0.004f, 0.004f), V(-0.01f, 0.03f, 0.00f), V(1.00f, 1.00f, 1.00f));
            case "austin":      // Texas: hot, warm, bright
                return G(1.03f, 1.00f, 1.06f, V(1.06f, 1.00f, 0.91f), V(0.008f, 0.006f, 0.002f), V(0.02f, 0.01f, -0.03f), V(1.00f, 0.99f, 0.96f));
            case "silverstone": // English summer sun: neutral, clean, green
                return G(1.00f, 1.00f, 1.03f, V(1.02f, 1.00f, 0.97f), V(0.002f, 0.003f, 0.004f), V(0.00f, 0.01f, 0.00f), V(1.00f, 1.00f, 1.00f));
            case "zandvoort":   // North Sea dunes: bright, airy, clean
                return G(1.04f, 1.04f, 1.03f, V(1.00f, 1.00f, 1.00f), V(0.004f, 0.006f, 0.010f), V(0.02f, 0.02f, 0.02f), V(1.00f, 1.00f, 1.01f));
            case "monza":       // Po valley summer: the warmth comes from the sun (Sky.SunAt), the grade only white-balances it.
                // The bake's sunlit asphalt is warm (linear R/B ~1.17), so the tint leans a little cool (green stays in
                // the middle: never magenta) and a mid-tone lift (gamma) brightens the road without clipping the white
                // car: asphalt ~143,140,140 neutral (was 139,129,126), white car ~245,245,248 (was 245,235,239 pink).
                // RR3 reference: docs/reference/rr3-colour-targets.md
                return G(1.36f, 0.85f, 1.02f, V(0.97f, 1.00f, 1.07f), V(0.004f, 0.004f, 0.004f), V(0.07f, 0.07f, 0.07f), V(1.00f, 1.00f, 1.00f));
            case "suzuka":      // crisp, vivid greens
                return G(1.00f, 1.06f, 1.05f, V(1.01f, 1.00f, 0.98f), V(0.002f, 0.004f, 0.008f), V(0.00f, 0.03f, 0.00f), V(1.00f, 1.00f, 1.00f));
            case "budapest":    // summer, lush green (the warm afternoon comes from Sky.SunAt; the old warm tint 1.05 / 1.00 / 0.92 and
                                // blue-down gamma turned the lawns and woods yellow: Lighting lane's values, Dec 14)
                return G(1.02f, 1.02f, 1.04f, V(1.02f, 1.00f, 0.98f), V(0.006f, 0.005f, 0.002f), V(0.00f, 0.01f, 0.00f), V(1.00f, 1.00f, 1.00f));
            case "catalunya":   // clear Mediterranean: warm, saturated, punchy
                return G(1.02f, 1.06f, 1.06f, V(1.04f, 1.00f, 0.94f), V(0.002f, 0.004f, 0.008f), V(0.02f, 0.01f, -0.01f), V(1.01f, 1.00f, 0.98f));
            case "spielberg":   // Alps: clean air, high contrast
                return G(1.02f, 1.06f, 1.07f, V(1.00f, 1.00f, 1.00f), V(0.000f, 0.003f, 0.008f), V(0.00f, 0.02f, 0.02f), V(1.00f, 1.00f, 1.01f));
            default:            // sunny, a touch warm
                return G(1.00f, 1.02f, 1.04f, V(1.03f, 1.00f, 0.96f), V(0.002f, 0.003f, 0.005f), V(0.00f, 0.00f, 0.00f), V(1.00f, 1.00f, 1.00f));
        }
    }

    static Vector3 Mul(Vector3 a, Vector3 b) => Vector3.Scale(a, b);

    // time of day on top of the circuit's grade
    public static GradeLook At(GradeLook g, TimeOfDay.Kind tod)
    {
        switch (tod)
        {
            case TimeOfDay.Kind.Morning: // cool, fresh, a little softer; opened up for the low sun (less of it on the ground)
                g.tint = Mul(g.tint, V(0.98f, 1.00f, 1.04f)); g.contrast -= 0.02f; g.exposure *= 1.06f; g.lift += V(0.000f, 0.002f, 0.006f);
                break;
            case TimeOfDay.Kind.Evening: // golden hour: warm, a touch more contrast. The orange comes from the low sun; the
                // tint keeps green in the middle (a red-up / green-down tint turned the blue sky fill in the shade purple and
                // the tyres rust) and the lift stays near-neutral (a blue lift made the shadows violet)
                g.tint = Mul(g.tint, V(1.05f, 1.02f, 0.88f)); g.contrast += 0.04f; g.exposure *= 1.155f; // (Dec 6: green 1.00 -> 1.02 and exposure 1.10 -> 1.155 with Sky's cooler shade)
                g.lift += V(0.002f, 0.002f, 0.003f); g.gain = Mul(g.gain, V(1.01f, 1.00f, 0.98f));
                break;
            case TimeOfDay.Kind.Night:   // floodlit: neutral-cool white light, deep blacks, punchy
                g.tint = Mul(g.tint, V(0.97f, 0.99f, 1.04f)); g.sat *= 0.95f; g.contrast += 0.06f; g.exposure *= 1.12f; // = the old 1.06 x 1.25 night exposure
                g.lift = V(0.000f, 0.003f, 0.010f); g.gamma += V(0.02f, 0.02f, 0.04f);
                break;
        }
        return g;
    }

    // weather: w 0 dry .. 1 wet. Overcast rain: cooler, flatter, a little less colour, greyer blacks
    public static GradeLook Wetted(GradeLook g, float w)
    {
        if (w <= 0f) return g;
        g.tint = Vector3.Lerp(g.tint, V(0.95f, 0.99f, 1.05f), 0.8f * w);
        g.sat *= 1f - 0.18f * w;
        g.contrast = Mathf.Lerp(g.contrast, 0.90f, 0.8f * w);
        g.exposure *= 1f + 0.10f * w;                 // the sun is mostly gone: open up a little
        g.lift = Vector3.Lerp(g.lift, V(0.014f, 0.016f, 0.020f), w);
        g.gamma = Vector3.Lerp(g.gamma, Vector3.zero, w);
        g.gain = Vector3.Lerp(g.gain, V(0.98f, 0.99f, 1.00f), w);
        return g;
    }

    public static void Push(GradeLook g)
    {
        Last = g;
        float e = g.exposure * BaseExposure * ToneExposure;
        Fit(g, e);
        Shader.SetGlobalFloat(idExp, e * toneEK);
        Shader.SetGlobalFloat(idSat, g.sat * PunchSat);
        Shader.SetGlobalFloat(idCon, g.contrast * PunchCon * ContrastK);
        Shader.SetGlobalVector(idTint, new Vector4(g.tint.x, g.tint.y, g.tint.z, 1));
        Shader.SetGlobalVector(idLift, new Vector4(g.lift.x * LiftKeep, g.lift.y * LiftKeep, g.lift.z * LiftKeep, 0));
        Shader.SetGlobalVector(idGamma, new Vector4(g.gamma.x + GammaAdd, g.gamma.y + GammaAdd, g.gamma.z + GammaAdd, 0));
        Shader.SetGlobalVector(idGain, new Vector4(g.gain.x, g.gain.y, g.gain.z, 1));
        Shader.SetGlobalVector(idToneA, new Vector4(ToneA.x * toneS, ToneA.y * toneS, ToneA.z, ToneA.w));
        Shader.SetGlobalVector(idToneB, new Vector4(ToneE, 0, 0, 0));
        Shader.SetGlobalVector(idRoll, PaintRoll);
    }

    // the shoulder fit (see ShoulderFit): the curve's ceiling = the value the contrast / lift / gain steps turn into white
    // (the lowest of the three channels), and the exposure that keeps mid-grey (0.18) where the unscaled curve put it
    static void Fit(GradeLook g, float e)
    {
        toneS = 1f; toneEK = 1f;
        if (!ShoulderFit || Shader.IsKeywordEnabled("F2_GRADE_LOW")) return;
        float c = g.contrast * PunchCon * ContrastK, top = ToneA.x / Mathf.Max(ToneA.z, 1e-4f);
        if (c <= 1e-3f || top <= 0f) return;
        float v = 1f;
        for (int k = 0; k < 3; k++)
        {
            float lift = g.lift[k] * LiftKeep, gain = g.gain[k];
            float p = gain - lift > 1e-3f ? Mathf.Min(1f, (1f - lift) / (gain - lift)) : 1f; // p * gain + lift * (1 - p) = 1
            v = Mathf.Min(v, 0.45f + (p - 0.45f) / c);
        }
        float ceil = v * v;
        if (ceil >= top) return; // nothing clips
        toneS = ceil / top;
        float want = Tone(0.18f * e, 1f), lo = 1f, hi = 4f;
        for (int it = 0; it < 24; it++) { float m = 0.5f * (lo + hi); if (Tone(0.18f * e * m, toneS) < want) lo = m; else hi = m; }
        toneEK = 0.5f * (lo + hi);
    }

    // the same maths on the CPU (for a solid-colour camera background, which no shader draws), sRGB colour in and out
    static float Tone(float x) => Tone(x, toneS);
    static float Tone(float x, float s) { x = Mathf.Max(x, 0); return Mathf.Clamp01(s * x * (ToneA.x * x + ToneA.y) / (x * (ToneA.z * x + ToneA.w) + ToneE)); }
    // the curve before December 2026 (linear to 0.8, hard shoulder): only to keep colours authored against it (FogKeep)
    static float ToneOld(float x) { x = Mathf.Max(x, 0); float h = Mathf.Max(x - 0.8f, 0); return Mathf.Min(x, 0.8f + h / (1 + h * 5)); }
    public static Color Apply(Color srgb) => Apply(srgb, false);
    static Color Apply(Color srgb, bool oldCurve)
    {
        var g = Last; var c = srgb.linear; float e = g.exposure * BaseExposure * (oldCurve ? 1f : ToneExposure * toneEK);
        float cK = oldCurve ? 1f : ContrastK, gA = oldCurve ? 0f : GammaAdd;
        // perceptual space (square root of the tone-mapped linear value), saturation there, as Grade.cginc
        float T(float x) => oldCurve ? ToneOld(x) : Tone(x);
        float r = Mathf.Sqrt(T(c.r * g.tint.x * e)), gg = Mathf.Sqrt(T(c.g * g.tint.y * e)), b = Mathf.Sqrt(T(c.b * g.tint.z * e));
        float l = 0.2126f * r + 0.7152f * gg + 0.0722f * b;
        float sa = g.sat * PunchSat; r = l + (r - l) * sa; gg = l + (gg - l) * sa; b = l + (b - l) * sa;
        float P(float v, float lift, float gam, float gain)
        {
            float p = Mathf.Clamp01((v - 0.45f) * g.contrast * PunchCon * cK + 0.45f);
            p = p * gain + lift * LiftKeep * (1 - p); p = Mathf.Clamp01(p + (gam + gA) * p * (1 - p));
            return p * p;
        }
        return new Color(P(r, g.lift.x, g.gamma.x, g.gain.x), P(gg, g.lift.y, g.gamma.y, g.gain.y), P(b, g.lift.z, g.gamma.z, g.gain.z), srgb.a).gamma;
    }
    // a colour tuned under the old curve (the fog and horizon: Sky.cs), re-found so it looks the same on screen under the
    // current one (load time only: a few rounds of scaling each channel by how far it still is from the old result)
    public static bool FogKeepOn = true; // (DebugShots fogkeep=0: the authored colour as it is, A/B)
    public static Color FogKeep(Color srgb)
    {
        if (!FogKeepOn) return srgb;
        var want = Apply(srgb, true).linear; var x = srgb.linear;
        for (int it = 0; it < 12; it++)
        {
            var got = Apply(x.gamma, false).linear;
            x.r *= Mathf.Clamp(want.r / Mathf.Max(got.r, 1e-4f), 0.5f, 2f);
            x.g *= Mathf.Clamp(want.g / Mathf.Max(got.g, 1e-4f), 0.5f, 2f);
            x.b *= Mathf.Clamp(want.b / Mathf.Max(got.b, 1e-4f), 0.5f, 2f);
        }
        var o = x.gamma; o.a = srgb.a; return o;
    }
}
