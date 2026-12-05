// RibbonLod.cs — a far LOD for the circuit's own ribbons: the road (with its kerbs), the verges, the gravel traps, the
// run-off strips (astroturf / painted asphalt) and the street pavements. WorldBuilder builds each of them once at full
// resolution, a cross-section row every track point (~2 m) all round the lap, so a stretch 600 m away still drew every
// row: sub-pixel triangles that cost vertex and binning work on a tile GPU and look no different from far fewer.
// Called once per world build by WorldBuilder.Build, after the light bake, BakeTint and RoadShadow (the vertex colours
// are final, so the twins copy them) and before SectorVisibility.Prepare and static batching. Load time only:
//  1. Rows. Every vertex of these meshes carries its metres along the lap (Road: uv0.y; Verge, Gravel, Astroturf:
//     uv2.y; Pavement: uv0.y x 6), so its track row is exact. A mesh is cut into its connected pieces (the road, each
//     kerb run, each verge side, each gravel run, each 1-row run-off segment); a piece is used as a strip when it is a
//     clean grid (the same columns in every row, two triangles per quad, one diagonal, one winding). Consecutive
//     run-off segments whose end and start rows match (same positions, attributes within the tolerances) are chained
//     into one strip; a paint or kerb change breaks the chain, so it stays a crisp line. Anything else is copied as is.
//  2. Kept rows: ONE set for the whole circuit, so the road, kerbs, run-off strips, gravel and verges that meet side by
//     side keep meeting on the same chords. Every 4th row (~8 m), every tile seam, every strip's first and last row
//     (kerb, gravel and paint changes); then any span whose dropped rows lie further than the tolerances from the
//     straight interpolation between its end rows (0.1 m across, 0.03 m up, normal, baked colour, every UV channel)
//     is halved until none is left: tight bends, crests, shade, paint and kerb-exit ridges keep their rows.
//  3. Tiles: the lap is cut into runs of 128 rows (~256 m). A tile holds the fine triangles of every ribbon in its rows
//     (exactly the original ones) and a coarse twin (kept rows only, every column, every attribute copied from the fine
//     vertices) behind one LODGroup. Neighbouring tiles share their seam row (identical vertices) at both LODs and the
//     ribbons share their kept rows, so nothing cracks. The switch is screen-size based (Unity: distance from the
//     tile's bounds centre): the twin shows only once no vertex of the tile is nearer than NearM (Medium 350 m, Low
//     300, High 400) at the 62 degree chase lens (the quality level's LOD bias compensated, as CarLod does), so a
//     zoomed TV lens keeps the fine tile further out. The twin is never culled. A ribbon piece whose twin would save
//     < 15 % (twisty stretches) gets none and stays out of the LODGroup (always drawn, as before).
// SectorVisibility leaves the tiles alone (renderers under a LODGroup are not split) and still switches every renderer
// with forceRenderingOff; a twin has the same bounds as its fine tile, so both land in the same view sets. Names stay
// ("Road", "Verge", ...): the ground rules, the road's occlusion exemption, StartGrid.Paint and PerfStats' groups work
// as before; PerfStats counts the drawn twins ("rlod").
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;
using UnityEngine.Rendering;

public static class RibbonLod
{
    public static bool Enabled = true;     // (false before a load: the old full-resolution ribbons, for an A/B)
    public static int Tiles, Twins, RowsKept, RowsAll; public static long FineTris, CoarseTris; public static float BuildMs;
    // coarse twin -> its fine twin's triangles (SectorVisibility.TwinFine, PerfStats)
    static readonly Dictionary<Renderer, int> twinFine = new Dictionary<Renderer, int>();
    public static int FineOf(Renderer r) => r != null && twinFine.TryGetValue(r, out int n) ? n : 0;

