// LightBake.cs — lighting worked out once, when the track loads, and stored in the vertex colours.
// The sun never moves and the world is built by code, so nothing has to be computed again per frame:
//  * a "roof map" (height of the tallest thing in every 1.5 m square) is drawn from all the world meshes;
//  * every vertex then gets: sunlight (if a ray towards the sun clears the roof map), sky light, and a darker
//    tone close to walls and buildings (ambient occlusion).
// The world is then drawn by a shader that only reads a texture and that colour (Baked.shader): building shadows
// across the street, dark wall bases and soft shading at almost no cost per frame, with no shadow maps.
// Cars are lit by their own light, which dims when the player's car drives into a baked shadow.
// Light model (load time only):
//  * sun: one march over the roof map per vertex; the closest the ray passes over an obstacle, against a penumbra
//    that widens with distance, gives soft shadow edges (no extra rays);
//  * sky light: blue from above, warm bounce from the sunlit ground below (from the sun's colour and height);
//  * ambient occlusion: a near ring (contact shadow at wall bases, kerb walls, barriers), a far ring (streets,
//    stands), and "cover" (a roof above: under grandstands, bridges and in the tunnel) - all on the ambient only;
//  * night (TimeOfDay, street circuits): floodlights on posts along the track baked in like the tunnel lamps,
//    with a cheap 3-sample occlusion test each, and the posts themselves (one mesh, glowing heads).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static class LightBake
{
    public static bool Active;
    public static Light CarSun;
    public const int CarLayer = 4;
    static float[] roof; static int nx, nz; static float x0, z0, cell, maxH;
    // the roof map without the foliage (card, model and far tree-line trees), for RealWorld's far land twin only
    // (EnvRealLandLod, past LandLodDist): its 16-32 m triangles turned each tree shadow into a big dark star, and from
    // the air (drone shots, overview) the trees are culled out there while those blobs stayed. Load time only (Apply).
    static float[] roofNT, roofR; static bool treeOcc;
    static Vector3 toSun; static Vector2 sunDir; static float sunSlope;
    static Shader shader;
    static readonly Color LampCol = new Color(0.55f, 0.45f, 0.3f);
    // set per time of day by Sky.Setup (SetLight: the sun in linear x intensity); these defaults are the afternoon
    static Color SunCol = new Color(1f, 0.89f, 0.71f) * 1.45f, Sky = new Color(0.37f, 0.45f, 0.58f), Bounce;
    static readonly Color GroundAlbedo = new Color(0.36f, 0.31f, 0.24f) * 0.75f; // warm: asphalt, dry grass, sand
    static bool night;
    // the open sky on a clear day is a big, bright light: shade is a clean blue-grey at ~0.36 of the sun side in linear
    // (~0.58 on screen after the grade: crisp, readable shadows, Real Racing look), not the near-black of a single sun
    // lamp, nor the flat, blue-cast look of a sky as strong as the sun. 1 at night (the floodlights do the work).
    static float ambGainDay = 1.32f;
    // (depth pass: sky fill lowered ~40 % and the sun raised ~22 %, so the sunlit total is unchanged but shade is ~0.45-0.5 of sunlit on screen)
    static float AmbGain => night ? 1f : ambGainDay;
    public static Vector3 ToSun => toSun;
    // day: sunlit faces a touch warmer, the sky fill in the shade a touch cooler and bluer (Real Racing's light), each
    // close to luma-neutral so the picture keeps its brightness. RoadShadow applies the same sun tint to _F2SunLin.
    static readonly Color SunWarm = new Color(1.04f, 1f, 0.94f), AmbCool = new Color(0.96f, 0.995f, 1.06f);
    public static Color SunTint => night ? Color.white : SunWarm;
    public static bool Night => night;
    // the light of open, flat ground in full shade over its light in the sun (per channel, linear): BakeVertex's sky and
    // sun for an up-facing vertex (LandShadowPrint: the sun shadows printed into the land map)
    public static Color GroundShade(Vector3 towardsSun)
    {
        Color amb = Sky * AmbGain, sun = SunCol * Mathf.Max(0f, towardsSun.normalized.y);
        if (!night) { amb *= AmbCool; sun *= SunWarm; }
        return new Color(amb.r / Mathf.Max(amb.r + sun.r, 1e-4f), amb.g / Mathf.Max(amb.g + sun.g, 1e-4f), amb.b / Mathf.Max(amb.b + sun.b, 1e-4f), 1f);
    }
    static Track track;

    public static void SetLight(Color sunTimesIntensity, Color sky, bool isNight, float ambGain = 1.32f) { SunCol = sunTimesIntensity; Sky = sky; night = isNight; ambGainDay = ambGain; }

    public static bool Begin(Track t, Vector3 towardsSun)
    {
        Active = false;
        if (shader == null) shader = Resources.Load<Shader>("Baked");
        if (shader == null || !shader.isSupported) return false;
        var bb = t.Bounds(); const float M = 130;
        float ext = (float)System.Math.Max(bb.maxX - bb.minX, bb.maxY - bb.minY);
        cell = DebugShots.Bake ? 1f : ext > 1500 ? 2.5f : 1.5f; // (bake: the track guide's map pictures, shot builds only: sharper shadows)
        x0 = (float)bb.minX - M; z0 = (float)bb.minY - M;
        nx = Mathf.CeilToInt(((float)(bb.maxX - bb.minX) + 2 * M) / cell) + 1; nz = Mathf.CeilToInt(((float)(bb.maxY - bb.minY) + 2 * M) / cell) + 1;
        roof = new float[nx * nz]; for (int i = 0; i < roof.Length; i++) roof[i] = -1e6f;
        roofNT = (float[])roof.Clone(); roofR = roof; treeOcc = false;
        maxH = -1e6f;
        toSun = towardsSun.normalized;
        float hl = Mathf.Sqrt(toSun.x * toSun.x + toSun.z * toSun.z);
        sunDir = new Vector2(toSun.x, toSun.z) / Mathf.Max(hl, 1e-4f); sunSlope = toSun.y / Mathf.Max(hl, 1e-4f);
        // light bounced off the ground: the sun on it (by its height) plus the sky, times a warm ground colour
        Bounce = GroundAlbedo * (SunCol * Mathf.Max(0.1f, toSun.y) + Sky); Bounce.a = 1;
        cardK = Mathf.Clamp01(SunCol.b / Mathf.Max(0.01f, SunCol.r) / 0.71f); // (CardLight: 1 under the white afternoon sun)
        track = t;
        Active = true;
        return true;
    }

    static void Put(float x, float z, float y)
    {
        int i = (int)((x - x0) / cell), j = (int)((z - z0) / cell);
        if (i < 0 || j < 0 || i >= nx || j >= nz) return;
        int k = j * nx + i; if (y > roof[k]) { roof[k] = y; if (y > maxH) maxH = y; }
        if (!treeOcc && roofNT != null && y > roofNT[k]) roofNT[k] = y;
    }
    static float Roof(float x, float z)
    {
        int i = (int)((x - x0) / cell), j = (int)((z - z0) / cell);
        if (i < 0 || j < 0 || i >= nx || j >= nz) return -1e6f;
        return roofR[j * nx + i];
    }

    // draw everything under root into the roof map
    public static void AddOccluders(GameObject root)
    {
        if (!Active) return;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = mf.sharedMesh; if (mesh == null) continue;
            if (!mf.transform.localToWorldMatrix.isIdentity)
            {
                // placed objects (trees, cones): a round footprint at most of their height
                var r = mf.GetComponent<Renderer>(); if (r == null) continue;
                var b = r.bounds; if (b.size.y < 1.5f || b.size.x > 30f) continue;
                treeOcc = true; // (placed objects: trees mostly)
                float rx = b.extents.x, rz = b.extents.z;
                for (float z = b.min.z; z <= b.max.z; z += cell * 0.5f) for (float x = b.min.x; x <= b.max.x; x += cell * 0.5f)
                {
                    float ux = (x - b.center.x) / Mathf.Max(rx, 0.01f), uz = (z - b.center.z) / Mathf.Max(rz, 0.01f);
                    if (ux * ux + uz * uz <= 1) Put(x, z, b.min.y + b.size.y * 0.85f);
                }
                treeOcc = false;
                continue;
            }
            if (mf.name == "Trees") { treeOcc = true; TreeCards(mesh.vertices, mesh.uv); treeOcc = false; continue; }
            if (mf.name == "EnvRealLandLod") continue; // (RealWorld's far twin of a land tile: the same ground, coarser)
            var v = mesh.vertices; var t = mesh.triangles;
            // (the far tree-line strips: foliage too; RealWorld's buildings once LandShadowPrint drew their shadows on the land)
            treeOcc = mf.name == "EnvFarTrees" || (mf.name == "EnvRealBuildings" && LandShadowPrint.Printed);
            if (mf.name == "EnvModelTrees")
            {
                treeOcc = true;
                // (the knee-high undergrowth cards in the model trees' chunks are no roofs: left out of the map)
                var uv = mesh.uv;
                for (int k = 0; k + 2 < t.Length; k += 3)
                    if (uv.Length != v.Length || !ModelLib.IsUnderUv(uv[t[k]])) Occluder(v[t[k]], v[t[k + 1]], v[t[k + 2]]);
                continue;
            }
            for (int k = 0; k + 2 < t.Length; k += 3) Occluder(v[t[k]], v[t[k + 1]], v[t[k + 2]]);
            treeOcc = false;
        }
        treeOcc = true; // (the model trees below)
        // GPU-instanced model trees and shrubs (ModelInstancing.cs): the same triangles the merged meshes had, world space
        var mi = ModelInstancing.ForRoot(root); if (mi != null) mi.AddOccluders();
        // model trees (ModelLib.cs): the far ones are two upright impostor cards, thin lines in this map; give every one
        // the round crown the card trees get
        for (int k = 0; k < ModelLib.TreeFeet.Count; k++)
        {
            var f = ModelLib.TreeFeet[k]; float rad = ModelLib.TreeWidth[k] * 0.33f, h = f.y + f.w * 0.8f;
            for (float z = f.z - rad; z <= f.z + rad; z += cell * 0.5f) for (float x = f.x - rad; x <= f.x + rad; x += cell * 0.5f)
                if ((x - f.x) * (x - f.x) + (z - f.z) * (z - f.z) <= rad * rad) Put(x, z, h);
        }
        treeOcc = false;
    }
    // one world triangle into the roof map: its edges, and its inside (roofs, ground)
    public static void Occluder(Vector3 a, Vector3 b, Vector3 c)
    {
        if (!Active) return;
        Edge(a, b); Edge(b, c); Edge(c, a);
        float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), minZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
        if (maxX - minX < cell && maxZ - minZ < cell) return;
        float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
        if (Mathf.Abs(den) < 1e-6f) return;
        int i0 = Mathf.Max(0, (int)((minX - x0) / cell)), i1 = Mathf.Min(nx - 1, (int)((maxX - x0) / cell)), j0 = Mathf.Max(0, (int)((minZ - z0) / cell)), j1 = Mathf.Min(nz - 1, (int)((maxZ - z0) / cell));
        for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
        {
            float px = x0 + (i + 0.5f) * cell, pz = z0 + (j + 0.5f) * cell;
            float wa = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / den, wb = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / den, wc = 1 - wa - wb;
            if (wa < 0 || wb < 0 || wc < 0) continue;
            float y = wa * a.y + wb * b.y + wc * c.y; int q = j * nx + i;
            if (y > roof[q]) { roof[q] = y; if (y > maxH) maxH = y; }
            if (!treeOcc && roofNT != null && y > roofNT[q]) roofNT[q] = y;
        }
    }

    // tree cards (Environment.Card4: CardVerts outline points per card, Environment.CardFrame gives the full card): the
    // upright cards would only mark thin lines in the map, so each card stands for a round crown instead, a third of its
    // width across, at four fifths of its height
    static void TreeCards(Vector3[] v, Vector2[] uv)
    {
        int K = Environment.CardVerts; if (uv == null || uv.Length != v.Length || v.Length % K != 0) return;
        var c = new Vector3[4]; var fa = new float[K]; var ft = new float[K];
        for (int k = 0; k + K <= v.Length; k += K)
        {
            if (!Environment.CardFrame(v, uv, k, c, fa, ft, out _)) continue;
            Vector3 b0 = c[0], b1 = c[1]; float top = c[2].y, foot = Mathf.Min(b0.y, b1.y);
            if (top - foot < 0.5f) continue; // (a card lying flat: the map mode's crown from above, RealWorld.BakeCrown; no roof, it would shade itself)
            float cx = (b0.x + b1.x) * 0.5f, cz = (b0.z + b1.z) * 0.5f, rad = Vector3.Distance(b0, b1) * 0.33f, h = foot + (top - foot) * 0.8f;
            for (float z = cz - rad; z <= cz + rad; z += cell * 0.5f) for (float x = cx - rad; x <= cx + rad; x += cell * 0.5f)
                if ((x - cx) * (x - cx) + (z - cz) * (z - cz) <= rad * rad) Put(x, z, h);
        }
    }
    // The light of the tree cards: as on the full quads they were. Each card's four corners (Environment.CardFrame) are
    // baked with the corners' own normals (solved from the outline's bilinear ones, Environment.Card4), in the corner
    // order BakeVertex's card shading expects (foot, foot, top, top); every outline point then takes the bilinear
    // blend of its card's corners. Same light per card as the quads had, 4 bakes a card as before.
    static Color[] BakeCards(Vector3[] v, Vector3[] n, Vector2[] uv, bool foliage, ref int hint, ref int hint2)
    {
        int K = Environment.CardVerts, cards = v.Length / K; var col = new Color[v.Length];
        var cv = new Vector3[cards * 4]; var cn = new Vector3[cards * 4]; var w = new Vector2[v.Length]; var ok = new bool[cards]; var fl = new bool[cards];
        var c = new Vector3[4]; var fa = new float[K]; var ft = new float[K];
        var gain = new float[cards]; bool even = CardEven > 0f && !night && RealWorld.Active && RealWorld.HasVegetation;
        for (int g = 0; g < cards; g++)
        {
            int k = g * K; gain[g] = 1f;
            if (!Environment.CardFrame(v, uv, k, c, fa, ft, out var kind)) continue;
            ok[g] = true;
            if (even) { float lg = EnvTex.CardLeaf[(int)kind].g; if (lg > 0.01f) gain[g] = Mathf.Lerp(1f, Mathf.Clamp(0.2f / lg, 1f, 1.6f), CardEven); }
            // a card lying flat (the shot builds' map mode, RealWorld.BakeCrown): a treetop in the open sun, baked 40 m up
            // (out of every roof and crown in the map, which shaded it near black) and as the card's top (BakeVertex)
            bool flat = c[2].y - Mathf.Min(c[0].y, c[1].y) < 0.5f;
            for (int q = 0; q < 4; q++) cv[g * 4 + q] = flat ? c[q] + Vector3.up * 40f : c[q];
            fl[g] = flat;
            for (int i = 0; i < K; i++) w[k + i] = new Vector2(fa[i], ft[i]);
            // corner normals: n_i = n0 (1-a)(1-t) + n1 a (1-t) + n2 a t + n3 (1-a) t, least squares over the outline
            var m = new double[4, 5]; var rhs = new Vector3[4];
            for (int i = 0; i < K; i++)
            {
                double a = fa[i], t = ft[i]; double b0 = (1 - a) * (1 - t), b1 = a * (1 - t), b2 = a * t, b3 = (1 - a) * t;
                double[] bb = { b0, b1, b2, b3 };
                for (int r = 0; r < 4; r++) { for (int q = 0; q < 4; q++) m[r, q] += bb[r] * bb[q]; rhs[r] += n[k + i] * (float)bb[r]; }
            }
            if (!Solve4(m, rhs)) { for (int q = 0; q < 4; q++) cn[g * 4 + q] = Vector3.up; continue; }
            for (int q = 0; q < 4; q++) cn[g * 4 + q] = rhs[q].normalized;
        }
        var cc = new Color[cv.Length];
        if (cv.Length >= 2 * BakeChunk)
            FormulaSim.Par.For(0, (cv.Length + BakeChunk - 1) / BakeChunk, ch =>
            {
                int h1 = -1, h2 = -1, e = System.Math.Min(cv.Length, (ch + 1) * BakeChunk);
                for (int i = ch * BakeChunk; i < e; i++) cc[i] = BakeVertex(i, cv, cn, true, false, foliage, true, ref h1, ref h2);
            });
        else
            for (int i = 0; i < cv.Length; i++) cc[i] = BakeVertex(i, cv, cn, true, false, foliage, true, ref hint, ref hint2);
        for (int g = 0; g < cards; g++)
            for (int i = g * K; i < g * K + K; i++)
            {
                if (!ok[g]) { col[i] = BakeVertex(i, v, n, true, false, foliage, false, ref hint, ref hint2); continue; }
                float a = Mathf.Clamp01(w[i].x), t = Mathf.Clamp01(w[i].y); int b = g * 4;
                if (fl[g]) { col[i] = (cc[b + 2] + cc[b + 3]) * 0.5f; continue; } // (a flat crown: its top's light all over)
                var lc = (cc[b] * (1f - a) + cc[b + 1] * a) * (1f - t) + (cc[b + 3] * (1f - a) + cc[b + 2] * a) * t;
                float gk = gain[g]; lc.r *= gk; lc.g *= gk; lc.b *= gk; // (not the alpha)
                col[i] = lc;
            }
        return col;
    }
    // 4 x 4 linear system (m: augmented column unused), the right side a vector per row; partial pivoting
    static bool Solve4(double[,] m, Vector3[] r)
    {
        for (int col = 0; col < 4; col++)
        {
            int piv = col; for (int i = col + 1; i < 4; i++) if (System.Math.Abs(m[i, col]) > System.Math.Abs(m[piv, col])) piv = i;
            if (System.Math.Abs(m[piv, col]) < 1e-12) return false;
            if (piv != col) { for (int q = 0; q < 4; q++) { double tmp = m[col, q]; m[col, q] = m[piv, q]; m[piv, q] = tmp; } var tv = r[col]; r[col] = r[piv]; r[piv] = tv; }
            for (int i = 0; i < 4; i++)
            {
                if (i == col) continue;
                double f = m[i, col] / m[col, col]; if (f == 0) continue;
                for (int q = col; q < 4; q++) m[i, q] -= f * m[col, q];
                r[i] -= r[col] * (float)f;
            }
        }
        for (int i = 0; i < 4; i++) r[i] /= (float)m[i, i];
        return true;
    }
    static void Edge(Vector3 a, Vector3 b)
    {
        float len = Mathf.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z));
        int n = Mathf.Max(1, Mathf.CeilToInt(len / (cell * 0.5f)));
        for (int s = 0; s <= n; s++) { float u = (float)s / n; Put(a.x + (b.x - a.x) * u, a.z + (b.z - a.z) * u, a.y + (b.y - a.y) * u); }
    }

    // 1 = in the sun, 0 = in shadow, for a point at height y. At night the cars are floodlit almost everywhere,
    // so the moon's shadows only dim them a little (GameManager uses this for the cars' light).
    public static float Sun(float x, float z, float y) => night ? 0.6f + 0.4f * SunSoft(x, z, y) : SunSoft(x, z, y);

    // soft edges from one march: how close the ray passes under the top of an obstacle, against a penumbra that
    // widens with distance (0.35 m + 3.5 % of the distance, wider than the real sun so the coarse map does not show)
    static float SunSoft(float x, float z, float y)
    {
        if (!Active) return 1;
        float reach = Mathf.Min(90f, (maxH - y + 1f) / Mathf.Max(sunSlope, 0.05f)), lit = 1f;
        // steps grow with distance (the penumbra does too), so a low evening sun costs little more than noon
        for (float d = cell * 1.2f; d < reach; d += cell * (1f + d * 0.025f))
        {
            float over = Roof(x + sunDir.x * d, z + sunDir.y * d) - (y + sunSlope * d + 0.3f); // > 0: blocked
            if (over < -2f) continue;
            float f = Mathf.Clamp01(0.5f - over / (2f * (0.35f + 0.035f * d)));
            if (f < lit) { lit = f; if (lit <= 0f) return 0; }
        }
        return lit * lit * (3f - 2f * lit);
    }
    static readonly float[] ringC = { 1, 0.7071f, 0, -0.7071f, -1, -0.7071f, 0, 0.7071f }, ringS = { 0, 0.7071f, 1, 0.7071f, 0, -0.7071f, -1, -0.7071f };
    // sky visibility 0..1 for the ambient. contact: the near ring's occlusion, strongest at the foot of a wall
    // (only counts while the point is close to the lowest ground round it, so wall faces higher up stay open)
    static float Open(float x, float z, float y, Vector3 n, out float contact)
    {
        float near = 0, far = 0, low = y, mid = 0;
        for (int k = 0; k < 8; k++)
        {
            float c = ringC[k], s = ringS[k];
            float h1 = Roof(x + c * 1.2f, z + s * 1.2f);
            if (h1 > -1e5f) { near += Mathf.Clamp01((h1 - (y + 0.2f)) / 1.0f); if (h1 < low) low = h1; }
            float hm = Roof(x + c * 2.3f, z + s * 2.3f);
            if (hm > -1e5f) mid += Mathf.Clamp01((hm - (y + 0.2f)) / 1.2f);
            float h2 = Roof(x + c * 3.5f, z + s * 3.5f);
            far += Mathf.Clamp01((h2 - (y + 0.3f)) / 4f);
        }
        // a roof over the point (grandstand, bridge, tunnel): high cells all round (not just on one side, which is a
        // wall), and a roof one cell out along the normal, so a wall's own top does not count for the wall's face
        float all = Mathf.Clamp01((near / 8f - 0.6f) * 3f);
        float hc = Roof(x + n.x * cell, z + n.z * cell) - y;
        float cover = hc > 2f && hc < 30f ? Mathf.Clamp01((hc - 2f) / 2f) * all : 0f;
        // under a roof every sample is high: that says nothing about a wall close by
        contact = Mathf.Max(near / 8f, 0.7f * mid / 8f) * Mathf.Clamp01(1f - (y - low - 0.2f) / 1.2f) * (1f - all);
        // (kept gentle: sunny-day shade is open to a bright sky, so corners and wall feet darken, never go black)
        return Mathf.Max(0.22f, (1f - 0.6f * contact) * (1f - 0.4f * far / 8f) * (1f - 0.7f * cover));
    }

    // light every mesh under root and hand it to the baked shader
    public static void Apply(GameObject root)
    {
        var e = ApplySteps(root);
        while (e.MoveNext()) { }
    }
    // the same bake in pieces (Dec 19, loading lag): a pause every ~30 ms between meshes, the same meshes in the same order
    public static System.Collections.IEnumerator ApplySteps(GameObject root)
    {
        if (!Active) yield break;
        var sw = System.Diagnostics.Stopwatch.StartNew(); var slice = System.Diagnostics.Stopwatch.StartNew(); int verts = 0;
        if (night) PlaceLamps(); else lamps = null;
        Crowns();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = mf.sharedMesh; var r = mf.GetComponent<MeshRenderer>();
            if (mesh == null || r == null || r.sharedMaterial == null || !mf.transform.localToWorldMatrix.isIdentity) continue;
            var sh = r.sharedMaterial.shader; if (sh == null) continue;
            string sn = sh.name;
            bool own = sn == "F2/Baked" || sn == "F2/Ground" || sn == "F2/Foliage"; // baked-light shaders already
            if (sn != "Legacy Shaders/Diffuse" && sn != "Standard" && !own) continue; // not the see-through or glowing ones
            if (r.sharedMaterial.IsKeywordEnabled("_EMISSION")) continue;                               // lamps keep their glow
            if (mf.name == "TunnelLamps")
            {
                // the tunnel's ceiling fixtures are light sources, not lit surfaces (double-sided quads: their normals
                // cancel, so the bake made them black slots): a flat warm glow, the same in the day and at night
                var gc = new Color[mesh.vertexCount]; for (int i = 0; i < gc.Length; i++) gc[i] = TunnelGlow;
                mesh.colors = gc; verts += gc.Length;
                if (!own) { r.sharedMaterial.shader = shader; r.sharedMaterial.mainTexture = Texture2D.whiteTexture; r.sharedMaterial.color = Color.white; }
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                continue;
            }
            // town facades (EnvTex.Facade, alpha = glass): a share of the windows lit at dusk / night (Baked.shader)
            if (mf.name == "Town" || mf.name == "EnvBlocks") r.sharedMaterial.SetFloat(WinGlowId, 1f);
            if (mesh.normals == null || mesh.normals.Length != mesh.vertexCount) mesh.RecalculateNormals(); // never fall back to 'all up': flat
            var v = mesh.vertices; var n = mesh.normals; var col = new Color[v.Length];
            bool hasN = n != null && n.Length == v.Length; int hint = -1, hint2 = -1;
            bool groundShade = (mf.name == "Verge" || mf.name == "Gravel" || mf.name == "Astroturf") && track != null && !night; // alpha: sign + sun share for the shadow mask (Ground.cginc)
            bool foliage = sn == "F2/Foliage"; var cuv = mf.name == "Trees" ? mesh.uv : null;
            bool cards = cuv != null && cuv.Length == v.Length && hasN && v.Length % Environment.CardVerts == 0;
            // the procedural land (WorldBuilder's "Terrain"): valley shade and the woods' mask in the alpha (BakeVertex)
            bool land = mf.name == "Terrain" && sn == "F2/Ground" && !RealWorld.Active;
            // standing things (barriers, walls, boards, posts, tyre walls, stands, buildings), not the ground itself:
            // their faces get a tight contact shade where they meet the ground (Foot)
            string mn = mf.name;
            bool obj = !foliage && !cards && sn != "F2/Ground" && mn != "Terrain" && mn != "Ground" && mn != "EnvGroundFrame" && mn != "Harbour"
                       && mn != "EnvRealLand" && mn != "EnvRealLandLod" && mn != "EnvRealWater" && mn != "EnvRealRoads" && mn != "Road";
            // load time: the bake of one vertex only reads (the roof map, the height field, the track, the lamps) and
            // writes its own colour, so big meshes are baked in parallel chunks (pure math, no Unity API off the main
            // thread; mesh.colors is set below on the main thread). Each chunk starts its Nearest() search afresh.
            // (the far land twin: no tree shadows; nor the land tiles in the shot builds' map mode, DebugShots.Bake: there
            // the trees' shadows are painted into the colour map, RealWorldAerial.BakeShadows; nor the near land once
            // LandShadowPrint drew them into its colour map)
            roofR = (mn == "EnvRealLandLod" || mn == "EnvRealLand" && (DebugShots.Bake || LandShadowPrint.Printed)) && roofNT != null ? roofNT : roof;
            if (cards) col = BakeCards(v, n, cuv, foliage, ref hint, ref hint2);
            else if (v.Length >= 2 * BakeChunk)
                FormulaSim.Par.For(0, (v.Length + BakeChunk - 1) / BakeChunk, ch =>
                {
                    int h1 = -1, h2 = -1, e = System.Math.Min(v.Length, (ch + 1) * BakeChunk);
                    for (int i = ch * BakeChunk; i < e; i++) col[i] = BakeVertex(i, v, n, hasN, groundShade, foliage, cards, ref h1, ref h2, obj, land);
                });
            else
                for (int i = 0; i < v.Length; i++) col[i] = BakeVertex(i, v, n, hasN, groundShade, foliage, cards, ref hint, ref hint2, obj, land);
            mesh.colors = col; verts += v.Length; roofR = roof;
            // explicit (0, 0) track coordinates on the land, so Ground.cginc's woods test (lat < 0.5) never reads an
            // unbound attribute (an unbound TEXCOORD3 read back as garbage on the verges, gap list item 2)
            if (land && mesh.uv3.Length == 0) mesh.SetUVs(2, new Vector2[v.Length]);
            if (!own) r.sharedMaterial.shader = shader;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            if (slice.Elapsed.TotalMilliseconds > 30.0) { sw.Stop(); { WorldBuilder.LoadMark("LB"); yield return null; } sw.Start(); slice.Restart(); }
        }
        // GPU-instanced model trees and shrubs (ModelInstancing.cs): every instance vertex lit exactly like the merged meshes
        roofNT = null; roofR = roof; // (the cars' light at run time reads the full map)
        var mi = ModelInstancing.ForRoot(root); if (mi != null) verts += mi.Bake();
        if (night && lamps != null) BuildPosts(root.transform);
        Debug.Log("LightBake: " + verts + " vertices in " + sw.ElapsedMilliseconds + " ms (" + System.Environment.ProcessorCount + " cores)");
    }

    const int BakeChunk = 2048;
    static readonly float[] ValleyC = { 1f, 0.5f, -0.5f, -1f, -0.5f, 0.5f }, ValleyS = { 0f, 0.866f, 0.866f, 0f, -0.866f, -0.866f };
    static readonly int WinGlowId = Shader.PropertyToID("_WinGlow");
    static readonly Color TunnelGlow = new Color(1.25f, 1.0f, 0.62f, 1f); // stored halved: 2.5x, a warm sodium-white
    // foliage vertices that are not in a mesh (ModelInstancing: world positions and normals of every instance vertex):
    // the same light as a vertex of a mesh on F2/Foliage gets in Apply (rgb halved, alpha 1), in the same parallel chunks
    public static void BakeFoliage(Vector3[] v, Vector3[] n, Color[] col)
    {
        if (!Active || v == null || col == null) return;
        bool hasN = n != null && n.Length == v.Length; int hint = -1, hint2 = -1;
        Crowns();
        if (v.Length >= 2 * BakeChunk)
            FormulaSim.Par.For(0, (v.Length + BakeChunk - 1) / BakeChunk, ch =>
            {
                int h1 = -1, h2 = -1, e = System.Math.Min(v.Length, (ch + 1) * BakeChunk);
                for (int i = ch * BakeChunk; i < e; i++) col[i] = BakeVertex(i, v, n, hasN, false, true, false, ref h1, ref h2, false);
            });
        else
            for (int i = 0; i < v.Length; i++) col[i] = BakeVertex(i, v, n, hasN, false, true, false, ref hint, ref hint2);
    }
    // ---- model tree crowns (Adi: trees look real in the studio, flat on the track). A leaf card's own normal says
    // little about where it sits in the crown, so the vertex bake lit a crown almost evenly. Each model tree's crown is
    // taken as an ellipsoid (ModelLib.TreeFeet / TreeWidth): a leaf's sun is how much light gets through the leaves in
    // front of it towards the sun (exp of the path through the crown) times how its spot on the crown faces the sun, and
    // its sky light is less deep inside. The sun side of a tree is bright, the far side and the inside are dark, as in
    // a studio render, and it is all worked out at load (no cost per frame). CrownK: 0 = the old leaf-by-leaf light.
    public static float CrownK = 0.8f;
    // The light of tree, bush and hedge cards (sun x, sky x, wrap, leaf warmth). A card is one flat picture of a whole
    // crown: lit as a wall it has a hard lit half and a black half, and its leaves (which pass and scatter light) come
    // out much darker than a real crown. Wrap carries the sun round the crown (a normal square to the sun still gets
    // wrap / (1 + wrap) of it); warmth is the yellow-green of sunlight that has passed through leaves (blue is taken
    // out of the cards' sun, 0 = none). DebugShots cardl=sun,sky,wrap,warmth (1,1,0,0: as before).
    // 1.1 / 1 / 0.15 / 0.3 with CardEven 0.3 (Adi, Dec 15): the first try (1.35 / 1 / 0.5 / 1, CardEven 1: a sunlit
    // oak's crown ~x 2.2) made the trees pale olive ("more darker to make it look realistic"); these keep them a deep
    // green, ~x 1.2 of the old near-black crowns, enough for a crown's sun side and shape to show.
    // The extra sun and the warmth are for a white sun: under the orange evening sun they turn a tree mustard
    // yellow, so both go by how much blue the sun has left (cardK: afternoon 1, morning 0.9, evening 0.3).
    // Adi, Dec 15, after both tries: "let it be darker like old": off (1, 1, 0, 0), the cards are lit as before.
    public static Vector4 CardLight = new Vector4(1f, 1f, 0f, 0f);
    static float cardK = 1f;
    // CardEven: every kind of tree picture has its own brightness (mean leaf green, linear: oak, broadleaf, poplar and
    // spruce 0.11 - 0.13, the forest-edge bands 0.10, pine 0.19, palm 0.26), and on the mapped circuits their tint is
    // taken against one fixed reference (Environment.FixedTintRef: 0.2), so the dark kinds stay dark: oaks at 0.6 of
    // the leaf colour the circuit asks for, next to pines at 1. Their light makes up the difference (never below 1,
    // at most 1.6 at CardEven 1), so each kind stands nearer the circuit's leaf colour. 0 = off, 0.3 = a third of
    // the way (oaks x 1.18; with the trees kept dark, Adi Dec 15). DebugShots cardeven=.
    public static float CardEven = 0f; // (off: Adi, Dec 15, "darker like old")
    // CrownOwn: a crown's own leaves shade a leaf only by `through` (below). The roof map holds the tree itself as a solid
    // roof, so every leaf under the crown's top came out in full shadow with a quarter of the sky: a lit cap on a
    // near-black ball (real crowns: a bright sun side, a shade side at about half of it). The sun's ray is followed
    // from where it leaves the tree, the sky is taken from the crown's top: both then see only what else stands round
    // it (other trees, stands). Load time only; DebugShots crownown=0: as before.
    public static bool CrownOwn = true;
    static Dictionary<long, List<int>> crowns; static int crownsFor = -1;
    const float CrownCell = 8f;
    static long CellKey(int i, int j) => ((long)i << 32) ^ (uint)j;
    static void Crowns()
    {
        int n = ModelLib.TreeFeet.Count;
        if (n == 0) { crowns = null; crownsFor = 0; return; }
        if (crowns != null && crownsFor == n) return;
        crowns = new Dictionary<long, List<int>>(); crownsFor = n;
        for (int k = 0; k < n; k++)
        {
            var f = ModelLib.TreeFeet[k];
            long key = CellKey(Mathf.FloorToInt(f.x / CrownCell), Mathf.FloorToInt(f.z / CrownCell));
            if (!crowns.TryGetValue(key, out var l)) crowns[key] = l = new List<int>(4);
            l.Add(k);
        }
    }
    // the crown round p (the nearest tree whose crown it is in): its sun (0..1) and how open to the sky the spot is
    static bool CrownLight(Vector3 p, out float sunK, out float open, out Vector3 leave, out float topY)
    {
        sunK = 0f; open = 1f; leave = p; topY = p.y;
        int ci = Mathf.FloorToInt(p.x / CrownCell), cj = Mathf.FloorToInt(p.z / CrownCell);
        int best = -1; float bd = 1e9f;
        for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
        {
            if (!crowns.TryGetValue(CellKey(ci + di, cj + dj), out var l)) continue;
            for (int q = 0; q < l.Count; q++)
            {
                var f = ModelLib.TreeFeet[l[q]]; float w = ModelLib.TreeWidth[l[q]];
                float dx = p.x - f.x, dz = p.z - f.z, d = dx * dx + dz * dz;
                if (d < bd && d < w * w * 0.36f && p.y > f.y - 0.5f && p.y < f.y + f.w * 1.15f) { bd = d; best = l[q]; }
            }
        }
        if (best < 0) return false;
        var t = ModelLib.TreeFeet[best]; float rh = Mathf.Max(ModelLib.TreeWidth[best] * 0.5f, 0.3f), rv = Mathf.Max(t.w * 0.36f, 0.3f);
        // the crown: the upper ~70 % of the tree, an ellipsoid; q = where p is in it (1 = on its surface)
        var q3 = new Vector3((p.x - t.x) / rh, (p.y - (t.y + t.w * 0.62f)) / rv, (p.z - t.z) / rh);
        float qm = q3.magnitude;
        var cn = qm > 1e-3f ? new Vector3(q3.x / rh, q3.y / rv, q3.z / rh).normalized : Vector3.up;
        var ls = new Vector3(toSun.x / rh, toSun.y / rv, toSun.z / rh); float lm = ls.magnitude; if (lm < 1e-5f) return false; ls /= lm;
        // the path from p through the leaves out of the crown towards the sun (in crown radii, 0 .. 2)
        float b = Vector3.Dot(q3, ls), cq = Mathf.Min(qm * qm, 1f) - 1f;
        float path = -b + Mathf.Sqrt(Mathf.Max(b * b - cq, 0f));
        float through = Mathf.Exp(-2.4f * path), facing = Mathf.Clamp01(Vector3.Dot(cn, toSun) * 0.5f + 0.5f);
        sunK = through * (0.3f + 0.7f * facing);
        open = 0.5f + 0.5f * Mathf.Clamp01(qm) * (0.75f + 0.25f * Mathf.Clamp01(cn.y + 0.5f));
        // where the ray to the sun leaves the tree: over its top, or out of its crown's width and a roof-map cell and a half
        topY = t.y + t.w * 1.15f + 0.3f;
        float s = toSun.y > 1e-3f ? (topY - p.y) / toSun.y : 1e9f;
        float ha = toSun.x * toSun.x + toSun.z * toSun.z;
        if (ha > 1e-6f)
        {
            float R = ModelLib.TreeWidth[best] * 0.6f + cell * 1.5f, dx = p.x - t.x, dz = p.z - t.z;
            float hb = dx * toSun.x + dz * toSun.z, hc = dx * dx + dz * dz - R * R;
            s = Mathf.Min(s, (-hb + Mathf.Sqrt(Mathf.Max(hb * hb - ha * hc, 0f))) / ha);
        }
        leave = p + toSun * Mathf.Max(s, 0f);
        return true;
    }

    // the light of vertex i (rgb halved: the shader doubles it; alpha: the ground's shadow-mask data)
    static Color BakeVertex(int i, Vector3[] v, Vector3[] n, bool hasN, bool groundShade, bool foliage, bool cards, ref int hint, ref int hint2, bool obj = false, bool land = false)
    {
        Vector3 p = v[i], nn = hasN ? n[i] : Vector3.up;
        // merged meshes share vertices between a wall and its top / the ground, so their smooth normals lean
        // upwards: push the sideways part out so walls keep a clear sun side and shade side
        if (nn.y < 0.92f && nn.y > -0.5f) { nn.x *= 1.5f; nn.z *= 1.5f; nn.Normalize(); }
        float ndl = Mathf.Max(0, Vector3.Dot(nn, toSun));
        // a model tree's leaves: lit as the crown they make (CrownLight), not leaf by leaf
        float open = 1f; bool own = false; Vector3 leave = p; float topY = p.y;
        if (foliage && !cards && CrownK > 0f && crowns != null && CrownLight(p, out float cs, out open, out leave, out topY)) { ndl = Mathf.Lerp(ndl, cs, CrownK); open = Mathf.Lerp(1f, open, CrownK); own = CrownOwn; }
        if (cards && !night && CardLight.z > 0f) ndl = Mathf.Clamp01((Vector3.Dot(nn, toSun) + CardLight.z) / (1f + CardLight.z));
        float sun = ndl <= 0.01f ? 0f : own ? SunSoft(leave.x, leave.z, leave.y) : SunSoft(p.x + nn.x * 0.2f, p.z + nn.z * 0.2f, p.y + 0.05f);
        float contact;
        float ao = (own ? Open(p.x, p.z, topY, Vector3.up, out contact) : Open(p.x + nn.x * 0.3f, p.z + nn.z * 0.3f, p.y, nn, out contact)) * open;
        // hemisphere: sky from above, warm bounce from the ground below, half of each on a wall. The sky is brighter on
        // the sun's side (the glow round the sun, the bright haze under it): a wall turned that way gets more of it, a
        // wall turned away less (Sky.SkyDir, as the cars' ambient), so shade sides are not all one tone
        float sd = night ? 1f : 1f + global::Sky.SkyDir * (nn.x * sunDir.x + nn.z * sunDir.y); // (global::: this class has its own Sky colour)
        Color amb = Color.Lerp(Bounce, Sky * sd, 0.5f + 0.5f * nn.y) * AmbGain;
        Color sunPart = SunCol * (ndl * sun);
        if (!night) { amb *= AmbCool; sunPart *= SunWarm; }
        if (cards && !night)
        {
            sunPart *= 1f + (CardLight.x - 1f) * cardK; amb *= CardLight.y;
            sunPart.r *= 1f + 0.06f * CardLight.w * cardK; sunPart.b *= 1f - 0.30f * CardLight.w * cardK;
        }
        Color c = sunPart + amb * ao;
        // dark where it meets the ground: contact darkening on the sun side as well (fill from a bright sky never reaches a crease)
        c *= 1f - 0.3f * contact;
        if (foliage || cards)
        {
            // crowns and bushes: the interior and the trunk end are shaded, the top catches the light
            float hAbove = cards ? (i & 3) < 2 ? 0f : 1f : Mathf.Clamp01((p.y - WorldBuilder.H(p.x, p.z)) / 3f);
            c *= 0.5f + 0.5f * Mathf.SmoothStep(0f, 1f, cards ? hAbove * 0.8f + 0.2f * ao : hAbove);
            // model trees: the trunk's foot darker still over its last ~0.5 m (roots in long grass, no sky light)
            if (!cards) c *= 0.8f + 0.2f * Mathf.SmoothStep(0f, 1f, hAbove * 6f);
        }
        else if (obj && nn.y < 0.75f)
        {
            // contact shadow on a standing face where it meets the ground: the last ~0.7 m darkens (sky light and bounce
            // cannot reach the crease); undersides near the ground (boards, tyre walls, stand bases) as well
            float hg = p.y - WorldBuilder.H(p.x, p.z);
            if (hg > -0.6f && hg < 0.7f) c *= 1f - 0.32f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(hg / 0.7f)));
        }
        if (night && lamps != null) c += Flood(p, nn) * (1f - 0.35f * contact);
        // inside a tunnel: no sky, warm lamp light instead (darker into the corners)
        if (sun < 0.5f && Roof(p.x, p.z) - p.y > 1f && Roof(p.x, p.z) - p.y < 9f && Waterfront.InTunnel(p.x, p.z)) c = (amb * 0.15f + LampCol) * TunnelAo(p, ref hint);
        float alpha = 1f;
        if (land)
        {
            // valleys darker, crests a touch lighter: the land's height against the mean of a 45 m ring round it (less sky
            // and bounce reach a hollow; the vertex bake alone lit every slope facing up the same). Inside the woods the
            // crowns shade each other and the gaps between them: the canopy is darker than open grass under the same
            // sky. The woods' share goes to the alpha (1 = open land .. 0.5 = deep wood) for Ground.cginc's crowns
            // (the terrain has no track coordinates, so its alpha carries nothing else). Load time only, pure maths.
            float self = WorldBuilder.H(p.x, p.z) + Environment.Lift(p.x, p.z), ring = 0f;
            for (int k = 0; k < 6; k++)
            {
                float rx = p.x + ValleyC[k] * 45f, rz = p.z + ValleyS[k] * 45f;
                ring += WorldBuilder.H(rx, rz) + Environment.Lift(rx, rz);
            }
            // (none near the road: the land there meets the verges, which keep their own light, without a seam)
            float dh = (ring / 6f - self) * Mathf.SmoothStep(0f, 1f, (Environment.Clear(p.x, p.z) - Environment.Cur.flatTo) / 60f);
            float cn = Environment.Canopy(p.x, p.z);
            c *= (1f - 0.34f * Mathf.Clamp01(dh / 10f)) * (1f + 0.07f * Mathf.Clamp01(-dh / 10f)) * (1f - 0.16f * cn);
            alpha = 1f - 0.5f * cn;
        }
        if (groundShade)
        {
            // sign of the side (+ = left) and the sun's share of this light, for Ground.cginc's shadow-mask lookup
            var q = track.Nearest(p.x, p.z, hint2); hint2 = q.idx;
            float sf = Mathf.Clamp01((sunPart.r * 0.3f + sunPart.g * 0.59f + sunPart.b * 0.11f) / Mathf.Max(0.001f, c.r * 0.3f + c.g * 0.59f + c.b * 0.11f));
            alpha = q.lateral >= 0 ? 0.55f + 0.45f * sf : 0.45f * sf;
        }
        return new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, alpha); // the shader doubles it
    }

    // the roof map cannot see a tunnel's walls (its roof covers them), so the tunnel's contact shadow comes from the
    // track: darker towards the walls (past the track edge) and close to the floor
    static float TunnelAo(Vector3 p, ref int hint)
    {
        if (track == null) return 1f;
        var q = track.Nearest(p.x, p.z, hint); hint = q.idx;
        float edge = Mathf.Clamp01(((float)System.Math.Abs(q.lateral) - (float)track.HalfWidth(q.idx) + 1f) / 2.5f);
        float low = Mathf.Clamp01(1f - (p.y - WorldBuilder.H(p.x, p.z)) / 2f);
        return 1f - 0.55f * edge * low - 0.15f * edge;
    }

    // ---------------------------------------------------------------- night: floodlights along the track
    const float LampStep = 25f, LampH = 11f, LampR0 = 14f, LampMax = 45f, LampI = 0.75f, LampCell = 45f;
    // the pool right under each head (street lamps throw most of their light down): warmer, ~7 m across, on faces
    // that look up (road, pavement, verge), so the road reads as pools of light between the posts, not one even wash
    const float PoolR = 7f, PoolI = 0.45f;
    static readonly Color FloodCol = new Color(1f, 0.94f, 0.84f), PoolCol = new Color(1f, 0.80f, 0.55f);
    static List<Vector3> lamps; static List<Vector3> lampBase;
    static Dictionary<long, List<int>> lampGrid;
    static long Key(int i, int j) => ((long)i << 32) ^ (uint)j;

    // one post every 25 m, sides alternating, just behind the barrier, the head 1.8 m out over the track edge
    static void PlaceLamps()
    {
        lamps = new List<Vector3>(); lampBase = new List<Vector3>(); lampGrid = new Dictionary<long, List<int>>();
        var t = track; if (t == null || t.pts == null || t.N < 2) { lamps = null; return; }
        double barrier = t.def != null ? t.def.barrier : 3;
        int every = Mathf.Max(1, Mathf.RoundToInt(LampStep / (float)t.ds)), side = 1;
        for (int i = 0; i < t.N; i += every, side = -side)
        {
            var q = t.pts[i]; float off = (float)(t.HalfWidth(i) + System.Math.Min(barrier, 6) + 0.6);
            float bx = (float)(q.x + q.nx * off * side), bz = (float)(q.y + q.ny * off * side);
            if (Waterfront.InTunnel(bx, bz) || Waterfront.InTunnel((float)q.x, (float)q.y) || Waterfront.InWater(bx, bz)) continue;
            float gy = WorldBuilder.H(q.x, q.y);
            float hx = (float)(q.x + q.nx * (off - 1.8f) * side), hz = (float)(q.y + q.ny * (off - 1.8f) * side);
            int k = lamps.Count;
            lamps.Add(new Vector3(hx, gy + LampH, hz)); lampBase.Add(new Vector3(bx, gy, bz));
            long key = Key(Mathf.FloorToInt(hx / LampCell), Mathf.FloorToInt(hz / LampCell));
            if (!lampGrid.TryGetValue(key, out var list)) lampGrid[key] = list = new List<int>();
            list.Add(k);
        }
        if (lamps.Count == 0) lamps = null;
    }

    // light from the floodlights at a point: soft inverse-square falloff cut off at 45 m, a little wrap so the
    // ground under a lamp is lit evenly, and 3 roof-map samples on the way for buildings in between
    static Color Flood(Vector3 p, Vector3 n)
    {
        float sum = 0, pool = 0; int ci = Mathf.FloorToInt(p.x / LampCell), cj = Mathf.FloorToInt(p.z / LampCell);
        for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
        {
            if (!lampGrid.TryGetValue(Key(ci + di, cj + dj), out var list)) continue;
            for (int m = 0; m < list.Count; m++)
            {
                var L = lamps[list[m]]; Vector3 d = L - p; float d2 = d.sqrMagnitude;
                if (d2 > LampMax * LampMax || d2 < 1e-4f) continue;
                float dist = Mathf.Sqrt(d2), ndl = Vector3.Dot(n, d) / dist;
                if (ndl < -0.2f) continue;
                float w = 1f - d2 / (LampMax * LampMax); w *= w;
                float e = LampI / (1f + d2 / (LampR0 * LampR0)) * w * Mathf.Clamp01(ndl * 0.85f + 0.15f);
                // the heads are shielded and aim down: little light above them (upper floors of the facades stay dark,
                // as at night, instead of a day-bright wall lit from the street side), full below ~25 deg under the head
                float down = d.y / dist; // > 0: the point is below the lamp
                e *= Mathf.Lerp(0.12f, 1f, Mathf.Clamp01(down * 2.4f + 0.1f));
                float dh2 = d.x * d.x + d.z * d.z; // (by the distance across the ground: the pool is round on the road below the head)
                float pl = n.y > 0.5f ? PoolI * n.y / (1f + dh2 / (PoolR * PoolR)) * Mathf.Clamp01(down * 3f) * w : 0f;
                for (int s = 1; s <= 3; s++)
                {
                    float u = s * 0.25f; Vector3 a = p + d * u;
                    if (Roof(a.x, a.z) > a.y + 0.4f) { e *= 0.15f; pl *= 0.15f; break; }
                }
                sum += e; pool += pl;
            }
        }
        return FloodCol * sum + PoolCol * pool;
    }

    // the posts: one mesh (pole, arm, lamp head with a glowing underside), lit by hand in the vertex colours
    static void BuildPosts(Transform root)
    {
        var v = new List<Vector3>(); var nrm = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
        Color dark = new Color(0.07f, 0.07f, 0.075f, 1), glow = new Color(1.5f, 1.22f, 0.86f, 1); // stored halved: glow = 3x, warm (was a white slab)
        for (int i = 0; i < lamps.Count; i++)
        {
            Vector3 b = lampBase[i], h = lamps[i];
            Vector3 dir = new Vector3(h.x - b.x, 0, h.z - b.z); float len = dir.magnitude; dir = len > 1e-3f ? dir / len : Vector3.forward;
            var rot = Quaternion.LookRotation(dir, Vector3.up);
            Box(v, nrm, col, tri, b + Vector3.up * (LampH * 0.5f + 0.3f), rot, new Vector3(0.22f, LampH + 0.6f, 0.22f), dark, dark);
            Box(v, nrm, col, tri, new Vector3((b.x + h.x) * 0.5f, h.y + 0.25f, (b.z + h.z) * 0.5f), rot, new Vector3(0.12f, 0.12f, len), dark, dark);
            Box(v, nrm, col, tri, h + Vector3.up * 0.1f, rot, new Vector3(1.1f, 0.22f, 0.6f), dark, glow);
        }
        var mesh = new Mesh { name = "Floodlights" };
        if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(v); mesh.SetNormals(nrm); mesh.SetColors(col); mesh.SetUVs(0, new Vector2[v.Count]); mesh.SetTriangles(tri, 0);
        mesh.RecalculateBounds();
        var go = new GameObject("Floodlights"); go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = new Material(shader) { mainTexture = Texture2D.whiteTexture };
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        lamps = null; lampBase = null; lampGrid = null;
    }

    // a box: 6 faces, 4 vertices each; the bottom face gets its own colour (the lamp's glowing glass)
    static void Box(List<Vector3> v, List<Vector3> n, List<Color> c, List<int> t, Vector3 centre, Quaternion rot, Vector3 size, Color side, Color bottom)
    {
        Vector3 hx = rot * Vector3.right * (size.x * 0.5f), hy = rot * Vector3.up * (size.y * 0.5f), hz = rot * Vector3.forward * (size.z * 0.5f);
        void Face(Vector3 normal, Vector3 a, Vector3 b, Color fc)
        {
            int k = v.Count; Vector3 f = centre + normal;
            v.Add(f - a - b); v.Add(f - a + b); v.Add(f + a + b); v.Add(f + a - b);
            Vector3 nn = normal.normalized; for (int q = 0; q < 4; q++) { n.Add(nn); c.Add(fc); }
            // wind so the face points along its normal
            if (Vector3.Dot(Vector3.Cross(b, a), normal) > 0) { t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k); t.Add(k + 2); t.Add(k + 3); }
            else { t.Add(k); t.Add(k + 2); t.Add(k + 1); t.Add(k); t.Add(k + 3); t.Add(k + 2); }
        }
        Face(hx, hy, hz, side); Face(-hx, hy, hz, side); Face(hz, hx, hy, side); Face(-hz, hx, hy, side);
        Face(hy, hx, hz, side); Face(-hy, hx, hz, bottom);
    }
}
