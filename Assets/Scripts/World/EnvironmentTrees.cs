// EnvironmentTrees.cs — tree cards (shared with RealWorld) and the trees as one mesh of alpha-tested cards, wood bands, slope trees. Part of Environment (partial class), moved out of Environment.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;
using static ProcNoise;

public static partial class Environment
{
    public static Material FoliageMaterial()
    {
        var atlas = EnvTex.Foliage();
        if (WorldBuilder.FoliageShader == null) return WorldBuilder.Mat(Color.white, atlas);
        var m = new Material(WorldBuilder.FoliageShader) { mainTexture = atlas };
        m.SetFloat("_Cutoff", 0.5f); m.SetFloat("_ViewSide", 1f); // card crowns: darker seen from their shade side (Foliage.shader)
        var sun = RenderSettings.sun;
        if (sun != null)
        {
            Vector3 to = -sun.transform.forward;
            m.SetVector("_SunDir", new Vector4(to.x, to.y, to.z, 0));
            float k = Mathf.Clamp01((sun.intensity - 0.3f) / 0.8f) * Mathf.Clamp01(to.y * 4f + 0.2f);
            m.SetVector("_Trans", new Vector4(TransCol.x, TransCol.y, TransCol.z, TransCol.w * k)); m.SetFloat("_TransRim", TransRim);
        }
        return m;
    }
    internal static void Card4(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Vector2> uv2, List<Color> col, List<int> tri,
                      Vector3 foot, Vector3 half, float h, EnvTex.Card card, float vFrom, bool flip, Vector3 outward, float sway, float phase, Color footC, Color topC)
    {
        int k = v.Count; var r = EnvTex.CardRect(card); bool crown = vFrom > 0f;
        Vector3 b0 = foot - half, across = half * 2f, up = Vector3.up * h;
        var side = half.normalized;
        Vector3 n0 = (-side * 0.7f + outward * 0.5f + Vector3.up * 0.12f).normalized, n1 = (side * 0.7f + outward * 0.5f + Vector3.up * 0.12f).normalized;
        Vector3 n2 = (side * 0.6f + outward * 0.35f + Vector3.up * 0.75f).normalized, n3 = (-side * 0.6f + outward * 0.35f + Vector3.up * 0.75f).normalized;
        for (int j = 0; j < CardVerts; j++)
        {
            var o = EnvTex.Outline(card, crown, j); float oy = Mathf.Max(o.y, vFrom);
            float a = flip ? 1f - o.x : o.x, t = Mathf.Clamp01((oy - vFrom) / (1f - vFrom)); // across from b0, up from the foot
            v.Add(b0 + across * a + up * t);
            uv.Add(new Vector2(r.x + (r.z - r.x) * o.x, r.y + (r.w - r.y) * oy));
            n.Add((n0 * (1f - a) + n1 * a) * (1f - t) + (n3 * (1f - a) + n2 * a) * t);
            uv2.Add(new Vector2(sway * t, phase));
            col.Add(Color.Lerp(footC, topC, t));
        }
        for (int j = 1; j + 1 < CardVerts; j++) { tri.Add(k); tri.Add(k + j + 1); tri.Add(k + j); }
    }
    // For the readers of the "Trees" meshes (LightBake, RoadShadow): the full card behind the outline at vertices
    // k .. k + CardVerts - 1. c[0..3] = its corners foot-left, foot-right, top-right, top-left (left / right as the atlas
    // cell runs: either side of the tree), a[i] / t[i] = where vertex k + i is on it (0..1 across from c[0], 0..1 up),
    // card = the atlas card. From each vertex's place in its atlas cell and its position, by least squares (Drape lifted
    // every vertex by the ground under it). Load time only. false: not one card (no texture coordinates, a flat card).
    public static bool CardFrame(Vector3[] v, Vector2[] uv, int k, Vector3[] c, float[] a, float[] t, out EnvTex.Card card)
    {
        card = EnvTex.Card.Broadleaf;
        if (uv == null || k + CardVerts > uv.Length || k + CardVerts > v.Length) return false;
        Vector2 mid = Vector2.zero; for (int i = 0; i < CardVerts; i++) mid += uv[k + i];
        card = EnvTex.CardAt(mid / CardVerts); var r = EnvTex.CardRect(card);
        float tmin = 1f;
        for (int i = 0; i < CardVerts; i++)
        {
            a[i] = (uv[k + i].x - r.x) / (r.z - r.x); t[i] = (uv[k + i].y - r.y) / (r.w - r.y); tmin = Mathf.Min(tmin, t[i]);
        }
        // the card's foot is the cell's foot, or CrownFrom up for the crown alone (scrub: its outline starts there)
        float t0 = tmin > EnvTex.CrownFrom - 0.01f ? EnvTex.CrownFrom : 0f;
        for (int i = 0; i < CardVerts; i++) t[i] = (t[i] - t0) / (1f - t0);
        // p = o + a ex + t ey (least squares: 3 x 3 normal equations, one solve for x, y, z)
        double s1 = CardVerts, sa = 0, st = 0, saa = 0, sat = 0, stt = 0; Vector3 sp = Vector3.zero, spa = Vector3.zero, spt = Vector3.zero;
        for (int i = 0; i < CardVerts; i++)
        {
            double ai = a[i], ti = t[i]; var p = v[k + i] - v[k]; // (relative to the first: float precision far out)
            sa += ai; st += ti; saa += ai * ai; sat += ai * ti; stt += ti * ti; sp += p; spa += p * (float)ai; spt += p * (float)ti;
        }
        double det = s1 * (saa * stt - sat * sat) - sa * (sa * stt - sat * st) + st * (sa * sat - saa * st);
        if (System.Math.Abs(det) < 1e-9) return false;
        // inverse of the symmetric [[s1 sa st] [sa saa sat] [st sat stt]]
        double i00 = (saa * stt - sat * sat) / det, i01 = (st * sat - sa * stt) / det, i02 = (sa * sat - st * saa) / det;
        double i11 = (s1 * stt - st * st) / det, i12 = (st * sa - s1 * sat) / det, i22 = (s1 * saa - sa * sa) / det;
        Vector3 o = sp * (float)i00 + spa * (float)i01 + spt * (float)i02, ex = sp * (float)i01 + spa * (float)i11 + spt * (float)i12, ey = sp * (float)i02 + spa * (float)i12 + spt * (float)i22;
        o += v[k]; c[0] = o; c[1] = o + ex; c[2] = o + ex + ey; c[3] = o + ey;
        return true;
    }
    static Color LeafTint(Color leafLin, EnvTex.Card card, System.Random rnd, float shade)
    {
        var painted = FixedTintRef ? default : EnvTex.CardLeaf[(int)card]; if (painted.g <= 0f) painted = new Color(0.1f, 0.2f, 0.1f);
        float sh = (0.86f + (float)rnd.NextDouble() * 0.28f) * shade, h = (float)rnd.NextDouble(), kr = 1, kg = 1, kb = 1;
        if (h < 0.2f) { kr = 1.14f; kg = 0.97f; kb = 0.78f; }               // olive
        else if (h < 0.38f) { kr = 1.2f; kg = 1.1f; kb = 0.72f; }           // yellow-green
        else if (h < 0.55f) { kr = 0.8f; kg = 0.86f; kb = 1.0f; }           // dark blue-green
        return new Color(Mathf.Clamp(leafLin.r / painted.r, 0.5f, 1.9f) * sh * kr, Mathf.Clamp(leafLin.g / painted.g, 0.5f, 1.9f) * sh * kg,
                         Mathf.Clamp(leafLin.b / painted.b, 0.5f, 1.9f) * sh * kb, 1f);
    }
    // One tree: "cards" crossed cards round one foot (2 far away and on Low, 3 near). Broad-leaf trees are a mix of round
    // park trees, spreading oaks and poplars (Cur.poplar); the cards of one tree alternate between two crown cards and
    // are mirrored at random, so the crown's outline changes as the view goes round it. The first card is always the
    // tree's own, unmirrored (RoadShadow reads the tree's kind from it).
    public static void EmitTree(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Vector2> uv2, List<Color> col, List<int> tri,
                                Vector3 foot, TreeKind kind, float sz, Color leafLin, System.Random rnd, int cards)
    {
        float rot = (float)rnd.NextDouble() * 6.28f, phase = (float)rnd.NextDouble() * 6.28f, wsz = sz > 1.2f ? 1.2f + (sz - 1.2f) * 0.6f : sz;
        float w, h, vFrom = 0f, sway; EnvTex.Card a, b;
        switch (kind)
        {
            case TreeKind.Spruce: w = 7.2f * sz; h = 15f * sz; sway = 0.45f; a = b = EnvTex.Card.Spruce; break;
            case TreeKind.Pine: w = 9.5f * sz; h = 9.6f * sz; sway = 0.6f; a = b = EnvTex.Card.Pine; break;
            case TreeKind.Palm: w = 8.4f * sz; h = 9.4f * sz; sway = 1.2f; a = b = EnvTex.Card.Palm; break;
            case TreeKind.Scrub: w = 3.8f * sz; h = 2.2f * sz; vFrom = EnvTex.CrownFrom; sway = 0.25f; foot += Vector3.down * 0.2f; a = b = EnvTex.Card.Oak; break;
            default:
            {
                float r = (float)rnd.NextDouble();
                if (r < Cur.poplar) { w = 4.4f * wsz; h = 12.5f * sz; sway = 0.7f; a = b = EnvTex.Card.Poplar; }
                else if (r < Cur.poplar + 0.35f) { w = 10.6f * wsz; h = 9.2f * sz; sway = 0.7f; a = EnvTex.Card.Oak; b = EnvTex.Card.Broadleaf; }
                else { w = 8.8f * wsz; h = 10f * sz; sway = 0.8f; a = EnvTex.Card.Broadleaf; b = EnvTex.Card.Oak; }
                break;
            }
        }
        Color top = LeafTint(leafLin, a, rnd, 1f), low = top * 0.72f; low.a = 1f; // the foot in the crown's own shade
        // which of the species' shapes (EnvTex.Variant): by the foot's position, not the random stream (placement stays
        // as it was); each crossed card the next shape, so a tree is not one silhouette three times
        uint hv = (uint)Mathf.FloorToInt(foot.x * 2f) * 73856093u ^ (uint)Mathf.FloorToInt(foot.z * 2f) * 19349663u;
        hv ^= hv >> 13; hv *= 0x5bd1e995u; hv ^= hv >> 15;
        for (int c = 0; c < cards; c++)
        {
            float ang = rot + c * Mathf.PI / cards + (c == 0 ? 0f : ((float)rnd.NextDouble() - 0.5f) * 0.35f);
            var card = (c & 1) == 1 ? b : a;
            float ww = w * (c == 0 ? 1f : 0.88f + 0.24f * (float)rnd.NextDouble()) * (card == a ? 1f : 0.95f), hh = h * (c == 0 ? 1f : 0.94f + 0.1f * (float)rnd.NextDouble());
            var half = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * (ww * 0.5f);
            Card4(v, n, uv, uv2, col, tri, foot, half, hh, EnvTex.Variant(card, hv + (uint)c), vFrom, c > 0 && rnd.NextDouble() < 0.5, Vector3.zero, sway, phase, low, top);
        }
    }
    // One card of a forest edge band (EnvTex.Card.Grove / Grove2): a strip of mixed crowns over a dense understorey,
    // standing a few rows behind the first trees and facing out of the wood, so the woods read as deep, layered forest
    // with a sunlit or shaded edge, instead of a raised green mass. along / outward: unit vectors along the edge and
    // out of the wood.
    public static void EmitBand(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Vector2> uv2, List<Color> col, List<int> tri,
                                Vector3 foot, Vector3 along, Vector3 outward, float w, float h, Color leafLin, System.Random rnd)
    {
        var card = rnd.NextDouble() < 0.5 ? EnvTex.Card.Grove : EnvTex.Card.Grove2;
        Color top = LeafTint(leafLin, card, rnd, 0.92f), low = top * 0.6f; low.a = 1f;
        Card4(v, n, uv, uv2, col, tri, foot, along * (w * 0.5f), h, card, 0f, rnd.NextDouble() < 0.5, outward, 0.22f, (float)rnd.NextDouble() * 6.28f, low, top);
    }