    // ---------------------------------------------------------------- tuning
    const float RowM = 8f, TileM = 256f, TwinMin = 0.85f;
    // (first build: 0.1 / 0.03 / 0.04 / 0.05 / 0.08 / 0.15 kept 75-89 % of the rows on the real tracks, saving little; at
    // 350 m a pixel is ~0.6 m, so 0.2 m across / 0.08 m up and a 0.1 colour step are far under a pixel or a visible tone)
    const float TolH = 0.2f, TolV = 0.08f, TolN = 0.08f, TolC = 0.1f, TolA = 0.12f, TolUv = 0.25f;
    static readonly int[] fails = new int[5]; // load log: which test kept rows (across, up, normal, colour, uv)
    const float Tan31 = 0.6009f, Never = 1e-6f; // tan(62 deg / 2); the twin's own cull height (never reached)
    static float NearM(int gfx) => gfx >= 3 ? 360f : gfx == 2 ? 300f : 260f; // (was 400 / 350 / 300; the twin's error is under a pixel there)
    // the ribbons: object name, the uv channel holding the metres along the lap, and its scale
    static readonly string[] Names = { "Road", "Verge", "Gravel", "Astroturf", "Pavement" };
    static readonly int[] AlongCh = { 0, 2, 2, 2, 0 };
    static readonly float[] AlongK = { 1f, 1f, 1f, 1f, 6f };

    // ---------------------------------------------------------------- data
    class Src
    {
        public int type; public MeshRenderer r; public Mesh m;
        public Vector3[] v, n; public Vector4[] tg; public Color[] cF; public Color32[] cB;
        public readonly List<Vector4>[] uv = new List<Vector4>[4]; public readonly int[] dim = new int[4];
        public int[] tri, row, col, comp, stamp, map; public int mk;
        public readonly List<Comp> comps = new List<Comp>(); public readonly List<Strip> strips = new List<Strip>();
        public List<int>[] fine, coarse;
    }
    // a connected piece: rows rMin..rMax, nc columns, grid[(r - rMin) * nc + c] = vertex; diag 0: quads split along
    // (r, c)-(r+1, c+1), 1: along (r, c+1)-(r+1, c); sign: the winding in (row, column) space
    class Comp { public int rMin = int.MaxValue, rMax = int.MinValue, nc, diag = -1, sign; public bool ok = true; public int[] grid; public Comp next, prev; }
    // a chain of pieces: s = the vertex a span leaving row r starts from, e = the one a span arriving at row r ends on
    // (the same vertex except where two chained pieces meet)
    class Strip { public int rMin, rMax, nc, diag, sign; public int[] s, e; }

    // ================================================================ build
    public static void Build(Track t, GameObject root)
    {
        Tiles = Twins = RowsKept = RowsAll = 0; FineTris = CoarseTris = 0; BuildMs = 0f; twinFine.Clear(); System.Array.Clear(fails, 0, fails.Length);
        if (!Enabled || t == null || root == null || t.N < 16) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var srcs = new List<Src>();
        int S = Mathf.Max(1, Mathf.RoundToInt(RowM / (float)t.ds));
        int TR = S * Mathf.Max(1, Mathf.RoundToInt(TileM / (S * (float)t.ds)));
        int maxRow = 0, nT = 1; bool[] keep = null;
        try
        {
            // 1. the ribbons and their strips (nothing in the scene is changed yet)
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                int type = System.Array.IndexOf(Names, r.gameObject.name); if (type < 0) continue;
                var s = Read(r, type, t.ds, t.N + 1);
                if (s == null) continue;
                Analyse(s);
                if (s.strips.Count == 0) continue;
                srcs.Add(s);
                for (int i = 0; i < s.row.Length; i++) if (s.row[i] > maxRow) maxRow = s.row[i];
            }
            if (srcs.Count == 0) return;
            // 2. the kept rows
            keep = KeepRows(srcs, S, maxRow);
            RowsAll = maxRow + 1; for (int r = 0; r <= maxRow; r++) if (keep[r]) RowsKept++;

            // 3. the tiles: fine triangles (the original ones) and the coarse twin's, per ribbon
            nT = Mathf.Max(1, (maxRow + TR / 2) / TR);
            foreach (var s in srcs) Cut(s, keep, TR, nT);
        }
        catch (System.Exception e) { Debug.LogError("RibbonLod: " + e); return; }

