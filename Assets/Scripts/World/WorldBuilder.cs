// WorldBuilder.cs — builds the circuit and the playground pad from code (no scene editing needed).
// Physics (x, y) maps to Unity (x, height, y). Track left normal (nx, ny) -> Unity (nx, 0, ny).
using System.Collections.Generic;
using FormulaSim;
using System.Collections;
using UnityEngine;
using static ProcNoise;

public static class WorldBuilder
{
    // the load log (GameManager.SessionLoadStep): where the last piece of a paced load stopped (file tag, line); no allocation
    public static string LoadFile = ""; public static int LoadLine;
    public static void LoadMark(string file, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) { LoadFile = file; LoadLine = line; }

    public const float Kerb = 1.4f;
    // playground: 800 x 480 m pad south of the circuit (same place as the web version)
    public static Rect Pad = new Rect(250 - 400, -560 - 240, 800, 480); // placed next to each circuit in Build
    public static Vector2 PadStart => new Vector2(Pad.xMin + 40, Pad.center.y);
    // the playground's pad and its markings (one object): shown only in the playground (GameManager.LoadMap)
    static GameObject PadRoot;
    public static void ShowPad(bool on) { if (PadRoot != null && PadRoot.activeSelf != on) PadRoot.SetActive(on); }

    static Material baseMat;
    // true when Road.shader draws the road (asphalt, rubber, lines, kerbs, grid); Scenery.Rubber then adds no overlay
    public static bool RoadShaded;
    // graphics level the world is built for: 1 Low, 2 Medium, 3 High, 4 Ultra (GameManager's "gfx" setting; Auto = Medium,
    // or Low once Auto has stepped down to it). Set in Build from LiveGfx.
    public static int Gfx = 2;
    // The level the game is running at now. GameManager.SetGraphics (start, every settings change, Auto's step down)
    // leaves a signature no Unity default quality level has: shadowDistance 55 (Low/Medium), 90 (High) or 120 (Ultra), anisotropic
    // filtering Disable on Low and ForceEnable on Medium/High. That live state wins over PlayerPrefs "gfx", which
    // StartSession only saves after it has built the world (so a level just changed in the menu is not there yet).
    // Before the first SetGraphics (GameManager.Start's own build) the pref is still what Start loaded, so it is used
    // (DebugShots writes the shot level into it first). Auto (0) without the signature = Medium.
    public static int LiveGfx
    {
        get
        {
            float sd = QualitySettings.shadowDistance;
            if (sd == 120f) return 4;
            if (sd == 55f || sd == 90f)
            {
                var af = QualitySettings.anisotropicFiltering;
                if (af == AnisotropicFiltering.Disable) return 1;
                return sd == 90f ? 3 : 2; // Enable or ForceEnable (SetGraphics now uses Enable on Medium/High)
            }
            int s = PlayerPrefs.GetInt("gfx", 0);
            return s == 0 ? 2 : Mathf.Clamp(s, 1, 4);
        }
    }
    // the world on screen was built for another level than the game now runs at (GameManager.LoadMap can rebuild on it)
    public static bool Stale => LiveGfx != Gfx;
    // the baked vertex lighting will run (same test as LightBake.Begin): vertex-colour tints and the fence shader work
    public static bool BakeReady;
    // ---------------------------------------------------------------- hills
    // Height of the ground at a point (0 everywhere on a flat circuit). The road, scenery and cars all use it.
    public static HeightField Height;
    public static float H(double x, double y) => Height == null ? 0f : (float)Height.Sample(x, y);
    // Bridges (HeightField: one leg over another, Thunder Hills). H is the top surface; where the two legs overlap, things
    // that belong to one of them take its own level: HOn for something built at track point i, HAlong for something
    // facing along (dx, dy) (a car). Without bridges both are H.
    public static float HOn(int i, double x, double y) => Height == null ? 0f : (float)Height.SampleOn(x, y, i);
    public static float HAlong(double x, double y, double dx, double dy) => Height == null ? 0f : (float)Height.SampleAlong(x, y, dx, dy);
    // under (or on) a bridge deck: trackside dressing keeps out (the bridge has its own parapets)
    public static bool UnderBridge(float x, float z) => Height != null && Height.HasBridges && Height.Sample(x, z) - Height.Ground(x, z) > 1.0;
    // what Drape's H misses for a vertex of a track-following mesh built at track point i (0 away from bridges)
    static float Dk(int i, double x, double y) => Height == null || !Height.HasBridges ? 0f : (float)(Height.SampleOn(x, y, i) - Height.Sample(x, y));

