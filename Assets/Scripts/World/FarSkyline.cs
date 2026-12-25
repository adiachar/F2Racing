// FarSkyline.cs — the real far horizon round a circuit (Montseny, the Styrian Alps, the Ardennes ridges, the
// Alpes-Maritimes ...), beyond the real terrain that RealWorld.cs draws, for about nothing on a phone.
//
// Data: Resources/World/<Name>_Sky.bytes (Name = the circuit id with a capital first letter, like WorldData), made
// offline by Tools/RealWorld/skyline.py from the real elevation model: for 720 game bearings (every 0.5 degree;
// 0 = +Z, 90 = +X) the horizon seen from the circuit's centre beyond the drawn terrain grid, Earth curvature and
// refraction included, in two layers: b = the highest ridge (far mountains), a = the highest land in front of it
// (the foreground ridge line: mid-distance hills).
// Format F2S1 v1, little-endian:
//   "F2S1", int32 version (1), int32 n (720), int32 layers (2),
//   float cx, cz       game x, z the rays start from (the centre of the track's bounding box)
//   float eyeY         game Y of the eye the angles are measured from (mean track height + 5 m)
//   float offset       game Y = metres above sea + offset
//   float northDeg     game bearing of true north;   float maxKm   ray length
//   n records (game bearing i * 360 / n), 10 floats each:
//     footDeg, d0Km    elevation angle of the land where the terrain grid ends, and that distance
//     per layer a, b:  angleDeg (elevation of the ridge), distKm, heightM (above sea), slope (ground rise / run)
//   Layer a equal to layer b in all four values = no separate near ridge on that bearing.
//
// Drawing: ONE mesh, one draw call, nothing per frame on the CPU. Its vertices hold directions (sin bearing,
// tan elevation, cos bearing) and Skyline.shader puts them round whichever camera renders it (the race camera, the
// trackside reflection cubes), at the far plane's depth with ZTest on and no depth write, in the queue right after
// the cloud / haze dome: every real object (terrain, trees, buildings, the sea) covers it, it covers only the sky.
// The elevation follows the camera's place (parallax in height only: the bearing stays): a ridge d km out along a
// bearing is seen higher from a camera nearer to it or lower down, so the band's foot keeps meeting the real
// terrain's edge anywhere on the lap (the angles were measured from the centre, at the mean track height + 5 m).
// Rows per bearing: a 0.06-degree feather above the crest (soft, anti-aliased ridge line), a faintly lighter crest, the
// body, then a fade to the fog colour at the foot (the land at the grid edge) and, for layer b, a fog-coloured strip
// down to 40 degrees below the horizon that fills any gap between the drawn land and the band (from an aerial camera
// the terrain's edge drops far under the band's foot; the shader also fades the ridges into the haze from the air). Layer a is drawn over
// layer b (same mesh, later triangles).
// Colour (vertex data): the ridge's land colour (forest / farmland / rock / Mediterranean scrub by height and slope,
// snow on the Alps' high peaks, a slow variation along the ring, darker towards the sun) as a multiplier of a
// reference haze colour; the shader multiplies it by the live fog colour (so it follows weather, evening and night) and
// lays on aerial perspective by the ridge's effective haze distance (thinner air up high) against the live fog end (so
// rain hides it), then the colour grade like every world shader.
// Low relief (a far tree line on the flat) gets less contrast. Without real terrain (procedural land) the band's body
// goes down to the horizon instead of the grid-edge foot.
// Far cities (EnvDef.cities, Red Hill's downtown): seeded towers in the same mesh, between the far and the near ridge.
// Cost: one draw call, 7.9k vertices / 6.6-12.3k triangles of a thin band (+4 a far-city tower), a pass-through fragment shader on sky pixels.
using System;
using FormulaSim;
using UnityEngine;

public static class FarSkyline
{
    const int Rows = 6;                      // per bearing and layer (layer a uses the first 5)
    const float Feather = 0.06f;             // degrees: alpha 0 -> 1 above the crest
    const float FogStripTo = -40f;           // degrees: the bottom of layer b's fog strip (fills down to the terrain from the air)
    static readonly Color FogRef = new Color(0.62f, 0.76f, 0.90f); // the haze the land colours are measured against (sRGB, as Sky.cs)

