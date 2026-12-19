// BakeTint.cs — per-vertex colour detail (ambient occlusion at wall bases, dirt near impacts, crowd and tree variety)
// that survives the light bake. LightBake.Apply writes the light into the vertex colours and so overwrites anything
// stored there; builders register the tint they want here, and WorldBuilder multiplies it in right after the bake
// (before static batching). Load-time only: nothing here runs per frame.
using System.Collections.Generic;
using UnityEngine;

public static class BakeTint
{
    static readonly List<Mesh> meshes = new List<Mesh>();
    static readonly List<Color[]> tints = new List<Color[]>();

    // Late tints (the circuit's ribbons: the lawn's dry edge, the run-off strip's tones, the gravel traps' ends): they
    // are multiplied in after RoadShadow has split the ground's baked light into sun and shade (WorldBuilder.Build).
    // A tint under that split shifts it wherever it changes the hue, and the far LOD (RibbonLod) then keeps other rows;
    // on top of it a tint that never brightens can only make the baked light's steps smaller.
    static readonly List<Mesh> lateM = new List<Mesh>();
    static readonly List<Color[]> lateT = new List<Color[]>();

    public static void Clear() { meshes.Clear(); tints.Clear(); lateM.Clear(); lateT.Clear(); }

    public static void AddLate(Mesh m, Color[] tint)
    {
        if (m == null || tint == null || tint.Length == 0) return;
        lateM.Add(m); lateT.Add(tint);
    }
    public static void ApplyLate(bool baked)
    {
        if (baked) Mul(lateM, lateT);
        lateM.Clear(); lateT.Clear();
    }
    static void Mul(List<Mesh> ms, List<Color[]> ts)
    {
        for (int k = 0; k < ms.Count; k++)
        {
            var m = ms[k]; if (m == null) continue;
            var c = m.colors; var t = ts[k];
            if (c == null || c.Length != t.Length) continue;
            for (int i = 0; i < c.Length; i++) { c[i].r *= t[i].r; c[i].g *= t[i].g; c[i].b *= t[i].b; }
            m.colors = c;
        }
    }

    // the tint registered for a mesh (null if none); SetTint replaces it, or adds it (Trackside.AppendFans grows a mesh)
    public static Color[] TintOf(Mesh m) { int i = meshes.IndexOf(m); return i >= 0 ? tints[i] : null; }
    public static void SetTint(Mesh m, Color[] tint) { int i = meshes.IndexOf(m); if (i >= 0) tints[i] = tint; else Add(m, tint); }
    public static void Add(Mesh m, Color[] tint)
    {
        if (m == null || tint == null || tint.Length == 0) return;
        meshes.Add(m); tints.Add(tint);
    }

    // baked: multiply the baked light by the tint. Not baked: the plain diffuse shader ignores vertex colours, so skip.
    public static void Apply(bool baked)
    {
        if (baked) Mul(meshes, tints);
        meshes.Clear(); tints.Clear();
    }
}