        BuildMs = (float)sw.Elapsed.TotalMilliseconds;
        // 4. the objects
        try { Emit(t, root, srcs, nT, TR); }
        catch (System.Exception e) { Debug.LogError("RibbonLod: " + e); }
    }

    static int TileOf(int r, int TR, int nT) => Mathf.Min(nT - 1, r / TR);

    // ---------------------------------------------------------------- 2. kept rows (one set for every ribbon)
    static bool[] KeepRows(List<Src> srcs, int S, int maxRow)
    {
        var keep = new bool[maxRow + 1];
        for (int r = 0; r <= maxRow; r++) keep[r] = r % S == 0 || r == maxRow;
        foreach (var s in srcs) foreach (var st in s.strips) { keep[st.rMin] = true; keep[st.rMax] = true; }
        for (int pass = 0; pass < 16; pass++)
        {
            bool changed = false;
            foreach (var s in srcs)
                foreach (var st in s.strips)
                {
                    int r0 = st.rMin;
                    for (int r = st.rMin + 1; r <= st.rMax; r++)
                    {
                        if (!keep[r]) continue;
                        if (r - r0 > 1 && !SpanOk(s, st, r0, r)) { keep[(r0 + r) / 2] = true; changed = true; }
                        r0 = r;
                    }
                }
            if (!changed) break;
        }
        return keep;
    }

    // ---------------------------------------------------------------- 3. tiles
    static void Cut(Src s, bool[] keep, int TR, int nT)
    {
        s.fine = new List<int>[nT]; s.coarse = new List<int>[nT];
        for (int k = 0; k < nT; k++) { s.fine[k] = new List<int>(); s.coarse[k] = new List<int>(); }
        var tri = s.tri;
        for (int k = 0; k < tri.Length; k += 3)
        {
            int a = tri[k], b = tri[k + 1], c = tri[k + 2];
            int tile = TileOf(Mathf.Min(s.row[a], Mathf.Min(s.row[b], s.row[c])), TR, nT);
            s.fine[tile].Add(a); s.fine[tile].Add(b); s.fine[tile].Add(c);
            int ci = s.comp[a];
            if (ci < 0 || !s.comps[ci].ok) { s.coarse[tile].Add(a); s.coarse[tile].Add(b); s.coarse[tile].Add(c); } // (not a strip: as it is)
        }
        foreach (var st in s.strips)
        {
            int r0 = st.rMin;
            for (int r = st.rMin + 1; r <= st.rMax; r++)
            {
                if (!keep[r]) continue;
                Span(st, r0, r, s.coarse[TileOf(r0, TR, nT)]);
                r0 = r;
            }
        }
    }

    // ---------------------------------------------------------------- 4. objects
    // a LODGroup per tile, fine pieces (LOD 0) and coarse twins (LOD 1). The first piece of each ribbon reuses its
    // original object and mesh (nothing is destroyed: static batching runs in this same frame).
    static void Emit(Track t, GameObject root, List<Src> srcs, int nT, int TR)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        float near = NearM(WorldBuilder.Gfx), bias = Mathf.Max(0.05f, QualitySettings.lodBias);
        var holder = new GameObject("RibbonLod").transform; holder.SetParent(root.transform, false);
        var fineR = new List<Renderer>(); var coarseR = new List<Renderer>();
        var reused = new bool[srcs.Count]; var twinned = new bool[srcs.Count];
        long[] fineBy = new long[Names.Length], coarseBy = new long[Names.Length];
        for (int k = 0; k < nT; k++)
        {
            Transform tile = null; fineR.Clear(); coarseR.Clear();
            for (int si = 0; si < srcs.Count; si++)
            {
                var s = srcs[si]; int fN = s.fine[k].Count / 3, cN = s.coarse[k].Count / 3; twinned[si] = false;
                if (fN == 0) continue;
                if (tile == null) { tile = new GameObject("RibbonTile" + k).transform; tile.SetParent(holder, false); Tiles++; }
                bool reuse = !reused[si]; reused[si] = true;
                var fm = Make(s, s.fine[k], reuse ? s.m : null);
                var fr = Piece(s, tile, fm, reuse);
                // a twin only where it saves enough; otherwise the fine piece is not in the LODGroup (always drawn)
                bool tw = cN > 0 && cN < fN * TwinMin;
                fineBy[s.type] += fN; coarseBy[s.type] += tw ? cN : fN; FineTris += fN; CoarseTris += tw ? cN : fN;
                if (!tw) continue;
                var cm = Make(s, s.coarse[k], null);
                cm.bounds = fm.bounds; // (the fine piece's box: the same view sets, frustum and LOD box)
                var cr = Piece(s, tile, cm, false);
                fineR.Add(fr); coarseR.Add(cr); twinFine[cr] = fN; twinned[si] = true;
            }
            if (coarseR.Count == 0) continue;
            Twins++;
            var lg = tile.gameObject.AddComponent<LODGroup>();
            lg.fadeMode = LODFadeMode.None; lg.animateCrossFading = false;
            var fa = fineR.ToArray(); var ca = coarseR.ToArray();
            lg.SetLODs(new[] { new LOD(0.5f, fa), new LOD(Never, ca) });
            lg.RecalculateBounds();
            // the farthest vertex from the LODGroup's reference point: the twin may only show once that point is
            // near + rho away, so no vertex of the switching pieces is nearer than `near`
            Vector3 refW = tile.TransformPoint(lg.localReferencePoint); float rho2 = 0f;
            for (int si = 0; si < srcs.Count; si++)
            {
                if (!twinned[si]) continue;
                var s = srcs[si]; var list = s.fine[k];
                for (int i = 0; i < list.Count; i++) { float d2 = (s.v[list[i]] - refW).sqrMagnitude; if (d2 > rho2) rho2 = d2; }
            }
            float thr = lg.size * bias / (2f * (near + Mathf.Sqrt(rho2)) * Tan31);
            lg.SetLODs(new[] { new LOD(Mathf.Clamp(thr, Never * 10f, 0.99f), fa), new LOD(Never, ca) });
        }
        BuildMs += (float)sw.Elapsed.TotalMilliseconds;
        var sb = new System.Text.StringBuilder();
        sb.Append("RibbonLod ").Append(t.def != null ? t.def.id : "?").Append(": ").Append(Tiles).Append(" tiles of ").Append(TR).Append(" rows, ")
          .Append(Twins).Append(" with far twins (from ").Append(near.ToString("0")).Append(" m, LOD bias ").Append(bias.ToString("0.00")).Append("), rows kept ")
          .Append(RowsKept).Append('/').Append(RowsAll).Append(", far triangles");
        for (int i = 0; i < Names.Length; i++) if (fineBy[i] > 0) sb.Append(' ').Append(Names[i]).Append(' ').Append(fineBy[i]).Append("->").Append(coarseBy[i]);
        sb.Append(", ").Append(BuildMs.ToString("0")).Append(" ms, rows kept by across/up/normal/colour/uv ")
          .Append(fails[0]).Append('/').Append(fails[1]).Append('/').Append(fails[2]).Append('/').Append(fails[3]).Append('/').Append(fails[4]);
        Debug.Log(sb.ToString());
    }

    // ---------------------------------------------------------------- 1. read a ribbon, its rows
    static Src Read(MeshRenderer r, int type, double ds, int rowLimit)
    {
        var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null;
        if (m == null || !m.isReadable || m.subMeshCount != 1 || m.GetTopology(0) != MeshTopology.Triangles) return null;
        // (a plain world-space piece, as WorldBuilder.MeshObj makes it: the object is reused for the first tile)
        if (!r.transform.localToWorldMatrix.isIdentity || r.transform.childCount > 0 || r.GetComponents<Component>().Length != 3) return null;
        if (r.GetComponentInParent<LODGroup>() != null) return null;
        int ch = AlongCh[type]; var at = VertexAttribute.TexCoord0 + ch;
        if (!m.HasVertexAttribute(at) || m.GetVertexAttributeDimension(at) < 2) return null;
        var s = new Src { type = type, r = r, m = m };
        s.v = m.vertices; s.tri = m.triangles;
        int nv = s.v.Length; if (nv < 4 || s.tri.Length < 6) return null;
        if (m.HasVertexAttribute(VertexAttribute.Normal)) s.n = m.normals;
        if (m.HasVertexAttribute(VertexAttribute.Tangent)) s.tg = m.tangents;
        if (m.HasVertexAttribute(VertexAttribute.Color))
        {
            if (m.GetVertexAttributeFormat(VertexAttribute.Color) == VertexAttributeFormat.UNorm8) s.cB = m.colors32; else s.cF = m.colors;
        }
        for (int c = 0; c < 4; c++)
        {
            var a = VertexAttribute.TexCoord0 + c;
            if (!m.HasVertexAttribute(a)) continue;
            s.dim[c] = m.GetVertexAttributeDimension(a); s.uv[c] = new List<Vector4>(nv); m.GetUVs(c, s.uv[c]);
        }
        var al = s.uv[ch]; if (al == null || al.Count != nv) return null;
        s.row = new int[nv]; float k = AlongK[type] / (float)ds;
        for (int i = 0; i < nv; i++)
        {
            float f = al[i].y * k; int rr = Mathf.RoundToInt(f);
            if (Mathf.Abs(f - rr) > 0.02f || rr < 0 || rr > rowLimit) return null; // not a lap ribbon after all
            s.row[i] = rr;
        }
        s.stamp = new int[nv]; s.map = new int[nv];
        return s;
    }

    // ---------------------------------------------------------------- 1. pieces, grids, chains
    static void Analyse(Src s)
    {
        int nv = s.v.Length; var tri = s.tri; var row = s.row;
        // connected pieces (union-find over the triangles)
        var par = new int[nv]; for (int i = 0; i < nv; i++) par[i] = i;
        var used = new bool[nv];
        for (int k = 0; k < tri.Length; k += 3)
        {
            int a = Root(par, tri[k]);
            for (int e = 0; e < 3; e++) { used[tri[k + e]] = true; int b = Root(par, tri[k + e]); if (b != a) par[b] = a; }
        }
        s.comp = new int[nv]; s.col = new int[nv];
        var idOf = new int[nv]; for (int i = 0; i < nv; i++) idOf[i] = -1;
        for (int i = 0; i < nv; i++)
        {
            if (!used[i]) { s.comp[i] = -1; continue; }
            int rt = Root(par, i);
            if (idOf[rt] < 0) { idOf[rt] = s.comps.Count; s.comps.Add(new Comp()); }
            var c = s.comps[idOf[rt]]; s.comp[i] = idOf[rt];
            if (row[i] < c.rMin) c.rMin = row[i];
            if (row[i] > c.rMax) c.rMax = row[i];
        }
        // columns: the vertices of a row, in the order they were made (WorldBuilder emits rows left to right)
        var cnt = new int[s.comps.Count][];
        for (int ci = 0; ci < s.comps.Count; ci++) { var c = s.comps[ci]; cnt[ci] = new int[c.rMax - c.rMin + 1]; if (c.rMax <= c.rMin) c.ok = false; }
        for (int i = 0; i < nv; i++) { int ci = s.comp[i]; if (ci < 0) continue; s.col[i] = cnt[ci][row[i] - s.comps[ci].rMin]++; }
        for (int ci = 0; ci < s.comps.Count; ci++)
        {
            var c = s.comps[ci]; if (!c.ok) continue;
            c.nc = cnt[ci][0];
            for (int r = 0; r < cnt[ci].Length; r++) if (cnt[ci][r] != c.nc) { c.ok = false; break; }
            if (c.nc < 2) c.ok = false;
            if (c.ok) c.grid = new int[cnt[ci].Length * c.nc];
        }
        for (int i = 0; i < nv; i++)
        {
            int ci = s.comp[i]; if (ci < 0) continue; var c = s.comps[ci];
            if (c.ok) c.grid[(row[i] - c.rMin) * c.nc + s.col[i]] = i;
        }
        // every triangle: three corners of one quad (r, c)..(r+1, c+1); each quad exactly two, one diagonal, one winding
        var quadN = new byte[s.comps.Count][]; var quadMiss = new byte[s.comps.Count][];
        for (int ci = 0; ci < s.comps.Count; ci++)
        {
            var c = s.comps[ci]; if (!c.ok) continue;
            int q = (c.rMax - c.rMin) * (c.nc - 1); quadN[ci] = new byte[q]; quadMiss[ci] = new byte[q];
        }
        for (int k = 0; k < tri.Length; k += 3)
        {
            int ci = s.comp[tri[k]]; var c = s.comps[ci]; if (!c.ok) continue;
            int r0 = Mathf.Min(row[tri[k]], Mathf.Min(row[tri[k + 1]], row[tri[k + 2]]));
            int c0 = Mathf.Min(s.col[tri[k]], Mathf.Min(s.col[tri[k + 1]], s.col[tri[k + 2]]));
            int mask = 0; bool bad = r0 + 1 > c.rMax || c0 + 1 >= c.nc;
            for (int e = 0; e < 3 && !bad; e++)
            {
                int dr = row[tri[k + e]] - r0, dc = s.col[tri[k + e]] - c0;
                if (dr > 1 || dc > 1) { bad = true; break; }
                int bit = 1 << (dr * 2 + dc); if ((mask & bit) != 0) bad = true; mask |= bit;
            }
            if (bad) { c.ok = false; continue; }
            int miss = 0; while (((mask >> miss) & 1) != 0) miss++;      // the corner this triangle leaves out
            int diag = miss == 0 || miss == 3 ? 1 : 0;
            int ar = row[tri[k + 1]] - row[tri[k]], ac = s.col[tri[k + 1]] - s.col[tri[k]];
            int br = row[tri[k + 2]] - row[tri[k]], bc = s.col[tri[k + 2]] - s.col[tri[k]];
            int sign = ar * bc - ac * br > 0 ? 1 : -1;
            if (c.diag < 0) { c.diag = diag; c.sign = sign; }
            else if (c.diag != diag || c.sign != sign) { c.ok = false; continue; }
            int qi = (r0 - c.rMin) * (c.nc - 1) + c0;
            quadN[ci][qi]++; quadMiss[ci][qi] |= (byte)(1 << miss);
        }
        for (int ci = 0; ci < s.comps.Count; ci++)
        {
            var c = s.comps[ci]; if (!c.ok) continue;
            int want = c.diag == 1 ? (1 | 8) : (2 | 4);
            for (int q = 0; q < quadN[ci].Length; q++) if (quadN[ci][q] != 2 || quadMiss[ci][q] != want) { c.ok = false; break; }
        }
        // chains: a piece whose first row is exactly the previous piece's last row (run-off segments)
        var byStart = new Dictionary<int, List<Comp>>();
        foreach (var c in s.comps)
        {
            if (!c.ok) continue;
            if (!byStart.TryGetValue(c.rMin, out var l)) byStart[c.rMin] = l = new List<Comp>();
            l.Add(c);
        }
        foreach (var a in s.comps)
        {
            if (!a.ok || !byStart.TryGetValue(a.rMax, out var l)) continue;
            int lastRow = (a.rMax - a.rMin) * a.nc;
            foreach (var b in l)
            {
                if (b == a || b.prev != null || b.nc != a.nc || b.diag != a.diag || b.sign != a.sign) continue;
                bool same = true;
                for (int c = 0; c < a.nc && same; c++) same = Same(s, a.grid[lastRow + c], b.grid[c]);
                if (!same) continue;
                a.next = b; b.prev = a; break;
            }
        }
        foreach (var first in s.comps)
        {
            if (!first.ok || first.prev != null) continue;
            var last = first; while (last.next != null) last = last.next;
            var st = new Strip { rMin = first.rMin, rMax = last.rMax, nc = first.nc, diag = first.diag, sign = first.sign };
            int n = (st.rMax - st.rMin + 1) * st.nc; st.s = new int[n]; st.e = new int[n];
            for (int i = 0; i < n; i++) st.e[i] = -1;
            for (var c = first; c != null; c = c.next)
                for (int r = c.rMin; r <= c.rMax; r++)
                    for (int k = 0; k < c.nc; k++)
                    {
                        int vi = c.grid[(r - c.rMin) * c.nc + k], idx = (r - st.rMin) * st.nc + k;
                        st.s[idx] = vi;                   // (the later piece's start wins)
                        if (st.e[idx] < 0) st.e[idx] = vi; // (the earlier piece's end stays)
                    }
            s.strips.Add(st);
        }
    }
    static int Root(int[] par, int x)
    {
        while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; }
        return x;
    }

    // ---------------------------------------------------------------- 2. tolerances
    // vertex v against the straight interpolation between a and b at f (position, normal, colour, every UV channel)
    static bool Close(Src s, int v, int a, int b, float f)
    {
        Vector3 pa = s.v[a], d = s.v[v] - (pa + (s.v[b] - pa) * f);
        if (d.x * d.x + d.z * d.z > TolH * TolH) { fails[0]++; return false; }
        if (Mathf.Abs(d.y) > TolV) { fails[1]++; return false; }
        if (s.n != null)
        {
            Vector3 na = s.n[a], dn = s.n[v] - (na + (s.n[b] - na) * f);
            if (dn.sqrMagnitude > TolN * TolN) { fails[2]++; return false; }
        }
        if (s.cF != null && !ColOk(s.cF[v], s.cF[a], s.cF[b], f)) { fails[3]++; return false; }
        if (s.cB != null && !ColOk(s.cB[v], s.cB[a], s.cB[b], f)) { fails[3]++; return false; }
        for (int ch = 0; ch < 4; ch++)
        {
            var u = s.uv[ch]; if (u == null) continue;
            Vector4 ua = u[a], du = u[v] - (ua + (u[b] - ua) * f);
            if (Mathf.Abs(du.x) > TolUv || Mathf.Abs(du.y) > TolUv || Mathf.Abs(du.z) > TolUv || Mathf.Abs(du.w) > TolUv) { fails[4]++; return false; }
        }
        return true;
    }
    static bool ColOk(Color c, Color a, Color b, float f)
    {
        Color q = Color.LerpUnclamped(a, b, f);
        return Mathf.Abs(c.r - q.r) <= TolC && Mathf.Abs(c.g - q.g) <= TolC && Mathf.Abs(c.b - q.b) <= TolC && Mathf.Abs(c.a - q.a) <= TolA;
    }
    // two copies of one row vertex (chained pieces): the very same position, the rest within the tolerances
    static bool Same(Src s, int a, int b)
    {
        Vector3 p = s.v[a], q = s.v[b];
        if (p.x != q.x || p.y != q.y || p.z != q.z) return false;
        return Close(s, b, a, a, 0f);
    }
    // every dropped row of the span r0..r1 (both copies where two pieces meet) close to the straight interpolation
    static bool SpanOk(Src s, Strip st, int r0, int r1)
    {
        int nc = st.nc, a0 = (r0 - st.rMin) * nc, b0 = (r1 - st.rMin) * nc;
        for (int k = r0 + 1; k < r1; k++)
        {
            float f = (k - r0) / (float)(r1 - r0); int k0 = (k - st.rMin) * nc;
            for (int c = 0; c < nc; c++)
            {
                int a = st.s[a0 + c], b = st.e[b0 + c], ve = st.e[k0 + c], vs = st.s[k0 + c];
                if (!Close(s, ve, a, b, f)) return false;
                if (vs != ve && !Close(s, vs, a, b, f)) return false;
            }
        }
        return true;
    }

    // ---------------------------------------------------------------- 3. the twin's quads
    // one span r0..r1 of a strip, every column: corners A (r0, c), B (r0, c+1), C (r1, c), D (r1, c+1), split along the
    // strip's own diagonal, wound as the original (all four triangles below are positive in (row, column) space)
    static void Span(Strip st, int r0, int r1, List<int> outTri)
    {
        int nc = st.nc, a0 = (r0 - st.rMin) * nc, b0 = (r1 - st.rMin) * nc; bool flip = st.sign < 0;
        for (int c = 0; c + 1 < nc; c++)
        {
            int A = st.s[a0 + c], B = st.s[a0 + c + 1], C = st.e[b0 + c], D = st.e[b0 + c + 1];
            if (st.diag == 0) { Tri(outTri, A, C, D, flip); Tri(outTri, A, D, B, flip); }
            else { Tri(outTri, A, C, B, flip); Tri(outTri, C, D, B, flip); }
        }
    }
    static void Tri(List<int> o, int a, int b, int c, bool flip)
    {
        o.Add(a);
        if (flip) { o.Add(c); o.Add(b); } else { o.Add(b); o.Add(c); }
    }

    // ---------------------------------------------------------------- 4. meshes and objects
    static readonly List<Vector3> bV = new List<Vector3>(), bN = new List<Vector3>();
    static readonly List<Vector4> bT = new List<Vector4>();
    static readonly List<Color> bC = new List<Color>(); static readonly List<Color32> bC32 = new List<Color32>();
    static readonly List<Vector4>[] bUv = { new List<Vector4>(), new List<Vector4>(), new List<Vector4>(), new List<Vector4>() };
    static readonly List<int> bTri = new List<int>();
    static readonly List<Vector2> u2 = new List<Vector2>(); static readonly List<Vector3> u3 = new List<Vector3>();

    // a mesh of the given triangles (source vertex indices), every attribute in its own format and dimension
    static Mesh Make(Src s, List<int> tri, Mesh dst)
    {
        bV.Clear(); bN.Clear(); bT.Clear(); bC.Clear(); bC32.Clear(); bTri.Clear();
        for (int ch = 0; ch < 4; ch++) bUv[ch].Clear();
        int id = ++s.mk;
        for (int k = 0; k < tri.Count; k++)
        {
            int vi = tri[k];
            if (s.stamp[vi] != id)
            {
                s.stamp[vi] = id; s.map[vi] = bV.Count; bV.Add(s.v[vi]);
                if (s.n != null) bN.Add(s.n[vi]);
                if (s.tg != null) bT.Add(s.tg[vi]);
                if (s.cF != null) bC.Add(s.cF[vi]);
                if (s.cB != null) bC32.Add(s.cB[vi]);
                for (int ch = 0; ch < 4; ch++) if (s.uv[ch] != null) bUv[ch].Add(s.uv[ch][vi]);
            }
            bTri.Add(s.map[vi]);
        }
        if (dst == null) dst = new Mesh(); else dst.Clear();
        dst.name = Names[s.type];
        dst.indexFormat = bV.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        dst.SetVertices(bV);
        if (s.n != null) dst.SetNormals(bN);
        if (s.tg != null) dst.SetTangents(bT);
        if (s.cF != null) dst.SetColors(bC);
        if (s.cB != null) dst.SetColors(bC32);
        for (int ch = 0; ch < 4; ch++) if (s.uv[ch] != null) SetUv(dst, ch, s.dim[ch], bUv[ch]);
        dst.SetTriangles(bTri, 0, true);
        return dst;
    }
    static void SetUv(Mesh m, int ch, int dim, List<Vector4> src)
    {
        if (dim <= 2) { u2.Clear(); for (int i = 0; i < src.Count; i++) u2.Add(src[i]); m.SetUVs(ch, u2); }
        else if (dim == 3) { u3.Clear(); for (int i = 0; i < src.Count; i++) u3.Add(src[i]); m.SetUVs(ch, u3); }
        else m.SetUVs(ch, src);
    }

    // a renderer for a piece, set up as the original (which the first piece of each ribbon reuses)
    static MeshRenderer Piece(Src s, Transform parent, Mesh mesh, bool reuse)
    {
        if (reuse)
        {
            s.r.transform.SetParent(parent, false);
            s.r.GetComponent<MeshFilter>().sharedMesh = mesh;
            return s.r;
        }
        var go = new GameObject(Names[s.type]); go.layer = s.r.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var nr = go.AddComponent<MeshRenderer>();
        nr.sharedMaterials = s.r.sharedMaterials; nr.shadowCastingMode = s.r.shadowCastingMode; nr.receiveShadows = s.r.receiveShadows;
        nr.lightProbeUsage = s.r.lightProbeUsage; nr.reflectionProbeUsage = s.r.reflectionProbeUsage; nr.enabled = s.r.enabled;
        go.SetActive(s.r.gameObject.activeSelf);
        return nr;
    }
}
