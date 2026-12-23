// RealWorldRoads.cs — roads, paths and railways as ribbons on the land. Part of RealWorld (partial class), moved out of RealWorld.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    // ---------------------------------------------------------------- roads, paths, railways
    static void Roads()
    {
        float lim = wallLat + (street ? 1.5f : 3.5f);
        var sx = new List<float>(); var sz = new List<float>(); var sd = new List<float>(); var ok = new List<bool>();
        foreach (int l in selL)
        {
            int n = D.lCnt[l], o = D.lOff[l];
            var x = new float[n]; var z = new float[n];
            System.Array.Copy(D.lX, o, x, 0, n); System.Array.Copy(D.lZ, o, z, 0, n);
            n = WorldGeo.Simplify(x, z, n, 0.5f, false);
            int kind = D.lKind[l]; float half = Width(l) * 0.5f;
            int col = kind <= 2 ? (kind == 2 && half < 3f ? 1 : 0) : kind == 3 ? (sty.paleLanes ? 2 : 1) : kind == 4 ? 2 : 3;
            float period = col == 0 ? 12f : col == 1 ? 8f : col == 2 ? 6f : 9.6f;
            float lift = kind == 5 ? 0.16f : kind == 0 ? 0.13f : kind == 1 ? 0.12f : kind == 2 ? 0.11f : kind == 3 ? 0.10f : 0.08f;
            float u0 = col * 0.25f + 0.008f, u1 = col * 0.25f + 0.242f;
            // stations every 8 m (the terrain cell) near the track; further out up to 14 / 24 m where the ground under the
            // step is straight (no crest pokes through the ribbon: the mesh height at 1/4, 1/2, 3/4 of the step within
            // 4 cm of the line), halved until it is: a far road is a third of the triangles, no more and no less draped
            sx.Clear(); sz.Clear(); sd.Clear(); ok.Clear(); float acc = 0;
            for (int q = 0; q < n; q++)
            {
                if (q > 0)
                {
                    float dx = x[q] - x[q - 1], dz = z[q] - z[q - 1], len = Mathf.Sqrt(dx * dx + dz * dz);
                    float dm = Dist((x[q - 1] + x[q]) * 0.5f, (z[q - 1] + z[q]) * 0.5f), stepM = dm > 700f ? 24f : dm > 350f ? 14f : 8f;
                    float done = 0f, ya = MeshY(x[q - 1], z[q - 1]);
                    int guard = 0;
                    while (done < len - 1e-3f && guard++ < 800)
                    {
                        float st = Mathf.Min(stepM, len - done);
                        if (len - done - st < stepM * 0.35f) st = len - done; // (no sliver at the end)
                        float yb = 0f;
                        while (true)
                        {
                            float ub = (done + st) / len; yb = MeshY(x[q - 1] + dx * ub, z[q - 1] + dz * ub);
                            if (st <= 8.01f) break;
                            bool flat = true;
                            for (int f = 1; f <= 3 && flat; f++)
                            {
                                float um = (done + st * f * 0.25f) / len;
                                flat = MeshY(x[q - 1] + dx * um, z[q - 1] + dz * um) <= Mathf.Lerp(ya, yb, f * 0.25f) + 0.04f;
                            }
                            if (flat) break;
                            st *= 0.5f;
                        }
                        done += st; ya = yb;
                        float u = done / len; sx.Add(x[q - 1] + dx * u); sz.Add(z[q - 1] + dz * u); sd.Add(acc + done);
                    }
                    acc += len;
                }
                else { sx.Add(x[0]); sz.Add(z[0]); sd.Add(0); }
            }
            for (int s = 0; s < sx.Count; s++)
            {
                float px = sx[s], pz = sz[s]; bool good = px > rx0 + 4 && px < rx1 - 4 && pz > rz0 + 4 && pz < rz1 - 4;
                if (good && Dist(px, pz) < lim + half + 14f) good = TrackDist(px, pz, lim + half) >= lim + half && !Trackside.Blocked(px, pz, half);
                if (good && PadDist(px, pz) < half + 8f) good = false;
                ok.Add(good);
            }
            int a = 0;
            while (a < sx.Count)
            {
                if (!ok[a]) { a++; continue; }
                int e = a; while (e + 1 < sx.Count && ok[e + 1]) e++;
                if (e > a) Ribbon(sx, sz, sd, a, e, half, lift, u0, u1, period);
                a = e + 1;
            }
        }
    }
    static void Ribbon(List<float> sx, List<float> sz, List<float> sd, int a, int e, float half, float lift, float u0, float u1, float period)
    {
        MB b = null; int block = -1, prevL = -1;
        for (int s = a; s <= e; s++)
        {
            int sp = Mathf.Max(a, s - 1), sn = Mathf.Min(e, s + 1);
            float tx = sx[sn] - sx[sp], tz = sz[sn] - sz[sp], tl = Mathf.Sqrt(tx * tx + tz * tz);
            if (tl < 1e-4f) { tx = 1; tz = 0; } else { tx /= tl; tz /= tl; }
            // miter: wider where the line bends, at most 1.6 x
            float m = 1f;
            if (s > a && s < e)
            {
                float ax = sx[s] - sx[sp], az = sz[s] - sz[sp], al = Mathf.Sqrt(ax * ax + az * az);
                if (al > 1e-4f) { float cs = (ax * tx + az * tz) / al; m = Mathf.Min(1.6f, 1f / Mathf.Max(0.3f, cs)); }
            }
            float nx = -tz * half * m, nz = tx * half * m;
            float px = sx[s], pz = sz[s];
            int blk = Block(px, pz);
            float wl = float.NaN; int kind = KindAt(px, pz, out int id);
            if (kind == 5 && id > 0) wl = waterL[id - 1];
            Vector3 L = new Vector3(px + nx, 0, pz + nz), R = new Vector3(px - nx, 0, pz - nz);
            L.y = MeshY(L.x, L.z) + lift; R.y = MeshY(R.x, R.z) + lift;
            if (!float.IsNaN(wl)) { L.y = Mathf.Max(L.y, wl + 0.7f); R.y = Mathf.Max(R.y, wl + 0.7f); } // a bridge over the water
            float v = sd[s] / period;
            if (blk != block)
            {
                // into another block: close the strip here and start a new one from the same station
                if (b != null) AddRibbonPair(b, ref prevL, L, R, u0, u1, v);
                block = blk; b = Buf(SRoad, blk, (e - s + 1) * 2 + 2); prevL = -1;
            }
            AddRibbonPair(b, ref prevL, L, R, u0, u1, v);
        }
    }
    static void AddRibbonPair(MB b, ref int prevL, Vector3 L, Vector3 R, float u0, float u1, float v)
    {
        int k = b.v.Count;
        b.v.Add(L); b.v.Add(R); b.n.Add(Vector3.up); b.n.Add(Vector3.up);
        b.uv.Add(new Vector2(u0, v)); b.uv.Add(new Vector2(u1, v));
        if (prevL >= 0)
        {
            int l0 = prevL, r0 = prevL + 1, l1 = k, r1 = k + 1;
            b.tri.Add(l0); b.tri.Add(l1); b.tri.Add(r0); b.tri.Add(r0); b.tri.Add(l1); b.tri.Add(r1);
        }
        prevL = k;
    }
}
