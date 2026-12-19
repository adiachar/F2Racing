// RealWorldHills.cs — dressing on the empty banks beside the track (Adi, Dec 19, after Real Racing 3): where the real
// ground rises in a grass bank or hillside just past the circuit's flat ground (the outside of a big curve first), a
// crowd standing up the slope (flat pictures: rows of the fan zones' cut-out cards, appended to their mesh), a floodlight
// mast on the crest and a clump of trees on the top. Zero cost by design: no new mesh, material, texture or draw call
// (the mast is faces in the map's building mesh of that block, only blocks that already have one), and the trees come
// out of the same tree budget (nearer than the rest, so they take the place of far ones). Low builds none of it.
using System.Collections.Generic;
using UnityEngine;

public static partial class RealWorld
{
    struct HillSpot { public int i, sg; public float foot, top, half; }
    static readonly List<HillSpot> hillSpots = new List<HillSpot>();
    static readonly List<Vector3> fanA = new List<Vector3>(), fanB = new List<Vector3>(), fanD = new List<Vector3>(); static readonly List<int> fanBand = new List<int>(); static Vector3 fanNear;
    public static int HillCrowds, HillMasts, BankCand, HillNoGround, HillNoBlock; public static string HillAt = "";
    // shots: hills=0 builds none (before / after)
    static bool HillsOn => DebugShots.Get(DebugShots.Query(), "hills", "1") != "0";

    // the ground's height across the track at track point i, lateral lat on side sg (world x, z out)
    static float SideGround(int i, int sg, float lat, out float x, out float z)
    {
        var p = trk.pts[i]; x = (float)p.x + (float)p.nx * sg * lat; z = (float)p.y + (float)p.ny * sg * lat;
        return Ground(x, z);
    }

    // after Buildings and CarParks (the blocks with a building mesh are known), before Trees
    static void FindHillSpots()
    {
        hillSpots.Clear(); HillCrowds = HillMasts = BankCand = HillNoGround = HillNoBlock = 0; HillAt = "";
        if (street || gfx <= 1 || trk == null || !HillsOn) return;
        int N = trk.pts.Length, maxSpots = gfx >= 3 ? 7 : 4;
        float ds = (float)trk.ds;
        int step = Mathf.Max(1, Mathf.RoundToInt(20f / ds)), gapN = Mathf.RoundToInt(260f / ds), win = Mathf.RoundToInt(30f / ds);
        var cands = new List<Vector4>(); // i, side, score, foot lat (top lat in a second list)
        var tops = new List<float>();
        for (int i = 0; i < N; i += step)
            for (int sg = -1; sg <= 1; sg += 2)
            {
                // the outside of a big curve counts double (the raised bank on a large curve)
                float k = 0f; for (int j = -win; j <= win; j += Mathf.Max(1, win / 3)) k = Mathf.Max(k, (float)System.Math.Abs(trk.pts[((i + j) % N + N) % N].curv));
                bool outside = k > 1f / 400f && (trk.pts[i].curv > 0 ? -1 : 1) == sg;
                float l0 = c0 + 6f, g0 = SideGround(i, sg, l0, out _, out _);
                // walk out: the foot where the ground starts to rise, the top where it stops (or 70 m out)
                float foot = -1f, top = -1f, gf = 0f, prev = g0;
                for (float l = l0 + 4f; l <= c0 + 76f; l += 4f)
                {
                    float g = SideGround(i, sg, l, out _, out _), sl = (g - prev) / 4f; prev = g;
                    if (foot < 0f) { if (sl > 0.12f) { foot = l - 4f; gf = g - sl * 4f; } continue; }
                    if (sl < 0.06f) { top = l - 4f; break; }
                    if (sl > 0.75f) { foot = -2f; break; } // a cliff, a wall or a cutting: nobody sits there
                    top = l;
                }
                if (foot < 0f || top < 0f) continue;
                float rise = SideGround(i, sg, top, out _, out _) - gf, depth = top - foot;
                if (rise < 4f || depth < 10f) continue;
                BankCand++;
                cands.Add(new Vector4(i, sg, rise * (outside ? 2f : 1f), foot)); tops.Add(top);
            }
        // best first, spaced along the lap; each must be open grass (not woods, paving, water, the circuit's own
        // furniture) and in a block that already has a building mesh
        var order = new List<int>(); for (int q = 0; q < cands.Count; q++) order.Add(q);
        order.Sort((a, b) => cands[b].z.CompareTo(cands[a].z));
        foreach (int q in order)
        {
            if (hillSpots.Count >= maxSpots) break;
            var c = cands[q]; int i = (int)c.x, sg = (int)c.y;
            bool near = false;
            foreach (var h in hillSpots) { int d = Mathf.Abs(h.i - i); d = Mathf.Min(d, N - d); if (d < gapN) near = true; }
            if (near) continue;
            float foot = c.w, top = Mathf.Min(tops[q], foot + 26f), half = 16f;
            // open grass under the crowd: at most a fifth of the samples may fall on woods, paving, the circuit's own
            // furniture or the map's buildings (a bush, a path: the crowd just stands round it)
            int bad = 0, all = 0;
            for (int a = -1; a <= 1; a++)
            {
                int ii = ((i + Mathf.RoundToInt(a * half / ds)) % N + N) % N;
                for (float l = foot; l <= top; l += 5f)
                {
                    SideGround(ii, sg, l, out float x, out float z);
                    int kind = KindAt(x, z, out _); all++;
                    if (kind == 1 || !PlantSpot(x, z, 2f) || MapClash(x, z, 2f)) bad++;
                }
            }
            bool ok = bad * 5 <= all;
            if (!ok) { HillNoGround++; continue; }
            SideGround(i, sg, (foot + top) * 0.5f, out float mx, out float mz);
            if (!bufs.ContainsKey(Block(mx, mz) * 8 + SBuild)) { HillNoBlock++; continue; }
            HillAt += " s=" + trk.pts[i].s.ToString("F0") + (sg < 0 ? "R" : "L");
            hillSpots.Add(new HillSpot { i = i, sg = sg, foot = foot + 2f, top = top, half = half });
        }
    }

