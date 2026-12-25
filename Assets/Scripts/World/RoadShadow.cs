// RoadShadow.cs — a sharp sun-shadow mask for the road and kerbs, made once when the track loads (no per-frame cost).
// The baked vertex light (LightBake.cs) has road rows every ~2 m, so the shadows of trees, stands, bridges and
// fences on the asphalt come out as soft blobs. This draws them properly, in track space:
//   * texture: U = across the track, V = along the lap (~0.3 m per texel). Across: a fine zone (road, kerbs, run-off
//     strip and 4 m of verge each side, ~0.27 m per texel) and a coarser outer zone out to 40 m beyond the track edge
//     (~0.55 m per texel: verges, grass, gravel and run-offs; Ground.cginc reads it). The lap is cut into strips laid
//     side by side (<= 2048 x 2048), R8 with mips (Parkside: ~1950 x 2048, 4.0 MB + mips = 5.3 MB);
//   * occluders, taken from whatever the world holds (so any track works, no lists to keep up to date):
//       - every opaque mesh more than 0.5 m above the ground (stands, pit building, walls, bridges, gantry, buildings,
//         boards; terrain only where it rises > 3 m, e.g. raised forest canopy): each triangle is projected along the
//         sun onto the ground and filled, with a soft edge that widens with its height (penumbra);
//       - alpha-tested meshes (catch fences, F2/BakedCutout): the same, letting half the light through;
//       - tree cards ("Trees" meshes, trimmed card outlines: Environment.CardFrame gives the full card): each tree becomes a crown
//         (ellipsoid; cone for spruce, flat umbrella for pine, fronds for palms) plus its trunk, with leaf gaps from
//         value noise in the crown's silhouette plane, so the shade is dappled (gaps more open towards the crown edge,
//         flecks softer the higher the crown); the projection stretches them along the sun as real sun flecks;
//   * the shadows are first drawn into a world grid (0.2 m cells, in 6.4 m tiles, only tiles under the mask exist),
//     then read into the track-space texture.
// The road's vertex colours are then split: rgb = sky/ambient light only, a = the bake's own sun visibility with the
// part the mask already explains lifted (so its blurry blob does not double the sharp shadow). Road.shader adds
// _F2SunLin x N.L x a x mask back. The verges, gravel and run-off strips get the same split (SplitGround: their vertex
// alpha keeps the side and the sun's share, the share now with the coarse bake's blob lifted where the mask explains it).
// Tree feet also get a small dark disc (contact shade on the sunlit grass round the trunk).
// _F2RoadAmb (the road's mean ambient, w = N.L) lets CarShadow.shader match the cars' shadows to this shade.
// Night or no sun: nothing is built, the road keeps its plain baked light.
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static class RoadShadow
{
    public static Texture2D Mask;
    public static Track MaskTrack; // the track the mask is laid out on (CarSunShadow: the cars' shadows read it too)
    // the cars' own sun (CarSun: the player's car lit as the road where it is): the mask's road zone kept on the CPU,
    // coarser (CarStep m across, |lat| <= CarHalf; two of the mask's rows along, ~0.7 m): ~0.3 MB, read 3 times a frame
    const float CarHalf = 9f, CarStep = 0.5f;
    static byte[] carMask; static int cmCols, cmRows; static float cmStep;
    public static float BuildMs;
    const float FineReach = 4f, OuterReach = 40f, FineTexel = 0.27f, OuterTexel = 0.55f; // m beyond the run-off strip / the track edge
    static readonly int TexId = Shader.PropertyToID("_F2RoadShadow"), ParId = Shader.PropertyToID("_F2RoadShadowP"), SunId = Shader.PropertyToID("_F2SunLin"),
        QId = Shader.PropertyToID("_F2RoadShadowQ"), AmbId = Shader.PropertyToID("_F2RoadAmb");
    // across layout: nIn texels of dL0 m each side of the centreline out to h0, then nOut of dL1 m out to the edge
    static int lC, lIn; static float lH0, lD0, lD1;
    // texel column (float, 0..C) of a signed lateral offset
    static float ColAt(float lat)
    {
        float a = Mathf.Abs(lat), t = a <= lH0 ? a / lD0 : lIn + (a - lH0) / lD1;
        return lC * 0.5f + (lat < 0f ? -t : t);
    }

    // no mask: white texture, no sun split (Road.shader then uses the baked light as it is)
    public static void Reset()
    {
        MaskTrack = null; carMask = null; LastIdx = -1; LastBake = 1f;
        Shader.SetGlobalTexture(TexId, Texture2D.whiteTexture);
        Shader.SetGlobalVector(ParId, new Vector4(0f, 1f, 0f, 0f));
        Shader.SetGlobalVector(SunId, Vector4.zero);
        Shader.SetGlobalVector(QId, new Vector4(1e6f, 0f, 0f, 0f));
        Shader.SetGlobalVector(AmbId, Vector4.zero);
    }

    // ---------------------------------------------------------------- world grid of light (255 = sun, 0 = shade)
    const float Cell = 0.2f; const int TC = 32; const float TileW = Cell * TC;
    static float gx0, gz0; static int gnx, gnz; static int[] tileOf; static byte[] pool;
    static Vector3 s; static Vector2 sH; static float sy; // towards the sun; its horizontal part; its height

    static void MarkTile(float x, float z, List<int> order)
    {
        int ti = (int)((x - gx0) / TileW), tj = (int)((z - gz0) / TileW);
        if (ti < 0 || tj < 0 || ti >= gnx || tj >= gnz) return;
        int k = tj * gnx + ti; if (tileOf[k] >= 0) return;
        tileOf[k] = order.Count; order.Add(k);
    }
    static int CellLight(int i, int j)
    {
        if (i < 0 || j < 0) return 255;
        int ti = i >> 5, tj = j >> 5; if (ti >= gnx || tj >= gnz) return 255;
        int t = tileOf[tj * gnx + ti]; if (t < 0) return 255;
        return pool[(t << 10) + ((j & 31) << 5) + (i & 31)];
    }
    static float LightAt(float x, float z)
    {
        float fx = (x - gx0) / Cell - 0.5f, fz = (z - gz0) / Cell - 0.5f;
        int i = Mathf.FloorToInt(fx), j = Mathf.FloorToInt(fz); float a = fx - i, b = fz - j;
        float l0 = CellLight(i, j) + (CellLight(i + 1, j) - CellLight(i, j)) * a;
        float l1 = CellLight(i, j + 1) + (CellLight(i + 1, j + 1) - CellLight(i, j + 1)) * a;
        return l0 + (l1 - l0) * b;
    }
    // the tiles a world rectangle touches, as cell ranges per existing tile: FillTri / FillTree(tileBase, i0, i1, j0, j1,
    // first cell centre x, z) with the shape in the static fields below (no closures: this runs per triangle)
    static void ForTiles(float minX, float minZ, float maxX, float maxZ, bool tree)
    {
        int ci0 = Mathf.Max(0, Mathf.FloorToInt((minX - gx0) / Cell)), cj0 = Mathf.Max(0, Mathf.FloorToInt((minZ - gz0) / Cell));
        int ci1 = Mathf.Min(gnx * TC - 1, Mathf.FloorToInt((maxX - gx0) / Cell)), cj1 = Mathf.Min(gnz * TC - 1, Mathf.FloorToInt((maxZ - gz0) / Cell));
        if (ci1 < ci0 || cj1 < cj0) return;
        for (int tj = cj0 >> 5; tj <= cj1 >> 5; tj++)
            for (int ti = ci0 >> 5; ti <= ci1 >> 5; ti++)
            {
                int t = tileOf[tj * gnx + ti]; if (t < 0) continue;
                int i0 = Mathf.Max(ci0, ti * TC) - ti * TC, i1 = Mathf.Min(ci1, ti * TC + TC - 1) - ti * TC;
                int j0 = Mathf.Max(cj0, tj * TC) - tj * TC, j1 = Mathf.Min(cj1, tj * TC + TC - 1) - tj * TC;
                float cx0 = gx0 + (ti * TC + 0.5f) * Cell, cz0 = gz0 + (tj * TC + 0.5f) * Cell;
                if (tree) FillTree(t << 10, i0, i1, j0, j1, cx0, cz0); else FillTri(t << 10, i0, i1, j0, j1, cx0, cz0);
            }
    }
    static bool AnyTile(float minX, float minZ, float maxX, float maxZ)
    {
        int ti0 = Mathf.Max(0, (int)((minX - gx0) / TileW)), tj0 = Mathf.Max(0, (int)((minZ - gz0) / TileW));
        int ti1 = Mathf.Min(gnx - 1, (int)((maxX - gx0) / TileW)), tj1 = Mathf.Min(gnz - 1, (int)((maxZ - gz0) / TileW));
        for (int tj = tj0; tj <= tj1; tj++) for (int ti = ti0; ti <= ti1; ti++) if (tileOf[tj * gnx + ti] >= 0) return true;
        return false;
    }
    static float H(float x, float z) => WorldBuilder.H(x, z);
    // where a point lands on the ground along the sun ray, and the ground height there
    static Vector2 Land(Vector3 p, float g) { float d = Mathf.Max(0f, p.y - g) / sy; return new Vector2(p.x - sH.x * d, p.z - sH.y * d); }

    // ---------------------------------------------------------------- build
    // pit: the pit road (Trackside.PitSurface, on RoadPit.shader), split like the road (its uv0 holds track coordinates too)
    public static void Build(Track t, GameObject root, MeshRenderer road, Light sun, MeshRenderer pit = null)
    {
        var e = BuildSteps(t, root, road, sun, pit);
        while (e.MoveNext()) { }
    }

    // the same build in pieces (Dec 19, loading lag: the loading page's animation keeps moving): the same work in the same
    // order, paused between stages and every ~30 ms of occluder meshes; Build runs it to the end in one go
    const double SliceMs = 30.0;
    public static System.Collections.IEnumerator BuildSteps(Track t, GameObject root, MeshRenderer road, Light sun, MeshRenderer pit = null)
    {
        Reset();
        if (t == null || road == null || sun == null) yield break;
        s = (-sun.transform.forward).normalized; sy = s.y;
        if (sy < 0.06f || sun.intensity < 0.4f) yield break; // night (moon) or the sun on the horizon: keep the plain bake
        var sw = System.Diagnostics.Stopwatch.StartNew(); var slice = System.Diagnostics.Stopwatch.StartNew();
        sH = new Vector2(s.x, s.z);

        // layout: C texels across, strips of Hs rows along, S strips side by side
        // the mask also covers the verges, grass and run-offs (40 m beyond the track edge) so Ground.cginc continues the
        // shadows onto them; fine texels out to h0, coarser ones beyond (ColAt)
        float L = (float)(t.N * t.ds), h0 = (float)t.width * 0.5f + WorldBuilder.Kerb + 2f + FineReach, half = (float)t.width * 0.5f + OuterReach;
        int nIn = Mathf.Clamp(Mathf.CeilToInt(h0 / FineTexel), 16, 64), nOut = Mathf.Clamp(Mathf.CeilToInt((half - h0) / OuterTexel), 2, 80);
        if (((nIn + nOut) & 1) != 0) nOut++; // C a multiple of 4
        int C = 2 * (nIn + nOut);
        lC = C; lIn = nIn; lH0 = h0; lD0 = h0 / nIn; lD1 = (half - h0) / nOut;
        int S = Mathf.Max(1, 2048 / C);
        int R = Mathf.CeilToInt(L / 0.3f);
        S = Mathf.Min(S, Mathf.Max(1, Mathf.CeilToInt(R / 256f)));
        int Hs = Mathf.Min(2048, Mathf.CeilToInt((float)R / S));
        float dA = L / (S * Hs);
        int W = S * C;

        // world tile grid over the track (+ margin), tiles marked under every texel
        var bb = t.Bounds(); const float M = 20f;
        gx0 = (float)bb.minX - M; gz0 = (float)bb.minY - M;
        gnx = Mathf.CeilToInt(((float)(bb.maxX - bb.minX) + 2 * M) / TileW) + 1; gnz = Mathf.CeilToInt(((float)(bb.maxY - bb.minY) + 2 * M) / TileW) + 1;
        tileOf = new int[gnx * gnz]; for (int k = 0; k < tileOf.Length; k++) tileOf[k] = -1;
        var order = new List<int>(4096);
        int rows = S * Hs;
        var rowP = new Vector4[rows]; // per row: centre x, z, left normal x, z
        for (int r = 0; r < rows; r++)
        {
            float a = (r + 0.5f) * dA / (float)t.ds; int i0 = (int)a; float u = a - i0;
            var p0 = t.pts[i0 % t.N]; var p1 = t.pts[(i0 + 1) % t.N];
            float nx = Mathf.Lerp((float)p0.nx, (float)p1.nx, u), nz = Mathf.Lerp((float)p0.ny, (float)p1.ny, u), nl = Mathf.Sqrt(nx * nx + nz * nz);
            rowP[r] = new Vector4(Mathf.Lerp((float)p0.x, (float)p1.x, u), Mathf.Lerp((float)p0.y, (float)p1.y, u), nx / Mathf.Max(nl, 1e-4f), nz / Mathf.Max(nl, 1e-4f));
            if ((r & 3) != 0 && r != rows - 1) continue; // every 1.2 m along is enough to mark the 6.4 m tiles
            var q = rowP[r];
            for (float l = -half - 0.6f; l <= half + 0.6f; l += 1.2f)
            {
                float x = q.x + q.z * l, z = q.y + q.w * l;
                MarkTile(x - 0.6f, z - 0.6f, order); MarkTile(x + 0.6f, z - 0.6f, order); MarkTile(x - 0.6f, z + 0.6f, order); MarkTile(x + 0.6f, z + 0.6f, order);
            }
        }
        pool = new byte[order.Count << 10];
        for (int k = 0; k < pool.Length; k++) pool[k] = 255;
        Noise();
        U = Vector3.Cross(s, Vector3.up).normalized; V = Vector3.Cross(U, s);

        sw.Stop(); { WorldBuilder.LoadMark("RS"); yield return null; } sw.Start(); slice.Restart();
        // occluders
        int tris = 0, trees = 0;
        var lodSkip = new HashSet<Renderer>();
        foreach (var lg in root.GetComponentsInChildren<LODGroup>(true))
        {
            var lods = lg.GetLODs();
            for (int l = 1; l < lods.Length; l++) foreach (var r in lods[l].renderers) if (r != null) lodSkip.Add(r);
        }
        foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (mr == road || !mr.enabled || !mr.gameObject.activeInHierarchy || lodSkip.Contains(mr)) continue;
            var mf = mr.GetComponent<MeshFilter>(); if (mf == null) continue;
            var mesh = mf.sharedMesh; if (mesh == null || !mesh.isReadable) continue;
            var mat = mr.sharedMaterial; if (mat == null || mat.renderQueue >= 2500) continue; // see-through: no shadow
            string sn = mat.shader != null ? mat.shader.name : "";
            if (sn == "F2/Road" || mat.IsKeywordEnabled("_EMISSION")) continue;
            // quick reject: the shadow of the bounds reaches no tile
            var b = mr.bounds; float reach = (b.max.y - b.min.y) / sy;
            if (!AnyTile(Mathf.Min(b.min.x, b.min.x - sH.x * reach), Mathf.Min(b.min.z, b.min.z - sH.y * reach),
                         Mathf.Max(b.max.x, b.max.x - sH.x * reach), Mathf.Max(b.max.z, b.max.z - sH.y * reach))) continue;
            var v = mesh.vertices; var m = mf.transform.localToWorldMatrix;
            if (!m.isIdentity) for (int k = 0; k < v.Length; k++) v[k] = m.MultiplyPoint3x4(v[k]);
            if (mf.name == "Trees") { trees += TreeCards(v, mesh.uv); if (slice.Elapsed.TotalMilliseconds > SliceMs) { sw.Stop(); { WorldBuilder.LoadMark("RS"); yield return null; } sw.Start(); slice.Restart(); } continue; }
            // model trees: NOT their triangles. A tree that fell back to its impostor (two crossed 20 m cards) threw the
            // cards' whole rectangles on the road: a big dark box with nothing box-shaped beside the track; and 850 leaf
            // quads per tree at 70 % made a heavy grey slab. They get the same dappled crowns as the card trees (below).
            if (mf.name == "EnvModelTrees") continue;
            if (mf.name == "EnvFarTrees") continue; // (RealWorld's far tree lines: hundreds of metres from the road)
            if (mf.name == "EnvRealLandLod") continue; // (the far twin of a land tile: its fine tile casts)
            float T = 0f, minH = 0.5f;
            if (sn == "F2/BakedCutout") T = 0.5f;                       // chain-link fences
            else if (sn == "F2/Foliage") T = 0.3f;                      // hedges, bushes
            else if (sn == "F2/Ground" || mf.name == "Terrain" || mf.name.StartsWith("EnvRealLand")) minH = 3f; // only where it rises
            tris += Solid(v, mesh.triangles, T, minH);
            if (slice.Elapsed.TotalMilliseconds > SliceMs) { sw.Stop(); { WorldBuilder.LoadMark("RS"); yield return null; } sw.Start(); slice.Restart(); }
        }

        for (int k = 0; k < ModelLib.TreeFeet.Count; k++)
        {
            var f = ModelLib.TreeFeet[k];
            if (Tree(new Vector3(f.x, f.y, f.z), ModelLib.TreeWidth[k], f.w, 1)) trees++;
        }

        sw.Stop(); { WorldBuilder.LoadMark("RS"); yield return null; } sw.Start(); slice.Restart();
        // read the world grid into the track-space texture
        // (load time: rows in parallel; LightAt only reads the finished grid, no Unity API)
        var px = new byte[W * Hs];
        FormulaSim.Par.For(0, rows, r =>
        {
            var q = rowP[r]; int st = r / Hs, row = r - st * Hs, o = row * W + st * C;
            for (int j = 0; j < C; j++)
            {
                float tj = j + 0.5f - C * 0.5f, ta = Mathf.Abs(tj);
                float la = ta <= nIn ? ta * lD0 : h0 + (ta - nIn) * lD1, l = tj < 0f ? -la : la;
                px[o + j] = (byte)Mathf.Clamp(LightAt(q.x + q.z * l, q.y + q.w * l) + 0.5f, 0f, 255f);
            }
        });

        sw.Stop(); { WorldBuilder.LoadMark("RS"); yield return null; } sw.Start(); slice.Restart();
        // split the road's baked light into ambient (rgb) and sun visibility (a); the sun as the bake has it (warm tint)
        Color sunLin = sun.color.linear * sun.intensity * LightBake.SunTint;
        var rmf = road.GetComponent<MeshFilter>();
        Vector4 amb = SplitRoad(rmf != null ? rmf.sharedMesh : null, sunLin, px, W, C, Hs, dA);
        var pmf = pit != null ? pit.GetComponent<MeshFilter>() : null;
        if (pmf != null) SplitRoad(pmf.sharedMesh, sunLin, px, W, C, Hs, dA, amb); // (its ambient is not the open road's: not averaged in)
        int gv = 0;
        foreach (var gmf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            string gn = gmf.name; if (gn != "Verge" && gn != "Gravel" && gn != "Astroturf") continue;
            var gr = gmf.GetComponent<MeshRenderer>(); if (gr == null || gr.sharedMaterial == null || gr.sharedMaterial.shader == null || gr.sharedMaterial.shader.name != "F2/Ground") continue;
            gv += SplitGround(gmf.sharedMesh, sunLin, px, W, Hs, dA, half);
        }

        sw.Stop(); { WorldBuilder.LoadMark("RS"); yield return null; } sw.Start(); slice.Restart();
        if (Mask != null) Object.Destroy(Mask);
        Mask = new Texture2D(W, Hs, TextureFormat.R8, true, true) { name = "RoadShadow", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
        Mask.SetPixelData(px, 0);
        Mask.Apply(true, true);
        Shader.SetGlobalTexture(TexId, Mask); MaskTrack = t;
        sw.Stop(); { WorldBuilder.LoadMark("RS"); yield return null; } sw.Start(); slice.Restart();
        // the CPU copy for the cars' own sun: each cell the mean of 4 texels (load time, rows in parallel)
        int cc = 2 * Mathf.CeilToInt(CarHalf / CarStep) + 1, cr = Mathf.Max(1, rows / 2); float cs = L / cr;
        var cm = new byte[cc * cr];
        FormulaSim.Par.For(0, cr, r =>
        {
            float a0 = (r + 0.25f) * cs, a1 = (r + 0.75f) * cs;
            for (int c = 0; c < cc; c++)
            {
                float l = c * CarStep - CarHalf;
                float m = MaskAt(px, W, Hs, dA, l - 0.12f, a0) + MaskAt(px, W, Hs, dA, l + 0.12f, a0) + MaskAt(px, W, Hs, dA, l - 0.12f, a1) + MaskAt(px, W, Hs, dA, l + 0.12f, a1);
                cm[r * cc + c] = (byte)Mathf.Clamp(m * 63.75f + 0.5f, 0f, 255f);
            }
        });
        cmCols = cc; cmRows = cr; cmStep = cs; carMask = cm;
        // x: strips per metre along, y: 1 / strips, z: across scale of the fine zone (1 / (C x dL0)), w: outer half width (m)
        Shader.SetGlobalVector(ParId, new Vector4(1f / (Hs * dA), 1f / S, 1f / (C * lD0), half));
        // the coarse outer zone (Ground.cginc): x: h0 (m), y: 1 / (C x dL1), z: nIn / C
        Shader.SetGlobalVector(QId, new Vector4(h0, 1f / (C * lD1), (float)nIn / C, 0f));
        Shader.SetGlobalVector(SunId, new Vector4(sunLin.r, sunLin.g, sunLin.b, 1f));
        Shader.SetGlobalVector(AmbId, amb);
        pool = null; tileOf = null;
        BuildMs = (float)sw.Elapsed.TotalMilliseconds;
        Debug.Log("RoadShadow: " + W + "x" + Hs + " (" + S + " strips), " + trees + " trees, " + tris + " triangles, " + order.Count + " tiles, " + gv + " ground vertices, " + (W * Hs * 4 / 3 / 1024) + " KB, " + BuildMs.ToString("F0") + " ms");
    }

    // ---------------------------------------------------------------- solid and see-through meshes
    static int Solid(Vector3[] v, int[] tri, float T, float minH)
    {
        var gh = new float[v.Length];
        for (int k = 0; k < v.Length; k++) gh[k] = v[k].y - H(v[k].x, v[k].z);
        int n = 0;
        for (int k = 0; k + 2 < tri.Length; k += 3)
        {
            int ia = tri[k], ib = tri[k + 1], ic = tri[k + 2];
            if (gh[ia] < minH && gh[ib] < minH && gh[ic] < minH) continue; // ground, road, kerbs, decals, low stuff
            Vector3 A = v[ia], B = v[ib], Cc = v[ic];
            Vector3 c = (A + B + Cc) * (1f / 3f);
            Vector2 lc = Land(c, c.y - (gh[ia] + gh[ib] + gh[ic]) * (1f / 3f));
            float g = H(lc.x, lc.y) + 0.03f;
            float dist = Mathf.Max(0f, c.y - g) / sy;
            Tri(Land(A, g), Land(B, g), Land(Cc, g), Mathf.Max(0.12f, 0.03f + 0.009f * dist), T);
            n++;
        }
        return n;
    }

    // fill a projected triangle: 1 inside, a soft rim of width pen outside it only (shared edges leave no seam)
    static void Tri(Vector2 a, Vector2 b, Vector2 c, float pen, float T)
    {
        float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        if (Mathf.Abs(area) < 1e-4f) return;
        if (area < 0) { var tmp = b; b = c; c = tmp; }
        // outward unit normals (counter-clockwise) and offsets: sd = n.q - o
        Vector2 e0 = b - a, e1 = c - b, e2 = a - c;
        Vector2 n0 = new Vector2(e0.y, -e0.x).normalized, n1 = new Vector2(e1.y, -e1.x).normalized, n2 = new Vector2(e2.y, -e2.x).normalized;
        float o0 = Vector2.Dot(n0, a), o1 = Vector2.Dot(n1, b), o2 = Vector2.Dot(n2, c);
        float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - pen, maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + pen;
        float minZ = Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - pen, maxZ = Mathf.Max(a.y, Mathf.Max(b.y, c.y)) + pen;
        if (maxX - minX > 400f || maxZ - minZ > 400f) return;
        tn0 = n0; tn1 = n1; tn2 = n2; to0 = o0; to1 = o1; to2 = o2; tPen = pen; tIp = 1f / pen; tDark = 1f - T;
        ForTiles(minX, minZ, maxX, maxZ, false);
    }
    static Vector2 tn0, tn1, tn2; static float to0, to1, to2, tPen, tIp, tDark;
    static void FillTri(int tb, int i0, int i1, int j0, int j1, float cx0, float cz0)
    {
        Vector2 n0 = tn0, n1 = tn1, n2 = tn2; float o0 = to0, o1 = to1, o2 = to2, pen = tPen, ip = tIp, dark = tDark;
        for (int j = j0; j <= j1; j++)
        {
            float z = cz0 + j * Cell; int row = tb + (j << 5);
            for (int i = i0; i <= i1; i++)
            {
                if (pool[row + i] < 8) continue;
                float x = cx0 + i * Cell;
                float sd = Mathf.Max(n0.x * x + n0.y * z - o0, Mathf.Max(n1.x * x + n1.y * z - o1, n2.x * x + n2.y * z - o2));
                if (sd >= pen) continue;
                float cov = sd <= 0f ? 1f : 1f - sd * ip; cov = cov * cov * (3f - 2f * cov);
                int lv = (int)(255f * (1f - cov * dark) + 0.5f);
                if (lv < pool[row + i]) pool[row + i] = (byte)lv;
            }
        }
    }

    // ---------------------------------------------------------------- trees
    static Vector3 U, V; // silhouette plane (perpendicular to the sun ray)
    static float[] lattice;
    static void Noise()
    {
        if (lattice != null) return;
        lattice = new float[256 * 256]; uint h = 2166136261u;
        for (int k = 0; k < lattice.Length; k++) { h ^= (uint)k; h *= 16777619u; h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15; lattice[k] = (h & 0xffffff) / 16777215f; }
    }
    static float VN(float x, float y)
    {
        float fx = Mathf.Floor(x), fy = Mathf.Floor(y); int ix = (int)fx & 255, iy = (int)fy & 255, ix1 = (ix + 1) & 255, iy1 = (iy + 1) & 255;
        float a = x - fx, b = y - fy; a = a * a * (3f - 2f * a); b = b * b * (3f - 2f * b);
        float v0 = lattice[(iy << 8) + ix] + (lattice[(iy << 8) + ix1] - lattice[(iy << 8) + ix]) * a;
        float v1 = lattice[(iy1 << 8) + ix] + (lattice[(iy1 << 8) + ix1] - lattice[(iy1 << 8) + ix]) * a;
        return v0 + (v1 - v0) * b;
    }
    // crossed cards (2-3 per tree, same foot): one crown per tree; the kind from the card's species (the first four)
    static int TreeCards(Vector3[] v, Vector2[] uv)
    {
        int n = 0, K = Environment.CardVerts; Vector2 last = new Vector2(1e9f, 0);
        if (uv == null || uv.Length != v.Length || v.Length % K != 0) return 0;
        var c = new Vector3[4]; var fa = new float[K]; var ft = new float[K];
        for (int k = 0; k + K <= v.Length; k += K)
        {
            if (!Environment.CardFrame(v, uv, k, c, fa, ft, out var card)) continue;
            Vector3 b0 = c[0], b1 = c[1]; Vector3 foot = (b0 + b1) * 0.5f;
            if ((new Vector2(foot.x, foot.z) - last).sqrMagnitude < 0.01f) continue; // (the tree's other cards)
            last = new Vector2(foot.x, foot.z);
            float w = new Vector2(b1.x - b0.x, b1.z - b0.z).magnitude, h = c[2].y - Mathf.Min(b0.y, b1.y);
            if (h < 3.5f || w < 1f) continue; // scrub: too low to matter
            int sp = (int)EnvTex.Species(card);
            if (Tree(foot, w, h, sp < 4 ? sp : 1)) n++;
        }
        return n;
    }

    static bool Tree(Vector3 foot, float w, float h, int kind)
    {
        // crown: centre height, radius, half height; trunk: top, radius; leaf gap threshold at the core and the rim
        float cy, r, ry, tt, tr = 0.12f + 0.011f * h, thrC, thrE;
        switch (kind)
        {
            case 0: cy = 0.50f; r = 0.40f * w; ry = 0.48f * h; tt = 0.20f; thrC = 0.80f; thrE = 0.64f; break; // spruce: dense cone
            case 2: cy = 0.80f; r = 0.46f * w; ry = 0.17f * h; tt = 0.72f; thrC = 0.72f; thrE = 0.52f; break; // stone pine: umbrella
            case 3: cy = 0.88f; r = 0.44f * w; ry = 0.12f * h; tt = 0.86f; thrC = 0.70f; thrE = 0.45f; tr = 0.17f; break; // palm
            default: cy = 0.62f; r = 0.40f * w; ry = 0.36f * h; tt = 0.42f; thrC = 0.71f; thrE = 0.53f; break; // broadleaf
        }
        var c = foot + Vector3.up * (cy * h);
        Vector2 lc = Land(c, foot.y); float g = H(lc.x, lc.y) + 0.03f;
        Vector2 cl = Land(c, g);
        float dc = Mathf.Max(0f, c.y - g) / sy;                         // ray length from the ground to the crown
        Vector2 t0 = Land(foot, g), t1 = Land(foot + Vector3.up * (tt * h), g);
        // bounds of the shadow: crown ellipse (projected box) and trunk
        float ext = r * 1.25f, extY = ry * 1.25f / sy;
        float minX = Mathf.Min(cl.x - ext - Mathf.Abs(sH.x) * extY, Mathf.Min(t0.x, t1.x) - 1f), maxX = Mathf.Max(cl.x + ext + Mathf.Abs(sH.x) * extY, Mathf.Max(t0.x, t1.x) + 1f);
        float minZ = Mathf.Min(cl.y - ext - Mathf.Abs(sH.y) * extY, Mathf.Min(t0.y, t1.y) - 1f), maxZ = Mathf.Max(cl.y + ext + Mathf.Abs(sH.y) * extY, Mathf.Max(t0.y, t1.y) + 1f);
        if (!AnyTile(minX, minZ, maxX, maxZ)) return false;

        float k = r / ry; Vector3 ss = new Vector3(s.x, s.y * k, s.z); float sl = ss.magnitude; ss /= sl;
        float seedX = Mathf.Repeat(foot.x * 0.6173f + foot.z * 0.3119f, 211f), seedY = Mathf.Repeat(foot.z * 0.5413f - foot.x * 0.2291f, 197f);
        float soft = 0.06f + 0.0035f * dc;                               // flecks blur with height (sun's disc)
        float ir = 1f / r;                                               // (crown lobes ~3 m, leaf clumps ~1.2 m, small gaps ~0.4 m: FillTree)
        Vector2 td = t1 - t0; float tl2 = Mathf.Max(td.sqrMagnitude, 1e-4f); float tpen = Mathf.Max(0.12f, 0.03f + 0.01f * (tt * h * 0.5f) / sy);
        float frond = Mathf.Repeat(seedX, 6.283f);
        Z = new TreeShape { c = c, g = g, k = k, ss = ss, ir = ir, seedX = seedX, seedY = seedY, kind = kind, ry = ry, thrC = thrC, thrE = thrE,
                            soft = soft, frond = frond, t0 = t0, td = td, tl2 = tl2, tr = tr, tpen = tpen, foot = new Vector2(foot.x, foot.z) };
        ForTiles(minX, minZ, maxX, maxZ, true);
        return true;
    }
    struct TreeShape { public Vector3 c, ss; public Vector2 t0, td, foot; public float g, k, ir, seedX, seedY, ry, thrC, thrE, soft, frond, tl2, tr, tpen; public int kind; }
    static TreeShape Z;
    static void FillTree(int tb, int i0, int i1, int j0, int j1, float cx0, float cz0)
    {
        Vector3 c = Z.c, ss = Z.ss; Vector2 t0 = Z.t0, td = Z.td; int kind = Z.kind;
        float g = Z.g, k = Z.k, ir = Z.ir, seedX = Z.seedX, seedY = Z.seedY, ry = Z.ry, thrC = Z.thrC, thrE = Z.thrE, soft = Z.soft, frond = Z.frond;
        float tl2 = Z.tl2, tr = Z.tr, tpen = Z.tpen; Vector2 ft = Z.foot; const float f1 = 0.85f, f2 = 2.4f;
        for (int j = j0; j <= j1; j++)
        {
            float z = cz0 + j * Cell; int row = tb + (j << 5);
            for (int i = i0; i <= i1; i++)
            {
                if (pool[row + i] < 8) continue; // already in full shade
                float x = cx0 + i * Cell, lit = 1f;
                // crown: the ray from this ground point towards the sun, against the (scaled) ellipsoid
                float wx = c.x - x, wy = c.y - g, wz = c.z - z;
                float wys = wy * k, tp = wx * ss.x + wys * ss.y + wz * ss.z;
                if (tp > 0f)
                {
                    float b2 = (wx * wx + wys * wys + wz * wz - tp * tp) * ir * ir;
                    if (b2 < 1.6f)
                    {
                        float b = Mathf.Sqrt(b2);
                        float tw = wx * s.x + wy * s.y + wz * s.z;            // offset from the crown centre, in the silhouette plane
                        float ex = wx - s.x * tw, ey = wy - s.y * tw, ez = wz - s.z * tw;
                        float nu = ex * U.x + ey * U.y + ez * U.z, nv = ex * V.x + ey * V.y + ez * V.z;
                        float n1 = VN(nu * f1 + seedX, nv * f1 + seedY), n2 = VN(nu * f2 + seedY + 31f, nv * f2 + seedX + 17f);
                        if (kind == 0) b /= Mathf.Max(0.08f, Mathf.Clamp01(0.5f * (1f + ey / ry) + 0.08f)); // cone: narrower towards the top
                        float n0 = VN(nu * 0.3f + seedY + 7f, nv * 0.3f + seedX + 3f);
                        float bn = b + (n0 - 0.5f) * 0.45f + (n2 - 0.5f) * 0.12f; // lobed, ragged leafy rim
                        float inside = Mathf.Clamp01((1.02f - bn) * 5f); inside = inside * inside * (3f - 2f * inside);
                        if (inside > 0f)
                        {
                            float through;
                            if (kind == 3)
                            {
                                // palm: fronds radiating from the crown centre, gaps between them and between leaflets
                                float ang = Mathf.Atan2(nv, nu);
                                float fr = Mathf.Abs(Mathf.Sin(ang * 4.5f + frond + (n1 - 0.5f) * 1.5f));
                                float fe = Mathf.Clamp01((Mathf.Sin(b * 48f + ang * 2f) * 0.5f + 0.25f) * 3f); fe = fe * fe * (3f - 2f * fe);
                                float leaf = Mathf.Max(Mathf.Clamp01((fr - 0.97f) * 25f), Mathf.Clamp01((fr - 0.48f - 0.35f * b) * 4f) * fe); // midrib + leaflets
                                through = 1f - Mathf.Max(leaf, Mathf.Clamp01((0.22f - b) * 6f)) * 0.9f;
                            }
                            else
                            {
                                float nn = 0.7f * n1 + 0.3f * n2, thr = Mathf.Lerp(thrC, thrE, Mathf.Clamp01(bn * bn));
                                float gap = Mathf.Clamp01((nn - thr + soft) / (2f * soft)); gap = gap * gap * (3f - 2f * gap);
                                through = 0.05f + 0.95f * gap;
                            }
                            lit = 1f - inside * (1f - through);
                        }
                    }
                }
                // trunk: a band along its projected line, half width = its radius
                float px = x - t0.x, pz = z - t0.y; float u = Mathf.Clamp01((px * td.x + pz * td.y) / tl2);
                float dx = px - td.x * u, dz = pz - td.y * u, d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < tr + tpen) { float a = Mathf.Clamp01((d - tr) / tpen + 0.5f); lit = Mathf.Min(lit, 0.06f + 0.94f * a * a * (3f - 2f * a)); }
                // contact shade at the foot: a dark ring round the trunk on the grass (roots, long grass, no sky light)
                float fx = x - ft.x, fz = z - ft.y, fd = Mathf.Sqrt(fx * fx + fz * fz) - tr;
                if (fd < 0.55f) { float a = Mathf.Clamp01(fd / 0.55f); lit = Mathf.Min(lit, 0.45f + 0.55f * a * a * (3f - 2f * a)); }
                int lv = (int)(255f * lit + 0.5f);
                if (lv < pool[row + i]) pool[row + i] = (byte)lv;
            }
        }
    }

    // ---------------------------------------------------------------- the cars' own sun
    // the sun on the road at world x, z (0 shade .. 1 sun) from the CPU copy, in the frame of track point i (the
    // nearest); -1 without a mask. No allocation.
    public static float SunNear(int i, float x, float z)
    {
        var t = MaskTrack; var cm = carMask; if (t == null || cm == null) return -1f;
        i = ((i % t.N) + t.N) % t.N; var p = t.pts[i];
        float wx = x - (float)p.x, wz = z - (float)p.y;
        float lat = wx * (float)p.nx + wz * (float)p.ny, along = (float)(i * t.ds) + wx * (float)p.tx + wz * (float)p.ty;
        float fc = Mathf.Clamp((lat + CarHalf) / CarStep, 0f, cmCols - 1.001f), fr = along / cmStep - 0.5f;
        int c0 = (int)fc; float u = fc - c0;
        int r0 = Mathf.FloorToInt(fr); float v = fr - r0;
        r0 = ((r0 % cmRows) + cmRows) % cmRows; int r1 = r0 + 1 == cmRows ? 0 : r0 + 1;
        float a = Mathf.Lerp(cm[r0 * cmCols + c0], cm[r0 * cmCols + c0 + 1], u), b = Mathf.Lerp(cm[r1 * cmCols + c0], cm[r1 * cmCols + c0 + 1], u);
        return Mathf.Lerp(a, b, v) * (1f / 255f);
    }
    // a car's sun (the player's: GameManager), lit as the road is where it stands: the sharp mask where the sun's rays
    // to its body (0.6 m up) leave the road, at its nose, middle and tail, with the coarse bake lifted near the mask's
    // shade as the road's own light has it (SplitRoad). Without a mask (or at night) the bake alone, as before.
    // Under trees the car now dims exactly where the road is shaded and its own shadow is cut away (CarBlob), instead
    // of a sunlit car with no shadow on a shaded road.
    public static float CarSun(int i, Vector3 pos, Vector3 fwd)
    {
        float bake = LightBake.Sun(pos.x, pos.z, pos.y + 0.6f);
        if (MaskTrack == null || carMask == null || LightBake.Night) return bake;
        Vector3 s = LightBake.ToSun; float k = 0.6f / Mathf.Max(s.y, 0.15f);
        float ox = pos.x - s.x * k, oz = pos.z - s.z * k, fx = fwd.x * 1.5f, fz = fwd.z * 1.5f;
        float m0 = SunNear(i, ox + fx, oz + fz), m1 = SunNear(i, ox, oz), m2 = SunNear(i, ox - fx, oz - fz);
        float mn = Mathf.Min(m0, Mathf.Min(m1, m2));
        float bk = Mathf.Clamp01(bake + (1f - mn) * 1.1f);
        LastBake = bk; LastIdx = i; LastFrame = Time.frameCount;
        return (m0 + m1 + m2) * (1f / 3f) * bk;
    }

    // ---------------------------------------------------------------- the per-pixel sun on the player's car
    // UltraShadow.cginc (F2Dapple, High / Ultra) reads the mask per pixel of the car: the leaf flecks and the stands' and
    // bridges' shadow edges slide over the body, the halo, the helmet and the gloves instead of the whole car dimming at
    // once. CarSun's last call leaves what the car's own light already holds: the bake part (tunnels, shade the mask does
    // not hold) and the track point it was read at; Frame gives the shader the track's frame there.
    public static float LastBake = 1f; public static int LastIdx = -1, LastFrame = -9;
    // the track's frame at a world point near track point i, for the mask's coordinates per pixel:
    //   f0 = (centreline foot x, z, 0, along there in m), f1 = (tangent x, z, left normal x, z), kappa = curvature (1/m,
    //   + = turning towards the left normal), from the neighbours' tangents (the geometry the mask was laid on)
    public static bool Frame(int i, float x, float z, out Vector4 f0, out Vector4 f1, out float kappa)
    {
        f0 = Vector4.zero; f1 = Vector4.zero; kappa = 0f;
        var t = MaskTrack; if (t == null || t.N < 3) return false;
        int n = t.N; i = ((i % n) + n) % n;
        var p = t.pts[i];
        float tx = (float)p.tx, tz = (float)p.ty;
        float da = (x - (float)p.x) * tx + (z - (float)p.y) * tz;
        // the nearer of the two points either side, so the foot never sits more than half a step from its point
        if (da > 0.5f * (float)t.ds || da < -0.5f * (float)t.ds)
        {
            i = (i + (da > 0f ? 1 : n - 1)) % n; p = t.pts[i]; tx = (float)p.tx; tz = (float)p.ty;
            da = (x - (float)p.x) * tx + (z - (float)p.y) * tz;
        }
        var pa = t.pts[(i + n - 1) % n]; var pb = t.pts[(i + 1) % n];
        kappa = Mathf.Atan2((float)(pa.tx * pb.ty - pa.ty * pb.tx), (float)(pa.tx * pb.tx + pa.ty * pb.ty)) / (2f * (float)t.ds);
        float L = (float)(n * t.ds), along = (float)(i * t.ds) + da;
        if (along < 0f) along += L; else if (along >= L) along -= L;
        f0 = new Vector4((float)p.x + tx * da, (float)p.y + tz * da, 0f, along);
        f1 = new Vector4(tx, tz, (float)p.nx, (float)p.ny);
        return true;
    }

    // ---------------------------------------------------------------- the road's vertex colours
    static float MaskAt(byte[] px, int W, int Hs, float dA, float lat, float along)
    {
        int C = lC, rows = px.Length / W * (W / C);
        int j = Mathf.Clamp((int)ColAt(lat), 0, C - 1);
        int r = (int)(along / dA); r = ((r % rows) + rows) % rows;
        int st = r / Hs; return px[(r - st * Hs) * W + st * C + j] * (1f / 255f);
    }
    // The working lane in front of the garages: the bake takes the shallow canopy over it for a deep roof and leaves its
    // floor there (LightBake.Open: 0.22 of the sky), near black beside the sunlit lane (Adi, Dec 25: "very low"). The
    // canopy is open along its whole front, to the sky and to the sunlit lane whose warm light comes back under it, so the
    // ground there gets at least a share of the open road's shade light: pitFill beside a sunlit lane, PitSky where the
    // lane is in the shade too (never brighter than that lane), two thirds of it at the garage doors, gone 6 m out,
    // before the open lane. Load time only, in SplitRoad's own loop.
    const float PitSky = 0.7f, PitReach = 6f;
    static float pitFill = 1.8f;
    static readonly Color PitWarm = new Color(1.10f, 1f, 0.84f); // the sunlit asphalt's light over the blue sky's
    public static void ShotPitFill(float k) => pitFill = k; // (shot builds: DebugShots pitfill=, 0 = the plain bake)
    // d: m out from the garage doors; laneSun: how much of the lane beside the canopy is in the sun (0..1)
    static Color PitLight(Color c, float d, float laneSun, Vector4 open)
    {
        float k = 0.5f * Mathf.Lerp(Mathf.Min(PitSky, pitFill), pitFill, laneSun) * (1f - Mathf.Clamp01(1f - d / 3.5f) / 3f) * (1f - Mathf.SmoothStep(0f, 1f, (d - 3f) / (PitReach - 3f))); // (colours are stored halved)
        return new Color(Mathf.Max(c.r, open.x * PitWarm.r * k), Mathf.Max(c.g, open.y * PitWarm.g * k), Mathf.Max(c.b, open.z * PitWarm.b * k), c.a);
    }
    // returns the road's mean ambient light (rgb, linear, as Road.shader adds it) and the mean N.L (w)
    static Vector4 SplitRoad(Mesh m, Color sunLin, byte[] px, int W, int C, int Hs, float dA, Vector4 pitOpen = default)
    {
        if (m == null) return Vector4.zero;
        var v = m.vertices; var n = m.normals; var col = m.colors; var uv = m.uv;
        if (col == null || col.Length != v.Length || uv == null || uv.Length != v.Length) return Vector4.zero;
        bool hasN = n != null && n.Length == v.Length;
        float MaskAt(float lat, float along) => RoadShadow.MaskAt(px, W, Hs, dA, lat, along);
        List<Vector4> pitRoad = null; if (pitOpen.w > 0f) { pitRoad = new List<Vector4>(v.Length); m.GetUVs(4, pitRoad); if (pitRoad.Count != v.Length) pitRoad = null; }
        Vector3 toSun = s; double ar = 0, ag = 0, ab = 0, an = 0; int cnt = 0;
        for (int i = 0; i < v.Length; i++)
        {
            Vector3 p = v[i], nn = hasN ? n[i] : Vector3.up;
            float ndl = Mathf.Max(0f, Vector3.Dot(nn, toSun));
            float vs = ndl > 0.01f ? LightBake.Sun(p.x + nn.x * 0.2f, p.z + nn.z * 0.2f, p.y + 0.05f) : 0f;
            Color lit = col[i] * 2f;
            float sr = sunLin.r * ndl * vs, sg = sunLin.g * ndl * vs, sb = sunLin.b * ndl * vs;
            // the bake's soft shadow is mostly the same occluders the mask draws sharply (but from a coarse map, so
            // blurred and a little offset): wherever the mask has shade within a few metres, lift it
            float mn = 1f;
            for (float da = -4f; da <= 4.01f; da += 1f)
                for (float dl = -2.4f; dl <= 2.41f; dl += 1.2f) mn = Mathf.Min(mn, MaskAt(uv[i].x + dl, uv[i].y + da));
            float resid = Mathf.Clamp01(vs + (1f - mn) * 1.1f);
            col[i] = new Color(Mathf.Max(0f, lit.r - sr) * 0.5f, Mathf.Max(0f, lit.g - sg) * 0.5f, Mathf.Max(0f, lit.b - sb) * 0.5f, resid);
            if (pitRoad != null && pitRoad[i].w >= 2f) // (uv4: lateral from its centre, metres along, half width, flags: 2+ on the lane, no canopy on the entry and exit roads)
            {
                float d = Mathf.Max(0f, pitRoad[i].z - pitRoad[i].x), lane = uv[i].x + (uv[i].x > 0f ? d - 8f : 8f - d); // 8 m out from the doors: the open lane
                if (d < PitReach) col[i] = PitLight(col[i], d, (MaskAt(lane - 1.5f, uv[i].y) + MaskAt(lane, uv[i].y) + MaskAt(lane + 1.5f, uv[i].y)) / 3f, pitOpen);
            }
            // the open road (not under a roof or in a tunnel): its ambient, for the cars' shadow shade
            if (ndl > 0.5f && col[i].g > 0.05f) { ar += col[i].r * 2f; ag += col[i].g * 2f; ab += col[i].b * 2f; an += ndl; cnt++; }
        }
        m.colors = col;
        return cnt > 0 ? new Vector4((float)(ar / cnt), (float)(ag / cnt), (float)(ab / cnt), (float)(an / cnt)) : Vector4.zero;
    }

    // ---------------------------------------------------------------- verges, gravel, run-off strips
    // Their vertex alpha (LightBake) holds the side (>= 0.55 left) and the sun's share of the light; uv2 = (lat m, along m).
    // As for the road: the coarse bake's soft blob is lifted where the mask has shade near by (the mask draws it sharply),
    // fading back to the plain bake where Ground.cginc fades the mask out at its outer edge. Load time only.
    static int SplitGround(Mesh m, Color sunLin, byte[] px, int W, int Hs, float dA, float half)
    {
        if (m == null) return 0;
        var v = m.vertices; var n = m.normals; var col = m.colors;
        var tu = new List<Vector2>(); m.GetUVs(2, tu);
        if (col == null || col.Length != v.Length || tu.Count != v.Length) return 0;
        bool hasN = n != null && n.Length == v.Length;
        float sunL = sunLin.r * 0.3f + sunLin.g * 0.59f + sunLin.b * 0.11f;
        for (int i = 0; i < v.Length; i++)
        {
            float lat = tu[i].x, along = tu[i].y;
            float edge = Mathf.Clamp01((half - lat) * 0.5f);
            if (lat <= 0.5f || edge <= 0f) continue;
            Color c = col[i] * 2f; float al = col[i].a;
            bool left = al >= 0.5f; float sf = Mathf.Clamp01(left ? (al - 0.55f) / 0.45f : al / 0.45f);
            Vector3 p = v[i], nn = hasN ? n[i] : Vector3.up;
            float ndl = Mathf.Max(0f, Vector3.Dot(nn, s));
            if (ndl < 0.05f) continue;
            float vs = LightBake.Sun(p.x + nn.x * 0.2f, p.z + nn.z * 0.2f, p.y + 0.05f);
            float cL = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            // the sun part the bake put in (tint and contact included), and its unshadowed size
            float g = vs > 0.05f ? Mathf.Clamp(sf * cL / Mathf.Max(1e-4f, sunL * ndl * vs), 0.5f, 1.5f) : 1f;
            Color full = sunLin * (ndl * g), old = full * vs;
            Color amb = new Color(Mathf.Max(0f, c.r - old.r), Mathf.Max(0f, c.g - old.g), Mathf.Max(0f, c.b - old.b));
            float sl = left ? lat : -lat, mn = 1f;
            for (float da = -4f; da <= 4.01f; da += 1f)
                for (float dl = -2.4f; dl <= 2.41f; dl += 1.2f) mn = Mathf.Min(mn, MaskAt(px, W, Hs, dA, sl + dl, along + da));
            float resid = Mathf.Clamp01(vs + (1f - mn) * 1.1f * edge);
            Color sn = full * resid, nc = amb + sn;
            float nL = nc.r * 0.3f + nc.g * 0.59f + nc.b * 0.11f, sfN = Mathf.Clamp01((sn.r * 0.3f + sn.g * 0.59f + sn.b * 0.11f) / Mathf.Max(1e-3f, nL));
            col[i] = new Color(nc.r * 0.5f, nc.g * 0.5f, nc.b * 0.5f, left ? 0.55f + 0.45f * sfN : 0.45f * sfN);
        }
        m.colors = col;
        return v.Length;
    }
}
