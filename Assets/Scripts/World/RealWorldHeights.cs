// RealWorldHeights.cs — ground heights (dunes, water), how deep each point is in the woods, terrain detail per chunk. Part of RealWorld (partial class), moved out of RealWorld.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    // dune ridges (ridged noise, two scales) on grass, sand, scrub and wetland past the circuit's own ground
    static float Dune(float x, float z, float fine = 1f)
    {
        // (value noise sits near 0.5, so a plain ridged term was a raised plateau: rolling hills of two sizes, plus
        // sharper crests where a third field peaks; about +-10 m, the dunes round Sand Dunes reach 20-30 m)
        // fine < 1 (far from the track): less of the small dunes and sharp crests. The far terrain chunks step 32-64 m,
        // so a 48 m dune became one big lit / shaded triangle: dark facets all over the aerial view
        float n1 = Noise(x / 140f + 0.37f * z / 140f, z / 140f, 91) - 0.5f, n2 = Noise(x / 48f, z / 48f + 0.4f * x / 48f, 93) - 0.5f;
        float r = 1f - Mathf.Abs(2f * Noise(x / 85f - 0.3f * z / 85f, z / 85f, 95) - 1f);
        return 26f * n1 + (8f * n2 + 6f * r * r * r) * fine - 2.5f;
    }
    static float Undulation(float x, float z, float d)
    {
        if (sty.dunes) return 0f; // (DunePass)
        float far = Smooth((d - c0 - 20f) / 300f);
        if (far <= 0f) return 0f;
        int kind = KindAt(x, z, out _);
        if (kind == 5) return 0f;
        float s = (Noise(x / 410f, z / 410f, 71) - 0.5f) * 4.2f + (Noise(x / 125f + 3.1f, z / 125f, 73) - 0.5f) * 1.6f;
        if (kind == 2) s *= 0.6f; // farmland is levelled
        return s * und * far;
    }
    static void Heights()
    {
        und = street || env == null ? 0f : Mathf.Clamp(env.rough / 1.2f, 0.4f, 1.8f);

        int n = gnx * gnz; gGround = new float[n]; gW = new float[n];
        var hf = WorldBuilder.Height; float lowR = B * 1.1f + 2f;
        for (int j = 0; j < gnz; j++)
        {
            float z = rz0 + j * B;
            for (int i = 0; i < gnx; i++)
            {
                float x = rx0 + i * B; int k = j * gnx + i;
                float y = HasTerrain ? D.Terrain(x, z) : (hf == null ? -0.1f : WorldBuilder.H(x, z) - 0.15f);
                float d = Dist(x, z);
                if (und > 0f) y += Undulation(x, z, d);
                if (HasTerrain)
                {
                    float e = Mathf.Min(Mathf.Min(x - rx0, rx1 - x), Mathf.Min(z - rz0, rz1 - z));
                    if (e < 250f) y = Mathf.Lerp(edgeLevel, y, Smooth(e / 250f));
                }
                float w = Smooth((d - c0) / ramp);
                if (w < 1f)
                {
                    // the circuit's own ground: below every road within reach of this cell
                    float tb = hf == null ? -0.1f : (d < c0 + B ? Lowest(hf, x, z, lowR) : (float)hf.Sample(x, z)) - 0.12f;
                    y = d < c0 ? tb : Mathf.Lerp(tb, y, w);
                }
                float dp = PadDist(x, z);
                if (dp < 70f) { float wp = Smooth((dp - 12f) / 55f); y = Mathf.Lerp(padLevel - 0.1f, y, wp); w = Mathf.Min(w, wp); }
                if (Waterfront.HasWater && Waterfront.InWater(x, z)) { y = SeaBed; w = 0f; }
                gGround[k] = y; gW[k] = w;
            }
        }
        if (sty.dunes && !street) DunePass();
    }
    static void DunePass()
    {
        int n = gnx * gnz; var w = new float[n]; var t = new float[n];
        for (int j = 0; j < gnz; j++)
            for (int i = 0; i < gnx; i++)
            {
                int kd = KindAt(rx0 + i * B, rz0 + j * B, out _);
                w[j * gnx + i] = kd == 0 || kd == 1 || kd == 6 || kd == 8 || kd == 10 ? 1f : 0f;
            }
        int r = Mathf.Max(2, Mathf.RoundToInt(25f / B));
        for (int pass = 0; pass < 2; pass++)
        {
            for (int j = 0; j < gnz; j++) // along x
            {
                float acc = 0f; int row = j * gnx;
                for (int i = -r; i <= r; i++) acc += w[row + Mathf.Clamp(i, 0, gnx - 1)];
                for (int i = 0; i < gnx; i++)
                {
                    t[row + i] = acc / (2 * r + 1);
                    acc += w[row + Mathf.Min(gnx - 1, i + r + 1)] - w[row + Mathf.Max(0, i - r)];
                }
            }
            for (int i = 0; i < gnx; i++) // along z
            {
                float acc = 0f;
                for (int j = -r; j <= r; j++) acc += t[Mathf.Clamp(j, 0, gnz - 1) * gnx + i];
                for (int j = 0; j < gnz; j++)
                {
                    w[j * gnx + i] = acc / (2 * r + 1);
                    acc += t[Mathf.Min(gnz - 1, j + r + 1) * gnx + i] - t[Mathf.Max(0, j - r) * gnx + i];
                }
            }
        }
        float lo = 0f, hi = 0f; int cnt = 0;
        for (int j = 0; j < gnz; j++)
            for (int i = 0; i < gnx; i++)
            {
                int k = j * gnx + i;
                float x = rx0 + i * B, z = rz0 + j * B, d = Dist(x, z);
                float wk = w[k] * Smooth((d - c0 - 2f) / 40f) * gW[k];
                w[k] = wk; if (wk < 0.01f) continue;
                float e = Mathf.Min(Mathf.Min(x - rx0, rx1 - x), Mathf.Min(z - rz0, rz1 - z));
                // (away from the track the dunes flatten a little, ~0.5 past ~700 m: the real dune field rolls gently from
                // above, and the 30-40 m crests cast big dark shadow blots over the aerial view)
                float far = Smooth((d - c0 - 250f) / 450f);
                float h = Dune(x, z, 1f - 0.65f * far) * (1f - 0.5f * far), near = 1f - Smooth((d - c0 - 90f) / 220f);
                // (a smooth |h|: the hollows near the track turn into lower banks, with no crease where h crosses 0)
                if (near > 0f) h = Mathf.Lerp(h, (Mathf.Sqrt(h * h + 9f) - 3f) * 0.85f + 1.2f, near);
                float off = h * wk * Smooth(e / 250f);
                gGround[k] += off; lo = Mathf.Min(lo, off); hi = Mathf.Max(hi, off); cnt++;
            }
        gDune = w; DuneStat = cnt + " cells " + lo.ToString("F0") + ".." + hi.ToString("F0") + " m";
    }
    // the dune shrub clumps' share at a point (the dunes block's own noise: 1 in a clump, 0 on grass or sand)
    static float DuneScrub(float x, float z)
    {
        int tk = Texel(x, z); if (tk < 0 || (lflag[tk] & 7) != 0) return 0f;
        int kd = lid[tk] == 0 ? 0 : D.aKind[lid[tk] - 1]; if (kd != 0 && kd != 10) return 0f; // (clumps on dune grass only)
        float nb = noiseTab[(((int)(z * 0.9f - 0.21f * x + 11f) & 255) << 8) + ((int)(x * 0.9f + 0.27f * z + 53f) & 255)];
        float ns = noiseTab[(((int)(z * 0.45f + 0.3f * x + 71f) & 255) << 8) + ((int)(x * 0.45f - 0.25f * z + 29f) & 255)];
        return Smooth((DuneShrubAt - ns) / 0.07f) * (1f - Smooth((nb - DuneSandAt) / 0.07f) * 0.8f);
    }
    // painted shadows on the dune land (Adi, Dec 14: every element's shadow along the sun): the ground offset towards the
    // sun per metre of height, from the world sun (Sky.Setup sets RenderSettings.sun, time of day applied, before
    // RealWorld.Build), and the shadow's strength (none at night or under a sun too high to cast one; capped at 3 x the
    // height for a low sun). Load time only.
    static float DuneSun(out Vector2 perM)
    {
        perM = Vector2.zero; var s = RenderSettings.sun; if (s == null || TimeOfDay.Night) return 0f; // (at night: the moon, no shadows)
        Vector3 to = -s.transform.forward; float hor = Mathf.Sqrt(to.x * to.x + to.z * to.z);
        if (to.y < 0.05f || hor < 0.05f) return 0f;
        float len = Mathf.Min(hor / to.y, 3f);
        perM = new Vector2(to.x / hor * len, to.z / hor * len);
        return Mathf.Clamp01((s.intensity - 0.3f) / 0.8f);
    }
    // dune lakes (load time, LandTexture): 1 on the water's grid points, blurred ~16 m out over the banks, for the reed and
    // willow belts round them (refs/sanddunes: every pond in the dunes sits in a ring of dense reed and scrub)
    static float[] WaterNear()
    {
        int n = gnx * gnz; var w = new float[n]; var t = new float[n]; bool any = false;
        for (int j = 0; j < gnz; j++)
            for (int i = 0; i < gnx; i++)
                if (KindAt(rx0 + i * B, rz0 + j * B, out _) == 5) { w[j * gnx + i] = 1f; any = true; }
        if (!any) return null;
        int r = Mathf.Max(1, Mathf.RoundToInt(10f / B));
        for (int pass = 0; pass < 2; pass++)
        {
            for (int j = 0; j < gnz; j++) // along x
            {
                float acc = 0f; int row = j * gnx;
                for (int i = -r; i <= r; i++) acc += w[row + Mathf.Clamp(i, 0, gnx - 1)];
                for (int i = 0; i < gnx; i++)
                {
                    t[row + i] = acc / (2 * r + 1);
                    acc += w[row + Mathf.Min(gnx - 1, i + r + 1)] - w[row + Mathf.Max(0, i - r)];
                }
            }
            for (int i = 0; i < gnx; i++) // along z
            {
                float acc = 0f;
                for (int j = -r; j <= r; j++) acc += t[Mathf.Clamp(j, 0, gnz - 1) * gnx + i];
                for (int j = 0; j < gnz; j++)
                {
                    w[j * gnx + i] = acc / (2 * r + 1);
                    acc += t[Mathf.Min(gnz - 1, j + r + 1) * gnx + i] - t[Mathf.Max(0, j - r) * gnx + i];
                }
            }
        }
        return w;
    }

    // lowest of the circuit's ground at the point and four points round it (HeightField.Lowest takes 17 samples)
    static float Lowest(HeightField hf, float x, float z, float r)
    {
        double lo = hf.Sample(x, z);
        lo = System.Math.Min(lo, hf.Sample(x + r, z)); lo = System.Math.Min(lo, hf.Sample(x - r, z));
        lo = System.Math.Min(lo, hf.Sample(x, z + r)); lo = System.Math.Min(lo, hf.Sample(x, z - r));
        return (float)lo;
    }

    // water level of each lake / river / sea polygon, and the ground carved below it
    static void Water()
    {
        waterL = new float[D.aN];
        for (int p = 0; p < D.aN; p++) waterL[p] = float.NaN;
        var hs = new List<float>();
        for (int p = 0; p < D.aN; p++)
        {
            int n = D.aCnt[p], o = D.aOff[p];
            if (n < 3 || D.aKind[p] != 5) continue;
            hs.Clear(); bool harbour = false; float corr = float.MaxValue;
            int stride = Mathf.Max(1, n / 400);
            for (int k = 0; k < n; k += stride)
            {
                float x = D.aX[o + k], z = D.aZ[o + k];
                if (x < rx0 || x > rx1 || z < rz0 || z > rz1) continue;
                float g = Ground(x, z); hs.Add(g);
                if (Waterfront.HasWater && Waterfront.InWater(x, z)) harbour = true;
                if (Bilinear(gW, x, z) < 1f) corr = Mathf.Min(corr, g - 0.45f);
            }
            if (hs.Count == 0) continue;
            hs.Sort();
            float L = Mathf.Min(hs[(int)(hs.Count * 0.15f)] - 0.3f, corr);
            if (harbour) L = 1.0f; // the harbour's own water level (WorldBuilder: Waterfront.BuildWater(root, 1.0f))
            waterL[p] = L;
        }
        for (int j = 0; j < gnz; j++)
            for (int i = 0; i < gnx; i++)
            {
                int k = j * gnx + i; if (gW[k] <= 0f) continue;
                int kind = KindAt(rx0 + i * B, rz0 + j * B, out int id);
                if (kind != 5 || float.IsNaN(waterL[id - 1])) continue;
                float target = waterL[id - 1] - 1.8f;
                // (the dune ponds right by the track, Sand Dunes's the banked hairpin infield: the ramp's half weight left the bed
                // above the water, a dark empty pit; past the circuit's own ground (c0) they are carved in full)
                float cw = sty.dunes ? Mathf.Max(gW[k], Smooth((Dist(rx0 + i * B, rz0 + j * B) - c0 - 4f) / 10f)) : gW[k];
                if (gGround[k] > target) gGround[k] = Mathf.Lerp(gGround[k], target, cw);
            }
    }

    // ---------------------------------------------------------------- woods: how deep into the forest polygons each grid point is
    static float CanopyHeight()
    {
        if (env.canopy > 0) return env.canopy;
        return Mathf.Max(6f, BaseH(env.tree) * env.treeSize * 0.85f);
    }
    static float BaseH(TreeKind k) => k == TreeKind.Spruce ? 15f : k == TreeKind.Pine ? 9.6f : k == TreeKind.Palm ? 9.4f : k == TreeKind.Scrub ? 2.2f : 10f;
    static void Canopy()
    {
        int n = gnx * gnz; gCan = new float[n]; gTop = new float[n]; gEff = new float[n]; gFd = new float[n];
        var fd = new float[n]; bool any = false, anyRaw = false;
        for (int j = 0; j < gnz; j++)
            for (int i = 0; i < gnx; i++)
            {
                int k = j * gnx + i, t = Texel(rx0 + i * B, rz0 + j * B);
                bool raw = t >= 0 && lid[t] != 0 && D.aKind[lid[t] - 1] == 1 && lflag[t] == 0, f = raw && gW[k] > 0f;
                fd[k] = f ? 1e6f : 0f; any |= f;
                gFd[k] = raw ? 1e6f : 0f; anyRaw |= raw;
            }
        // the depth into the mapped woods without the circuit's ground taken off (the undergrowth and the forest floor)
        if (anyRaw) Chamfer(gFd);
        if (!any) { System.Array.Copy(gGround, gTop, n); return; }
        // (ch, the canopy height, now sizes the trees and bands only)
        Chamfer(fd);
        for (int j = 0; j < gnz; j++)
            for (int i = 0; i < gnx; i++)
            {
                int k = j * gnx + i; float c = 0f, eff = 0f;
                if (fd[k] > 0f)
                {
                    float x = rx0 + i * B, z = rz0 + j * B;
                    // the wood begins a little beyond the circuit's own ground, not on the long terrain ramp
                    float dd = Dist(x, z);
                    eff = gW[k] > 0f ? Mathf.Max(0f, Mathf.Min(fd[k] - 4f, dd - c0 + 2f)) : 0f;
                    if (PadDist(x, z) < 40f || (eff > 0f && Environment.Reserved(x, z, 14f))) eff = 0f; // clearings round the landmarks
                    c = Smooth(eff / 12f);
                }
                gTop[k] = gGround[k]; // (flat: no canopy mass)
                gCan[k] = c; gEff[k] = eff;
            }
    }
    // chamfer distance (m) from the edge of the marked cells (1e6 inside, 0 outside), in place
    static void Chamfer(float[] fd)
    {
        float A = B, Dg = B * 1.4142f;
        for (int j = 0; j < gnz; j++)
            for (int i = 0; i < gnx; i++)
            {
                int k = j * gnx + i; float v = fd[k]; if (v == 0f) continue;
                if (i > 0) v = Mathf.Min(v, fd[k - 1] + A);
                if (j > 0) { v = Mathf.Min(v, fd[k - gnx] + A); if (i > 0) v = Mathf.Min(v, fd[k - gnx - 1] + Dg); if (i < gnx - 1) v = Mathf.Min(v, fd[k - gnx + 1] + Dg); }
                fd[k] = v;
            }
        for (int j = gnz - 1; j >= 0; j--)
            for (int i = gnx - 1; i >= 0; i--)
            {
                int k = j * gnx + i; float v = fd[k]; if (v == 0f) continue;
                if (i < gnx - 1) v = Mathf.Min(v, fd[k + 1] + A);
                if (j < gnz - 1) { v = Mathf.Min(v, fd[k + gnx] + A); if (i < gnx - 1) v = Mathf.Min(v, fd[k + gnx + 1] + Dg); if (i > 0) v = Mathf.Min(v, fd[k + gnx - 1] + Dg); }
                fd[k] = v;
            }
    }

    // ---------------------------------------------------------------- terrain LOD per chunk (by distance to the track)
    static void ChunkSteps()
    {
        cnx = (gnx - 2) / CH + 1; cnz = (gnz - 2) / CH + 1;
        EB = 1; // mesh blocks of one terrain chunk (512-768 m; was 1-1.3 km): the frustum and the LODGroup distance
                // cull of buildings, roads and trees work on 4x smaller pieces (a block 700 m away no longer keeps
                // trees 1.7 km away drawn); static batching keeps the extra draws free of state changes
        cStep = new int[cnx * cnz]; cDist = new float[cnx * cnz];
        float k = gfx <= 1 ? 0.6f : gfx == 2 ? 0.75f : 1f; int stride = Mathf.Max(1, trk.N / 400);
        for (int cj = 0; cj < cnz; cj++)
            for (int ci = 0; ci < cnx; ci++)
            {
                float ax = rx0 + ci * CH * B, az = rz0 + cj * CH * B, bx = Mathf.Min(rx1, ax + CH * B), bz = Mathf.Min(rz1, az + CH * B);
                float best = float.MaxValue;
                for (int i = 0; i < trk.N; i += stride)
                {
                    float x = (float)trk.pts[i].x, z = (float)trk.pts[i].y;
                    float dx = Mathf.Max(Mathf.Max(ax - x, 0f), x - bx), dz = Mathf.Max(Mathf.Max(az - z, 0f), z - bz);
                    best = Mathf.Min(best, dx * dx + dz * dz);
                }
                float d = Mathf.Sqrt(best);
                cDist[cj * cnx + ci] = d;
                // High (k = 1): full 8 m grid to 210 m (was 260), then 16 m to 600 m (was 800), 32 m to 1200 m (was 1600): the Medium rings; the
                // 100 m round the car is unchanged. Medium / Low as before (k < 1)
                cStep[cj * cnx + ci] = bake ? (d < 300f ? 1 : d < 1500f ? 2 : 4) : k >= 1f ? (d < 210f ? 1 : d < 600f ? 2 : d < 1200f ? 4 : 8) : d < 260f * k ? 1 : d < 800f * k ? 2 : d < 1600f * k ? 4 : 8;
            }
    }
    // height of the terrain mesh at (x, z): the same lattice and triangle split as the chunk's mesh
    static float MeshY(float x, float z)
    {
        float fx = Mathf.Clamp((x - rx0) / B, 0f, gnx - 1.001f), fz = Mathf.Clamp((z - rz0) / B, 0f, gnz - 1.001f);
        int ci = Mathf.Min(cnx - 1, (int)(fx / CH)), cj = Mathf.Min(cnz - 1, (int)(fz / CH)), s = cStep[cj * cnx + ci];
        int i0 = ci * CH, iEnd = Mathf.Min(i0 + CH, gnx - 1), j0 = cj * CH, jEnd = Mathf.Min(j0 + CH, gnz - 1);
        int ia = i0 + ((int)(fx - i0) / s) * s; if (ia >= iEnd) ia = i0 + ((iEnd - 1 - i0) / s) * s;
        int ja = j0 + ((int)(fz - j0) / s) * s; if (ja >= jEnd) ja = j0 + ((jEnd - 1 - j0) / s) * s;
        int ib = Mathf.Min(ia + s, iEnd), jb = Mathf.Min(ja + s, jEnd);
        float a = Mathf.Clamp01((fx - ia) / (ib - ia)), b = Mathf.Clamp01((fz - ja) / (jb - ja));
        float y00 = gTop[ja * gnx + ia], y10 = gTop[ja * gnx + ib], y01 = gTop[jb * gnx + ia], y11 = gTop[jb * gnx + ib];
        return a + b <= 1f ? y00 + a * (y10 - y00) + b * (y01 - y00) : y11 + (1f - a) * (y01 - y11) + (1f - b) * (y10 - y11);
    }
}
