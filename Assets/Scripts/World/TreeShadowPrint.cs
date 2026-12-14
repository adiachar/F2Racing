using System.Collections.Generic;
using UnityEngine;

// The trees' sun shadows on the real land (RealWorld.cs), printed into the land colour map at load (Lighting lane,
// Dec 14). Each tree's shadow is the shape its crown throws: offset from the trunk and stretched away from the sun (an
// ellipsoid crown throws an ellipse, dark where the sun crosses the whole crown, lighter where it only grazes the rim).
// The land's vertex bake then leaves the trees out (LightBake: roofNT when Printed), so the coarse 8-32 m land mesh no
// longer turns each tree's shadow into dark triangles and stars seen from above (Budapest / Silverstone finds). Adi
// turned down area-averaged soft shadows ("as if there is no sun direction"); this keeps the direction and is crisper.
// Cost: nothing per frame (the same texture, the same shader, the same sizes); a few ms at load (one byte per texel,
// freed after). Sources: RealWorld's card trees and forest-edge bands, its far tree-line strips, the model trees
// (ModelLib.TreeFeet) and Environment's "Trees" cards when the map has no vegetation of its own. Off at night and on
// the plain fallback (no bake). DebugShots treeshp=0: off (the old vertex-baked tree shadows, for A/B).
public static class TreeShadowPrint
{
    public static bool On = true;
    public static bool Printed { get; private set; }
    public static float LastMs { get; private set; }
    // optional: crown cover per land texel (0..255, the treetops painted into the map seen from above, e.g. the Spielberg
    // thread's Style.treeDiscs): set before End; no shadow is printed over a crown there (its top is in the sun). Cleared by End.
    public static byte[] CrownCover;
    static Transform root; static Vector3 toSun;
    static byte[] dark; static int nx, nz; static float x0, z0, cx, cz, icx, icz, texel;
    static Vector2 dir; static float cot, reach; // away from the sun (horizontal); shadow length per metre of height
    static System.Func<float, float, float> ground;
    // the shade through a crown by where the ray crosses it (q = squared distance from the shadow's middle, 0 .. 1 at the
    // rim): 1 - exp(-k * chord), chord = 2 sqrt(1 - q), the same leaf density as LightBake's crown light (k = 2.4)
    static readonly float[] chord = new float[256]; static bool chordReady;
    static int trees, strips; static readonly System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();

    // WorldBuilder, before RealWorld.Build: the sun and the world root (for Environment's own tree cards)
    public static void Prepare(Transform worldRoot, Vector3 towardsSun) { root = worldRoot; toSun = towardsSun.normalized; Printed = false; }

    // RealWorld.LandTexture: the map's grid (texel (i, j) is at x0 + (i + 0.5) cx, z0 + (j + 0.5) cz) and its ground height
    public static bool Begin(int lnx, int lnz, float rx0, float rz0, float lcx, float lcz, System.Func<float, float, float> groundY)
    {
        Printed = false; dark = null;
        if (!On || !WorldBuilder.BakeReady || LightBake.Night || toSun.y < 0.05f) { CrownCover = null; return false; }
        sw.Restart();
        float hl = Mathf.Sqrt(toSun.x * toSun.x + toSun.z * toSun.z);
        dir = hl > 1e-4f ? new Vector2(-toSun.x, -toSun.z) / hl : Vector2.right;
        cot = hl / toSun.y; reach = 90f; // (LightBake's sun march looks 90 m towards the sun at most: the same reach)
        nx = lnx; nz = lnz; x0 = rx0; z0 = rz0; cx = lcx; cz = lcz; icx = 1f / lcx; icz = 1f / lcz; texel = Mathf.Max(lcx, lcz); ground = groundY;
        dark = new byte[nx * nz]; // (how much of the sun each texel loses, 0 = all of it lit: a new array is all lit)
        if (!chordReady) { for (int i = 0; i < 256; i++) chord[i] = 1f - Mathf.Exp(-4.8f * Mathf.Sqrt(1f - (i + 0.5f) / 256f)); chordReady = true; }
        trees = strips = 0;
        return true;
    }