    // ================================================================ trees: one mesh of alpha-tested cards
    // Every tree is two (Low) or three crossed upright cards cut from one atlas (EnvTex.Foliage: spruce, broad-leaf,
    // umbrella pine, palm; scrub is the broad-leaf crown alone, squat). The trunk is painted into the card, so the
    // trunk mesh is gone: thousands of trees are one draw call. The normals are bent outwards from the tree's axis
    // and upwards, so the bake lights the crowns like rounded volumes (sun side bright, the far side and the foot in
    // shade). uv2 = (sway weight, phase) for the breeze in Foliage.shader (Medium/High).
    struct ModelPend { public Vector3 foot; public float edge, sz; public TreeKind kind; public Color leaf; public int cards; }
    public static void Trees(Track t, Transform root, float ext)
    {
        var e = Cur; var bb = t.Bounds();
        if (e.tree == TreeKind.None || RealWorld.HasVegetation) return; // (real woods and trees: RealWorld.cs)
        float dens = t.def != null ? (float)t.def.forest : 0.3f;
        var rnd = new System.Random(7); int placed = 0, tries = 0;
        int want = Mathf.Clamp((int)((t.length * 0.4f * dens + ext / 6) * e.treeMul), 120, 2500);
        bool low = WorldBuilder.Gfx <= 1;
        if (low) want = want * 3 / 5; // Low: fewer trees
        float near = e.treeNear + (t.def != null ? (float)t.def.barrier : 0), far = e.treeFar;
        EnvTex.Foliage();
        var v = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>();
        var tri = new List<int>(); var col = new List<Color>();
        // real tree models near the track (ModelLib.cs): collected here, nearest first, the rest stay cards
        bool mdl = e.realModels && ModelLib.Begin(WorldBuilder.Gfx);
        var pend = mdl ? new List<ModelPend>() : null; float wall = (float)(t.width / 2 + (t.def != null ? t.def.barrier : 1.4));
        while (placed < want && tries++ < want * 40)
        {
            double x = bb.minX - far * 0.6 + rnd.NextDouble() * (bb.maxX - bb.minX + far * 1.2), y = bb.minY - far * 0.6 + rnd.NextDouble() * (bb.maxY - bb.minY + far * 1.2);
            float fx = (float)x, fz = (float)y;
            if (WorldBuilder.Pad.Contains(new Vector2(fx, fz)) || Waterfront.InWater(fx, fz) || Trackside.Blocked(fx, fz, 5f) || Taken(fx, fz, 4f) || MapEdits.Removed(fx, fz)) continue;
            if (e.clump > 0 && Fbm(fx / 170f, fz / 170f, 71) < e.clump) continue; // copses with open land between
            if (e.canopy > 0)
            {
                // woods: rows of trees along the edge and a little way in (the band below stands for the rest); thinner in the open
                float cn = Canopy(fx, fz);
                if (cn > 0.75f || (cn < 0.02f && Clear(fx, fz) > e.canopyAt + 18f && rnd.NextDouble() > 0.22)) continue;
            }
            double dist2 = t.Nearest(x, y).dist;
            if (dist2 < near || dist2 > far) continue;
            bool second = e.tree2 != TreeKind.None && rnd.NextDouble() < e.tree2Share;
            var kind = second ? e.tree2 : e.tree;
            float sz = (0.7f + (float)rnd.NextDouble() * 0.8f) * e.treeSize;
            if (kind != TreeKind.Scrub && dist2 < near + 14) sz = Mathf.Min(sz, 1.25f * Mathf.Max(1f, e.treeSize * 0.75f)); // no giant right at the fence
            // (heights relative to the circuit's height field: WorldBuilder.Drape lifts the mesh onto it)
            var foot = new Vector3(fx, Lift(fx, fz) - 0.35f, fz);
            int cards = low || dist2 > 300 ? 2 : 3; // far trees: two cards (LOD by distance)
            if (mdl && kind == TreeKind.Broadleaf && dist2 - wall < ModelLib.Reach)
            {
                pend.Add(new ModelPend { foot = foot, edge = (float)dist2 - wall, kind = kind, sz = sz, leaf = (second ? e.leaf2 : e.leaf).linear, cards = cards });
                placed++; continue;
            }
            EmitTree(v, nrm, uv, uv2, col, tri, foot, kind, sz, (second ? e.leaf2 : e.leaf).linear, rnd, cards);
            placed++;
        }
        if (mdl)
        {
            pend.Sort((ma, mb) => ma.edge.CompareTo(mb.edge));
            foreach (var mp in pend)
            {
                var fin = mp.foot + Vector3.up * WorldBuilder.H(mp.foot.x, mp.foot.z); // (models are made at their final height: Drape leaves them alone)
                if (!ModelLib.TryTree(fin, mp.edge, mp.leaf, rnd)) EmitTree(v, nrm, uv, uv2, col, tri, mp.foot, mp.kind, mp.sz, mp.leaf, rnd, mp.cards);
            }
            ModelLib.PlaceProps(t);
            ModelLib.Flush(root);
        }
        EditTrees(v, nrm, uv, uv2, col, tri); // Adi's extra trees and the auto fill's (MapEdits)
        if (e.canopy > 0) WoodBands(t, bb, near, far, v, nrm, uv, uv2, col, tri, rnd);
        if (e.canopy > 0 && e.slopeTrees > 0) SlopeTrees(bb, low, v, nrm, uv, uv2, col, tri);
        if (tri.Count == 0) return;
        // (named "Trees" as before: WorldBuilder.Drape lays them onto the circuit's height field and keeps these normals)
        var fm = FoliageMaterial();
        var treesGo = WorldBuilder.MeshObj("Trees", v, uv, tri, fm, true, uv2); treesGo.transform.SetParent(root);
        var mesh = treesGo.GetComponent<MeshFilter>().sharedMesh; mesh.SetNormals(nrm);
        BakeTint.Add(mesh, col.ToArray());
    }
    // Adi's extra trees (MapEdits.Cur.trees) and the auto fill's (MapEdits.Auto, Tools/Scenery) on a circuit without real
    // map data (with it, MapEdits.Apply puts them into the map's own tree list). The species follow the circuit (under
    // 5 m: a bush); auto trees keep off the trackside buildings, the water, the remove areas and claimed ground. Own
    // random stream (the trees above are placed as before); same mesh and draw call.
    static void EditTrees(List<Vector3> v, List<Vector3> nrm, List<Vector2> uv, List<Vector2> uv2, List<Color> col, List<int> tri)
    {
        if (RealWorld.Active) return;
        var e = Cur; var hand = MapEdits.Cur; var au = MapEdits.Auto;
        int nh = hand != null ? hand.trees.Count : 0, n = nh + (au != null ? au.trees.Count : 0);
        if (n == 0) return;
        var rnd = new System.Random(37); int cards = WorldBuilder.Gfx <= 1 ? 2 : 3;
        for (int i = 0; i < n; i++)
        {
            bool auto = i >= nh; var tr = auto ? au.trees[i - nh] : hand.trees[i];
            if (auto && cards == 2 && (i & 1) == 1) continue; // (Low: half the auto trees)
            if (auto && (MapEdits.Removed(tr.x, tr.z) || Waterfront.InWater(tr.x, tr.z) || Trackside.Blocked(tr.x, tr.z, 3f) || Taken(tr.x, tr.z, 1.5f))) continue;
            float h = Mathf.Clamp(tr.h, 2f, 40f);
            bool second = e.tree2 != TreeKind.None && e.tree2 != TreeKind.Scrub && Hash(Mathf.RoundToInt(tr.x), Mathf.RoundToInt(tr.z), 61) < e.tree2Share;
            var kind = second ? e.tree2 : e.tree;
            if (kind == TreeKind.Scrub || kind == TreeKind.None) kind = e.tree2 != TreeKind.None && e.tree2 != TreeKind.Scrub ? e.tree2 : TreeKind.Broadleaf;
            if (h < 5f) kind = TreeKind.Scrub;
            float nominal = kind == TreeKind.Spruce ? 15f : kind == TreeKind.Pine ? 9.6f : kind == TreeKind.Palm ? 9.4f : kind == TreeKind.Scrub ? 2.2f : 10f;
            var foot = new Vector3(tr.x, Lift(tr.x, tr.z) - 0.35f, tr.z); // (WorldBuilder.Drape lays it onto the height field)
            EmitTree(v, nrm, uv, uv2, col, tri, foot, kind, Mathf.Clamp(h / nominal, 0.4f, 2.5f), (second ? e.leaf2 : e.leaf).linear, rnd, cards);
        }
    }
    // the woods' edge: on an 8 m lattice, the wooded points (Canopy > 0.5) next to open land get a forest-edge band
    // card a few metres in, turned along the edge and facing out of the wood; a second, taller row further in near the
    // track for depth. The cards overlap about twice, so the band reads as one ragged wall of foliage.
    static void WoodBands(Track t, (double minX, double minY, double maxX, double maxY) bb, float near, float far, List<Vector3> v, List<Vector3> nrm, List<Vector2> uv, List<Vector2> uv2, List<Color> col, List<int> tri, System.Random rnd)
    {
        var e = Cur; const float S = 8f; bool low = WorldBuilder.Gfx <= 1;
        float x0 = (float)bb.minX - far, z0 = (float)bb.minY - far;
        int nx = Mathf.CeilToInt(((float)bb.maxX + far - x0) / S) + 1, nz = Mathf.CeilToInt(((float)bb.maxY + far - z0) / S) + 1;
        var inW = new bool[nx * nz];
        for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
        {
            float x = x0 + i * S, z = z0 + j * S;
            if (Clear(x, z) > far + 30f) continue;
            inW[j * nx + i] = Canopy(x, z) > 0.5f;
        }
        int count = 0, cap = low ? 1500 : 3000;
        for (int j = 1; j < nz - 1 && count < cap; j++) for (int i = 1; i < nx - 1 && count < cap; i++)
        {
            int k = j * nx + i; if (!inW[k]) continue;
            int open = (inW[k - 1] ? 0 : 1) + (inW[k + 1] ? 0 : 1) + (inW[k - nx] ? 0 : 1) + (inW[k + nx] ? 0 : 1);
            if (open == 0) continue;
            float x = x0 + i * S + ((float)rnd.NextDouble() - 0.5f) * S * 0.5f, z = z0 + j * S + ((float)rnd.NextDouble() - 0.5f) * S * 0.5f;
            // out of the wood: down the canopy's slope
            float gx = Canopy(x + 4f, z) - Canopy(x - 4f, z), gz = Canopy(x, z + 4f) - Canopy(x, z - 4f);
            var outward = new Vector3(-gx, 0, -gz); if (outward.sqrMagnitude < 1e-6f) outward = new Vector3((inW[k - 1] ? 0 : -1) + (inW[k + 1] ? 0 : 1), 0, (inW[k - nx] ? 0 : -1) + (inW[k + nx] ? 0 : 1));
            if (outward.sqrMagnitude < 1e-6f) continue;
            outward.Normalize(); var along = new Vector3(-outward.z, 0, outward.x);
            double d = t.Nearest(x, z).dist; if (d < near + 6 || d > far * 1.15f) continue;
            if (WorldBuilder.Pad.Contains(new Vector2(x, z)) || Waterfront.InWater(x, z) || Trackside.Blocked(x, z, 6f) || Taken(x, z, 8f)) continue;
            var lc = Color.Lerp(e.leaf, e.leaf2, e.tree2Share * Noise(x / 60f, z / 60f, 95)).linear;
            for (int row = 0; row < (d < 260 && !low ? 2 : 1); row++)
            {
                var p = new Vector3(x, 0, z) - outward * (5f + row * 16f);
                p.y = Lift(p.x, p.z) - 0.5f;
                float h = e.canopy * (0.95f + 0.3f * (float)rnd.NextDouble()) * (row == 0 ? 1f : 1.18f), w = S * 2.3f * (0.9f + 0.25f * (float)rnd.NextDouble());
                EmitBand(v, nrm, uv, uv2, col, tri, p, along, outward, w, h, lc, rnd);
                count++;
            }
        }
    }