    // Lay everything under "root" onto the hills: meshes built in world coordinates get every vertex lifted,
    // placed objects (trees, cones) are lifted as a whole.
    public static void Drape(GameObject root)
    {
        if (Height == null) return;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var tr = mf.transform;
            if (mf.name == "Terrain" || mf.name == "Harbour" || mf.name.StartsWith("Env")) continue; // built at their final height already
            if (tr.localToWorldMatrix.isIdentity)
            {
                var mesh = mf.sharedMesh; if (mesh == null) continue;
                var v = mesh.vertices;
                for (int i = 0; i < v.Length; i++) v[i].y += H(v[i].x, v[i].z);
                mesh.vertices = v; if (mf.name != "Trees") mesh.RecalculateNormals(); mesh.RecalculateBounds(); // (tree cards carry hand-made normals)
            }
            else { var p = tr.position; p.y += H(p.x, p.z); tr.position = p; }
        }
    }

    static Material diffuseMat; static bool diffuseTried;

    public static Material Mat(Color c, Texture2D tex = null, float smooth = 0.1f, float metal = 0f)
    {
        if (baseMat == null) baseMat = Resources.Load<Material>("Base");
        // matt surfaces (road, grass, walls, buildings) use the simple diffuse shader: it looks the same there and
        // costs a fraction of the full shader on a phone. Shiny things (car paint, metal) keep the full one.
        if (!diffuseTried) { diffuseTried = true; diffuseMat = Resources.Load<Material>("Diffuse"); }
        if (diffuseMat != null && smooth <= 0.3f && metal <= 0f)
        {
            var d = new Material(diffuseMat) { color = c };
            if (tex != null) d.mainTexture = tex;
            return d;
        }
        var m = new Material(baseMat) { color = c };
        if (tex != null) m.mainTexture = tex;
        m.SetFloat("_Glossiness", smooth);
        m.SetFloat("_Metallic", metal);
        return m;
    }

    // self-lit material (brake lights, start lights); falls back to a plain one if the build has no Glow material
    static Material glowMat;
    public static Material Glow(Color c, Color emission)
    {
        if (glowMat == null) glowMat = Resources.Load<Material>("Glow");
        if (glowMat == null) return Mat(c, null, 0.9f);
        var m = new Material(glowMat) { color = c };
        m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission);
        return m;
    }

    // ---------------------------------------------------------------- procedural textures
    // Hash, Fbm: shared, byte-identical copies in ProcNoise.cs (using static ProcNoise)
    public static Texture2D Tex(int w, int h, System.Func<float, float, int, int, Color32> f)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f((float)x / w, (float)y / h, x, y);
        t.SetPixels32(px); t.Apply(true, true);
        return t;
    }
    static byte B(float v) => (byte)Mathf.Clamp(v, 0, 255);

    // tyre: dark rubber, slightly lighter worn tread, yellow sidewall band (generic compound marking)
    public static Texture2D TyreTex() => Tex(64, 4, (u, v, x, y) =>
    {
        bool band = (u > 0.07f && u < 0.13f) || (u > 0.87f && u < 0.93f);
        bool tread = u > 0.3f && u < 0.7f;
        return band ? new Color32(235, 200, 40, 255) : tread ? new Color32(30, 30, 32, 255) : new Color32(16, 16, 18, 255);
    });

    static Material shadowMat;
    public static Material ShadowMat()
    {
        if (shadowMat != null) return shadowMat;
        shadowMat = new Material(Resources.Load<Material>("Shadow"));
        shadowMat.mainTexture = Tex(64, 128, (u, v, x, y) =>
        {
            float dx = (u - 0.5f) * 2, dy = (v - 0.5f) * 2, d = Mathf.Sqrt(dx * dx * 1.1f + dy * dy * 0.9f);
            float a = Mathf.Clamp01(1 - d); a = a * a * (3 - 2 * a);
            return new Color32(0, 0, 0, (byte)(a * 200));
        });
        shadowMat.mainTexture.wrapMode = TextureWrapMode.Clamp;
        return shadowMat;
    }

    public static Texture2D AsphaltTex() => Tex(256, 256, (u, v, x, y) =>
    {
        float c = 54 + Fbm(u, v, 8, 3, 21) * 16 + Fbm(u, v, 64, 2, 5) * 18;
        float r = Hash(x, y, 77);
        if (r > 0.985f) c += 55; else if (r > 0.95f) c += 22; else if (r < 0.04f) c -= 18;
        return new Color32(B(c), B(c + 1), B(c + 4), 255);
    });
    // Road.shader's asphalt, four grey layers in one tiling texture (all tile seamlessly):
    //  R = aggregate grain (fine stones, pores), read at 5 m per tile
    //  G = metre-scale blotches, B = soft resurfaced patches (read again at ~43 m per tile, to hide the repeat)
    //  A = bright stones that catch the sun
    public static Texture2D RoadTex() => Tex(256, 256, (u, v, x, y) =>
    {
        float f = Fbm(u, v, 64, 2, 5), h = Hash(x, y, 77), h2 = Hash(x >> 1, y >> 1, 91);
        float g = 0.5f + (f - 0.5f) * 0.9f, stone = 0;
        if (h2 > 0.93f) { g += 0.22f + 0.1f * h; stone = 0.6f + 0.4f * h; }
        else if (h > 0.985f) { g += 0.3f; stone = 1; }
        else if (h < 0.05f) g -= 0.22f;
        float blot = 0.5f + (Fbm(u, v, 4, 4, 21) - 0.5f) * 2.4f;
        float pf = Fbm(u, v, 2, 3, 33), patch = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.55f, 0.62f, pf));
        return new Color32(B(g * 255), B(blot * 255), B(patch * 255), B(stone * 255));
    });
    // grass (or whatever covers the ground: dry grass, sand, paving) in the circuit's ground colour (Environment.cs)
    public static Texture2D GrassTex() => GrassTex(new Color(62 / 255f, 112 / 255f, 44 / 255f));
    public static Texture2D GrassTex(Color c) => Tex(256, 256, (u, v, x, y) =>
    {
        float r = Hash(x, y, 31);
        float k = 0.75f + Fbm(u, v, 6, 4, 9) * 0.35f + Fbm(u, v, 64, 2, 13) * 0.2f + (r > 0.9f ? 0.12f : r < 0.08f ? -0.12f : 0);
        return new Color32(B(c.r * 255 * k), B(c.g * 255 * k), B(c.b * 255 * k), 255);
    });
    // (astroturf, gravel and the other scenery surfaces: EnvTex.cs)
    static Texture2D KerbTex() => Tex(32, 64, (u, v, x, y) =>
    {
        bool red = v < 0.5f; float edge = Mathf.Min(u, 1 - u), lip = Mathf.Clamp(edge * 9, 0.55f, 1);
        float k = lip * (0.85f + Fbm(u, v, 8, 2, 7) * 0.2f);
        return red ? new Color32(B(205 * k), B(32 * k), B(38 * k), 255) : new Color32(B(238 * k), B(238 * k), B(234 * k), 255);
    });

    // ---------------------------------------------------------------- meshes
    static Vector3 W(double x, double y, float h = 0) => new Vector3((float)x, h, (float)y);
    // the same for a vertex of the mesh along track point i (on its own leg's level where two legs cross: Dk)
    static Vector3 WT(int i, double x, double y, float h) => new Vector3((float)x, h + Dk(i, x, y), (float)y);

    // strip along the track between lateral offsets a and b (+ = left), i0..i1 inclusive
    static void Strip(Track t, int i0, int i1, float a, float b, float h, float vScale, List<Vector3> v, List<Vector2> uv, List<int> tri, float hOuter = float.NaN)
    {
        float left = Mathf.Max(a, b), right = Mathf.Min(a, b);
        float hl = a >= b ? h : (float.IsNaN(hOuter) ? h : hOuter), hr = a >= b ? (float.IsNaN(hOuter) ? h : hOuter) : h;
        int start = v.Count;
        for (int i = i0; i <= i1; i++)
        {
            var p = t.pts[i % t.N];
            v.Add(WT(i, p.x + p.nx * left, p.y + p.ny * left, hl));
            v.Add(WT(i, p.x + p.nx * right, p.y + p.ny * right, hr));
            float vv = (float)(i * t.ds) / vScale; uv.Add(new Vector2(0, vv)); uv.Add(new Vector2(1, vv));
            if (i < i1)
            {
                int k = start + (i - i0) * 2; // k = left, k+1 = right, k+2 = next left, k+3 = next right
                tri.Add(k); tri.Add(k + 2); tri.Add(k + 1);
                tri.Add(k + 2); tri.Add(k + 3); tri.Add(k + 1);
            }
        }
    }
    public static GameObject MeshObj(string name, List<Vector3> v, List<Vector2> uv, List<int> tri, Material m, bool shadows = true, List<Vector2> uv2 = null)
    {
        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(v); mesh.SetUVs(0, uv); if (uv2 != null) mesh.SetUVs(2, uv2); // (channel 2: static batching may treat channel 1 as lightmap UVs)
        mesh.SetTriangles(tri, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = shadows;
        return go;
    }

    // Dirt at the road's edges, per track point: (left, right) 0..1 (Road.shader uv3). Stones and dust thrown onto the
    // asphalt and the kerbs beside the gravel traps (strongest where a trap ends: cars rejoining drag it back on), and
    // grass dirt and dust dragged on along the outside of the corner exits, where cars run wide; a faint base elsewhere
    // that drifts along the lap, so no stretch of edge is perfectly clean.
    static Vector2[] EdgeDirt(Track t)
    {
        int N = t.N; float ds = (float)t.ds;
        var outp = new Vector2[N];
        var src = new float[2, N];
        bool gravel = t.runL != null && t.runR != null;
        for (int i = 0; i < N; i++)
        {
            if (gravel)
            {
                src[0, i] = t.runL[i] == SurfaceType.Gravel ? 0.75f : 0f;
                src[1, i] = t.runR[i] == SurfaceType.Gravel ? 0.75f : 0f;
            }
            // the outside of a corner (left-hand bend, curv > 0: the outside is on the right)
            float k = (float)t.pts[i].curv, w = Mathf.Clamp01((Mathf.Abs(k) - 1f / 400f) * 90f) * 0.55f;
            int o = k > 0 ? 1 : 0;
            if (w <= 0f) continue;
            int after = Mathf.RoundToInt(70f / ds);
            for (int j = Mathf.RoundToInt(10f / ds); j <= after; j++)
            {
                int q = (i + j) % N; float f = w * (1f - (float)j / (after + 1));
                if (f > src[o, q]) src[o, q] = f;
            }
        }
        // spread along the lap (gravel: ~25 m either way, a little longer downstream where it is dragged back on)
        int back = Mathf.Max(1, Mathf.RoundToInt(18f / ds)), fwd = Mathf.Max(1, Mathf.RoundToInt(30f / ds));
        for (int s = 0; s < 2; s++)
            for (int i = 0; i < N; i++)
            {
                float m = 0f;
                for (int j = -fwd; j <= back; j++)
                {
                    float sv = src[s, ((i + j) % N + N) % N]; if (sv <= m) continue;
                    float f = j < 0 ? 1f + (float)j / (fwd + 1) : 1f - (float)j / (back + 1);
                    m = Mathf.Max(m, sv * f);
                }
                float b = 0.1f + 0.08f * Mathf.Sin(i * ds * 0.011f + s * 2.1f) + 0.05f * Mathf.Sin(i * ds * 0.037f + s * 5.3f);
                if (s == 0) outp[i].x = Mathf.Clamp01(Mathf.Max(m, b)); else outp[i].y = Mathf.Clamp01(Mathf.Max(m, b));
            }
        return outp;
    }

    // Kerb and run-off styles per side (0 = left, 1 = right) and track point, from the corner each point belongs to (the
    // tightest point within 40 m): style 0 flat (gentle bends: low, slight bevel), 1 rounded corner kerb, 2 stepped
    // (outside of medium corners, R 45-250 m: the park rights, the long last right, the fast chicane exits); wear 0..1 (how much tyres ride it:
    // apexes and exits); exit 0..1 (outside of a corner exit: saw-tooth ridges on the kerb, tyre marks over the
    // run-off); sausage (inside of the chicanes, R < 45 m, near the apex: yellow sausage kerb behind the kerb); paint
    // (outside of corners: the 2 m strip behind the kerb is green / blue painted asphalt, not astroturf). Visual only:
    // the physical widths (Track.SurfaceAt) are unchanged.
    struct KerbInfo { public int style; public float wear, exit; public bool sausage, paint; }
    // circuits whose 2 m strip is painted all the way round, both sides, in one colour (Ground.shader's two run-off
    // paints): Texas, a red band along both track edges for the whole lap (the real run-offs beyond it: Runoffs.cs,
    // drawn by Trackside)
    static bool StripPaintAll(Track t) => t.def != null && t.def.id == "redhill";
    static readonly Color StripRedA = new Color(0.50f, 0.085f, 0.075f), StripRedB = new Color(0.46f, 0.08f, 0.072f);
    // Painted aprons (Adi, Dec 13: wide painted kerbs as on real circuits): on some circuits the 2 m painted strip on
    // the outside of the corners is not green / blue run-off paint but a flat apron in the kerb's colours, in long
    // blocks of two colours, so the kerb reads 2 m wider there. The blocks are one far-LOD knot cell long (8 m) with
    // their joints on the knots, and their colour is the strip's vertex tint over one light paint (both material
    // paints the same): no shader work, no far rows, nothing per frame. 0 = the green / blue paint.
    // DebugShots apron=1..3 forces a scheme on any circuit (pictures).
    public static int ShotApron = -1;
    static readonly Color ApronBase = new Color(0.80f, 0.79f, 0.76f);
    static int ApronScheme(Track t)
    {
        if (ShotApron >= 0) return ShotApron;
        string id = t.def != null ? t.def.id : "";
        return id == "greenwood" ? 1 : id == "redsun" ? 2 : id == "alpinering" || id == "sanddunes" ? 3 : 0;
    }
    // block colours as tints over ApronBase: 1 red / yellow, 2 blue / yellow, 3 red / white
    static Color ApronTint(int scheme, int block)
    {
        Color c = scheme == 2 ? (block == 0 ? new Color(0.06f, 0.15f, 0.42f) : new Color(0.76f, 0.57f, 0.09f))
                : scheme == 3 ? (block == 0 ? new Color(0.50f, 0.07f, 0.065f) : new Color(0.74f, 0.73f, 0.70f))
                : (block == 0 ? new Color(0.50f, 0.07f, 0.065f) : new Color(0.76f, 0.57f, 0.09f));
        return new Color(c.r / ApronBase.r, c.g / ApronBase.g, c.b / ApronBase.b, 1f);
    }
    static KerbInfo[,] KerbLayout(Track t)
    {
        int N = t.N; float ds = (float)t.ds; int W = Mathf.Max(1, Mathf.RoundToInt(40f / ds));
        var info = new KerbInfo[2, N];
        bool park = t.def != null && t.def.style == CircuitStyle.Parkland, paintAll = StripPaintAll(t);
        for (int i = 0; i < N; i++)
        {
            int best = 0; double bc = 0;
            for (int k = -W; k <= W; k++)
            {
                double c = System.Math.Abs(t.pts[((i + k) % N + N) % N].curv);
                if (c > bc + 1e-9 || (c > bc - 1e-9 && System.Math.Abs(k) < System.Math.Abs(best))) { bc = c; best = k; }
            }
            int apex = ((i + best) % N + N) % N;
            float R = bc > 1e-6 ? (float)(1.0 / bc) : 1e6f, after = -best * ds;
            int insideS = t.pts[apex].curv > 0 ? 0 : 1; // left-hand bend: the inside is on the left
            for (int s = 0; s < 2; s++)
            {
                var ki = new KerbInfo();
                if (R > 250f) { ki.style = 0; ki.wear = 0.2f; }
                else if (s == insideS)
                {
                    ki.style = 1; ki.wear = Mathf.Lerp(0.95f, 0.45f, Mathf.Clamp01(Mathf.Abs(after) / 40f));
                    // (Track.sausL / sausR, set by CircuitDef.Layout with this same rule: the humps the tyres ride)
                    ki.sausage = t.sausL != null && (s == 0 ? t.sausL[i] : t.sausR[i]) != 0;
                }
                else
                {
                    ki.exit = after > 0f ? Mathf.Clamp01(after / 8f) * Mathf.Clamp01((40f - after) / 15f) : 0f;
                    ki.style = R >= 45f && after > -6f ? 2 : 1;
                    ki.wear = 0.3f + 0.6f * ki.exit;
                    ki.paint = park && after > -15f;
                }
                if (park && paintAll) ki.paint = true;
                info[s, i] = ki;
            }
        }
        return info;
    }

    const float SeaBed = -4f;
    // Ground.shader / Foliage.shader draw the land and the trees (need the baked lighting, like Road.shader)
    public static bool GroundShaded; public static Shader FoliageShader;

    // The verges: a band of ground each side of the track, from behind the kerb / astroturf / gravel out past the
    // barrier, on the ground material (so it meets the terrain without a seam) but with uv2 = (metres from the
    // centreline, metres along) for the mowing stripes and the worn strip at the barrier. Columns at the barrier line
    // let the bake shade its foot. Cut back wherever it would reach another part of the circuit or fold inside a bend.
    struct VRow { public int i, kind; public double u; } // a verge row round the pits: track point, lap distance from the line, 0 / 1 ramp / 2 lane (BuildVerge)
    // How dry the lawn's edge next to the track is at track point ii (0..1; side +1 left, -1 right): in ~40 m stretches
    // along the lap (noise round a circle: the same value where the lap closes) and more on the outside of the corner
    // exits, where cars run wide and drag dust over it. The verge's inner column and the run-off strip's outer edge (the
    // grass growing over it) both take DryTint of it, so they stay one colour. Load time only.
    static float DryEdge(Track t, KerbInfo[,] rk, int ii, int side)
    {
        float th = (float)(ii * 2.0 * System.Math.PI / t.N), nr = (float)(t.N * t.ds / (2.0 * System.Math.PI * 41.0));
        return Mathf.Clamp01(0.25f + 0.5f * ProcNoise.Noise(Mathf.Cos(th) * nr + 91f, Mathf.Sin(th) * nr + side * 37f, 73) + (rk != null ? 0.4f * rk[side > 0 ? 0 : 1, ii].exit : 0f));
    }
    // (never above 1 in any channel: a tint that brightens also scales up the baked light's steps along the lap, and the
    // far LOD, RibbonLod, then keeps more rows for them. DebugShots drymode=0: the first version, paler, up to x 1.16)
    static Color DryTint(Color c, float dry) => ShotDryPale
        ? new Color(c.r * (1f + 0.16f * dry), c.g * (1f + 0.03f * dry), c.b * (1f - 0.20f * dry), 1f)
        : new Color(c.r, c.g * (1f - 0.10f * dry), c.b * (1f - 0.30f * dry), 1f);
    // The far LOD (RibbonLod) keeps every FarS-th track row (8 m) and drops the others where they lie on the straight
    // line between the kept ones (position, baked colour, UVs). So a vertex tint that changes along the lap is given at
    // those rows ("knots") and is linear in between, and its steps (turf panels) fall on them: the far twins then need
    // no extra rows for it. Track point i (0..N) lies between the knots a0 and a1 (a1 = N at the lap's end, the same
    // point as 0), f of the way along.
    static int FarS(Track t) => Mathf.Max(1, Mathf.RoundToInt(8f / (float)t.ds));
    static void FarKnot(Track t, int i, out int a0, out int a1, out float f)
    {
        int s = FarS(t); a0 = Mathf.Min(i, t.N - 1) / s * s; a1 = Mathf.Min(a0 + s, t.N); f = (i - a0) / (float)(a1 - a0);
    }
    // DebugShots edget= (bits, A/B and far-row counts): 1 no dry lawn edge, 2 no turf panels, 4 no verge tint on the
    // strip's outer edge, 8 no tone drift along the strip; drymode=0: the paler dry tint (above)
    public static int ShotEdgeOff; public static bool ShotDryPale;
    // DebugShots stripg=: how far (m) the grass is drawn in over the strip along the straights (0: turf all round, as before)
    public static float ShotStripGrass = 2.9f, ShotStripGrassKerb = 0.7f; // (stripgk=: the same behind the kerbs)
    // DebugShots edgeg=: scales the grass colour that grows over the run-off strip's edge (tuning shots; 1 in the game)
    public static float ShotEdgeGrass = 1f;
    // how far the gravel traps' end rows go towards the lawn's colour (0.35: a softer cut across; more reads as mossy
    // stones, pictures of Thunder Hills). DebugShots trapend=: 0 the plain cut, 1 the lawn's colour at the end row
    public const float TrapEndK = 0.35f; public static float ShotTrapEnd = TrapEndK;
    static void BuildVerge(Track t, Material grass, float wallLat, Transform root)
    {
        float Wd = (float)t.width; var env = Environment.Cur;
        bool park = t.def != null && t.def.style == CircuitStyle.Parkland;
        float gOut = park ? Wd / 2 + (float)t.def.barrier - 0.4f : 0f;
        float outerMax = Mathf.Min(wallLat + 16f, Wd / 2 + Mathf.Max(env.flatTo - 2f, 12f));
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>(); var tri = new List<int>(); var tint = new List<Color>();
        const int K = 5; var lat = new float[K];
        int step = Mathf.Max(1, Mathf.RoundToInt(2f / (float)t.ds)), rows = (t.N + step - 1) / step; // a row every ~2 m (4 m showed straight segments in tight bends)
        var pitLane = Trackside.Lane;
        // the lawn next to the track (vertex tint of the inner column, fading out to the next one; free at run time):
        // drier, dustier and paler than the grass further back, in stretches along the lap, and more on the outside of
        // the corner exits where cars run wide and drag dust over it. Not under a gravel trap, not on sandy circuits.
        // (given at the far LOD's knots and linear in between: FarKnot)
        bool dryEdge = EnvTex.IsGreen(env.grass) && (ShotEdgeOff & 1) == 0; var rkV = dryEdge && park ? KerbLayout(t) : null; bool rowUnder = false;
        float kS = FarS(t) / (float)step; // a knot cell in verge rows
        var lateAt = new List<int>(); var lateC = new List<Color>();
        for (int side = 1; side >= -1; side -= 2)
        {
            int start = v.Count;
            var kb = side > 0 ? t.kerbL : t.kerbR; var run = park ? (side > 0 ? t.runL : t.runR) : null;
            // this row's five columns (lat) at track point i (i = N: the lap's end)
            void Lats(int i)
            {
                int ii = i % t.N; var p = t.pts[ii];
                // The verge's inner edge must lie under whatever covers the ground in front of it on BOTH spans this
                // row bounds (points i - step .. i + step - 1; the turf strip, the kerb and the gravel are cut per
                // span): so the narrowest kerb there (the 2 m turf strip steps out by the kerb's width where a kerb
                // starts; a row at the kerb's first point left a 1.4 x 2 m triangle of no ground, seen through to the
                // land below), and the trap's outer edge only where the gravel covers both spans (a row cut back at
                // a trap's first point left a ~2 x 6 m triangle). Load time only.
                float kMin = float.MaxValue; bool under = run != null;
                for (int q = i - step; q <= i + step - 1; q++)
                {
                    int w = (q % t.N + t.N) % t.N; kMin = Mathf.Min(kMin, kb[w]);
                    if (under) under = run[w] == SurfaceType.Gravel;
                }
                float inner = Wd / 2 + kMin + (park ? 2f : 0f);
                if (under) inner = Mathf.Max(inner, gOut);
                rowUnder = under;
                inner -= 0.05f; // tucked under the strip in front
                float outer = outerMax;
                for (int k = 0; k < 5; k++)
                {
                    double ox = p.x + p.nx * outer * side, oy = p.y + p.ny * outer * side;
                    double mx = p.x + p.nx * (inner + outer) * 0.5 * side, my = p.y + p.ny * (inner + outer) * 0.5 * side;
                    if (t.Nearest(ox, oy).dist > outer - 0.6 && t.Nearest(mx, my).dist > (inner + outer) * 0.5 - 0.6) break;
                    outer = inner + (outer - inner) * 0.55f;
                }
                outer = Mathf.Max(outer, inner + 0.3f);
                lat[0] = inner; lat[1] = (inner + wallLat - 1.2f) * 0.5f; lat[2] = wallLat - 1.2f; lat[3] = wallLat + 0.9f; lat[4] = outer;
                for (int c = 1; c < K; c++) lat[c] = Mathf.Clamp(lat[c], lat[c - 1] + 0.02f, Mathf.Max(outer, lat[c - 1] + 0.02f));
                // on a bridge deck the verge ends at the parapet
                if (Height != null && Height.OnDeck(ii)) { float dw = (float)Height.DeckHalf - 0.3f; for (int c = 0; c < K; c++) lat[c] = Mathf.Min(lat[c], dw - (K - 1 - c) * 0.02f); }
            }
            // the pit side: the rows within reach of the pit road (from rS round the line to rE) are made below, apart
            int rE = -1, rS = rows + 1;
            if (pitLane != null && side == pitLane.side)
            {
                double uS = pitLane.sEntry - PitRoad.Taper - 3.0, uE = pitLane.sExit + PitRoad.Taper + 3.0;
                rE = Mathf.Clamp(Mathf.CeilToInt((float)(uE / t.ds) / step), 1, rows - 2);           // the first row at or past uE
                rS = Mathf.Clamp(Mathf.FloorToInt((float)(uS / t.ds + t.N) / step), rE + 1, rows - 1); // the last row at or before uS
            }
            int rLo = Mathf.Max(0, rE), rHi = Mathf.Min(rows, rS);
            for (int r = rLo; r <= rHi; r++)
            {
                int i = r == rows ? t.N : r * step;
                int ii = i % t.N; var p = t.pts[ii];
                Lats(i);
                float along = (float)(i * t.ds);
                float dry = 0f;
                if (dryEdge && !rowUnder)
                {
                    // (none at the rows shared with the pit side's own piece below, whose inner columns are not tinted:
                    // zero at every knot within a cell of them, then in over 8 rows)
                    float DryAt(int a)
                    {
                        float d = DryEdge(t, rkV, a % t.N, side);
                        if (rE >= 0) { float ra = a / (float)step; d *= Mathf.Clamp01((ra - rE - kS) / 8f) * Mathf.Clamp01((rS - kS - ra) / 8f); }
                        return d;
                    }
                    FarKnot(t, i, out int a0, out int a1, out float kf);
                    dry = Mathf.Lerp(DryAt(a0), DryAt(a1), kf);
                }
                for (int c = 0; c < K; c++)
                {
                    float x = (float)(p.x + p.nx * lat[c] * side), z = (float)(p.y + p.ny * lat[c] * side);
                    v.Add(new Vector3(x, 0.012f + Dk(ii, x, z), z)); uv.Add(new Vector2(x, z)); uv2.Add(new Vector2(lat[c], along));
                    if (c == 0 && dry > 0f) { lateAt.Add(tint.Count); lateC.Add(DryTint(Color.white, dry)); } // (on top of the shadow split: BakeTint.AddLate)
                    tint.Add(Environment.GroundTint(x, z, Environment.Lift(x, z)));
                }
                if (r < rHi)
                    for (int c = 0; c < K - 1; c++)
                    {
                        int a = start + (r - rLo) * K + c, b = a + K; // a: this row, b: next row; a + 1 lies further out
                        // keep the faces pointing up whichever side of the track this is (the left normal is +lateral)
                        if (side > 0) { tri.Add(a + 1); tri.Add(b + 1); tri.Add(a); tri.Add(b + 1); tri.Add(b); tri.Add(a); }
                        else { tri.Add(a); tri.Add(b); tri.Add(a + 1); tri.Add(b); tri.Add(b + 1); tri.Add(a + 1); }
                    }
            }
            if (rE >= 0)
            {
                // The grass round the pit road (Trackside.PitVis: the pit lane and its entry / exit roads, one finely cut
                // surface on the track's shader since Dec 8): left out under it, so it can never rise through it (the
                // verge's one 15 m span across the lane cut through the lane's floor on curved slopes: Red Sun, Thunder Hills,
                // Sand Dunes). Each row keeps its columns outside the road and gets two at the road's edges, 0.3 m in (the
                // grass ends under the road's edge); the lane rows end the grass under the lane's wall-side edge (the
                // garages stand beyond). Where the lane starts and ends (track points sA, sB) the row is made twice, as
                // ramp and as lane, so no triangle reaches under the working lane. Rows of different columns are
                // stitched by lateral order; a triangle with all three corners under the road is left out. Its own
                // piece of the mesh (RibbonLod keeps it at full detail, the rest of the side stays a clean grid); its end
                // rows have no road (the ramps' mouths start on the track), so they match the grid's rows exactly.
                // ~400 rows, load time only.
                double L = t.N * t.ds;
                var seq = new List<VRow>();
                for (int r = rS; r <= rows; r++) { int i = r == rows ? t.N : r * step; seq.Add(new VRow { i = i, u = (i - t.N) * t.ds - (i == t.N ? 1e-6 : 0.0) }); }
                for (int r = 0; r <= rE; r++) seq.Add(new VRow { i = r * step, u = r * step * t.ds });
                // the joint rows: as ramp (kind 1), then as lane (kind 2) where the lane starts; the other way where it ends
                for (int jn = 0; jn < 2; jn++)
                {
                    double uj = jn == 0 ? pitLane.sA : pitLane.sB;
                    int ij = ((Mathf.RoundToInt((float)(uj / t.ds)) % t.N) + t.N) % t.N;
                    int at = 0; while (at < seq.Count && (seq[at].u < uj - 0.01 || (seq[at].i == t.N && uj >= 0.0))) at++; // (u = 0: after the lap's end row)
                    while (at < seq.Count && System.Math.Abs(seq[at].u - uj) <= 0.01) seq.RemoveAt(at);
                    seq.Insert(at, new VRow { i = ij, u = uj, kind = jn == 0 ? 1 : 2 });
                    seq.Insert(at + 1, new VRow { i = ij, u = uj, kind = jn == 0 ? 2 : 1 });
                }
                var la = new List<float>(8); var lb = new List<float>(8);
                int pStart = -1; float pA = 0f, pB = 0f, pAlong = 0f; bool pHole = false;
                for (int k = 0; k < seq.Count; k++)
                {
                    var q = seq[k]; int ii = q.i % t.N; var p = t.pts[ii];
                    Lats(q.i);
                    float along = (float)(q.i * t.ds);
                    // the road's cover across this row: [ha, hb], 0.3 m inside its edges
                    float ha = 0f, hb = 0f; bool hole = false;
                    bool laneRow = q.kind == 2 || (q.kind == 0 && q.u > pitLane.sA && q.u < pitLane.sB);
                    if (laneRow) { ha = Trackside.PitLaneIn + 0.3f; hb = float.MaxValue; hole = true; }
                    else if (Trackside.PitVis(q.u, out float vin, out float vout, out _)) { ha = vin + 0.3f; hb = vout - 0.3f; hole = true; }
                    if (hole)
                    {
                        ha = Mathf.Max(ha, lat[0]); hb = Mathf.Min(hb, lat[K - 1]);
                        hole = hb - ha > 0.1f;
                    }
                    lb.Clear();
                    if (!hole) for (int c = 0; c < K; c++) lb.Add(lat[c]);
                    else
                    {
                        for (int c = 0; c < K; c++) if (lat[c] < ha - 0.05f) lb.Add(lat[c]);
                        lb.Add(ha); lb.Add(hb);
                        for (int c = 0; c < K; c++) if (lat[c] > hb + 0.05f) lb.Add(lat[c]);
                    }
                    int sStart = v.Count;
                    for (int c = 0; c < lb.Count; c++)
                    {
                        float x = (float)(p.x + p.nx * lb[c] * side), z = (float)(p.y + p.ny * lb[c] * side);
                        v.Add(new Vector3(x, 0.012f + Dk(ii, x, z), z)); uv.Add(new Vector2(x, z)); uv2.Add(new Vector2(lb[c], along));
                        tint.Add(Environment.GroundTint(x, z, Environment.Lift(x, z)));
                    }
                    // stitch to the row before (not across the line, where the lap distance starts again)
                    if (pStart >= 0 && System.Math.Abs(along - pAlong) < L * 0.5)
                    {
                        int ia = 0, ib = 0, na = la.Count, nb = lb.Count;
                        while (ia < na - 1 || ib < nb - 1)
                        {
                            bool advA = ib >= nb - 1 || (ia < na - 1 && la[ia + 1] <= lb[ib + 1]);
                            int x0 = pStart + ia, y0 = sStart + ib, z0;
                            bool cov = pHole && la[ia] >= pA - 0.01f && la[ia] <= pB + 0.01f && hole && lb[ib] >= ha - 0.01f && lb[ib] <= hb + 0.01f;
                            if (advA) { z0 = pStart + ia + 1; cov = cov && la[ia + 1] <= pB + 0.01f; ia++; }
                            else { z0 = sStart + ib + 1; cov = cov && lb[ib + 1] <= hb + 0.01f; ib++; }
                            if (cov) continue; // (all three corners under the road)
                            // the same facing as the grid above: (row before, this row, next) on the right side, reversed on the left
                            if (side > 0) { tri.Add(x0); tri.Add(z0); tri.Add(y0); }
                            else { tri.Add(x0); tri.Add(y0); tri.Add(z0); }
                        }
                    }
                    pStart = sStart; pA = ha; pB = hb; pHole = hole; pAlong = along;
                    var tmp = la; la = lb; lb = tmp;
                }
            }
            // Grass in front of a trap with no kerb: the turf strip ends 2 m from the track edge there, the gravel
            // starts behind the kerb line (3.4 m; grass between, as Track.SurfaceAt has it) and the verge above starts
            // at the trap's outer edge, so the 1.4 m between had no ground (strips of up to ~100 m on every parkland
            // track). One 2-column strip per such run, tucked under the turf and the gravel, in this mesh (no draw).
            if (run == null) continue;
            for (int k = 0; k < t.N;)
            {
                if (run[k] != SurfaceType.Gravel || kb[k] >= Kerb - 0.01f) { k++; continue; }
                int j = k; while (j < t.N && run[j] == SurfaceType.Gravel && kb[j] < Kerb - 0.01f) j++;
                int f0 = v.Count;
                for (int i = k; i <= j; i++)
                {
                    int ii = i % t.N; var p = t.pts[ii]; float along = (float)(i * t.ds);
                    float km = Mathf.Min(kb[Mathf.Max(i - 1, k) % t.N], kb[Mathf.Min(i, j - 1) % t.N]); // (the turf of both spans)
                    for (int c = 0; c < 2; c++)
                    {
                        float l = c == 0 ? Wd / 2 + km + 2f - 0.05f : Wd / 2 + Kerb + 2f + 0.05f;
                        float x = (float)(p.x + p.nx * l * side), z = (float)(p.y + p.ny * l * side);
                        v.Add(new Vector3(x, 0.014f + Dk(ii, x, z), z)); uv.Add(new Vector2(x, z)); uv2.Add(new Vector2(l, along));
                        tint.Add(Environment.GroundTint(x, z, Environment.Lift(x, z)));
                    }
                    if (i < j)
                    {
                        int a = f0 + (i - k) * 2, b = a + 2; // as above: a + 1 lies further out
                        if (side > 0) { tri.Add(a + 1); tri.Add(b + 1); tri.Add(a); tri.Add(b + 1); tri.Add(b); tri.Add(a); }
                        else { tri.Add(a); tri.Add(b); tri.Add(a + 1); tri.Add(b); tri.Add(b + 1); tri.Add(a + 1); }
                    }
                }
                k = j;
            }
        }
        var go = MeshObj("Verge", v, uv, tri, grass, true, uv2); go.transform.SetParent(root);
        BakeTint.Add(go.GetComponent<MeshFilter>().sharedMesh, tint.ToArray());
        if (lateAt.Count > 0)
        {
            var tl = new Color[tint.Count];
            for (int i = 0; i < tl.Length; i++) tl[i] = Color.white;
            for (int i = 0; i < lateAt.Count; i++) tl[lateAt[i]] = lateC[i];
            BakeTint.AddLate(go.GetComponent<MeshFilter>().sharedMesh, tl);
        }
    }
    // How much rubber each track point's racing line carries (0..1, Road.shader uv2.y). Tyres lay rubber where they
    // work hardest: a simple speed model along the line (lateral grip with downforce, engine, brakes; load time only,
    // nothing here feeds the physics), then braking (heaviest), cornering and traction out of slow corners, smoothed
    // over ~±18 m. The straights keep a lighter line (0.5).
    static float[] RubberMap(Track t, RacingLine rl)
    {
        int n = t.N; var rub = new float[n];
        if (rl == null || rl.curv == null || rl.N != n) { for (int i = 0; i < n; i++) rub[i] = 0.55f; return rub; }
        var v2 = new double[n]; // speed squared
        const double Mu = 1.7, G = 9.81, Aero = 0.003, VMax = 92.0;
        for (int i = 0; i < n; i++)
        {
            double k = System.Math.Abs(rl.curv[i]), den = k - Mu * Aero;
            v2[i] = den <= 1e-6 ? VMax * VMax : System.Math.Min(VMax * VMax, Mu * G / den);
        }
        double Seg(int i) => rl.ds != null && rl.ds.Length == n ? System.Math.Max(rl.ds[i], 0.1) : t.ds;
        // twice round: the limits carry over the start line
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < n; i++)   // engine: forward
            {
                int j = (i + 1) % n; double v = System.Math.Sqrt(v2[i]);
                double acc = System.Math.Max(2.0, 13.0 - 0.13 * v);
                v2[j] = System.Math.Min(v2[j], v2[i] + 2 * acc * Seg(i));
            }
            for (int i = n - 1; i >= 0; i--)   // brakes: backward
            {
                int j = (i + 1) % n;
                double brk = Mu * (G + Aero * v2[j]);
                v2[i] = System.Math.Min(v2[i], v2[j] + 2 * brk * Seg(i));
            }
        }
        var e = new double[n];
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n; double d = 2 * Seg(i), dv = v2[j] - v2[i];
            double lat = v2[i] * System.Math.Abs(rl.curv[i]);                 // m/s^2
            double brk = System.Math.Max(0, -dv / d), acc = System.Math.Max(0, dv / d);
            double spin = Mathf.Clamp01((float)(1.4 - System.Math.Sqrt(v2[i]) / 45.0)); // wheelspin: slow exits only
            e[i] = System.Math.Min(1.0, lat / 40.0 * 0.75 + brk / 38.0 + acc / 10.0 * 0.6 * spin);
        }
        int W = System.Math.Max(1, (int)System.Math.Round(18.0 / t.ds)); double sum = 0;
        for (int k = -W; k <= W; k++) sum += e[((k % n) + n) % n];
        for (int i = 0; i < n; i++)
        {
            double m = sum / (2 * W + 1);
            rub[i] = 0.5f + 0.5f * Mathf.Clamp01((float)System.Math.Pow(m, 0.7) * 1.05f); // (heaviest ~10% of the lap, median ~0.65)
            sum += e[(i + W + 1) % n] - e[((i - W) % n + n) % n];
        }
        return rub;
    }

    // Each circuit's road: asphalt tone, dust colour and how worn it is (Road.shader _Wear: x repair patches, y rubber,
    // z sealed cracks, w off-line dust). Old, patched public roads and sun-bleached southern circuits are lighter
    // and more patched; recently relaid ones darker and cleaner; sandy / dusty surroundings tint the dust.
    // Rough road (Adi, Dec 19: "slightly lighter, slightly more texture, slightly rougher", as on mobile racing games'
    // older resurfaced tracks): a lighter, drier grey (+11 %), the stones and binder ~1.6x as strong close up and the
    // metre-wide aggregate clusters ~1.5x, a few more repair patches. Same textures, same reads, same draws: only the
    // colour and two gains change. Every circuit has it (Adi picked "All tracks", Dec 19); DebugShots road=0/1 forces
    // it off / on (pictures of the old road).
    public static int ShotRoad = -1;
    static void RoadLook(Track t, out Color asphalt, out Color dust, out Vector4 wear, out Vector4 look)
    {
        RoadLook(t, out asphalt, out dust, out wear);
        look = new Vector4(0.6f, 0.45f, 0f, 0f);
        if (ShotRoad != 0)
        {
            asphalt = new Color(asphalt.r * 1.11f, asphalt.g * 1.11f, asphalt.b * 1.10f);
            look = new Vector4(0.95f, 0.68f, 0f, 0f);
            wear.x = Mathf.Min(1f, wear.x + 0.15f); wear.z = Mathf.Min(1f, wear.z + 0.1f);
        }
    }
    static void RoadLook(Track t, out Color asphalt, out Color dust, out Vector4 wear)
    {
        string id = t.def != null ? t.def.id : "";
        asphalt = new Color(0.357f, 0.357f, 0.362f); dust = new Color(0.52f, 0.50f, 0.47f); wear = new Vector4(0.5f, 1f, 0.5f, 0.5f);
        switch (id)
        {
            case "marina":      asphalt = new Color(0.348f, 0.348f, 0.357f);   wear = new Vector4(0.95f, 1f, 0.9f, 0.5f); break; // public streets: patch on patch
            case "parkside":       asphalt = new Color(0.362f, 0.357f, 0.357f);  wear = new Vector4(0.75f, 1f, 0.7f, 0.5f); break;
            case "greenwood":         asphalt = new Color(0.338f, 0.343f, 0.348f);  wear = new Vector4(0.55f, 1f, 0.55f, 0.4f); break;  // damp Ardennes: darker
            case "airfield": asphalt = new Color(0.343f, 0.343f, 0.352f); wear = new Vector4(0.3f, 0.9f, 0.35f, 0.45f); break; // relaid
            case "thunderhills":      asphalt = new Color(0.352f, 0.352f, 0.357f); wear = new Vector4(0.55f, 1f, 0.5f, 0.45f); break;
            case "redhill":      asphalt = new Color(0.376f, 0.371f, 0.367f);  wear = new Vector4(0.85f, 1f, 0.85f, 0.6f); dust = new Color(0.56f, 0.51f, 0.45f); break; // bumpy, patched
            case "goldvalley":    asphalt = new Color(0.381f, 0.376f, 0.367f);  wear = new Vector4(0.6f, 1f, 0.55f, 0.85f); dust = new Color(0.56f, 0.52f, 0.46f); break; // dusty, little used
            case "redsun":   asphalt = new Color(0.376f, 0.371f, 0.362f); wear = new Vector4(0.5f, 1f, 0.5f, 0.65f); dust = new Color(0.57f, 0.52f, 0.45f); break; // sun-bleached
            case "alpinering":   asphalt = new Color(0.348f, 0.348f, 0.352f);  wear = new Vector4(0.4f, 0.95f, 0.4f, 0.45f); break;
            case "sanddunes":   asphalt = new Color(0.338f, 0.338f, 0.343f);  wear = new Vector4(0.3f, 0.9f, 0.3f, 0.8f); dust = new Color(0.60f, 0.56f, 0.46f); break; // blown sand
        }
    }

    static bool Street(Track t) => t.def != null ? t.def.style == CircuitStyle.Street : t.width < 10.0;

    // Bridges (HeightField.OnDeck: Thunder Hills' upper leg over the lower one): a concrete slab under the deck, as wide as
    // the barriers, with a parapet along each edge at the barrier line, and its ends buried in the embankments.
    // Built at its final height (the vertices hold that minus H, which Drape adds back).
    static void BuildBridges(Track t, Transform root)
    {
        if (Height == null || !Height.HasBridges) return;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        float wl = (float)Traffic.WallOffset(t), wo = wl + 0.45f, top = 1.05f, under = -1.5f;
        // the cross-section, left (+) to right: parapet inner face, its top, the slab's side, its underside, and back up
        var sec = new[] { new Vector2(wl, -0.05f), new Vector2(wl, top), new Vector2(wo, top), new Vector2(wo, under),
                          new Vector2(-wo, under), new Vector2(-wo, top), new Vector2(-wl, top), new Vector2(-wl, -0.05f) };
        int N = t.N, ext = Mathf.Max(1, Mathf.RoundToInt(6f / (float)t.ds));
        for (int a = 0; a < N; a++)
        {
            if (!Height.OnDeck(a) || Height.OnDeck(a - 1)) continue;
            int b = a; while (b - a < N && Height.OnDeck(b + 1)) b++;
            int i0 = a - ext, i1 = b + ext; // (a little into the embankments)
            Vector3 Pt(int i, Vector2 q)
            {
                var p = t.pts[((i % N) + N) % N]; double x = p.x + p.nx * q.x, y = p.y + p.ny * q.x;
                int on = Mathf.Clamp(i, a, b); // (beyond the deck's ends: its end plane)
                return new Vector3((float)x, (float)Height.SampleOn(x, y, on) + q.y - H(x, y), (float)y);
            }
            for (int c = 0; c + 1 < sec.Length; c++)
                for (int i = i0; i < i1; i++)
                {
                    Vector3 p00 = Pt(i, sec[c]), p01 = Pt(i, sec[c + 1]), p10 = Pt(i + 1, sec[c]), p11 = Pt(i + 1, sec[c + 1]);
                    float u0 = (float)(i * t.ds) / 4f, u1 = (float)((i + 1) * t.ds) / 4f, w0 = (sec[c].x + sec[c].y) / 4f, w1 = (sec[c + 1].x + sec[c + 1].y) / 4f;
                    // both faces (a few hundred triangles): seen from the road above and from the road below
                    for (int f = 0; f < 2; f++)
                    {
                        int k = v.Count;
                        v.Add(p00); v.Add(p01); v.Add(p10); v.Add(p11);
                        uv.Add(new Vector2(u0, w0)); uv.Add(new Vector2(u0, w1)); uv.Add(new Vector2(u1, w0)); uv.Add(new Vector2(u1, w1));
                        if (f == 0) { tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 3); }
                        else { tri.Add(k); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 3); tri.Add(k + 1); }
                    }
                }
            a = b;
        }
        Abutments(t, v, uv, tri);
        if (v.Count > 0) MeshObj("Bridge", v, uv, tri, Mat(new Color(0.80f, 0.79f, 0.76f), EnvTex.Stone(), 0.1f)).transform.SetParent(root);
    }

    // Retaining walls along the lower road where it passes under a bridge: the upper leg's embankments climb from just
    // past the lower road's shoulder up to the deck (HeightField: 2.2 m out per metre of rise), which read as bare
    // dirt piles beside the road. A vertical wall just past the shoulder hides the bank: as tall as the bank behind it
    // (its crest within 21 m), under the slab up to the slab's underside. Part of the bridge mesh: no extra draw call.
    static void Abutments(Track t, List<Vector3> v, List<Vector2> uv, List<int> tri)
    {
        int N = t.N; var deckPts = new List<int>();
        for (int i = 0; i < N; i++) if (Height.OnDeck(i)) deckPts.Add(i);
        if (deckPts.Count == 0) return;
        float wo = (float)Traffic.WallOffset(t) + 0.45f, o = (float)Height.Shoulder + 0.6f;
        int gapMin = Mathf.RoundToInt(120f / (float)t.ds);
        var top = new float[N * 2]; var road = new float[N]; var near = new bool[N];
        for (int i = 0; i < N; i++)
        {
            if (Height.OnDeck(i)) continue;
            var p = t.pts[i]; bool ok = false;
            for (int q = 0; q < deckPts.Count && !ok; q++)
            {
                int g = Mathf.Abs(deckPts[q] - i); g = Mathf.Min(g, N - g);
                var d = t.pts[deckPts[q]]; double dx = d.x - p.x, dy = d.y - p.y;
                if (g > gapMin && dx * dx + dy * dy < 70.0 * 70.0) ok = true;
            }
            if (!ok) continue;
            near[i] = true; road[i] = (float)Height.SampleOn(p.x, p.y, i);
            for (int s = 0; s < 2; s++)
            {
                double sg = s == 0 ? 1 : -1, wx = p.x + p.nx * sg * o, wy = p.y + p.ny * sg * o;
                float hi = float.MinValue;
                for (int k = 0; k <= 10; k++)
                {
                    double e = o + 1 + 2 * k;
                    hi = Mathf.Max(hi, (float)Height.Ground(p.x + p.nx * sg * e, p.y + p.ny * sg * e));
                }
                hi += 0.25f;
                // under the slab: up to its underside (the deck's own road plane, 1.5 m slab)
                int j = -1; double bd = double.MaxValue;
                for (int q = 0; q < deckPts.Count; q++) { var d = t.pts[deckPts[q]]; double dx = d.x - wx, dy = d.y - wy, dd = dx * dx + dy * dy; if (dd < bd) { bd = dd; j = deckPts[q]; } }
                if (bd < (wo + 0.5) * (wo + 0.5)) hi = Mathf.Min(hi, (float)Height.SampleOn(wx, wy, j) - 1.45f);
                top[i * 2 + s] = Mathf.Max(road[i], hi);
            }
        }
        for (int i = 0; i < N; i++)
        {
            int i1 = (i + 1) % N;
            if (!near[i] || !near[i1]) continue;
            for (int s = 0; s < 2; s++)
            {
                float t0 = top[i * 2 + s], t1 = top[i1 * 2 + s];
                if (Mathf.Max(t0 - road[i], t1 - road[i1]) < 0.5f) continue;
                float sg = s == 0 ? 1f : -1f;
                Vector3 W(int k, float lat, float y)
                {
                    var p = t.pts[k]; double x = p.x + p.nx * sg * lat, z = p.y + p.ny * sg * lat;
                    return new Vector3((float)x, y - H(x, z), (float)z);
                }
                float b0 = road[i] - 0.4f, b1 = road[i1] - 0.4f, u0 = (float)(i * t.ds) / 4f, u1 = (float)((i + 1) * t.ds) / 4f;
                // the face (both sides, as the slab) and a 0.5 m cap
                Quad2(v, uv, tri, W(i, o, b0), W(i, o, t0), W(i1, o, b1), W(i1, o, t1),
                      new Vector2(u0, b0 / 4f), new Vector2(u0, t0 / 4f), new Vector2(u1, b1 / 4f), new Vector2(u1, t1 / 4f));
                Quad2(v, uv, tri, W(i, o, t0), W(i, o + 0.5f, t0), W(i1, o, t1), W(i1, o + 0.5f, t1),
                      new Vector2(u0, 0f), new Vector2(u0, 0.125f), new Vector2(u1, 0f), new Vector2(u1, 0.125f));
            }
        }
    }

    // a quad p00 p01 / p10 p11 seen from both sides
    static void Quad2(List<Vector3> v, List<Vector2> uv, List<int> tri, Vector3 p00, Vector3 p01, Vector3 p10, Vector3 p11,
                      Vector2 a00, Vector2 a01, Vector2 a10, Vector2 a11)
    {
        for (int f = 0; f < 2; f++)
        {
            int k = v.Count;
            v.Add(p00); v.Add(p01); v.Add(p10); v.Add(p11);
            uv.Add(a00); uv.Add(a01); uv.Add(a10); uv.Add(a11);
            if (f == 0) { tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 3); }
            else { tri.Add(k); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 3); tri.Add(k + 1); }
        }
    }

    // The circuit's world in one call (start-up, shots, a race video's replay).
    public static GameObject Build(Track t)
    {
        var e = BuildSteps(t);
        while (e.MoveNext()) { }
        return Built;
    }
    // The same build, a piece at a time: a session's load runs one piece a frame, so the loading page keeps moving
    // (Adi, Dec 19: "the animation should continue till the race is ready"). The pieces are the same calls in the
    // same order as one Build; Built holds the world once the last piece is done.
    public static GameObject Built;
    public static IEnumerator BuildSteps(Track t)
    {
        Built = null;
        var root = new GameObject("World").transform;
        Gfx = LiveGfx; // the level actually chosen now, not the last saved one
        MapEdits.Load(t.def != null ? t.def.id : null); // Adi's hand edits for this circuit, if any (MapEdits.cs)
        Debug.Log("WorldBuilder: building " + (t.def != null ? t.def.id : "?") + " for graphics level " + Gfx); // (once per build; the shooter's console.log shows it)
        { var bs = Resources.Load<Shader>("Baked"); BakeReady = bs != null && bs.isSupported; }
        BakeTint.Clear();
        float Wd = (float)t.width;
        var bb = t.Bounds();
        float cx = (float)(bb.minX + bb.maxX) / 2, cy = (float)(bb.minY + bb.maxY) / 2;
        float ext = (float)System.Math.Max(bb.maxX - bb.minX, bb.maxY - bb.minY);
        // test-drive pad sits just south of whichever circuit is loaded
        Pad = new Rect(cx - 400, (float)bb.minY - 300 - 480, 800, 480);

        // sky, light, fog: procedural skybox (sun, atmosphere) tuned per circuit, fog matched to its horizon (Sky.cs)
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        // (afternoon values; Sky.Setup sets the sun and the sky / equator ambient per time of day, matched to the bake)
        RenderSettings.ambientSkyColor = new Color(0.69f, 0.76f, 0.86f);
        RenderSettings.ambientEquatorColor = new Color(0.62f, 0.64f, 0.64f);
        Environment.Prepare(t); var env = Environment.Cur; // the look of the land round this circuit (Environment.cs)
        RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.3f, 0.35f, 0.25f), env.grass, 0.5f);
        var sunGo = new GameObject("Sun"); sunGo.transform.SetParent(root);
        var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional; sun.color = new Color(1f, 0.95f, 0.86f); sun.intensity = 1.45f;
        sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.8f; sun.shadowBias = 0.03f; sun.shadowNormalBias = 0.3f;
        sunGo.transform.rotation = Quaternion.Euler(38, -35, 0); // afternoon (~4 pm): 38 deg makes shadows ~40 % longer than 48 (walls, barriers, cars)
        var skyLook = Sky.Setup(t, Street(t), sun);

        // ground: Ground.shader (world-space detail + a macro layer, barrier wear, the lawn's worn edge, gravel ruts) on the
        // baked light; uv0 is the world position in metres everywhere, so the open land, the verges and the far sheet
        // share one material and meet without a seam. Without the baked shaders: the plain diffuse look as before.
        var groundSh = Resources.Load<Shader>("Ground"); var foliageSh = Resources.Load<Shader>("Foliage");
        GroundShaded = BakeReady && groundSh != null && groundSh.isSupported;
        FoliageShader = BakeReady && foliageSh != null && foliageSh.isSupported ? foliageSh : null;
        float wallLat = (float)Traffic.WallOffset(t);
        bool green = EnvTex.IsGreen(env.grass);
        // (a touch brighter and warmer than the palette: lawns in full sun read light and yellow-green, Real Racing style)
        var grassMean = green ? new Color(env.grass.r * 1.12f, env.grass.g * 1.08f, env.grass.b * 0.95f).linear : env.grass.linear;
        // the CC0 photo turf (Resources/Photo/grass, ASTC, 1024) scaled to this palette in the shader (_Gain); without
        // it (or without Ground.shader) the procedural / runtime-built texture as before
        Vector4 grassGain = Vector4.one;
        var grassPhoto = GroundShaded ? EnvTex.GroundPhoto(grassMean, out grassGain) : null;
        var grassTex = grassPhoto != null ? grassPhoto : EnvTex.GroundDetail(grassMean);
        var grass = GroundShaded ? new Material(groundSh) { mainTexture = grassTex } : Mat(Color.white, grassTex);
        if (GroundShaded) grass.SetVector("_Gain", grassGain);
        float gsize = Mathf.Max(4400, ext + 3000);
        grass.mainTextureScale = new Vector2(1f / 4.5f, 1f / 4.5f);
        if (GroundShaded)
        {
            grass.SetTexture("_MacroTex", EnvTex.Macro());
            // (vectors, not colours: multipliers above 1 must not go through the sRGB -> linear conversion)
            grass.SetVector("_DryTint", green ? new Vector4(1.22f, 1.10f, 0.70f, 0.38f) : new Vector4(1.08f, 1.04f, 0.95f, 0.25f));
            float stripeFrom = Wd / 2 + Kerb + (t.def != null && t.def.style == CircuitStyle.Parkland ? 2f : 0f);
            // (x: the lawn's inner edge, w > 0: a mown lawn, for its worn inner edge; the mowing stripes are gone)
            grass.SetVector("_Stripe", new Vector4(stripeFrom, wallLat + 7f, 3.2f, green && !Street(t) ? 0.16f : 0f));
            grass.SetVector("_Wall", new Vector4(wallLat, 0.16f, 0, 0));
            grass.SetFloat("_Clumps", green ? 1f : 0f); // (EnvTex.GroundDetail's alpha: clumps and patches)
        }
        Height = t.h != null || t.bank != null ? new HeightField(t) : null; // banked corners tilt the road (HeightField)
        Waterfront.Prepare(t);
        // the real surroundings (Resources/World/<Name>.bytes: terrain, land use, buildings, roads, trees), if this
        // circuit has them; they then replace the fake hills, town rows and generic trees (RealWorld.cs)
        RealWorld.Load(t);
        { WorldBuilder.LoadMark("WB"); yield return null; }
        if (RealWorld.Active)
        {
            // the flat sheet only round the real terrain (a frame), just below the level of its edge
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            var rg = RealWorld.Region; float yy = RealWorld.SheetLevel, o = 2f;
            float ox0 = Mathf.Min(cx - gsize / 2, rg.xMin - 1500), ox1 = Mathf.Max(cx + gsize / 2, rg.xMax + 1500);
            float oz0 = Mathf.Min(cy - 400 - gsize / 2, rg.yMin - 1500), oz1 = Mathf.Max(cy - 400 + gsize / 2, rg.yMax + 1500);
            void Sheet(float x0, float z0, float x1, float z1)
            {
                if (x1 <= x0 || z1 <= z0) return;
                int k = v.Count;
                v.Add(new Vector3(x0, yy, z0)); v.Add(new Vector3(x1, yy, z0)); v.Add(new Vector3(x0, yy, z1)); v.Add(new Vector3(x1, yy, z1));
                uv.Add(new Vector2(x0, z0)); uv.Add(new Vector2(x1, z0)); uv.Add(new Vector2(x0, z1)); uv.Add(new Vector2(x1, z1));
                tri.Add(k); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 3);
            }
            Sheet(ox0, oz0, ox1, rg.yMin + o); Sheet(ox0, rg.yMax - o, ox1, oz1);
            Sheet(ox0, rg.yMin + o, rg.xMin + o, rg.yMax - o); Sheet(rg.xMax - o, rg.yMin + o, ox1, rg.yMax - o);
            MeshObj("EnvGroundFrame", v, uv, tri, grass).transform.SetParent(root); // ("Env": built at its final height, not draped)
            if (Waterfront.HasWater) Waterfront.BuildWater(root, 1.0f);
        }
        else
        {
            // ground: one big flat sheet; the fine grid round the track that follows the hills is made further down
            // (BuildTerrain), once the trackside buildings are known
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float gx0 = cx - gsize / 2, gy0 = cy - 400 - gsize / 2, yy = Waterfront.HasWater ? SeaBed : Height == null ? -0.05f : -0.35f - (float)Height.bankDrop;
            for (int j = 0; j <= 1; j++) for (int i = 0; i <= 1; i++)
            {
                float px = gx0 + gsize * i, py = gy0 + gsize * j;
                v.Add(new Vector3(px, yy, py)); uv.Add(new Vector2(px, py));
            }
            tri.Add(0); tri.Add(2); tri.Add(1); tri.Add(1); tri.Add(2); tri.Add(3);
            MeshObj("Ground", v, uv, tri, grass).transform.SetParent(root);
            if (Waterfront.HasWater) Waterfront.BuildWater(root, 1.0f); // about 3 m below the quay
        }
        // the land round the track: a grid that follows the circuit's hills (never above a road) plus the environment's
        // own relief away from the track (Environment.Lift), coloured in patches through the vertex tint
        void BuildTerrain()
        {
            if (RealWorld.Active) { RealWorld.Prepare(t); return; } // real terrain heights (meshes made after Drape)
            if (Height == null) return;
            float m = 400, w = (float)(bb.maxX - bb.minX) + 2 * m, hg = (float)(bb.maxY - bb.minY) + 2 * m, cell = Mathf.Max(Gfx <= 1 ? 12f : 8f, ext / 180f);
            float x0 = (float)bb.minX - m, y0 = (float)bb.minY - m; int nx = Mathf.CeilToInt(w / cell), ny = Mathf.CeilToInt(hg / cell);
            Environment.BuildField(t, x0, y0, w, hg);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>(); var tint = new List<Color>();
            for (int j = 0; j <= ny; j++) for (int i = 0; i <= nx; i++)
            {
                float px = x0 + w * i / nx, py = y0 + hg * j / ny;
                // the open land is kept below any road within reach of this grid cell, so it can never bury one
                float lift = Environment.Lift(px, py);
                float hy = (float)Height.Lowest(px, py, w / nx * 1.1f + 2f) - 0.12f + Environment.Surface(px, py, lift);
                // the harbour: the ground drops to the sea bed beyond the quay
                if (Waterfront.InWater(px, py)) hy = SeaBed;
                v.Add(new Vector3(px, hy, py)); uv.Add(new Vector2(px, py)); tint.Add(Environment.GroundTint(px, py, lift));
                if (i < nx && j < ny) { int k = j * (nx + 1) + i; tri.Add(k); tri.Add(k + nx + 1); tri.Add(k + 1); tri.Add(k + 1); tri.Add(k + nx + 1); tri.Add(k + nx + 2); }
            }
            var go = MeshObj("Terrain", v, uv, tri, grass); go.transform.SetParent(root);
            BakeTint.Add(go.GetComponent<MeshFilter>().sharedMesh, tint.ToArray());
        }

        // every run of points where cond(i) holds, as (first, last) with last exclusive
        void Runs(System.Func<int, bool> cond, System.Action<int, int> emit)
        {
            int k = 0;
            while (k < t.N)
            {
                if (!cond(k)) { k++; continue; }
                int j = k; while (j < t.N && cond(j)) j++;
                emit(k, j); k = j;
            }
        }

        // road
        var asphalt = Mat(Color.white, AsphaltTex(), 0.15f);
        // Road.shader draws asphalt, rubber, lines, kerbs and grid in one pass on the baked vertex light. It needs the
        // baked lighting (the same test LightBake.Begin makes); otherwise the road is built the old way below.
        var roadSh = Resources.Load<Shader>("Road"); var bakedSh = Resources.Load<Shader>("Baked");
        RoadShaded = roadSh != null && roadSh.isSupported && bakedSh != null && bakedSh.isSupported;
        MeshRenderer roadR = null; Material roadMat = null;
        if (RoadShaded)
        {
            // the racing line the rubber follows (the same line GameManager draws), and how much rubber each part of it
            // gets: tyres lay rubber where they work hardest, so a simple speed model along the line (grip with
            // downforce, engine, brakes; load time only, the physics is not touched) gives braking (heaviest), cornering
            // and traction out of the slow corners; smoothed over ~±18 m. Straights keep a light line.
            var rl = RacingLine.Build(t);
            var rub = RubberMap(t, rl);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>(); var tri = new List<int>();
            var uv3 = new List<Vector2>(); var edgeDirt = EdgeDirt(t);
            // uv0 = (lateral m, + = left; distance along m), uv2 = (racing-line offset m, rubber 0..1), uv3 = edge dirt
            // (left, right) 0..1; see Road.shader
            const int K = 6;
            for (int i = 0; i <= t.N; i++)
            {
                var p = t.pts[i % t.N]; float d = (float)(i * t.ds);
                var line = new Vector2((float)rl.off[i % t.N], rub[i % t.N]);
                for (int c = 0; c <= K; c++)
                {
                    float lat = Wd / 2 - Wd * c / K;
                    v.Add(WT(i, p.x + p.nx * lat, p.y + p.ny * lat, 0.03f)); uv.Add(new Vector2(lat, d)); uv2.Add(line); uv3.Add(edgeDirt[i % t.N]);
                    if (i < t.N && c < K) { int k = i * (K + 1) + c; tri.Add(k); tri.Add(k + K + 1); tri.Add(k + 1); tri.Add(k + K + 1); tri.Add(k + K + 2); tri.Add(k + 1); }
                }
            }
            // kerbs in the same mesh (uv2.y < -0.5 marks them; uv2.x = 0 at the track edge .. 1 at the outer lip).
            // uv2.y = -(1 + type + 0.45 x wear): type 0 kerb, 1 stepped kerb, 2 sausage; wear 0..1 (rubber, chips).
            // uv3 on a kerb vertex: its own side's edge dirt as on the road, the other component = the saw-tooth ridge
            // amount (outside of corner exits). Profiles across (the baked and the sun light change across them):
            //   flat (gentle bends): a low slab with a slight bevel at both edges;
            //   rounded (corners): a rounded nose, a top rising gently to the raised outer lip, a rounded fall;
            //   stepped (outside of medium corners): a low flat inner tier, a step, a raised outer tier;
            //   sausage (inside of the chicanes): a tall rounded hump 0.5 m wide just behind the kerb, on the turf.
            var kl = KerbLayout(t);
            float[] kfFlat = { 0f, 0.04f, 0.3f, 0.7f, 0.95f, 1f }, khFlat = { 0.037f, 0.05f, 0.052f, 0.054f, 0.052f, 0.04f };
            float[] kfRound = { 0f, 0.07f, 0.25f, 0.6f, 0.86f, 1f }, khRound = { 0.04f, 0.062f, 0.072f, 0.085f, 0.09f, 0.068f };
            float[] kfStep = { 0f, 0.04f, 0.42f, 0.47f, 0.9f, 1f }, khStep = { 0.037f, 0.05f, 0.053f, 0.088f, 0.095f, 0.07f };
            float[] kfSaus = { 0f, 0.15f, 0.5f, 0.85f, 1f }, khSaus = { 0.045f, 0.11f, 0.14f, 0.11f, 0.045f };
            // Each run also gets a short vertical face down each edge (its own vertices, so the normals break: a crisp,
            // lit or shaded edge instead of a slab floating on the grass): down into the turf on the outer lip (and both
            // sides of a sausage), down to just under the asphalt on the track side. +4 triangles per point, same draw.
            // Where a kerb really starts or ends (capS / capE: no kerb piece carries on there) its first / last row is
            // lowered to 35 % of its height above the road, so it ramps up out of the asphalt over one row (~2 m) as a
            // real kerb's tapered end does, instead of starting as an open slab. Visual only (KerbLift, the profile the
            // tyres ride, is unchanged); same vertices.
            void KerbRun(int i0, int i1, float side, float latIn, float latOut, float[] kf, float[] kh, int type, bool capS, bool capE)
            {
                int KP = kf.Length, s = side > 0 ? 0 : 1, KC = KP + 4;
                float inner = side * latIn, outer = side * latOut;
                float left = Mathf.Max(inner, outer), right = Mathf.Min(inner, outer);
                // the face's foot: below the turf on a grass side, just under the road surface (0.03) on the track side
                bool leftTurf = side > 0 || type == 2, rightTurf = side < 0 || type == 2;
                float footL = leftTurf ? -0.05f : 0.02f, footR = rightTurf ? -0.05f : 0.02f;
                int start = v.Count;
                for (int i = i0; i <= i1; i++)
                {
                    var p = t.pts[i % t.N]; float d = (float)(i * t.ds);
                    var ki = kl[s, i % t.N]; var ed = edgeDirt[i % t.N];
                    var kd = s == 0 ? new Vector2(ed.x, type == 2 ? 0f : ki.exit) : new Vector2(type == 2 ? 0f : ki.exit, ed.y);
                    var code = new Vector2(0, -(1f + type + 0.45f * ki.wear));
                    // columns from left to right: [left foot, left edge copy, the profile.., right edge copy, right foot];
                    // on the left-hand kerb (side > 0) the outer lip is at the left
                    for (int cc = 0; cc < KC; cc++)
                    {
                        int c = Mathf.Clamp(cc - 2, 0, KP - 1);
                        int pc = side > 0 ? KP - 1 - c : c; float across = kf[pc], g = side > 0 ? 1f - across : across;
                        float lat = left + (right - left) * g; code.x = across;
                        float h = cc == 0 ? footL : cc == KC - 1 ? footR : kh[pc];
                        if (cc > 0 && cc < KC - 1 && ((i == i0 && capS) || (i == i1 && capE))) h = 0.033f + (h - 0.033f) * 0.35f;
                        // + a raised kerb's slope (Track.KerbLift: 0 off the raised corners), the same profile the tyres ride
                        v.Add(WT(i, p.x + p.nx * lat, p.y + p.ny * lat, h + (float)t.KerbLift(i % t.N, lat))); uv.Add(new Vector2(lat, d)); uv2.Add(code); uv3.Add(kd);
                    }
                    if (i < i1)
                        for (int c = 0; c + 1 < KC; c++)
                        {
                            if (c == 1 || c == KC - 3) continue; // (an edge and its copy: same place, no face between)
                            int k = start + (i - i0) * KC + c;
                            tri.Add(k); tri.Add(k + KC); tri.Add(k + 1);
                            tri.Add(k + KC); tri.Add(k + KC + 1); tri.Add(k + 1);
                        }
                }
            }
            // one piece per stretch of the same style (pieces meet at a shared track point, as real kerb sections do)
            for (int ks = 0; ks < 2; ks++)
            {
                int ksd = ks; float kside = ks == 0 ? 1f : -1f; var kwArr = ks == 0 ? t.kerbL : t.kerbR;
                for (int kst = 0; kst < 3; kst++)
                {
                    int sty = kst;
                    Runs(i => kwArr[i] > 0 && kl[ksd, i].style == sty, (k, j) => KerbRun(k, j, kside, Wd / 2, Wd / 2 + Kerb,
                        sty == 0 ? kfFlat : sty == 1 ? kfRound : kfStep, sty == 0 ? khFlat : sty == 1 ? khRound : khStep, sty == 2 ? 1 : 0,
                        kwArr[(k - 1 + t.N) % t.N] <= 0, kwArr[j % t.N] <= 0));
                }
                Runs(i => kwArr[i] > 0 && kl[ksd, i].sausage, (k, j) => KerbRun(k, j, kside, Wd / 2 + Kerb + 0.12f, Wd / 2 + Kerb + 0.62f, kfSaus, khSaus, 2,
                    !(kwArr[(k - 1 + t.N) % t.N] > 0 && kl[ksd, (k - 1 + t.N) % t.N].sausage), !(kwArr[j % t.N] > 0 && kl[ksd, j % t.N].sausage)));
            }

            // baked like any other surface first (LightBake only lights the plain materials), Road.shader after
            var roadGo = MeshObj("Road", v, uv, tri, asphalt, true, uv2); roadGo.transform.SetParent(root);
            roadGo.GetComponent<MeshFilter>().sharedMesh.SetUVs(3, uv3);
            roadR = roadGo.GetComponent<MeshRenderer>();
            roadMat = new Material(roadSh) { mainTexture = RoadTex() };
            roadMat.SetFloat("_HalfWidth", Wd / 2);
            // grid slots as GameManager places the cars: slot k at track point N - 14 - 4k, 22 slots, 1.8 m off centre
            roadMat.SetVector("_Grid", new Vector4((float)((t.N - 14) * t.ds), (float)(4 * t.ds), 22, 1.8f));
            // timing loops (Sectors.cs: CarTiming.Loops evenly round the lap) and the two sector ends, as sealed saw cuts
            SectorMap.Ends(t.def, out double sf1, out double sf2);
            float lapM = (float)(t.N * t.ds);
            roadMat.SetVector("_Loops", new Vector4(lapM / CarTiming.Loops, (float)sf1 * lapM, (float)sf2 * lapM, Street(t) ? 1f : 0f)); // (w: a street circuit: drain grates, manhole covers)
            roadMat.SetVector("_SunDir", -sunGo.transform.forward);
            roadMat.SetColor("_SunCol", sun.color * sun.intensity);
            // sunlit asphalt is a mid grey, not black (sRGB 0.38 -> about 0.5 on screen in the sun after the bake). Each
            // circuit its own: tone, dust and how worn it is (RoadLook)
            RoadLook(t, out Color asph, out Color dust, out Vector4 wear, out Vector4 look);
            roadMat.SetColor("_Asphalt", asph);
            roadMat.SetColor("_Dust", dust);
            roadMat.SetVector("_Wear", wear);
            roadMat.SetVector("_Look", look);
            RoadSurface.Attach(root.gameObject, roadSh, Resources.Load<Shader>("RoadPit"));
        }
        else
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            // several columns across the width, so baked shadows can fall part-way across the road
            const int K = 6;
            for (int i = 0; i <= t.N; i++)
            {
                var p = t.pts[i % t.N];
                for (int c = 0; c <= K; c++)
                {
                    float lat = Wd / 2 - Wd * c / K;
                    v.Add(WT(i, p.x + p.nx * lat, p.y + p.ny * lat, 0.03f)); uv.Add(new Vector2((float)c / K * Wd / 4, (float)(i * t.ds) / 8));
                    if (i < t.N && c < K) { int k = i * (K + 1) + c; tri.Add(k); tri.Add(k + K + 1); tri.Add(k + 1); tri.Add(k + K + 1); tri.Add(k + K + 2); tri.Add(k + 1); }
                }
            }
            MeshObj("Road", v, uv, tri, asphalt).transform.SetParent(root);
        }
        // white edge lines, start/finish line and grid boxes as geometry (Road.shader paints them itself)
        if (!RoadShaded)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            Strip(t, 0, t.N, Wd / 2 - 0.15f, Wd / 2 - 0.4f, 0.045f, 4, v, uv, tri);
            Strip(t, 0, t.N, -Wd / 2 + 0.4f, -Wd / 2 + 0.15f, 0.045f, 4, v, uv, tri);
            Strip(t, 0, 1, Wd / 2, -Wd / 2, 0.05f, 4, v, uv, tri); // start/finish line
            // grid boxes: one per starting slot (8 m apart, staggered left and right), as the cars are placed
            for (int k = 0; k < 22; k++)
            {
                int i = ((t.N - 15 - k * 4 + 1) % t.N + t.N) % t.N; float side = (k % 2 == 0 ? 1 : -1) * 1.8f;
                var p = t.pts[i]; int b0 = v.Count;
                // a 2 m bar across the slot, 0.3 m deep, with short side marks reaching back towards the car
                foreach (var (a0, a1, l0, l1) in new[] { (-0.15f, 0.15f, side - 1f, side + 1f), (-1.2f, 0.15f, side + 0.85f, side + 1f), (-1.2f, 0.15f, side - 1f, side - 0.85f) })
                {
                    int q = v.Count;
                    v.Add(W(p.x + p.tx * a0 + p.nx * l1, p.y + p.ty * a0 + p.ny * l1, 0.05f));
                    v.Add(W(p.x + p.tx * a0 + p.nx * l0, p.y + p.ty * a0 + p.ny * l0, 0.05f));
                    v.Add(W(p.x + p.tx * a1 + p.nx * l1, p.y + p.ty * a1 + p.ny * l1, 0.05f));
                    v.Add(W(p.x + p.tx * a1 + p.nx * l0, p.y + p.ty * a1 + p.ny * l0, 0.05f));
                    for (int u = 0; u < 4; u++) uv.Add(Vector2.zero);
                    tri.Add(q); tri.Add(q + 2); tri.Add(q + 1); tri.Add(q + 2); tri.Add(q + 3); tri.Add(q + 1);
                }
            }
            MeshObj("Lines", v, uv, tri, Mat(new Color(0.95f, 0.95f, 0.93f))).transform.SetParent(root);
        }
        // kerbs, astroturf and gravel traps, from the circuit's layout (the same data the tyres read)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            if (!RoadShaded) // (Road.shader draws the kerbs as part of the road)
            {
                Runs(i => t.kerbL[i] > 0, (k, j) => Strip(t, k, j, Wd / 2, Wd / 2 + Kerb, 0.05f, 3, v, uv, tri, 0.09f));
                Runs(i => t.kerbR[i] > 0, (k, j) => Strip(t, k, j, -Wd / 2, -(Wd / 2 + Kerb), 0.05f, 3, v, uv, tri, 0.09f));
                MeshObj("Kerbs", v, uv, tri, Mat(Color.white, KerbTex())).transform.SetParent(root);
            }
            if (t.def != null && t.def.style == CircuitStyle.Parkland)
            {
                // a 2 m strip behind the kerb (or the track edge) all the way round (physically astroturf, Track.SurfaceAt):
                // astroturf, or green / blue painted asphalt run-off on the outside of the corners (Parkside). With
                // Ground.shader (_Turf mode): uv0 = uv2 = (metres from the centreline, metres along), uv3 = (the strip's
                // inner edge m, negative where a gravel trap lies beyond this segment (the shader lets the trap's stones
                // or the verge's grass spill over the strip's outer edge); paint 0/1 + 0.45 x tyre marks of cars running
                // wide over it); each 1-point segment has its own vertices, so a turf / paint change is a crisp line across.
                // Vertex tint (BakeTint.AddLate, free at run time): the slow drift in tone along the lap (it was two sin per pixel
                // in the shader), and the turf's panels: it is laid in rolls of 16-40 m and patched over the years, so
                // each has its own age (a few per cent lighter or darker, older ones a little faded and yellower), with
                // a crisp joint across. The outer vertices also take the tint of the verge that starts there (the land's
                // patches, the lawn's dry edge: BuildVerge), so the grass the shader grows over the strip's edge is the
                // colour of the lawn behind it, and the turf picks up a little of it towards that side (dust, cuttings)
                v = new List<Vector3>(); uv = new List<Vector2>(); tri = new List<int>();
                var uv2t = new List<Vector2>(); var uv3t = new List<Vector2>(); var tintT = new List<Color>(); var rk = KerbLayout(t);
                var pRnd = new System.Random(7411 + t.N); var pEnd = new int[2]; var pTone = new Color[2];
                // (all of it given at the far LOD's knots, every 4th track point, and linear in between, the panels'
                // joints on them: FarKnot. The drift's two waves fit the lap a whole number of times: no step at the line)
                int vS = FarS(t); int offT = ShotEdgeOff;
                var vgC = new Color[2, t.N / vS + 3]; var vgHas = new bool[2, t.N / vS + 3];
                float lapM = (float)(t.N * t.ds), twoPi = 2f * Mathf.PI;
                float dW1 = Mathf.Max(1f, Mathf.Round(lapM * 0.042f / twoPi)), dW2 = Mathf.Max(2f, Mathf.Round(lapM * 0.157f / twoPi));
                // the strip's tint at knot a (track point 0..N; N = 0): the drift, and at the outer edge x the verge's tint
                Color KnotTint(int a, int ts, bool outer)
                {
                    float th = (a % t.N) * twoPi / t.N;
                    float drift = (offT & 8) != 0 ? 0.93f : 0.93f + 0.045f * Mathf.Sin(th * dW1) + 0.025f * Mathf.Sin(th * dW2 + 1.3f);
                    if (!outer || (offT & 4) != 0) return new Color(drift, drift, drift, 1f);
                    int jj = a % t.N, knot = jj / vS;
                    if (!vgHas[ts, knot])
                    {
                        var pj = t.pts[jj]; float sdj = ts == 0 ? 1f : -1f;
                        float bj = Wd / 2 + (ts == 0 ? t.kerbL[jj] : t.kerbR[jj]) + 2f;
                        float x = (float)(pj.x + pj.nx * bj * sdj), z = (float)(pj.y + pj.ny * bj * sdj);
                        var c = Environment.GroundTint(x, z, Environment.Lift(x, z));
                        if (green && (offT & 1) == 0) c = DryTint(c, DryEdge(t, rk, jj, ts == 0 ? 1 : -1));
                        vgC[ts, knot] = c; vgHas[ts, knot] = true;
                    }
                    var g = vgC[ts, knot];
                    return new Color(g.r * drift, g.g * drift, g.b * drift, 1f);
                }
                // Along the straights (no kerb, no painted run-off, grass beyond) the strip is drawn as the verge's own
                // grass right up to the track's edge, as on a real circuit: the dark turf band with its line against the
                // lighter lawn ran round the whole lap (Adi, Dec 13). No shader work: the shader lets the verge's grass
                // grow over the strip from 1.7 m out of its inner edge (uv3.x), so that edge is given further in there
                // and the grass covers the whole strip. Given at the far LOD's knots, linear in between (the change
                // from turf to grass takes one knot cell, 8 m); 0 at any knot within a cell of a kerb / paint / trap.
                var gKnot = new float[2, t.N / vS + 3]; float grassIn = ShotStripGrass; int apron = StripPaintAll(t) ? 0 : ApronScheme(t);
                for (int ts = 0; ts < 2; ts++)
                {
                    var kbS = ts == 0 ? t.kerbL : t.kerbR; var runG = ts == 0 ? t.runL : t.runR;
                    // kerbs: false = no kerb, no paint, grass beyond; true = only no paint and grass beyond (a kerb allowed)
                    bool Plain(int a, bool kerbs)
                    {
                        for (int q = a - vS; q <= a + vS; q++)
                        {
                            int w = (q % t.N + t.N) % t.N;
                            if ((!kerbs && kbS[w] > 0.05f) || rk[ts, w].paint || (runG != null && runG[w] != SurfaceType.Grass)) return false;
                        }
                        return true;
                    }
                    // behind a kerb (no paint) the turf stays, but only ~1 m of it: the grass grows in over the rest
                    if (green && grassIn > 0f)
                        for (int kn = 0; kn * vS < t.N; kn++)
                            gKnot[ts, kn] = Plain(kn * vS, false) && Plain(kn * vS - vS, false) && Plain(kn * vS + vS, false) ? grassIn
                                : Plain(kn * vS, true) && Plain(kn * vS - vS, true) && Plain(kn * vS + vS, true) ? ShotStripGrassKerb : 0f;
                }
                Runs(i => true, (k, j) =>
                {
                    for (int i = k; i < j; i++)
                    {
                        for (int ts = 0; ts < 2; ts++)
                        {
                            float sd = ts == 0 ? 1f : -1f, a = Wd / 2 + (ts == 0 ? t.kerbL[i] : t.kerbR[i]), b = a + 2f;
                            int first = v.Count;
                            Strip(t, i, i + 1, sd * a, sd * b, 0.035f, 4, v, uv, tri);
                            if (!GroundShaded) continue;
                            float paint = rk[ts, i].paint ? 1f : 0f;
                            var runS = ts == 0 ? t.runL : t.runR;
                            // (a paved run-off beyond, Runoffs.cs: no grass grows over the strip there; the stones' pale
                            // dust instead, the little there is over the paint)
                            // (a trap's flag changes at the trap's own end rows, which the far LOD keeps anyway; a paved
                            // zone has no ribbon of its own, so its flag changes on the knots: no extra far rows)
                            var rb = runS != null ? runS[i % t.N] : SurfaceType.Grass;
                            bool pavedB = runS != null && rb != SurfaceType.Gravel && runS[i / vS * vS % t.N] == SurfaceType.RunoffAsphalt;
                            float beyond = rb == SurfaceType.Gravel || pavedB ? -1f : 1f;
                            if (i >= pEnd[ts])
                            {
                                float age = (float)pRnd.NextDouble(); age *= age; // most panels fairly fresh
                                float lum = 0.985f - 0.09f * age + 0.03f * ((float)pRnd.NextDouble() - 0.5f); // (never above 1)
                                pTone[ts] = (offT & 2) != 0 ? Color.white : new Color(lum * (1f + 0.05f * age), lum, lum * (1f - 0.06f * age), 1f);
                                pEnd[ts] = i + vS * Mathf.Max(2, Mathf.RoundToInt((12f + 28f * (float)pRnd.NextDouble()) / (float)(t.ds * vS))); // 16-40 m, on the knots
                            }
                            for (int q = first; q < v.Count; q++)
                            {
                                bool lv = (q - first) % 2 == 0; // Strip: (left, right) per point; left = larger lateral
                                float lat = sd > 0 ? (lv ? b : a) : (lv ? a : b);
                                int pi = i + (q - first) / 2; float along = (float)(pi * t.ds);
                                uv[q] = new Vector2(lat, along); uv2t.Add(new Vector2(lat, along));
                                FarKnot(t, pi, out int a0, out int a1, out float kf);
                                float gIn = Mathf.Lerp(gKnot[ts, a0 % t.N / vS], gKnot[ts, a1 % t.N / vS], kf);
                                uv3t.Add(new Vector2((a - gIn) * beyond, paint + 0.45f * rk[ts, pi % t.N].exit));
                                var pt = paint > 0.5f ? (apron > 0 ? ApronTint(apron, i / vS % 2) : Color.white) : pTone[ts]; // (paint: one coat, no panels; an apron: its 8 m blocks)
                                bool outer = lat > a + 1f && beyond > 0f;        // the outer vertex, grass beyond
                                Color c0 = KnotTint(a0, ts, outer), c1 = KnotTint(a1, ts, outer);
                                // (never above 1: a brighter tint would scale up the baked light's steps, see DryTint)
                                tintT.Add(new Color(Mathf.Lerp(Mathf.Min(1f, pt.r * c0.r), Mathf.Min(1f, pt.r * c1.r), kf),
                                    Mathf.Lerp(Mathf.Min(1f, pt.g * c0.g), Mathf.Min(1f, pt.g * c1.g), kf),
                                    Mathf.Lerp(Mathf.Min(1f, pt.b * c0.b), Mathf.Min(1f, pt.b * c1.b), kf), 1f));
                            }
                        }
                    }
                });
                if (GroundShaded)
                {
                    Vector4 tgain; var tph = EnvTex.TurfPhoto(out tgain); // photo turf (1 x 1 m tile) or the procedural one
                    var tm = new Material(groundSh) { mainTexture = tph != null ? tph : EnvTex.Turf() };
                    tm.SetTexture("_MacroTex", EnvTex.Macro());
                    tm.SetVector("_DryTint", new Vector4(1, 1, 1, 0));
                    tm.SetFloat("_Turf", 1f);
                    if (StripPaintAll(t)) { tm.SetColor("_RunGreen", StripRedA); tm.SetColor("_RunBlue", StripRedB); }
                    else if (apron > 0) { tm.SetColor("_RunGreen", ApronBase); tm.SetColor("_RunBlue", ApronBase); }
                    if (tph != null) tm.SetVector("_Gain", tgain);
                    // the ground beyond the strip's outer edge, spilling over it (Ground.cginc): the verge's mean colour
                    // as it is drawn (a touch drier: the grass at a track's edge) and the trap's stones, both relative
                    // to the turf detail's mean green, whose grain they take (linear, vectors: values above 1)
                    // (x 1.31: the mean of the strip's own vertex tint, drift x panels, which the verge does not have, and
                    // the lawn's clumps and light; matched on pictures of Greenwood and Thunder Hills, shot parameter edgeg=)
                    var eg = EnvTex.GroundMean(grassMean); const float turfG = 1f / 0.118f; float egK = turfG * 1.31f * ShotEdgeGrass;
                    tm.SetVector("_EdgeGrass", new Vector4(eg.r * egK, eg.g * egK, eg.b * egK, 1f));
                    tm.SetVector("_EdgeGravel", new Vector4(0.50f * turfG * 1.1f, 0.45f * turfG * 1.1f, 0.36f * turfG * 1.1f, 1f));
                    tm.mainTextureScale = tph != null ? Vector2.one : new Vector2(1f / 2f, 1f / 4f); // one tile = 1 x 1 m (photo) / 2 m across x 4 m along (EnvTex.Turf)
                    var tgo = MeshObj("Astroturf", v, uv, tri, tm, true, uv2t); tgo.transform.SetParent(root);
                    tgo.GetComponent<MeshFilter>().sharedMesh.SetUVs(3, uv3t);
                    BakeTint.AddLate(tgo.GetComponent<MeshFilter>().sharedMesh, tintT.ToArray());
                }
                else MeshObj("Astroturf", v, uv, tri, Mat(Color.white, EnvTex.Turf())).transform.SetParent(root); // (the turf colour is in the texture)
                // gravel traps out to the barrier: Ground.shader with the stone texture in world space; uv2 = (metres from
                // the centreline, metres along) for the churned inner edge and the ruts of cars that went off
                v = new List<Vector3>(); uv = new List<Vector2>(); tri = new List<int>(); var uv2g = new List<Vector2>();
                float gIn = Wd / 2 + Kerb + 2f, gOut = Wd / 2 + (float)t.def.barrier - 0.4f;
                // (a trap's two ends: no ruler-straight cut across against the lawn. The vertex tint (BakeTint, free at
                // run time) takes the stones a third of the way to the lawn's colour at the end row, fading out to the next row the far
                // LOD keeps (2-8 m, linear: no extra rows in the far twins), so the grass thins out into the gravel)
                var tintG = new List<Color>(); var egG = EnvTex.GroundMean(grassMean);
                void GStrip(int k, int j, float side)
                {
                    int first = v.Count;
                    Strip(t, k, j, side * gIn, side * gOut, 0.025f, 6, v, uv, tri);
                    for (int q = first; q < v.Count; q++)
                    {
                        bool leftVert = (q - first) % 2 == 0; // Strip adds (left, right) per point; left = larger lateral
                        float lat = side > 0 ? (leftVert ? gOut : gIn) : (leftVert ? gIn : gOut);
                        uv2g.Add(new Vector2(lat, (float)((k + (q - first) / 2) * t.ds)));
                        uv[q] = new Vector2(v[q].x, v[q].z);
                        int pr = k + (q - first) / 2; float fe = 0f;
                        if (ShotTrapEnd > 0f && j - k >= 2 * vS)
                        {
                            int g0 = (k / vS + 1) * vS, g1 = ((j - 1) / vS) * vS; // the kept rows next to the two ends
                            if (pr < g0) fe = (g0 - pr) / (float)(g0 - k); else if (pr > g1) fe = (pr - g1) / (float)(j - g1);
                        }
                        if (fe > 0f)
                        {
                            var vg = Environment.GroundTint(v[q].x, v[q].z, Environment.Lift(v[q].x, v[q].z));
                            tintG.Add(Color.Lerp(Color.white, new Color(Mathf.Min(1f, egG.r * vg.r / 0.50f), Mathf.Min(1f, egG.g * vg.g / 0.45f), Mathf.Min(1f, egG.b * vg.b / 0.36f), 1f), fe * ShotTrapEnd));
                        }
                        else tintG.Add(Color.white);
                    }
                }
                Runs(i => t.runL[i] == SurfaceType.Gravel, (k, j) => GStrip(k, System.Math.Min(j, t.N), 1));
                Runs(i => t.runR[i] == SurfaceType.Gravel, (k, j) => GStrip(k, System.Math.Min(j, t.N), -1));
                Material gm;
                if (GroundShaded)
                {
                    Vector4 gravGain; var gravPhoto = EnvTex.GravelPhoto(out gravGain); // CC0 photo stones (ASTC), else the runtime texture
                    gm = new Material(groundSh) { mainTexture = gravPhoto != null ? gravPhoto : EnvTex.Gravel() };
                    gm.SetVector("_Gain", gravGain);
                    gm.SetTexture("_MacroTex", EnvTex.Macro());
                    gm.SetVector("_DryTint", new Vector4(1, 1, 1, 0));
                    gm.SetVector("_Wall", new Vector4(wallLat, 0.1f, 0, 0));
                    gm.SetVector("_Ruts", new Vector4(gIn, 1f, 0, 0));
                }
                else gm = Mat(Color.white, EnvTex.Gravel());
                gm.mainTextureScale = new Vector2(1f / 2.5f, 1f / 2.5f);
                var ggo = MeshObj("Gravel", v, uv, tri, gm, true, uv2g); ggo.transform.SetParent(root);
                if (GroundShaded) BakeTint.AddLate(ggo.GetComponent<MeshFilter>().sharedMesh, tintG.ToArray());
            }
        }
        if (Street(t))
        {
            // street circuit: paved shoulders out to the walls, and (on hills) the retaining wall below the street
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float edge = Wd / 2 + 3.3f;
            Strip(t, 0, t.N, Wd / 2, edge, 0.028f, 6, v, uv, tri);
            Strip(t, 0, t.N, -Wd / 2, -edge, 0.028f, 6, v, uv, tri);
            Waterfront.TunnelRoof(t, v, uv, tri);
            MeshObj("Pavement", v, uv, tri, Mat(Color.white, EnvTex.Paving(), 0.1f)).transform.SetParent(root);
            if (t.h != null)
            {
                v = new List<Vector3>(); uv = new List<Vector2>(); tri = new List<int>();
                for (int side = -1; side <= 1; side += 2)
                {
                    int start = v.Count;
                    for (int i = 0; i <= t.N; i++)
                    {
                        var p = t.pts[i % t.N];
                        var top = W(p.x + p.nx * edge * side, p.y + p.ny * edge * side, 0.03f);
                        v.Add(top); v.Add(top + Vector3.down * 18f);
                        float u = (float)(i * t.ds) / 4f; uv.Add(new Vector2(u, 0)); uv.Add(new Vector2(u, 4.5f));
                        if (i < t.N)
                        {
                            int k = start + i * 2;
                            tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 3);
                            tri.Add(k); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 3); tri.Add(k + 1);
                        }
                    }
                }
                MeshObj("RetainingWalls", v, uv, tri, Mat(new Color(0.96f, 0.94f, 0.90f), EnvTex.Stone(), 0.1f)).transform.SetParent(root);
            }
        }
        { WorldBuilder.LoadMark("WB"); yield return null; }
        Waterfront.BuildTunnel(t, root, Street(t));
        BuildBridges(t, root);
        { WorldBuilder.LoadMark("WB"); yield return null; }   // (Dec 19: more, shorter pieces, so the loading page's animation keeps moving: the same calls in the same order)
        Trackside.Build(t, root, Street(t));
        { WorldBuilder.LoadMark("WB"); yield return null; }
        BuildTerrain();
        { WorldBuilder.LoadMark("WB"); yield return null; }
        if (GroundShaded && !Street(t)) BuildVerge(t, grass, wallLat, root);
        Scenery.Build(t, root, Street(t)); // street circuit (Marina, 9 m wide) -> walls; others -> guardrails
        { WorldBuilder.LoadMark("WB"); yield return null; }
        // landmarks, hillside blocks, yachts (Environment.cs); the blocks go with the fences, out of the baked shadow map
        if (Trackside.Late == null) Trackside.Late = new GameObject("TracksideLate");
        Environment.Props(t, root, Trackside.Late.transform);

        // playground pad + skidpad rings + distance boards + slalom cones, under one object (PadRoot) that GameManager
        // shows only in the playground (ShowPad): an 800 x 480 m grey square beside the circuit showed in every aerial
        // and overview shot (Dec 14). It is still built with every world (the playground reuses the circuit's world, and
        // the land, trees and scenery keep clear of it as before: nothing else changes), just hidden outside it.
        {
            var padRoot = new GameObject("PlaygroundPad"); padRoot.transform.SetParent(root, false); PadRoot = padRoot;
            var proot = padRoot.transform;
            var pad = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(pad.GetComponent<Collider>());
            pad.name = "Playground"; pad.transform.SetParent(proot);
            pad.transform.position = new Vector3(Pad.center.x, 0.03f, Pad.center.y); pad.transform.rotation = Quaternion.Euler(90, 0, 0);
            pad.transform.localScale = new Vector3(Pad.width, Pad.height, 1);
            var pm = Mat(Color.white, AsphaltTex(), 0.15f); pm.mainTextureScale = new Vector2(Pad.width / 8, Pad.height / 8);
            pad.GetComponent<MeshRenderer>().sharedMaterial = pm;
            var paint = Mat(new Color(0.95f, 0.95f, 0.93f));
            var sk = new Vector2(Pad.xMax - 110, Pad.center.y);
            foreach (float rad in new[] { 30f, 50f }) Ring(proot, sk, rad, paint);
            Box(proot, new Vector3(PadStart.x, 0.04f, PadStart.y), new Vector3(0.6f, 0.01f, 20), paint);
            for (int d = 100; d <= 560; d += 10)
                Box(proot, new Vector3(PadStart.x + d, 0.04f, Pad.center.y - 14), new Vector3(d % 50 == 0 ? 0.5f : 0.2f, 0.01f, d % 50 == 0 ? 10 : 4), paint);
            var cone = Mat(new Color(1f, 0.48f, 0.1f));
            for (int i = 0; i < 30; i++)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(proot); c.transform.position = new Vector3(Pad.center.x - 300 + i * 15, 0.375f, Pad.center.y + 120);
                c.transform.localScale = new Vector3(0.45f, 0.375f, 0.45f); c.GetComponent<MeshRenderer>().sharedMaterial = cone;
            }
        }

        // trees: one mesh of crossed, alpha-tested cards (Foliage.shader), so thousands cost one draw call. Kind, mix and density come
        // from the circuit's environment: spruce belts at Greenwood, tall park trees at Parkside, palms and pines at Marina...
        Environment.Trees(t, root, ext);
        { WorldBuilder.LoadMark("WB"); yield return null; }
        Drape(root.gameObject);
        { WorldBuilder.LoadMark("WB"); yield return null; }
        var late = Trackside.Late; // fences and ground decals: lit by the bake, but kept out of its shadow map
        if (late != null) Drape(late);
        // the real surroundings' meshes, at their final heights (after Drape), lit by the bake below like the rest
        LandShadowPrint.Prepare(root, -sunGo.transform.forward); // (RealWorld prints the sun shadows into its land map)
        { WorldBuilder.LoadMark("WB"); yield return null; }
        var rwb = RealWorld.BuildSteps(t, root);
        while (rwb.MoveNext()) yield return null;
        { WorldBuilder.LoadMark("WB"); yield return null; }
        Landmarks.Build(root, t); // Adi's hand-placed models (MapEdits.models), merged per material, lit by the bake below
        { WorldBuilder.LoadMark("WB"); yield return null; }
        // lighting baked into the vertices (LightBake.cs); if the phone can't run that shader, the sun and
        // real-time shadows are used as before
        if (LightBake.Begin(t, -sunGo.transform.forward))
        {
            LightBake.AddOccluders(root.gameObject);
            if (late != null) late.transform.SetParent(root, false);
            { WorldBuilder.LoadMark("WB"); yield return null; }
            var lba = LightBake.ApplySteps(root.gameObject); while (lba.MoveNext()) yield return null;
            sun.shadows = LightShadows.None; sun.cullingMask = ~(1 << LightBake.CarLayer);
            var carSunGo = new GameObject("CarSun"); carSunGo.transform.SetParent(root); carSunGo.transform.rotation = sunGo.transform.rotation;
            var cs2 = carSunGo.AddComponent<Light>(); cs2.type = LightType.Directional; cs2.color = sun.color; cs2.intensity = sun.intensity * Sky.CarSunK; // (GameManager drives it from Sky.CarSunShare)
            cs2.shadows = LightShadows.None; cs2.cullingMask = 1 << LightBake.CarLayer;
            LightBake.CarSun = cs2;
        }
        if (late != null && late.transform.parent != root) late.transform.SetParent(root, false);
        Trackside.Late = null;
        { WorldBuilder.LoadMark("WB"); yield return null; }
        // ambient occlusion, dirt and variety tints on top of the baked light, then the fence shader (before batching)
        BakeTint.Apply(LightBake.Active);
        Trackside.AfterBake(root.gameObject);
        { WorldBuilder.LoadMark("WB"); yield return null; }
        // the road is lit now (vertex colours): hand it to Road.shader
        if (roadR != null) { if (LightBake.Active) roadR.sharedMaterial = roadMat; else RoadShaded = false; }
        // the pit road (Trackside.PitSurface): the track's material on the pit variant of its shader (same asphalt, dust,
        // wear and sheen; no timing loops); it keeps its plain baked material if the road has none
        var pitR = Trackside.PitRoadR;
        if (pitR != null && roadR != null && LightBake.Active)
        {
            var pitSh = Resources.Load<Shader>("RoadPit");
            if (pitSh != null && pitSh.isSupported)
            {
                var pm = new Material(roadMat) { name = "RoadPit", shader = pitSh };
                pm.SetVector("_Loops", new Vector4(1e5f, -1e4f, -1e4f, 0f));
                pitR.sharedMaterial = pm;
            }
            else pitR = null;
        }
        else pitR = null;
        if (roadR != null && LightBake.Active) { var rsb = RoadShadow.BuildSteps(t, root.gameObject, roadR, sun, pitR); while (rsb.MoveNext()) yield return null; } // sharp sun shadows on the road (before batching)
        { WorldBuilder.LoadMark("WB"); yield return null; }
        BakeTint.ApplyLate(LightBake.Active); // the ribbons' own tints, on top of the shadow split (BakeTint.cs), before their far LOD
        EnvSurface.Attach(root.gameObject, GroundShaded ? groundSh : null, FoliageShader, ModelInstancing.ShaderFor(root.gameObject)); // Low: LOD 150 (mip bias, no sway)
        { WorldBuilder.LoadMark("WB"); yield return null; }
        RibbonLod.Build(t, root.gameObject); // the road, kerbs, verges, gravel, run-off strips, pavements: 256 m tiles with a far twin (RibbonLod.cs)
        { WorldBuilder.LoadMark("WB"); yield return null; }
        { var svp = SectorVisibility.PrepareSteps(t, root.gameObject); while (svp.MoveNext()) yield return null; } // cut circuit-wide meshes into tiles, per-sector view sets (SectorVisibility.cs)
        { WorldBuilder.LoadMark("WB"); yield return null; }
        StaticBatchingUtility.Combine(root.gameObject);
        { WorldBuilder.LoadMark("WB"); yield return null; }

        // one reflection capture of sky + ground, rendered once: cheap, and makes the paint look real
        QualitySettings.realtimeReflectionProbes = true;
        var probeGo = new GameObject("SkyReflection"); probeGo.transform.SetParent(root); probeGo.transform.position = new Vector3(cx, 2, cy);
        var probe = probeGo.AddComponent<ReflectionProbe>();
        probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
        probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
        probe.size = new Vector3(5000, 2000, 5000); probe.resolution = 128; probe.hdr = false;
        // the bright procedural sky behind the clouds, at full strength (the paint reflects a clear blue sky, not grey)
        probe.clearFlags = UnityEngine.Rendering.ReflectionProbeClearFlags.Skybox; probe.intensity = 1f;
        // sky only (skybox + the cloud/haze layer): grass reflected in the glossy paint showed as green patches
        probe.cullingMask = 1 << Sky.Layer; probe.farClipPlane = 3000;
        // clouds + sun glare (camera-following, so made after static batching); renders the probe once, clouds included
        Sky.Create(root, skyLook, -sunGo.transform.forward, probe);
        FarSkyline.Build(root, t, -sunGo.transform.forward); // the real far mountains as a sky band (FarSkyline.cs; 1 draw call)
        // trackside reflections for the car paint: small world cubes along the lap, baked once (Medium / High; CarEnv.cs)
        CarEnv.Attach(root, t);
        // what the car paint reflects below the horizon (the road), and full reflections unless in shade
        Shader.SetGlobalColor("_GroundRefl", env.groundRefl);
        Shader.SetGlobalFloat("_CarLit", 1f);
        Built = root.gameObject;
    }

    static void Box(Transform root, Vector3 pos, Vector3 size, Material m)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(b.GetComponent<Collider>());
        b.transform.SetParent(root); b.transform.position = pos; b.transform.localScale = size;
        var r = b.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
    static void Ring(Transform root, Vector2 c, float rad, Material m)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        int seg = 160;
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2 / seg;
            v.Add(new Vector3(c.x + Mathf.Cos(a) * (rad + 0.2f), 0.045f, c.y + Mathf.Sin(a) * (rad + 0.2f)));
            v.Add(new Vector3(c.x + Mathf.Cos(a) * (rad - 0.2f), 0.045f, c.y + Mathf.Sin(a) * (rad - 0.2f)));
            uv.Add(Vector2.zero); uv.Add(Vector2.one);
            if (i < seg) { int k = i * 2; tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 3); }
        }
        MeshObj("Ring", v, uv, tri, m).transform.SetParent(root);
    }
}
