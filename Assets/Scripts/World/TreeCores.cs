// TreeCores.cs — the solid middle of every tree card, drawn first so the GPU can skip what stands behind a tree.
//
// Why: a tree card is alpha-tested (Foliage.shader: discard and alpha to coverage). Such a pixel can only be known to
// cover what is behind it after its leaf shader has run, so a GPU can neither write its depth early nor (Mali) kill
// the layers behind it with forward pixel kill: in a wood, every row of trees, every forest-edge band and the ground
// behind them is shaded, and the cards' pixels were the biggest single cost of the forest circuits (Monza's woods ~7
// screens of card pixels at one spot, Spa ~2.4).
// What: one opaque six-cornered polygon per card, inside the leaves that are solid on every mip level it is drawn with
// (EnvTex.Core: Tools/Trees/cores.py, Resources/Textures/treecores.bytes; forest-edge bands ~48% of their leaves,
// single trees 10-35%, palms none). TreeCore.shader draws them in the opaque queue: depth and the crowns' shade
// colour, nothing else (no texture). The alpha-tested cards follow as before; behind a core their pixels fail the
// depth test before any shading. The card's own leaves are drawn over its core (the core sits 1.5% of its distance
// further back along the view ray), so the picture is the card's: only a sample left uncovered by a pinhole in the
// middle of a crown shows the shade colour instead of the farther trees.
// A core is drawn only while the GPU reads the atlas's mips 0 to 4 for its card (TreeCore.shader works that out per
// card from its size on screen); farther, the card is too small to hide much. Up close (mip 0) a core keeps clear of
// every gap in the leaves, so a near tree still shows what is behind it through its gaps.
// Built once per circuit from the finished "Trees" meshes (after the light bake and the road shadows, which read
// those meshes; before the sector split and static batching): a "TreeCores" mesh beside each, in the same LODGroup, so
// it is culled with its trees. A card too far from the track ever to be drawn with a core (its size on screen from
// any trackside camera stays under the gate) gets none. Vertex: position (float), the card's centre and sway phase
// (float: every corner of a card gets bit-identical gate inputs), its sway weight, normal and size (half): 40 bytes.
// Cost: 6 vertices / 4 triangles per card that has a core, one more (depth + flat colour) draw per batch; nothing per
// frame on the CPU.
// Off: without the file, for the painted cards, without Foliage.shader (old phones), or with the shot param cores=0.
using System.Collections.Generic;
using System.Runtime.InteropServices;
using FormulaSim;
using UnityEngine;
using UnityEngine.Rendering;

public static class TreeCores
{
    public static Shader Shader;   // (EnvSurface keeps its level in step with the cards': sway on Medium / High)
    public static bool Show;       // shot param cores=show: the cores drawn on top in magenta (where and when they are drawn)
    public static int Cards, Made, Far; // last build: cards seen, cores made, cards too far from the track for one
    const float MostTpp = 11f;     // TreeCore.shader _Gate.y: no core beyond this many texels per pixel (mip ~4)

