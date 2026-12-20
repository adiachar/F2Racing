using System.Collections.Generic;
using UnityEngine;

// The sun shadows on the real land (RealWorld.cs), printed into its land colour map at load (Lighting lane, Dec 14).
// Adi: every tree, building and element casts its shadow along the sun. Each shadow is the shape its object throws,
// offset and stretched away from the sun: a tree's crown (an ellipsoid: dark where the sun crosses the whole crown,
// lighter where it only grazes the rim), a forest-edge band, a far tree-line strip, a building (its footprint swept up
// to its height). The land's vertex bake then leaves these out (LightBake: roofNT once Printed), so the coarse 8-32 m
// land mesh no longer turns shadows into dark triangles and stars seen from above. One sun (WorldBuilder's), one
// darkness (the bake's own light model: LightBake.GroundShade, and darker still close under the thing that casts the
// shadow: it hides part of the sky as well), and max() where shadows meet (no double darkening).
// Cost: nothing per frame (the same texture, shader and sizes); a few ms at load (a byte per texel, freed after).
// Sources: RealWorld's card trees, bands, far strips and drawn buildings; the model trees (ModelLib.TreeFeet);
// Environment's "Trees" cards when the map has no vegetation of its own; and anything painted into the map with no mesh
// (scenery threads): Crown() for a painted tree or shrub, Block() for a painted roof, wall or hedge. Tops stay in the
// sun: a building's own footprint, texels painted as crowns (alpha 255) and TopCover. Off at night and on the plain
// fallback (no bake). DebugShots landshp=0: off (the old vertex-baked shadows, for A/B); landtrace=x,z: what shades that point.
public static class LandShadowPrint
{
    public static bool On = true;
    public static bool Printed { get; private set; }
    public static float LastMs { get; private set; }
    // optional: how much of the land at world (x, z) is a top seen from above (0..1: crowns or roofs painted into the map
    // that Block() does not know of, e.g. the Alpine Ring thread's Style.treeDiscs: RealWorld.CrownCoverAt). Set before
    // RealWorld's print; a shadow is printed only over the rest (a top is in the sun). Read for shaded texels only; cleared after.
    public static System.Func<float, float, float> TopCover;
    // DebugShots landtrace=x,z: every shadow shape whose texel box covers that world point is logged at load (what casts
    // a stray shadow there?). Off: one int compare per shape.
    public static bool Trace; public static float TraceX, TraceZ; static int ti = -1, tj = -1; static string tag;
    static Transform root; static Vector3 toSun;
    // dark[]: 0 = in the sun .. Full = the sun all gone (open shade: the sky's light only); above Full the sky's light
    // goes too (255 = none left): close under a crown or a wall, which hide part of the sky (the land's bake no longer
    // sees them: without this the printed shade was lighter than the bake's under every tree, Dec 15)
    const int Full = 160; const float SkyLv = 255 - Full;
    const float TreeSky = 0.7f, WallSky = 0.25f; // (how much of the sky goes at a tree's foot; under a wall or tree line, all along)
    static byte[] dark, top, darkPool, topPool; static List<int> boxPool; static bool poolClean; static int nx, nz; static float x0, z0, cx, cz, icx, icz, texel;
    static Vector2 dir; static float cot, reach; // away from the sun (horizontal); shadow length per metre of height
    static System.Func<float, float, float> ground;
    // the shade through a crown by where the ray crosses it (q = squared distance from the shadow's middle, 0 .. 1 at the
    // rim): 1 - exp(-k * chord), chord = 2 sqrt(1 - q), the same leaf density as LightBake's crown light (k = 2.4)
    static readonly float[] chord = new float[256]; static bool chordReady;
    static int crowns, blocks, strips; static readonly System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();
    static double tCards, tStrips, tBlocks; // (ms, for the log)
    static List<int> boxes; // (the texel box of every shadow drawn: i0, i1, j0, j1; End visits only these)
    // painted things handed in before the print starts (RealWorld paints the map before it prints)
    struct QCrown { public float x, z, h, r, d; }
    static readonly List<QCrown> qCrowns = new List<QCrown>(); static readonly List<float[]> qBlocks = new List<float[]>();

    // WorldBuilder, before RealWorld.Build: the sun and the world root (for Environment's own tree cards)
    public static void Prepare(Transform worldRoot, Vector3 towardsSun)
    {
        root = worldRoot; toSun = towardsSun.normalized; Printed = false; dark = null; top = null; TopCover = null;
        qCrowns.Clear(); qBlocks.Clear();
    }

