// RealWorldFarTrees.cs — far tree lines and the trees on the far hills. Part of RealWorld (partial class), moved out of RealWorld.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    struct FCand { public float x, z, d, ox, oz, h; public bool wood; }
    static void FarTrees()
    {
        farMB = null; FarCount = 0; FarCopseN = 0;
        if (street) { if (!NoHillTrees) HillTrees(); return; } // (a street circuit: no wood edges facing it; its hills instead)
        if (gEff == null) return;
        float from = FarFrom, to = Mathf.Min(RenderSettings.fogEndDistance * 1.02f, gfx <= 1 ? 1500f : 2300f);
        int cap0 = (int)((gfx <= 1 ? 800 : gfx == 2 ? 1400 : gfx == 3 ? 2200 : 3000) * sty.farShare * FarCapK);
        // (Dec 19, Adi: more far trees, but at zero cost: the budget is in TRIANGLES, the old strips' count x 10 (9 crown
        // points), and the far strips are cheaper (fewer crown points with distance), so ~2-3x the strips for the same
        // triangles in the same draw call, on every graphics level)
        // (Dec 24, zero cost on every circuit) the fuller far land (field copses, only strips the lap sees, x1.6) on Greenwood and
        // Parkside at High and Ultra, where it was measured at or under main; elsewhere main's strips exactly
        string fid = trk.def.id; bool fuller = gfx >= 3 && (fid == "greenwood" || fid == "parkside");
        bool copses = FarCopses && fuller, seenOnly = FarSeenOnly && fuller;
        int cap = fuller ? cap0 * 8 / 5 : cap0, triCap = fuller ? cap0 * 8 / 5 : int.MaxValue; // (x1.6 on those two: measured against main, Greenwood and Parkside, 14 views, every one at or under main)
        float ch = CanopyHeight(), cx = (bbX0 + bbX1) * 0.5f, cz = (bbZ0 + bbZ1) * 0.5f, keep = Mathf.Min(1f, 1.25f * B / 16f);
        var rnd = new System.Random(41); var cand = new List<FCand>();
        const float L = 8f;
        for (int j = 2; j < gnz - 2; j++)
            for (int i = 2; i < gnx - 2; i++)
            {
                int k = j * gnx + i;
                float x = rx0 + i * B, z = rz0 + j * B;
                float ddx = Mathf.Max(Mathf.Max(bbX0 - x, 0f), x - bbX1), ddz = Mathf.Max(Mathf.Max(bbZ0 - z, 0f), z - bbZ1);
                if (ddx * ddx + ddz * ddz > to * to) continue; // (cheap reject before the field lookup)
                float e = gEff[k]; Vector2 o; float h; bool wood = false;
                if (e >= L && (gEff[k - 1] < L || gEff[k + 1] < L || gEff[k - gnx] < L || gEff[k + gnx] < L))
                {
                    o = new Vector2(gEff[k - 1] - gEff[k + 1], gEff[k - gnx] - gEff[k + gnx]); // out of the wood
                    h = ch * (0.85f + 0.3f * (float)rnd.NextDouble());
                    wood = true;
                }
                else if (e <= 0f)
                {
                    // a field boundary: a row of trees between two fields (only some of them)
                    int t0 = Texel(x, z), t1 = Texel(x + B, z), t2 = Texel(x, z + B);
                    if (t0 < 0 || t1 < 0 || t2 < 0) continue;
                    int k0 = lid[t0] == 0 ? 0 : D.aKind[lid[t0] - 1]; if (k0 != 2 && k0 != 0 && k0 != 8) continue;
                    bool bx = lid[t1] != lid[t0], bz = lid[t2] != lid[t0];
                    int other = lid[bx ? t1 : t2]; int ko = other == 0 ? 0 : D.aKind[other - 1];
                    bool row = lid[t0] != 0 && (bx || bz) && (ko == 2 || ko == 0 || ko == 8) && Hash(lid[t0] * 7 + other, 211) <= 0.4f; // the whole boundary has a row or not
                    if (row)
                    {
                        o = bx ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
                        if (o.x * (cx - x) + o.y * (cz - z) < 0f) o = -o;
                        h = ch * (0.5f + 0.25f * (float)rnd.NextDouble());
                    }
                    else if (copses && k0 != 8)
                    {
                        // (Dec 19, Adi: "the far landscapes should have trees and not flat") copses out in the open fields:
                        // clumps where a slow noise is high, a strip facing the circuit per kept cell
                        if (Noise(x / 120f, z / 120f, 433) < 0.55f || Hash(i * 3 + 1, j * 5 + 2) > 0.7f) continue;
                        FarCopseN++;
                        o = new Vector2(cx - x, cz - z);
                        h = ch * (0.6f + 0.35f * (float)rnd.NextDouble());
                    }
                    else continue;
                }
                else continue;
                if (rnd.NextDouble() > keep) continue;
                if (o.sqrMagnitude < 1e-4f) continue;
                o.Normalize();
                var tc = new Vector2(cx - x, cz - z).normalized;
                if (o.x * tc.x + o.y * tc.y < -0.2f) continue; // edges facing away from the circuit are hidden behind their wood
                float d = Dist(x, z); if (d < from || d > to) continue;
                if (Trackside.Blocked(x, z, 8f) || (Waterfront.HasWater && Waterfront.InWater(x, z)) || !Environment.Free(x, z, 8f)) continue;
                cand.Add(new FCand { x = x, z = z, d = d, ox = o.x, oz = o.y, h = h, wood = wood });
            }
        cand.Sort((a, b) => a.d.CompareTo(b.d));
        var mb = new MB();
        float w = Mathf.Max(16f, 1.25f * B / keep) * 1.45f;
        FarEyes(to); FarHidden = 0;
        foreach (var c in cand)
        {
            if (FarCount >= cap || mb.v.Count > 250000 || mb.tri.Count / 3 >= triCap) break;
            var outward = new Vector3(c.ox, 0f, c.oz); var along = new Vector3(-c.oz, 0f, c.ox);
            float y = Mathf.Min(Ground(c.x, c.z), MeshY(c.x, c.z)) - 0.4f;
            if (seenOnly && !FarSeen(c.x, c.z, y + c.h * 0.85f, ch)) { FarHidden++; continue; } // (the cap goes to strips the lap can see)
            float r = (float)rnd.NextDouble(), hue = (float)rnd.NextDouble();
            float share = env.tree2Share * r, h = c.h; bool spiky = false;
            if (!OldForest && c.wood)
            {
                // natural woods: the stand's height and species (spruce: a row of pointed tops, not round crowns)
                float s2 = Second(c.x, c.z); share = Mathf.Max(s2 * 0.85f, share); h *= StandH(c.x, c.z);
                spiky = (s2 > 0.5f ? env.tree2 : env.tree) == TreeKind.Spruce;
            }
            var leaf = Color.Lerp(env.leaf, env.leaf2, share + 0.25f * (float)rnd.NextDouble()).linear * (0.72f + 0.2f * (float)rnd.NextDouble());
            if (hue < 0.2f) { leaf.r *= 1.12f; leaf.b *= 0.8f; } else if (hue < 0.4f) { leaf.r *= 0.85f; leaf.b *= 1.1f; } // olive / blue-green stands
            if (!OldForest && c.wood) leaf *= StandShade(c.x, c.z);
            // (Dec 19: fewer crown points with distance; past ~1 km a crown is a few pixels wide: 10 -> 8 -> 6 -> 4 triangles past 500 / 650 / 1100 m)
            int P = !fuller ? 9 : c.d > 1100f ? 3 : c.d > 650f ? 5 : c.d > 500f ? 7 : 9; // (elsewhere main's 9: cheaper strips get cut into bigger culling tiles (SectorVisibility.Split) and more of them were drawn)
            TreeLine(mb, new Vector3(c.x, y, c.z), along, outward, w * (0.85f + 0.3f * (float)rnd.NextDouble()), h, leaf, rnd, spiky, P);
            FarCount++;
        }
        if (mb.tri.Count > 0) farMB = mb;
    }
    struct HCand { public float x, z, d, h, w; public byte kind; }
    static void HillTrees()
    {
        HillCount = 0;
        if (!HasTerrain || gGround == null || trk == null) return;
        float from = 500f, to = Mathf.Min(RenderSettings.fogEndDistance * 1.02f, gfx <= 1 ? 1500f : 2300f);
        // (Dec 13: a third of the strips, each wider and with fewer points: the A/B on Adi's laptop measured +5 % GPU for
        // the first version; far hills read the same with fewer, bigger crowns)
        int cap = gfx <= 1 ? 350 : 550; // (High and Ultra as Medium: the laptop A/B measured no cost on Medium, +4..7 % GPU with High's denser set)
        float S = gfx <= 1 ? 30f : 25f, ch = CanopyHeight();
        float cx = (bbX0 + bbX1) * 0.5f, cz = (bbZ0 + bbZ1) * 0.5f;
        const int NE = 8; var ex = new float[NE]; var ey = new float[NE]; var ez = new float[NE];
        for (int e = 0; e < NE; e++) { var p = trk.pts[e * trk.N / NE]; ex[e] = (float)p.x; ez[e] = (float)p.y; ey[e] = Ground(ex[e], ez[e]) + 1.5f; }
        var rnd = new System.Random(57); var cand = new List<HCand>();
        for (float z = rz0 + S * 0.5f; z < rz1; z += S)
            for (float x = rx0 + S * 0.5f; x < rx1; x += S)
            {
                float px = x + ((float)rnd.NextDouble() - 0.5f) * 0.8f * S, pz = z + ((float)rnd.NextDouble() - 0.5f) * 0.8f * S, r = (float)rnd.NextDouble();
                float ddx = Mathf.Max(Mathf.Max(bbX0 - px, 0f), px - bbX1), ddz = Mathf.Max(Mathf.Max(bbZ0 - pz, 0f), pz - bbZ1);
                float d = Mathf.Sqrt(ddx * ddx + ddz * ddz); if (d < from || d > to) continue;
                int kind = KindAt(px, pz, out int _);
                float p, h, w;
                switch (kind)
                {
                    case 1: p = 0.95f; h = ch * (1.1f + 0.4f * r); w = S * 1.25f; break;                                  // woods
                    case 0: p = 0.12f + 0.7f * Smooth((Noise(px / 90f, pz / 90f, 401) - 0.35f) / 0.3f); h = ch * (0.8f + 0.35f * r); w = S * 0.85f; break; // scrub, pines in clumps
                    case 8: p = 0.55f; h = ch * (1f + 0.3f * r); w = S * 0.8f; break;                                     // parks
                    case 3: p = 0.28f; h = ch * (0.9f + 0.3f * r); w = S * 0.6f; break;                                   // villa gardens
                    case 2: p = 0.12f; h = ch * 0.8f; w = S * 0.7f; break;                                                // terraces
                    case 9: p = 0.08f; h = ch * 0.7f; w = S * 0.6f; break;                                                // bare rock
                    default: continue;
                }
                if (Hash(Mathf.FloorToInt(px * 0.37f), Mathf.FloorToInt(pz * 0.37f)) > p) continue;
                if (kind == 1 && Dist(px, pz) < woodFarD + 30f) continue; // (the card trees' woods)
                if (RoadOrBuilt(px, pz) || RoadOrBuilt(px + 5f, pz) || RoadOrBuilt(px - 5f, pz) || RoadOrBuilt(px, pz + 5f) || RoadOrBuilt(px, pz - 5f)) continue;
                if ((Waterfront.HasWater && Waterfront.InWater(px, pz)) || !Environment.Free(px, pz, 8f)) continue;
                // seen from some point of the lap (the terrain only: the hills stand over the town's roofs)
                float gy = Ground(px, pz), ty = gy + h * 0.8f; bool seen = false;
                for (int e = 0; e < NE && !seen; e++)
                {
                    bool clear = true;
                    for (int u = 1; u <= 12 && clear; u++)
                    {
                        float f = u / 13f, mx = ex[e] + (px - ex[e]) * f, mz = ez[e] + (pz - ez[e]) * f;
                        if (Ground(mx, mz) > ey[e] + (ty - ey[e]) * f - 0.5f) clear = false;
                    }
                    seen = clear;
                }
                if (!seen) continue;
                cand.Add(new HCand { x = px, z = pz, d = d, h = h, w = w * (0.8f + 0.4f * (float)rnd.NextDouble()), kind = (byte)kind });
            }
        cand.Sort((a, b) => a.d.CompareTo(b.d));
        int nNear = 0; while (nNear < cand.Count && cand[nNear].d < 1000f) nNear++;
        float q = cand.Count <= cap ? 1f : Mathf.Max(0f, (cap - nNear) / (float)Mathf.Max(1, cand.Count - nNear)), acc = 0f;
        float widen = q < 1f ? Mathf.Min(2.2f, 1f / Mathf.Sqrt(Mathf.Max(0.05f, q))) : 1f; HillCand = cand.Count;
        var mb = farMB ?? new MB();
        for (int c = 0; c < cand.Count && HillCount < cap && mb.v.Count < 250000; c++)
        {
            var t = cand[c];
            if (c >= nNear && q < 1f) { acc += q; if (acc < 1f) continue; acc -= 1f; }
            float w = c >= nNear ? t.w * widen : t.w;
            var outward = new Vector3(cx - t.x, 0f, cz - t.z).normalized; var along = new Vector3(-outward.z, 0f, outward.x);
            // the foot below the land under all of the strip (the far land's coarser mesh too): 2 m into it
            float y0 = Mathf.Min(Mathf.Min(Ground(t.x, t.z), MeshY(t.x, t.z)), Mathf.Min(Ground(t.x + along.x * w * 0.5f, t.z + along.z * w * 0.5f), Ground(t.x - along.x * w * 0.5f, t.z - along.z * w * 0.5f)));
            float sink = Mathf.Max(0f, Ground(t.x, t.z) - y0) + 2f;
            float r = (float)rnd.NextDouble(), hue = (float)rnd.NextDouble();
            // darker than the grass under them (a crown is mostly its own shade from afar): the pine woods darkest, the
            // scrub olive and greyer, the gardens and parks in between
            Color leaf;
            if (t.kind == 1) leaf = Color.Lerp(env.leaf, env.leaf2, 0.5f + 0.5f * r).linear * (0.5f + 0.15f * (float)rnd.NextDouble());
            else if (t.kind == 0 || t.kind == 9 || t.kind == 2) { leaf = Color.Lerp(env.leaf, env.leaf2, r).linear * (0.55f + 0.15f * (float)rnd.NextDouble()); leaf = Color.Lerp(leaf, new Color(leaf.g, leaf.g, leaf.g), 0.25f); }
            else leaf = Color.Lerp(env.leaf, env.leaf2, r).linear * (0.55f + 0.2f * (float)rnd.NextDouble());
            if (hue < 0.3f) { leaf.r *= 1.15f; leaf.b *= 0.8f; } else if (hue < 0.45f) { leaf.r *= 0.85f; leaf.b *= 1.1f; } // olive / blue-green
            leaf *= 0.9f + 0.2f * Noise(t.x / 70f, t.z / 70f, 307); leaf.a = 1f;
            TreeLine(mb, new Vector3(t.x, Ground(t.x, t.z) - sink, t.z), along, outward, w, t.h + sink, leaf, rnd, false, 6);
            HillCount++; FarCount++;
        }
        if (mb.tri.Count > 0) farMB = mb;
    }
    // one strip of a far tree line: a base 1 m into the ground, the top two rounded crowns (a notch between them), fanned
    // from the middle of the base; a poplar spike now and then; the face towards the circuit only (Tri1)
    // spiky: spruce, a pointed top on every other point (five across the strip, ~5 m apart) over dips at about half height
    // P: points across the top (9; the far hills 6: from 500 m and more the crowns' outline needs no more, and no poplar spike)
    static void TreeLine(MB b, Vector3 foot, Vector3 along, Vector3 outward, float w, float h, Color leaf, System.Random rnd, bool spiky, int P = 9)
    {
        var nrm = (outward * 0.55f + Vector3.up).normalized;
        float h1 = h * (0.8f + 0.35f * (float)rnd.NextDouble()), h2 = h * (0.8f + 0.35f * (float)rnd.NextDouble()), split = 0.38f + 0.24f * (float)rnd.NextDouble();
        Color low = leaf * 0.5f, top = leaf * 1.05f; low.a = top.a = 1f;
        float hm = Mathf.Max(h1, h2);
        int k0 = b.v.Count;
        Vector3 a = foot - along * (w * 0.5f) + Vector3.down, e = foot + along * (w * 0.5f) + Vector3.down, m = foot + Vector3.down;
        Add(b, a, nrm, low); Add(b, e, nrm, low); Add(b, m, nrm, low);
        for (int q = 0; q < P; q++)
        {
            float u = q / (float)(P - 1), hh;
            if (spiky) hh = (q & 1) == 0 ? (u <= split ? h1 : h2) * 1.05f : h * (0.52f + 0.16f * (float)rnd.NextDouble());
            else if (u <= split) { float s = 2f * u / split - 1f; hh = h1 * (0.6f + 0.4f * Mathf.Sqrt(Mathf.Max(0f, 1f - s * s))); }
            else { float s = 2f * (u - split) / (1f - split) - 1f; hh = h2 * (0.6f + 0.4f * Mathf.Sqrt(Mathf.Max(0f, 1f - s * s))); }
            hh *= 0.96f + 0.08f * (float)rnd.NextDouble();
            Add(b, foot + along * ((u - 0.5f) * w) + Vector3.up * hh, nrm, Color.Lerp(low, top, 0.55f + 0.45f * hh / hm));
        }
        // fan from the middle of the base: a -> top0 .. top8 -> e
        Tri1(b, k0 + 2, k0, k0 + 3);
        for (int q = 0; q + 1 < P; q++) Tri1(b, k0 + 2, k0 + 3 + q, k0 + 4 + q);
        Tri1(b, k0 + 2, k0 + 3 + P - 1, k0 + 1);
        if (P >= 9 && rnd.NextDouble() < env.poplar * 0.8f)
        {
            float u = 0.2f + 0.6f * (float)rnd.NextDouble(), pw = 1.7f;
            int p0 = b.v.Count; var pc = foot + along * ((u - 0.5f) * w) - outward * 0.5f;
            Add(b, pc - along * pw + Vector3.down, nrm, low); Add(b, pc + along * pw + Vector3.down, nrm, low);
            Add(b, pc + along * (pw * 0.9f) + Vector3.up * (h * 1.05f), nrm, top); Add(b, pc + Vector3.up * (h * 1.5f), nrm, top);
            Add(b, pc - along * (pw * 0.9f) + Vector3.up * (h * 1.05f), nrm, top);
            Tri1(b, p0, p0 + 2, p0 + 1); Tri1(b, p0, p0 + 3, p0 + 2); Tri1(b, p0, p0 + 4, p0 + 3); // (the spike is listed the other way round)
        }
    }
    static void Add(MB b, Vector3 p, Vector3 n, Color c) { b.v.Add(p); b.n.Add(n); b.uv.Add(new Vector2(p.x, p.z)); b.col.Add(c); }
    // one face, towards the outward side (clockwise as seen from it): far tree strips face the circuit, so the back
    // faces (a second copy of every triangle) were never seen; half their triangles
    static void Tri1(MB b, int i, int j, int k) { b.tri.Add(i); b.tri.Add(j); b.tri.Add(k); }
    static void Tri2(MB b, int i, int j, int k) { b.tri.Add(i); b.tri.Add(j); b.tri.Add(k); b.tri.Add(i); b.tri.Add(k); b.tri.Add(j); }

    static bool Flagged(float x, float z) { int k = Texel(x, z); return k >= 0 && lflag[k] != 0; }
    static bool Built(float x, float z) { int k = Texel(x, z); return k >= 0 && (lflag[k] & 2) != 0; } // under a building's footprint
}
