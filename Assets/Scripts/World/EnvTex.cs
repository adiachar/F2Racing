// EnvTex.cs — the scenery's surface textures, painted procedurally at load; where a CC0 photo is present in
// Resources/Textures (asphalt, grass, gravel, concrete, bark; for buildings plaster, brick, rooftiles, panels, cladding,
// corrugated, shutter; see CREDITS.txt) its real structure is used instead of / on top of the
// procedural detail (LoadPhoto), tinted to the circuit's palette. Missing photo = procedural fallback.
// All tile seamlessly and carry full mip chains; sizes are powers of two so they compress and filter cleanly.
//   GroundDetail  256  grass (blades, clover, tips) or, for sandy / paved circuits, fine sand and grit; mean colour = the
//                      circuit's ground albedo, so Environment's palettes still decide the look. 4.5 m per tile.
//   Macro         256  linear data: R brightness drift, G dry patches, B clumps (gravel ruts appear where B is high);
//                      read again at ~100 m per tile, turned, so the detail tile never shows a repeat.
//   Gravel        256  rounded pale stones of mixed size with dark gaps. 2.5 m per tile.
//   Turf          128  astroturf: fibre grain, two-tone painted bands, thin white edge lines.
//   Paving        256  light concrete slabs with joints and stains (street-circuit pavements).
//   Stone         256  coursed stone / concrete blocks (retaining walls).
//   RoadDetail    512  R8 linear, Road.shader HQ fine grain (1.6 m per tile), hand-made mips that fade it to neutral.
//   RoadMacro     256  linear data for Road.shader (48 m across x 192 m along): tone drift, mottle, resurfaced patches.
//   Facade        128  one window bay of a plastered town house: frame, sky-lit glass, sill, lintel shadow.
//   Foliage  1024x512  alpha-tested tree cards, a 4 x 2 atlas: spruce, round park tree, umbrella pine, palm, spreading
//                      oak, poplar and two forest-edge groves. Crowns are hundreds of small leaf clusters shaded as
//                      lobes of a volume (dark interior, light top and rim, sky holes at the edge). Colour is dilated into
//                      the cut-out areas and the mip chain keeps each card's coverage, so trees do not thin out or get
//                      dark fringes in the distance.
using UnityEngine;
using static ProcNoise;