    // a painted tree or shrub with no mesh (scenery): its crown radius and its height; shade density 0..1
    public static void Crown(float x, float z, float height, float radius, float dens = 0.85f)
    {
        if (height < 0.5f || radius < 0.2f) return;
        dens = Mathf.Clamp01(dens);
        if (dark != null) { float g = ground(x, z); Stamp(x, z, x, z, g, g + 0.62f * height, radius, 0.36f * height, dens); crowns++; }
        else if (On) qCrowns.Add(new QCrown { x = x, z = z, h = height, r = radius, d = dens });
    }
    // a painted building, wall or hedge with no mesh (scenery), or a drawn one (RealWorld): its footprint (n points of
    // xs / zs from o, either winding) and its height; minH > 0: a raised part (its underside). baseY given: the height
    // counts from that level (a drawn building stands on its lowest corner: on a slope its uphill end is lower over the
    // ground, down to nothing where the land covers it); else from the ground at every corner.
    public static void Block(float[] xs, float[] zs, int o, int n, float height, float minH = 0f, float baseY = float.NaN)
    {
        if (n < 3 || height < 0.5f || xs == null || zs == null) return;
        if (dark != null) { double t0 = sw.Elapsed.TotalMilliseconds; Prism(xs, zs, o, n, height, minH, baseY); tBlocks += sw.Elapsed.TotalMilliseconds - t0; return; }
        if (!On) return;
        var a = new float[2 * n + 3];
        for (int k = 0; k < n; k++) { a[2 * k] = xs[o + k]; a[2 * k + 1] = zs[o + k]; }
        a[2 * n] = height; a[2 * n + 1] = minH; a[2 * n + 2] = baseY; qBlocks.Add(a);
    }

    // RealWorld.LandTexture: the map's grid (texel (i, j) is at x0 + (i + 0.5) cx, z0 + (j + 0.5) cz) and its ground height
    public static bool Begin(int lnx, int lnz, float rx0, float rz0, float lcx, float lcz, System.Func<float, float, float> groundY)
    {
        Printed = false; dark = null; top = null; boxes = null;
        if (!On || !WorldBuilder.BakeReady || LightBake.Night || toSun.y < 0.05f) { TopCover = null; qCrowns.Clear(); qBlocks.Clear(); return false; }
        sw.Restart();
        float hl = Mathf.Sqrt(toSun.x * toSun.x + toSun.z * toSun.z);
        dir = hl > 1e-4f ? new Vector2(-toSun.x, -toSun.z) / hl : Vector2.right;
        cot = hl / toSun.y; reach = 90f; // (LightBake's sun march looks 90 m towards the sun at most: the same reach)
        nx = lnx; nz = lnz; x0 = rx0; z0 = rz0; cx = lcx; cz = lcz; icx = 1f / lcx; icz = 1f / lcz; texel = Mathf.Max(lcx, lcz); ground = groundY;
        // (how much of the sun each texel loses, 0 = all lit; a bit per texel for a building's own footprint, its roof in the
        // sun). Kept between loads and reused: End leaves every texel it drew cleared, so the shade map is all lit again
        // (no 3-4 MB of garbage per track load; a new size or a cut-short print starts fresh)
        int nt = nx * nz, nb = (nt + 7) >> 3;
        if (darkPool == null || darkPool.Length < nt || !poolClean) darkPool = new byte[nt];
        if (topPool == null || topPool.Length < nb) topPool = new byte[nb]; else System.Array.Clear(topPool, 0, nb);
        dark = darkPool; top = topPool; poolClean = false;
        if (boxPool == null) boxPool = new List<int>(1 << 16); else boxPool.Clear(); boxes = boxPool;
        if (!chordReady) { for (int i = 0; i < 256; i++) chord[i] = 1f - Mathf.Exp(-4.8f * Mathf.Sqrt(1f - (i + 0.5f) / 256f)); chordReady = true; }
        crowns = blocks = strips = 0; tCards = tStrips = tBlocks = 0;
        ti = Trace ? Mathf.FloorToInt((TraceX - x0) * icx) : -1; tj = Trace ? Mathf.FloorToInt((TraceZ - z0) * icz) : -1; tag = null;
        if (Trace) Debug.Log("LandShadowPrint trace at " + TraceX.ToString("F1") + ", " + TraceZ.ToString("F1") + ": texel " + ti + ", " + tj + ", ground " + groundY(TraceX, TraceZ).ToString("F2") + ", sun dir " + dir.x.ToString("F2") + ", " + dir.y.ToString("F2"));
        foreach (var q in qCrowns) Crown(q.x, q.z, q.h, q.r, q.d);
        foreach (var a in qBlocks) { int n = (a.Length - 3) / 2; BlockQ(a, n); }
        qCrowns.Clear(); qBlocks.Clear();
        return true;
    }
    static float[] qbx = new float[16], qbz = new float[16];
    static void BlockQ(float[] a, int n)
    {
        if (qbx.Length < n) { qbx = new float[n * 2]; qbz = new float[n * 2]; }
        for (int k = 0; k < n; k++) { qbx[k] = a[2 * k]; qbz[k] = a[2 * k + 1]; }
        Prism(qbx, qbz, 0, n, a[2 * n], a[2 * n + 1], a[2 * n + 2]);
    }

