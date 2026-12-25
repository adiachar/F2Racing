// Sky.cs — the sky on top of Unity's procedural skybox, for almost nothing on a phone:
//  * per-circuit look (cloud cover, skybox tint / exposure, fog), chosen from the circuit id (Greenwood grey, Marina sunny),
//  * a cloud layer + horizon haze (Clouds.shader) on a sphere round the camera just inside the far plane, drawn
//    after the opaque world so the depth test leaves it only the sky pixels; one tiling noise texture made at load, 2 reads per pixel, scrolling with the wind,
//  * a soft sun glare (SunGlare.shader): a camera-facing additive quad that fades as the sun leaves the screen.
// Weather (Weather.cs): Damp / Wet close the sky (more cloud, greyer, darker), pull the fog in and take the sun glare
// away, by changing these same values (Wetted); SetWeather re-applies them at once when the setting changes.
// Cost: +2 draw calls (+1 when the sun is off-screen), no per-frame allocations. The cloud sphere sits on its own
// layer so the one-off sky reflection probe (cars' paint) captures it too: Create renders the probe and keeps the
// sphere round the probe until that render has finished.
// Time of day (TimeOfDay.cs, AtTime / SunAt): sun angle and colour, sky, fog, cloud light and the bake's light.
// Colour grade (Grade.cs / Grade.cginc): per circuit + time of day + weather, pushed as shader globals here.
using FormulaSim;
using UnityEngine;
using static ProcNoise;

[DefaultExecutionOrder(1000)] // after the camera has been moved for this frame
public class Sky : MonoBehaviour
{
    public const int Layer = 1; // built-in "TransparentFX" layer, used for nothing else: the reflection probe renders it

    public struct Look
    {
        public float cover;            // 0 clear .. 1 overcast
        public float haze;             // strength of the horizon haze band
        public float deck;             // cloud deck scale (smaller = bigger clouds)
        public float wind;             // cloud drift speed factor
        public Color tint;             // procedural skybox _SkyTint
        public float atmosphere, exposure;
        public Color fog; public float fogStart, fogEnd;
    }

    // per circuit, from Track.def (id; style and forest for circuits not listed). Every dry circuit is a clear, sunny
    // race day: a clean, saturated blue sky (brighter than the old one, which at 45 degrees was darker than the sunlit
    // asphalt: a "dim movie" look), fair-weather cloud, and a light, clean blue horizon haze instead of a grey one.
    // Procedural skybox numbers (Unity's maths, linear colour space, sun 48 degrees up), sRGB on screen:
    //   tint (0.40, 0.54, 0.80), atmosphere 0.95, exposure 2.0: zenith (0.33, 0.47, 0.82), 45 deg (0.32, 0.46, 0.78),
    //   15 deg ~(0.52, 0.72, 1.0); the bottom ~8 degrees are covered by the haze band in the fog colour (Clouds.shader).
    // Fog: it starts further out and is a clean light blue that matches the horizon, so distance reads as air, not milk;
    // it is still well on at the cloud sphere (0.9 x the far plane), where the haze band takes over the far land.
    public static Look For(Track t, bool street)
    {
        var k = new Look
        {
            cover = 0.3f, haze = 0.75f, deck = 0.22f, wind = 1f, tint = new Color(0.30f, 0.48f, 0.85f), atmosphere = 0.85f, exposure = 2.0f,
            fog = new Color(0.62f, 0.76f, 0.90f), fogStart = 420, fogEnd = 1950,
        };
        var d = t.def;
        string id = d != null ? d.id : "";
        if (street) { k.fog = new Color(0.70f, 0.79f, 0.90f); k.fogStart = 350; k.fogEnd = 1750; } // sea air
        else if (d != null && d.forest > 0.6) { k.fog = new Color(0.66f, 0.77f, 0.86f); k.fogStart = 300; k.fogEnd = 1700; k.cover = 0.42f; }
        else if (d != null) k.cover = 0.22f + 0.25f * (float)d.forest;
        switch (id)
        {
            case "marina": // Riviera: deep blue, a few fair-weather clouds
                k.cover = 0.22f; k.haze = 0.7f; k.tint = new Color(0.36f, 0.52f, 0.82f); k.atmosphere = 0.85f; k.exposure = 2.1f;
                break;
            case "greenwood": // Ardennes on a good day: big cumulus over the forest, fresh air
                k.cover = 0.5f; k.haze = 0.8f; k.deck = 0.18f; k.tint = new Color(0.42f, 0.55f, 0.78f); k.atmosphere = 1.0f; k.exposure = 1.85f;
                k.fog = new Color(0.66f, 0.76f, 0.84f); k.fogStart = 300; k.fogEnd = 1650;
                break;
            case "airfield": // English summer on an open plateau: sunshine and fair-weather cumulus
                k.cover = 0.46f; k.deck = 0.19f; k.tint = new Color(0.42f, 0.55f, 0.79f); k.atmosphere = 1.0f; k.exposure = 1.9f;
                k.fog = new Color(0.68f, 0.77f, 0.88f); k.fogStart = 380; k.fogEnd = 1800;
                break;
            case "parkside": // Po valley: warm, a little hazy, clear
                // pale, hazy Po-valley blue (RR3 skies are soft): ~125,177,243 at 45 degrees towards the sun's side
                // (was 95,139,245), paler towards the horizon
                k.cover = 0.25f; k.haze = 0.85f; k.tint = new Color(0.38f, 0.54f, 0.64f); k.atmosphere = 1.2f; k.exposure = 1.6f;
                k.fog = new Color(0.70f, 0.80f, 0.90f); k.fogStart = 340; k.fogEnd = 1750; // hazy blue-grey (~148,165,178 on screen)
                break;
            case "thunderhills":
                k.cover = 0.38f; k.fog = new Color(0.68f, 0.78f, 0.90f);
                break;
            case "redhill": // Texas: hot, nearly cloudless, a little dust low down
                k.cover = 0.15f; k.tint = new Color(0.42f, 0.55f, 0.80f); k.exposure = 2.05f;
                k.fog = new Color(0.74f, 0.80f, 0.88f); k.fogStart = 400; k.fogEnd = 1900;
                break;
            case "goldvalley": // summer heat
                k.cover = 0.22f; k.haze = 0.85f; k.exposure = 2.0f;
                k.fog = new Color(0.73f, 0.79f, 0.88f); k.fogStart = 360; k.fogEnd = 1800;
                break;
            case "redsun": // Mediterranean: clear and blue
                k.cover = 0.18f; k.haze = 0.8f; k.tint = new Color(0.36f, 0.52f, 0.82f); k.atmosphere = 0.85f; k.exposure = 2.1f;
                k.fog = new Color(0.70f, 0.79f, 0.90f); k.fogStart = 400; k.fogEnd = 1850;
                break;
            case "alpinering": // Alps: clear air, big fair-weather cumulus
                k.cover = 0.42f; k.haze = 0.65f; k.deck = 0.17f; k.tint = new Color(0.38f, 0.53f, 0.82f); k.atmosphere = 0.85f; k.exposure = 2.05f;
                k.fog = new Color(0.66f, 0.78f, 0.92f); k.fogStart = 480; k.fogEnd = 2100;
                break;
            case "sanddunes": // North Sea dunes: windy, broken cloud, bright
                k.cover = 0.38f; k.wind = 2.0f; k.haze = 0.8f; k.tint = new Color(0.40f, 0.54f, 0.80f); k.exposure = 2.0f;
                k.fog = new Color(0.70f, 0.80f, 0.90f); k.fogStart = 380; k.fogEnd = 1800;
                break;
        }
        return k;
    }

