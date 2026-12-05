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
// A core is drawn only while the GPU reads the atlas's mips 1 to 4 for its card (TreeCore.shader works that out per
// card from its size on screen): nearer, the full-size leaves have holes the cores were not made for; farther, the
// card is too small to hide much.
// Built once per circuit from the finished "Trees" meshes (after the light bake and the road shadows, which read
// those meshes; before the sector split and static batching): a "TreeCores" mesh beside each, in the same LODGroup, so
// it is culled with its trees. Cost: 6 vertices / 4 triangles per card that has a core (~+60% of the trees'
// triangles), one more (depth + flat colour) draw per tree block; nothing per frame on the CPU.
// Off: without the file, for the painted cards, without Foliage.shader (old phones), or with the shot param cores=0.
using System.Collections.Generic;
using UnityEngine;

public static class TreeCores
{
    public static Shader Shader;   // (EnvSurface keeps its level in step with the cards': sway on Medium / High)
    public static bool Show;       // shot param cores=show: the cores drawn on top in magenta (where and when they are drawn)
    public static int Cards, Made; // last build: cards seen, cores made

    static readonly List<Vector3> pos = new List<Vector3>();
    static readonly List<Vector4> card = new List<Vector4>(), face = new List<Vector4>();
    static readonly List<Vector2> sw = new List<Vector2>(), uv2In = new List<Vector2>();
    static readonly List<int> tri = new List<int>();
    static readonly List<MeshFilter> found = new List<MeshFilter>();

    public static void Build(GameObject root)
    {
        Cards = Made = 0;
        if (WorldBuilder.FoliageShader == null || !EnvTex.HasAnyCore) return;
        if (Shader == null) Shader = Resources.Load<Shader>("TreeCore");
        if (Shader == null || !Shader.isSupported) return;
        found.Clear();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true)) if (mf.name == "Trees" && mf.sharedMesh != null && mf.sharedMesh.isReadable) found.Add(mf);
        if (found.Count == 0) return;
        Material mat = null; Color litSum = Color.black; float litN = 0f;
        var c = new Vector3[4]; var a = new float[Environment.CardVerts]; var t = new float[Environment.CardVerts];
        foreach (var mf in found)
        {
            var mesh = mf.sharedMesh; var l2w = mf.transform.localToWorldMatrix;
            var v = mesh.vertices; var uv = mesh.uv; mesh.GetUVs(2, uv2In); var col = mesh.colors;
            if (uv == null || uv.Length != v.Length || uv2In.Count != v.Length || v.Length % Environment.CardVerts != 0) continue;
            for (int i = 0; i < v.Length; i++) v[i] = l2w.MultiplyPoint3x4(v[i]);
            if (col != null && col.Length == v.Length) for (int i = 0; i < col.Length; i += 7) { litSum += col[i]; litN++; }
            pos.Clear(); card.Clear(); face.Clear(); sw.Clear(); tri.Clear();
            for (int k = 0; k < v.Length; k += Environment.CardVerts)
            {
                Cards++;
                if (!Environment.CardFrame(v, uv, k, c, a, t, out var cd)) continue;
                // the crown alone (scrub: Environment.EmitTree from EnvTex.CrownFrom up)? as CardFrame tells it
                var r = EnvTex.CardRect(cd); float tmin = 1f;
                for (int i = 0; i < Environment.CardVerts; i++) tmin = Mathf.Min(tmin, (uv[k + i].y - r.y) / (r.w - r.y));
                bool crown = tmin > EnvTex.CrownFrom - 0.01f; float t0 = crown ? EnvTex.CrownFrom : 0f;
                if (!EnvTex.HasCore(cd, crown)) continue;
                // the card's sway weight at its top (uv2.x = weight x height up the card) and its phase
                float swT = 0f, best = 0f; for (int i = 0; i < Environment.CardVerts; i++) if (t[i] > best) { best = t[i]; swT = uv2In[k + i].x / t[i]; }
                float phase = uv2In[k].y;
                Vector3 ex = c[1] - c[0], ey = c[3] - c[0];
                var hx = new Vector3(ex.x, 0f, ex.z); float wAcross = hx.magnitude; if (wAcross < 0.05f) continue;
                hx /= wAcross;
                var centre = c[0] + ex * 0.5f + ey * 0.5f;
                var cardV = new Vector4(centre.x, centre.y, centre.z, ey.magnitude / (1f - t0)); // metres per atlas cell up the card
                var faceV = new Vector4(hx.z, -hx.x, ex.magnitude, 0f);                          // the card's normal (x, z), metres per cell across
                int b = pos.Count;
                for (int j = 0; j < EnvTex.CoreVerts; j++)
                {
                    var p = EnvTex.Core(cd, crown, j); float tc = (p.y - t0) / (1f - t0);
                    pos.Add(c[0] + ex * p.x + ey * tc); card.Add(cardV); face.Add(faceV); sw.Add(new Vector2(swT * tc, phase));
                }
                // left-foot, right-foot, right-mid, right-top, left-top, left-mid: two trapezoids, two triangles each
                tri.Add(b); tri.Add(b + 1); tri.Add(b + 2); tri.Add(b); tri.Add(b + 2); tri.Add(b + 5);
                tri.Add(b + 5); tri.Add(b + 2); tri.Add(b + 3); tri.Add(b + 5); tri.Add(b + 3); tri.Add(b + 4);
                Made++;
            }
            if (tri.Count == 0) continue;
            if (mat == null) mat = new Material(Shader) { name = "TreeCores" };
            var cm = new Mesh { name = "TreeCores" };
            cm.indexFormat = pos.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            cm.SetVertices(pos); cm.SetUVs(0, card); cm.SetUVs(2, sw); cm.SetUVs(3, face);
            cm.SetTriangles(tri, 0, true);
            var go = new GameObject("TreeCores");
            go.transform.SetParent(mf.transform.parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); // (world-space vertices; a parent is never scaled here)
            go.AddComponent<MeshFilter>().sharedMesh = cm;
            var cr = go.AddComponent<MeshRenderer>(); cr.sharedMaterial = mat;
            cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; cr.receiveShadows = false;
            cr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; cr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            JoinLod(mf.GetComponent<Renderer>(), cr);
        }
        pos.Clear(); card.Clear(); face.Clear(); sw.Clear(); tri.Clear(); uv2In.Clear(); found.Clear();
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
        if (Show)
        {
            // debug: on top, in magenta, pulled a little towards the camera
            mat.renderQueue = 3500; mat.SetColor("_CoreCol", new Color(1f, 0f, 1f, 1f)); mat.SetColor("_CoreFog", new Color(1f, 0f, 1f, 1f));
            var g = mat.GetVector("_Gate"); g.z = -0.01f; mat.SetVector("_Gate", g);
        }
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
