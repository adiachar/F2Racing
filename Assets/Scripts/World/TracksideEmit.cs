// TracksideEmit.cs — Trackside's mesh accumulator, its small geometry helpers, and the meshes and materials it hands
// to the world after the build (Emit, AfterBake). Moved out of Trackside.cs (Dec 24) to keep that file under its size
// lock; the code is unchanged.
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class Trackside
{
    // flat ground decal strip piece (y = h) between lateral lines; r = grime column, v along
    // contact shadow on the ground round a box footprint (centre c, half lengths hl along T and hd along D): four strips
    // of the grime layer's shade column, darkest at the wall, gone w metres out. Medium / High (the decal layer is
    // hidden on Low); the bake's own contact AO only exists at the ground mesh's vertices, metres apart.
    static bool decalsOn;
    // the soft dark band on the ground along a barrier's foot (the grime layer's shade column, darkest against the
    // barrier: a1 / b1 = the edge at its face, a0 / b0 = the open edge). Real barriers always show it; without it they
    // look pasted onto the run-off. It used to be left out on hilly circuits (most of them): a strip laid straight
    // between its ends, up to 15 m apart, cut into the draped ground where it sags. Now, on hills, it is cut into 2, 4
    // or 8 pieces until the ground stays within 1.5 cm of every piece's straight line (load time; most segments need
    // 1 or 2), and it sits 7 cm up (the run-off and verge strips are flat across, so they can lie a few cm off the
    // smooth height field). Medium / High (the decal layer is hidden on Low).
    static bool hillsOn;
    // ---------------------------------------------------------------- mesh accumulator
    class MB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<Color> col = new List<Color>();
        public readonly List<int> tri = new List<int>();
        public readonly List<Vector4> u1 = new List<Vector4>(); // crowd layer only: the seat block's colour (Baked F2_CROWD)
    }
    class Layer
    {
        public readonly Dictionary<int, MB> parts = new Dictionary<int, MB>();
        public MB Get(int chunk)
        {
            MB m;
            if (!parts.TryGetValue(chunk, out m)) { m = new MB(); parts[chunk] = m; }
            return m;
        }
    }

    static Vector3 P(TrackPoint p, float h = 0f) { return new Vector3((float)p.x, h, (float)p.y); }
    static Vector3 Tan(TrackPoint p) { return new Vector3((float)p.tx, 0f, (float)p.ty).normalized; }
    static Vector3 Nrm(TrackPoint p) { return new Vector3((float)p.nx, 0f, (float)p.ny).normalized; }
    static float Rand(int i, int s) { float x = Mathf.Sin(i * 12.9898f + s * 78.233f) * 43758.5453f; return x - Mathf.Floor(x); }
    // a three-sided strut (6 triangles, Strut has 8): for curved ribbons seen from all sides, where the facets don't read
    static void Strut3(MB m, Vector3 a, Vector3 b, float r, int sw)
    {
        Vector3 w = b - a; if (w.sqrMagnitude < 1e-8f) return; w.Normalize();
        Vector3 u = Vector3.Cross(w, Vector3.up); if (u.sqrMagnitude < 1e-4f) u = Vector3.Cross(w, Vector3.right);
        u.Normalize(); Vector3 v = Vector3.Cross(u, w).normalized;
        var rr = TracksideArt.Sw(sw);
        for (int k = 0; k < 3; k++)
        {
            float a0 = k * 2.0944f, a1 = a0 + 2.0944f, am = a0 + 1.0472f;
            Vector3 o0 = (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * r, o1 = (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * r;
            Quad(m, a + o0, a + o1, b + o1, b + o0, u * Mathf.Cos(am) + v * Mathf.Sin(am), rr);
        }
    }

    static void Emit(Transform parent, string name, Layer layer, Material mat, List<Renderer> collect)
    {
        foreach (var kv in layer.parts)
        {
            var mb = kv.Value;
            if (mb.tri.Count == 0) continue;
            var mesh = new Mesh { name = "Trackside_" + name + "_" + kv.Key };
            if (mb.v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(mb.v);
            mesh.SetUVs(0, mb.uv);
            if (mb.u1.Count == mb.v.Count) mesh.SetUVs(1, mb.u1);
            mesh.SetTriangles(mb.tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject(name + "_" + kv.Key);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            BakeTint.Add(mesh, mb.col.ToArray());
            if (collect != null) collect.Add(r);
        }
    }

    // after LightBake.Apply: fences get the alpha-tested baked shader; the optional layers follow the graphics level
    public static void AfterBake(GameObject root)
    {
        if (fenceMat != null)
        {
            var sh = Resources.Load<Shader>("BakedCutout");
            if (LightBake.Active && sh != null && sh.isSupported)
            {
                fenceMat.shader = sh;
                fenceMat.SetFloat("_Cutoff", 0.5f);
                fenceMat.SetFloat("_Veil", 1f); fenceMat.SetFloat("_Mean", 0.28f); // (0.45 read as a grey wall far away; real chain-link covers ~15-30 %) // far away the mesh thins to a veil (MSAA coverage) instead of a solid sheet
                fenceMat.renderQueue = 2450;
            }
            else
            {
                // an opaque grey sheet would be worse than no fence
                foreach (var r in fenceRs) if (r != null) { r.enabled = false; optional.Remove(r); }
            }
        }
        if (fansMat != null)
        {
            var sh = Resources.Load<Shader>("BakedCutout");
            if (LightBake.Active && sh != null && sh.isSupported)
            {
                fansMat.shader = sh;
                fansMat.SetFloat("_Cutoff", 0.5f); fansMat.SetFloat("_Veil", 0f);
                fansMat.renderQueue = 2450;
            }
            else foreach (var r in fansRs) if (r != null) { r.enabled = false; optional.Remove(r); } // (opaque cards would be walls)
        }
        // the crowd on the baked shader: seat-block colours and the people's shimmer (Baked.shader F2_CROWD)
        if (crowdMat != null && crowdMat.shader != null && crowdMat.shader.name == "F2/Baked") crowdMat.EnableKeyword("F2_CROWD");
        crowdMat = null;
        // glass reflections (Baked.shader F2_GLASS) once the atlas material is on the baked shader; TracksideLod switches them
        TracksideLod.Glass = glassMat != null && glassMat.shader != null && glassMat.shader.name == "F2/Baked" && WorldBuilder.Gfx >= 2 ? glassMat : null;
        if ((optional.Count > 0 || postRs.Count > 0) && root != null) TracksideLod.Attach(root, optional.ToArray(), postRs.ToArray());
        glassMat = null; fenceMat = null; fansMat = null; fenceRs.Clear(); fansRs.Clear(); optional.Clear(); postRs.Clear();
    }
}