    // ---- card trees (Environment.EmitTree / EmitBand cards: CardVerts outline points each, crossed 2-3 per tree)
    static Vector3[] fc = new Vector3[4]; static float[] fa, ft;
    public static void Cards(List<Vector3> vl, List<Vector2> uvl)
    {
        if (dark == null || vl == null || uvl == null || vl.Count != uvl.Count) return;
        int K = Environment.CardVerts; if (vl.Count < K) return;
        if (fa == null || fa.Length != K) { fa = new float[K]; ft = new float[K]; }
        var v = vl.ToArray(); var uv = uvl.ToArray(); // (load time)
        float lx = 1e9f, lz = 1e9f;
        for (int k = 0; k + K <= v.Length; k += K)
        {
            if (!Environment.CardFrame(v, uv, k, fc, fa, ft, out var card)) continue;
            Vector3 b0 = fc[0], b1 = fc[1];
            float foot = Mathf.Min(b0.y, b1.y), H = (fc[2].y + fc[3].y) * 0.5f - foot;
            float W = Mathf.Sqrt((b1.x - b0.x) * (b1.x - b0.x) + (b1.z - b0.z) * (b1.z - b0.z));
            if (H < 1.2f || W < 0.3f) continue;
            float mx = (b0.x + b1.x) * 0.5f, mz = (b0.z + b1.z) * 0.5f;
            int c = (int)card;
            if (c == 6 || c == 7)
            {
                // a forest-edge band (EmitBand, Grove): a wall of crowns along the card, a sideways ellipsoid swept along it
                float inset = Mathf.Min(0.15f * W, 3f), il = inset / W;
                float ax = b0.x + (b1.x - b0.x) * il, az = b0.z + (b1.z - b0.z) * il, bx = b1.x - (b1.x - b0.x) * il, bz = b1.z - (b1.z - b0.z) * il;
                Stamp(ax, az, bx, bz, foot + 0.35f, foot + 0.58f * H, Mathf.Min(0.22f * H, 4f), 0.38f * H, 0.9f);
                trees++; continue;
            }
            // one tree's 2-3 crossed cards share their middle: one shadow
            if ((mx - lx) * (mx - lx) + (mz - lz) * (mz - lz) < 0.09f) continue;
            lx = mx; lz = mz;
            // the crown by species (the atlas cell): centre height, radius across, half height, leaf density
            int s = c >= 8 ? (c == 8 || c == 12 ? 0 : c == 9 || c == 13 ? 1 : c == 10 ? 2 : c == 11 ? 3 : c == 14 ? 4 : 5) : c;
            float hc, R, V, dens;
            switch (s)
            {
                case 0: hc = 0.48f; R = 0.30f * W; V = 0.44f; dens = 0.92f; break; // spruce: a tall cone from low down
                case 2: hc = 0.78f; R = 0.42f * W; V = 0.17f; dens = 0.82f; break; // umbrella pine: a flat crown on top
                case 3: hc = 0.86f; R = 0.40f * W; V = 0.12f; dens = 0.62f; break; // palm: a sparse head of fronds
                case 5: hc = 0.56f; R = 0.33f * W; V = 0.40f; dens = 0.88f; break; // poplar: narrow and tall
                default: hc = 0.60f; R = 0.38f * W; V = 0.36f; dens = 0.9f; break; // broadleaf, oak
            }
            Stamp(mx, mz, mx, mz, foot + 0.35f, foot + hc * H, R, V * H, dens);
            trees++;
        }
    }

    // ---- the model trees (ModelLib: foot x, foot y, z, height; crown width): LightBake.CrownLight's ellipsoid
    static void Models()
    {
        var feet = ModelLib.TreeFeet; var wid = ModelLib.TreeWidth;
        for (int k = 0; k < feet.Count && k < wid.Count; k++)
        {
            var f = feet[k];
            Stamp(f.x, f.z, f.x, f.z, f.y, f.y + f.w * 0.62f, Mathf.Max(wid[k] * 0.45f, 0.3f), Mathf.Max(f.w * 0.36f, 0.3f), 0.9f);
            trees++;
        }
    }

