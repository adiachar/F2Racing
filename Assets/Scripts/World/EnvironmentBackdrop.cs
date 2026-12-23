// EnvironmentBackdrop.cs — the backdrop: rings of distant land, and the sea. Part of Environment (partial class), moved out of Environment.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;
using static ProcNoise;

public static partial class Environment
{
    public static void Backdrop(Transform parent, float cx, float cy, float ext)
    {
        var e = Cur; Buf bPlain = new Buf(), bWood = new Buf();
        // the canopy texture first: the wooded rings' tint is divided by its mean (FarWoodMean is only known once it is made)
        if (WorldBuilder.BakeReady && e.rings != null) for (int r = 0; r < e.rings.Length; r++) if (e.rings[r].wood > 0.01f) { EnvTex.FarWood(); break; }
        var haze = RenderSettings.fogColor;
        bool sea = !float.IsNaN(e.seaDir) && !RealWorld.HasWaterAreas;
        bool real = RealWorld.Active && RealWorld.HasTerrain;
        Vector3 seaD = sea ? Dir(e.seaDir) : Vector3.zero; float shore = ext * 0.5f + e.seaAt;
        var mid = new Vector3(cx, 0, cy);
        const int Seg = 96;
        // real terrain + real skyline data (FarSkyline.cs): the real far mountains replace the hill rings (the sea stays)
        if (e.rings != null && !(real && FarSkyline.Has(trk)))
            for (int r = 0; r < e.rings.Length; r++)
            {
                var g = e.rings[r]; int seed = 3 + r * 8;
                float radius = ext * 0.5f + g.dist;
                if (real)
                {
                    // the real terrain covers the near land: low tree lines go, hills and mountains stand beyond it
                    if (g.hMin + g.hVar + (float.IsNaN(g.peakDir) ? 0 : g.peakGain) < 45f) continue;
                    radius = Mathf.Max(radius, RealWorld.Reach + 150f + 300f * r);
                }
                // aerial perspective: further rings lean more towards the haze colour, so they separate and melt into the horizon
                // (strong, bright aerial perspective: distant land is a soft, light blue-grey that melts into the sky, never a
                // dark wall. The tint is a linear multiplier of the baked light, which is about 1.6 on these up-turned faces,
                // so the haze target is the fog colour in linear space over 1.6: far crests end up at the fog colour on screen)
                float hz = Mathf.Lerp(0.30f, 0.56f, Mathf.Clamp01((g.dist - 450f) / 500f));
                // wooded hills (gap list item 18: the Ardennes, Thunder Hills' hills read as bare pale shapes): the canopy
                // texture (EnvTex.FarWood, one read like the white texture before), the tint divided by its mean so the
                // average is kept. The ring's colour goes (by its wood share) to a dark forest canopy albedo, and nearly
                // all of the tint's own haze goes: the linear fog (~15-20 % at the first ring) already lays the haze on top,
                // and the two together left Greenwood's hills a pale blue-grey. Result: dark green woods, bluer towards the crest
                // and on the far ring, melting into the fog
                // (fw: how much of that applies; partly wooded rings, wood <= 0.4 such as Marina's rock with scrub, keep
                // their own colour, a little darker, as before)
                bool wood = g.wood > 0.01f && WorldBuilder.BakeReady;
                var rb = wood ? bWood : bPlain;
                float fw = wood ? Mathf.Clamp01((g.wood - 0.4f) / 0.6f) : 0f;
                // (far wooded rings keep more of it: the 900 m ring is bluer than the 500 m one, aerial perspective by
                // distance, now that the material's fog is thinner, _FogKeep below)
                float farW = Mathf.Clamp01((g.dist - 450f) / 500f);
                if (wood) hz *= 1f - Mathf.Lerp(0.45f, 0.85f, fw) * g.wood * (1f - 0.35f * farW);
                Color hazeL = haze.linear / 1.6f;
                Color gLow = Color.Lerp(g.low, ForestLow, fw), gTop = Color.Lerp(g.top, ForestTop, fw);
                Color low = Color.Lerp(gLow, hazeL, hz), top = Color.Lerp(gTop, hazeL, Mathf.Min(1f, hz + Mathf.Lerp(0.2f, 0.06f, fw)));
                if (wood) { float k = (1f - 0.3f * g.wood * (1f - fw)) / Mathf.Max(0.05f, EnvTex.FarWoodMean) * Mathf.Lerp(1f, EnvTex.ForestDark, g.wood); low *= k; top *= k; low.a = top.a = 1f; }
                // ~96 m per tile along the ring (a whole number of tiles round it: no seam) and up the slope
                float uScale = Mathf.Max(1f, Mathf.Round(radius * 2f * Mathf.PI / FarWoodTile)) / (2f * Mathf.PI), vScale = 1f / FarWoodTile;
                float Crest(int i)
                {
                    float a = i * Mathf.PI * 2 / Seg;
                    float roll = 0.5f + 0.28f * Mathf.Sin(a * 3 + seed) + 0.14f * Mathf.Sin(a * 7 + seed * 2.3f) + 0.08f * Mathf.Sin(a * 17 + seed * 0.7f);
                    float jag = (Hash(i % Seg, seed, 7) - 0.5f) * 0.9f + (Hash((i % Seg) / 2, seed, 9) - 0.5f) * 0.6f;
                    float h = g.hMin + g.hVar * Mathf.Clamp01(roll + jag * g.jag);
                    if (!float.IsNaN(g.peakDir))
                    {
                        float brg = Mathf.Atan2(Mathf.Cos(a), Mathf.Sin(a)) * Mathf.Rad2Deg; // (x, z) = (cos a, sin a) -> compass bearing
                        float off = Mathf.Abs(Mathf.DeltaAngle(brg, g.peakDir)) / g.peakWidth;
                        if (off < 1) h += g.peakGain * (1 - off * off) * (1 - off * off) * (0.75f + 0.5f * Hash(i % Seg, seed, 13) * g.jag);
                    }
                    return h;
                }
                float hTop = g.hMin + g.hVar + (float.IsNaN(g.peakDir) ? 0 : g.peakGain);
                // crest trees: spruce tall and narrow, broad-leaf woods (Thunder Hills) lower and rounder
                bool crSpruce = e.tree == TreeKind.Spruce;
                float crestTree = (crSpruce ? 26f : 20f) * Mathf.Clamp(e.treeSize, 0.8f, 1.2f), crestW = crSpruce ? 0.32f : 0.55f;
                for (int i = 0; i < Seg; i++)
                {
                    float a0 = i * Mathf.PI * 2 / Seg, a1 = (i + 1) * Mathf.PI * 2 / Seg;
                    Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                    Vector3 p0 = mid + d0 * radius, p1 = mid + d1 * radius;
                    if (Waterfront.InWater(p0.x, p0.z) || Waterfront.InWater(p1.x, p1.z)) continue;              // the harbour mouth: open sea
                    if (sea && (Vector3.Dot(p0 - mid, seaD) > shore - 60 || Vector3.Dot(p1 - mid, seaD) > shore - 60)) continue;
                    float h0 = Crest(i), h1 = Crest(i + 1);
                    // two bands: a steeper foot and a crest leaning back, so the slope catches the light like a hillside
                    Vector3 m0 = mid + d0 * (radius + g.depth * 0.45f) + Vector3.up * (h0 * 0.62f), m1 = mid + d1 * (radius + g.depth * 0.45f) + Vector3.up * (h1 * 0.62f);
                    Vector3 t0 = mid + d0 * (radius + g.depth) + Vector3.up * h0, t1 = mid + d1 * (radius + g.depth) + Vector3.up * h1;
                    p0.y = p1.y = -4;
                    var inward = mid + Vector3.up * 60 - (p0 + p1) * 0.5f;
                    Color cm0 = Color.Lerp(low, top, Mathf.Clamp01(h0 * 0.62f / hTop)), cm1 = Color.Lerp(low, top, Mathf.Clamp01(h1 * 0.62f / hTop));
                    Color ct0 = Color.Lerp(low, top, Mathf.Clamp01(h0 / hTop * 1.15f)), ct1 = Color.Lerp(low, top, Mathf.Clamp01(h1 / hTop * 1.15f));
                    if (wood)
                    {
                        Vector2 q0 = new Vector2(a0 * uScale, p0.y * vScale), q1 = new Vector2(a1 * uScale, p1.y * vScale);
                        Vector2 n0 = new Vector2(a0 * uScale, m0.y * vScale), n1 = new Vector2(a1 * uScale, m1.y * vScale);
                        Vector2 w0 = new Vector2(a0 * uScale, t0.y * vScale), w1 = new Vector2(a1 * uScale, t1.y * vScale);
                        Band(rb, p0, p1, m1, m0, inward, low, low, cm1, cm0, q0, q1, n1, n0);
                        Band(rb, m0, m1, t1, t0, inward, cm0, cm1, ct1, ct0, n0, n1, w1, w0);
                        // a broken, tree-like crest (the smooth ridge line read as a bare hill): a row of tree tips stuck
                        // on the ridge, one triangle each, in groups with gaps; their foot is sunk into the slope so only
                        // the part above the crest shows. Same mesh and material (no draw call), ~1.3k tris a ring
                        if (fw > 0.5f)
                        {
                            float crLen = Vector3.Distance(t0, t1);
                            int crN = Mathf.Max(1, Mathf.RoundToInt(crLen / 11f));
                            Vector3 crAlong = t1 - t0; crAlong.y = 0; crAlong = crAlong.normalized;
                            for (int ck = 0; ck < crN; ck++)
                            {
                                int cid = i * 97 + ck;
                                float crH = Hash(cid, seed, 21);
                                if (crH < 0.07f) continue;                                                   // a gap
                                float crGrp = 0.5f + 0.5f * Mathf.Sin(cid * 0.29f + seed * 1.7f);            // stands of taller trees
                                float crF = (ck + 0.2f + 0.6f * Hash(cid, seed, 23)) / crN;
                                Vector3 crBase = Vector3.Lerp(t0, t1, crF);
                                float crTall = crestTree * (0.45f + 0.4f * crGrp + 0.45f * crH);
                                Vector3 crSide = crAlong * (crTall * crestW);
                                Vector3 crA = crBase - crSide + Vector3.down * 4f, crB = crBase + crSide + Vector3.down * 4f, crTip = crBase + Vector3.up * crTall;
                                Color crCol = Color.Lerp(ct0, ct1, crF) * 0.9f; crCol.a = 1f;
                                float crU = Mathf.Lerp(a0, a1, crF) * uScale;
                                if (Vector3.Dot(Vector3.Cross(crB - crA, crTip - crA), inward) < 0) { var crT = crA; crA = crB; crB = crT; }
                                int cv = rb.v.Count;
                                rb.v.Add(crA); rb.v.Add(crB); rb.v.Add(crTip);
                                rb.col.Add(crCol); rb.col.Add(crCol); rb.col.Add(crCol);
                                rb.uv.Add(new Vector2(crU - 0.05f, crA.y * vScale)); rb.uv.Add(new Vector2(crU + 0.05f, crB.y * vScale)); rb.uv.Add(new Vector2(crU, crTip.y * vScale));
                                rb.tri.Add(cv); rb.tri.Add(cv + 1); rb.tri.Add(cv + 2);
                            }
                        }
                    }
                    else
                    {
                        Band(rb, p0, p1, m1, m0, inward, low, low, cm1, cm0);
                        Band(rb, m0, m1, t1, t0, inward, cm0, cm1, ct1, ct0);
                    }
                }
            }
        var b = bPlain;
        if (sea)
        {
            // a beach, then the sea out to the horizon (a flat sheet: the dunes hide most of it from the track)
            Vector3 side = Vector3.Cross(Vector3.up, seaD), o = mid + seaD * shore;
            Color sand = e.soil, surf = new Color(0.46f, 0.53f, 0.53f), deep = Color.Lerp(new Color(0.17f, 0.27f, 0.33f), haze / 1.4f, 0.3f);
            float[] at = { -70, 0, 45, 400, 4500 }; Color[] cc = { sand, sand, surf, deep, deep }; float[] yy = { 0.6f, 0.25f, 0.2f, 0.2f, 0.2f };
            for (int k = 0; k + 1 < at.Length; k++)
                for (int q = -4; q < 4; q++)
                {
                    Vector3 a0 = o + side * (q * 1500f) + seaD * at[k] + Vector3.up * yy[k], a1 = o + side * ((q + 1) * 1500f) + seaD * at[k] + Vector3.up * yy[k];
                    Vector3 b0 = o + side * (q * 1500f) + seaD * at[k + 1] + Vector3.up * yy[k + 1], b1 = o + side * ((q + 1) * 1500f) + seaD * at[k + 1] + Vector3.up * yy[k + 1];
                    Band(b, a0, a1, b1, b0, Vector3.up, cc[k], cc[k], cc[k + 1], cc[k + 1]);
                }
        }
        // not baked (old phones): vertex colours are not drawn, so the material carries an average colour
        Color avg = e.rings != null && e.rings.Length > 0 ? Color.Lerp(e.rings[0].low, haze, 0.15f) : new Color(0.3f, 0.4f, 0.33f);
        var bgo = Emit("EnvBackdrop", b, WorldBuilder.Mat(WorldBuilder.BakeReady ? Color.white : avg, null, 0f), parent);
        SkyNormals(bgo);
        // the wooded rings: one more draw call (only on circuits that have them), same shader, the crowns texture
        // its fog is thinner (Baked.shader _FogKeep: keep -> sqrt(keep), vertex only): at 1-2 km the full fog left Greenwood's
        // spruce hills a bare grey-green; the tint above already carries the aerial perspective by ring distance
        var woodMat = WorldBuilder.Mat(Color.white, EnvTex.FarWood(), 0f);
        // (only where the hills are real forest, wood >= 0.7: Marina's scrubby rock and Gold Valley's rim keep the full fog;
        // the value is kept when LightBake hands the material to F2/Baked, like _WinGlow)
        float fogKeep = 0f;
        if (e.rings != null) for (int r = 0; r < e.rings.Length; r++) if (e.rings[r].wood >= 0.7f) fogKeep = 1f;
        woodMat.SetFloat("_FogKeep", fogKeep);
        SkyNormals(Emit("EnvBackdropWood", bWood, woodMat, parent));
    }
    // normals turned mostly skywards: distant slopes are lit almost evenly (the haze washes out their shading),
    // so the side of the ring away from the sun is not a dark band
    static void SkyNormals(GameObject bgo)
    {
        if (bgo == null) return;
        var bm = bgo.GetComponent<MeshFilter>().sharedMesh; var bn = bm.normals;
        for (int i = 0; i < bn.Length; i++) bn[i] = (bn[i] + Vector3.up * 1.6f).normalized;
        bm.normals = bn;
    }
    // quad with a colour per corner
    static void Band(Buf b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outward, Color c0, Color c1, Color c2, Color c3)
        => Band(b, p0, p1, p2, p3, outward, c0, c1, c2, c3, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
    // ... and a uv per corner
    static void Band(Buf b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outward, Color c0, Color c1, Color c2, Color c3,
                     Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3)
    {
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), outward) < 0)
        {
            var tp = p1; p1 = p3; p3 = tp; var tc = c1; c1 = c3; c3 = tc; var tu = u1; u1 = u3; u3 = tu;
        }
        int i = b.v.Count;
        b.v.Add(p0); b.v.Add(p1); b.v.Add(p2); b.v.Add(p3);
        b.col.Add(c0); b.col.Add(c1); b.col.Add(c2); b.col.Add(c3);
        b.uv.Add(u0); b.uv.Add(u1); b.uv.Add(u2); b.uv.Add(u3);
        b.tri.Add(i); b.tri.Add(i + 1); b.tri.Add(i + 2); b.tri.Add(i); b.tri.Add(i + 2); b.tri.Add(i + 3);
    }
}