public static class EnvTex
{
    // ---------------------------------------------------------------- noise (tileable over 0..1)
    // Hash: shared, byte-identical copies in ProcNoise.cs (using static ProcNoise)
    static float VN(float u, float v, int c, int s)
    {
        float fx = u * c, fy = v * c; int i = Mathf.FloorToInt(fx), j = Mathf.FloorToInt(fy);
        float a = fx - i, b = fy - j; a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b);
        int i0 = ((i % c) + c) % c, j0 = ((j % c) + c) % c, i1 = (i0 + 1) % c, j1 = (j0 + 1) % c;
        return Mathf.Lerp(Mathf.Lerp(Hash(i0, j0, s), Hash(i1, j0, s), a), Mathf.Lerp(Hash(i0, j1, s), Hash(i1, j1, s), a), b);
    }
    static float Fbm(float u, float v, int c, int oct, int s)
    {
        float sum = 0, amp = 1, norm = 0;
        for (int o = 0; o < oct; o++) { sum += amp * VN(u, v, c, s + o * 7); norm += amp; amp *= 0.5f; c *= 2; }
        return sum / norm;
    }
    static byte B(float v) => (byte)Mathf.Clamp(v * 255f + 0.5f, 0, 255);
    // linear albedo -> sRGB byte (textures are sRGB; the project renders in linear space)
    static byte S(float lin) => B(Mathf.Pow(Mathf.Clamp01(lin), 1f / 2.2f));

    static Texture2D Make(int w, int h, Color32[] px, bool linear = false, int aniso = 4)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = aniso };
        t.SetPixels32(px); t.Apply(true, true);
        return t;
    }
    // per-pixel colour in linear albedo, then scaled so the tile's mean is exactly "mean" (keeps circuit palettes)
    // alpha: optional linear data in A (else 255)
    static Texture2D Albedo(int w, int h, Color mean, System.Func<float, float, int, int, Color> f, int aniso = 4, System.Func<float, float, int, int, float> alpha = null)
    {
        // load time: the per-pixel functions are pure math (noise, photo arrays; no Unity API), so the rows run in
        // parallel; the mean is still summed in pixel order, so the texture is bit-identical to the serial loop
        var c = new Color[w * h]; double sr = 0, sg = 0, sb = 0;
        FormulaSim.Par.For(0, h, y => { for (int x = 0; x < w; x++) c[y * w + x] = f((float)x / w, (float)y / h, x, y); });
        for (int i = 0; i < c.Length; i++) { var k = c[i]; sr += k.r; sg += k.g; sb += k.b; }
        float n = w * h, kr = mean.r / Mathf.Max(1e-4f, (float)(sr / n)), kg = mean.g / Mathf.Max(1e-4f, (float)(sg / n)), kb = mean.b / Mathf.Max(1e-4f, (float)(sb / n));
        var px = new Color32[w * h];
        FormulaSim.Par.For(0, h, y =>
        {
            for (int x = 0, i = y * w; x < w; x++, i++)
            {
                byte a = 255;
                if (alpha != null) a = B(alpha((float)x / w, (float)y / h, x, y));
                px[i] = new Color32(S(c[i].r * kr), S(c[i].g * kg), S(c[i].b * kb), a);
            }
        });
        return Make(w, h, px, false, aniso);
    }


    // ---------------------------------------------------------------- photo-scanned CC0 textures (Resources/Textures/*.bytes, see CREDITS.txt)
    // JPEG data in .bytes files: decoded here with ImageConversion.LoadImage, so the pixels are CPU-readable with no
    // import settings. Anything missing returns null and the procedural texture below is used instead. The photos are
    // never shown raw: each is turned into "relative to its own mean" detail, so the circuit's palette still decides
    // the colour and only the real-world structure (stones, blades, grain) is added.
    public sealed class Photo
    {
        public int W, H; public Color[] lin; public Color mean; public float[] rel; // rel: luminance / mean luminance
        public Color At(int x, int y) => lin[((y % H + H) % H) * W + ((x % W + W) % W)];
        public float L(int x, int y) => rel[((y % H + H) % H) * W + ((x % W + W) % W)];
        // bilinear, wrapping, u / v in tiles
        public float L(float u, float v)
        {
            float fx = u * W - 0.5f, fy = v * H - 0.5f; int x = Mathf.FloorToInt(fx), y = Mathf.FloorToInt(fy); float tx = fx - x, ty = fy - y;
            return Mathf.Lerp(Mathf.Lerp(L(x, y), L(x + 1, y), tx), Mathf.Lerp(L(x, y + 1), L(x + 1, y + 1), tx), ty);
        }
        // colour relative to the mean colour, chroma softened by "chroma" (0 = grey detail only)
        public Color Rel(int x, int y, float chroma)
        {
            var c = At(x, y); float l = rel[((y % H + H) % H) * W + ((x % W + W) % W)];
            float rr = c.r / Mathf.Max(1e-4f, mean.r), rg = c.g / Mathf.Max(1e-4f, mean.g), rb = c.b / Mathf.Max(1e-4f, mean.b);
            return new Color(l * (1f + (rr / l - 1f) * chroma), l * (1f + (rg / l - 1f) * chroma), l * (1f + (rb / l - 1f) * chroma));
        }
    }
    static readonly System.Collections.Generic.Dictionary<string, Photo> photos = new System.Collections.Generic.Dictionary<string, Photo>();
    // lumOnly: only the relative luminance (rel) is kept, no colour array (4 bytes a texel instead of 20: the 1024 road
    // photos would otherwise add ~40 MB of managed heap at load); At / Rel must not be used on such a photo
    public static Photo LoadPhoto(string name, bool lumOnly = false)
    {
        Photo p;
        if (photos.TryGetValue(name, out p)) return p;
        photos[name] = null;
        try
        {
            var ta = Resources.Load<TextAsset>("Textures/" + name);
            if (ta == null) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            if (!ImageConversion.LoadImage(t, ta.bytes, false)) { Object.Destroy(t); return null; }
            var px = t.GetPixels32(); p = new Photo { W = t.width, H = t.height };
            Object.Destroy(t);
            var lut = new float[256]; for (int i = 0; i < 256; i++) lut[i] = Mathf.Pow(i / 255f, 2.2f);
            if (!lumOnly) p.lin = new Color[px.Length];
            p.rel = new float[px.Length];
            double sr = 0, sg = 0, sb = 0;
            for (int i = 0; i < px.Length; i++)
            {
                float r = lut[px[i].r], g = lut[px[i].g], b = lut[px[i].b];
                if (!lumOnly) p.lin[i] = new Color(r, g, b);
                p.rel[i] = 0.299f * r + 0.587f * g + 0.114f * b;
                sr += r; sg += g; sb += b;
            }
            float n = px.Length; p.mean = new Color((float)(sr / n), (float)(sg / n), (float)(sb / n));
            float ml = Mathf.Max(1e-4f, 0.299f * p.mean.r + 0.587f * p.mean.g + 0.114f * p.mean.b);
            for (int i = 0; i < px.Length; i++) p.rel[i] = Mathf.Clamp(p.rel[i] / ml, 0.05f, 4f);
            return photos[name] = p;
        }
        catch (System.Exception) { return null; }
    }

    // ---------------------------------------------------------------- imported photo textures (Resources/Photo)
    // GPU textures imported by the build (Editor/F2TextureImport.cs: ASTC 6x6 / 4x4 on Android, mips, aniso), made
    // offline by Tools/Photo/make_photos.py from CC0 scans (Docs/ASSETS.md). Not CPU-readable: their linear mean colour
    // comes from Resources/Photo/means.txt, so a shader can scale them to a circuit's palette (gain = palette / mean).
    // Missing file or mean = null / false: the caller keeps its procedural texture (EnvTex below), nothing else changes.
    static readonly System.Collections.Generic.Dictionary<string, Texture2D> photoTex = new System.Collections.Generic.Dictionary<string, Texture2D>();
    static System.Collections.Generic.Dictionary<string, Color> photoMeans;
    public static bool NoPhotos; // shot / A-B switch: true = the procedural textures only (as before the photo round)
    public static Texture2D PhotoTex(string name)
    {
        if (NoPhotos) return null;
        Texture2D t;
        if (photoTex.TryGetValue(name, out t)) return t;
        try { t = Resources.Load<Texture2D>("Photo/" + name); } catch (System.Exception) { t = null; }
        photoTex[name] = t;
        return t;
    }
    // drop an imported photo from memory (the next PhotoTex loads it again): skies the session does not use
    public static void UnloadPhotoTex(string name)
    {
        Texture2D t;
        if (photoTex.TryGetValue(name, out t) && t != null) Resources.UnloadAsset(t);
        photoTex.Remove(name);
    }
    public static bool PhotoMean(string name, out Color mean)
    {
        mean = Color.gray;
        if (photoMeans == null)
        {
            photoMeans = new System.Collections.Generic.Dictionary<string, Color>();
            var ta = Resources.Load<TextAsset>("Photo/means");
            if (ta != null)
                foreach (var line in ta.text.Split('\n'))
                {
                    var p = line.Trim().Split(' ');
                    if (p.Length != 4 || p[0].StartsWith("#")) continue;
                    float r, g, b; var ci = System.Globalization.CultureInfo.InvariantCulture;
                    if (float.TryParse(p[1], System.Globalization.NumberStyles.Float, ci, out r) && float.TryParse(p[2], System.Globalization.NumberStyles.Float, ci, out g) && float.TryParse(p[3], System.Globalization.NumberStyles.Float, ci, out b))
                        photoMeans[p[0]] = new Color(r, g, b);
                }
        }
        return photoMeans.TryGetValue(name, out mean) && mean.r > 1e-4f && mean.g > 1e-4f && mean.b > 1e-4f;
    }
    // a photo albedo and the per-channel linear gain that gives it the mean "target" (Ground.shader _Gain); null if missing
    public static Texture2D PhotoAlbedo(string name, Color target, out Vector4 gain)
    {
        gain = Vector4.one;
        var t = PhotoTex(name); Color m;
        if (t == null || !PhotoMean(name, out m)) return null;
        gain = new Vector4(target.r / m.r, target.g / m.g, target.b / m.b, 1f);
        return t;
    }
    // GroundDetail's photo twin for green circuits (Resources/Photo/grass: ambientCG Grass001 at 1024, clumps in alpha):
    // same tint, same palette mean, same alpha meaning; null on sandy / paved circuits or without the file
    public static Texture2D GroundPhoto(Color albedo, out Vector4 gain)
    {
        gain = Vector4.one;
        if (!IsGreen(albedo)) return null;
        albedo = Lawn(albedo);
        return PhotoAlbedo("grass", albedo, out gain);
    }
    // Gravel's photo twin (Resources/Photo/gravel: Poly Haven gravel_floor_02 at 1024), the same mean as MakeGravel
    // Astroturf's photo twin (Resources/Photo/turf: Adi's asset pack astroturf_green, 1 x 1 m tile; A = the painted
    // run-off's aggregate as MakeTurf's), scaled to a slightly brighter green than the procedural turf's mean
    public static Texture2D TurfPhoto(out Vector4 gain) => PhotoAlbedo("turf", new Color(0.034f, 0.118f, 0.043f), out gain);
    public static Texture2D GravelPhoto(out Vector4 gain) => PhotoAlbedo("gravel", new Color(0.50f, 0.45f, 0.36f), out gain);

    public static void ForgetPhoto(string name) => photos.Remove(name); // (free a decoded photo once a texture is built)

    public static int Bytes; // texture memory made here (RGBA32 + mips), for the performance notes
    static Texture2D Count(Texture2D t) { Bytes += t.width * t.height * 4 * 4 / 3; return t; }

    // ---------------------------------------------------------------- ground
    public static bool IsGreen(Color c) => c.g > c.r * 1.12f && c.g > c.b * 1.2f;

    // RR3 reference: sunlit lawns are warm yellow-olive, not neon green (linear multipliers on the circuit's grass mean)
    static readonly Vector3 GrassTint = new Vector3(1.09f, 0.80f, 1.25f);
    // The lawn's colour as it is drawn, for a circuit's palette green (linear). Real grass reflects far more red and
    // blue than a "green" palette colour holds (measured foliage: R ~0.65 G, B ~0.4 G), and the colour grade deepens
    // the saturation again, so a pure palette green came out neon on the screen (Suzuka: 52, 117, 11). The palette
    // keeps its brightness (its green) and part of its hue; the rest is that natural ratio (Adi Dec 10: "realistic
    // grass colour like in Gran Turismo"). Constants only. DebugShots gnat= / gr= / gb= (tuning shots).
    // Suzuka's sunlit lawn on the screen: 52, 117, 11 before, 83, 114, 39 now (High; Low 89, 115, 48).
    public static float ShotNat = 0.85f, ShotR = 0.66f, ShotB = 0.40f; // (pictures of Suzuka, Spa, Silverstone: 1 and more red / blue read as dry khaki)
    static Color Lawn(Color a)
    {
        var c = new Color(a.r * GrassTint.x, a.g * GrassTint.y, a.b * GrassTint.z, a.a);
        return new Color(Mathf.Lerp(c.r, c.g * ShotR, ShotNat), c.g, Mathf.Lerp(c.b, c.g * ShotB, ShotNat), a.a);
    }
    // GroundDetail's alpha (linear data, mean ~0.5): clumps of ~0.75 m at the 4.5 m tile; Ground.shader HQ reads it
    // again at the 15 m tile, where the same field makes ~2.6 m patches (tufts / lush and thin patches)
    static float Clumps(float u, float v, int x, int y) => Mathf.SmoothStep(0f, 1f, (Fbm(u, v, 6, 3, 301) - 0.32f) / 0.36f);
    // the mean colour the ground detail is drawn with for a palette colour (GroundDetail / GroundPhoto tint the lawns)
    public static Color GroundMean(Color albedo) => IsGreen(albedo) ? Lawn(albedo) : albedo;
    public static Texture2D GroundDetail(Color albedo)
    {
        if (IsGreen(albedo))
        {
            albedo = Lawn(albedo);
            var gp = LoadPhoto("grass");
            if (gp != null) // real turf: photo structure, the circuit's green; softened chroma keeps it from going patchy
                return Count(Albedo(gp.W, gp.H, albedo, (u, v, x, y) =>
                {
                    var r = gp.Rel(x, y, 0.45f);
                    float k = 1f + 0.8f * (gp.L(x, y) - 1f);
                    return new Color(Mathf.Max(0.05f, r.r * 0.5f + k * 0.5f), Mathf.Max(0.05f, r.g * 0.5f + k * 0.5f), Mathf.Max(0.05f, r.b * 0.5f + k * 0.5f));
                }, 4, Clumps));
        }
        if (IsGreen(albedo))
            return Count(Albedo(256, 256, albedo, (u, v, x, y) =>
            {
                // blades: short strokes (stretched noise in two directions), a bright tip here and there, clover and
                // darker tufts in patches, and a gentle yellow / blue-green hue drift
                float s1 = VN(u, v * 0.25f + u * 0.1f, 96, 3), s2 = VN(u * 0.3f + v * 0.2f, v, 96, 5);
                float blade = 0.55f * s1 + 0.45f * s2, fine = Hash(x, y, 7);
                float mid = Fbm(u, v, 8, 3, 11), tuft = Fbm(u, v, 24, 2, 13);
                float k = 0.62f + 0.55f * blade + 0.22f * (fine - 0.5f) + 0.25f * (mid - 0.5f);
                if (fine > 0.94f) k += 0.35f;               // sunlit tips
                if (tuft > 0.66f) k *= 0.78f;               // dense dark tufts
                float hue = Fbm(u, v, 4, 2, 17) - 0.5f;
                var c = new Color(k * (1f + 0.5f * hue), k, k * (1f - 0.6f * hue));
                if (Fbm(u, v, 32, 2, 19) > 0.70f) c = new Color(c.r * 0.82f, c.g * 0.95f, c.b * 1.05f); // clover
                return c;
            }, 4, Clumps));
        // sand / dust / grit (desert circuits, the paved ground of street circuits)
        return Count(Albedo(256, 256, albedo, (u, v, x, y) =>
        {
            float g = Fbm(u, v, 16, 4, 23), fine = Hash(x, y, 29), r = Hash(x >> 1, y >> 1, 31);
            float k = 0.8f + 0.35f * (g - 0.5f) + 0.18f * (fine - 0.5f);
            if (r > 0.96f) k += 0.25f; else if (r < 0.03f) k -= 0.3f;
            float ripple = 0.06f * Mathf.Sin((u * 6 + Fbm(u, v, 4, 2, 37) * 2f) * Mathf.PI * 2 * 4);
            return new Color(k + ripple, k + ripple * 0.9f, k * 0.97f + ripple * 0.7f);
        }, 4, (u, v, x, y) => 0.5f)); // (no clumps on sand: neutral)
    }

    static Texture2D cMacro;
    public static Texture2D Macro() => cMacro != null ? cMacro : (cMacro = MakeMacro());
    static Texture2D MakeMacro()
    {
        var px = new Color32[256 * 256];
        for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++)
        {
            float u = x / 256f, v = y / 256f;
            float bright = Fbm(u, v, 4, 4, 41);
            float dry = Mathf.SmoothStep(0, 1, (Fbm(u, v, 3, 4, 43) - 0.56f) / 0.12f) * (0.6f + 0.4f * Fbm(u, v, 24, 2, 45));
            float clump = Fbm(u, v, 6, 3, 47);
            px[y * 256 + x] = new Color32(B(bright), B(dry), B(clump), 255);
        }
        return Count(Make(256, 256, px, true));
    }

    static Texture2D cGravel;
    public static Texture2D Gravel() => cGravel != null ? cGravel : (cGravel = MakeGravel());
    static Texture2D MakeGravel()
    {
        var gp = LoadPhoto("gravel");
        if (gp != null) return Count(Albedo(gp.W, gp.H, new Color(0.50f, 0.45f, 0.36f), (u, v, x, y) => gp.Rel(x, y, 0.7f)));
        return Count(Albedo(256, 256, new Color(0.50f, 0.45f, 0.36f), (u, v, x, y) =>
        {
            // jittered cells (20 per tile = 12 cm stones), nearest and second-nearest for the gaps
            const int C = 20; float fx = u * C, fy = v * C; int ci = Mathf.FloorToInt(fx), cj = Mathf.FloorToInt(fy);
            float d1 = 9, d2 = 9; int best = 0;
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
            {
                int gi = ((ci + i) % C + C) % C, gj = ((cj + j) % C + C) % C;
                float px = ci + i + 0.15f + 0.7f * Hash(gi, gj, 51), py = cj + j + 0.15f + 0.7f * Hash(gi, gj, 53);
                float dx = fx - px, dy = fy - py, d = dx * dx + dy * dy;
                if (d < d1) { d2 = d1; d1 = d; best = gi * 97 + gj; } else if (d < d2) d2 = d;
            }
            float edge = Mathf.Sqrt(d2) - Mathf.Sqrt(d1);              // 0 at the gap between two stones
            float tone = 0.75f + 0.5f * Hash(best, 0, 55), warm = Hash(best, 1, 57) - 0.5f;
            float shade = Mathf.SmoothStep(0.25f, 1f, edge / 0.22f);  // rounded: darker at the rims
            float grit = 0.88f + 0.24f * Hash(x, y, 59);
            float k = tone * (0.35f + 0.65f * shade) * grit;
            if (Hash(best, 2, 61) > 0.9f) k *= 1.35f;                  // a few white stones
            return new Color(k * (1f + 0.25f * warm), k, k * (1f - 0.3f * warm));
        }));
    }

    static Texture2D cTurf;
    public static Texture2D Turf() => cTurf != null ? cTurf : (cTurf = MakeTurf());
    // Astroturf, one tile = 2 m across (u) x 4 m along the track (v). RGB: the turf: tufted rows of blades along the
    // track (~1.5 cm gauge), each blade a thin streak a few cm long, lighter tips and darker gaps, the pile laid one way
    // then the other in 1 m rolls; the mips average it all to a calm green, so the fibres only show near the camera.
    // A (linear data, 0.5 = mean): coarse asphalt aggregate and paint roughness for the painted run-off (Ground.cginc
    // _Turf mode draws the paint and reads this alpha; the turf ignores it).
    static Texture2D MakeTurf()
    {
        const int Sz = 256;
        var px = new Color32[Sz * Sz];
        FormulaSim.Par.For(0, Sz, y =>
        {
            for (int x = 0; x < Sz; x++)
            {
                float u = (float)x / Sz, v = (float)y / Sz;
                int row = x / 2;                                          // a tufted row every 2 texels (~1.6 cm)
                float inRow = (x & 1) == 0 ? 1f : 0.78f;                  // the gap between rows is darker
                int seg = (y + (int)(Hash(row, 0, 91) * 8)) / 3;          // blades ~3 texels (~5 cm) long, staggered
                float blade = 0.72f + 0.5f * Hash(row, seg, 93);
                float tip = (y + (int)(Hash(row, 0, 91) * 8)) % 3 == 0 ? 1.12f : 1f; // lighter blade tips
                bool rollA = ((int)(v * 4)) % 2 == 0;                     // 1 m rolls, pile laid alternately
                float k = inRow * blade * tip * (rollA ? 0.9f : 1.04f) * (0.9f + 0.2f * Fbm(u, v, 8, 2, 75));
                // aggregate: stones ~1-3 cm (cells) with binder between, a broad wash of paint thickness
                float agg = 0.5f + 0.32f * (Hash(x / 2, y / 2, 95) - 0.5f) + 0.22f * (Hash(x, y, 97) - 0.5f) + 0.4f * (Fbm(u, v, 16, 3, 99) - 0.5f);
                px[y * Sz + x] = new Color32(S(0.030f * k), S(0.105f * k), S(0.042f * k), B(Mathf.Clamp01(agg)));
            }
        });
        return Count(Make(Sz, Sz, px));
    }

    static Texture2D cPaving;
    public static Texture2D Paving() => cPaving != null ? cPaving : (cPaving = MakePaving());
    static Texture2D MakePaving()
    {
        var cp = LoadPhoto("concrete");
        return Count(Albedo(256, 256, new Color(0.46f, 0.45f, 0.42f), (u, v, x, y) =>
        {
            float sx = u * 4, sy = v * 7; int i = Mathf.FloorToInt(sx), j = Mathf.FloorToInt(sy);
            float ex = Mathf.Min(sx - i, 1 - (sx - i)) * 4f * 64f / 4f, ey = Mathf.Min(sy - j, 1 - (sy - j)) * 256f / 7f;
            float joint = Mathf.Clamp01(Mathf.Min(ex, ey) / 1.6f);
            float slab = 0.9f + 0.2f * Hash(i, j, 81), stain = Fbm(u, v, 8, 3, 83);
            float k = slab * (0.85f + 0.3f * stain) * (0.9f + 0.1f * Hash(x, y, 85)) * (0.55f + 0.45f * joint);
            if (cp != null) k *= Mathf.Clamp(1f + 0.9f * (cp.L(u * 2f, v * 2f) - 1f), 0.5f, 1.6f); // real concrete grain and stains
            return new Color(k, k * 0.99f, k * 0.95f);
        }));
    }

    static Texture2D cStone;
    public static Texture2D Stone() => cStone != null ? cStone : (cStone = MakeStone());
    static Texture2D MakeStone()
    {
        return Count(Albedo(256, 256, new Color(0.47f, 0.43f, 0.37f), (u, v, x, y) =>
        {
            int row = Mathf.FloorToInt(v * 8); float off = (row % 2) * 0.5f;
            float sx = u * 4 + off; int i = Mathf.FloorToInt(sx);
            float ex = Mathf.Min(sx - i, 1 - (sx - i)) * 64f, ey = Mathf.Min(v * 8 - row, 1 - (v * 8 - row)) * 32f;
            float joint = Mathf.Clamp01(Mathf.Min(ex, ey) / 2f);
            float blk = 0.85f + 0.3f * Hash(((i % 4) + 4) % 4, row, 91), rough = Fbm(u, v, 16, 3, 93);
            float k = blk * (0.8f + 0.4f * rough) * (0.5f + 0.5f * joint);
            return new Color(k, k * 0.97f, k * 0.92f);
        }));
    }

    // ---------------------------------------------------------------- road (Road.shader, both set as globals by RoadSurface.cs)
    // The road reads as RR3-style clean asphalt: a calm mid grey with long, soft tonal drifts and a fine grain that only
    // shows near the car. Nothing in either texture has metre-scale contrast: at 300 km/h and ~35 fps the road moves
    // ~2.5 m per frame, so anything between ~5 cm and ~5 m wide strobes ("the road crawls"). Fine grain is either far
    // below that (and faded with distance, speed and mip) or the variation is tens of metres long.

    // RoadDetail: fine grain, 1024 x 1024 RG8 (linear), 3.2 m per tile (3 mm texels), HQ only. 0.5 = neutral.
    //   R  asphalt aggregate (CC0 Poly Haven asphalt_track at 1024: twice the unique area of the old 512 / 1.6 m tile,
    //      the same texel size, so the repeat is half as visible and the mip fade below is unchanged)
    //   G  kerb concrete (CC0 Poly Haven concrete_floor_worn_001: pores, trowel marks, fine cracks under the paint);
    //      Road.cginc reads it from the same fetch as R (no extra read), on kerb pixels only
    // Mean exactly 0.5 on every mip, and the mip chain is made by hand: each level is the box-filtered (energy-preserving)
    // average of the one above, then its contrast is scaled down (RoadDetailMipFade), so the grain melts to flat grey by
    // the time a pixel covers ~5 cm, whatever the distance or the viewing angle. The shader never has to guess when to
    // fade it out, and nothing is left to sparkle or crawl. 1024^2 x 2 bytes + mips = 2.8 MB (was 0.35 MB).
    public static readonly float[] RoadDetailMipFade = { 1f, 1f, 0.9f, 0.6f, 0.3f, 0.1f, 0f };
    public const float RoadDetailStd = 0.15f; // standard deviation of mip 0 around 0.5 (the shader scales it)
    public const float RoadDetailTile = 3.2f; // metres per tile (Road.cginc: fine grain 1 / 3.2, clusters 1 / 14)
    static Texture2D cRoadDetail;
    public static Texture2D RoadDetail() => cRoadDetail != null ? cRoadDetail : (cRoadDetail = MakeRoadDetail());
    // one grain channel, N x N, zero mean and RoadDetailStd: a photo's log luminance, or the procedural fallback
    static float[] GrainChannel(int N, Photo ph, int seed)
    {
        var l0 = new float[N * N];
        FormulaSim.Par.For(0, N, y =>
        {
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N, v = (y + 0.5f) / N, l;
                if (ph != null) l = ph.L(u, v); // one photo tile per texture tile
                else
                {
                    // procedural fallback: soft, band-limited stones (value noise, 2.5 cm and finer), a little sand
                    float s = Fbm(u, v, 128, 3, seed), p = Fbm(u, v, 320, 2, seed + 8);
                    l = 1f + 0.9f * (s - 0.5f) + 0.5f * (p - 0.5f) + 0.12f * (Hash(x, y, seed + 16) - 0.5f);
                }
                // log response: the photo's few very bright stone tops would otherwise dominate (and sparkle)
                l0[y * N + x] = Mathf.Log(Mathf.Clamp(l, 0.25f, 3f));
            }
        });
        // normalise mip 0 to mean 0, standard deviation RoadDetailStd, soft-clipped so no texel is an outlier
        double s1 = 0, s2 = 0;
        for (int k = 0; k < l0.Length; k++) { s1 += l0[k]; s2 += l0[k] * l0[k]; }
        float mean = (float)(s1 / l0.Length), sd = Mathf.Sqrt(Mathf.Max(1e-8f, (float)(s2 / l0.Length) - mean * mean));
        for (int k = 0; k < l0.Length; k++)
        {
            float z = (l0[k] - mean) / sd;                    // in standard deviations
            l0[k] = z / Mathf.Sqrt(1f + z * z * 0.2f);        // soft clip beyond ~2 sd
        }
        s1 = 0; s2 = 0;
        for (int k = 0; k < l0.Length; k++) { s1 += l0[k]; s2 += l0[k] * l0[k]; }
        mean = (float)(s1 / l0.Length); sd = Mathf.Sqrt(Mathf.Max(1e-8f, (float)(s2 / l0.Length) - mean * mean));
        for (int k = 0; k < l0.Length; k++) l0[k] = (l0[k] - mean) / sd * RoadDetailStd; // zero mean, exact std
        return l0;
    }
    static float[] HalfBox(float[] cur, int w)
    {
        int nw = w / 2; var nx = new float[nw * nw];
        for (int y = 0; y < nw; y++)
            for (int x = 0; x < nw; x++)
            {
                int i0 = 2 * y * w + 2 * x;
                nx[y * nw + x] = 0.25f * (cur[i0] + cur[i0 + 1] + cur[i0 + w] + cur[i0 + w + 1]);
            }
        return nx;
    }
    static Texture2D MakeRoadDetail()
    {
        const int N = 1024;
        // photos smaller than the tile (the old 512 asphalt) are read stretched: 1 photo tile per texture tile
        var ap = LoadPhoto("asphalt", true);   // CC0 racing asphalt: real stone and binder structure
        var kp = LoadPhoto("kerbconc", true);  // CC0 worn concrete: the kerbs' cast surface under the paint
        var ra = GrainChannel(N, ap, 401);
        var ka = GrainChannel(N, kp, 431);
        photos.Remove("asphalt"); photos.Remove("kerbconc"); // (decoded photos are not needed again)

        bool rg = SystemInfo.SupportsTextureFormat(TextureFormat.RG16);
        var t = new Texture2D(N, N, rg ? TextureFormat.RG16 : TextureFormat.RGBA32, true, true)
        { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, name = "RoadDetail" };
        int mips = t.mipmapCount, w = N; var cr0 = ra; var ck0 = ka;
        for (int m = 0; m < mips; m++)
        {
            float f = m < RoadDetailMipFade.Length ? RoadDetailMipFade[m] : 0f;
            if (rg)
            {
                var b = new byte[w * w * 2];
                for (int k = 0; k < w * w; k++) { b[2 * k] = B(0.5f + cr0[k] * f); b[2 * k + 1] = B(0.5f + ck0[k] * f); }
                t.SetPixelData(b, m);
            }
            else
            {
                var c = new Color32[w * w];
                for (int k = 0; k < c.Length; k++) c[k] = new Color32(B(0.5f + cr0[k] * f), B(0.5f + ck0[k] * f), 128, 255);
                t.SetPixels32(c, m);
            }
            if (w == 1) break;
            // next level: 2 x 2 box average of the unfaded data (the fade is applied per level, never compounded)
            cr0 = HalfBox(cr0, w); ck0 = HalfBox(ck0, w); w /= 2;
        }
        t.Apply(false, true);
        Bytes += N * N * (rg ? 2 : 4) * 4 / 3;
        return t;
    }

    // RoadMacro: 256 x 256 RGBA32 (linear data), read stretched: 48 m across x 192 m along the track, so every variation
    // is a long, soft drift in the direction of travel (resurfaced lanes, rubbered / sun-bleached bands), never a blotch
    // that flicks past. Both levels read it (Low: its only texture besides the shadow mask).
    //   R tone drift (lane-wide, tens of metres long), G slow mottle (rubber density, wet pools, kerb grime),
    //   B darker resurfaced patches (soft edges, ~20-80 m long). 0.5 = neutral in R and G, B 0 = none.
    static Texture2D cRoadMacro;
    public static Texture2D RoadMacro() => cRoadMacro != null ? cRoadMacro : (cRoadMacro = MakeRoadMacro());
    static Texture2D MakeRoadMacro()
    {
        const int N = 256;
        var px = new Color32[N * N];
        FormulaSim.Par.For(0, N, y =>
        {
            for (int x = 0; x < N; x++)
            {
                float u = (float)x / N, v = (float)y / N;
                // low-passed: 3 octaves from 4 cells (12 m x 48 m down to 3 m x 12 m), the finest one weak
                float r = 0.5f + (Fbm(u, v, 4, 3, 431) - 0.5f) * 2.0f;
                float g = 0.5f + (Fbm(u, v, 6, 3, 437) - 0.5f) * 2.2f;
                float pf = Fbm(u, v, 3, 3, 443);
                float b = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.54f, 0.66f, pf));
                px[y * N + x] = new Color32(B(r), B(g), B(b), 255);
            }
        });
        // smooth data (0.2 m x 0.75 m texels, no edges): 2x anisotropy is plenty, the fine grain gets the 8x
        return Count(Make(N, N, px, true, 2));
    }

    // one bay of a town house: plaster, a window with a white frame, glass reflecting the sky (lighter at the top),
    // a sill with its shadow, a lintel shadow and a faint string course at floor level. Texel (0, 0) is plain plaster,
    // so faces mapped to uv (0, 0) (cornices, parapets) come out as plaster.
    static Texture2D facade;
    // Far woods (Environment.Backdrop, gap list item 18): forest canopy seen from the side at 0.5-3 km, one tile = ~96 m
    // (Environment.FarWoodTile), 0.75 m per texel. Grey, multiplied with the ring's baked vertex colour. Soft and LOW
    // contrast on purpose: ~720 small round crowns (1.5-3 m radius) at random places (no grid: the old 8 x 8 grid of big
    // crowns, 0.34-1.0 in value, read as a pale brick wall at 1-2 km), lit a little on top, over a darker understorey,
    // on gentle stand-sized patches (fbm, 3 per tile). The mips average it to an even tone with distance. Backdrop
    // divides the tint by its linear mean (FarWoodMean). 128 px RGBA32 + mips: 85 KB, load time only.
    static Texture2D farWood;
    public static float FarWoodMean = 0.17f; // the texture's mean in linear (sRGB texture), set when it is made
    public static Texture2D FarWood()
    {
        if (farWood != null) return farWood;
        const int N = 128, Crowns = 720;
        var bas = new float[N * N]; var val = new float[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            int i = y * N + x;
            bas[i] = 0.52f + 0.12f * (Fbm((x + 0.5f) / N, (y + 0.5f) / N, 3, 3, 251) - 0.5f); // stands: gentle patches
            val[i] = bas[i] * (0.80f + 0.06f * Hash(x, y, 211));                                 // the shaded understorey
        }
        // crowns from the top of the tile down: the lower ones (nearer on the slope) overlap the ones above them
        for (int k = 0; k < Crowns; k++)
        {
            float cy = (1f - (k + Hash(k, 1, 257)) / Crowns) * N, cx = Hash(k, 2, 257) * N;
            float r = 2.0f + 1.8f * Hash(k, 3, 257), tone = 0.93f + 0.14f * Hash(k, 4, 257);
            int ri = (int)r + 1, icx = (int)cx, icy = (int)cy;
            for (int dy = -ri; dy <= ri; dy++) for (int dx = -ri; dx <= ri; dx++)
            {
                float ux = dx / r, uy = dy / r, d2 = ux * ux + uy * uy;
                if (d2 > 1f) continue;
                int x = ((icx + dx) % N + N) % N, y = ((icy + dy) % N + N) % N, i = y * N + x;
                float lit = 0.90f + 0.16f * uy - 0.07f * d2;                    // a lighter top, a soft darker rim
                val[i] = Mathf.Clamp01(bas[i] * lit * tone * (0.96f + 0.08f * Hash(x, y, 241)));
            }
        }
        var px = new Color32[N * N]; double sum = 0; bool lin = QualitySettings.activeColorSpace == ColorSpace.Linear;
        for (int i = 0; i < px.Length; i++) { byte b = B(val[i]); px[i] = new Color32(b, b, b, 255); sum += lin ? Mathf.GammaToLinearSpace(b / 255f) : b / 255f; }
        FarWoodMean = (float)(sum / px.Length);
        return farWood = Count(Make(N, N, px, false, 1));
    }

    public static Texture2D Facade()
    {
        if (facade != null) return facade;
        const int N = 128; var px = new Color32[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float u = (x + 0.5f) / N, v = (y + 0.5f) / N;
            float pl = 0.86f + 0.08f * Fbm(u, v, 8, 3, 101) + 0.04f * Hash(x, y, 103);
            Color c = new Color(pl, pl, pl * 0.98f); byte ga = 255;
            if (v < 0.035f) c *= 0.86f;                                          // string course
            bool inF = u > 0.27f && u < 0.73f && v > 0.24f && v < 0.84f, inG = u > 0.31f && u < 0.69f && v > 0.28f && v < 0.80f;
            if (u > 0.25f && u < 0.75f && v > 0.19f && v < 0.24f) c = new Color(0.95f, 0.95f, 0.93f); // sill
            else if (u > 0.25f && u < 0.75f && v > 0.15f && v <= 0.19f) c *= 0.62f;                     // under the sill
            if (u > 0.27f && u < 0.73f && v >= 0.84f && v < 0.89f) c *= 0.7f;                          // lintel shadow
            if (inF) c = new Color(0.93f, 0.93f, 0.91f);
            if (inG)
            {
                float tg = (v - 0.28f) / 0.52f;
                c = Color.Lerp(new Color(0.20f, 0.27f, 0.34f), new Color(0.55f, 0.66f, 0.76f), tg * tg);  // sky in the glass
                ga = 0; // alpha 0 = window glass: Baked.shader (_WinGlow) lights a share of the windows at dusk / night
                if (Mathf.Abs(u - 0.5f) < 0.012f || Mathf.Abs(v - 0.60f) < 0.012f) { c = new Color(0.9f, 0.9f, 0.88f); ga = 255; } // glazing bars
                if (u + v * 0.6f > 0.85f && u + v * 0.6f < 0.9f) c += new Color(0.12f, 0.12f, 0.12f);  // a streak of reflection
            }
            // side shutters
            if ((u > 0.13f && u < 0.26f || u > 0.74f && u < 0.87f) && v > 0.25f && v < 0.83f)
                c = new Color(0.5f, 0.5f, 0.48f) * ((y / 3) % 2 == 0 ? 0.85f : 1f);
            px[y * N + x] = new Color32(B(c.r), B(c.g), B(c.b), ga);
        }
        // sharpened mips (gap list item 18, Monaco's blank far blocks): a box-filtered bay melts into one pale tone by
        // mip 4-5 (a block 300 m away), so the far towers read as white boxes. From mip 2 on, each level's contrast
        // around its mean is raised (x1.25 per level, at most x2.2): the window grid stays a darker stipple at a distance.
        // Same size and format, load time only.
        var t = new Texture2D(N, N, TextureFormat.RGBA32, true, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        t.SetPixels32(px); t.Apply(true, false);
        for (int m = 2; m < t.mipmapCount; m++)
        {
            var mp = t.GetPixels32(m); if (mp.Length < 4) break;
            float mr = 0, mg = 0, mb = 0;
            for (int i = 0; i < mp.Length; i++) { mr += mp[i].r; mg += mp[i].g; mb += mp[i].b; }
            mr /= mp.Length; mg /= mp.Length; mb /= mp.Length;
            float k = Mathf.Min(2.2f, Mathf.Pow(1.25f, m - 1));
            for (int i = 0; i < mp.Length; i++)
            {
                var q = mp[i];
                mp[i] = new Color32((byte)Mathf.Clamp(mr + (q.r - mr) * k, 0, 255), (byte)Mathf.Clamp(mg + (q.g - mg) * k, 0, 255), (byte)Mathf.Clamp(mb + (q.b - mb) * k, 0, 255), q.a);
            }
            t.SetPixels32(mp, m);
        }
        t.Apply(false, true);
        return facade = Count(t);
    }

    // ---------------------------------------------------------------- real-world buildings (RealWorld.cs)
    // Atlas 1024 x 512: 8 x 4 cells of 128 px, each one tile that repeats over a wall or roof (Baked.shader F2_ATLAS
    // wraps inside the cell, 2 px margin). uv2.x = the cell index, uv2.y = an alternative cell + its share: the shader
    // swaps single bays to it (closed shutters, a door among the shop windows), so a facade does not repeat one bay.
    // Alpha = tint mask: 1 where the building's own colour applies (plaster, brick, cladding, roofing: tinted per
    // building by uv3, a Lombardy palette in RealWorld), 0 where the pixel keeps its colour (glass, frames, shutters,
    // stone surrounds, doors). The base materials are CC0 photos (Resources/Textures, see CREDITS.txt) box-filtered
    // to the tile; missing photos fall back to flat colour. Wall tiles are one bay x one storey (3.0 x 3.2 m homes).
    //   row 0 upper floors: 0 green shutters  1 brown shutters  2 roller blind (tapparella)  3 brick + shutters
    //                       4 flats with balcony  5 office ribbon window  6 glass curtain wall  7 stone, arched window
    //   row 1 ground floors: 8 barred window on a rusticated base  9 front door  10 shop front  11 roller garage door
    //                       12 office lobby  13 industrial loading door  14 metal cladding, strip window  15 corrugated shed
    //   row 2 materials:    16 clay barrel tiles (coppi)  17 gravel roof  18 corrugated metal roof  19 skylight
    //                       20 precast concrete panels  21 plaster  22 grandstand crowd  23 rooftop unit (louvres, fan)
    //   row 3:              24 brick  25 eave soffit (rafters, terracotta tavelle)  26 light stone trim
    //                       27 concrete panel with a window  28 hillside crowd  29, 30 shutters closed  31 blind down
    public const int AtlasCols = 8, AtlasRows = 4;
    static Texture2D bAtlas;
    static Color[] dPl, dBr, dTi, dPa, dCl, dCo, dSh, dGr; // photo detail per tile (DN x DN, linear, relative to the photo's mean)
    // Cells are 256 px (atlas 2048 x 1024, GPU-compressed at load: 2.8 MB, as the old 1024 x 512 RGBA32). The bay drawing
    // (BCell) still works in 128-unit cell coordinates; the photo detail (CC0 Poly Haven scans, 512 px now) is looked up
    // per real texel (hx, hy), so plaster, brick, tiles and cladding are twice as sharp. Baked.shader F2_ATLAS knows the
    // 256 px cell and its 4 px margin.
    public const int AtlasCell = 256;
    const int DN = 256;
    static int hx, hy; // the texel being painted, in the cell (0 .. AtlasCell - 1)
    static float mk; // tint mask of the pixel being painted
    public static Texture2D BuildingAtlas()
    {
        if (bAtlas != null) return bAtlas;
        const int C = AtlasCell, W = C * AtlasCols, H = C * AtlasRows, Mg = C / 64; var px = new Color32[W * H];
        dPl = Det("plaster", 1, 0.3f, 3f); dBr = Det("brick", 2, 1f, 1f); dTi = Det("rooftiles", 1, 0.55f, 0.75f);
        dPa = Det("panels", 2, 0.3f, 1f); dCl = Det("cladding", 3, 0f, 2.5f); dCo = Det("corrugated", 1, 0.2f, 1.6f);
        dSh = Det("shutter", 1, 0f, 1.3f); dGr = Det("gravel", 2, 0.2f, 0.6f);
        for (int cell = 0; cell < AtlasCols * AtlasRows; cell++)
        {
            int ox0 = (cell % AtlasCols) * C, oy0 = (cell / AtlasCols) * C;
            // a cell from Adi's asset pack (Resources/Textures/fac_cNN: Tools/Photo/pack_facades.py), drawn as is
            var pk = PackCell(cell);
            if (pk != null)
            {
                for (int y = 0; y < C; y++) for (int x = 0; x < C; x++)
                {
                    float u = ((x - Mg + 0.5f) / (C - 2 * Mg) + 1f) % 1f, v = ((y - Mg + 0.5f) / (C - 2 * Mg) + 1f) % 1f;
                    px[(oy0 + y) * W + ox0 + x] = pk[Mathf.Min(PackN - 1, (int)(v * PackN)) * PackN + Mathf.Min(PackN - 1, (int)(u * PackN))];
                }
                continue;
            }
            for (int y = 0; y < C; y++) for (int x = 0; x < C; x++)
            {
                // the tile spans pixels Mg .. C - Mg (the shader's margin); the margin repeats the opposite edge
                float u = ((x - Mg + 0.5f) / (C - 2 * Mg) + 1f) % 1f, v = ((y - Mg + 0.5f) / (C - 2 * Mg) + 1f) % 1f;
                mk = 1f; glassPx = false;
                hx = Mathf.Min(C - 1, (int)(u * C)); hy = Mathf.Min(C - 1, (int)(v * C));
                var c = BCell(cell, u, v, Mathf.Min(127, (int)(u * 128)), Mathf.Min(127, (int)(v * 128)));
                // ground-floor bays: splash grime and shade towards the pavement (darker bases)
                if (cell >= 8 && cell <= 15) { float g = Mathf.Clamp01(v / 0.3f); c *= 0.7f + 0.3f * g * (2f - g); }
                // alpha: 0 = window glass (Baked F2_ATLAS mirrors the sky there and lights some windows at night);
                // else the tint mask, never below 14 (the shader remaps 0.06..1 to 0..1)
                byte al = glassPx ? (byte)0 : (byte)Mathf.Max(14, (int)B(mk));
                px[(oy0 + y) * W + ox0 + x] = new Color32(B(c.r), B(c.g), B(c.b), al);
            }
        }
        dPl = dBr = dTi = dPa = dCl = dCo = dSh = dGr = null;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
        t.SetPixels32(px);
        // GPU-compressed (ETC2 on phones, DXT5 on desktop / WebGL): 2.8 MB instead of 11 MB RGBA32
        if (SystemInfo.SupportsTextureFormat(TextureFormat.ETC2_RGBA8) || SystemInfo.SupportsTextureFormat(TextureFormat.DXT5))
        { t.Apply(true, false); t.Compress(true); t.Apply(false, true); Bytes += W * H * 4 / 3; return bAtlas = t; }
        t.Apply(true, true);
        return bAtlas = Count(t);
    }
    // pack cell: PNG RGBA PackN x PackN (rgb sRGB, a = the atlas alpha: 0 glass, else the tint mask); null if missing
    const int PackN = 256;
    public static bool NoPackFacades; // A/B: the painted cells only
    static Color32[] PackCell(int cell)
    {
        if (NoPackFacades) return null;
        var ta = Resources.Load<TextAsset>("Textures/fac_c" + cell.ToString("00"));
        if (ta == null) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        Color32[] px = null;
        if (ImageConversion.LoadImage(t, ta.bytes, false) && t.width == PackN && t.height == PackN) px = t.GetPixels32();
        Object.Destroy(t); Resources.UnloadAsset(ta);
        return px;
    }
    // a photo box-filtered to DN x DN per tile with "rep" repeats, as colour relative to its mean (luminance ~1):
    // chroma 0 = grey detail only, contrast scales the deviation from 1. Null if the photo is missing.
    static Color[] Det(string name, int rep, float chroma, float contrast)
    {
        var p = LoadPhoto(name); if (p == null) return null;
        const int N = DN; var d = new Color[N * N];
        float step = (float)p.W * rep / N; int k = Mathf.Max(1, Mathf.RoundToInt(step));
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float r = 0, g = 0, b = 0; int x0 = (int)(x * step), y0 = (int)(y * p.H * rep / (float)N);
            for (int j = 0; j < k; j++) for (int i = 0; i < k; i++) { var c = p.Rel(x0 + i, y0 + j, chroma); r += c.r; g += c.g; b += c.b; }
            float s = 1f / (k * k);
            d[y * N + x] = new Color(1f + (r * s - 1f) * contrast, 1f + (g * s - 1f) * contrast, 1f + (b * s - 1f) * contrast);
        }
        photos.Remove(name); // (the atlas is kept; the decoded photo is not needed again)
        return d;
    }
    static Color32 Col(Color c) => new Color32(B(c.r), B(c.g), B(c.b), 255);
    // (x, y: the 128-unit coordinates BCell passes; the detail is read at the real texel hx, hy of the 256 px cell)
    static Color Dt(Color[] d, int x, int y) => d == null ? Color.white : d[(hy & (DN - 1)) * DN + (hx & (DN - 1))];
    // linear albedo x photo detail -> sRGB colour
    static Color Lin(Color[] d, int x, int y, Color lin)
    {
        var k = Dt(d, x, y);
        return new Color(Mathf.Pow(Mathf.Clamp01(lin.r * k.r), 1f / 2.2f), Mathf.Pow(Mathf.Clamp01(lin.g * k.g), 1f / 2.2f), Mathf.Pow(Mathf.Clamp01(lin.b * k.b), 1f / 2.2f));
    }
    static readonly Color PlasterLin = new Color(0.80f, 0.79f, 0.77f), StoneS = new Color(0.88f, 0.86f, 0.80f), FrameW = new Color(0.92f, 0.92f, 0.90f);
    static readonly Color ShutG = new Color(0.25f, 0.40f, 0.27f), ShutB = new Color(0.40f, 0.27f, 0.17f), BlindS = new Color(0.74f, 0.72f, 0.66f);
    static Color Plaster(int x, int y) => Lin(dPl, x, y, PlasterLin);
    static Color Stone(int x, int y) { mk = 0f; return Lin(dPa, x, y, new Color(0.72f, 0.69f, 0.60f)); }
    // glass reflecting the sky: darker low down, lighter at the top, a streak of reflection
    static bool glassPx; // the pixel being painted is window glass (alpha 0 in the atlas)
    static Color Glass(float t, float u, float v)
    {
        glassPx = true;
        var c = Color.Lerp(new Color(0.16f, 0.21f, 0.27f), new Color(0.50f, 0.60f, 0.70f), t * t);
        if (u + v * 0.6f > 0.85f && u + v * 0.6f < 0.9f) c += new Color(0.1f, 0.1f, 0.1f);
        return c;
    }
    // slatted panel (shutter leaf, roller blind): a slat every 3 px, a darker border
    static Color Slats(Color col, int y, bool edge) => col * (edge ? 0.72f : y % 3 == 0 ? 0.68f : 1f);
    // a window opening [u0, u1] x [v0, v1] with a stone surround "sur" wide (0: none), a sill with a rain stain under
    // it, the reveal's shadow, a sash frame with a mullion and a transom, and a roller blind covering "blind" of the
    // height from the top. False outside it (plaster: stain only).
    static bool Window(ref Color c, float u, float v, int y, float u0, float u1, float v0, float v1, float sur, float blind, Color frame)
    {
        float s0 = u0 - sur - 0.025f, s1 = u1 + sur + 0.025f;
        if (u > s0 && u < s1 && v < v0 - 0.045f && v > v0 - 0.30f) c *= 1f - 0.09f * (v - v0 + 0.30f) / 0.255f; // rain stain
        if (u > s0 && u < s1 && v >= v0 - 0.045f && v < v0 - 0.02f) { c *= 0.6f; return true; }              // under the sill
        if (u > s0 && u < s1 && v >= v0 - 0.02f && v < v0 + 0.012f) { c = StoneS * 1.04f; mk = 0f; return true; } // sill
        if (sur > 0 && u > u0 - sur && u < u1 + sur && v >= v0 && v < v1 + sur && (u < u0 || u > u1 || v > v1)) { c = StoneS; mk = 0f; return true; }
        if (u < u0 || u > u1 || v < v0 || v > v1) return false;
        mk = 0f;
        float w = u1 - u0, h = v1 - v0, t = (v - v0) / h;
        if (v > v1 - 0.03f || u < u0 + 0.018f) { c = new Color(0.10f, 0.10f, 0.11f); return true; }          // reveal in shadow
        if (t > 1f - blind) { c = Slats(BlindS, y, false); return true; }
        bool fr = u < u0 + 0.04f || u > u1 - 0.022f || v < v0 + 0.03f || Mathf.Abs(u - (u0 + w * 0.5f)) < 0.014f || Mathf.Abs(t - 0.74f) < 0.018f;
        c = fr ? frame : Glass(t, u, v) * 0.85f;
        return true;
    }
    static bool Shutters(ref Color c, float u, float v, int y, float u0, float u1, float v0, float v1, float sur, Color col, bool closed)
    {
        float lw = (u1 - u0) * 0.5f;
        if (closed)
        {
            if (u < u0 || u > u1 || v < v0 || v > v1) return false;
            mk = 0f; c = Slats(col, y, Mathf.Abs(u - u0 - lw) < 0.012f || u < u0 + 0.012f || u > u1 - 0.012f || v > v1 - 0.015f); return true;
        }
        float a0 = u0 - sur - lw, a1 = u0 - sur, b0 = u1 + sur, b1 = u1 + sur + lw;
        if (v < v0 || v > v1 || !(u > a0 && u < a1 || u > b0 && u < b1)) return false;
        mk = 0f; c = Slats(col, y, u < a0 + 0.012f || u > b1 - 0.012f || v > v1 - 0.015f); return true;
    }
    // a string course at floor level: a light band with its shadow under it
    static void Course(ref Color c, float v) { if (v < 0.018f) c *= 0.78f; else if (v < 0.05f) c *= 1.08f; }
    static Color BCell(int cell, float u, float v, int x, int y)
    {
        int s = 300 + cell * 13;
        switch (cell)
        {
            case 0: case 1: case 29: case 30: // shuttered bay (persiane), open or closed
            {
                var c = Plaster(x, y); Course(ref c, v);
                Color sc = cell == 0 || cell == 29 ? ShutG : ShutB;
                if (Shutters(ref c, u, v, y, 0.34f, 0.66f, 0.28f, 0.80f, 0.025f, sc, cell >= 29)) return c;
                Window(ref c, u, v, y, 0.34f, 0.66f, 0.28f, 0.80f, 0.025f, 0f, FrameW);
                return c;
            }
            case 2: case 31: // stone surround, roller blind part or all the way down
            {
                var c = Plaster(x, y); Course(ref c, v);
                Window(ref c, u, v, y, 0.33f, 0.67f, 0.28f, 0.80f, 0.03f, cell == 2 ? 0.36f : 0.9f, FrameW);
                return c;
            }
            case 3: // brick, stone sill and lintel, brown shutters (farmhouse)
            {
                var c = Lin(dBr, x, y, new Color(0.30f, 0.15f, 0.09f) * 1.25f);
                if (u > 0.31f && u < 0.69f && v > 0.80f && v < 0.85f) { mk = 0f; return StoneS * 0.95f; }
                if (Shutters(ref c, u, v, y, 0.34f, 0.66f, 0.28f, 0.80f, 0f, ShutB, false)) return c;
                Window(ref c, u, v, y, 0.34f, 0.66f, 0.28f, 0.80f, 0f, 0f, FrameW);
                return c;
            }
            case 4: // block of flats: balcony slab, railing, French window with a blind, the slab above in shadow
            {
                var c = Plaster(x, y);
                if (v > 0.94f) return c * 0.62f;
                if (v < 0.055f) { mk = 0f; return StoneS * (v < 0.015f ? 0.8f : 1f); }
                bool rail = v < 0.36f && (v > 0.335f || x % 5 == 0);
                if (rail) { mk = 0f; return new Color(0.22f, 0.23f, 0.24f); }
                if (u > 0.2f && u < 0.8f && v < 0.84f)
                {
                    mk = 0f; float t = (v - 0.055f) / 0.785f;
                    if (v > 0.81f) return new Color(0.1f, 0.1f, 0.11f);
                    if (t > 0.62f) return Slats(BlindS, y, false);
                    bool fr = u < 0.225f || u > 0.775f || Mathf.Abs(u - 0.5f) < 0.012f;
                    var g = fr ? FrameW : Glass(t, u, v) * 0.8f;
                    return v < 0.36f ? g * 0.75f : g; // behind the railing: in the balcony's shade
                }
                if (v < 0.36f) return c * 0.8f;
                return c;
            }
            case 5: // office: ribbon window between precast spandrels
            {
                if (v < 0.30f || v > 0.94f) { var c = Lin(dPa, x, y, new Color(0.70f, 0.69f, 0.66f)); return v < 0.03f ? c * 0.8f : c; }
                mk = 0f;
                if (u < 0.02f || u > 0.98f || Mathf.Abs(u - 0.5f) < 0.012f || v < 0.32f || v > 0.925f) return new Color(0.55f, 0.57f, 0.60f);
                var gl = Glass((v - 0.3f) / 0.64f, u, v) * 0.9f;
                if (u < 0.5f && v > 0.76f) { glassPx = false; gl = Slats(new Color(0.78f, 0.78f, 0.76f), y, false); } // venetian blind
                // glass balcony balustrade in front of the lower third (hospitality / media floors): a steel top rail
                if (v < 0.47f) { if (v > 0.445f) { glassPx = false; return new Color(0.70f, 0.72f, 0.74f); } gl *= 0.82f; }
                return gl;
            }
            case 6: // glass curtain wall
            {
                mk = 0f;
                if (v < 0.1f) return new Color(0.30f, 0.32f, 0.35f) * (v < 0.03f ? 0.8f : 1f);
                if (x % 32 < 2) return new Color(0.62f, 0.64f, 0.66f);
                if (v > 0.9f && v < 0.93f) return new Color(0.55f, 0.57f, 0.60f); // transom
                // panes differ a little (tint, a blind half down in some)
                float ph = Hash(x / 32, 0, s);
                if (ph > 0.7f && v > 0.62f) return Slats(new Color(0.74f, 0.74f, 0.72f), y, false);
                return Glass((v - 0.1f) / 0.9f, u, v) * (0.88f + 0.14f * ph);
            }
            case 7: // dressed stone, tall window with a round top
            {
                int row = y / 16; bool joint = y % 16 == 0 || (x + (row % 2) * 20) % 40 == 0;
                var c = Plaster(x, y) * (0.94f + 0.08f * Hash((x + (row % 2) * 20) / 40, row, s));
                if (joint) c *= 0.82f;
                float du = (u - 0.5f) / 0.15f, dv = (v - 0.62f) / 0.15f;
                bool arch = v >= 0.62f && du * du + dv * dv < 1f, win = Mathf.Abs(u - 0.5f) < 0.15f && v > 0.18f && v < 0.62f || arch;
                bool sur = Mathf.Abs(u - 0.5f) < 0.18f && v > 0.16f && v < 0.62f || v >= 0.62f && du * du * 0.69f + dv * dv * 0.69f < 1f;
                if (win) { mk = 0f; return Mathf.Abs(u - 0.5f) < 0.012f ? new Color(0.3f, 0.3f, 0.3f) : Glass((v - 0.18f) / 0.6f, u, v) * 0.75f; }
                if (sur) { mk = 0f; return StoneS; }
                return c;
            }
            case 8: // ground floor: rusticated plaster over a stone plinth, a barred window
            {
                if (v < 0.13f) { var p = Stone(x, y); return v > 0.115f ? p * 1.1f : p; }
                var c = Plaster(x, y);
                if ((y % 14) < 1) c *= 0.74f; // rustication grooves
                if (Window(ref c, u, v, y, 0.35f, 0.65f, 0.32f, 0.76f, 0.03f, 0f, FrameW))
                {
                    if (u > 0.35f && u < 0.65f && v > 0.32f && v < 0.76f && (x % 7 == 0 || Mathf.Abs(v - 0.45f) < 0.008f || Mathf.Abs(v - 0.64f) < 0.008f)) c = new Color(0.12f, 0.12f, 0.12f);
                    return c;
                }
                return c;
            }
            case 9: // ground floor: panelled wooden front door in a stone frame, a step
            {
                if (v < 0.13f && (u < 0.29f || u > 0.71f)) { var p = Stone(x, y); return v > 0.115f ? p * 1.1f : p; }
                var c = Plaster(x, y);
                if ((y % 14) < 1) c *= 0.74f;
                if (u > 0.29f && u < 0.71f && v < 0.84f)
                {
                    mk = 0f;
                    if (v < 0.04f) return StoneS * 0.9f;
                    if (u < 0.32f || u > 0.68f || v > 0.81f) return StoneS;
                    if (v > 0.70f) return v > 0.80f || Mathf.Abs(u - 0.5f) < 0.01f ? new Color(0.25f, 0.18f, 0.12f) : Glass((v - 0.7f) / 0.1f, u, v) * 0.7f; // fanlight
                    var wood = new Color(0.36f, 0.24f, 0.15f) * (0.92f + 0.08f * Hash(x, y / 4, s));
                    bool panel = (u > 0.35f && u < 0.47f || u > 0.53f && u < 0.65f) && (v > 0.08f && v < 0.36f || v > 0.42f && v < 0.66f);
                    if (Mathf.Abs(u - 0.5f) < 0.008f) return wood * 0.5f;
                    return panel ? wood * 0.82f : wood;
                }
                return c;
            }
            case 10: // ground floor: shop window, sign fascia, plaster above
            {
                if (v > 0.84f) return Plaster(x, y);
                mk = 0f;
                if (v < 0.035f) return Stone(x, y) * 0.8f;
                if (v > 0.68f) // fascia with the shop's name
                {
                    var f = new Color(0.16f, 0.30f, 0.26f);
                    if (v > 0.715f && v < 0.80f && u > 0.18f && u < 0.82f && Hash(x / 3, (int)(v * 40f), s) > 0.45f) return new Color(0.93f, 0.90f, 0.82f);
                    return v < 0.695f || v > 0.825f ? f * 0.6f : f;
                }
                if (u < 0.05f || u > 0.95f) { mk = 1f; return Plaster(x, y) * 0.95f; }
                if (u < 0.07f || u > 0.93f || v < 0.06f || v > 0.65f || Mathf.Abs(u - 0.66f) < 0.012f) return new Color(0.20f, 0.21f, 0.22f);
                if (u > 0.66f && v < 0.12f) return new Color(0.20f, 0.21f, 0.22f);
                float t = (v - 0.06f) / 0.59f;
                var gl = Glass(t, u, v) * 0.8f;
                if (t < 0.6f) // lit shop interior: shelves and goods
                {
                    float hk = Hash(x / 6, (int)(t * 7f), s);
                    var goods = new Color(0.55f + 0.35f * hk, 0.48f + 0.3f * Hash(x / 6, (int)(t * 7f), s + 1), 0.38f + 0.25f * hk);
                    gl = Color.Lerp(gl, goods, 0.45f * (1f - t));
                }
                return gl;
            }
            case 11: // roller garage door (also a shop with its shutter down)
            {
                var c = Plaster(x, y);
                if ((y % 14) < 1) c *= 0.74f; // rustication grooves, as on the other ground-floor bays
                if (v < 0.08f && (u < 0.1f || u > 0.9f)) return Stone(x, y);
                if (u > 0.08f && u < 0.92f && v < 0.76f)
                {
                    mk = 0f;
                    if (v > 0.72f || u < 0.1f || u > 0.9f) return StoneS * 0.92f;
                    var sh = Lin(dSh, x, y, new Color(0.42f, 0.44f, 0.46f));
                    return v > 0.68f ? sh * 0.7f : sh;
                }
                return c;
            }
            case 12: // office lobby: glazing between concrete piers, a door in the middle
            {
                if (u < 0.07f || u > 0.93f || v > 0.86f) return Lin(dPa, x, y, new Color(0.70f, 0.69f, 0.66f)) * (v > 0.86f && v < 0.88f ? 0.75f : 1f);
                mk = 0f;
                if (v < 0.02f || u < 0.09f || u > 0.91f || v > 0.84f || (v < 0.62f && Mathf.Abs(u - 0.5f) < 0.01f) || Mathf.Abs(u - 0.34f) < 0.008f || Mathf.Abs(u - 0.66f) < 0.008f || Mathf.Abs(v - 0.62f) < 0.01f)
                    return new Color(0.22f, 0.23f, 0.25f);
                return Glass(v / 0.84f, u, v) * 0.8f + new Color(0.06f, 0.05f, 0.03f) * (1f - v);
            }
            case 13: // industrial bay with a sectional loading door
            {
                if (v < 0.07f && (u < 0.14f || u > 0.86f)) { mk = 0f; return Lin(dPa, x, y, new Color(0.50f, 0.49f, 0.46f)); }
                if (u > 0.13f && u < 0.87f && v < 0.74f)
                {
                    mk = 0f;
                    if (u < 0.15f || u > 0.85f || v > 0.715f) return new Color(0.28f, 0.29f, 0.30f);
                    if (v > 0.50f && v < 0.56f && (x % 16) > 3) return Glass(0.5f, u, v) * 0.8f;
                    float f = (v * 11f) % 1f;
                    return new Color(0.82f, 0.83f, 0.84f) * (f < 0.08f ? 0.7f : 1f - 0.08f * f);
                }
                return Lin(dCl, x, y, new Color(0.62f, 0.62f, 0.62f));
            }
            case 14: // ribbed metal cladding, a strip window high up, concrete plinth
            {
                if (v < 0.07f) { mk = 0f; return Lin(dPa, x, y, new Color(0.50f, 0.49f, 0.46f)) * (v > 0.06f ? 0.8f : 1f); }
                if (v > 0.72f && v < 0.80f) { mk = 0f; return x % 16 < 2 || v < 0.73f || v > 0.79f ? new Color(0.62f, 0.63f, 0.64f) : Glass((v - 0.72f) / 0.08f, u, v) * 0.85f; }
                var c = Lin(dCl, x, y, new Color(0.62f, 0.62f, 0.62f));
                return v > 0.97f ? c * 0.85f : c;
            }
            case 15: // corrugated sheet shed
            {
                if (v < 0.06f) { mk = 0f; return Lin(dPa, x, y, new Color(0.48f, 0.47f, 0.44f)); }
                return Lin(dCo, x, y, new Color(0.60f, 0.60f, 0.58f));
            }
            case 16: return Lin(dTi, x, y, new Color(0.62f, 0.62f, 0.62f));               // coppi: the roof colour rides in the tint
            case 17:
            {
                var c = Lin(dGr, x, y, new Color(0.46f, 0.45f, 0.43f));
                return x % 64 == 0 || y % 64 == 0 ? c * 0.86f : c;                           // gravel ballast, membrane seams
            }
            case 18: return Lin(dCo, x, y, new Color(0.66f, 0.66f, 0.66f));                 // corrugated roof sheets
            case 19: // ribbed polycarbonate skylight in a frame
            {
                mk = 0f;
                if (x < 6 || x > 121 || y < 4 || y > 123) return new Color(0.55f, 0.56f, 0.57f);
                return new Color(0.78f, 0.83f, 0.86f) * (x % 10 < 2 ? 0.86f : 1f - 0.1f * Hash(x / 10, 0, s));
            }
            case 20: return Lin(dPa, x, y, new Color(0.62f, 0.61f, 0.58f));                 // precast concrete panels
            case 22:
            {
                // grandstand rows with a seated crowd: 4 rows x 16 people per tile (RealWorld's map grandstands), many red shirts
                mk = 0f;
                int row = y / 32, ry = y % 32, man = x / 8, mx = x % 8;
                var c = new Color(0.56f, 0.56f, 0.55f) * (0.93f + 0.07f * Hash(x, y, s));
                if (ry < 3) return c * 0.62f;  // riser in shadow
                if (ry < 11) return c;         // tread
                if (Hash(man, row, s + 5) < 0.08f) return ry < 19 && mx > 0 && mx < 7 ? new Color(0.18f, 0.30f, 0.58f) : c * 0.75f; // empty seat
                float hc = Hash(man, row, s + 7);
                Color shirt = hc < 0.42f ? new Color(0.78f, 0.10f, 0.08f) : hc < 0.6f ? new Color(0.92f, 0.92f, 0.90f) : hc < 0.68f ? new Color(0.95f, 0.80f, 0.15f)
                            : hc < 0.8f ? new Color(0.16f, 0.24f, 0.46f) : hc < 0.9f ? new Color(0.13f, 0.13f, 0.14f) : new Color(0.46f, 0.52f, 0.56f);
                int top = 23 + (int)(Hash(man, row, s + 9) * 3f);
                if (ry < top) return mx >= 1 && mx <= 6 ? shirt * (mx == 1 || mx == 6 ? 0.8f : 1f) : c * 0.7f;
                if (ry < top + 5 && mx >= 2 && mx <= 5)
                {
                    if (ry >= top + 3 && Hash(man, row, s + 11) < 0.5f) return Hash(man, row, s + 13) < 0.4f ? new Color(0.75f, 0.1f, 0.08f) : new Color(0.2f, 0.16f, 0.12f); // cap / hair
                    return Hash(man, row, s + 15) < 0.8f ? new Color(0.86f, 0.67f, 0.54f) : new Color(0.55f, 0.38f, 0.27f);
                }
                return c * 0.7f;
            }
            case 28:
            {
                // hillside crowd (RealWorld.HillDress, Adi Dec 19 after Real Racing 3): people sitting close together on a
                // grass bank, 4 rows x 16 a tile, every other row shifted half a person, no seats; the grass shows only in
                // the gaps and in the shade at their feet, so the patch's edge reads as the end of the crowd
                mk = 0f;
                int row = y / 32, ry = y % 32, xx = (x + (row & 1) * 4) & 127, man = xx / 8, mx = xx % 8 - ((int)(Hash(xx / 8, row, s + 17) * 2.99f) - 1);
                var g = new Color(0.20f, 0.26f, 0.11f) * (0.85f + 0.15f * Hash(x, y, s));
                if (ry < 4) return g * 0.5f;
                if (Hash(man, row, s + 5) < 0.12f) return ry < 8 ? g * 0.7f : g;
                float hc = Hash(man, row, s + 7);
                Color shirt = hc < 0.22f ? new Color(0.78f, 0.10f, 0.08f) : hc < 0.44f ? new Color(0.92f, 0.92f, 0.90f) : hc < 0.54f ? new Color(0.95f, 0.80f, 0.15f)
                            : hc < 0.7f ? new Color(0.16f, 0.24f, 0.46f) : hc < 0.82f ? new Color(0.13f, 0.13f, 0.14f) : hc < 0.9f ? new Color(0.20f, 0.50f, 0.30f) : new Color(0.95f, 0.45f, 0.10f);
                int top = 18 + (int)(Hash(man, row, s + 9) * 6f);
                bool body = mx >= 1 && mx <= 6;
                if (ry < 9) return body ? (Hash(man, row, s + 19) < 0.6f ? new Color(0.16f, 0.18f, 0.24f) : new Color(0.60f, 0.52f, 0.38f)) : g * 0.6f;
                if (ry < top) return body ? shirt * (mx == 1 || mx == 6 ? 0.8f : 1f) : g * 0.65f;
                if (ry < top + 6 && mx >= 2 && mx <= 5)
                {
                    if (ry >= top + 4 && Hash(man, row, s + 11) < 0.5f) return Hash(man, row, s + 13) < 0.4f ? new Color(0.75f, 0.1f, 0.08f) : new Color(0.2f, 0.16f, 0.12f); // cap / hair
                    return Hash(man, row, s + 15) < 0.8f ? new Color(0.86f, 0.67f, 0.54f) : new Color(0.55f, 0.38f, 0.27f);
                }
                return g;
            }
            case 23: // rooftop unit: louvred casing, a fan grille
            {
                mk = 0f;
                var cs = new Color(0.80f, 0.80f, 0.78f);
                if (x < 5 || x > 122 || y < 5 || y > 122) return cs * 0.85f;
                float du = u - 0.5f, dv = v - 0.52f, r = Mathf.Sqrt(du * du + dv * dv);
                if (r < 0.31f) return r < 0.05f ? cs * 0.6f : new Color(0.18f, 0.18f, 0.19f) * ((int)(r * 60f) % 2 == 0 ? 1.4f : 1f);
                if (r < 0.33f) return cs * 0.7f;
                return cs * (y % 6 < 2 ? 0.72f : 1f);
            }
            case 24: return Lin(dBr, x, y, new Color(0.30f, 0.15f, 0.09f) * 1.25f);           // brick
            case 25: // eave soffit: wooden rafters with terracotta tavelle between them (4 per tile)
            {
                mk = 0f;
                float f = (u * 4f) % 1f;
                if (f < 0.16f) return new Color(0.34f, 0.23f, 0.15f) * (f < 0.03f || f > 0.13f ? 0.75f : 1f);
                return new Color(0.74f, 0.52f, 0.40f) * (y % 21 < 1 ? 0.8f : 0.95f + 0.05f * Hash(x, y / 3, s));
            }
            case 26: { var c = Stone(x, y); return new Color(c.r * 1.12f, c.g * 1.12f, c.b * 1.12f); } // light stone trim
            case 27: // concrete panel with a window and a blind (1970s offices)
            {
                var c = Lin(dPa, x, y, new Color(0.66f, 0.65f, 0.62f));
                if (y % 64 < 1) c *= 0.8f;
                Window(ref c, u, v, y, 0.2f, 0.8f, 0.30f, 0.84f, 0f, 0.28f, new Color(0.30f, 0.31f, 0.33f));
                return c;
            }
            default: return Plaster(x, y);
        }
    }

    // ---------------------------------------------------------------- real-world ground (Baked.shader F2_LAND)
    // LandDetail 256, linear data, 4.5 m per tile, every channel around 0.5: R grass blades, G paving grain, B rough
    // ground (furrows and clods, forest litter). The land colour map chooses between them per texel.
    static Texture2D cLandDetail;
    public static Texture2D LandDetail()
    {
        if (cLandDetail != null) return cLandDetail;
        const int N = 256; var r = new float[N * N]; var g = new float[N * N]; var b = new float[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float u = x / (float)N, v = y / (float)N; int k = y * N + x;
            float s1 = VN(u, v * 0.25f + u * 0.1f, 96, 3), s2 = VN(u * 0.3f + v * 0.2f, v, 96, 5);
            float fine = Hash(x, y, 7), blade = 0.62f + 0.55f * (0.55f * s1 + 0.45f * s2) + 0.22f * (fine - 0.5f) + 0.25f * (Fbm(u, v, 8, 3, 11) - 0.5f);
            if (fine > 0.94f) blade += 0.3f;
            if (Fbm(u, v, 24, 2, 13) > 0.66f) blade *= 0.8f;
            r[k] = blade;
            float pv = 0.8f + 0.3f * (Fbm(u, v, 16, 4, 23) - 0.5f) + 0.18f * (Hash(x, y, 29) - 0.5f);
            float st = Hash(x >> 1, y >> 1, 31); if (st > 0.96f) pv += 0.22f; else if (st < 0.03f) pv -= 0.25f;
            if (Mathf.Abs(Fbm(u, v, 6, 3, 33) - 0.5f) < 0.012f) pv -= 0.25f; // hairline cracks
            g[k] = pv;
            float fur = 0.5f + 0.5f * Mathf.Sin((v * 5f + 0.08f * Fbm(u, v, 4, 2, 35)) * Mathf.PI * 2f);
            b[k] = 0.7f + 0.3f * fur * (0.6f + 0.4f * Fbm(u, v, 12, 2, 37)) + 0.25f * (Fbm(u, v, 24, 3, 39) - 0.5f) + 0.15f * (Hash(x, y, 41) - 0.5f);
        }
        var px = new Color32[N * N];
        float mr = Mean(r), mg = Mean(g), mb = Mean(b);
        for (int k = 0; k < px.Length; k++)
            px[k] = new Color32(B(0.5f + (r[k] - mr) * 0.75f), B(0.5f + (g[k] - mg) * 0.9f), B(0.5f + (b[k] - mb) * 0.85f), 128);
        return cLandDetail = Count(Make(N, N, px, true, 4));
    }
    static float Mean(float[] a) { double s = 0; for (int i = 0; i < a.Length; i++) s += a[i]; return (float)(s / a.Length); }

    // LandMacro 256, linear, ~48 m per tile (turned 37 degrees in the shader): R slow brightness drift, G tree crowns
    // seen from above (round, lit from one side, dark gaps), for the wooded parts of the land.
    // The crowns are lit from the load's sun (towardsSun, world; Adi Dec 15: every tree's light and shadow along the sun).
    // They were lit from one fixed side, the morning sun's: the afternoon sun came ~70 degrees round from it and the
    // evening sun from the opposite side, against the trees' and the houses' shadows. Made again only when the sun moves
    // (a new circuit or time of day; ~10 ms at load), the same size: nothing per frame.
    static Texture2D cLandMacro; static Vector3 cMacroSun;
    public static Texture2D LandMacro(Vector3 towardsSun)
    {
        // the sun's side in the tile's frame (Baked.shader F2_LAND: u = 0.8 x - 0.6 z, v = 0.6 x + 0.8 z); the light's
        // height stays the old one (0.62 up, 0.78 across), so the woods keep their brightness: the land's bake already
        // darkens a low sun, only the lit side turns. The old fixed light: (0.5, 0.6, 0.62)
        float hl = Mathf.Sqrt(towardsSun.x * towardsSun.x + towardsSun.z * towardsSun.z);
        float lu = 0f, lv = 0f, sh = 0.62f;
        if (hl > 1e-3f) { lu = (0.8f * towardsSun.x - 0.6f * towardsSun.z) / hl * 0.78f; lv = (0.6f * towardsSun.x + 0.8f * towardsSun.z) / hl * 0.78f; }
        else sh = 1f; // (no sun side: lit from straight above)
        var key = new Vector3(lu, lv, sh);
        if (cLandMacro != null && (key - cMacroSun).sqrMagnitude < 4e-4f) return cLandMacro; // (within ~1 degree)
        if (cLandMacro != null) { Bytes -= cLandMacro.width * cLandMacro.height * 4 * 4 / 3; Object.Destroy(cLandMacro); } // (the last circuit's)
        cMacroSun = key;
        const int N = 256, Cc = 8; var px = new Color32[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float u = x / (float)N, v = y / (float)N;
            float bright = Fbm(u, v, 4, 3, 51);
            float fx = u * Cc, fy = v * Cc; int ci = Mathf.FloorToInt(fx), cj = Mathf.FloorToInt(fy);
            float crown = 0.16f + 0.06f * Hash(x, y, 53);
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
            {
                int gi = ((ci + i) % Cc + Cc) % Cc, gj = ((cj + j) % Cc + Cc) % Cc;
                float cx = ci + i + 0.2f + 0.6f * Hash(gi, gj, 55), cy = cj + j + 0.2f + 0.6f * Hash(gi, gj, 57), rad = 0.48f + 0.25f * Hash(gi, gj, 59);
                float dx = (fx - cx) / rad, dy = (fy - cy) / rad, d2 = dx * dx + dy * dy;
                if (d2 >= 1f) continue;
                float nz = Mathf.Sqrt(1f - d2), lit = Mathf.Clamp01(0.55f + 0.45f * (lu * dx + lv * dy + sh * nz));
                float leafy = 0.85f + 0.3f * Hash(x >> 1, y >> 1, 61 + gi);
                crown = Mathf.Max(crown, (0.3f + 0.75f * lit) * leafy * (0.85f + 0.3f * Hash(gi, gj, 63)));
            }
            px[y * N + x] = new Color32(B(bright), B(crown * 0.62f), 128, 255);
        }
        return cLandMacro = Count(Make(N, N, px, true, 2));
    }

    // RoadAtlas 256 x 256, four 64 px columns across a ribbon (u), one period along it (v):
    //   0 major road: asphalt, edge lines, dashed centre line   1 minor road: plain worn asphalt
    //   2 path: pale gravel / paving                             3 railway: ballast, sleepers, two rails
    static Texture2D cRoads;
    public static Texture2D RoadAtlas()
    {
        if (cRoads != null) return cRoads;
        const int N = 256; var px = new Color32[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            int col = x / 64, cx = x % 64; float u = x / (float)N, v = y / (float)N;
            float grain = 0.9f + 0.14f * Fbm(u, v, 32, 2, 71) + 0.1f * (Hash(x, y, 73) - 0.5f);
            Color c;
            if (col == 0)
            {
                c = new Color(0.25f, 0.25f, 0.26f) * grain;
                if ((cx >= 3 && cx <= 4) || (cx >= 59 && cx <= 60)) c = new Color(0.82f, 0.82f, 0.8f) * (0.9f + 0.1f * grain);
                if (cx >= 31 && cx <= 32 && y < 102) c = new Color(0.84f, 0.84f, 0.82f) * (0.9f + 0.1f * grain);
            }
            else if (col == 1)
            {
                c = new Color(0.29f, 0.29f, 0.29f) * grain * (0.94f + 0.12f * Fbm(u, v, 4, 3, 75));
                if (cx < 3 || cx > 60) c *= 0.8f;
            }
            else if (col == 2)
            {
                c = new Color(0.56f, 0.53f, 0.47f) * grain * (0.92f + 0.12f * Fbm(u, v, 8, 2, 77));
                if (cx < 2 || cx > 61) c *= 0.85f;
            }
            else
            {
                float st = 0.85f + 0.3f * Hash(x >> 1, y >> 1, 79);
                c = new Color(0.43f, 0.41f, 0.38f) * st * grain;
                if (y % 16 < 6 && cx >= 8 && cx <= 56) c = new Color(0.46f, 0.43f, 0.40f) * grain;    // sleepers
                if (cx == 19 || cx == 20 || cx == 44 || cx == 45) c = new Color(0.30f, 0.29f, 0.28f); // rail web
                if (cx == 19 || cx == 45) c = new Color(0.62f, 0.62f, 0.63f);                         // polished head
            }
            px[y * N + x] = Col(c);
        }
        var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        t.SetPixels32(px); t.Apply(true, true);
        return cRoads = Count(t);
    }

    // ---------------------------------------------------------------- tree cards
    // 4 x 4 cells of 512 px (2048 x 2048; GPU-compressed at load: ~5.6 MB with mips). The
    // painting below works in 256-unit cell coordinates (as before) scaled by SC into the 512 px cells. Broad-leaf
    // clusters are real leaf sprays (CC0 ambientCG LeafSet002 / LeafSet005 cut-outs, Resources/Textures/leafspray.bytes,
    // Tools/Photo/make_photos.py): real leaf silhouettes and gaps at the crown edge; procedural leaves without the file. The first four values are the ones the road shadows know (RoadShadow: 0 spruce,
    // 2 pine, 3 palm, the rest broad-leaf); SlotOf places each card in the atlas. The bottom row holds the cards whose
    // foliage reaches the foot of the cell (the groves) and the poplar, so mip bleeding only ever meets other foliage.
    //   Broadleaf  round park tree (lime, maple): many lobes, crown from a fifth of the height, thin dark trunk
    //   Oak        broad spreading crown, short trunk, low limbs
    //   Poplar     tall narrow flame (Lombardy poplar)
    //   Grove(2)   a strip of forest edge: several crowns of mixed height over a dense understorey, foliage to the
    //              ground and ragged sides (the band of cards that stands for the woods beyond the first trees)
    //   Spruce2 ... the same species grown again (other seed, a little other build: Tools/Trees/render_cards.py), in
    //              the top two rows: Variant() gives each tree, and each crossed card of a tree, one of its species'
    //              shapes by the tree's position, so neighbours never repeat one silhouette. Same draw, same shader:
    //              no cost per frame (the atlas is 2.8 MB more). Painted fallback: copies of the species' cell.
    public enum Card { Spruce = 0, Broadleaf = 1, Pine = 2, Palm = 3, Oak = 4, Poplar = 5, Grove = 6, Grove2 = 7,
                       Spruce2 = 8, Broadleaf2 = 9, Pine2 = 10, Palm2 = 11, Spruce3 = 12, Broadleaf3 = 13, Oak2 = 14, Poplar2 = 15 }
    public const int CardCount = 16;
    static readonly int[] SlotOf = { 4, 5, 6, 7, 2, 3, 0, 1, 8, 9, 10, 11, 12, 13, 14, 15 };
    static readonly int[] SpeciesOf = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 1, 2, 3, 0, 1, 4, 5 };
    const int AW = 2048, AH = 2048, CN = 512;
    const float SC = CN / 256f; // painting units (256 per cell) -> texels
    // uv rect of each card in the atlas (u0, v0, u1, v1), a half-texel in so neighbours never bleed
    public static Vector4 CardRect(Card c)
    {
        int s = SlotOf[(int)c]; float eu = 1f / AW, ev = 1f / AH, du = CN / (float)AW, dv = CN / (float)AH, u0 = (s % 4) * du, v0 = (s / 4) * dv;
        return new Vector4(u0 + eu, v0 + ev, u0 + du - eu, v0 + dv - ev);
    }
    // the species a card shows (Spruce3 -> Spruce)
    public static Card Species(Card c) => (Card)SpeciesOf[(int)c];
    // one of the species' shapes by a whole number (Environment.EmitTree: a hash of the tree's foot + the card index)
    static readonly Card[] SpruceV = { Card.Spruce, Card.Spruce2, Card.Spruce3 }, BroadV = { Card.Broadleaf, Card.Broadleaf2, Card.Broadleaf3 },
                           PineV = { Card.Pine, Card.Pine2 }, PalmV = { Card.Palm, Card.Palm2 }, OakV = { Card.Oak, Card.Oak2 }, PoplarV = { Card.Poplar, Card.Poplar2 };
    public static Card Variant(Card c, uint i)
    {
        switch (c)
        {
            case Card.Spruce: return SpruceV[i % 3u];
            case Card.Broadleaf: return BroadV[i % 3u];
            case Card.Pine: return PineV[i & 1u];
            case Card.Palm: return PalmV[i & 1u];
            case Card.Oak: return OakV[i & 1u];
            case Card.Poplar: return PoplarV[i & 1u];
            default: return c;
        }
    }
    // mean leaf colour (linear) painted into each card, so circuits can tint relative to it
    public static readonly Color[] CardLeaf = new Color[CardCount];

    // ---- trimmed card outlines (fill rate). A card's quad is mostly empty round the tree (beside a spruce's cone, round
    // a trunk, above a poplar's shoulders), and every one of those texels still ran the leaf shader only to be thrown
    // away by the alpha test: overdraw, the dearest cost on a phone's tile GPU. Each card is drawn instead as the
    // six-sided polygon that just holds everything the alpha test can ever keep (Environment.Card4): every texel over
    // OutlineCut on mips 0-5 (after their coverage remap; cells of 512 down to 16 texels, so down to a tree ~16 px tall
    // nothing it shows is cut), grown by a texel for the filtering; their convex hull; then the hexagon round it that
    // adds the least area (the hull's edges removed one by one by extending their neighbours, never out of the cell).
    // Same picture; ~33% fewer pixels per tree card (poplars ~47%, spruces ~30%, the wood bands ~12%) for 6 vertices /
    // 4 triangles a card instead of 4 / 2. Made at load with the atlas (Foliage); a card starts as its full rectangle.
    // Two sets: the whole cell, and the crown alone (rows from CrownFrom up: scrub, Environment.EmitTree).
    public const int OutlineVerts = 6;
    public const float CrownFrom = 0.26f;
    const float OutlineCut = 0.2f; const int OutlineMips = 5;
    public static bool NoTrim; // shot / A-B switch (DebugShots trim=0): every card its full rectangle
    static readonly Vector2[] outline = RectOutlines();
    // point j (0 .. OutlineVerts-1, counter-clockwise) of card c's outline, in the cell (0..1 across, 0..1 up)
    public static Vector2 Outline(Card c, bool crown, int j) => outline[((int)c * 2 + (crown ? 1 : 0)) * OutlineVerts + j];
    static Vector2[] RectOutlines()
    {
        var o = new Vector2[CardCount * 2 * OutlineVerts];
        for (int k = 0; k < CardCount * 2; k++) RectOutline(o, k, (k & 1) == 1 ? CrownFrom : 0f, 0f, 1f, 1f);
        return o;
    }
    static void RectOutline(Vector2[] o, int set, float y0, float x0, float x1, float y1)
    {
        int b = set * OutlineVerts; float ym = (y0 + y1) * 0.5f;
        o[b] = new Vector2(x0, y0); o[b + 1] = new Vector2(x1, y0); o[b + 2] = new Vector2(x1, ym);
        o[b + 3] = new Vector2(x1, y1); o[b + 4] = new Vector2(x0, y1); o[b + 5] = new Vector2(x0, ym);
    }
    // the card an atlas position belongs to (readers of the "Trees" meshes: Environment.CardFrame)
    public static Card CardAt(Vector2 uv)
    {
        int s = Mathf.Clamp((int)(uv.x * (AW / CN)), 0, AW / CN - 1) + (AW / CN) * Mathf.Clamp((int)(uv.y * (AH / CN)), 0, AH / CN - 1);
        for (int k = 0; k < CardCount; k++) if (SlotOf[k] == s) return (Card)k;
        return Card.Broadleaf;
    }
    // outline points while the mips are made: texel-corner points in 1/CN steps (x * 1024 + y), per card and set
    static int[][] olPts; static int[] olN;
    static void OlAdd(int set, int x, int y)
    {
        var a = olPts[set]; if (olN[set] == a.Length) { System.Array.Resize(ref a, a.Length * 2); olPts[set] = a; }
        a[olN[set]++] = x * 1024 + y;
    }
    // one mip of one card: rows with any texel over thr (raw alpha), grown by a texel, as their corner points
    static void OutlineRows(int k, float[] A, int w, int x0, int y0, int cs, float thr)
    {
        int sc = CN / cs, cy = Mathf.CeilToInt(CrownFrom * CN - 0.001f) - 1; // (crown set: rows from just under CrownFrom)
        for (int y = 0; y < cs; y++)
        {
            int row = (y0 + y) * w + x0, lo = -1, hi = -1;
            for (int x = 0; x < cs; x++) if (A[row + x] > thr) { if (lo < 0) lo = x; hi = x; }
            if (lo < 0) continue;
            int xa = Mathf.Max(0, lo - 1) * sc, xb = Mathf.Min(cs, hi + 2) * sc, ya = Mathf.Max(0, y - 1) * sc, yb = Mathf.Min(cs, y + 2) * sc;
            OlAdd(k * 2, xa, ya); OlAdd(k * 2, xb, ya); OlAdd(k * 2, xa, yb); OlAdd(k * 2, xb, yb);
            if (yb <= cy) continue;
            ya = Mathf.Max(ya, cy);
            OlAdd(k * 2 + 1, xa, ya); OlAdd(k * 2 + 1, xb, ya); OlAdd(k * 2 + 1, xa, yb); OlAdd(k * 2 + 1, xb, yb);
        }
    }
    // the points' convex hull, then the hexagon round it
    static void MakeOutline(int set)
    {
        int n = olN[set]; var a = olPts[set]; if (n < 3) return;
        System.Array.Sort(a, 0, n);
        var h = new Vector2[2 * n + 2]; int m = 0, last = -1;
        // monotone chain (lower then upper hull, counter-clockwise), duplicates skipped
        for (int pass = 0; pass < 2; pass++)
        {
            int start = m;
            for (int q = 0; q < n; q++)
            {
                int key = a[pass == 0 ? q : n - 1 - q]; if (pass == 0 && key == last) continue; last = key;
                var p = new Vector2(key / 1024, key % 1024);
                while (m >= start + 2 && Cross(h[m - 2], h[m - 1], p) <= 0f) m--;
                h[m++] = p;
            }
            m--; // (the last point of each chain is the first of the other)
        }
        var poly = new System.Collections.Generic.List<Vector2>(m); for (int q = 0; q < m; q++) poly.Add(h[q] / CN);
        if (poly.Count < 3) return;
        while (poly.Count > OutlineVerts)
        {
            // remove the edge (i, i+1) whose removal adds the least area: its neighbours extended to where they meet
            int best = -1; float bestAdd = float.MaxValue; Vector2 bestQ = default; int c = poly.Count;
            for (int i = 0; i < c; i++)
            {
                Vector2 pa = poly[(i + c - 1) % c], pb = poly[i], pc = poly[(i + 1) % c], pd = poly[(i + 2) % c];
                Vector2 d1 = pb - pa, d2 = pd - pc; float den = d1.x * d2.y - d1.y * d2.x;
                if (Mathf.Abs(den) < 1e-9f) continue;
                float t = ((pc.x - pa.x) * d2.y - (pc.y - pa.y) * d2.x) / den; var q = pa + d1 * t;
                if (Vector2.Dot(q - pb, d1) < -1e-6f || Vector2.Dot(q - pc, -d2) < -1e-6f) continue; // (they meet on the hull's far side)
                if (q.x < -1e-5f || q.x > 1f + 1e-5f || q.y < -1e-5f || q.y > 1f + 1e-5f) continue;  // (outside the cell)
                float add = 0.5f * Mathf.Abs(Cross(pb, q, pc));
                if (add < bestAdd) { bestAdd = add; best = i; bestQ = q; }
            }
            if (best < 0) break;
            poly[best] = new Vector2(Mathf.Clamp01(bestQ.x), Mathf.Clamp01(bestQ.y)); poly.RemoveAt((best + 1) % c);
        }
        if (poly.Count > OutlineVerts)
        {
            // (no hexagon fits in the cell: the hull's box)
            float x0 = 1f, x1 = 0f, y0 = 1f, y1 = 0f; foreach (var p in poly) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y); }
            RectOutline(outline, set, y0, x0, x1, y1); return;
        }
        while (poly.Count < OutlineVerts)
        {
            // fewer corners than that: the longest edge split in two
            int li = 0; float ll = -1f; for (int i = 0; i < poly.Count; i++) { float l = (poly[(i + 1) % poly.Count] - poly[i]).sqrMagnitude; if (l > ll) { ll = l; li = i; } }
            poly.Insert(li + 1, (poly[li] + poly[(li + 1) % poly.Count]) * 0.5f);
        }
        for (int j = 0; j < OutlineVerts; j++) outline[set * OutlineVerts + j] = poly[j];
    }
    static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

    static float[] cr, cg, cb, ca;
    static System.Random rnd;
    static float R01() => (float)rnd.NextDouble();

    // paint over the cell (premultiplied "over": soft edges keep the leaf colour, never a dark fringe)
    static void Put(int x, int y, Color c, float a)
    {
        if (x < 0 || y < 0 || x >= CN || y >= CN || a <= 0.002f) return;
        int i = (oy + y) * AW + ox + x;
        float na = a + ca[i] * (1f - a), k = a / na;
        cr[i] += (c.r - cr[i]) * k; cg[i] += (c.g - cg[i]) * k; cb[i] += (c.b - cb[i]) * k; ca[i] = na;
    }
    static int ox, oy;
    static void Cell(Card c) { int s = SlotOf[(int)c]; ox = (s % 4) * CN; oy = (s / 4) * CN; }
    static Photo leafPh, barkPh;
    // a leaf cluster: a disc with a ragged rim and holes, lit from above (lighter top, darker underside) (conifers, palm)
    static void Leaves(float cx, float cy, float r, Color col, float holes = 0.12f)
    {
        cx *= SC; cy *= SC; r *= SC;
        int x0 = Mathf.FloorToInt(cx - r - 1), x1 = Mathf.CeilToInt(cx + r + 1), y0 = Mathf.FloorToInt(cy - r - 1), y1 = Mathf.CeilToInt(cy + r + 1);
        int seed = rnd.Next(1000);
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
        {
            float dx = x - cx, dy = y - cy, d = Mathf.Sqrt(dx * dx + dy * dy) / r;
            float ang = Mathf.Atan2(dy, dx);
            float rim = 0.78f + 0.22f * Hash(Mathf.FloorToInt((ang + 3.2f) * 4f), seed, 111);
            if (d > rim) continue;
            if (d > 0.45f && Hash((int)(x / SC), (int)(y / SC), seed) < holes) continue;
            float lit = 0.72f + 0.42f * (dy / r * 0.5f + 0.5f) - 0.18f * d * d;
            lit *= 0.85f + 0.3f * Hash(x >> 1, y >> 1, seed + 3);
            if (leafPh != null) lit *= Mathf.Clamp(1f + 0.6f * (leafPh.L((ox + x) / (128f * SC), (oy + y) / (128f * SC)) - 1f), 0.55f, 1.5f); // real leaf structure
            Put(x, y, col * lit, 1f);
        }
    }
    // a tapering limb from (x0, y0) to (x1, y1)
    static void Limb(float x0, float y0, float x1, float y1, float w0, float w1, Color col)
    {
        x0 *= SC; y0 *= SC; x1 *= SC; y1 *= SC; w0 *= SC; w1 *= SC;
        float len = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)); int n = Mathf.Max(2, Mathf.CeilToInt(len * 2));
        for (int s = 0; s <= n; s++)
        {
            float t = (float)s / n, x = Mathf.Lerp(x0, x1, t), y = Mathf.Lerp(y0, y1, t), w = Mathf.Lerp(w0, w1, t) * 0.5f;
            for (int yy = Mathf.FloorToInt(y - w); yy <= Mathf.CeilToInt(y + w); yy++) for (int xx = Mathf.FloorToInt(x - w); xx <= Mathf.CeilToInt(x + w); xx++)
            {
                float dx = xx - x; if (Mathf.Abs(dx) > w || Mathf.Abs(yy - y) > w) continue;
                float lit = 0.75f + 0.45f * (dx / Mathf.Max(w, 0.5f) * 0.5f + 0.5f); // round: one side catches the light
                float bark = 0.85f + 0.3f * Hash(xx, yy >> 1, 131);
                if (barkPh != null) bark = Mathf.Clamp(1f + 0.9f * (barkPh.L((ox + xx) / (64f * SC), (oy + yy) / (128f * SC)) - 1f), 0.5f, 1.6f); // real bark grooves
                Put(xx, yy, col * lit * bark, 1f);
            }
        }
    }

    // one leaf: a small pointed ellipse, anti-aliased, its upper half a little lighter
    static void Leaf(float cx, float cy, float len, float wid, float ang, Color c)
    {
        cx *= SC; cy *= SC; len *= SC; wid *= SC;
        float co = Mathf.Cos(ang), si = Mathf.Sin(ang), r = len + 1f, edge = Mathf.Max(wid, 0.9f);
        float bx = Mathf.Abs(co) * len + Mathf.Abs(si) * wid + 1f, by = Mathf.Abs(si) * len + Mathf.Abs(co) * wid + 1f; // the leaf's box
        int x0 = Mathf.FloorToInt(cx - bx), x1 = Mathf.CeilToInt(cx + bx), y0 = Mathf.FloorToInt(cy - by), y1 = Mathf.CeilToInt(cy + by);
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
        {
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy, u = (dx * co + dy * si) / len;
            if (u * u >= 1.2f) continue;
            float v = (-dx * si + dy * co) / (wid * (1f - 0.35f * u * u)), d2 = u * u + v * v;
            if (d2 >= 1.6f) continue;
            float a = Mathf.Clamp01((1f - d2) * 0.5f * edge + 0.5f); // (1 - d) ~ (1 - d^2) / 2 at the rim: no square root
            if (a > 0f) Put(x, y, c * (1f + 0.16f * dy / r), a);
        }
    }
    // a twig's worth of leaves scattered over a disc: the top and rim lighter, the lower inner ones in the cluster's own
    // shade, each leaf's shade and hue jittered (the "many small leaves" look, not a smooth blob)
    static void Cluster(float cx, float cy, float rad, Color col, float leaf, float fill)
    {
        if (spN > 0)
        {
            // one or two real leaf sprays fanned out from the cluster's centre, each its own shade and hue
            int ns = rad > 7.5f ? 2 : 1 + (R01() < 0.5f ? 1 : 0);
            for (int k = 0; k < ns; k++)
            {
                float a = R01() * 6.2832f, off = rad * (0.2f + 0.25f * R01());
                float sh = 0.84f + 0.24f * R01(), hue = (R01() - 0.5f) * 0.16f;
                var c = new Color(col.r * sh * (1f + hue), col.g * sh, col.b * sh * (1f - hue * 1.5f));
                Spray(cx + Mathf.Cos(a) * off, cy + Mathf.Sin(a) * off * 0.9f, rad * (1.7f + 0.5f * R01()), a + (R01() - 0.5f) * 1.2f, c);
            }
            return;
        }
        int n = Mathf.Max(3, (int)(rad * rad / (leaf * leaf) * fill));
        for (int k = 0; k < n; k++)
        {
            float a = R01() * 6.2832f, rr = Mathf.Sqrt(R01());
            float x = cx + Mathf.Cos(a) * rr * rad, y = cy + Mathf.Sin(a) * rr * rad * 0.9f;
            float sh = 0.8f + 0.26f * (y - cy) / rad + 0.1f * rr + (R01() - 0.5f) * 0.3f, hue = (R01() - 0.5f) * 0.16f;
            var c = new Color(col.r * sh * (1f + hue), col.g * sh, col.b * sh * (1f - hue * 1.5f));
            float l = leaf * (0.7f + 0.6f * R01());
            Leaf(x, y, l, l * (0.42f + 0.2f * R01()), R01() * 3.1416f, c);
        }
    }

    // leaf-spray sprites (Resources/Textures/leafspray.bytes: 1024 x 512 PNG, 4 x 2 cells of 256, one spray each), box-
    // filtered to SpS px per cell at load: alpha and the photo's own leaf shading (luminance / its mean), linear
    const int SpS = 64;
    static float[] spA, spL; static int spN;
    static void LoadSprays()
    {
        spN = 0; spA = spL = null;
        try
        {
            var ta = Resources.Load<TextAsset>("Textures/leafspray");
            if (ta == null) return;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            if (!ImageConversion.LoadImage(t, ta.bytes, false) || t.width != 1024 || t.height != 512) { Object.Destroy(t); return; }
            var px = t.GetPixels32(); Object.Destroy(t);
            const int Src = 256, F = Src / SpS;
            spA = new float[8 * SpS * SpS]; spL = new float[8 * SpS * SpS];
            for (int k = 0; k < 8; k++)
            {
                int cx0 = (k % 4) * Src, cy0 = 512 - Src - (k / 4) * Src; // (image row 0 is the bottom)
                double ls = 0, an = 0; int o = k * SpS * SpS;
                for (int y = 0; y < SpS; y++) for (int x = 0; x < SpS; x++)
                {
                    float a = 0, l = 0;
                    for (int j = 0; j < F; j++) for (int i = 0; i < F; i++)
                    {
                        var c = px[(cy0 + y * F + j) * 1024 + cx0 + x * F + i];
                        float al = c.a / 255f; a += al;
                        l += al * (0.299f * c.r + 0.587f * c.g + 0.114f * c.b) / 255f;
                    }
                    a /= F * F; spA[o + y * SpS + x] = a;
                    spL[o + y * SpS + x] = a > 1e-3f ? l / (F * F) / a : 0f;
                    ls += l / (F * F); an += a;
                }
                float ml = an > 0 ? (float)(ls / an) : 1f;
                for (int q = o; q < o + SpS * SpS; q++) spL[q] = spA[q] > 1e-3f ? Mathf.Clamp(Mathf.Pow(spL[q] / Mathf.Max(ml, 1e-3f), 2.2f), 0.45f, 1.7f) : 1f;
            }
            spN = 8;
        }
        catch (System.Exception) { spN = 0; }
    }
    static float SpBil(float[] a, int o, float x, float y)
    {
        x = Mathf.Clamp(x, 0f, SpS - 1.001f); y = Mathf.Clamp(y, 0f, SpS - 1.001f);
        int ix = (int)x, iy = (int)y; float fx = x - ix, fy = y - iy; int i = o + iy * SpS + ix;
        return Mathf.Lerp(Mathf.Lerp(a[i], a[i + 1], fx), Mathf.Lerp(a[i + SpS], a[i + SpS + 1], fx), fy);
    }
    // one spray, centre (cx, cy), "len" long (painting units), turned by ang; tinted c x the photo's leaf shading, a
    // little lighter on its upper side; soft (filtered) alpha, so the mips and alpha-to-coverage keep a clean edge
    static void Spray(float cx, float cy, float len, float ang, Color c)
    {
        cx *= SC; cy *= SC; len *= SC;
        int o = rnd.Next(spN) * SpS * SpS;
        float co = Mathf.Cos(ang), si = Mathf.Sin(ang), h = len * 0.5f, inv = SpS / len;
        float ext = h * (Mathf.Abs(co) + Mathf.Abs(si)) + 1f;
        int x0 = Mathf.FloorToInt(cx - ext), x1 = Mathf.CeilToInt(cx + ext), y0 = Mathf.FloorToInt(cy - ext), y1 = Mathf.CeilToInt(cy + ext);
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
        {
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
            float u = (dx * co + dy * si) * inv + SpS * 0.5f - 0.5f, v = (-dx * si + dy * co) * inv + SpS * 0.5f - 0.5f;
            if (u < -0.5f || v < -0.5f || u > SpS - 0.5f || v > SpS - 0.5f) continue;
            float a = SpBil(spA, o, u, v);
            if (a < 0.02f) continue;
            float lit = SpBil(spL, o, u, v) * (1f + 0.18f * dy / h);
            Put(x, y, c * lit, Mathf.Clamp01(a * 1.15f));
        }
    }

    struct Blob { public float x, y, z, r; public Color c; }
    static readonly System.Collections.Generic.List<Blob> blobs = new System.Collections.Generic.List<Blob>();
    // A crown: "lobes" sub-crowns (spheres) inside the envelope (cx, cy, rx, ry), each covered in leaf clusters. A cluster
    // is shaded as part of its lobe (lit from above and the front) and of the whole crown (clusters deep inside and low
    // down in the crown's own shade), and all are painted back to front: the gaps between the front clusters show the
    // dark interior, the outline is the ragged edge of many clusters (sky holes at the rim), never a disc.
    // shape: 0 round / ellipsoid, 1 flame (poplar: widest low down, narrowing to a point), 2 spreading (wide, flat-bottomed)
    static void Crown(float cx, float cy, float rx, float ry, int lobes, float clusterR, float leaf, Color col, int shape = 0, float dens = 1f)
    {
        blobs.Clear();
        var Ld = new Vector3(0.2f, 0.78f, 0.6f).normalized;
        for (int l = 0; l < lobes; l++)
        {
            float t = shape == 2 ? 0.3f + 0.65f * R01() : 0.12f + 0.8f * R01();      // height in the envelope (0 foot .. 1 top)
            float prof = shape == 1 ? Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.75f)), 0.8f) * (1f - 0.3f * t)
                       : shape == 2 ? Mathf.Sqrt(Mathf.Clamp01(1f - (t - 0.55f) * (t - 0.55f) * 3.2f))
                       : Mathf.Sqrt(Mathf.Clamp01(1f - (2f * t - 1f) * (2f * t - 1f)));
            prof = Mathf.Max(prof, 0.25f);
            float lr = (0.42f + 0.22f * R01()) * Mathf.Min(rx * (0.3f + 0.7f * prof), ry * 0.75f);
            float lx = cx + (R01() * 2f - 1f) * Mathf.Max(0f, rx * prof - lr * 0.75f), ly = cy - ry + 2f * ry * t, lz = (R01() * 2f - 1f) * rx * prof * 0.4f;
            ly = Mathf.Clamp(ly, cy - ry + lr * 0.8f, cy + ry - lr * 0.8f);
            if (l >= lobes - lobes / 6)
            {
                // a few small lobes out on the rim (branch ends breaking the outline)
                float a = (R01() * 1.5f - 0.25f) * Mathf.PI; lr = (0.16f + 0.1f * R01()) * Mathf.Min(rx, ry);
                lx = cx + Mathf.Cos(a) * (rx - lr * 0.6f); ly = cy + Mathf.Sin(a) * (ry - lr * 0.6f); lz = (R01() - 0.5f) * rx * 0.3f;
            }
            float hue = (R01() - 0.5f) * 0.22f; // lobes a little olive or yellow-green, a little blue-green
            int m = (int)(3.6f * lr * lr / (clusterR * clusterR) * dens) + 4;
            for (int q = 0; q < m; q++)
            {
                // a point on the lobe's surface (a little inside it)
                float z = R01() * 2f - 1f, ph = R01() * 6.2832f, s = Mathf.Sqrt(1f - z * z);
                var n = new Vector3(s * Mathf.Cos(ph), s * Mathf.Sin(ph), z);
                float rad = lr * (0.72f + 0.28f * R01());
                float px = lx + n.x * rad, py = ly + n.y * rad, pz = lz + n.z * rad;
                float lit = 0.3f + 0.7f * Mathf.Max(0f, Vector3.Dot(n, Ld));
                float ex = (px - cx) / rx, ey = (py - cy) / ry, ez = pz / rx, rc = Mathf.Sqrt(ex * ex + ey * ey + ez * ez);
                if (rc > 0.8f && R01() < 0.3f) continue;                                       // sky holes round the rim
                float u = Mathf.Clamp01((rc - 0.15f) / 0.85f), ao = 0.3f + 0.7f * u * u * (3f - 2f * u);       // deep inside the crown: shade
                ao *= 0.66f + 0.34f * Mathf.Clamp01((py - (cy - ry)) / (1.3f * ry));           // underside: shade
                float j = 0.9f + 0.2f * R01(), warm = hue + (lit > 0.8f ? (lit - 0.8f) * 0.6f : 0f); // sunlit tips a touch yellower
                var c = new Color(col.r * (1f + warm), col.g, col.b * (1f - warm), 1f) * (lit * ao * j);
                blobs.Add(new Blob { x = px, y = py, z = pz, r = clusterR * (0.75f + 0.5f * R01()), c = c });
            }
        }
        blobs.Sort((a, b) => a.z.CompareTo(b.z));
        for (int k = 0; k < blobs.Count; k++) { var b = blobs[k]; Cluster(b.x, b.y, b.r, b.c, leaf, 0.9f); }
        blobs.Clear();
    }

    static Texture2D foliage;
    // Leaf grade (Dec 12, from Gran Turismo references): real crowns read as a deep, muted olive-green with dark gaps
    // between lit clumps; ours were ~3x as saturated and bright in the gaps. Applied once to the atlas texels at load
    // (card atlas here, the model trees' leaf half in ModelLib.DecodeAtlas): no cost while racing. Linear colour.
    // LeafSat: share of the colour kept round the texel's luma; LeafVal: overall level; LeafCon: luma contrast
    // (lit clumps stay, the shade between them goes darker). Shots: leafsat= leafval= leafcon= (1, 1, 0 = as before).
    // (was 0.5 / 0.62, tuned on Spa / Monza against the GT shots; Adi, Dec 19, after Real Racing 3: the trees much darker,
    // a deep green, near black in the shade: 0.72 / 0.28, then "a touch lighter": 0.72 / 0.34, the texture only, no cost)
    public static float LeafSat = 0.72f, LeafVal = 0.34f, LeafCon = 0f;
    // ForestDark: the same for the woods painted into the land (the canopy from above, the forest floor's crowns, the far
    // hills' woods: RealWorld, RealWorldAerial, Environment's backdrop, FarSkyline's forested ridges). Load time only.
    // DebugShots forestdark= (1 = before)
    public static float ForestDark = 0.6f;
    public static void LeafGrade(float[] r, float[] g, float[] b, int from, int to)
    {
        if (LeafSat == 1f && LeafVal == 1f && LeafCon == 0f) return;
        const float Ym = 0.06f; // a typical lit leaf's luma (linear): the contrast pivot
        for (int i = from; i < to; i++)
        {
            float y = 0.2126f * r[i] + 0.7152f * g[i] + 0.0722f * b[i];
            float k = LeafVal * (LeafCon > 0f && y > 1e-5f ? Mathf.Pow(y / Ym, LeafCon) : 1f);
            k = Mathf.Min(k, 1.6f); // no blown highlights
            r[i] = (y + (r[i] - y) * LeafSat) * k; g[i] = (y + (g[i] - y) * LeafSat) * k; b[i] = (y + (b[i] - y) * LeafSat) * k;
        }
    }

    public static Texture2D Foliage()
    {
        if (foliage != null) return foliage;
        cr = new float[AW * AH]; cg = new float[AW * AH]; cb = new float[AW * AH]; ca = new float[AW * AH];
        if (!LoadCards()) PaintCards(); // rendered 3D trees (Resources/Textures/treecards.bytes, Tools/Trees); painted without the file

        // mean leaf colour per card (for tinting)
        var done = new bool[AW * AH];
        for (int k = 0; k < CardCount; k++)
        {
            int s = SlotOf[k], x0 = (s % 4) * CN, y0 = (s / 4) * CN; double r = 0, g = 0, b = 0; int n = 0;
            for (int y = 0; y < CN; y++) for (int x = 0; x < CN; x++)
            {
                int i = (y0 + y) * AW + x0 + x; if (ca[i] < 0.5f || cg[i] < cr[i] * 1.2f) continue;
                r += cr[i]; g += cg[i]; b += cb[i]; n++;
            }
            CardLeaf[k] = n > 0 ? new Color((float)(r / n), (float)(g / n), (float)(b / n)) : new Color(0.1f, 0.2f, 0.1f);
        }
        // colour into the cut-out texels: grown outwards from the leaves for a few texels, the rest the cell's mean leaf
        // colour, so filtering across the silhouette never blends in a foreign colour
        // (a frontier: each pass looks only at the texels next to the last pass's, not the whole 4 M texel atlas again;
        // the same result as a full scan per pass)
        for (int i = 0; i < done.Length; i++) done[i] = ca[i] > 0.004f;
        var grow = new System.Collections.Generic.List<int>(); var cand = new System.Collections.Generic.List<int>();
        var queued = new bool[AW * AH];
        for (int y = 0; y < AH; y++) for (int x = 0; x < AW; x++)
        {
            int i = y * AW + x; if (done[i]) continue;
            if ((x > 0 && done[i - 1] && (x - 1) / CN == x / CN) || (x < AW - 1 && done[i + 1] && (x + 1) / CN == x / CN)
                || (y > 0 && done[i - AW] && (y - 1) / CN == y / CN) || (y < AH - 1 && done[i + AW] && (y + 1) / CN == y / CN)) { cand.Add(i); queued[i] = true; }
        }
        for (int pass = 0; pass < 6 * (int)SC && cand.Count > 0; pass++)
        {
            grow.Clear();
            for (int q = 0; q < cand.Count; q++)
            {
                int i = cand[q], x = i % AW, y = i / AW; queued[i] = false;
                float r = 0, g = 0, b = 0; int n = 0;
                if (x > 0 && done[i - 1] && ((x - 1) / CN == x / CN)) { r += cr[i - 1]; g += cg[i - 1]; b += cb[i - 1]; n++; }
                if (x < AW - 1 && done[i + 1] && ((x + 1) / CN == x / CN)) { r += cr[i + 1]; g += cg[i + 1]; b += cb[i + 1]; n++; }
                if (y > 0 && done[i - AW] && ((y - 1) / CN == y / CN)) { r += cr[i - AW]; g += cg[i - AW]; b += cb[i - AW]; n++; }
                if (y < AH - 1 && done[i + AW] && ((y + 1) / CN == y / CN)) { r += cr[i + AW]; g += cg[i + AW]; b += cb[i + AW]; n++; }
                if (n == 0) continue;
                cr[i] = r / n; cg[i] = g / n; cb[i] = b / n; grow.Add(i);
            }
            cand.Clear();
            for (int q = 0; q < grow.Count; q++) done[grow[q]] = true;
            for (int q = 0; q < grow.Count; q++)
            {
                int i = grow[q], x = i % AW, y = i / AW;
                if (x > 0 && (x - 1) / CN == x / CN && !done[i - 1] && !queued[i - 1]) { queued[i - 1] = true; cand.Add(i - 1); }
                if (x < AW - 1 && (x + 1) / CN == x / CN && !done[i + 1] && !queued[i + 1]) { queued[i + 1] = true; cand.Add(i + 1); }
                if (y > 0 && (y - 1) / CN == y / CN && !done[i - AW] && !queued[i - AW]) { queued[i - AW] = true; cand.Add(i - AW); }
                if (y < AH - 1 && (y + 1) / CN == y / CN && !done[i + AW] && !queued[i + AW]) { queued[i + AW] = true; cand.Add(i + AW); }
            }
        }
        for (int k = 0; k < CardCount; k++)
        {
            int s = SlotOf[k], x0 = (s % 4) * CN, y0 = (s / 4) * CN;
            for (int y = 0; y < CN; y++) for (int x = 0; x < CN; x++)
            {
                int i = (y0 + y) * AW + x0 + x; if (done[i]) continue;
                cr[i] = CardLeaf[k].r * 0.8f; cg[i] = CardLeaf[k].g * 0.8f; cb[i] = CardLeaf[k].b * 0.8f;
            }
        }

        LeafGrade(cr, cg, cb, 0, AW * AH);

        // mip chain by hand: colour averaged by coverage (the cut-out fill never darkens the leaves), alpha remapped per
        // cell so each level keeps the full level's coverage at the cut-off (Castano): distant trees neither thin out
        // to sticks nor swell into blobs, and the alpha-to-coverage edge stays where the leaves are
        var tex = new Texture2D(AW, AH, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
        int w = AW, h = AH, cs = CN, mip = 0; float[] R = cr, G = cg, Bb = cb, A = ca;
        var cov = new float[CardCount]; var scratch = new float[CN * CN];
        var lut = new byte[4096]; for (int i = 0; i < 4096; i++) lut[i] = S(i / 4095f); // linear -> sRGB, a table: 700k texels
        for (int s = 0; s < CardCount; s++)
        {
            int n = 0, x0 = (s % 4) * CN, y0 = (s / 4) * CN;
            for (int y = 0; y < CN; y++) for (int x = 0; x < CN; x++) if (A[(y0 + y) * AW + x0 + x] >= 0.5f) n++;
            cov[s] = n / (float)(CN * CN);
        }
        // the cards' trimmed outlines (Outline): traced on mips 0 .. OutlineMips below, made after the chain
        var cardOf = new int[CardCount]; for (int k = 0; k < CardCount; k++) cardOf[SlotOf[k]] = k;
        bool trace = !NoTrim;
        if (trace) { olPts = new int[CardCount * 2][]; olN = new int[CardCount * 2]; for (int k = 0; k < olPts.Length; k++) olPts[k] = new int[4096]; }
        while (true)
        {
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(lut[(int)(Mathf.Clamp01(R[i]) * 4095f)], lut[(int)(Mathf.Clamp01(G[i]) * 4095f)], lut[(int)(Mathf.Clamp01(Bb[i]) * 4095f)], B(A[i]));
            if (trace && mip == 0)
                for (int s = 0; s < CardCount; s++) if (cov[s] > 0f) OutlineRows(cardOf[s], A, w, (s % 4) * cs, (s / 4) * cs, cs, OutlineCut);
            if (mip > 0 && cs >= 2)
                for (int s = 0; s < CardCount; s++)
                {
                    if (cov[s] <= 0f) continue;
                    int x0 = (s % 4) * cs, y0 = (s / 4) * cs, n = cs * cs, q = 0;
                    for (int y = 0; y < cs; y++) for (int x = 0; x < cs; x++) scratch[q++] = A[(y0 + y) * w + x0 + x];
                    System.Array.Sort(scratch, 0, n);
                    float t = Mathf.Clamp(scratch[Mathf.Clamp(n - Mathf.RoundToInt(cov[s] * n), 0, n - 1)], 0.03f, 0.97f);
                    // (remapped alpha over OutlineCut (< 0.5) <=> raw alpha over 2 OutlineCut t)
                    if (trace && mip <= OutlineMips) OutlineRows(cardOf[s], A, w, x0, y0, cs, 2f * OutlineCut * t);
                    for (int y = 0; y < cs; y++) for (int x = 0; x < cs; x++)
                    {
                        int i = (y0 + y) * w + x0 + x; float a = A[i];
                        a = a < t ? a * 0.5f / t : 0.5f + (a - t) * 0.5f / (1f - t);
                        px[i].a = B(a);
                    }
                }
            tex.SetPixels32(px, mip);
            if (w == 1 && h == 1) break;
            int nw = Mathf.Max(1, w / 2), nh = Mathf.Max(1, h / 2);
            var nR = new float[nw * nh]; var nG = new float[nw * nh]; var nB = new float[nw * nh]; var nA = new float[nw * nh];
            for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++)
            {
                int xa = Mathf.Min(x * 2, w - 1), xb = Mathf.Min(x * 2 + 1, w - 1), ya = Mathf.Min(y * 2, h - 1), yb = Mathf.Min(y * 2 + 1, h - 1);
                int i0 = ya * w + xa, i1 = ya * w + xb, i2 = yb * w + xa, i3 = yb * w + xb, o = y * nw + x;
                float sa = A[i0] + A[i1] + A[i2] + A[i3];
                if (sa > 0.01f)
                {
                    nR[o] = (R[i0] * A[i0] + R[i1] * A[i1] + R[i2] * A[i2] + R[i3] * A[i3]) / sa;
                    nG[o] = (G[i0] * A[i0] + G[i1] * A[i1] + G[i2] * A[i2] + G[i3] * A[i3]) / sa;
                    nB[o] = (Bb[i0] * A[i0] + Bb[i1] * A[i1] + Bb[i2] * A[i2] + Bb[i3] * A[i3]) / sa;
                }
                else { nR[o] = (R[i0] + R[i1] + R[i2] + R[i3]) * 0.25f; nG[o] = (G[i0] + G[i1] + G[i2] + G[i3]) * 0.25f; nB[o] = (Bb[i0] + Bb[i1] + Bb[i2] + Bb[i3]) * 0.25f; }
                nA[o] = sa * 0.25f;
            }
            R = nR; G = nG; Bb = nB; A = nA; w = nw; h = nh; cs /= 2; mip++;
        }
        if (trace) { for (int k = 0; k < CardCount * 2; k++) MakeOutline(k); olPts = null; olN = null; }
        // GPU-compressed (ETC2 on phones, DXT5 on desktop / WebGL; the hand-made mips are kept): 2.8 MB instead of 11 MB
        if (SystemInfo.SupportsTextureFormat(TextureFormat.ETC2_RGBA8) || SystemInfo.SupportsTextureFormat(TextureFormat.DXT5))
        { tex.Apply(false, false); tex.Compress(true); }
        tex.Apply(false, true);
        cr = cg = cb = ca = null; spA = spL = null; spN = 0;
        Bytes += AW * AH * 4 / 3; // (compressed: 1 byte per texel)
        return foliage = tex;
    }

    // The procedural cards (before the rendered ones; still the fallback): spruce, park tree, oak, poplar, umbrella pine,
    // palm and the two forest-edge groves painted as leaf clusters into cr / cg / cb / ca.
    static void PaintCards()
    {
        leafPh = LoadPhoto("grass"); barkPh = LoadPhoto("bark"); LoadSprays();
        rnd = new System.Random(5);
        Color bark = new Color(0.20f, 0.14f, 0.10f), palmBark = new Color(0.36f, 0.30f, 0.22f);
        Color barkDark = new Color(0.07f, 0.06f, 0.05f);                       // deciduous trunks: thin and dark, in the crown's shade
        Color leafMid = new Color(0.17f, 0.31f, 0.085f);                       // (the circuit's leaf colours ride in the vertex tint)

        // spruce: a straight trunk, drooping tiers of needle sprays that shorten towards the spire
        Cell(Card.Spruce);
        {
            Color dark = new Color(0.045f, 0.12f, 0.06f), lite = new Color(0.08f, 0.20f, 0.09f);
            Limb(128, 0, 128, 236, 9, 2, bark);
            for (float ty = 22; ty < 246; ty += 7f + R01() * 4f)
            {
                float f = (ty - 18f) / 232f, half = Mathf.Pow(1f - f, 0.95f) * 112f + 5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float len = half * (0.8f + 0.25f * R01()), droop = 10f + 16f * (1f - f);
                    for (float s = 0; s <= 1f; s += 0.07f)
                    {
                        float x = 128 + side * len * s, y = ty + 4f * s - droop * s * s;
                        float r = 3.5f + 7f * (1f - s) * (0.6f + 0.4f * (1f - f));
                        Leaves(x, y, r, Color.Lerp(dark, lite, 0.3f + 0.7f * s * R01()), 0.18f);
                    }
                }
                Leaves(128, ty + 2, 6 + 7 * (1 - f), dark, 0.05f);
            }
        }
        // round park tree: a thin dark trunk forking into limbs that show in the gaps, the crown from a fifth of the
        // height (the trunk mostly hidden by the lower foliage) to the top
        Cell(Card.Broadleaf);
        {
            Limb(128, 0, 127, 120, 7, 3.5f, barkDark);
            for (int b = 0; b < 6; b++) Limb(127, 58 + b * 11, 128 + (R01() - 0.5f) * 160f, 110 + R01() * 100f, 3.2f, 1f, barkDark);
            Crown(128, 145, 104, 99, 18, 8.5f, 2.0f, leafMid);
            for (int b = 0; b < 3; b++) Crown(128 + (R01() - 0.5f) * 70f, 52 + R01() * 14f, 24, 18, 2, 6.5f, 1.9f, leafMid * 0.82f);
        }
        // broad spreading tree (oak, plane): short trunk, low heavy limbs, a wide crown flatter at the bottom
        Cell(Card.Oak);
        {
            Limb(128, 0, 126, 76, 10, 7, barkDark);
            Limb(126, 66, 52, 118, 5, 1.5f, barkDark); Limb(127, 70, 204, 124, 5, 1.5f, barkDark); Limb(126, 74, 112, 160, 4, 1.5f, barkDark); Limb(127, 72, 150, 150, 4, 1.5f, barkDark);
            Crown(128, 148, 116, 88, 22, 9f, 2.1f, leafMid * 0.95f, 2);
        }
        // Lombardy poplar: a tall narrow flame on a slim stem
        Cell(Card.Poplar);
        {
            Limb(128, 0, 128, 190, 5, 1.5f, barkDark);
            Crown(128, 134, 40, 112, 28, 6.5f, 1.8f, new Color(0.15f, 0.30f, 0.09f), 1, 1.2f);
        }
        // umbrella pine: a tall, slightly bent bare trunk forking into a wide flat crown
        Cell(Card.Pine);
        {
            Limb(128, 0, 122, 120, 13, 9, bark); Limb(122, 120, 128, 160, 9, 7, bark);
            Limb(126, 150, 70, 178, 7, 3, bark); Limb(126, 152, 190, 180, 7, 3, bark); Limb(128, 158, 128, 190, 6, 3, bark);
            Color deep = new Color(0.05f, 0.12f, 0.05f), leaf = new Color(0.12f, 0.24f, 0.08f);
            for (int layer = 0; layer < 2; layer++)
                for (int k = 0; k < 60; k++)
                {
                    float a = R01() * 6.283f, rr = Mathf.Sqrt(R01());
                    float x = 128 + Mathf.Cos(a) * rr * 112f, y = 192 + Mathf.Sin(a) * rr * 36f * (Mathf.Sin(a) > 0 ? 1f : 0.7f);
                    var c = Color.Lerp(deep, leaf, Mathf.Clamp01(0.3f + 0.4f * layer + (y - 170f) / 80f));
                    for (int q = 0; q < 4; q++) Leaves(x + (R01() - 0.5f) * 22f, y + (R01() - 0.5f) * 10f, 7f + R01() * 7f, c, 0.16f);
                }
        }
        // palm: a curved ringed trunk and a crown of arching fronds with leaflets
        Cell(Card.Palm);
        {
            float px0 = 0, py0 = 0;
            for (int s = 0; s <= 40; s++)
            {
                float t = s / 40f, x = 120 + 18f * t * t, y = t * 178f;
                if (s > 0) Limb(px0, py0, x, y, Mathf.Lerp(12, 8, t), Mathf.Lerp(12, 8, t), palmBark * (s % 3 == 0 ? 0.75f : 1f));
                px0 = x; py0 = y;
            }
            Color frond = new Color(0.12f, 0.26f, 0.07f), frondLite = new Color(0.22f, 0.36f, 0.10f);
            float hx = 138, hy = 180;
            for (int f = 0; f < 11; f++)
            {
                float a = -0.2f + f * (3.54f / 10f) + (R01() - 0.5f) * 0.2f;   // fan from right round over the top to the left
                float dirx = Mathf.Cos(a), len = 95f + R01() * 25f;
                float qx = hx, qy = hy;
                for (int s = 1; s <= 28; s++)
                {
                    float t = s / 28f;
                    float x = hx + dirx * len * t, y = hy + (Mathf.Sin(a) * 0.55f + 0.25f) * len * t - 75f * t * t * (0.6f + 0.4f * Mathf.Abs(dirx));
                    Limb(qx, qy, x, y, 3f, 2f, frond * 0.8f);
                    // leaflets either side, hanging down
                    float ll = 22f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.15f)) + 3f;
                    var lc = Color.Lerp(frond, frondLite, R01());
                    Limb(x, y, x - dirx * 4f + 3f, y - ll, 2.6f, 1.2f, lc);
                    Limb(x, y, x + dirx * 3f - 3f, y - ll * 0.9f, 2.6f, 1.2f, lc * 0.85f);
                    qx = x; qy = y;
                }
            }
            Leaves(hx, hy - 4, 9, new Color(0.18f, 0.12f, 0.06f), 0f); // the coconuts / frond bases
        }
        // forest edge, two strips: tall crowns of mixed height at the back (darker, deeper in the wood), a middle row,
        // dark trunks between, and a dense understorey of bushes to the ground in front. Crowns stay inside the cell so the
        // sides are ragged outlines (neighbouring band cards overlap them), never a straight cut.
        for (int g = 0; g < 2; g++)
        {
            Cell(g == 0 ? Card.Grove : Card.Grove2);
            Color back = leafMid * (g == 0 ? 0.74f : 0.66f), midC = leafMid * 0.9f, bush = leafMid * 0.7f;
            for (int k = 0; k < 4; k++)
            {
                bool pop = g == 1 && (k == 1 || k == 3);
                float rx = pop ? 26f : 44f + R01() * 16f, ry = pop ? 104f : 66f + R01() * 26f;
                float x = Mathf.Clamp(36f + k * 61f + (R01() - 0.5f) * 20f, rx + 5f, 251f - rx), y = Mathf.Min(150f + R01() * 30f, 250f - ry);
                if (pop) y = 250f - ry;
                Crown(x, y, rx, ry, pop ? 12 : 12, pop ? 6.5f : 8f, 1.9f, pop ? back * 1.08f : back, pop ? 1 : 0);
            }
            for (int k = 0; k < 4; k++) { float x = 40f + k * 58f + (R01() - 0.5f) * 16f; Limb(x, 20f, x + (R01() - 0.5f) * 8f, 110f + R01() * 40f, 3.5f, 1.8f, barkDark); }
            for (int k = 0; k < 3; k++)
            {
                float rx = 42f + R01() * 12f, x = Mathf.Clamp(66f + k * 62f + (R01() - 0.5f) * 24f, rx + 5f, 251f - rx);
                Crown(x, 98f + R01() * 22f, rx, 58f + R01() * 14f, 10, 8f, 1.9f, midC);
            }
            for (int k = 0; k < 10; k++)
            {
                float rx = 22f + R01() * 8f, x = Mathf.Clamp(22f + k * 24f + (R01() - 0.5f) * 10f, rx + 3f, 253f - rx);
                Crown(x, 26f + R01() * 14f, rx, 34f + R01() * 8f, 6, 6.5f, 1.8f, bush * (0.9f + 0.2f * R01()), 0, 2.2f);
            }
        }
        // the second / third shapes: copies of their species' cell (only the rendered cards have shapes of their own)
        for (int k = 8; k < CardCount; k++)
        {
            int sd = SlotOf[k], ss = SlotOf[SpeciesOf[k]], xd = (sd % 4) * CN, yd = (sd / 4) * CN, xs = (ss % 4) * CN, ys = (ss / 4) * CN;
            for (int y = 0; y < CN; y++)
            {
                int i0 = (ys + y) * AW + xs, i1 = (yd + y) * AW + xd;
                System.Array.Copy(cr, i0, cr, i1, CN); System.Array.Copy(cg, i0, cg, i1, CN); System.Array.Copy(cb, i0, cb, i1, CN); System.Array.Copy(ca, i0, ca, i1, CN);
            }
        }
    }

    // The rendered cards (Tools/Trees: 3D trees grown and path-traced offline, photo leaf sprays, packed by pack_cards.py):
    // "F2TC", uint32 + JPEG colour, uint32 + PNG alpha, 2048 x 2048 in this atlas's layout, colour straight (not
    // premultiplied), the leaves' mean per card matched to the painted card's species (same tints on every circuit).
    // Decoded into cr / cg / cb / ca (linear); the dilation, CardLeaf and the hand-made mips below run on them as on the
    // painting. Same format and draw: no cost per frame. false = no / bad file (an old 2048 x 1024 file too).
    public static bool NoTreeCards; // shot / A-B switch (DebugShots treecards=0): the painted cards
    static bool LoadCards()
    {
        if (NoTreeCards) return false;
        try
        {
            var ta = Resources.Load<TextAsset>("Textures/treecards");
            if (ta == null) return false;
            var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes));
            if (r.ReadByte() != 'F' || r.ReadByte() != '2' || r.ReadByte() != 'T' || r.ReadByte() != 'C') return false;
            var jpg = r.ReadBytes((int)r.ReadUInt32()); var png = r.ReadBytes((int)r.ReadUInt32());
            Resources.UnloadAsset(ta);
            var tc = new Texture2D(2, 2, TextureFormat.RGBA32, false, false); var tl = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            bool ok = ImageConversion.LoadImage(tc, jpg, false) && ImageConversion.LoadImage(tl, png, false) && tc.width == AW && tc.height == AH && tl.width == AW && tl.height == AH;
            if (ok)
            {
                var pc = tc.GetPixels32(); var pa = tl.GetPixels32();
                var lut = new float[256]; for (int i = 0; i < 256; i++) { float c = i / 255f; lut[i] = c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f); }
                for (int i = 0; i < pc.Length; i++) { cr[i] = lut[pc[i].r]; cg[i] = lut[pc[i].g]; cb[i] = lut[pc[i].b]; ca[i] = pa[i].r / 255f; }
            }
            Object.Destroy(tc); Object.Destroy(tl);
            return ok;
        }
        catch (System.Exception e) { Debug.LogWarning("EnvTex: tree cards: " + e.Message); return false; }
    }

    // ---------------------------------------------------------------- undergrowth tiles (ModelLib's model atlas)
    // Two 256 x 256 cut-out tiles painted into a free corner of the model atlas (Resources/Models/atlas.bytes, 2048 x
    // 2048; texture rows 0..255 = v 0..0.125, x 1536..2047: alpha 0 there in the shipped atlas, checked before painting),
    // so the undergrowth cards (RealWorld.Undergrowth: the tall-grass band at the fence feet, grass clumps and ferns in
    // the woods) share the model trees' material and draws:
    //   tile 0 (x 1536)  tall uncut grass: ~200 blades from the foot, dark green at the base to pale straw tips, some
    //                    leaning, some dry, a few seed heads; ragged top
    //   tile 1 (x 1792)  a fern (bracken / male fern): fronds arching out of one crown, pinnae shrinking to the tips
    // The colour is the final look (cards tint near 1). Cut-out texels carry the tile's mean colour (no dark mip fringe).
    public const int UnderX = 1536, UnderTile = 256;
    static float[] ur, ug, ub, ua;
    // false: the corner is not free in this atlas (nothing painted; no undergrowth cards)
    public static bool PaintUnder(Color32[] px, int w, int h)
    {
        if (px == null || w != 2048 || h < UnderTile) return false;
        for (int y = 0; y < UnderTile; y++)
            for (int x = UnderX; x < UnderX + 2 * UnderTile; x++) if (px[y * w + x].a > 8) return false;
        int n = UnderTile * UnderTile;
        ur = new float[n]; ug = new float[n]; ub = new float[n]; ua = new float[n];
        var r = new System.Random(41);
        // ---- tile 0: tall grass
        for (int b = 0; b < 210; b++)
        {
            float x0 = 6f + (float)r.NextDouble() * 244f, hh = (0.32f + 0.66f * Mathf.Pow((float)r.NextDouble(), 0.6f)) * 250f;
            float lean = ((float)r.NextDouble() - 0.5f) * 0.7f, bend = ((float)r.NextDouble() - 0.5f) * 0.9f, w0 = 1.3f + 1.7f * (float)r.NextDouble();
            bool dry = r.NextDouble() < 0.22;
            float sh = 0.8f + 0.4f * (float)r.NextDouble();
            Color c0 = new Color(0.10f, 0.16f, 0.05f) * sh, c1 = dry ? new Color(0.60f, 0.53f, 0.33f) * sh : new Color(0.38f, 0.44f, 0.17f) * sh;
            int steps = Mathf.CeilToInt(hh / 0.6f); float px0 = 0, py0 = 0;
            for (int s = 0; s <= steps; s++)
            {
                float t = (float)s / steps, x = x0 + (lean * t + bend * t * t) * hh, y = t * hh;
                float wd = w0 * (1f - 0.85f * t);
                UDisc(x, y, wd * 0.5f, Color.Lerp(c0, c1, Mathf.Pow(t, 0.8f)), 1f);
                px0 = x; py0 = y;
            }
            // seed heads on some of the tall ones: a loose pale spike
            if (hh > 170f && r.NextDouble() < 0.3)
                for (int k = 0; k < 14; k++)
                    UDisc(px0 + ((float)r.NextDouble() - 0.5f) * 5f, py0 - k * 2.2f, 1.4f, new Color(0.62f, 0.56f, 0.38f) * sh, 1f);
        }
        UFlush(px, w, UnderX);
        // ---- tile 1: a fern
        System.Array.Clear(ur, 0, n); System.Array.Clear(ug, 0, n); System.Array.Clear(ub, 0, n); System.Array.Clear(ua, 0, n);
        int fronds = 11;
        for (int f = 0; f < fronds; f++)
        {
            float a0 = -1.2f + 2.4f * (f + 0.5f) / fronds + ((float)r.NextDouble() - 0.5f) * 0.25f; // from the vertical
            float len = 150f + 95f * (float)r.NextDouble() * (1f - 0.5f * Mathf.Abs(a0)), sh = 0.8f + 0.35f * (float)r.NextDouble();
            Color stem = new Color(0.14f, 0.20f, 0.06f) * sh, leaf = new Color(0.16f, 0.29f, 0.07f) * sh, tip = new Color(0.27f, 0.39f, 0.10f) * sh;
            float x = 128f + a0 * 10f, y = 2f, ang = a0 * 0.75f; int steps = Mathf.CeilToInt(len / 1.2f);
            for (int s = 0; s <= steps; s++)
            {
                float t = (float)s / steps;
                ang = a0 * (0.75f + 0.9f * t); // the frond arches out and droops towards its tip
                x += Mathf.Sin(ang) * 1.2f; y += Mathf.Cos(ang) * 1.2f;
                UDisc(x, y, 1.1f * (1f - 0.6f * t), stem, 1f);
                // pinnae: pairs every ~5 px, longest at mid-frond, slanting forwards
                if (s % 4 == 0 && t > 0.1f)
                {
                    float pl = 34f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Min(1f, (t - 0.1f) / 0.92f)), 0.7f) * (1f - 0.25f * t);
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        float pa = ang + sd * 1.15f, ex = x, ey = y; int ps = Mathf.CeilToInt(pl / 1.1f);
                        for (int q = 0; q <= ps; q++)
                        {
                            float u = (float)q / Mathf.Max(1, ps);
                            ex += Mathf.Sin(pa - sd * 0.35f * u) * 1.1f; ey += Mathf.Cos(pa - sd * 0.35f * u) * 1.1f;
                            UDisc(ex, ey, 2.3f * (1f - 0.75f * u) * (1f - 0.4f * t) + 0.4f, Color.Lerp(leaf, tip, u * 0.6f + t * 0.4f), 1f);
                        }
                    }
                }
            }
        }
        UFlush(px, w, UnderX + UnderTile);
        ur = ug = ub = ua = null;
        return true;
    }
    // an anti-aliased disc, painted "over" (the colour of soft edges is the disc's own)
    static void UDisc(float cx, float cy, float rad, Color c, float a)
    {
        rad = Mathf.Max(rad, 0.45f);
        int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - rad - 1)), x1 = Mathf.Min(UnderTile - 1, Mathf.CeilToInt(cx + rad + 1));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - rad - 1)), y1 = Mathf.Min(UnderTile - 1, Mathf.CeilToInt(cy + rad + 1));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy, cov = Mathf.Clamp01(rad + 0.5f - Mathf.Sqrt(dx * dx + dy * dy)) * a;
                if (cov <= 0.002f) continue;
                int i = y * UnderTile + x; float na = cov + ua[i] * (1f - cov), k = cov / na;
                ur[i] += (c.r - ur[i]) * k; ug[i] += (c.g - ug[i]) * k; ub[i] += (c.b - ub[i]) * k; ua[i] = na;
            }
    }
    // the painted tile into the atlas at (ox, 0); cut-out texels take the tile's mean colour
    static void UFlush(Color32[] px, int w, int ox)
    {
        double sr = 0, sg = 0, sb = 0, sa = 0;
        for (int i = 0; i < ua.Length; i++) { sr += ur[i] * ua[i]; sg += ug[i] * ua[i]; sb += ub[i] * ua[i]; sa += ua[i]; }
        float mr = (float)(sr / System.Math.Max(sa, 1e-3)), mg = (float)(sg / System.Math.Max(sa, 1e-3)), mb = (float)(sb / System.Math.Max(sa, 1e-3));
        for (int y = 0; y < UnderTile; y++)
            for (int x = 0; x < UnderTile; x++)
            {
                int i = y * UnderTile + x; float a = ua[i];
                float rr = Mathf.Lerp(mr, ur[i], a), gg = Mathf.Lerp(mg, ug[i], a), bb = Mathf.Lerp(mb, ub[i], a);
                // edge texels fully transparent (the card's rim never shows a sliver of the neighbour tile)
                if (x == 0 || x == UnderTile - 1 || y == UnderTile - 1) a = 0f;
                px[y * w + ox + x] = new Color32((byte)(Mathf.Clamp01(rr) * 255f + 0.5f), (byte)(Mathf.Clamp01(gg) * 255f + 0.5f), (byte)(Mathf.Clamp01(bb) * 255f + 0.5f), (byte)(Mathf.Clamp01(a) * 255f + 0.5f));
            }
    }
}