    // ---------------------------------------------------------------- weather
    // the circuit's look under rain: w 0 = dry (unchanged), 0.5 = damp (broken grey cloud), 1 = wet (closed, raining)
    public static Look Wetted(Look k, float w)
    {
        if (w <= 0f) return k;
        var grey = new Color(0.50f, 0.53f, 0.57f) * wetGrey; // darker at dusk and night
        k.cover = Mathf.Lerp(k.cover, 0.98f, Mathf.Clamp01(w * 1.4f));
        k.haze = Mathf.Lerp(k.haze, 1f, w);
        k.deck = Mathf.Lerp(k.deck, 0.15f, w);                       // a low, even deck
        k.wind *= 1f + 0.8f * w;
        k.tint = Color.Lerp(k.tint, new Color(0.55f, 0.57f, 0.60f), w);
        k.atmosphere = Mathf.Lerp(k.atmosphere, 1.3f, w);
        k.exposure *= 1f - 0.5f * w;                                   // (the dry sky is brighter now: wet ends where it did)
        k.fog = Color.Lerp(k.fog, grey, Mathf.Clamp01(w * 1.3f));
        k.fogStart *= 1f - 0.8f * w;                                   // wet: fog from ~20 % of the dry start
        k.fogEnd *= 1f - 0.6f * w;                                     // and gone by ~40 % of the dry distance
        return k;
    }
    // lens flare strength (LensFlare.cs): clear sky only, none at night, fades in cloud and is gone in the rain
    public static float FlareGain => haveLook ? todGlare * (1f - 0.65f * dryLook.cover) * Mathf.Clamp01(1f - 1.6f * Weather.Wetness) : 0f;
    static float GlareMax(Look k, float w) => 0.4f * todGlare * (1f - 0.65f * k.cover) * Mathf.Clamp01(1f - 1.6f * w); // none in the rain

    // ---------------------------------------------------------------- time of day (TimeOfDay.cs)
    // Afternoon is the original light. The others move and colour the sun, change the sky, fog and cloud light,
    // the cars' ambient and the colours LightBake bakes with, and add their grade on top of the circuit's.
    static TimeOfDay.Kind tod = TimeOfDay.Kind.Afternoon;
    static float todSun = 1f, todGlare = 1f, wetGrey = 1f;
    static Color cloudLit = Color.white, cloudShade = Color.white, cloudSun = Color.white;
    static GradeLook dryGrade = Grade.Neutral;

    static readonly Color SunsetTint = new Color(0.60f, 0.40f, 0.50f);
    static Look AtTime(Look k, TimeOfDay.Kind t)
    {
        cloudLit = cloudShade = cloudSun = Color.white; todGlare = 1f; wetGrey = 1f;
        switch (t)
        {
            case TimeOfDay.Kind.Morning: // low, cool-gold sun, fresh haze (the tint a little towards the sunset one: a thicker
                // atmosphere with a blue-heavy tint went yellow-green near the horizon)
                k.tint = Color.Lerp(k.tint, SunsetTint, 0.3f); k.exposure *= 0.95f; k.haze = Mathf.Min(1f, k.haze + 0.1f);
                k.fog = Color.Lerp(k.fog, new Color(0.80f, 0.84f, 0.90f), 0.3f); k.fogStart *= 0.8f; k.fogEnd *= 0.9f;
                cloudLit = new Color(1f, 0.97f, 0.93f); cloudSun = new Color(1f, 0.9f, 0.75f);
                break;
            case TimeOfDay.Kind.Evening: // golden hour: orange sun low in the west, warm haze, long shadows.
                // Unity's procedural sky with a blue-heavy tint and the sun 13 degrees up turns lime near the horizon
                // (213,237,146): one tint for every circuit with the red channel not starved, and a taller peach haze band
                // (CloudParams) over the bottom degrees: warm orange at the horizon -> pale -> soft blue, no green
                k.tint = SunsetTint; k.atmosphere = 1.4f; k.exposure = 1.2f; k.haze = Mathf.Max(k.haze, 0.9f);
                k.fog = Color.Lerp(k.fog, new Color(0.86f, 0.62f, 0.44f), TuneFog >= 0f ? TuneFog : 0.5f); // as seen on screen (Setup divides the grade out); 0.8 browned the mid distance
                cloudLit = new Color(1f, 0.82f, 0.66f) * 0.92f; cloudShade = new Color(0.85f, 0.78f, 0.80f); cloudSun = new Color(1.4f, 0.85f, 0.42f);
                todGlare = 1.25f; wetGrey = 0.75f;
                break;
            case TimeOfDay.Kind.Night:   // a dark sky with a small moon, dark fog, floodlights (LightBake)
                k.exposure = 0.08f; k.atmosphere = 0.5f; k.tint = new Color(0.30f, 0.35f, 0.50f);
                k.fog = new Color(0.06f, 0.06f, 0.075f); k.fogStart *= 0.8f; k.fogEnd *= 0.9f;
                cloudLit = new Color(0.07f, 0.075f, 0.095f); cloudShade = new Color(0.12f, 0.12f, 0.15f); cloudSun = new Color(0.2f, 0.22f, 0.3f);
                todGlare = 0f; wetGrey = 0.12f;
                break;
        }
        return k;
    }

    // sun angle / colour / intensity, the cars' ambient and the bake's light for the time of day.
    // Balance (afternoon, on flat ground): sun 1.78 x sin 48 = 1.32 (was 1.45: 1.08) against a sky fill of (0.49, 0.59, 0.77) after
    // LightBake's gain: sunlit white is neutral-warm (it was blue-tinted: the old sky fill was as strong as the sun and
    // bluer), shade is a clean blue-grey at ~0.36 of the sun side in linear (0.58 on screen; it was 0.69: flat).
    // The bake gets the sun colour in linear, like the real-time light the cars get, so world and cars match.
    // The CARS have their own sun (LightBake.CarSun) and are the only things lit by the trilight ambient. Their sun is
    // NOT the bake's: Unity's real-time light intensity is gamma-encoded (lightsUseLinearIntensity off), so it acts ~^2.2
    // in linear and the world's 1.45 -> 1.78 (+22 % in the bake) was +57 % on the paint: blown sun side, dark shade side.
    // carSun keeps the cars ~+15 % over their earlier tuned balance (same direction as the world, same depth).
    public static float AmbK = 0.8f; // the sky fill's strength against the sun (1 = as tuned before Dec 22; Adi picked 0.8: "the shadows feel very dim" for the light; set at load, no frame cost)
    // screenshot trials of the morning / evening light (DebugShots tsun= tsky= tamb= tgrade= tfog=; identity = as tuned):
    // sun colour x rgb and intensity x w; the bake's sky light x rgb and its gain x w; the cars' trilight sky / horizon
    // x rgb (w unused); the grade's tint x rgb and exposure x w; the evening fog's orange share (-1 = as tuned)
    public static Vector4 TuneSun = Vector4.one, TuneSky = Vector4.one, TuneAmb = Vector4.one, TuneGrade = Vector4.one;
    public static float TuneFog = -1f;
    // screenshot trials of the day's air (DebugShots lsky= lair=; identity = as tuned). LookSky: the dry photo sky's grey
    // share (added), its exposure x, the horizon band's strength x and its height x. LookAir: the aerial haze's strength x
    // and density x, the fog's start x and end x.
    public static Vector4 LookSky = new Vector4(0f, 1f, 1f, 1f), LookAir = Vector4.one;
    // SoftDay (Adi, Dec 15: the picture reads as a cartoon): the afternoon's sky and air against photos of a sunny day
    // at a circuit. The photo sky's blue was twice as saturated as a real one (0.53 against 0.29) and its clouds clipped
    // to white, and woods a kilometre off kept their near colour (real ones are well into the blue of the air). So in
    // the dry afternoon: the sky a third of the way to grey and 4 % down, the pale band at the horizon half as high
    // again, twice the aerial haze at 1.5 x its density, the fog from 0.75 x its start, colour x 0.93. The fog's end
    // stays where it was: RealWorld sizes the far tree lines and the tall buildings' reach by it, and a nearer end put
    // a few more of them in view (+ 0.04 - 0.09 % triangles; with the end kept, draws and triangles are equal). All of it is
    // values pushed at load or when the weather changes, nothing per frame; it fades out as the rain closes in (the wet
    // look is as it was) and the morning, evening and night keep theirs. DebugShots softday=0: as before.
    public static bool SoftDay = true;
    static float Soft(float k) => Soft(k, Weather.Wetness);
    static float Soft(float k, float w) => SoftDay && tod == TimeOfDay.Kind.Afternoon ? Mathf.Lerp(k, 1f, Mathf.Clamp01(w * 1.5f)) : 1f;
    static GradeLook GradeFor(float w) { var g = Grade.Wetted(dryGrade, w); g.sat *= Soft(0.93f, w); return g; }