    // a crown's shadow: an ellipsoid (radius R across, V up and down, centre at height hc) swept from (ax, az) to (bx, bz)
    // (one point for a tree), standing on ground at g; drawn where it lands, along the sun, with max() (shade is shade: two crowns' shadows do not add up)
    static void Stamp(float ax, float az, float bx, float bz, float g, float hc, float R, float V, float dens)
    {
        // where the crown's middle lands (the ground's height there, twice: slopes)
        float h = hc - g; if (h <= 0.2f) return;
        float d = h * cot; if (d > reach) return;
        float mx = (ax + bx) * 0.5f, mz = (az + bz) * 0.5f;
        float gy = ground(mx + dir.x * d, mz + dir.y * d); d = Mathf.Clamp((hc - gy) * cot, 0f, reach);
        gy = ground(mx + dir.x * d, mz + dir.y * d); d = Mathf.Clamp((hc - gy) * cot, 0f, reach);
        float ox = dir.x * d, oz = dir.y * d; ax += ox; az += oz; bx += ox; bz += oz;
        // the rim fades over the penumbra (the sun's disc widens it with the distance, as LightBake.SunSoft) or one texel,
        // whichever is wider, centred on the crown's own outline: smooth edges, no stair steps
        float e = Mathf.Max(0.35f + 0.035f * d, 0.9f * texel);
        float Rw = R + 0.5f * e, L = Mathf.Sqrt(R * R + V * V * cot * cot) + 0.5f * e;
        float iL = 1f / L, iR = 1f / Rw, rim = Rw / e;
        // the segment in the shadow's own frame (u along the sun, w across), scaled to a unit circle
        float sux = (bx - ax) * dir.x + (bz - az) * dir.y, swx = -(bx - ax) * dir.y + (bz - az) * dir.x;
        float qu = sux * iL, qw = swx * iR, qq = qu * qu + qw * qw, iqq = qq > 1e-8f ? 1f / qq : 0f;
        // bounds: the segment's box grown by the ellipse's reach in x and z
        float ex = Mathf.Sqrt(L * L * dir.x * dir.x + Rw * Rw * dir.y * dir.y), ez = Mathf.Sqrt(L * L * dir.y * dir.y + Rw * Rw * dir.x * dir.x);
        int i0 = Mathf.Max(0, (int)((Mathf.Min(ax, bx) - ex - x0) * icx)), i1 = Mathf.Min(nx - 1, (int)((Mathf.Max(ax, bx) + ex - x0) * icx));
        int j0 = Mathf.Max(0, (int)((Mathf.Min(az, bz) - ez - z0) * icz)), j1 = Mathf.Min(nz - 1, (int)((Mathf.Max(az, bz) + ez - z0) * icz));
        if (i0 > i1 || j0 > j1) return;
        float du = dir.x * iL, dw = -dir.y * iR; // (per metre of x: the change of u / L and w / R)
        float eu = dir.y * iL, ew = dir.x * iR;  // (per metre of z)
        for (int j = j0; j <= j1; j++)
        {
            float pz = z0 + (j + 0.5f) * cz - az, px0 = x0 + (i0 + 0.5f) * cx - ax;
            float u = px0 * du + pz * eu, w = px0 * dw + pz * ew; // (the texel relative to a, in unit-circle space)
            float stepU = cx * du, stepW = cx * dw;
            int row = j * nx;
            for (int i = i0; i <= i1; i++, u += stepU, w += stepW)
            {
                // nearest point of the segment (t in 0..1), then the squared distance from it
                float t = (u * qu + w * qw) * iqq; t = t < 0f ? 0f : t > 1f ? 1f : t;
                float ru = u - t * qu, rw = w - t * qw, r2 = ru * ru + rw * rw;
                if (r2 >= 1f) continue;
                float f = (1f - Mathf.Sqrt(r2)) * rim; f = f >= 1f ? 1f : f * f * (3f - 2f * f);
                int sh = (int)(255f * dens * chord[(int)(r2 * 256f)] * f);
                if (sh > dark[row + i]) dark[row + i] = (byte)sh;
            }
        }
    }