    // ---- card trees (Environment.EmitTree / EmitBand cards: CardVerts outline points each, crossed 2-3 per tree)
    static Vector3[] fc = new Vector3[4]; static float[] fa, ft;
    static Vector3[] cv = new Vector3[0]; static Vector2[] cuv = new Vector2[0];
    public static void Cards(List<Vector3> vl, List<Vector2> uvl)
    {
        if (dark == null || vl == null || uvl == null || vl.Count != uvl.Count) return;
        int K = Environment.CardVerts; if (vl.Count < K) return;
        if (fa == null || fa.Length != K) { fa = new float[K]; ft = new float[K]; }
        double t0 = sw.Elapsed.TotalMilliseconds;
        int vn = vl.Count; // (pooled copies: no garbage per buffer at load; the low-end gate counts the load's collections)
        if (cv.Length < vn) { cv = new Vector3[vn + (vn >> 1)]; cuv = new Vector2[vn + (vn >> 1)]; }
        vl.CopyTo(cv); uvl.CopyTo(cuv); var v = cv; var uv = cuv;
        float lx = 1e9f, lz = 1e9f, rx = 1e9f, rz = 1e9f, iK = 1f / K;
        for (int k = 0; k + K <= vn; k += K)
        {
            // one tree's 2-3 crossed cards follow each other round one trunk: the middle of a card's outline within 1.5 m of
            // the last tree's first card is that tree again, told before the frame is solved (two thirds of the solves)
            float sx = 0f, sz = 0f, su = 0f, sv = 0f;
            for (int i = 0; i < K; i++) { sx += v[k + i].x; sz += v[k + i].z; su += uv[k + i].x; sv += uv[k + i].y; }
            sx *= iK; sz *= iK;
            int c0 = (int)EnvTex.CardAt(new Vector2(su * iK, sv * iK));
            if (c0 != 6 && c0 != 7) { if ((sx - rx) * (sx - rx) + (sz - rz) * (sz - rz) < 2.25f) continue; rx = sx; rz = sz; }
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
                crowns++; continue;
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
            crowns++;
        }
        tCards += sw.Elapsed.TotalMilliseconds - t0;
    }

    // ---- the model trees (ModelLib: foot x, foot y, z, height; crown width): LightBake.CrownLight's ellipsoid
    static void Models()
    {
        var feet = ModelLib.TreeFeet; var wid = ModelLib.TreeWidth;
        for (int k = 0; k < feet.Count && k < wid.Count; k++)
        {
            var f = feet[k];
            Stamp(f.x, f.z, f.x, f.z, f.y, f.y + f.w * 0.62f, Mathf.Max(wid[k] * 0.45f, 0.3f), Mathf.Max(f.w * 0.36f, 0.3f), 0.9f);
            crowns++;
        }
    }