    // ---------------------------------------------------------------- the sky light's direction (cars, drivers, people)
    // A clear sky is not the same brightness all round: the half on the sun's side (the glow round the sun, the bright
    // haze low down under it) lights a face turned that way about twice as much as the deep blue half opposite. The
    // trilight ambient (sky / horizon / ground) gave every side the same fill, so a car's or a driver's shade side was
    // one flat tone from every angle: "the sun hits from all directions". Here the trilight's own colours become
    // spherical harmonics (the same three values up, round the horizon and down) plus that sun-side / far-side split:
    // ShadeSH9 reads the same 7 vectors either way, so it costs nothing. SkyDir = how much brighter (and darker) the sun's
    // side is than the horizon mean (0 = the old trilight; DebugShots skydir=).
    // 0.2 (was 0.35): the ground's bounce lights both flanks alike, so the whole fill splits less than the sky alone.
    // CarFill: the cars' and drivers' sky fill against their sun (1 = the trilight as tuned). Measured on a side-lit car
    // (Parkside 3240 m, sun square to the car): sunlit flank vs shade flank of the same paint was 3.7 stops with 0.35 / 1.0,
    // a real 4 pm sun at this height gives ~3 (vertical faces: ~85 vs ~12 klux); 0.2 / 1.2 gives 2.9. Cars only: the
    // world's sun / shade balance is the bake's (ambGain). DebugShots skydir= carfill=.
    public static float SkyDir = 0.2f, CarFill = 1.2f;
    static readonly Vector3[] probeDirs = { Vector3.up, Vector3.right, Vector3.left, Vector3.forward, Vector3.back, Vector3.down };
    static void SkyProbe(float k, Vector3 toSun)
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        if (k <= 0f) return;
        Color sky = RenderSettings.ambientSkyColor.linear, eq = RenderSettings.ambientEquatorColor.linear, gr = RenderSettings.ambientGroundColor.linear;
        float ai = RenderSettings.ambientIntensity * CarFill; sky *= ai; eq *= ai; gr *= ai;
        // three basis probes (even light, a light from straight up, one from straight down), read up / round / down
        var res = new Color[6]; var m = new float[9];
        for (int b = 0; b < 3; b++)
        {
            var e = new UnityEngine.Rendering.SphericalHarmonicsL2();
            if (b == 0) e.AddAmbientLight(Color.white); else e.AddDirectionalLight(b == 1 ? Vector3.up : Vector3.down, Color.white, 1f);
            e.Evaluate(probeDirs, res);
            m[b] = res[0].r; m[3 + b] = (res[1].r + res[2].r + res[3].r + res[4].r) * 0.25f; m[6 + b] = res[5].r;
        }
        float det = Det3(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8]);
        if (Mathf.Abs(det) < 1e-6f) return;
        // per colour: the weights that give exactly the trilight's sky (up), horizon (round) and ground (down) (Cramer)
        Vector3 wr = Solve(m, det, sky.r, eq.r, gr.r), wg = Solve(m, det, sky.g, eq.g, gr.g), wb = Solve(m, det, sky.b, eq.b, gr.b);
        var sh = new UnityEngine.Rendering.SphericalHarmonicsL2();
        sh.AddAmbientLight(new Color(wr.x, wg.x, wb.x));
        sh.AddDirectionalLight(Vector3.up, new Color(wr.y, wg.y, wb.y), 1f);
        sh.AddDirectionalLight(Vector3.down, new Color(wr.z, wg.z, wb.z), 1f);
        // the sun's side brighter, the far side darker by the same amount (an odd pair: up / down and the mean stay)
        var h = new Vector3(toSun.x, 0f, toSun.z); h = h.sqrMagnitude > 1e-4f ? h.normalized : Vector3.forward;
        var pair = new UnityEngine.Rendering.SphericalHarmonicsL2();
        pair.AddDirectionalLight(h, Color.white, 1f); pair.AddDirectionalLight(-h, Color.white, -1f);
        var one = new Color[1]; pair.Evaluate(new[] { h }, one);
        if (one[0].r > 1e-4f)
        {
            float u = k / one[0].r;
            sh.AddDirectionalLight(h, eq * u, 1f); sh.AddDirectionalLight(-h, eq * u, -1f);
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Custom;
        RenderSettings.ambientProbe = sh;
    }
    static float Det3(float a, float b, float c, float d, float e, float f, float g, float h, float i) => a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
    static Vector3 Solve(float[] m, float det, float t0, float t1, float t2) => new Vector3(
        Det3(t0, m[1], m[2], t1, m[4], m[5], t2, m[7], m[8]) / det,
        Det3(m[0], t0, m[2], m[3], t1, m[5], m[6], t2, m[8]) / det,
        Det3(m[0], m[1], t0, m[3], m[4], t1, m[6], m[7], t2) / det);
    static void SunAt(Light sun, TimeOfDay.Kind t)
    {
        float ambGain = 1.32f, carSun = -1f;
        Color sky = new Color(0.37f, 0.45f, 0.58f); // the bake's sky light, linear (blue from above; LightBake scales it)
        switch (t)
        {
            case TimeOfDay.Kind.Morning: // low, cool-gold sun
                sun.transform.rotation = Quaternion.Euler(PhotoSunElev(t, 24f), -110, 0); sun.color = new Color(1f, 0.93f, 0.82f); sun.intensity = 1.85f; ambGain = 0.76f; carSun = 1.50f;
                sky = new Color(0.36f, 0.44f, 0.60f);
                RenderSettings.ambientSkyColor = new Color(0.60f, 0.68f, 0.80f); RenderSettings.ambientEquatorColor = new Color(0.54f, 0.55f, 0.56f);
                break;
            case TimeOfDay.Kind.Afternoon:
                sun.color = new Color(1f, 0.95f, 0.86f); sun.intensity = 1.78f; ambGain = 0.62f; carSun = 1.55f; // 0.62: shade ~45 % of sun (crisper, darker shadows, still readable); ambGain 0.80 put shade at 59 % of sun; RR3 sits at 45-55 %
                RenderSettings.ambientSkyColor = new Color(0.62f, 0.69f, 0.81f); RenderSettings.ambientEquatorColor = new Color(0.55f, 0.56f, 0.57f);
                break;
            case TimeOfDay.Kind.Evening: // golden hour: a strong, low, warm sun lights every wall that faces it
                // Dec 6 (lighting lane, Adi's roadmap item 3): warm sun, cool shade. The shade was a murky brown (road ~50 sRGB,
                // olive grass): a cleaner, brighter sky fill with more green than blue in it (blue-heavy fills went purple
                // under the warm sun and grade), a yellower and stronger sun (the orange one turned sunlit asphalt pink with
                // the blue fill), less orange fog (Look) and a little more exposure (Grade.At). Shade road ~65, blue-grey.
                sun.transform.rotation = Quaternion.Euler(PhotoSunElev(t, 13f), 70, 0); sun.color = new Color(1f, 0.80f, 0.504f); sun.intensity = 2.3f; ambGain = 1.25f; carSun = 1.98f;
                sky = new Color(0.33f, 0.376f, 0.432f); // the dusk dome: orange low down, blue above
                RenderSettings.ambientSkyColor = new Color(0.532f, 0.57f, 0.668f); RenderSettings.ambientEquatorColor = new Color(0.551f, 0.52f, 0.488f);
                RenderSettings.ambientGroundColor *= new Color(1f, 0.85f, 0.7f);
                break;
            case TimeOfDay.Kind.Night:   // the "sun" is the moon; the cars get the floodlights (Create)
                sun.transform.rotation = Quaternion.Euler(42, 20, 0); sun.color = new Color(0.62f, 0.72f, 1f); sun.intensity = 0.16f;
                sky = new Color(0.025f, 0.032f, 0.06f);
                RenderSettings.ambientSkyColor = new Color(0.06f, 0.07f, 0.11f); RenderSettings.ambientEquatorColor = new Color(0.16f, 0.15f, 0.14f);
                RenderSettings.ambientGroundColor = new Color(0.10f, 0.09f, 0.08f);
                break;
        }
        if (t != TimeOfDay.Kind.Night) // (identity unless a shot sets them)
        {
            sun.color = new Color(sun.color.r * TuneSun.x, sun.color.g * TuneSun.y, sun.color.b * TuneSun.z); sun.intensity *= TuneSun.w; carSun *= TuneSun.w;
            sky = new Color(sky.r * TuneSky.x, sky.g * TuneSky.y, sky.b * TuneSky.z); ambGain *= TuneSky.w;
            var ta = new Color(TuneAmb.x, TuneAmb.y, TuneAmb.z);
            RenderSettings.ambientSkyColor *= ta; RenderSettings.ambientEquatorColor *= ta;
        }
        // warm ground bounce under the blue sky (the cars' trilight ambient: sky above, bounce below)
        if (t != TimeOfDay.Kind.Night && t != TimeOfDay.Kind.Evening) RenderSettings.ambientGroundColor *= new Color(0.92f, 0.85f, 0.75f);
        if (t != TimeOfDay.Kind.Night && AmbK != 1f)
        {
            // sky fill against the sun (world bake and cars alike; DebugShots amb=)
            ambGain *= AmbK; float ck = Mathf.Pow(AmbK, 1f / 2.2f); // (the trilight colours are sRGB)
            RenderSettings.ambientSkyColor *= ck; RenderSettings.ambientEquatorColor *= ck; RenderSettings.ambientGroundColor *= ck;
        }
        SkyProbe(t == TimeOfDay.Kind.Night ? 0f : SkyDir, -sun.transform.forward);
        todSun = t == TimeOfDay.Kind.Night ? 0.5f : sun.intensity / 1.25f; // GameManager: car sun = 1.25 x CarSunShare
        CarSunK = carSun > 0f && sun.intensity > 0.01f ? carSun / sun.intensity : 1f;
        bool night = t == TimeOfDay.Kind.Night;
        // night keeps its tuned (non-linear) moon value: the floodlights do the work there
        LightBake.SetLight(night ? sun.color * sun.intensity : sun.color.linear * sun.intensity, sky, night, ambGain);
    }

    static Look dryLook; static bool haveLook;
    static Material skyInst; static Light sunLight; static float sunBase = -1f, shadowBase = 1f;
    public static Sky Current;                                         // the live sky (null before the first build)
    // CarEnv.cs (trackside reflection cubes) puts the cloud sphere round each of its bake points and back afterwards
    public static Transform CloudDome => Current != null ? Current.dome : null;
    public const float CloudFill = DomeFill;
    // 0..1: how much of the sun reaches the ground through the cloud (the cars' sun light follows this)
    public static float SunShare => (1f - 0.7f * Weather.Wetness) * todSun; // (0.55 left a hard sun under the rain deck)
    // the cars' sun relative to the world's (SunAt: carSun); GameManager drives LightBake.CarSun with CarSunShare
    public static float CarSunK { get; private set; } = 1f;
    public static float CarSunShare => SunShare * CarSunK;

    // Re-applies the sky, fog, clouds, sun and glare for a new weather without rebuilding the world, and re-renders
    // the cars' sky reflection once (a one-off, like at the build).
    internal static float lastRebakeWet = 0f; // the wetness the trackside cubes were last baked with (CarEnv sets it at the first bake)
    // reflections = false: the look only (grade, fog, sky, clouds, sun: uniforms), no probe render and no CarEnv rebake;
    // for the in-between steps of a weather change during a race (WeatherLive), so low-end phones do not hitch on each step.
    public static void SetWeather(float w) => SetWeather(w, true);
    public static void SetWeather(float w, bool reflections)
    {
        if (!haveLook) return;
        var k = Wetted(dryLook, w);
        Grade.Push(GradeFor(w));
        SkyAndFog(k);
        if (cloudMat != null) CloudParams(k);
        SunFor(w);
        var s = Current;
        if (s == null) return;
        s.glareMax = GlareMax(k, w); s.glareLast = -1f;
        if (!reflections) return;
        if (s.probeRef != null && s.probeRef.isActiveAndEnabled)
        {
            s.probe = s.probeRef; s.probeWait = 0;
            if (s.dome != null) { s.dome.position = s.probeRef.transform.position; s.dome.localScale = Vector3.one * (s.probeRef.farClipPlane * DomeFill); }
            s.probeId = s.probeRef.RenderProbe();
        }
        // the trackside cubes hold the old sky: bake them again (one per frame), but only if the wetness really changed
        if (Mathf.Abs(w - lastRebakeWet) > 0.01f) { lastRebakeWet = w; CarEnv.Rebake(); }
    }

    // ---------------------------------------------------------------- aerial perspective (Grade.cginc F2Haze)
    // Gentle by default (afternoon); stronger and warmer towards the sun in the morning and evening; none at night; thinner in rain
    // (the fog is already close then). Same for every circuit; parkland / forest circuits get a little more.
    // Colours are authored like the fog (the on-screen look before the grade) and pushed in linear.
    static Vector3 hazeSun = new Vector3(0.5f, 0.7f, 0.5f); static bool hazeForest;
    static void PushHaze(Look k)
    {
        hazeLook = k; haveHazeLook = true;
        float strength, sunW, height = 0.0035f;
        switch (tod)
        {
            case TimeOfDay.Kind.Morning: strength = 0.28f; sunW = 0.6f; height = 0.0028f; break; // low mist, cool gold
            case TimeOfDay.Kind.Evening: strength = 0.30f; sunW = 0.85f; height = 0.0030f; break;
            case TimeOfDay.Kind.Night:   strength = 0f;    sunW = 0f; break;
            default:                     strength = 0.30f; sunW = 0.35f; break; // (Dec 19: the "strong" 0.48 / 1/567 for a few hours, Adi: "too much", back to the light one) // (was 0.10: far woods kept their near green; 0.22 until Adi, Dec 19: "no haze in the background". Note: until Dec 19 every build stripped the fog variants (BuildScript), so these were never seen on screen)
        }
        float w = Weather.Wetness;
        strength *= (hazeForest ? 1.3f : 1f) * (1f - 0.5f * w) * Soft(2f) * LookAir.x; sunW *= 1f - w;
        var warm = new Color(Mathf.Min(k.fog.r * 1.10f, 1f), Mathf.Min(k.fog.g * 0.92f, 1f), Mathf.Min(k.fog.b * 0.70f, 1f), 1f);
        warm = Color.Lerp(warm, new Color(1f, 0.78f, 0.52f), tod == TimeOfDay.Kind.Evening ? 0.5f : 0.15f);
        var lin = Grade.FogKeep(warm).linear;
        Shader.SetGlobalVector("_F2HazeSun", new Vector4(hazeSun.x, hazeSun.y, hazeSun.z, sunW));
        Shader.SetGlobalVector("_F2HazeCol", new Vector4(lin.r, lin.g, lin.b, 1f));
        // density 1/1100 m: ~5 % at 400 m, ~10 % at 1 km on top of the linear fog (which only starts at ~350 m), so the
        // layers between 200 m and the horizon (stands, tree lines, far woods) separate by their tone
        if (filmAir) strength = Mathf.Max(strength, 0.25f); // (a film at night still gets its air)
        Shader.SetGlobalVector("_F2HazeP", new Vector4(Soft(1.5f) * LookAir.y / 850f * (filmAir ? FilmAirK : 1f), height, strength, 0f)); // (1/1100 until Dec 19)
    }

    // ---------------------------------------------------------------- the intro's map shot (PreRace.cs TourMap)
    // Adi, Dec 20: "slightly less haze" on the top-down shot of the whole lap, so more of the map shows; every other shot
    // as it was. From 1-3 km up the veil over the map is the linear fog (Grade.cginc F2Haze keeps 40 % of it from the
    // air); the haze layer is already gone there (its height falloff: density x0.5 or no haze at all changed nothing
    // measurable, Parkside). So the fog is pushed out x MapAirFog while that shot is on screen and put back exactly the frame
    // it ends (the unscaled values are kept, so a weather step in between keeps both right). Two calls a race, nothing per
    // frame, no shader change; at 1 it is today's fog to the bit. The reaches RealWorld reads from fogEndDistance once at
    // load are not touched, and the shot has no horizon (pitch 58-64 deg): nothing new comes into view, it is only clearer.
    const float MapAirFog = 1.7f;
    static float airFog = 1f, fogStart0, fogEnd0; static bool fogSet;
    static void SetFog(float start, float end)
    {
        fogStart0 = start; fogEnd0 = end; fogSet = true;
        RenderSettings.fogStartDistance = start * airFog; RenderSettings.fogEndDistance = end * airFog;
    }
    public static void MapAir(bool on)
    {
        float f = on ? MapAirFog : 1f;
        if (f == airFog) return;
        airFog = f;
        if (fogSet) { RenderSettings.fogStartDistance = fogStart0 * f; RenderSettings.fogEndDistance = fogEnd0 * f; }
    }

    // CarEnv.Bake: the cubes are baked while the pre-race film's camera may be high over the circuit; the haze and the fog
    // are put to the road's for the bake and back to the camera's after it
    static bool bakeAirOff; internal static void ShotBakeAirOff() { bakeAirOff = true; } // (DebugShots introbake= with bakeair=0: the old bake, for before / after pictures)
    public static void BakeAir(bool on)
    {
        if (bakeAirOff) return;
        float f = on ? 1f : airFog;
        if (fogSet) { RenderSettings.fogStartDistance = fogStart0 * f; RenderSettings.fogEndDistance = fogEnd0 * f; }
        if (Current != null && Current.hazeAlt > -900f) Shader.SetGlobalFloat(HazeAltId, on ? 1.1f : Current.hazeAlt);
    }

    static void SkyAndFog(Look k)
    {
        if (photoSky) PhotoParams(k, Weather.Wetness);
        else if (skyInst != null)
        {
            skyInst.SetFloat("_AtmosphereThickness", k.atmosphere); skyInst.SetFloat("_Exposure", k.exposure);
            skyInst.SetColor("_SkyTint", k.tint);
        }
        // (the fog and haze colours were tuned under the old tone curve: Grade.FogKeep gives the same colour on screen)
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = Grade.FogKeep(k.fog);
        SetFog(k.fogStart * Soft(0.75f) * LookAir.z, k.fogEnd * LookAir.w);
        var cam = Camera.main; if (cam != null && cam.clearFlags == CameraClearFlags.SolidColor) cam.backgroundColor = Grade.Apply(RenderSettings.fogColor); // no shader grades it
        PushHaze(k);
    }

    static void SunFor(float w)
    {
        if (sunLight == null) return;
        if (sunBase < 0f) { sunBase = sunLight.intensity; shadowBase = sunLight.shadowStrength; }
        sunLight.intensity = sunBase * (1f - 0.7f * w);
        sunLight.shadowStrength = shadowBase * (1f - 0.85f * w);       // overcast: soft, faint shadows (the road's mask: Road.cginc)
    }

    static void CloudParams(Look k)
    {
        float c = k.cover;
        cloudMat.SetFloat("_Cover", c);
        cloudMat.SetFloat("_Scale", k.deck);
        cloudMat.SetFloat("_Haze", Mathf.Min(k.haze * LookSky.z, 1f));
        cloudMat.SetFloat("_HazeHeight", (tod == TimeOfDay.Kind.Evening ? 0.3f : 0.2f) * Soft(1.45f) * LookSky.w); // covers the procedural sky's over-cyan (evening: yellow) bottom degrees
        cloudMat.SetColor("_LitCol", Color.Lerp(new Color(1f, 0.99f, 0.96f), new Color(0.90f, 0.91f, 0.92f), c * c) * cloudLit * (1f - 0.3f * Weather.Wetness));
        // fair-weather cumulus have light, sky-lit blue-grey bases; only a closing (rain) deck goes dark grey
        cloudMat.SetColor("_ShadeCol", Color.Lerp(new Color(0.74f, 0.78f, 0.86f), new Color(0.44f, 0.47f, 0.52f), c) * cloudShade * (1f - 0.2f * Weather.Wetness));
        cloudMat.SetColor("_SunCol", new Color(1f, 0.95f, 0.85f) * cloudSun * (1f - 0.5f * c));
        cloudMat.SetVector("_Wind", new Vector4(0.030f, 0.012f, 0.050f, 0.020f) * ((0.7f + 0.6f * c) * k.wind));
        // photo sky: its own clouds in the dry (the dome keeps only the haze band, no cloud reads); the rain deck
        // closes over it from damp on
        cloudMat.SetFloat("_CloudOn", photoSky ? PhotoCloudOn(Weather.Wetness) : 1f);
    }

    // ---------------------------------------------------------------- photo sky (SkyPhoto.shader; Docs/ASSETS.md)
    // Real CC0 sky panoramas (Poly Haven, Resources/Photo, Tools/Photo/make_photos.py), each turned so its sun sits
    // where the world's sun is:
    //   afternoon  sky_day         kloofendal_48d_partly_cloudy_puresky (8K), sun 47.9 deg (the world's is 48)
    //   morning    sky_morning_hq  autumn_field_puresky, clear and hazy, sun 29 deg (the world's sun moves 24 -> 29)
    //   evening    sky_evening_hq  kloppenheim_06_puresky, golden-hour cumulus, sun 8 deg (the world's 13 -> 8)
    //   wet        sky_overcast    overcast_soil_puresky, a closed grey deck, no sun (any time but night)
    // Night keeps the procedural sky; damp keeps the dry photo with the cloud dome's broken deck over it. Missing
    // texture or shader, or NoPhotoSky: the procedural sky as before (and the world's sun where it was). The skybox is
    // what the reflection probe and CarEnv's cubes render, so the cars mirror these clouds too.
    public static bool NoPhotoSky;                     // A/B and shots (DebugShots sets it before a build)
    static bool photoSky; static string photoName; static Vector3 photoSun;
    public static bool PhotoSky => photoSky;
    static string DryPhoto(TimeOfDay.Kind t) => t == TimeOfDay.Kind.Afternoon ? "sky_day" : t == TimeOfDay.Kind.Morning ? "sky_morning_hq" : t == TimeOfDay.Kind.Evening ? "sky_evening_hq" : null;
    static bool HasDryPhoto(TimeOfDay.Kind t)
    {
        string n = DryPhoto(t);
        return !NoPhotoSky && n != null && EnvTex.PhotoTex(n) != null && Resources.Load<Shader>("SkyPhoto") != null;
    }
    // the world sun's elevation for a time of day: the photo's own sun when that photo sky will be used
    static float PhotoSunElev(TimeOfDay.Kind t, float procedural)
    {
        if (!HasDryPhoto(t)) return procedural;
        return t == TimeOfDay.Kind.Morning ? 29f : t == TimeOfDay.Kind.Evening ? 8f : procedural;
    }
    static string PhotoFor(float w)
    {
        if (w > 0.75f && EnvTex.PhotoTex("sky_overcast") != null) return "sky_overcast";
        return DryPhoto(tod);
    }
    static readonly string[] PhotoSkies = { "sky_day", "sky_morning_hq", "sky_evening_hq", "sky_overcast" };
    static Material PhotoSkyMaterial(Light sun)
    {
        // a new session: free the panoramas it will not show (4-7.5 MB each); the overcast one loads when it rains
        string keep = NoPhotoSky ? null : DryPhoto(tod);
        foreach (var n in PhotoSkies) if (n != keep) EnvTex.UnloadPhotoTex(n);
        if (sun == null || !HasDryPhoto(tod)) return null;
        var sh = Resources.Load<Shader>("SkyPhoto");
        if (!sh.isSupported) return null;
        photoSun = -sun.transform.forward;
        var m = new Material(sh);
        photoName = null;
        return m;
    }
    // which panorama (dry / overcast), and the circuit's look on top of it; rain greys and darkens it
    static void PhotoParams(Look k, float w)
    {
        if (skyInst == null) return;
        string want = PhotoFor(w);
        if (want != photoName)
        {
            var tex = EnvTex.PhotoTex(want);
            if (tex != null) { skyInst.mainTexture = tex; photoName = want; }
            // (the overcast deck has no sun: its brightest part simply faces the world sun)
            skyInst.SetFloat("_SunAz", Mathf.Atan2(photoSun.z, photoSun.x));
        }
        bool overcast = photoName == "sky_overcast", day = photoName == "sky_day";
        // the photo's own colour (graded offline): the circuit tint is NOT applied (shots, 20 Nov: Parkside's warm tint
        // turned the cyan-white glow round the sun lime green, 226,245,211); the day sky keeps half the circuit's exposure
        Vector4 t = Vector4.one; float ex = 1f;
        if (day && w < 0.75f) ex = Mathf.Lerp(1f, k.exposure / 2f, 0.5f) * Soft(0.96f) * LookSky.y;
        if (overcast) ex = tod == TimeOfDay.Kind.Evening ? 0.55f : tod == TimeOfDay.Kind.Morning ? 0.85f : 0.95f;
        skyInst.SetVector("_Tint", t);                  // (a vector: no sRGB conversion of a multiplier)
        skyInst.SetFloat("_Exposure", ex);
        skyInst.SetFloat("_Grey", overcast ? 0.2f : Mathf.Clamp01(0.8f * w + (day ? Soft(1.34f) - 1f + LookSky.x : 0f)));
    }
    // the cloud dome's deck over the photo: none in the dry and under the overcast panorama, the broken deck when damp
    static float PhotoCloudOn(float w) => photoName == "sky_overcast" ? 0f : Mathf.Clamp01((w - 0.05f) * 2.5f);

    // ---------------------------------------------------------------- setup
    static Texture2D noiseTex, glareTex;
    static Mesh domeMesh, quadMesh;
    static Material cloudMat, glareMat;
    static int glareColorId; static float glareScale = 1f; static bool glareTinted;

    // Skybox, fog and the sun (call at the top of the world build, before anything is fogged or baked).
    public static Look Setup(Track t, bool street, Light sun)
    {
        tod = TimeOfDay.For(street); TimeOfDay.Current = tod; TimeOfDay.BuiltStreet = street;
        hazeForest = t.def != null && t.def.forest > 0.6; // parkland / woods: a little more haze
        dryLook = AtTime(For(t, street), tod); haveLook = true;
        if (sun != null) SunAt(sun, tod); // before the road reads the sun colour and the bake reads its direction
        dryGrade = Grade.At(Grade.For(t.def != null ? t.def.id : ""), tod);
        if (tod != TimeOfDay.Kind.Night) // (identity unless a shot sets it)
        { dryGrade.tint = Vector3.Scale(dryGrade.tint, new Vector3(TuneGrade.x, TuneGrade.y, TuneGrade.z)); dryGrade.exposure *= TuneGrade.w; }
        Grade.Push(GradeFor(Weather.Wetness));
        // fog is authored as the colour it should have ON SCREEN; the grade (exposure x warm tint) would push a pale
        // fog into the tone shoulder and turn the horizon cream, so divide it out for the clear-sky times of day
        if (tod != TimeOfDay.Kind.Night && tod != TimeOfDay.Kind.Evening)
        {
            float e = dryGrade.exposure * Grade.BaseExposure;
            dryLook.fog = new Color(Mathf.Min(dryLook.fog.r / (dryGrade.tint.x * e), 0.75f), Mathf.Min(dryLook.fog.g / (dryGrade.tint.y * e), 0.8f), Mathf.Min(dryLook.fog.b / (dryGrade.tint.z * e), 0.85f), 1f);
        }
        else if (tod == TimeOfDay.Kind.Evening)
        {
            // evening: the peach horizon would clip to white under the grade's exposure; divide it out in linear
            float e = dryGrade.exposure * Grade.BaseExposure; var f = dryLook.fog.linear;
            dryLook.fog = new Color(Mathf.Min(f.r / (dryGrade.tint.x * e), 1f), Mathf.Min(f.g / (dryGrade.tint.y * e), 1f), Mathf.Min(f.b / (dryGrade.tint.z * e), 1f), 1f).gamma;
        }
        if (sun != null) hazeSun = -sun.transform.forward;
        var k = Wetted(dryLook, Weather.Wetness);
        sunLight = sun; sunBase = -1f; // dimmed in Create, after the road has read the dry sun colour and the bake is done
        photoSky = false;
        var photo = PhotoSkyMaterial(sun);
        var skyMat = photo != null ? null : Resources.Load<Material>("Sky");
        if (photo != null)
        {
            photoSky = true; RenderSettings.skybox = photo; skyInst = photo;
            PhotoParams(k, Weather.Wetness);
        }
        else if (skyMat != null)
        {
            skyMat = new Material(skyMat);
            skyMat.SetFloat("_SunSize", tod == TimeOfDay.Kind.Night ? 0.018f : 0.035f); skyMat.SetFloat("_SunSizeConvergence", 6f); // night: a small moon
            skyMat.SetFloat("_AtmosphereThickness", k.atmosphere); skyMat.SetFloat("_Exposure", k.exposure);
            skyMat.SetColor("_SkyTint", k.tint); skyMat.SetColor("_GroundColor", new Color(0.38f, 0.42f, 0.36f));
            RenderSettings.skybox = skyMat; skyInst = skyMat;
        }
        // the cloud shader paints the horizon in exactly this colour, so sky and fogged hills always meet
        // (the fog and haze colours were tuned under the old tone curve: Grade.FogKeep gives the same colour on screen)
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = Grade.FogKeep(k.fog);
        SetFog(k.fogStart * Soft(0.75f) * LookAir.z, k.fogEnd * LookAir.w);
        PushHaze(k);
        if (sun != null) RenderSettings.sun = sun; // the skybox's sun disk follows the world sun, not the cars' one
        return k;
    }

    // Cloud sphere + sun glare, created under root once the world is built (after static batching and the light
    // bake, which must not see them). Then renders the sky reflection probe once, clouds included.
    public static Sky Create(Transform root, Look k, Vector3 sunDir, ReflectionProbe probe)
    {
        var go = new GameObject("Sky"); go.transform.SetParent(root, false);
        var sky = go.AddComponent<Sky>();
        sky.sunDir = sunDir.normalized;

        var cs = Resources.Load<Shader>("Clouds");
        if (cs != null && cs.isSupported)
        {
            if (noiseTex == null) noiseTex = CloudNoise();
            if (domeMesh == null) domeMesh = Dome();
            if (domeBand == null) domeBand = DomeBand();
            if (cloudMat == null) cloudMat = new Material(cs) { mainTexture = noiseTex };
            CloudParams(k);
            cloudMat.SetVector("_SunDir", new Vector4(sky.sunDir.x, sky.sunDir.y, sky.sunDir.z, 0));
            var dome = new GameObject("Clouds"); dome.layer = Layer;
            dome.transform.SetParent(go.transform, false);
            dome.AddComponent<MeshFilter>().sharedMesh = domeMesh;
            sky.dome = dome.transform;
            sky.domeFilter = dome.GetComponent<MeshFilter>();
            Plain(dome.AddComponent<MeshRenderer>(), cloudMat);
        }
        // else: no clouds; the procedural skybox and fog still look as before

        if (glareMat == null) glareMat = GlareMaterial();
        if (glareMat != null)
        {
            if (quadMesh == null) quadMesh = Quad();
            var q = new GameObject("SunGlare"); q.transform.SetParent(go.transform, false); // Default layer: not in the reflections
            q.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            sky.glare = q.AddComponent<MeshRenderer>();
            Plain(sky.glare, glareMat);
            sky.glareMax = GlareMax(k, Weather.Wetness); // a cloudy sky diffuses the sun; none in the rain
            sky.glare.enabled = false;
        }
        LensFlare.Create(go.transform, sky.sunDir); // one extra draw call; Ultra only (LensFlare.cs: UltraLook.Live)
        sky.probe = probe; sky.probeRef = probe; Current = sky;
        TimeOfDay.BuiltRoot = root.gameObject;
        if (tod == TimeOfDay.Kind.Night)
        {
            // the cars are lit by the floodlights (white, from above), not by the moon
            if (LightBake.CarSun != null) LightBake.CarSun.color = new Color(1f, 0.95f, 0.88f);
            // no baked floodlights on this phone: lift the ambient so the circuit can still be seen
            if (!LightBake.Active) { RenderSettings.ambientSkyColor = new Color(0.25f, 0.26f, 0.3f); RenderSettings.ambientEquatorColor = new Color(0.3f, 0.29f, 0.27f); }
        }
        SunFor(Weather.Wetness);
        if (probe != null)
        {
            if (sky.dome != null)
            {
                sky.dome.position = probe.transform.position;
                sky.dome.localScale = Vector3.one * (probe.farClipPlane * DomeFill);
            }
            sky.probeId = probe.RenderProbe();
        }
        return sky;
    }

    static void Plain(MeshRenderer r, Material m)
    {
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    // own shader; else the legacy additive particle shader (if it is in the build); else the project's
    // Unlit/Transparent "Shadow" material (alpha-blended white glow, can only be switched on and off)
    static Material GlareMaterial()
    {
        if (glareTex == null) glareTex = GlareTexture();
        var s = Resources.Load<Shader>("SunGlare");
        if (s != null && s.isSupported) { glareColorId = Shader.PropertyToID("_Color"); glareTinted = true; glareScale = 1f; return new Material(s) { mainTexture = glareTex }; }
        s = Shader.Find("Legacy Shaders/Particles/Additive");
        if (s != null && s.isSupported) { glareColorId = Shader.PropertyToID("_TintColor"); glareTinted = true; glareScale = 0.5f; return new Material(s) { mainTexture = glareTex }; }
        var sm = Resources.Load<Material>("Shadow");
        if (sm != null) { glareTinted = false; return new Material(sm) { mainTexture = glareTex }; }
        return null;
    }

    // ---------------------------------------------------------------- per frame
    public static bool NoGlare; // Low graphics level (GameManagerPerf.cs): the additive glare quad is not drawn
    static Mesh domeBand; static readonly int CloudOnId = Shader.PropertyToID("_CloudOn"); MeshFilter domeFilter;
    Transform dome; MeshRenderer glare; Vector3 sunDir; float glareMax, glareLast = -1f;
    Camera cam; ReflectionProbe probe, probeRef; int probeId, probeWait;
    const float DomeFill = 0.9f;     // sphere radius / far clip (its flat facets stay inside the far plane)
    const float GlareFill = 0.8f;    // glare distance / far clip
    // radians: a glow ~50 degrees across; the sun stands 48 degrees up, above the top of a 62-degree view in normal
    // driving, so mostly the halo's lower part shows, hanging into the top of the screen
    const float GlareHalfAngle = 0.45f;

    static readonly int HazeAltId = Shader.PropertyToID("_F2HazeAlt"); float hazeAlt = -999f;
    // Story films (Adi, Dec 19: the people in the pit "feel very sharp"): while a film plays the haze is denser
    // (FilmAirK x the density, the same shader and the same per-vertex work: zero cost), so the characters at 3-6 m take
    // ~2-4 % of the haze colour and the garage behind them ~10-30 %, which softens them and separates the depth.
    public static void ShotFilmAir(float k) { if (k >= 0f) FilmAirK = k; } // (DebugShots filmair=)
    static float FilmAirK = 6.7f; static bool filmAir; static Look hazeLook; static bool haveHazeLook;
    public static void FilmAir(bool on) { if (filmAir == on) return; filmAir = on; if (haveHazeLook) PushHaze(hazeLook); }
    void LateUpdate()
    {
        // until the probe has captured the sky, the cloud sphere stays round the probe
        if (probe != null)
        {
            if (probe.IsFinishedRendering(probeId) || ++probeWait > 30) probe = null;
            else return;
        }
        if (cam == null || !cam.isActiveAndEnabled) { cam = Camera.main; if (cam == null) return; }
        var ct = cam.transform; var pos = ct.position; float far = cam.farClipPlane; // far changes with the graphics level
        // camera height over its ground for the haze (Grade.cginc F2Haze: thinner from the air); set only when it moves
        float alt = pos.y - Mathf.Max(WorldBuilder.H(pos.x, pos.z), RealWorld.FinalGround(pos.x, pos.z));
        if (Mathf.Abs(alt - hazeAlt) > 0.5f) { hazeAlt = alt; Shader.SetGlobalFloat(HazeAltId, alt); }
        if (dome != null)
        {
            dome.position = pos;
            if (domeFilter != null && cloudMat != null) // dry photo sky: only the haze band is drawn (DomeBand)
            {
                var want = cloudMat.GetFloat(CloudOnId) > 0.001f || domeBand == null ? domeMesh : domeBand;
                if (domeFilter.sharedMesh != want) domeFilter.sharedMesh = want;
            }
            float r = far * DomeFill;
            if (Mathf.Abs(dome.localScale.x - r) > 0.5f) dome.localScale = new Vector3(r, r, r);
        }
        if (glare == null) return;

        // glare strength: full when the sun is inside the view, fading as it moves out past the edges (the halo still
        // reaches in while the sun is just off-screen), zero behind
        float gd = far * GlareFill;
        var at = pos + sunDir * gd;
        var vp = cam.WorldToViewportPoint(at);
        float vis = 0f;
        if (vp.z > 0f)
        {
            float e = Mathf.Min(Mathf.Min(vp.x, 1f - vp.x), Mathf.Min(vp.y, 1f - vp.y));
            vis = Mathf.Clamp01((e + 0.35f) / 0.45f); vis = vis * vis * (3f - 2f * vis);
            vis *= 0.6f + 0.4f * Mathf.Clamp01(Vector3.Dot(ct.forward, sunDir)); // brighter looking straight at it
        }
        bool on = !NoGlare && vis > 0.01f && glareMax > 0.001f && (glareTinted || vis > 0.35f);
        if (glare.enabled != on) glare.enabled = on;
        if (!on) return;
        var gt = glare.transform;
        gt.SetPositionAndRotation(at, ct.rotation);
        float size = gd * GlareHalfAngle;
        gt.localScale = new Vector3(size, size, size);
        float k = vis * glareMax;
        if (glareTinted && Mathf.Abs(k - glareLast) > 0.003f)
        {
            glareLast = k;
            float s = glareScale; // the legacy particle shader doubles colour and alpha
            glareMat.SetColor(glareColorId, new Color(s, 0.9f * s, 0.75f * s, k * s));
        }
    }

    // ---------------------------------------------------------------- generated assets (made once per run)
    // Hash, Fbm: shared, byte-identical copies in ProcNoise.cs (using static ProcNoise)

    // 256x256 cloud density in alpha: lightly warped fbm puffs; R: a smooth broad field for the rain deck (Clouds.shader);
    // stretched to the full 0..1 range so the shader's cover threshold means the same for every seed
    static Texture2D CloudNoise()
    {
        const int N = 256;
        var val = new float[N * N]; var deck = new float[N * N]; float lo = 1e9f, hi = -1e9f, dlo = 1e9f, dhi = -1e9f;
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float u = (float)x / N, v = (float)y / N;
            // puffs: a light warp only (0.25 made swirls), smaller cells (6, was 4), a soft lumpy octave on top (the old
            // ridged 1-|2f-1| term drew streaks)
            float wx = Fbm(u, v, 3, 2, 101) - 0.5f, wy = Fbm(u, v, 3, 2, 203) - 0.5f;
            float n = Fbm(u + wx * 0.08f, v + wy * 0.08f, 6, 5, 7) * 0.8f + Fbm(u, v, 12, 2, 55) * 0.2f;
            val[y * N + x] = n; if (n < lo) lo = n; if (n > hi) hi = n;
            deck[y * N + x] = Fbm(u, v, 2, 3, 301); // the rain deck: broad, smooth, no warp
        }
        // trim the extreme tails a little so the range is well used
        float span = hi - lo; lo += span * 0.04f; hi -= span * 0.04f;
        for (int i = 0; i < deck.Length; i++) { if (deck[i] < dlo) dlo = deck[i]; if (deck[i] > dhi) dhi = deck[i]; }
        var px = new Color32[N * N];
        for (int i = 0; i < px.Length; i++)
        {
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt((val[i] - lo) / (hi - lo) * 255f), 0, 255);
            byte r = (byte)Mathf.Clamp(Mathf.RoundToInt((deck[i] - dlo) / Mathf.Max(dhi - dlo, 1e-4f) * 255f), 0, 255);
            px[i] = new Color32(r, 255, 255, b);
        }
        var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "CloudNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 0 };
        t.SetPixels32(px); t.Apply(true, true);
        return t;
    }

    // radial glow: a bright core and a soft halo that falls off quickly, zero at the quad's edge
    static Texture2D GlareTexture()
    {
        const int N = 64;
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
            float g = 0f;
            if (r < 1f) { float f = 1f - r; g = 0.6f * Mathf.Exp(-r * r * 40f) + 0.4f * f * f * f; } // tight halo: no milky veil
            px[y * N + x] = new Color32(255, 255, 255, (byte)Mathf.Clamp(Mathf.RoundToInt(g * 255f), 0, 255));
        }
        var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "SunGlare", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        t.SetPixels32(px); t.Apply(true, true);
        return t;
    }

    // unit sphere (16 x 8 facets); the cloud shader takes the exact view direction per pixel, so a coarse one is enough
    static Mesh Dome()
    {
        const int Seg = 16, Rings = 8;
        var v = new Vector3[(Seg + 1) * (Rings + 1)];
        for (int r = 0; r <= Rings; r++)
        {
            float lat = Mathf.PI * r / Rings - Mathf.PI / 2, cl = Mathf.Cos(lat), sl = Mathf.Sin(lat);
            for (int a = 0; a <= Seg; a++)
            {
                float lon = Mathf.PI * 2 * a / Seg;
                v[r * (Seg + 1) + a] = new Vector3(Mathf.Cos(lon) * cl, sl, Mathf.Sin(lon) * cl);
            }
        }
        var tri = new int[Seg * Rings * 6]; int n = 0;
        for (int r = 0; r < Rings; r++) for (int a = 0; a < Seg; a++)
        {
            int i0 = r * (Seg + 1) + a, i1 = i0 + 1, i2 = i0 + Seg + 1, i3 = i2 + 1;
            tri[n++] = i0; tri[n++] = i2; tri[n++] = i1; tri[n++] = i1; tri[n++] = i2; tri[n++] = i3;
        }
        var m = new Mesh { name = "SkyDome" };
        m.vertices = v; m.triangles = tri;
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        return m;
    }

    // Haze-only dome (photo sky in the dry: _CloudOn 0): Clouds.shader outputs nothing above the haze height (<= 0.3), so the
    // blended pass only needs the band round the horizon, not the whole sphere (a full-screen blended overdraw saved).
    // From 30 degrees below the horizon to sin(lat) 0.4 (facets only bulge outwards in height, so the band covers it).
    static Mesh DomeBand()
    {
        const int Seg = 16, Rings = 3;
        float lo = -Mathf.PI / 6, hi = Mathf.Asin(0.4f);
        var v = new Vector3[(Seg + 1) * (Rings + 1)];
        for (int r = 0; r <= Rings; r++)
        {
            float lat = Mathf.Lerp(lo, hi, (float)r / Rings), cl = Mathf.Cos(lat), sl = Mathf.Sin(lat);
            for (int a = 0; a <= Seg; a++)
            {
                float lon = Mathf.PI * 2 * a / Seg;
                v[r * (Seg + 1) + a] = new Vector3(Mathf.Cos(lon) * cl, sl, Mathf.Sin(lon) * cl);
            }
        }
        var tri = new int[Seg * Rings * 6]; int n = 0;
        for (int r = 0; r < Rings; r++) for (int a = 0; a < Seg; a++)
        {
            int i0 = r * (Seg + 1) + a, i1 = i0 + 1, i2 = i0 + Seg + 1, i3 = i2 + 1;
            tri[n++] = i0; tri[n++] = i2; tri[n++] = i1; tri[n++] = i1; tri[n++] = i2; tri[n++] = i3;
        }
        var m = new Mesh { name = "SkyDomeBand" };
        m.vertices = v; m.triangles = tri;
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        return m;
    }

    static Mesh Quad()
    {
        var m = new Mesh { name = "GlareQuad" };
        m.vertices = new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) };
        m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        m.RecalculateBounds();
        return m;
    }
}