    [StructLayout(LayoutKind.Sequential)]
    struct CoreVert
    {
        public Vector3 p;              // POSITION: the corner (world)
        public Vector4 card;           // TEXCOORD0: the card's centre (world), sway phase
        public ushort sw, pad;         // TEXCOORD2 (half2): sway weight here, -
        public ushort fx, fz, wa, wu;  // TEXCOORD3 (half4): the card's normal x, z; metres per atlas cell across, up
    }
    static readonly VertexAttributeDescriptor[] Layout =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float16, 2),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float16, 4),
    };

    static readonly List<CoreVert> verts = new List<CoreVert>();
    static readonly List<Vector2> uv2In = new List<Vector2>();
    static readonly List<int> tri = new List<int>();
    static readonly List<MeshFilter> found = new List<MeshFilter>();

    public static void Build(Track t, GameObject root)
    {
        Cards = Made = Far = 0;
        if (WorldBuilder.FoliageShader == null || !EnvTex.HasAnyCore) return;
        if (Shader == null) Shader = Resources.Load<Shader>("TreeCore");
        if (Shader == null || !Shader.isSupported) return;
        found.Clear();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true)) if (mf.name == "Trees" && mf.sharedMesh != null && mf.sharedMesh.isReadable) found.Add(mf);
        if (found.Count == 0) return;
        // how far from the track a card can be and still get a core: the gate's texels per pixel along its smaller
        // side, seen square-on through a 35-degree zoom (the TV cams) on this screen (at least 1080 rows), plus 60 m
        // for cameras off the track (TV cams, the pit lane)
        float focalPx = Mathf.Max(Mathf.Min(Screen.width, Screen.height), 1080) * 0.5f / Mathf.Tan(17.5f * Mathf.Deg2Rad);
        float reachPerM = MostTpp * focalPx / 512f; // (texels per pixel = 512 x distance / (metres per cell x focal px))
        TrackField(t, found);
        Material mat = null; Color litSum = Color.black; float litN = 0f;
        var c = new Vector3[4]; var a = new float[Environment.CardVerts]; var tt = new float[Environment.CardVerts];
        foreach (var mf in found)
        {
            var mesh = mf.sharedMesh; var l2w = mf.transform.localToWorldMatrix;
            var v = mesh.vertices; var uv = mesh.uv; mesh.GetUVs(2, uv2In); var col = mesh.colors;
            if (uv == null || uv.Length != v.Length || uv2In.Count != v.Length || v.Length % Environment.CardVerts != 0) continue;
            for (int i = 0; i < v.Length; i++) v[i] = l2w.MultiplyPoint3x4(v[i]);
            if (col != null && col.Length == v.Length) for (int i = 0; i < col.Length; i += 7) { litSum += col[i]; litN++; }
            verts.Clear(); tri.Clear();
            for (int k = 0; k < v.Length; k += Environment.CardVerts)
            {
                Cards++;
                if (!Environment.CardFrame(v, uv, k, c, a, tt, out var cd)) continue;
                // the crown alone (scrub: Environment.EmitTree from EnvTex.CrownFrom up)? as CardFrame tells it
                var r = EnvTex.CardRect(cd); float tmin = 1f;
                for (int i = 0; i < Environment.CardVerts; i++) tmin = Mathf.Min(tmin, (uv[k + i].y - r.y) / (r.w - r.y));
                bool crown = tmin > EnvTex.CrownFrom - 0.01f; float t0 = crown ? EnvTex.CrownFrom : 0f;
                if (!EnvTex.HasCore(cd, crown)) continue;
                Vector3 ex = c[1] - c[0], ey = c[3] - c[0];
                var hx = new Vector3(ex.x, 0f, ex.z); float wAcross = hx.magnitude; if (wAcross < 0.05f) continue;
                hx /= wAcross;
                float mAcross = ex.magnitude, mUp = ey.magnitude / (1f - t0); // metres per atlas cell across, up
                var centre = c[0] + ex * 0.5f + ey * 0.5f;
                if (TrackDist(centre) - 60f > reachPerM * Mathf.Min(mAcross, mUp)) { Far++; continue; }
                // the card's sway weight at its top (uv2.x = weight x height up the card) and its phase
                float swT = 0f, best = 0f; for (int i = 0; i < Environment.CardVerts; i++) if (tt[i] > best) { best = tt[i]; swT = uv2In[k + i].x / tt[i]; }
                var cv = new CoreVert
                {
                    card = new Vector4(centre.x, centre.y, centre.z, uv2In[k].y),
                    fx = Mathf.FloatToHalf(hx.z), fz = Mathf.FloatToHalf(-hx.x), wa = Mathf.FloatToHalf(mAcross), wu = Mathf.FloatToHalf(mUp),
                };
                int b = verts.Count;
                for (int j = 0; j < EnvTex.CoreVerts; j++)
                {
                    var p = EnvTex.Core(cd, crown, j); float tc = (p.y - t0) / (1f - t0);
                    cv.p = c[0] + ex * p.x + ey * tc; cv.sw = Mathf.FloatToHalf(swT * tc);
                    verts.Add(cv);
                }
                // left-foot, right-foot, right-mid, right-top, left-top, left-mid: two trapezoids, two triangles each
                tri.Add(b); tri.Add(b + 1); tri.Add(b + 2); tri.Add(b); tri.Add(b + 2); tri.Add(b + 5);
                tri.Add(b + 5); tri.Add(b + 2); tri.Add(b + 3); tri.Add(b + 5); tri.Add(b + 3); tri.Add(b + 4);
                Made++;
            }
            if (tri.Count == 0) continue;
            if (mat == null) mat = new Material(Shader) { name = "TreeCores" };
            var cm = new Mesh { name = "TreeCores" };
            cm.SetVertexBufferParams(verts.Count, Layout);
            cm.SetVertexBufferData(verts, 0, 0, verts.Count);
            cm.indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            cm.SetTriangles(tri, 0, true);
            var go = new GameObject("TreeCores");
            go.transform.SetParent(mf.transform.parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); // (world-space vertices; a parent is never scaled here)
            go.AddComponent<MeshFilter>().sharedMesh = cm;
            var cr = go.AddComponent<MeshRenderer>(); cr.sharedMaterial = mat;
            cr.shadowCastingMode = ShadowCastingMode.Off; cr.receiveShadows = false;
            cr.lightProbeUsage = LightProbeUsage.Off; cr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            JoinLod(mf.GetComponent<Renderer>(), cr);
        }
        verts.Clear(); tri.Clear(); uv2In.Clear(); found.Clear(); field = null;
        Debug.Log("[TreeCores] cards " + Cards + ", cores " + Made + ", too far for one " + Far); // (once per circuit)
        if (mat == null) return;
        // the colour under a pinhole: the crowns' own shade (their mean baked light x the leaves' mean colour, darker
        // inside), graded and fogged as the cards are
        var lit = litN > 0f ? litSum * (2f / litN) : Color.white; var leaf = Color.black;
        for (int k = 0; k < EnvTex.CardCount; k++) leaf += EnvTex.CardLeaf[k];
        leaf *= 1f / EnvTex.CardCount;
        var shade = new Color(lit.r * leaf.r * 0.55f, lit.g * leaf.g * 0.55f, lit.b * leaf.b * 0.55f, 1f);
        var fm = WorldBuilder.FoliageShader != null ? FindFoliageMat(root) : null;
        if (fm != null && fm.HasProperty("_Wind")) mat.SetVector("_Wind", fm.GetVector("_Wind"));
        mat.SetColor("_CoreCol", Grade.Apply(shade.gamma));
        mat.SetColor("_CoreFog", Grade.Apply(RenderSettings.fogColor));
        var g = mat.GetVector("_Gate"); g.y = MostTpp;
        if (Show)
        {
            // debug: on top, in magenta, pulled a little towards the camera
            mat.renderQueue = 3500; mat.SetColor("_CoreCol", new Color(1f, 0f, 1f, 1f)); mat.SetColor("_CoreFog", new Color(1f, 0f, 1f, 1f));
            g.z = -0.01f;
        }
        mat.SetVector("_Gate", g);
    }

    // distance (m) to the track's centreline on a 16 m grid over the trees and the track: two chamfer passes from
    // the cells the centreline crosses (within ~8% + one cell; only used to leave out cards far beyond the gate)
    const float Cell = 16f;
    static float[] field; static int fw, fh; static float fx0, fz0;
    static void TrackField(Track t, List<MeshFilter> meshes)
    {
        field = null;
        if (t == null || t.pts == null || t.N == 0) return;
        var bb = new Bounds((float)t.pts[0].x * Vector3.right + (float)t.pts[0].y * Vector3.forward, Vector3.zero);
        for (int i = 0; i < t.N; i += 8) bb.Encapsulate(new Vector3((float)t.pts[i].x, 0f, (float)t.pts[i].y));
        foreach (var mf in meshes) { var rb = mf.GetComponent<Renderer>(); if (rb != null) bb.Encapsulate(rb.bounds); }
        fx0 = bb.min.x - Cell; fz0 = bb.min.z - Cell;
        fw = Mathf.CeilToInt(bb.size.x / Cell) + 3; fh = Mathf.CeilToInt(bb.size.z / Cell) + 3;
        if ((long)fw * fh > 4000000L) return; // (no circuit is that big: then every card keeps its core)
        var f = new float[fw * fh];
        for (int i = 0; i < f.Length; i++) f[i] = 1e9f;
        for (int i = 0; i < t.N; i++)
        {
            int x = (int)(((float)t.pts[i].x - fx0) / Cell), z = (int)(((float)t.pts[i].y - fz0) / Cell);
            if (x >= 0 && x < fw && z >= 0 && z < fh) f[z * fw + x] = 0f;
        }
        const float D1 = Cell, D2 = Cell * 1.41421356f;
        for (int z = 0; z < fh; z++) for (int x = 0; x < fw; x++)
        {
            int i = z * fw + x; float d = f[i];
            if (x > 0) d = Mathf.Min(d, f[i - 1] + D1);
            if (z > 0) { d = Mathf.Min(d, f[i - fw] + D1); if (x > 0) d = Mathf.Min(d, f[i - fw - 1] + D2); if (x < fw - 1) d = Mathf.Min(d, f[i - fw + 1] + D2); }
            f[i] = d;
        }
        for (int z = fh - 1; z >= 0; z--) for (int x = fw - 1; x >= 0; x--)
        {
            int i = z * fw + x; float d = f[i];
            if (x < fw - 1) d = Mathf.Min(d, f[i + 1] + D1);
            if (z < fh - 1) { d = Mathf.Min(d, f[i + fw] + D1); if (x < fw - 1) d = Mathf.Min(d, f[i + fw + 1] + D2); if (x > 0) d = Mathf.Min(d, f[i + fw - 1] + D2); }
            f[i] = d;
        }
        field = f;
    }
    // (an underestimate: the chamfer's ~8% over, and the cell)
    static float TrackDist(Vector3 p)
    {
        if (field == null) return 0f;
        int x = (int)((p.x - fx0) / Cell), z = (int)((p.z - fz0) / Cell);
        if (x < 0 || x >= fw || z < 0 || z >= fh) return 0f;
        return field[z * fw + x] * 0.92f - Cell * 1.5f;
    }

    static Material FindFoliageMat(GameObject root)
    {
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            if (r.name == "Trees" && r.sharedMaterial != null && r.sharedMaterial.shader == WorldBuilder.FoliageShader) return r.sharedMaterial;
        return null;
    }

    // the core joins its trees' LOD (RealWorld's culled blocks), so it is switched off with them
    static void JoinLod(Renderer trees, Renderer core)
    {
        if (trees == null) return;
        var lg = trees.GetComponentInParent<LODGroup>(); if (lg == null) return;
        var lods = lg.GetLODs();
        for (int i = 0; i < lods.Length; i++)
        {
            var rs = lods[i].renderers; if (rs == null || System.Array.IndexOf(rs, trees) < 0) continue;
            var n = new Renderer[rs.Length + 1]; System.Array.Copy(rs, n, rs.Length); n[rs.Length] = core;
            lods[i].renderers = n;
        }
        lg.SetLODs(lods);
    }
}