    // a point inside a spot's crowd (Trees keeps its other trees off it)
    static bool OnHillCrowd(float x, float z)
    {
        foreach (var h in hillSpots)
        {
            var p = trk.pts[h.i]; float dx = x - (float)p.x, dz = z - (float)p.y;
            float lat = (dx * (float)p.nx + dz * (float)p.ny) * h.sg, al = dx * (float)p.tx + dz * (float)p.ty;
            if (lat > h.foot - 3f && lat < h.top + 3f && Mathf.Abs(al) < h.half + 6f) return true;
        }
        return false;
    }

    // Trees: a clump on each spot's top, behind the mast (src 2, ahead of the rest in the budget)
    static void HillTreeCands(List<TCand> cand)
    {
        if (hillSpots.Count == 0) return;
        var rnd = new System.Random(23);
        foreach (var h in hillSpots)
            for (int q = 0; q < 6; q++)
            {
                float al = ((float)rnd.NextDouble() - 0.5f) * 2.4f * h.half, lat = h.top + 7f + 10f * (float)rnd.NextDouble();
                var p = trk.pts[h.i];
                float x = (float)p.x + (float)p.nx * h.sg * lat + (float)p.tx * al, z = (float)p.y + (float)p.ny * h.sg * lat + (float)p.ty * al;
                cand.Add(new TCand { x = x, z = z, h = 0f, pr = -50f, e = -1f, src = 2 });
            }
    }

