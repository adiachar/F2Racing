// CarLod.cs — distance levels of detail for the rivals' merged meshes (another part of CarModel, see CarModel.cs
// CreateMergedRival). Drawing only: nothing here touches the physics or where a car is.
//
// Why: the rivals were the biggest triangle load of a race frame. A far rival (car_far) is ~25k triangles drawn and a
// near one (car_lod) ~56k, whatever its distance: at 150 m a car is ~25 px long at 756p, so that is ~100 triangles per
// pixel. Measured with the WebGL shooter (PERF_STATS, Parkside s=300, 12 rivals): cars 580k of the frame's 873k triangles.
// Tile GPUs (Mali) bin every triangle and write its varyings to memory; micro-triangles also shade 2x2 quads that
// are mostly empty. Real Racing 3 class games draw a far car in a few thousand triangles.
//
// What: the merged meshes are simplified once at load by vertex clustering (a grid of `cell` model units, ~1.085 m
// per unit), kept apart per part ID (vertex colour alpha: paint, wing, carbon, tyre ...) and per facing (6 normal
// buckets, so the two sides of a thin wing and the two-sided twins stay apart). The cluster position is the average of
// the part's vertices in the cell (shared by every facing, so no cracks inside a part), its normal the average per
// facing, its colour the average AO / disc mask. A LODGroup on the car switches by screen height (so the zoomed TV
// camera keeps the full car, as before), with the cell under ~0.6 px at the switch distance at 756p:
//   car_lod (near rivals, the safety car): full mesh to 36 m, then a 3 cm grid (~2x fewer triangles; GameManager
//                                          already swaps to car_far at 52-60 m)
//   car_far (far rivals):                  full mesh to 75 m, a 6 cm grid (~3x fewer) to 170 m, a 12 cm grid (~6x) beyond
// The wheels of a near rival keep spinning and steering at every level (their own simplified meshes on the same pivots).
// A car with a split (damaged) wing keeps its LODs: the split pieces join LOD0 and cull with it (RivalLodsFull). The simplified meshes are
// built once per model and level (cached), shared by every rival, with the same shared material and property block
// (livery, brake glow ...), so GPU instancing still draws all rivals of one level in one call.
using System.Collections.Generic;
using UnityEngine;

public partial class CarModel
{
    // PerfLab "car LOD" A/B switch: false = every rival always draws its full meshes (as before)
    public static bool RivalLodOn = true;
    static readonly List<CarModel> lodCars = new List<CarModel>();
    public static void SetRivalLod(bool on)
    {
        RivalLodOn = on;
        for (int i = lodCars.Count - 1; i >= 0; i--)
        {
            var c = lodCars[i]; if (c == null) { lodCars.RemoveAt(i); continue; }
            if (c.lodGroup != null) c.lodGroup.ForceLOD(on ? -1 : 0);
        }
    }

    // PerfLab "rivals" A/B switch: the rival cars (and the safety car) are not drawn at all
    public static void SetRivalsHidden(bool hide)
    {
        foreach (var c in FindObjectsByType<CarModel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c == null || !c.rival) continue;
            foreach (var r in c.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = hide;
        }
    }

    // The far model (car_far) is drawn in an order set by hand: one order value per level (and part), so every far rival
    // that shows the same mesh is one run, GPU instancing draws it in one call and the far material is set once a frame.
    // Why (Dec 24, measured with the WebGL shooter's GL draw list, Parkside, 21 cars, Low): Unity's own order (a) keeps
    // two meshes of one material apart only by luck. It follows the numbers Unity gives the build's objects: main's
    // build with 8 more script files drew the far rivals as level 1 x2, level 2 x2, level 1 x1, level 2 x11 (4 draws)
    // in place of x3 and x13 (2 draws); (b) cuts a level into one draw per distance band whenever another material
    // sorts between two bands, each with the material and the per-car values sent again (s=1450: level 2 as x2, x6, x3).
    // With the order values the far rivals come after the other solid things, nearest level first.
    // The picture is the same (solid, depth-tested). The near model (car_lod) keeps Unity's order: its levels were
    // never seen mixed, and one of its parts is the same renderer at both levels.
    const int FarOrder = 16;
    static int FarLodOrder(int level, int part) => FarOrder + 8 * level + Mathf.Min(part, 7);

    LODGroup lodGroup; Renderer[] lod0Base; // LOD0's own renderers (the split wing pieces join them while damaged)
    static readonly Dictionary<Mesh, Mesh>[] lodCache = { new Dictionary<Mesh, Mesh>(), new Dictionary<Mesh, Mesh>() };
    const float Tan31 = 0.6009f; // tan(62 degrees / 2): the chase camera's lens, which the distances below are for