    // ---- the far tree-line strips (RealWorld.TreeLine: upright fans, base on the ground): each triangle cast along the
    // sun onto the ground (a vertex at height y above its ground lands y cot further), filled where it lands
    public static void Strips(List<Vector3> v, List<int> tri)
    {
        if (dark == null || v == null || tri == null) return;
        int n = v.Count; var p = new Vector2[n]; // (load time)
        for (int k = 0; k < n; k++)
        {
            var q = v[k]; float h = Mathf.Max(0f, q.y - ground(q.x, q.z)), d = Mathf.Min(h * cot, reach);
            p[k] = new Vector2(q.x + dir.x * d, q.z + dir.y * d);
        }
        for (int k = 0; k + 2 < tri.Count; k += 3) Fill(p[tri[k]], p[tri[k + 1]], p[tri[k + 2]], 0.9f);
        strips += tri.Count / 3;
    }
    static void Fill(Vector2 a, Vector2 b, Vector2 c, float dens)
    {
        float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        if (area * area < 1e-6f) return;
        float ia = 1f / area;
        int i0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - x0) * icx - 0.5f)), i1 = Mathf.Min(nx - 1, Mathf.CeilToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - x0) * icx - 0.5f));
        int j0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - z0) * icz - 0.5f)), j1 = Mathf.Min(nz - 1, Mathf.CeilToInt((Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - z0) * icz - 0.5f));
        byte sh = (byte)(255f * dens);
        const float Eps = -1e-4f; // (shared edges drawn by both triangles: no cracks; max() makes it harmless)
        for (int j = j0; j <= j1; j++)
        {
            float z = z0 + (j + 0.5f) * cz; int row = j * nx;
            for (int i = i0; i <= i1; i++)
            {
                float x = x0 + (i + 0.5f) * cx;
                float w0 = ((b.x - x) * (c.y - z) - (b.y - z) * (c.x - x)) * ia, w1 = ((c.x - x) * (a.y - z) - (c.y - z) * (a.x - x)) * ia;
                if (w0 < Eps || w1 < Eps || 1f - w0 - w1 < Eps) continue;
                if (sh > dark[row + i]) dark[row + i] = sh;
            }
        }
    }

    // ---- the end: the model trees and Environment's cards, then the shade into the colour map (sRGB bytes). In full
    // shade a flat open texel keeps only the sky's light: LightBake.GroundShade, the same light model as the bake.
    public static void End(Color32[] px)
    {
        if (dark == null) return;
        Models();
        if (root != null && !RealWorld.HasVegetation)
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name != "Trees" || mf.sharedMesh == null) continue;
                var m = mf.sharedMesh; var vl = new List<Vector3>(); var ul = new List<Vector2>();
                m.GetVertices(vl); m.GetUVs(0, ul);
                if (!mf.transform.localToWorldMatrix.isIdentity) for (int k = 0; k < vl.Count; k++) vl[k] = mf.transform.TransformPoint(vl[k]);
                Cards(vl, ul);
            }
        // 256 levels per channel, linear light -> sRGB byte factor (8.8 fixed point)
        Color sh = LightBake.GroundShade(toSun);
        var lr = new int[256]; var lg = new int[256]; var lb = new int[256];
        for (int s = 0; s < 256; s++)
        {
            float t = 1f - s / 255f;
            lr[s] = (int)(256f * Mathf.Pow(Mathf.Lerp(sh.r, 1f, t), 1f / 2.2f) + 0.5f);
            lg[s] = (int)(256f * Mathf.Pow(Mathf.Lerp(sh.g, 1f, t), 1f / 2.2f) + 0.5f);
            lb[s] = (int)(256f * Mathf.Pow(Mathf.Lerp(sh.b, 1f, t), 1f / 2.2f) + 0.5f);
        }
        int shaded = 0; var cover = CrownCover != null && CrownCover.Length == dark.Length ? CrownCover : null; CrownCover = null;
        for (int k = 0; k < px.Length && k < dark.Length; k++)
        {
            int s = dark[k]; if (s == 0) continue;
            if (cover != null) { s = s * (255 - cover[k]) / 255; if (s == 0) continue; }
            var c = px[k];
            c.r = (byte)((c.r * lr[s]) >> 8); c.g = (byte)((c.g * lg[s]) >> 8); c.b = (byte)((c.b * lb[s]) >> 8);
            px[k] = c; shaded++;
        }
        dark = null; ground = null; Printed = true;
        LastMs = (float)sw.Elapsed.TotalMilliseconds;
        Debug.Log("TreeShadowPrint: " + trees + " crowns, " + strips + " strip triangles, " + shaded + " texels in shade (" + nx + "x" + nz + "), sun x " + cot.ToString("F2") + ", " + LastMs.ToString("F1") + " ms");
    }
}