    // after Trees: the crowd on the slope and the mast on the crest, faces in the block's building mesh
    static void HillDress()
    {
        if (hillSpots.Count == 0) return;
        int N = trk.pts.Length; float ds = (float)trk.ds;
        var lampUv = new Vector2(0.08f, 0.08f); fanNear = Vector3.zero;
        var white = new Vector4(1f, 1f, 1f, 0f); var keep = curTint; curTint = white;
        foreach (var h in hillSpots)
        {
            // the crowd: rows of standing fans up the slope every 2 m (cut-out cards, the fan zones' texture and mesh),
            // each row's feet on the ground, so every row shows over the heads in front; gaps here and there, ragged ends
            SideGround(h.i, h.sg, (h.foot + h.top) * 0.5f, out float mx, out float mz);
            var mb = Buf(SBuild, Block(mx, mz), 160);
            if (fanNear == Vector3.zero) fanNear = new Vector3(mx, Ground(mx, mz), mz);
            int n = Mathf.Max(2, Mathf.RoundToInt(2f * h.half / 4f)), rows = Mathf.Clamp(Mathf.RoundToInt((h.top - h.foot) / 2f), 2, 12);
            for (int c = 0; c < n; c++)
            {
                int i0 = ((h.i + Mathf.RoundToInt((-h.half + c * 4f) / ds)) % N + N) % N, i1 = ((h.i + Mathf.RoundToInt((-h.half + (c + 1) * 4f) / ds)) % N + N) % N;
                int r0 = 0, r1 = rows;
                if (c == 0 || c == n - 1) { r0 = Hash(h.i + c, 41) < 0.5f ? 1 : 0; r1 = rows - (Hash(h.i + c, 43) < 0.5f ? 2 : 0); }
                for (int r = r0; r < r1; r++)
                {
                    if (Hash(i0 * 3 + r, 45) < 0.15f) continue;
                    float la = Mathf.Lerp(h.foot, h.top, (r + 0.5f) / rows);
                    Vector3 a = HillPt(i0, h.sg, la), b = HillPt(i1, h.sg, la);
                    // the viewer is on the track: a at the viewer's left
                    var p0 = trk.pts[i0]; Vector3 D = new Vector3((float)p0.nx, 0f, (float)p0.ny) * h.sg;
                    if (Vector3.Dot(Vector3.Cross(Vector3.up, D), b - a) < 0f) { var tmp = a; a = b; b = tmp; }
                    fanA.Add(a); fanB.Add(b); fanD.Add(D); fanBand.Add((int)(Hash(i0 + r * 5, 47) * 2.999f));
                }
                HillCrowds++;
            }
            // the floodlight mast on the crest, behind the crowd: a 22 m pole, a dark head, the lamps facing the track
            {
                var p = trk.pts[h.i];
                Vector3 D = new Vector3((float)p.nx, 0f, (float)p.ny) * h.sg, T = new Vector3((float)p.tx, 0f, (float)p.ty).normalized;
                float lat = h.top + 3f, al = h.half * (Hash(h.i, 47) < 0.5f ? -0.6f : 0.6f);
                Vector3 c = new Vector3((float)p.x, 0f, (float)p.y) + D * lat + T * al;
                float gy = Mathf.Min(Ground(c.x, c.z), MeshY(c.x, c.z)) - 0.5f, mh = 22f;
                Color steel = C(0.62f, 0.63f, 0.64f), head = C(0.16f, 0.17f, 0.18f), lamp = C(1.2f, 1.18f, 1.08f); // (on the unit cell's plain casing, ~0.8)
                Box(mb, c, T, D, 0.22f, 0.22f, gy, gy + mh, CMetal, steel, white);
                Vector3 hc = c - D * 0.3f;
                Box(mb, hc, T, D, 1.7f, 0.25f, gy + mh, gy + mh + 1.6f, CMetal, head, white);
                // the lamps: two rows of three on the head's face towards the track
                for (int q = 0; q < 6; q++)
                {
                    Vector3 lc = hc - D * 0.27f + T * ((q % 3 - 1) * 1.1f); float y0 = gy + mh + (q < 3 ? 0.12f : 0.86f);
                    Vector3 s = T * 0.42f;
                    Quad(mb, lc - s + Vector3.up * y0, lc + s + Vector3.up * y0, lc + s + Vector3.up * (y0 + 0.6f), lc - s + Vector3.up * (y0 + 0.6f), -D, lampUv, lampUv, lampUv, lampUv, CellUv(CUnit), lamp, lamp, lamp, lamp);
                }
                Trackside.AddSolid(c, T, 1.9f, 0.8f, gy, gy + mh + 2f, false);
                HillMasts++;
            }
        }
        curTint = keep;
        if (fanA.Count > 0 && !Trackside.AppendFans(fanNear, fanA, fanB, fanD, fanBand)) HillCrowds = -HillCrowds; // (negative: no fan mesh here)
        fanA.Clear(); fanB.Clear(); fanD.Clear(); fanBand.Clear();
    }

    // a point on the slope: the ground under it, a few cm up (the coarser of the land mesh and the ground, so it never
    // sinks under the drawn terrain)
    static Vector3 HillPt(int i, int sg, float lat)
    {
        float g = SideGround(i, sg, lat, out float x, out float z);
        return new Vector3(x, Mathf.Max(g, MeshY(x, z)) + 0.08f, z);
    }
}
