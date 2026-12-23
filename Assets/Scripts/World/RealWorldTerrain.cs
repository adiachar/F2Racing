// RealWorldTerrain.cs — the terrain meshes (fine near the track, coarse far away, skirts between) and the water surfaces. Part of RealWorld (partial class), moved out of RealWorld.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    sealed class LandTile { public MB fine, coarse; }
    static void TerrainMeshes()
    {
        landTiles.Clear(); LandLodTris[0] = LandLodTris[1] = 0;
        var cols = new List<int>(CH + 2); var rows = new List<int>(CH + 2);
        for (int cj = 0; cj < cnz; cj++)
            for (int ci = 0; ci < cnx; ci++)
            {
                int c = cj * cnx + ci, s = cStep[c];
                int i0 = ci * CH, i1 = Mathf.Min(i0 + CH, gnx - 1), j0 = cj * CH, j1 = Mathf.Min(j0 + CH, gnz - 1);
                if (i1 <= i0 || j1 <= j0) continue;
                bool skL = ci > 0 && cStep[c - 1] != s, skR = ci < cnx - 1 && cStep[c + 1] != s;
                bool skB = cj > 0 && cStep[c - cnx] != s, skT = cj < cnz - 1 && cStep[c + cnx] != s;
                if (s >= CS || gfx <= 1)
                {
                    int nv = ((i1 - i0) / s + 2) * ((j1 - j0) / s + 2);
                    var b = Buf(SLand, Block(rx0 + (i0 + 1) * B, rz0 + (j0 + 1) * B), nv + 4 * (int)Mathf.Sqrt(nv) + 8);
                    LandLattice(b, i0, i1, j0, j1, s, skL, skR, skB, skT, cols, rows);
                    continue;
                }
                for (int tj = j0; tj < j1; tj += HT)
                    for (int ti = i0; ti < i1; ti += HT)
                    {
                        int a1 = Mathf.Min(ti + HT, i1), b1 = Mathf.Min(tj + HT, j1);
                        var tile = new LandTile { fine = new MB(), coarse = new MB() };
                        LandLattice(tile.fine, ti, a1, tj, b1, s, skL && ti == i0, skR && a1 == i1, skB && tj == j0, skT && b1 == j1, cols, rows);
                        Coarse(tile.coarse, tile.fine, ti, a1, tj, b1, s, cols, rows);
                        landTiles.Add(tile);
                    }
            }
    }
    // one lattice block (cells i0..i1 x j0..j1 at step s) with skirts on the given sides; cols / rows hold its lines after
    static void LandLattice(MB b, int i0, int i1, int j0, int j1, int s, bool skL, bool skR, bool skB, bool skT, List<int> cols, List<int> rows)
    {
        cols.Clear(); for (int i = i0; i < i1; i += s) cols.Add(i); cols.Add(i1);
        rows.Clear(); for (int j = j0; j < j1; j += s) rows.Add(j); rows.Add(j1);
        int w = cols.Count, h = rows.Count;
        int start = b.v.Count;
        for (int r = 0; r < h; r++)
            for (int q = 0; q < w; q++)
            {
                int i = cols[q], j = rows[r]; float x = rx0 + i * B, z = rz0 + j * B;
                b.v.Add(new Vector3(x, gTop[j * gnx + i], z)); b.n.Add(Normal(i, j, s)); b.uv.Add(new Vector2(x, z));
            }
        if (bake && s == 1) BakeFine(b, start, w, h); // (shot builds' map mode: 2.7 m vertices, sharp baked shadows)
        else
        for (int r = 0; r + 1 < h; r++)
            for (int q = 0; q + 1 < w; q++)
            {
                int k = start + r * w + q;
                b.tri.Add(k); b.tri.Add(k + w); b.tri.Add(k + 1);
                b.tri.Add(k + 1); b.tri.Add(k + w); b.tri.Add(k + w + 1);
            }
        // skirts where a neighbour has another step (hide the cracks of the T-junctions)
        if (skL) Skirt(b, start, w, h, cols, rows, 0);
        if (skR) Skirt(b, start, w, h, cols, rows, 1);
        if (skB) Skirt(b, start, w, h, cols, rows, 2);
        if (skT) Skirt(b, start, w, h, cols, rows, 3);
    }
    static void BakeFine(MB b, int start, int w, int h)
    {
        int W = (w - 1) * BakeSub + 1, H = (h - 1) * BakeSub + 1; var idx = new int[W * H];
        for (int R = 0; R < H; R++)
            for (int Q = 0; Q < W; Q++)
            {
                int r = R / BakeSub, q = Q / BakeSub, fr = R - r * BakeSub, fq = Q - q * BakeSub;
                if (fr == 0 && fq == 0) { idx[R * W + Q] = start + r * w + q; continue; }
                if (q == w - 1) { q--; fq = BakeSub; } // (on the last column / row: the cell before it)
                if (r == h - 1) { r--; fr = BakeSub; }
                float a = fq / (float)BakeSub, c = fr / (float)BakeSub; int k = start + r * w + q;
                Vector3 p00 = b.v[k], p10 = b.v[k + 1], p01 = b.v[k + w], p11 = b.v[k + w + 1];
                float x = p00.x + (p10.x - p00.x) * a, z = p00.z + (p01.z - p00.z) * c;
                float y = a + c <= 1f ? p00.y + a * (p10.y - p00.y) + c * (p01.y - p00.y) : p11.y + (1f - a) * (p01.y - p11.y) + (1f - c) * (p10.y - p11.y);
                var nn = ((b.n[k] * (1f - a) + b.n[k + 1] * a) * (1f - c) + (b.n[k + w] * (1f - a) + b.n[k + w + 1] * a) * c).normalized;
                idx[R * W + Q] = b.v.Count; b.v.Add(new Vector3(x, y, z)); b.n.Add(nn); b.uv.Add(new Vector2(x, z));
            }
        for (int R = 0; R + 1 < H; R++)
            for (int Q = 0; Q + 1 < W; Q++)
            {
                int k00 = idx[R * W + Q], k10 = idx[R * W + Q + 1], k01 = idx[(R + 1) * W + Q], k11 = idx[(R + 1) * W + Q + 1];
                b.tri.Add(k00); b.tri.Add(k01); b.tri.Add(k10);
                b.tri.Add(k10); b.tri.Add(k01); b.tri.Add(k11);
            }
    }
    // must the coarse ground stay below this grid point? (the circuit's own ground, streets, water)
    static bool Keep(int i, int j)
    {
        if (gW[j * gnx + i] < 0.999f) return true;
        float x = rx0 + i * B, z = rz0 + j * B; int t = Texel(x, z);
        if (t < 0) return false;
        if ((lflag[t] & 1) != 0) return true;
        int id = lid[t]; return id != 0 && D.aKind[id - 1] == 5;
    }
    // the coarse twin of a fine tile (see TerrainMeshes); fine = the tile's own mesh (its first w x h vertices: the lattice)
    static void Coarse(MB b, MB fine, int i0, int i1, int j0, int j1, int s, List<int> cols, List<int> rows)
    {
        int w = cols.Count, h = rows.Count;   // the fine lattice (LandLattice just filled cols / rows)
        cCols.Clear(); for (int i = i0; i < i1; i += CS) cCols.Add(i); cCols.Add(i1);
        cRows.Clear(); for (int j = j0; j < j1; j += CS) cRows.Add(j); cRows.Add(j1);
        int cw = cCols.Count, ch = cRows.Count, n = cw * ch;
        if (cY.Length < n) { cY = new float[n]; cDrop = new float[n]; }
        for (int r = 0; r < ch; r++) for (int q = 0; q < cw; q++) { cY[r * cw + q] = gTop[cRows[r] * gnx + cCols[q]]; cDrop[r * cw + q] = 0f; }
        // lower the inner corners where a kept point (on the fine lattice) would end up under the coarse surface
        for (int r = 0; r + 1 < ch; r++)
            for (int q = 0; q + 1 < cw; q++)
            {
                int ia = cCols[q], ib = cCols[q + 1], ja = cRows[r], jb = cRows[r + 1];
                for (int j = ja; j <= jb; j += s)
                    for (int i = ia; i <= ib; i += s)
                    {
                        if (!Keep(i, j)) continue;
                        float a = (float)(i - ia) / (ib - ia), bb = (float)(j - ja) / (jb - ja);
                        int k00 = r * cw + q, k10 = k00 + 1, k01 = k00 + cw, k11 = k01 + 1;
                        float w00, w10, w01, w11;
                        if (a + bb <= 1f) { w00 = 1f - a - bb; w10 = a; w01 = bb; w11 = 0f; } else { w00 = 0f; w11 = a + bb - 1f; w01 = 1f - a; w10 = 1f - bb; }
                        float hc = w00 * cY[k00] + w10 * cY[k10] + w01 * cY[k01] + w11 * cY[k11];
                        float ex = hc - (gTop[j * gnx + i] - 0.05f); if (ex <= 0f) continue;
                        // only inner corners move (the border stays the fine tile's own edge)
                        bool in00 = q > 0 && r > 0, in10 = q + 1 < cw - 1 && r > 0, in01 = q > 0 && r + 1 < ch - 1, in11 = q + 1 < cw - 1 && r + 1 < ch - 1;
                        float ws = (in00 ? w00 : 0f) + (in10 ? w10 : 0f) + (in01 ? w01 : 0f) + (in11 ? w11 : 0f);
                        if (ws < 0.05f) continue; // (next to the border: the fan's fine edge covers it)
                        float d = ex / ws;
                        if (in00 && w00 > 0f) cDrop[k00] = Mathf.Max(cDrop[k00], d);
                        if (in10 && w10 > 0f) cDrop[k10] = Mathf.Max(cDrop[k10], d);
                        if (in01 && w01 > 0f) cDrop[k01] = Mathf.Max(cDrop[k01], d);
                        if (in11 && w11 > 0f) cDrop[k11] = Mathf.Max(cDrop[k11], d);
                    }
            }
        // vertices: the coarse lattice (border ones copied from the fine tile, so the edges match exactly)
        int start = b.v.Count;
        for (int r = 0; r < ch; r++)
            for (int q = 0; q < cw; q++)
            {
                int i = cCols[q], j = cRows[r]; float x = rx0 + i * B, z = rz0 + j * B;
                b.v.Add(new Vector3(x, cY[r * cw + q] - cDrop[r * cw + q], z)); b.n.Add(Normal(i, j, CS)); b.uv.Add(new Vector2(x, z));
            }
        for (int r = 0; r + 1 < ch; r++)
            for (int q = 0; q + 1 < cw; q++)
            {
                int k = start + r * cw + q;
                bool eL = q == 0, eR = q + 1 == cw - 1, eB = r == 0, eT = r + 1 == ch - 1;
                if (!eL && !eR && !eB && !eT)
                {
                    b.tri.Add(k); b.tri.Add(k + cw); b.tri.Add(k + 1);
                    b.tri.Add(k + 1); b.tri.Add(k + cw); b.tri.Add(k + cw + 1);
                    continue;
                }
                // an edge cell: its outline (clockwise seen from above: up the left side, along the top, down the right,
                // back along the bottom), with every fine vertex on the tile's border, fanned round a centre point
                int ia = cCols[q], ib = cCols[q + 1], ja = cRows[r], jb = cRows[r + 1];
                loop.Clear();
                loop.Add(k);
                if (eL) Between(fine, b, cols, rows, ia, ja, jb, s, false, false);
                loop.Add(k + cw);
                if (eT) Between(fine, b, cols, rows, jb, ia, ib, s, true, false);
                loop.Add(k + cw + 1);
                if (eR) Between(fine, b, cols, rows, ib, ja, jb, s, false, true);
                loop.Add(k + 1);
                if (eB) Between(fine, b, cols, rows, ja, ia, ib, s, true, true);
                int mi = (ia + ib) / 2, mj = (ja + jb) / 2; float my = gTop[mj * gnx + mi];
                for (int j = ja; j <= jb; j += s) for (int i = ia; i <= ib; i += s) if (Keep(i, j)) my = Mathf.Min(my, gTop[j * gnx + i] - 0.05f);
                int cIdx = b.v.Count; float mx = rx0 + mi * B, mz = rz0 + mj * B;
                b.v.Add(new Vector3(mx, my, mz)); b.n.Add(Normal(mi, mj, CS)); b.uv.Add(new Vector2(mx, mz));
                for (int e = 0; e < loop.Count; e++) { b.tri.Add(cIdx); b.tri.Add(loop[e]); b.tri.Add(loop[(e + 1) % loop.Count]); }
            }
    }
    static void Between(MB fine, MB b, List<int> cols, List<int> rows, int at, int a, int e, int s, bool alongX, bool reverse)
    {
        tmpIdx.Clear();
        var line = alongX ? cols : rows;
        for (int m = 0; m < line.Count; m++)
        {
            int g = line[m]; if (g <= a || g >= e) continue;
            tmpIdx.Add(alongX ? FineVertex(fine, b, cols, rows, g, at) : FineVertex(fine, b, cols, rows, at, g));
        }
        if (reverse) tmpIdx.Reverse();
        loop.AddRange(tmpIdx);
    }
    // a vertex of the fine tile's lattice (grid point i, j) copied into the coarse mesh
    static int FineVertex(MB fine, MB b, List<int> cols, List<int> rows, int i, int j)
    {
        int q = cols.IndexOf(i), r = rows.IndexOf(j), w = cols.Count;
        int k = r * w + q; b.v.Add(fine.v[k]); b.n.Add(fine.n[k]); b.uv.Add(fine.uv[k]);
        return b.v.Count - 1;
    }
    // side 0 left (first column), 1 right, 2 bottom (first row), 3 top
    static void Skirt(MB b, int start, int w, int h, List<int> cols, List<int> rows, int side)
    {
        int cnt = side < 2 ? h : w, first = b.v.Count;
        int Idx(int e) => start + (side < 2 ? e * w + (side == 0 ? 0 : w - 1) : (side == 2 ? 0 : h - 1) * w + e);
        for (int e = 0; e < cnt; e++)
        {
            int vi = Idx(e); var top = b.v[vi]; float lo = top.y;
            if (side < 2)
            {
                int i = cols[side == 0 ? 0 : w - 1], ja = rows[Mathf.Max(0, e - 1)], jb = rows[Mathf.Min(h - 1, e + 1)];
                for (int j = ja; j <= jb; j++) lo = Mathf.Min(lo, gTop[j * gnx + i]);
            }
            else
            {
                int j = rows[side == 2 ? 0 : h - 1], ia = cols[Mathf.Max(0, e - 1)], ib = cols[Mathf.Min(w - 1, e + 1)];
                for (int i = ia; i <= ib; i++) lo = Mathf.Min(lo, gTop[j * gnx + i]);
            }
            b.v.Add(new Vector3(top.x, lo - 0.6f, top.z)); b.n.Add(b.n[vi]); b.uv.Add(b.uv[vi]);
        }
        for (int e = 0; e + 1 < cnt; e++)
        {
            int t0 = Idx(e), t1 = Idx(e + 1), d0 = first + e, d1 = first + e + 1;
            b.tri.Add(t0); b.tri.Add(t1); b.tri.Add(d0); b.tri.Add(t1); b.tri.Add(d1); b.tri.Add(d0);
            b.tri.Add(t0); b.tri.Add(d0); b.tri.Add(t1); b.tri.Add(t1); b.tri.Add(d0); b.tri.Add(d1);
        }
    }

    // ---------------------------------------------------------------- water surfaces
    static void WaterMeshes()
    {
        var tl = new List<int>();
        for (int p = 0; p < D.aN; p++)
        {
            if (D.aKind[p] != 5 || D.aCnt[p] < 3 || float.IsNaN(waterL[p])) continue;
            int n = D.aCnt[p], o = D.aOff[p];
            var x = new float[n]; var z = new float[n];
            System.Array.Copy(D.aX, o, x, 0, n); System.Array.Copy(D.aZ, o, z, 0, n);
            n = WorldGeo.Clean(x, z, n); if (n < 3) continue;
            float tol = 0.8f;
            n = WorldGeo.Simplify(x, z, n, tol, true);
            while (n > 1500) { tol *= 2f; n = WorldGeo.Simplify(x, z, n, tol, true); }
            n = WorldGeo.ClipRect(ref x, ref z, n, rx0, rz0, rx1, rz1);
            n = WorldGeo.Clean(x, z, n); if (n < 3) continue;
            tl.Clear(); WorldGeo.Triangulate(x, z, n, tl);
            float L = waterL[p], mx = 0, mz = 0;
            for (int k = 0; k < n; k++) { mx += x[k]; mz += z[k]; }
            var b = Buf(SWater, 0, n); // (all water in one mesh: a few thousand vertices, one draw call)
            int start = b.v.Count;
            for (int k = 0; k < n; k++) { b.v.Add(new Vector3(x[k], L, z[k])); b.n.Add(Vector3.up); b.uv.Add(Vector2.zero); }
            for (int k = 0; k + 2 < tl.Count; k += 3)
            {
                int a = tl[k], c = tl[k + 1], e = tl[k + 2];
                float tx = (x[a] + x[c] + x[e]) / 3f, tz = (z[a] + z[c] + z[e]) / 3f;
                if (Dist(tx, tz) < c0 - 3f || PadDist(tx, tz) < 5f) continue; // never over the circuit's own ground
                b.tri.Add(start + a); b.tri.Add(start + e); b.tri.Add(start + c); // (counter-clockwise from above -> Unity's winding)
            }
        }
    }
}