    sealed class Data
    {
        public int n; public float cx, cz, eyeY, offset, north, maxKm;
        public float[] foot, d0, ang, dist, hgt, slope; // ang ... slope: [layer * n + i], layer 0 = a, 1 = b
    }
    static Data cache; static string cacheId; static bool cacheSet;
    static Mesh mesh; static Material mat;
    public static int Triangles;             // of the last build (performance notes)
    // Adi, Dec 19 ("are our far mountains dense with trees?"): the far woods a little darker and, in Skyline.shader, a
    // canopy of crowns over them (light and shade at ~0.12 degree, fading into the haze) and a ragged treetop crest
    // instead of a smooth ridge line. Same mesh and draw call; a few ALU on the band's sky pixels. Shots: farwood= canopy=
    public static float FarWood = 0.82f, Canopy = 1f;

    // true when this circuit has skyline data (Environment.Backdrop then leaves its hill rings out on real terrain)
    public static bool Has(Track t) => Get(t) != null;

    static Data Get(Track t)
    {
        string id = t != null && t.def != null ? t.def.id : null;
        if (cacheSet && id == cacheId) return cache;
        cacheSet = true; cacheId = id; cache = null;
        string name = WorldData.FileName(id); if (name == null) return null;
        var ta = Resources.Load<TextAsset>("World/" + name + "_Sky");
        if (ta == null) return null;
        try { cache = Parse(ta.bytes); }
        catch (Exception e) { Debug.LogWarning("World/" + name + "_Sky: " + e.Message); cache = null; }
        Resources.UnloadAsset(ta);
        return cache;
    }

    static int I32(byte[] d, int p) => d[p] | d[p + 1] << 8 | d[p + 2] << 16 | d[p + 3] << 24;
    static float F32(byte[] d, int p)
    {
        if (BitConverter.IsLittleEndian) return BitConverter.ToSingle(d, p);
        var t = new[] { d[p + 3], d[p + 2], d[p + 1], d[p] }; return BitConverter.ToSingle(t, 0);
    }
    static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

    static Data Parse(byte[] b)
    {
        if (b == null || b.Length < 40 || b[0] != 'F' || b[1] != '2' || b[2] != 'S' || b[3] != '1') throw new FormatException("not an F2S1 file");
        if (I32(b, 4) != 1) throw new FormatException("version " + I32(b, 4));
        int n = I32(b, 8), layers = I32(b, 12);
        if (n < 8 || n > 4096 || layers != 2) throw new FormatException("bad size " + n + " x " + layers);
        const int Rec = 10;
        if (b.Length < 40 + n * Rec * 4) throw new FormatException("file ends early");
        var d = new Data { n = n, cx = F32(b, 16), cz = F32(b, 20), eyeY = F32(b, 24), offset = F32(b, 28), north = F32(b, 32), maxKm = F32(b, 36) };
        d.foot = new float[n]; d.d0 = new float[n]; d.ang = new float[2 * n]; d.dist = new float[2 * n]; d.hgt = new float[2 * n]; d.slope = new float[2 * n];
        for (int i = 0; i < n; i++)
        {
            int p = 40 + i * Rec * 4;
            d.foot[i] = F32(b, p); d.d0[i] = F32(b, p + 4);
            for (int l = 0; l < 2; l++)
            {
                int q = p + 8 + l * 16, k = l * n + i;
                d.ang[k] = F32(b, q); d.dist[k] = F32(b, q + 4); d.hgt[k] = F32(b, q + 8); d.slope[k] = F32(b, q + 12);
            }
            if (!Finite(d.foot[i])) d.foot[i] = 0f;
            for (int l = 0; l < 2; l++)
            {
                int k = l * n + i;
                if (!Finite(d.ang[k]) || d.ang[k] > 60f || d.ang[k] < -10f) d.ang[k] = d.foot[i];
                if (!Finite(d.dist[k]) || d.dist[k] < 0f) d.dist[k] = 50f;
                if (!Finite(d.hgt[k])) d.hgt[k] = 0f;
                if (!Finite(d.slope[k])) d.slope[k] = 0f;
            }
        }
        return d;
    }