    // The hillsides inside the woods (gap list item 18: Greenwood's near hills read as smooth bare slopes behind the barrier):
    // crowns standing out of the canopy where the land rises, so the slope has a broken, treed outline and texture
    // instead of a painted one. Two cards each (no sway), sunk by a third of their height into the ground (only the upper
    // crown shows above the canopy-textured terrain: fewer pixels than a whole tree), denser low on the slope near the
    // track where they are seen. Same mesh and draw call as the other trees; own random stream (the trees above are
    // placed exactly as before).
    static void SlopeTrees((double minX, double minY, double maxX, double maxY) bb, bool low, List<Vector3> v, List<Vector3> nrm, List<Vector2> uv, List<Vector2> uv2, List<Color> col, List<int> tri)
    {
        var e = Cur; var rnd = new System.Random(29);
        int want = low ? e.slopeTrees / 2 : e.slopeTrees, placed = 0, tries = 0;
        float reach = 520f;
        while (placed < want && tries++ < want * 30)
        {
            float x = (float)(bb.minX - reach + rnd.NextDouble() * (bb.maxX - bb.minX + 2 * reach));
            float z = (float)(bb.minY - reach + rnd.NextDouble() * (bb.maxY - bb.minY + 2 * reach));
            float d = Clear(x, z);
            if (d < e.canopyAt + 14f || d > reach) continue;
            if (Canopy(x, z) < 0.6f) continue;
            // on rising land: the environment's own relief, or the circuit's hillside (the uphill esses: the height field)
            float lift = Lift(x, z);
            if (lift < 4f)
            {
                float g = (Mathf.Abs(GroundY(x + 8f, z) - GroundY(x - 8f, z)) + Mathf.Abs(GroundY(x, z + 8f) - GroundY(x, z - 8f))) / 16f;
                if (g < 0.06f) continue;
            }
            // denser near the track (seen large) than far up the hill
            if (rnd.NextDouble() > 1.15f - d / reach) continue;
            if (Waterfront.InWater(x, z) || Trackside.Blocked(x, z, 6f) || Taken(x, z, 10f)) continue;
            bool second = e.tree2 != TreeKind.None && rnd.NextDouble() < e.tree2Share * 1.5f;
            var kind = second ? e.tree2 : e.tree;
            float sz = (0.95f + (float)rnd.NextDouble() * 0.6f) * e.treeSize, hh = kind == TreeKind.Spruce ? 15f * sz : 10f * sz;
            var foot = new Vector3(x, lift - 0.33f * hh, z);
            var leaf = Color.Lerp(e.leaf, e.leaf2, second ? 1f : 0.15f * (float)rnd.NextDouble()).linear * 0.85f; leaf.a = 1f;
            EmitTree(v, nrm, uv, uv2, col, tri, foot, kind, sz, leaf, rnd, 2);
            placed++;
        }
    }
}