    void AddRivalLods()
    {
        if (!merged || rset == null || blockR.Count == 0) return;
        float[] cells = rset.far ? new[] { 0.06f, 0.12f } : new[] { 0.03f };
        float[] dist = rset.far ? new[] { 75f, 170f } : new[] { 36f };
        // below High (phones at ~756p, and the Low / Medium budget): switch at 0.55 x those distances, so each grid cell is
        // ~1 px at its switch instead of ~0.5 px (no visible change at race speed; measured: the near rivals' full meshes
        // were ~70k of a Medium frame's ~370k triangles). The zoomed TV cameras still get the full car (screen-height switch).
        if (WorldBuilder.Gfx < 3) for (int k = 0; k < dist.Length; k++) dist[k] *= 0.55f;
        // Ultra renders up to 2.4 Mpx (RenderScale.UltraBoost), ~1.35x High's pixels across: 1.3x the distances keeps each
        // grid cell the same size on screen as on High
        else if (WorldBuilder.Gfx >= 4) for (int k = 0; k < dist.Length; k++) dist[k] *= 1.3f;
        var levels = new List<Renderer>[cells.Length + 1];
        levels[0] = new List<Renderer>(blockR);
        int baseN = blockR.Count;
        if (rset.far) for (int p = 0; p < baseN; p++) blockR[p].sortingOrder = FarLodOrder(0, p); // the full mesh: the same run as its levels
        for (int k = 0; k < cells.Length; k++)
        {
            levels[k + 1] = new List<Renderer>(baseN);
            for (int p = 0; p < baseN; p++)
            {
                var r0 = blockR[p]; var mf = r0.GetComponent<MeshFilter>();
                var src = mf != null ? mf.sharedMesh : null; if (src == null) continue;
                var cache = lodCache[k];
                if (!cache.TryGetValue(src, out var dm)) { dm = Simplify(src, cells[k]); cache[src] = dm; }
                if (dm == null) { levels[k + 1].Add(r0); continue; } // could not simplify: the full mesh stays at this level
                var go = new GameObject(r0.gameObject.name + "_lod" + (k + 1));
                // a child of the full part: it follows whatever moves or squashes that part (spin, steer, a flat tyre's scale)
                go.transform.SetParent(r0.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = dm;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = rset.mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                if (rset.far) r.sortingOrder = FarLodOrder(k + 1, p);
                levels[k + 1].Add(r); blockR.Add(r);
            }
        }
        lodGroup = gameObject.AddComponent<LODGroup>();
        lodGroup.fadeMode = LODFadeMode.None;
        var lods = new LOD[levels.Length];
        for (int k = 0; k < levels.Length; k++) lods[k] = new LOD(0.5f - 0.1f * k, levels[k].ToArray()); // (placeholder heights, descending; set below from the bounds)
        lodGroup.SetLODs(lods);
        lodGroup.RecalculateBounds();
        // screen height at distance d: size / (2 d tan(fov / 2)), times the LOD bias (Unity scales by it)
        float size = lodGroup.size * Mathf.Max(1e-4f, transform.lossyScale.x), bias = Mathf.Max(0.05f, QualitySettings.lodBias);
        for (int k = 0; k < levels.Length; k++)
        {
            float d = k < dist.Length ? dist[k] : 20000f; // the last level is never culled by the LODGroup (the layer cull distance does that)
            lods[k].screenRelativeTransitionHeight = Mathf.Min(0.99f - 0.01f * k, size * bias / (2f * d * Tan31));
        }
        lodGroup.SetLODs(lods);
        lod0Base = lods[0].renderers;
        lodCars.Add(this);
        if (!RivalLodOn) lodGroup.ForceLOD(0);
    }

    // a wing split off (damage): the pieces (under dmgPiv) join LOD0's renderers, so they cull with the full car and
    // the LODs stay on (the simplified meshes show the intact wing, invisible at 36-75 m+). Before: the car was forced to
    // LOD0 at every distance for the rest of the race (~25k tris + 5 draws per damaged rival). Damage events only.
    void RivalLodsFull(bool full)
    {
        if (lodGroup == null || lod0Base == null) return;
        var lods = lodGroup.GetLODs();
        if (full)
        {
            var list = new List<Renderer>(lod0Base);
            for (int k = 0; k < dmgPiv.Length; k++)
                if (dmgPiv[k] != null) foreach (var r in dmgPiv[k].GetComponentsInChildren<Renderer>(true))
                {
                    if (rset != null && rset.far) r.sortingOrder = FarLodOrder(0, 0); // the far model's split pieces stay in its run
                    if (!list.Contains(r)) list.Add(r);
                }
            lods[0].renderers = list.ToArray();
        }
        else lods[0].renderers = lod0Base;
        lodGroup.SetLODs(lods);
        lodGroup.ForceLOD(RivalLodOn ? -1 : 0);
    }
    void OnDestroy() { lodCars.Remove(this); }

    // vertex clustering, per part ID and facing (see the top of the file). Needs a readable mesh (the merged rival meshes are).
    static readonly Dictionary<long, int> posKey = new Dictionary<long, int>(), vtxKey = new Dictionary<long, int>();
    static Mesh Simplify(Mesh src, float cell)
    {
        if (src == null || !src.isReadable) return null;
        var v = src.vertices; var n = src.normals; var c = src.colors32; var tri = src.triangles; var uv = src.uv;
        bool hasU = uv.Length == v.Length; // UV0.x = rear-wing flap 0..3 (CarModelFlap.cs): the moving pieces and the fixed vertices never share a cluster
        int nv = v.Length; if (nv == 0 || tri.Length == 0 || n.Length != nv || c.Length != nv) return null;
        posKey.Clear(); vtxKey.Clear();
        var pSum = new List<Vector3>(nv / 3); var pCnt = new List<int>(nv / 3);
        var oPos = new List<int>(nv / 2); var oN = new List<Vector3>(nv / 2); var oR = new List<float>(nv / 2); var oG = new List<float>(nv / 2); var oB = new List<float>(nv / 2);
        var oA = new List<byte>(nv / 2); var oCnt = new List<int>(nv / 2);
        var remap = new int[nv]; var oFl = new Dictionary<int, byte>(); var oSl = new List<byte>(nv / 2); bool anySl = false;
        float inv = 1f / cell;
        for (int i = 0; i < nv; i++)
        {
            var p = v[i];
            long qx = Mathf.FloorToInt(p.x * inv) + 2048, qy = Mathf.FloorToInt(p.y * inv) + 2048, qz = Mathf.FloorToInt(p.z * inv) + 2048;
            byte id = c[i].a;
            int fl = hasU ? Mathf.Clamp(Mathf.RoundToInt(uv[i].x), 0, 3) : 0;
            long pk = (((qx & 4095) << 36) | ((qy & 4095) << 24) | ((qz & 4095) << 12) | ((long)fl << 10)) << 8 | id;
            if (!posKey.TryGetValue(pk, out int pi)) { pi = pSum.Count; posKey[pk] = pi; pSum.Add(Vector3.zero); pCnt.Add(0); }
            pSum[pi] += p; pCnt[pi]++;
            var nn = n[i]; float ax = Mathf.Abs(nn.x), ay = Mathf.Abs(nn.y), az = Mathf.Abs(nn.z);
            int dir = ax >= ay && ax >= az ? (nn.x >= 0 ? 0 : 1) : ay >= az ? (nn.y >= 0 ? 2 : 3) : (nn.z >= 0 ? 4 : 5);
            // the sticker slot (UV0.y, CarDecals.cs) keeps its vertices apart too (a copy at the same position: no crack)
            int sl = hasU ? Mathf.Clamp(Mathf.RoundToInt(uv[i].y), 0, 63) : 0;
            long vk = ((long)pi * 8 + dir) * 64 + sl;
            if (!vtxKey.TryGetValue(vk, out int vi))
            {
                vi = oPos.Count; vtxKey[vk] = vi;
                oPos.Add(pi); oN.Add(Vector3.zero); oR.Add(0f); oG.Add(0f); oB.Add(0f); oA.Add(id); oCnt.Add(0); oSl.Add((byte)sl);
                if (sl != 0) anySl = true;
            }
            oN[vi] += nn; oR[vi] += c[i].r; oG[vi] += c[i].g; oB[vi] += c[i].b; oCnt[vi]++; // (B: the back face's AO, CarPaint Cull Off)
            remap[i] = vi;
            if (fl != 0) oFl[vi] = (byte)fl;
        }
        int m = oPos.Count;
        if (m >= 65000 || m >= nv * 0.9f) return null; // no real saving
        var ov = new Vector3[m]; var on = new Vector3[m]; var oc = new Color32[m];
        for (int k = 0; k < m; k++)
        {
            int pi = oPos[k]; ov[k] = pSum[pi] / pCnt[pi];
            var nn = oN[k]; on[k] = nn.sqrMagnitude > 1e-12f ? nn.normalized : Vector3.up;
            float w = 1f / oCnt[k];
            oc[k] = new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(oR[k] * w), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(oG[k] * w), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(oB[k] * w), 0, 255), oA[k]);
        }
        var ot = new List<int>(tri.Length / 2); var seen = new HashSet<long>();
        for (int k = 0; k + 2 < tri.Length; k += 3)
        {
            int a = remap[tri[k]], b = remap[tri[k + 1]], d = remap[tri[k + 2]];
            if (a == b || b == d || a == d) continue;
            // the same three clusters in the same winding once (rotations of one triangle are the same triangle)
            int r0 = a, r1 = b, r2 = d;
            if (r1 < r0 && r1 < r2) { r0 = b; r1 = d; r2 = a; } else if (r2 < r0 && r2 < r1) { r0 = d; r1 = a; r2 = b; }
            long key = ((long)r0 << 32) | ((long)r1 << 16) | (long)r2;
            if (!seen.Add(key)) continue;
            ot.Add(a); ot.Add(b); ot.Add(d);
        }
        if (ot.Count == 0) return null;
        var mesh = new Mesh { name = src.name + "|lod" + cell.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) };
        mesh.vertices = ov; mesh.normals = on; mesh.colors32 = oc;
        if (oFl.Count > 0 || anySl) { var ou = new Vector2[m]; foreach (var kv in oFl) ou[kv.Key].x = kv.Value; for (int k = 0; k < m; k++) ou[k].y = oSl[k]; mesh.uv = ou; }
        mesh.SetTriangles(ot, 0); mesh.RecalculateBounds();
        mesh.UploadMeshData(true); // never split or read again: no CPU copy
        return mesh;
    }
}