    // every other bearing, keeping the higher one of each pair (peaks stay); per layer, so a ridge is never lost
    static Data Halve(Data s)
    {
        int n = s.n / 2;
        var d = new Data { n = n, cx = s.cx, cz = s.cz, eyeY = s.eyeY, offset = s.offset, north = s.north, maxKm = s.maxKm };
        d.foot = new float[n]; d.d0 = new float[n]; d.ang = new float[2 * n]; d.dist = new float[2 * n]; d.hgt = new float[2 * n]; d.slope = new float[2 * n];
        for (int j = 0; j < n; j++)
        {
            int a = 2 * j, b = 2 * j + 1;
            d.foot[j] = Mathf.Max(s.foot[a], s.foot[b]); d.d0[j] = Mathf.Min(s.d0[a], s.d0[b]);
            for (int l = 0; l < 2; l++)
            {
                int ka = l * s.n + a, kb = l * s.n + b, k = l * n + j, src = s.ang[kb] > s.ang[ka] ? kb : ka;
                d.ang[k] = s.ang[src]; d.dist[k] = s.dist[src]; d.hgt[k] = s.hgt[src]; d.slope[k] = s.slope[src];
            }
        }
        return d;
    }

    // ---------------------------------------------------------------- build (once per world build, after Sky.Create)
    // Builds the band under root; nothing when the circuit has no data or the phone cannot run the shader.
    public static GameObject Build(Transform root, Track t, Vector3 sunDir)
    {
        Triangles = 0;
        var d = Get(t);
        if (d == null) return null;
        if (WorldBuilder.Gfx <= 2 && d.n >= 720) d = Halve(d); // (Low / Medium: 1 degree a bearing, half the triangles)
        var sh = Resources.Load<Shader>("Skyline");
        if (sh == null || !sh.isSupported) return null;
        string id = t.def != null ? t.def.id : "";
        var tod = TimeOfDay.Current;
        int n = d.n;

        // per layer and bearing: crest / body colour multipliers and the effective haze distance
        var crest = new Color[2 * n]; var body = new Color[2 * n]; var haze = new float[2 * n]; var ok = new bool[2 * n]; var wood = new float[2 * n];
        bool dry = id == "marina" || id == "redhill"; // (Red Sun: the Vallès hills and the Montseny are wooded green, Adi Dec 14)
        Color forest = (dry ? L(0.36f, 0.38f, 0.29f) : L(0.20f, 0.27f, 0.19f)) * (EnvTex.ForestDark * FarWood); // (Adi, Dec 19: dense dark woods on the far mountains, as Real Racing 3)
        Color farm = dry ? L(0.50f, 0.46f, 0.36f) : L(0.33f, 0.36f, 0.24f);
        Color rock = dry ? L(0.62f, 0.60f, 0.55f) : L(0.50f, 0.48f, 0.45f);
        Color fog = FogRef.linear, snowV = Div(L(0.92f, 0.94f, 0.97f), fog);
        float treeline = dry ? 1400f : 1850f, eyeAsl = d.eyeY - d.offset;
        // the land towards the sun shows its shaded side: darker; away from it, its lit side
        var sunH = new Vector2(sunDir.x, sunDir.z); if (sunH.sqrMagnitude > 1e-6f) sunH.Normalize();
        float sunK = tod == TimeOfDay.Kind.Night ? 0f : tod == TimeOfDay.Kind.Evening ? 0.3f : tod == TimeOfDay.Kind.Morning ? 0.24f : 0.18f;
        for (int l = 0; l < 2; l++)
            for (int i = 0; i < n; i++)
            {
                int k = l * n + i;
                ok[k] = l == 1 || !SameAsB(d, i);
                float brg = i * 360f / n, h = d.hgt[k];
                float n1 = Noise(brg, 1 + l), n2 = Noise(brg, 7 + l), n3 = Noise(brg, 13 + l);
                float rk = Mathf.Max(SS(treeline - 250f, treeline + 350f, h), 0.6f * SS(0.55f, 1f, d.slope[k]));
                rk = Mathf.Clamp01(rk + 0.15f * n2);
                float low = (1f - SS(250f, 600f, h)) * (0.5f + 0.3f * n3); // low hills: farmland and woods
                Color s = Color.Lerp(Color.Lerp(forest, farm, low), rock, rk) * (1f + 0.12f * n1);
                wood[k] = (1f - low) * (1f - rk) * (1f - SS(2300f, 3000f, h)); // the share under forest: Skyline.shader's canopy
                float a = brg * Mathf.Deg2Rad;
                s *= 1f - sunK * (Mathf.Sin(a) * sunH.x + Mathf.Cos(a) * sunH.y);
                float sn = SS(2300f, 3000f, h) * Mathf.Clamp01(0.6f + 0.4f * n3); // summer snow: the Alps' high peaks only
                Color v = Div(s, fog);
                Color c = Color.Lerp(Color.Lerp(v, Color.white, 0.08f), snowV, sn); // a faintly lighter crest (0.22 read as a glowing rim)
                Color bo = Color.Lerp(v, snowV, 0.55f * sn);
                c.a = bo.a = 1f;
                crest[k] = c; body[k] = bo;
                // effective haze distance (km): the haze thins with height (scale height 1.5 km), so high peaks stay clearer
                float dh = Mathf.Max(h - eyeAsl, 1f);
                float f = dh > 1.01f ? 1500f / dh * (1f - Mathf.Exp(-dh / 1500f)) : 1f;
                haze[k] = Mathf.Max(d.dist[k] * f, 0.1f);
            }
        // the haze distance smoothed along the ring (log space, +-3 degrees): where the far ridge jumps from one mountain to
        // another the colour changes over a few degrees instead of a vertical seam
        SmoothLog(haze, ok, 0, n); SmoothLog(haze, ok, n, n);

        // ---------------------------------------------------------------- the mesh
        int nv0 = n * (Rows + Rows - 1);
        var towers = Towers(d, Environment.Cur != null ? Environment.Cur.cities : null, fog);
        int nv = nv0 + towers.Count * 8;
        var pos = new Vector3[nv]; var col = new Vector4[nv]; var hz = new Vector4[nv];
        var rowsB = new float[Rows]; var fadeB = new float[] { 0f, 0f, 0f, 0.3f, 1f, 1f };
        var flat = new bool[2 * n];
        // no real terrain here (procedural land and hill rings): the land at the grid edge is not drawn, so the band's
        // body goes down to the horizon instead of stopping at that foot
        bool real = RealWorld.Active && RealWorld.HasTerrain;
        for (int l = 0; l < 2; l++)
        {
            int rows = l == 1 ? Rows : Rows - 1, off = l == 1 ? 0 : n * Rows;
            for (int i = 0; i < n; i++)
            {
                int k = l * n + i;
                float foot = real ? d.foot[i] : Mathf.Min(d.foot[i], 0f), top = d.ang[k], ht = top - foot;
                bool coll = !ok[k] || ht < 0.02f;
                flat[k] = coll;
                if (coll) { top = foot; ht = 0f; }
                rowsB[0] = coll ? foot : top + Feather;
                rowsB[1] = top;
                rowsB[2] = top - Mathf.Min(0.3f, 0.25f * ht);
                rowsB[3] = Mathf.Min(foot + 0.5f * ht, rowsB[2]);
                rowsB[4] = foot;
                // (the fog strip reaches far down: from an aerial camera the drawn terrain's edge drops ~10-15 degrees under
                // the band's foot, and the gap between them showed the sky; the terrain covers the strip everywhere else)
                rowsB[5] = FogStripTo;
                // low relief (a far tree line on the flat): less contrast, so the horizon is a soft line, not a dark rim
                // over the fogged land in front
                float relief = 0.35f + 0.65f * SS(0.1f, 1f, ht);
                float a = i * 2f * Mathf.PI / n, sa = Mathf.Sin(a), ca = Mathf.Cos(a);
                for (int r = 0; r < rows; r++)
                {
                    int v = off + i * rows + r;
                    pos[v] = new Vector3(sa, Mathf.Tan(rowsB[r] * Mathf.Deg2Rad), ca);
                    Color c = r <= 1 ? crest[k] : body[k];
                    col[v] = new Vector4(c.r, c.g, c.b, r == 0 ? 0f : 1f);
                    // (the parallax distance: the ridge's for its rows, the grid edge's for the foot and the strip below)
                    hz[v] = new Vector4(haze[k], 1f - (1f - fadeB[r]) * relief, coll || r > 3 ? d.d0[i] : Mathf.Max(d.dist[k], d.d0[i]), coll || r > 3 ? 0f : wood[k] * Canopy);
                }
            }
        }
        // triangles: layer b first, then layer a over it; quads whose both sides are collapsed are left out
        var tri = new System.Collections.Generic.List<int>(n * 2 * (Rows - 1) * 6);
        for (int l = 1; l >= 0; l--)
        {
            int rows = l == 1 ? Rows : Rows - 1, off = l == 1 ? 0 : n * Rows;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                bool both = flat[l * n + i] && flat[l * n + j];
                for (int r = 0; r + 1 < rows; r++)
                {
                    if (both && r < 4) continue; // (layer b keeps its fog strip below the foot everywhere)
                    int a0 = off + i * rows + r, a1 = off + j * rows + r, b0 = a0 + 1, b1 = a1 + 1;
                    tri.Add(a0); tri.Add(b0); tri.Add(a1); tri.Add(a1); tri.Add(b0); tri.Add(b1);
                }
            }
            // the far cities between the far ridge (layer b, behind them) and the near one (layer a, in front of their foot)
            if (l == 1) CityMesh(towers, nv0, pos, col, hz, tri);
        }
        if (mesh != null) UnityEngine.Object.Destroy(mesh);
        mesh = new Mesh { name = "FarSkyline" };
        mesh.vertices = pos; mesh.SetUVs(0, col); mesh.SetUVs(1, hz); mesh.SetTriangles(tri, 0, false);
        // the shader places the band round the camera: bounds that always hold the camera, so it is never culled
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200000f);
        mesh.UploadMeshData(true);
        Triangles = tri.Count / 3;

        if (mat != null) UnityEngine.Object.Destroy(mat);
        mat = new Material(sh) { name = "FarSkyline" };
        // time of day: the shaded far land is bluer in the golden hour (the fog colour already carries the warmth)
        Vector4 tint = tod == TimeOfDay.Kind.Evening ? new Vector4(0.85f, 0.85f, 1.0f, 1f) : tod == TimeOfDay.Kind.Morning ? new Vector4(0.95f, 0.97f, 1f, 1f) : Vector4.one;
        mat.SetVector("_Tint", tint); // (a vector: no sRGB conversion of a multiplier)
        mat.SetVector("_SkyCentre", new Vector4(d.cx, d.eyeY, d.cz, 0f)); // where the angles were measured from
        // haze: first shots (Marina's ridge at 3.7 km, Alpine Ring's at 16-23 km) were pale ghosts over the solid green of the
        // real terrain in front; longer haze (12 x the fog end), clearer near ridges (0.88) and less floor (2 km)
        mat.SetVector("_SkyHaze", new Vector4(12f, 0.88f, 2f, 0f));

        var go = new GameObject("FarSkyline"); go.transform.SetParent(root, false);
        go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity; // (the band never moves: the shader follows the camera)
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        return go;
    }

    // ---------------------------------------------------------------- far cities (EnvDef.cities)
    // A skyline on the horizon past the real terrain (Red Hill's downtown, 18 km from the circuit): every tower a flat
    // upright quad in the band's direction space (bearing span, elevation of its foot and top with the Earth's curvature
    // and refraction as skyline.py), a narrower setback quad on top of some; seeded, generic boxes (no real building).
    // Hazed by its distance like the ridges, a little more at the foot (the dust layer over the land); the farthest
    // towers drawn first. Drawn after the far ridge and before the near one, so a ridge in front hides the city's foot.
    // Cost: in the band's mesh and draw call, 4 triangles a tower (~120 for a city of 30).
    struct Tower { public float brg, half, foot, top, cut, cutHalf, km; public Color c, cTop; }
    static readonly Color[] Facade = { new Color(0.50f, 0.56f, 0.62f), new Color(0.63f, 0.65f, 0.67f), new Color(0.74f, 0.72f, 0.68f),
                                       new Color(0.40f, 0.45f, 0.52f), new Color(0.82f, 0.81f, 0.78f), new Color(0.56f, 0.58f, 0.60f),
                                       new Color(0.68f, 0.62f, 0.54f) };
    static System.Collections.Generic.List<Tower> Towers(Data d, FarCity[] cities, Color fog)
    {
        var list = new System.Collections.Generic.List<Tower>();
        if (cities == null) return list;
        float eyeAsl = d.eyeY - d.offset;
        foreach (var city in cities)
        {
            if (city == null || city.towers <= 0 || city.km <= 0.5f) continue;
            var rnd = new System.Random(city.seed);
            for (int t = 0; t < city.towers; t++)
            {
                // across the line of sight (km, the tall ones towards the middle) and along it
                float u = (float)rnd.NextDouble(), x = (u - 0.5f) * city.width, y = ((float)rnd.NextDouble() - 0.5f) * city.depth;
                if (t == 0) { x *= 0.25f; y *= 0.25f; }
                float edge = Mathf.Abs(x) / Mathf.Max(0.01f, city.width * 0.5f);
                float h = t == 0 ? city.tallest : city.tallest * (0.16f + 0.62f * Mathf.Pow((float)rnd.NextDouble(), 1.6f)) * (1f - 0.5f * edge * edge);
                float km = city.km + y, D = km * 1000f, w = 22f + 30f * (float)rnd.NextDouble();
                var tw = new Tower { km = km };
                tw.brg = d.north + city.bearing + Mathf.Atan2(x, km) * Mathf.Rad2Deg;
                tw.half = Mathf.Atan2(w * 0.5f, D) * Mathf.Rad2Deg;
                float drop = D / (2f * 6371000f) * 0.87f * Mathf.Rad2Deg; // (curvature with refraction, as skyline.py)
                tw.foot = Mathf.Atan2(city.ground - 30f - eyeAsl, D) * Mathf.Rad2Deg - drop; // (30 m under its ground: no gap)
                tw.top = Mathf.Atan2(city.ground + h - eyeAsl, D) * Mathf.Rad2Deg - drop;
                // a setback crown on some (the top 10-18 %, 55-75 % as wide)
                tw.cut = rnd.NextDouble() < 0.4 ? tw.top - (tw.top - tw.foot) * (0.10f + 0.08f * (float)rnd.NextDouble()) : tw.top;
                tw.cutHalf = tw.half * (0.55f + 0.2f * (float)rnd.NextDouble());
                Color fc = Facade[rnd.Next(Facade.Length)] * (0.88f + 0.22f * (float)rnd.NextDouble());
                tw.c = Div(fc.linear, fog); tw.cTop = Div((fc * 1.08f).linear, fog); // (the sky in the glass near the top)
                list.Add(tw);
            }
        }
        list.Sort((a, b) => b.km.CompareTo(a.km)); // the farthest first
        return list;
    }
    static void CityMesh(System.Collections.Generic.List<Tower> towers, int v0, Vector3[] pos, Vector4[] col, Vector4[] hz, System.Collections.Generic.List<int> tri)
    {
        int v = v0;
        foreach (var tw in towers)
        {
            bool step = tw.cut < tw.top;
            for (int part = 0; part < 2; part++)
            {
                float y0 = part == 0 ? tw.foot : tw.cut, y1 = part == 0 ? tw.cut : tw.top, hw = part == 0 ? tw.half : tw.cutHalf;
                if (part == 1 && !step) { y0 = y1 = tw.top; hw = 0f; } // (no setback: a degenerate quad, left out below)
                float a0 = (tw.brg - hw) * Mathf.Deg2Rad, a1 = (tw.brg + hw) * Mathf.Deg2Rad;
                float t0 = Mathf.Tan(y0 * Mathf.Deg2Rad), t1 = Mathf.Tan(y1 * Mathf.Deg2Rad);
                pos[v] = new Vector3(Mathf.Sin(a0), t0, Mathf.Cos(a0)); pos[v + 1] = new Vector3(Mathf.Sin(a1), t0, Mathf.Cos(a1));
                pos[v + 2] = new Vector3(Mathf.Sin(a0), t1, Mathf.Cos(a0)); pos[v + 3] = new Vector3(Mathf.Sin(a1), t1, Mathf.Cos(a1));
                Color lo = part == 0 ? tw.c : tw.cTop, hi = tw.cTop;
                col[v] = col[v + 1] = new Vector4(lo.r, lo.g, lo.b, 1f); col[v + 2] = col[v + 3] = new Vector4(hi.r, hi.g, hi.b, 1f);
                // (haze km, fade towards the haze colour: a little at the foot, the dust layer; parallax km)
                // (a negative haze distance marks a city tower for the shader: it keeps some contrast from the air)
                hz[v] = hz[v + 1] = new Vector4(-tw.km, part == 0 ? 0.3f : 0f, tw.km, 0f); hz[v + 2] = hz[v + 3] = new Vector4(-tw.km, 0f, tw.km, 0f);
                if (y1 > y0 && hw > 0f) { tri.Add(v); tri.Add(v + 2); tri.Add(v + 1); tri.Add(v + 1); tri.Add(v + 2); tri.Add(v + 3); }
                v += 4;
            }
        }
    }

    static bool SameAsB(Data d, int i)
    {
        int a = i, b = d.n + i;
        return d.ang[a] == d.ang[b] && d.dist[a] == d.dist[b] && d.hgt[a] == d.hgt[b] && d.slope[a] == d.slope[b];
    }

    static Color L(float r, float g, float b) => new Color(r, g, b).linear;
    static Color Div(Color a, Color b) => new Color(a.r / b.r, a.g / b.g, a.b / b.b, 1f);
    static float SS(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

    // triangular window of +-6 samples, in log space, over the valid entries of v[o .. o + n) (wrapping round the ring)
    static void SmoothLog(float[] v, bool[] ok, int o, int n)
    {
        const int W = 6;
        var src = new float[n];
        for (int i = 0; i < n; i++) src[i] = Mathf.Log(Mathf.Max(v[o + i], 0.01f));
        for (int i = 0; i < n; i++)
        {
            if (!ok[o + i]) continue;
            float s = 0f, w = 0f;
            for (int j = -W; j <= W; j++)
            {
                int q = ((i + j) % n + n) % n;
                if (!ok[o + q]) continue;
                float wt = W + 1 - Mathf.Abs(j);
                s += src[q] * wt; w += wt;
            }
            v[o + i] = Mathf.Exp(s / w);
        }
    }

    // slow value noise round the ring (bearing in degrees, periodic), -1 .. 1: cells of 24, 12 and 6 degrees
    static float Noise(float deg, int s)
    {
        float sum = 0f, amp = 1f, norm = 0f; int cells = 15;
        for (int o = 0; o < 3; o++)
        {
            float u = deg / 360f * cells; int i = Mathf.FloorToInt(u); float f = u - i; f = f * f * (3f - 2f * f);
            int i0 = ((i % cells) + cells) % cells, i1 = (i0 + 1) % cells;
            sum += amp * Mathf.Lerp(Hash(i0, s + o * 31), Hash(i1, s + o * 31), f);
            norm += amp; amp *= 0.5f; cells *= 2;
        }
        return sum / norm * 2f - 1f;
    }
    static float Hash(int x, int s)
    {
        unchecked
        {
            int h = x * 374761393 + s * 668265263;
            h = (h ^ (int)((uint)h >> 13)) * 1274126177;
            return (uint)(h ^ (int)((uint)h >> 16)) / 4294967296f;
        }
    }
}