    // a crown's shadow: an ellipsoid (radius R across, V up and down, centre at height hc) swept from (ax, az) to (bx, bz)
    // (one point for a tree), standing on ground at g; drawn where it lands, along the sun, with max() (shade is shade:
    // two crowns' shadows do not add up). A single tree also gets its trunk's thin shadow, from the foot to the crown's.
    static void Stamp(float ax, float az, float bx, float bz, float g, float hc, float R, float V, float dens)
    {
        // where the crown's middle lands (the ground's height there, twice: slopes)
        float h = hc - g; if (h <= 0.2f) return;
        float d = h * cot; if (d > reach) return;
        float mx = (ax + bx) * 0.5f, mz = (az + bz) * 0.5f;
        float gy = ground(mx + dir.x * d, mz + dir.y * d); d = Mathf.Clamp((hc - gy) * cot, 0f, reach);
        gy = ground(mx + dir.x * d, mz + dir.y * d); d = Mathf.Clamp((hc - gy) * cot, 0f, reach);
        float ox = dir.x * d, oz = dir.y * d;
        // the rim fades over the penumbra (the sun's disc widens it with the distance, as LightBake.SunSoft) or most of a
        // texel, whichever is wider, centred on the crown's own outline: round, smooth edges (half a texel showed the
        // texel grid as steps round every crown from above)
        float e = Mathf.Max(0.35f + 0.035f * d, 0.9f * texel);
        float L = Mathf.Sqrt(R * R + V * V * cot * cot);
        // the sky the tree hides: most at its foot, none a little over a tree's height out
        float iLen = 1f / Mathf.Max(1.15f * (h + V), 1f), amp = SkyLv * TreeSky * dens;
        if (ax == bx && az == bz && h > 2.5f)
        {
            // the trunk and the low branches: from the foot to the crown's shadow, as narrow as the map can draw without
            // breaking up (half a texel each side at half strength), so the shadow starts at the tree and not metres away
            float et = 0.9f * texel, hw = Mathf.Max(0.5f * texel, 0.12f * R), rt = hw + 0.5f * et, dt = d - 0.6f * L;
            if (dt > hw + 0.5f)
                Capsule(ax + dir.x * hw, az + dir.y * hw, ax + dir.x * dt, az + dir.y * dt, rt, rt, et, 0.95f, amp, 1f - hw * iLen, rt * iLen, (dt - hw) * iLen);
        }
        Capsule(ax + ox, az + oz, bx + ox, bz + oz, R + 0.5f * e, L + 0.5f * e, e, dens, amp, 1f - d * iLen, (L + 0.5f * e) * iLen, 0f);
    }
    // an ellipse (half width Rw across the sun, L along it, its rim fading over e) swept from a to b, into dark[].
    // amp > 0: the sky's light goes as well, by q = q0 - qU * (the way along the sun from the segment, in L)
    // - qT * (the way along the segment, 0..1): 1 at the caster's foot, 0 where it no longer hides the sky
    static void Capsule(float ax, float az, float bx, float bz, float Rw, float L, float e, float dens, float amp = 0f, float q0 = 0f, float qU = 0f, float qT = 0f)
    {
        float iL = 1f / L, iR = 1f / Rw, rim = Rw / e;
        // the segment in the shadow's own frame (u along the sun, w across), scaled to a unit circle
        float sux = (bx - ax) * dir.x + (bz - az) * dir.y, swx = -(bx - ax) * dir.y + (bz - az) * dir.x;
        float qu = sux * iL, qw = swx * iR, qq = qu * qu + qw * qw, iqq = qq > 1e-8f ? 1f / qq : 0f;
        // bounds: the segment's box grown by the ellipse's reach in x and z
        float ex = Mathf.Sqrt(L * L * dir.x * dir.x + Rw * Rw * dir.y * dir.y), ez = Mathf.Sqrt(L * L * dir.y * dir.y + Rw * Rw * dir.x * dir.x);
        int i0 = Mathf.Max(0, (int)((Mathf.Min(ax, bx) - ex - x0) * icx)), i1 = Mathf.Min(nx - 1, (int)((Mathf.Max(ax, bx) + ex - x0) * icx));
        int j0 = Mathf.Max(0, (int)((Mathf.Min(az, bz) - ez - z0) * icz)), j1 = Mathf.Min(nz - 1, (int)((Mathf.Max(az, bz) + ez - z0) * icz));
        if (i0 > i1 || j0 > j1) return;
        boxes.Add(i0); boxes.Add(i1); boxes.Add(j0); boxes.Add(j1);
        if (ti >= i0 && ti <= i1 && tj >= j0 && tj <= j1)
            Debug.Log("LandShadowPrint trace: crown / trunk from " + ax.ToString("F1") + ", " + az.ToString("F1") + " to " + bx.ToString("F1") + ", " + bz.ToString("F1") + ", across " + Rw.ToString("F1") + ", along " + L.ToString("F1") + ", dens " + dens.ToString("F2"));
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
                float lev = Full;
                if (amp > 0f) { float q = q0 - qU * ru - qT * t; if (q > 0f) lev += amp * (q > 1f ? 1f : q); }
                int sh = (int)(lev * dens * chord[(int)(r2 * 256f)] * f);
                if (sh > dark[row + i]) dark[row + i] = (byte)sh;
            }
        }
    }

    // ---- a building (any footprint): the footprint with every corner moved to where its top's shadow lands, and the sweep
    // of every edge on the side away from the sun between them; filled as one shape (no seams), with soft, exact edges
    static readonly float[] q4x = new float[4], q4z = new float[4];
    static float[] p0x = new float[16], p0z = new float[16], p1x = new float[16], p1z = new float[16];
    static void Prism(float[] xs, float[] zs, int o, int n, float H, float minH, float baseY)
    {
        float a2 = 0f;
        for (int k = 0; k < n; k++) { int l = k + 1 == n ? o : o + k + 1; a2 += (xs[o + k] - xs[o]) * (zs[l] - zs[o]) - (xs[l] - xs[o]) * (zs[o + k] - zs[o]); }
        if (a2 * a2 < 1e-4f) return;
        float sg = a2 > 0f ? 1f : -1f;
        if (p0x.Length < n) { p0x = new float[n * 2]; p0z = new float[n * 2]; p1x = new float[n * 2]; p1z = new float[n * 2]; }
        bool abs = !float.IsNaN(baseY), raised = minH > 0.5f && minH < H - 0.5f, sunk = false; float far = 0f;
        for (int k = 0; k < n; k++)
        {
            float x = xs[o + k], z = zs[o + k], g = abs ? ground(x, z) - baseY : 0f; // (the land over the building's base here)
            if (g > H - 0.05f) sunk = true;
            float d1 = Mathf.Clamp((H - g) * cot, 0f, reach), d0 = raised ? Mathf.Clamp((minH - g) * cot, 0f, d1) : 0f;
            p0x[k] = x + dir.x * d0; p0z[k] = z + dir.y * d0; p1x[k] = x + dir.x * d1; p1z[k] = z + dir.y * d1;
            if (d1 > far) far = d1;
        }
        if (ti >= 0)
        {
            tag = "building, height " + H.ToString("F1") + ", from " + minH.ToString("F1") + ", base " + baseY.ToString("F2") + ", corners (x, z, land, shadow m):";
            for (int k = 0; k < n; k++)
                tag += " " + xs[o + k].ToString("F1") + ", " + zs[o + k].ToString("F1") + ", " + ground(xs[o + k], zs[o + k]).ToString("F2") + ", " + Mathf.Sqrt((p1x[k] - xs[o + k]) * (p1x[k] - xs[o + k]) + (p1z[k] - zs[o + k]) * (p1z[k] - zs[o + k])).ToString("F1") + ";";
        }
        if (far > 0.2f)
        {
            ne = 0;
            ShapePoly(p1x, p1z, 0, n, 0f, 0f);
            if (raised) ShapePoly(p0x, p0z, 0, n, 0f, 0f);
            for (int k = 0; k < n; k++)
            {
                int l = k + 1 == n ? 0 : k + 1;
                float ex = xs[o + l] - xs[o + k], ez = zs[o + l] - zs[o + k];
                if ((ez * dir.x - ex * dir.y) * sg <= 0f) continue; // (an edge facing the sun: its sweep is under the building)
                q4x[0] = p0x[k]; q4z[0] = p0z[k]; q4x[1] = p0x[l]; q4z[1] = p0z[l];
                q4x[2] = p1x[l]; q4z[2] = p1z[l]; q4x[3] = p1x[k]; q4z[3] = p1z[k];
                ShapePoly(q4x, q4z, 0, 4, 0f, 0f);
            }
        }
        else ne = 0;
        // its own footprint is no shadow (a hole in the shape) and its roof stays lit; a raised part shades the ground under it
        if (!raised) ShapePoly(xs, zs, o, n, 0f, 0f, true);
        // (a building on a slope can end under the land: where the land is over its top there is no wall and no roof)
        sunkY = sunk ? baseY + H - 0.05f : float.PositiveInfinity;
        ShapeFill(Full + SkyLv * WallSky);
        sunkY = float.PositiveInfinity;
        blocks++;
    }

    // ---- the far tree-line strips (RealWorld.TreeLine: upright fans, base on the ground): each strip's triangles cast along
    // the sun onto the ground (a vertex y above its ground lands y cot further) and filled as one shape
    static readonly float[] fx = new float[49], fz = new float[49];
    static float[] spx = new float[0], spz = new float[0];
    public static void Strips(List<Vector3> v, List<int> tri)
    {
        if (dark == null || v == null || tri == null) return;
        double t0 = sw.Elapsed.TotalMilliseconds;
        int n = v.Count; if (spx.Length < n) { spx = new float[n]; spz = new float[n]; } var px = spx; var pz = spz; // (pooled)
        for (int k = 0; k < n; k++)
        {
            var q = v[k]; float h = Mathf.Max(0f, q.y - ground(q.x, q.z)), d = Mathf.Min(h * cot, reach);
            px[k] = q.x + dir.x * d; pz[k] = q.z + dir.y * d;
        }
        // a strip's triangles are a fan round its first index, each sharing an edge with the one before: the fan's outline
        // is one polygon (the centre, then the rim), a third of the edges of its triangles and no seams
        const int Max = 48; int cnt = 0, fan = -1, first = -1, last = -1;
        if (ti >= 0) tag = "far tree line";
        for (int k = 0; k + 2 < tri.Count; k += 3, strips++)
        {
            int a = tri[k], b = tri[k + 1], c = tri[k + 2];
            if (a == fan && b == last && cnt < Max) { fx[cnt] = px[c]; fz[cnt] = pz[c]; cnt++; last = c; continue; }
            if (a == fan && c == first && cnt < Max)
            {
                // (listed the other way round: the new rim point goes in front, after the centre)
                for (int q = cnt; q > 1; q--) { fx[q] = fx[q - 1]; fz[q] = fz[q - 1]; }
                fx[1] = px[b]; fz[1] = pz[b]; cnt++; first = b; continue;
            }
            if (cnt >= 3) { ne = 0; ShapePoly(fx, fz, 0, cnt, 0f, 0f); ShapeFill(0.9f * (Full + SkyLv * WallSky)); }
            fx[0] = px[a]; fz[0] = pz[a]; fx[1] = px[b]; fz[1] = pz[b]; fx[2] = px[c]; fz[2] = pz[c];
            cnt = 3; fan = a; first = b; last = c;
        }
        if (cnt >= 3) { ne = 0; ShapePoly(fx, fz, 0, cnt, 0f, 0f); ShapeFill(0.9f * (Full + SkyLv * WallSky)); }
        ne = 0; tStrips += sw.Elapsed.TotalMilliseconds - t0;
    }

    // ---- shapes: polygons filled together by the non-zero rule (their union), coverage from two rows of samples per
    // texel row, each span's overlap with a texel taken exactly across (smooth edges, no stair steps, no seams)
    static float[] ea = new float[5 * 64]; static int ne;
    static float[] cxs = new float[64], cws = new float[64], rowCov = new float[64];
    static void ShapePoly(float[] xs, float[] zs, int o, int n, float sx, float sz, bool hole = false)
    {
        float a2 = 0f; // (twice the area, relative to the first point: float precision far from the origin)
        for (int k = 0; k < n; k++) { int l = k + 1 == n ? o : o + k + 1; a2 += (xs[o + k] - xs[o]) * (zs[l] - zs[o]) - (xs[l] - xs[o]) * (zs[o + k] - zs[o]); }
        if (a2 * a2 < 1e-6f) return;
        float w = a2 > 0f ? 1f : -1f; // (every polygon counted the same way round)
        if (ea.Length < (ne + n) * 5) System.Array.Resize(ref ea, (ne + n) * 10);
        for (int k = 0; k < n; k++)
        {
            int l = k + 1 == n ? o : o + k + 1;
            float az = zs[o + k] + sz, bz = zs[l] + sz; if (az == bz) continue; // (level: never crossed)
            int q = ne * 5; ea[q] = xs[o + k] + sx; ea[q + 1] = az; ea[q + 2] = xs[l] + sx; ea[q + 3] = bz; ea[q + 4] = (bz > az ? w : -w) * (hole ? HoleW : 1f); ne++;
        }
    }
    const float HoleW = 1024f; // (a hole polygon's edges carry this weight: told from the shape's own by size, summed apart)
    static float[] rowHole = new float[64];
    static float sunkY = float.PositiveInfinity; // (Prism: the top of a building that ends under the land, else none)
    // fills the shape (the union of its polygons, non-zero rule) less its hole polygons. A texel partly in a hole (a
    // building's footprint: the wall runs through it) takes the shade of the part outside the hole, so the ground at a
    // wall's foot is as dark as the shadow there and stays lit on the sun's side; a texel all in the hole is a top (lit)
    static void ShapeFill(float lev)
    {
        if (ne == 0) return;
        float mnx = 1e9f, mxx = -1e9f, mnz = 1e9f, mxz = -1e9f;
        for (int e = 0; e < ne; e++)
        {
            int q = e * 5;
            mnx = Mathf.Min(mnx, Mathf.Min(ea[q], ea[q + 2])); mxx = Mathf.Max(mxx, Mathf.Max(ea[q], ea[q + 2]));
            mnz = Mathf.Min(mnz, Mathf.Min(ea[q + 1], ea[q + 3])); mxz = Mathf.Max(mxz, Mathf.Max(ea[q + 1], ea[q + 3]));
        }
        int i0 = Mathf.Max(0, Mathf.FloorToInt((mnx - x0) * icx)), i1 = Mathf.Min(nx - 1, Mathf.FloorToInt((mxx - x0) * icx));
        int j0 = Mathf.Max(0, Mathf.FloorToInt((mnz - z0) * icz)), j1 = Mathf.Min(nz - 1, Mathf.FloorToInt((mxz - z0) * icz));
        if (i0 > i1 || j0 > j1) return;
        boxes.Add(i0); boxes.Add(i1); boxes.Add(j0); boxes.Add(j1);
        if (ti >= i0 && ti <= i1 && tj >= j0 && tj <= j1)
            Debug.Log("LandShadowPrint trace: shape " + mnx.ToString("F1") + " .. " + mxx.ToString("F1") + ", " + mnz.ToString("F1") + " .. " + mxz.ToString("F1") + ": " + tag);
        if (rowCov.Length < i1 - i0 + 2) { rowCov = new float[(i1 - i0 + 2) * 2]; rowHole = new float[(i1 - i0 + 2) * 2]; }
        if (cxs.Length < ne) { cxs = new float[ne * 2]; cws = new float[ne * 2]; }
        for (int j = j0; j <= j1; j++)
        {
            bool any = false;
            for (int s = 0; s < 2; s++)
            {
                float z = z0 + (j + 0.25f + 0.5f * s) * cz;
                int m = 0;
                for (int e = 0; e < ne; e++)
                {
                    int q = e * 5; float az = ea[q + 1], bz = ea[q + 3];
                    if ((az <= z) == (bz <= z)) continue;
                    float x = ea[q] + (z - az) * (ea[q + 2] - ea[q]) / (bz - az), w = ea[q + 4];
                    int p = m++;
                    while (p > 0 && cxs[p - 1] > x) { cxs[p] = cxs[p - 1]; cws[p] = cws[p - 1]; p--; }
                    cxs[p] = x; cws[p] = w;
                }
                float wind = 0f, hol = 0f, xl = 0f, xh = 0f; bool inS = false, inH = false;
                for (int c = 0; c < m; c++)
                {
                    float w = cws[c];
                    if (w > 512f || w < -512f) hol += w; else wind += w;
                    bool nowH = hol != 0f, nowS = wind != 0f && !nowH;
                    if (nowS && !inS) xl = cxs[c]; else if (!nowS && inS) { Span(rowCov, xl, cxs[c], i0, i1); any = true; }
                    if (nowH && !inH) xh = cxs[c]; else if (!nowH && inH) { Span(rowHole, xh, cxs[c], i0, i1); any = true; }
                    inS = nowS; inH = nowH;
                }
            }
            if (!any) continue;
            int row = j * nx;
            for (int i = i0; i <= i1; i++)
            {
                float c = rowCov[i - i0], h = rowHole[i - i0];
                if (c <= 0f && h <= 0f) continue;
                rowCov[i - i0] = 0f; rowHole[i - i0] = 0f; int k = row + i;
                if (h > 0f && sunkY < 1e9f && ground(x0 + (i + 0.5f) * cx, z0 + (j + 0.5f) * cz) > sunkY) h = 0f; // (land over the building here)
                if (h >= 0.95f) { top[k >> 3] |= (byte)(1 << (k & 7)); continue; }
                if (c <= 0f) continue;
                if (h > 0f) c /= 1f - h; // (the share of the texel's open part that is in the shadow)
                int sh = (int)(lev * (c > 1f ? 1f : c));
                if (sh > dark[k]) dark[k] = (byte)sh;
            }
        }
    }
    // one sample row's span from xl to xr: half a texel's worth of cover per texel it fully crosses, its share at the ends
    static void Span(float[] cov, float xl, float xr, int i0, int i1)
    {
        float ul = Mathf.Max((xl - x0) * icx, i0), ur = Mathf.Min((xr - x0) * icx, i1 + 1f);
        if (ur <= ul) return;
        int ia = (int)ul, ib = (int)ur;
        if (ia == ib) { cov[ia - i0] += (ur - ul) * 0.5f; return; }
        cov[ia - i0] += (ia + 1 - ul) * 0.5f;
        for (int i = ia + 1; i < ib; i++) cov[i - i0] += 0.5f;
        if (ib <= i1) cov[ib - i0] += (ur - ib) * 0.5f;
    }

    // ---- the end: the model trees and Environment's cards, then the shade into the colour map (sRGB bytes). In full
    // shade a flat open texel keeps only the sky's light: LightBake.GroundShade, the same light model as the bake. Tops
    // (a building's own footprint, crowns painted into the map: alpha 255, TopCover) stay in the sun.
    public static void End(Color32[] px)
    {
        if (dark == null) return;
        double tm = sw.Elapsed.TotalMilliseconds;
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
        tm = sw.Elapsed.TotalMilliseconds - tm;
        double ta = sw.Elapsed.TotalMilliseconds;
        // 256 levels per channel, linear light -> sRGB byte factor (8.8 fixed point)
        Color sh = LightBake.GroundShade(toSun);
        var lr = new int[256]; var lg = new int[256]; var lb = new int[256];
        for (int s = 0; s < 256; s++)
        {
            // up to Full the sun goes (lit -> open shade), past it the sky's light as well
            float t = s <= Full ? 1f - s / (float)Full : 0f, k = s <= Full ? 1f : 1f - (s - Full) / SkyLv;
            lr[s] = (int)(256f * Mathf.Pow(Mathf.Lerp(sh.r * k, 1f, t), 1f / 2.2f) + 0.5f);
            lg[s] = (int)(256f * Mathf.Pow(Mathf.Lerp(sh.g * k, 1f, t), 1f / 2.2f) + 0.5f);
            lb[s] = (int)(256f * Mathf.Pow(Mathf.Lerp(sh.b * k, 1f, t), 1f / 2.2f) + 0.5f);
        }
        int shaded = 0; var cover = TopCover; TopCover = null;
        // (only the boxes that were drawn into, not the whole map; a texel done is cleared, so boxes may overlap)
        if (px.Length >= dark.Length)
            for (int q = 0; q + 3 < boxes.Count; q += 4)
            {
                int i0 = boxes[q], i1 = boxes[q + 1], j1 = boxes[q + 3];
                for (int j = boxes[q + 2]; j <= j1; j++)
                    for (int k = j * nx + i0, ke = j * nx + i1; k <= ke; k++)
                    {
                        int s = dark[k]; if (s == 0) continue;
                        dark[k] = 0;
                        if ((top[k >> 3] & (1 << (k & 7))) != 0) continue;
                        var c = px[k];
                        if (c.a > 170) { s = s * (255 - (c.a - 170) * 3) / 255; if (s <= 0) continue; } // (painted crowns: tops)
                        if (cover != null)
                        {
                            float tc = cover(x0 + (k - j * nx + 0.5f) * cx, z0 + (j + 0.5f) * cz);
                            if (tc > 0f) { s = (int)(s * (1f - Mathf.Min(tc, 1f))); if (s <= 0) continue; }
                        }
                        c.r = (byte)((c.r * lr[s]) >> 8); c.g = (byte)((c.g * lg[s]) >> 8); c.b = (byte)((c.b * lb[s]) >> 8);
                        px[k] = c; shaded++;
                    }
            }
        poolClean = px.Length >= dark.Length; // (every drawn texel was cleared above)
        dark = null; top = null; ground = null; boxes = null; Printed = true;
        LastMs = (float)sw.Elapsed.TotalMilliseconds;
        Debug.Log("LandShadowPrint: " + crowns + " crowns, " + blocks + " buildings, " + strips + " strip triangles, " + shaded + " texels in shade (" + nx + "x" + nz + "), sun x " + cot.ToString("F2") + ", " + LastMs.ToString("F1")
                  + " ms (cards " + tCards.ToString("F1") + ", strips " + tStrips.ToString("F1") + ", buildings " + tBlocks.ToString("F1") + ", models " + tm.ToString("F1") + ", into the map " + (sw.Elapsed.TotalMilliseconds - ta).ToString("F1") + ")");
    }
}
