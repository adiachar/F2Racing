// RealWorldTrees.cs — trees and natural woods, the forest floor and the undergrowth. Part of RealWorld (partial class), moved out of RealWorld.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    static readonly List<Vector3> hidV = new List<Vector3>(), hidN = new List<Vector3>(); static readonly List<Vector2> hidUv = new List<Vector2>(), hidUv2 = new List<Vector2>();
    static readonly List<Color> hidCol = new List<Color>(); static readonly List<int> hidTri = new List<int>(); // (a hidden tree's cards, thrown away)
    // ---------------------------------------------------------------- trees (Environment's card atlas)
    struct TCand { public float x, z, h, pr, e; public byte src; } // src: 0 mapped, 1 woods, 2 other, 3 street bank, 4 young (a gap), 5 in front of the edge
    struct MPend { public float x, y, z, edge, sz; public Color lc; public int nc; }
    static void MarkPlanted(float x, float z)
    {
        int ci = Mathf.RoundToInt((x - rx0) / B), cj = Mathf.RoundToInt((z - rz0) / B);
        for (int j = Mathf.Max(0, cj - 1); j <= Mathf.Min(gnz - 1, cj + 1); j++)
            for (int i = Mathf.Max(0, ci - 1); i <= Mathf.Min(gnx - 1, ci + 1); i++) gPlant[j * gnx + i] = 1f;
    }
    // the value v with P(Noise() < v) = p (measured over 100,000 points; symmetric about 0.5)
    static float NoiseQ(float p)
    {
        if (p > 0.5f) return 1f - NoiseQ(1f - p);
        float f = Mathf.Clamp01(p) * 20f; int i = Mathf.Min(9, (int)f); return Mathf.Lerp(NoiseQT[i], NoiseQT[i + 1], f - i);
    }
    static float StandH(float x, float z) => 0.72f + 0.56f * Smooth((Noise(x / 80f, z / 80f, 304) - 0.25f) / 0.5f);
    static float Clump(float x, float z) { float g = Noise(x / 48f, z / 48f, 303); return 0.08f + 0.92f * Smooth((g - 0.15f) / 0.15f) + 0.25f * Smooth((g - 0.6f) / 0.12f); }
    static float Second(float x, float z) => thr2 < 0f ? 0f : Smooth((thr2 + 0.06f - Noise(x / 120f, z / 120f, 305)) / 0.12f);
    static float StandShade(float x, float z) => 0.9f + 0.2f * Noise(x / 70f, z / 70f, 307);
    // A card tree near the road for the TV cameras (GameManager.BuildTvCams reads CardCrowns as a crown box of radius 0.3 w
    // from 0.3 w up, w = the 4th value, and a thin trunk): natural woods make the box as wide as the tree's cards (a broad
    // crown is ~0.44 of its height across, not 0.3: a camera could stand inside the cards and film leaves), from 0.3 of the
    // height up; forest=0 keeps the old boxes. Half-widths as Environment.EmitTree draws them.
    static float HalfW(TreeKind k, float sz) => k == TreeKind.Spruce ? 3.6f * sz : k == TreeKind.Pine ? 4.75f * sz : k == TreeKind.Palm ? 4.2f * sz
        : k == TreeKind.Scrub ? 1.9f * sz : 4.4f * (sz > 1.2f ? 1.2f + (sz - 1.2f) * 0.6f : sz);
    // Shot builds' map mode (bake=1, the track guide; never in the game): straight down a card tree is a thin X and a
    // model tree's leaf clumps turn edge-on (both read as dark specks), so in that mode the 3D foliage is hidden
    // (ShotCine.BakeHide) and every tree is painted into the colour map instead: its shadow, then its crown, lit on the
    // sun's side (RealWorldAerial.BakeShadows). Here each card tree is noted: foot, crown height, radius, leaf colour.
    static void BakeCrown(MB mb, Vector3 foot, TreeKind tk, float sz, Color lc)
    {
        float hw = HalfW(tk, sz), h = BaseH(tk) * sz;
        bakeTrees.Add(new Vector4(foot.x, foot.z, h * 0.8f, hw * (tk == TreeKind.Spruce ? 0.75f : 0.9f))); bakeCols.Add(lc);
    }
    static void TvCrown(float x, float y, float z, float h, float halfW)
    {
        if (OldForest || halfW <= 0.3f * h) { CardCrowns.Add(new Vector4(x, y, z, h)); return; }
        CardCrowns.Add(new Vector4(x, y + 0.3f * h - halfW, z, halfW / 0.3f));
    }
    static void Woods(int i, int j, int k, float x, float z, float d, float ef, ref float p, List<TCand> cand, System.Random rnd)
    {
        float cl = Clump(x, z); p *= cl; if (cl < 0.3f) WoodGaps++;
        if (cl < 0.4f) // a gap: dense young trees (the ground under them stays green: not marked planted)
        {
            float py = 2.2f * (1f - cl / 0.4f) * woodsK * (ef < 12f ? 1f : deepK); int n = (int)py + (rnd.NextDouble() < py - (int)py ? 1 : 0);
            for (int q = 0; q < n; q++) cand.Add(new TCand { x = x + ((float)rnd.NextDouble() - 0.5f) * B, z = z + ((float)rnd.NextDouble() - 0.5f) * B, pr = d, e = ef, src = 4 });
        }
        if (ef < B && i > 0 && j > 0 && rnd.NextDouble() < 0.07 * woodsK)
        {
            var o = new Vector2(gEff[k - 1] - gEff[k + 1], gEff[k - gnx] - gEff[k + gnx]); // down the depth: out of the wood
            if (o.sqrMagnitude > 1e-4f)
            {
                o.Normalize(); float off = 5f + 8f * (float)rnd.NextDouble();
                cand.Add(new TCand { x = x + o.x * off, z = z + o.y * off, pr = d, e = -off, src = 5 });
            }
        }
    }

    static void Trees()
    {
        crowns.Clear(); System.Array.Clear(bankStat, 0, bankStat.Length);
        WoodGaps = WoodYoung = WoodFront = 0; woodFarD = 0f;
        thr2 = env.tree2 != TreeKind.None && env.tree2Share > 0f ? NoiseQ(env.tree2Share) : -1f;
        gPlant = new float[gnx * gnz];
        if (!HasVegetation) return; // (no vegetation in the data: Environment.Trees planted the usual ones)
        // (Style.treeShare / woodsTrees; shot-only tuning: atree= / awt= on the WebGL page, no query on the phone)
        var tq = DebugShots.Query(); woodsK = DebugShots.GetF(tq, "awt", sty.woodsTrees);
        int wCards = DebugShots.GetInt(tq, "awc", sty.woodsCards); // (shot-only: awc= cards per woods tree)
        deepK = DebugShots.GetF(tq, "awd", sty.woodsDeep); // (shot-only: awd= the rows behind the first 12 m)
        int budget = (int)(TreeBudget * DebugShots.GetF(tq, "atree", sty.treeShare)); float reach = TreeReach, near = wallLat + (street ? 1.5f : 3f);
        var cand = new List<TCand>();
        for (int i = 0; i < D.tN; i++)
        {
            float x = D.tX[i], z = D.tZ[i]; if (x < rx0 || x > rx1 || z < rz0 || z > rz1) continue;
            float d = Dist(x, z); if (d > reach) continue;
            cand.Add(new TCand { x = x, z = z, h = D.tH[i], pr = d - 150f, src = 0 });
        }
        var rnd = new System.Random(11);
        copseT = sty.copses > 0f && cLawn != null ? new List<CopseT>() : null; copseStamps = null;
        int unxT = 0, unzT = 0; float[] urbT = sty.urban ? UrbanMap(out unxT, out unzT) : null;
        for (int j = 0; j < gnz - 1; j++)
            for (int i = 0; i < gnx - 1; i++)
            {
                int cc = Mathf.Min(cnz - 1, j / CH) * cnx + Mathf.Min(cnx - 1, i / CH);
                if (cDist[cc] > reach) { i = (i / CH + 1) * CH - 1; continue; } // a whole chunk out of reach
                float x = rx0 + (i + 0.5f) * B, z = rz0 + (j + 0.5f) * B;
                float d = Dist(x, z); if (d > reach || d < near * 0.5f) continue;
                int kind = KindAt(x, z, out int id); if (kind < 0) continue;
                float p; byte src = 2;
                int k = j * gnx + i;
                switch (kind)
                {
                    case 1:
                    {
                        // rows of trees from the wood's edge to just past the first band (BandAt), thinning inwards
                        float ef = gEff[k]; src = 1;
                        p = ef > BandAt + 6f ? 0f : (ef < 12f ? 1.3f : (ef < 24f ? 0.8f : 0.45f) * deepK) * (d < 150f ? Mathf.Max(1f, env.treeMul) : 1f) * (d < 200f ? 1f : 0.7f) * woodsK;
                        if (!OldForest) { if (d > FarFrom + 40f) p = 0f; else if (p > 0f) Woods(i, j, k, x, z, d, ef, ref p, cand, rnd); } // (past FarFrom: the far tree lines)
                        break;
                    }
                    case 8: p = 0.45f; break;
                    case 3: p = sty.resTrees > 0f && d < 400f ? sty.resTrees : 0.16f; break;
                    case 0: p = d < 300f ? 0.05f : 0.05f * sty.openTrees; break; // (Style.openTrees: past 300 m; the lap and the drone shots keep theirs)
                    case 10: p = 0.08f; break;
                    case 2: p = 0.012f; break;
                    case 4: p = 0.03f; break;
                    case 6: p = env.tree == TreeKind.Scrub || env.tree2 == TreeKind.Scrub ? 0.12f : 0.02f; break;
                    default: p = 0f; break;
                }
                // a dense city (Marina): its unbuilt, unpaved lots are gardens and pine groves (Adi: more trees; the
                // photos: green between all the blocks), out to 350 m
                if (urbT != null && p < 0.35f && d < 400f && (kind == 0 || kind == 2 || kind == 3 || kind == 6) && !Flagged(x, z)
                    && UrbanAt(urbT, unxT, unzT, x, z) < 0.3f) { p = d < 150f ? 0.6f : 0.4f; src = 2; }
                // gardens: trees round the buildings near the circuit (a house alone in a bare field looks dropped there)
                if (p < 0.3f && d < 380f && !Flagged(x, z) && (Built(x + 9f, z) || Built(x - 9f, z) || Built(x, z + 9f) || Built(x, z - 9f))) { p = 0.4f; src = 2; }
                // street circuits: the steep banks next to the track (terraces under the roads above, e.g. Marina's the harbour left) are
                // planted hillside gardens, not bare earth: dense scrub with pines / palms (same tree budget, nearer first)
                if (street && p < 0.6f && d < 170f && kind != 1 && !Flagged(x, z))
                {
                    float gx = Ground(x + 3f, z) - Ground(x - 3f, z), gz = Ground(x, z + 3f) - Ground(x, z - 3f);
                    if (gx * gx + gz * gz > 9f && !Built(x, z)) { p = d < 90f ? 1.5f : 0.8f; src = 3; bankStat[0]++; } // slope > 0.5 (27 deg)
                }
                if (p <= 0f) continue;
                if (d > 300f) p *= 0.6f;
                int cnt = (int)p + (rnd.NextDouble() < p - (int)p ? 1 : 0);
                for (int q = 0; q < cnt; q++)
                    cand.Add(new TCand { x = x + ((float)rnd.NextDouble() - 0.5f) * B, z = z + ((float)rnd.NextDouble() - 0.5f) * B, h = 0f, pr = d + (src == 1 ? 0f : 60f), e = kind == 1 ? gEff[k] : -1f, src = src });
            }
        HillTreeCands(cand); // (RealWorldHills: a clump on each dressed bank's top)
        cand.Sort((a, c) => a.pr.CompareTo(c.pr));
        bool low = gfx <= 1; int cards = low ? 2 : 3; float ch = CanopyHeight();
        // real tree models near the track (ModelLib.cs, Medium and High): queued, nearest first; whatever is out of budget stays a card
        // (only the park circuits, Ultra included: elsewhere the park's species read as streaky, wrong trees beside the rendered cards)
        bool mdl = env.realModels && ModelLib.Begin(gfx); var pend = mdl ? new List<MPend>() : null;
        bool med = env.tree == TreeKind.Palm || env.tree == TreeKind.Pine; // Mediterranean towns: palms and pines in the streets too
        foreach (var t in cand)
        {
            if (TreeCount >= budget) break;
            float x = t.x, z = t.z;
            float d = Dist(x, z);
            bool bk = t.src == 3;
            if (d < near + 14f && TrackDist(x, z, near) < near) { if (bk) bankStat[2]++; continue; }
            // (a crown reaches ~7 m: 3 m kept trees through the stands' seats; street circuits keep 3 m, their gaps are narrow)
            if (Trackside.Blocked(x, z, street ? 3f : 7.5f) || PadDist(x, z) < 8f) { if (bk) bankStat[3]++; continue; }
            if (Waterfront.HasWater && Waterfront.InWater(x, z)) continue;
            int kind = KindAt(x, z, out int id); if (kind == 5) { if (bk) bankStat[4]++; continue; }
            if (t.src == 5 && kind != 0 && kind != 1 && kind != 2 && kind != 8) continue; // (out in front: only on open land)
            if (Flagged(x, z) || Flagged(x + 2.5f, z) || Flagged(x - 2.5f, z) || Flagged(x, z + 2.5f) || Flagged(x, z - 2.5f)) { if (bk) bankStat[5]++; continue; }
            if (!Environment.Free(x, z, 3f)) { if (bk) bankStat[6]++; continue; }
            if (bk) bankStat[1]++;
            // (a gap, its young trees and the odd old one: the land keeps its green undergrowth, not leaf litter)
            if (OldForest || !(t.src == 4 || (t.src == 1 && Clump(x, z) < 0.4f))) MarkPlanted(x, z);
            // kind and size
            TreeKind tk;
            float r = (float)rnd.NextDouble();
            bool woods = t.src == 1 || t.src >= 4, mantle = false;
            if (t.src == 1 && OldForest) tk = env.tree2 != TreeKind.None && r < env.tree2Share ? env.tree2 : env.tree;
            else if (woods)
            {
                // the second species in its own patches (a gap is replanted with the first); the first rows of a conifer
                // wood partly broad-leaf (the mantle)
                tk = env.tree2 != TreeKind.None && t.src != 4 && r < Second(x, z) ? env.tree2 : env.tree;
                mantle = t.src == 1 && t.e < 8f && rnd.NextDouble() < 0.3;
                if (mantle && (env.tree == TreeKind.Spruce || env.tree == TreeKind.Pine) && env.tree2 == TreeKind.Broadleaf && rnd.NextDouble() < 0.5) tk = TreeKind.Broadleaf;
            }
            else if (t.src == 3) tk = r < 0.55f ? TreeKind.Scrub : env.tree2 != TreeKind.None && r < 0.55f + 0.45f * env.tree2Share ? env.tree2 : env.tree;
            else if (med) tk = env.tree2 != TreeKind.None && r < env.tree2Share ? env.tree2 : env.tree;
            else tk = env.tree == TreeKind.Scrub && r < 0.5f ? TreeKind.Scrub : TreeKind.Broadleaf;
            if (tk == TreeKind.None) tk = TreeKind.Broadleaf;
            float bh = BaseH(tk), sz;
            if (t.h > 0f)
            {
                sz = t.h / bh;
                // the data's default height (no tag: 10 m, Marina 8 m): as big as the circuit's trees are (Parkside: 20-30 m park trees)
                if (Mathf.Abs(t.h - 10f) < 0.05f || Mathf.Abs(t.h - 8f) < 0.05f) sz = Mathf.Max(sz, (0.75f + 0.5f * (float)rnd.NextDouble()) * env.treeSize);
            }
            else if (t.src == 1 && OldForest && tk != TreeKind.Scrub) sz = ch / bh * (0.9f + 0.35f * (float)rnd.NextDouble());
            else if (woods && tk != TreeKind.Scrub)
            {
                // the stand's age, then each tree; young trees in a gap 0.3-0.55 of the canopy, the mantle 0.55-0.85
                sz = ch / bh * (t.src == 4 ? 0.3f + 0.25f * (float)rnd.NextDouble() : StandH(x, z) * (0.85f + 0.3f * (float)rnd.NextDouble()));
                if (mantle) sz *= 0.55f + 0.3f * (float)rnd.NextDouble();
            }
            else sz = (0.7f + 0.8f * (float)rnd.NextDouble()) * env.treeSize;
            sz = Mathf.Clamp(sz, 0.4f, 2.6f);
            if (tk != TreeKind.Scrub && d < near + 14f) sz = Mathf.Min(sz, 1.25f * Mathf.Max(1f, env.treeSize * 0.95f)); // no giant right at the fence
            float y = Mathf.Min(Ground(x, z), MeshY(x, z)) - 0.35f;
            Color lc;
            if (!woods || OldForest) lc = (t.src == 1 && rnd.NextDouble() < env.tree2Share ? env.leaf2 : env.leaf).linear;
            else
            {
                // each species its own leaf colour (one species twice, Parkside: the patches), every stand a little lighter or darker
                bool two = env.tree2 == env.tree ? rnd.NextDouble() < Second(x, z) : tk == env.tree2 && env.tree2 != TreeKind.None;
                lc = (two ? env.leaf2 : env.leaf).linear * StandShade(x, z); lc.a = 1f;
                if (t.src == 4) WoodYoung++; else if (t.src == 5) WoodFront++;
                woodFarD = Mathf.Max(woodFarD, d);
            }
            int nc = d > TwoCardsFrom ? 2 : cards; // far trees: two cards (LOD by distance)
            if (woods && wCards > 0 && nc > wCards) nc = wCards; // (Style.woodsCards: rows of crowns overlap, a third card adds overdraw, not looks)
            int crownAt = -1, tvAt = -1;
            // (Dec 24) a tree standing where a trackside pick stands (Trackside.PickHides) is worked out as before, so the
            // random stream and the tree budget stay as on main, and then left out: the other trees stay where they were
            bool hid = Trackside.PickHides(x, z, street ? 3f : 7.5f);
            if (!hid && d < 260f) { crownAt = crowns.Count; crowns.Add(new Vector3(x, z, Mathf.Clamp(3.6f * sz, 2.5f, 7f))); } // (the forest floor under it: FloorMask)
            if (mdl && tk == TreeKind.Broadleaf && t.src != 4 && !mantle) // (a model is full grown: young and mantle trees stay cards)
            {
                float edge = TrackDist(x, z, ModelLib.Reach + wallLat + 1f) - wallLat;
                if (edge < ModelLib.Reach) { if (!hid) pend.Add(new MPend { x = x, y = y, z = z, edge = edge, sz = sz, lc = lc, nc = nc }); TreeCount++; continue; }
            }
            // (map mode: the tree is painted, not built: its 3D cards are hidden there anyway, and Verdano's 40,000 ran
            // the WebGL heap out)
            if (bake) { if (!hid) BakeCrown(null, new Vector3(x, y, z), tk, sz, lc); TreeCount++; continue; }
            if (hid) { Environment.EmitTree(hidV, hidN, hidUv, hidUv2, hidCol, hidTri, new Vector3(x, y, z), tk, sz, lc, rnd, nc); hidV.Clear(); hidN.Clear(); hidUv.Clear(); hidUv2.Clear(); hidCol.Clear(); hidTri.Clear(); TreeCount++; continue; }
            var mb = Buf(STree, Block(x, z), 3 * Environment.CardVerts); int v0 = mb.v.Count;
            Environment.EmitTree(mb.v, mb.n, mb.uv, mb.uv2, mb.col, mb.tri, new Vector3(x, y, z), tk, sz, lc, rnd, nc);
            if (d < 150f && tk != TreeKind.Scrub) { tvAt = CardCrowns.Count; TvCrown(x, y, z, bh * sz, HalfW(tk, sz)); }
            // (Style.copses, RealWorldAerial.cs: the trees planted on open land are noted here and gathered into copses below)
            if (copseT != null && t.src == 2 && t.h <= 0f) copseT.Add(new CopseT { mb = mb, v0 = v0, v1 = mb.v.Count, x = x, y = y, z = z, d = d, crown = crownAt, tv = tvAt });
            TreeCount++;
        }
        if (copseT != null) Copses(wallLat + 3f);
        if (mdl)
        {
            pend.Sort((ma, mc) => ma.edge.CompareTo(mc.edge));
            foreach (var mp in pend)
                if (!ModelLib.TryTree(new Vector3(mp.x, mp.y, mp.z), mp.edge, mp.lc, rnd))
                {
                    var mb = Buf(STree, Block(mp.x, mp.z), 3 * Environment.CardVerts);
                    Environment.EmitTree(mb.v, mb.n, mb.uv, mb.uv2, mb.col, mb.tri, new Vector3(mp.x, mp.y, mp.z), TreeKind.Broadleaf, mp.sz, mp.lc, rnd, mp.nc);
                    if (bake) BakeCrown(mb, new Vector3(mp.x, mp.y, mp.z), TreeKind.Broadleaf, mp.sz, mp.lc);
                    if (mp.edge < 150f) TvCrown(mp.x, mp.y, mp.z, BaseH(TreeKind.Broadleaf) * mp.sz, HalfW(TreeKind.Broadleaf, mp.sz));
                }
            ModelLib.PlaceProps(trk);
            ParkFurniture();
        }
        if (!bake) Bands(rnd); // (map mode: the woods' edge bands are hidden from above)
        FloorMask();
        if (mdl && !bake) Undergrowth();
    }
    struct BandC { public float x, z, d, ox, oz; public int row; }
    static void Bands(System.Random rnd)
    {
        float reach = TreeReach * 1.1f, ch = CanopyHeight(); int count = 0, cap = (int)((bake ? 12000 : gfx <= 1 ? 2000 : 4000) * sty.bandShare);
        float[] at = { BandAt, BandAt + 18f };
        bool all = !OldForest;
        var bc = all ? new List<BandC>() : null;
        for (int j = 1; j < gnz - 1 && count < cap; j++)
            for (int i = 1; i < gnx - 1 && count < cap; i++)
            {
                int cc = Mathf.Min(cnz - 1, j / CH) * cnx + Mathf.Min(cnx - 1, i / CH);
                if (cDist[cc] > reach) { i = (i / CH + 1) * CH - 1; continue; }
                int k = j * gnx + i; float e = gEff[k];
                for (int row = 0; row < 2; row++)
                {
                    float L = at[row];
                    // the contour: this point at or beyond L, a neighbour short of it
                    if (e < L || (gEff[k - 1] >= L && gEff[k + 1] >= L && gEff[k - gnx] >= L && gEff[k + gnx] >= L)) continue;
                    float x = rx0 + i * B + ((float)rnd.NextDouble() - 0.5f) * B * 0.4f, z = rz0 + j * B + ((float)rnd.NextDouble() - 0.5f) * B * 0.4f;
                    float d = Dist(x, z); if (d > reach || (row == 1 && (d > 300f || gfx <= 1))) continue;
                    var outward = new Vector3(gEff[k - 1] - gEff[k + 1], 0f, gEff[k - gnx] - gEff[k + gnx]); // down the depth: out of the wood
                    if (outward.sqrMagnitude < 1e-4f) continue;
                    outward.Normalize(); var along = new Vector3(-outward.z, 0f, outward.x);
                    if (Trackside.Blocked(x, z, 6f) || PadDist(x, z) < 30f || (Waterfront.HasWater && Waterfront.InWater(x, z)) || !Environment.Free(x, z, 6f)) continue;
                    if (all) { bc.Add(new BandC { x = x, z = z, d = d, ox = outward.x, oz = outward.z, row = row }); continue; }
                    Band(x, z, along, outward, row, ch, rnd);
                    count++;
                }
            }
        BandFarD = 0f;
        if (all)
        {
            // over the cap: every band within 250 m, the farther ones thinned evenly (q of them) out to the full reach
            bc.Sort((a, c) => a.d.CompareTo(c.d));
            int nNear = 0; while (nNear < bc.Count && bc[nNear].d < 250f) nNear++;
            float q = bc.Count <= cap ? 1f : Mathf.Max(0f, (cap - nNear) / (float)Mathf.Max(1, bc.Count - nNear)), acc = 0f;
            for (int b = 0; b < bc.Count && count < cap; b++)
            {
                var c = bc[b];
                if (b >= nNear && q < 1f) { acc += q; if (acc < 1f) continue; acc -= 1f; }
                var outward = new Vector3(c.ox, 0f, c.oz);
                Band(c.x, c.z, new Vector3(-outward.z, 0f, outward.x), outward, c.row, ch, rnd);
                count++; BandFarD = c.d;
            }
        }
        BandCount = count;
    }
    static void Band(float x, float z, Vector3 along, Vector3 outward, int row, float ch, System.Random rnd)
    {
        float y = Mathf.Min(Ground(x, z), MeshY(x, z)) - 0.5f;
        float h = ch * (0.95f + 0.3f * (float)rnd.NextDouble()) * (row == 0 ? 1f : 1.15f), w = B * 2.4f * (0.9f + 0.25f * (float)rnd.NextDouble());
        Color lc;
        if (OldForest) lc = Color.Lerp(env.leaf, env.leaf2, env.tree2Share * Noise(x / 60f, z / 60f, 95)).linear;
        else
        {
            h *= StandH(x, z);
            lc = Color.Lerp(env.leaf, env.leaf2, Mathf.Max(Second(x, z), env.tree2Share * Noise(x / 60f, z / 60f, 95))).linear * StandShade(x, z); lc.a = 1f;
        }
        var mb = Buf(STree, Block(x, z), Environment.CardVerts);
        Environment.EmitBand(mb.v, mb.n, mb.uv, mb.uv2, mb.col, mb.tri, new Vector3(x, y, z), along, outward, w, h, lc, rnd);
        // near the road, the band is a wall for the TV cameras too (GameManager.BuildTvCams reads CardCrowns as crowns of
        // radius 0.3 h from 0.3 h up): three crowns across it, lowered so they cover its dense lower part, so no camera
        // stands in it or films through it
        if (!OldForest && Dist(x, z) < 150f)
            for (int s = -1; s <= 1; s++) { var p = new Vector3(x, y, z) + along * (s * w / 3f); CardCrowns.Add(new Vector4(p.x, y - 0.3f * h, p.z, h)); }
    }

    static void FloorMask()
    {
        int n = gnx * gnz; gFloor = new float[n];
        if (gFd != null) for (int k = 0; k < n; k++) gFloor[k] = gFd[k] > 0f ? 0.9f * Smooth((gFd[k] - B * 0.4f) / 12f) : 0f;
        var acc = new float[n];
        foreach (var c in crowns)
        {
            float r = c.z * 1.3f;
            int i0 = Mathf.Max(0, Mathf.FloorToInt((c.x - r - rx0) / B)), i1 = Mathf.Min(gnx - 1, Mathf.CeilToInt((c.x + r - rx0) / B));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((c.y - r - rz0) / B)), j1 = Mathf.Min(gnz - 1, Mathf.CeilToInt((c.y + r - rz0) / B));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    float dx = rx0 + i * B - c.x, dz = rz0 + j * B - c.y, d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d < r) acc[j * gnx + i] += 0.5f * (1f - d / r);
                }
        }
        for (int k = 0; k < n; k++) gFloor[k] = Mathf.Max(gFloor[k], 0.95f * Smooth(acc[k]));
    }

    // the verge (WorldBuilder.BuildVerge, Ground.shader) gets the mask in uv3.y: none on the track side of the barrier,
    // ramping in behind it (its outer rows reach ~16 m past the barrier, where the land texture takes over)
    static void VergeFloor(Transform root)
    {
        if (gFloor == null || root == null) return;
        var vt = root.Find("Verge"); if (vt == null) return;
        var mf = vt.GetComponent<MeshFilter>(); if (mf == null) return;
        var mesh = mf.sharedMesh; if (mesh == null || !mesh.isReadable) return;
        var v = mesh.vertices; var u2 = new List<Vector2>(); mesh.GetUVs(2, u2);
        if (u2.Count != v.Length) return;
        var u3 = new Vector2[v.Length]; bool any = false;
        for (int i = 0; i < v.Length; i++)
        {
            float lat = u2[i].x, m = Bilinear(gFloor, v[i].x, v[i].z) * Smooth((lat - wallLat - 0.2f) / 5f);
            u3[i] = new Vector2(0f, m); any |= m > 0.01f;
        }
        if (!any) return;
        mesh.uv4 = u3; // (uv4 = TEXCOORD3 = Ground.cginc's uv3)
        // Ground.cginc reads the mask only where _Forest = 1. The verge shares its grass material with other Ground
        // meshes that have no uv3, so it gets its own copy (all the grass settings carried over) with the flag on.
        var mr = vt.GetComponent<MeshRenderer>();
        if (mr != null && mr.sharedMaterial != null) { var fm = new Material(mr.sharedMaterial) { name = "VergeForest" }; fm.SetFloat("_Forest", 1f); mr.sharedMaterial = fm; }
    }

    // open, unpaved ground for a plant (r: its radius)
    static bool PlantSpot(float x, float z, float r)
    {
        if (x < rx0 + 20f || x > rx1 - 20f || z < rz0 + 20f || z > rz1 - 20f) return false;
        int k = Texel(x, z); if (k < 0 || lflag[k] != 0) return false;
        int kind = lid[k] == 0 ? 0 : D.aKind[lid[k] - 1];
        if (kind == 4 || kind == 5 || kind == 7 || kind == 11) return false; // paved, water, rail / parking
        return !Trackside.Blocked(x, z, r) && PadDist(x, z) > r + 6f && !(Waterfront.HasWater && Waterfront.InWater(x, z)) && Environment.Free(x, z, r);
    }

    static void Undergrowth()
    {
        UBush = UBramble = UYoung = UFern = UClump = UBand = 0;
        if (!ModelLib.Active || street || gFloor == null || trk == null || trk.N < 200) return;
        var rnd = new System.Random(23);
        bool hi = gfx >= 3;
        if (!hi) return; // High only, and half the first budgets: the race must not get heavier on mid-range phones
        int maxBush = 75, maxBramble = 60, maxYoung = 32, maxFern = 240, maxClump = 200;
        const float Near = 150f;
        Color leaf = env.leaf.linear, leaf2 = env.leaf2.linear;
        // ---- in the woods and under the trees: candidates, nearest the barrier first (with a jitter)
        var cand = new List<Vector4>(); // x, z, priority, mask
        for (int j = 1; j < gnz - 1; j++)
            for (int i = 1; i < gnx - 1; i++)
            {
                int cc = Mathf.Min(cnz - 1, j / CH) * cnx + Mathf.Min(cnx - 1, i / CH);
                if (cDist[cc] > Near + 20f) { i = (i / CH + 1) * CH - 1; continue; }
                if (gFloor[j * gnx + i] < 0.22f) continue;
                for (int q = 0; q < 2; q++)
                {
                    float x = rx0 + (i + (float)rnd.NextDouble() - 0.5f) * B, z = rz0 + (j + (float)rnd.NextDouble() - 0.5f) * B;
                    float td = TrackDist(x, z, Near + 1f); if (td > Near) continue;
                    float edge = td - wallLat; if (edge < 2.5f) continue;
                    float m = Bilinear(gFloor, x, z); if (m < 0.2f) continue;
                    cand.Add(new Vector4(x, z, edge + 30f * (float)rnd.NextDouble(), m));
                }
            }
        cand.Sort((a, b) => a.z.CompareTo(b.z));
        foreach (var c in cand)
        {
            float x = c.x, z = c.y, m = c.w;
            if (!PlantSpot(x, z, 1.5f) || TrackDist(x, z, wallLat + 3f) < wallLat + 2.5f) continue;
            float fdr = Bilinear(gFd, x, z), y = Mathf.Min(Ground(x, z), MeshY(x, z));
            // the wood's edge (its first ~16 m, or thin cover under park trees) is where light reaches the ground
            bool edgeZone = fdr < 16f || m < 0.7f;
            bool replant = Hash(Mathf.FloorToInt(x / 55f) + 3001, Mathf.FloorToInt(z / 55f) + 7919) < 0.3f;
            float r = (float)rnd.NextDouble();
            var lc = Color.Lerp(leaf, leaf2, (float)rnd.NextDouble() * env.tree2Share);
            var foot = new Vector3(x, y - 0.08f, z);
            if (replant && edgeZone && r < 0.6f)
            {
                if (UYoung < maxYoung && ModelLib.TryYoung(foot, 3f + 3f * (float)rnd.NextDouble(), lc, rnd)) UYoung++;
                continue;
            }
            if (edgeZone && r < 0.4f)
            {
                if (UBush >= maxBush) continue;
                float h = 1.5f + 2.5f * Mathf.Pow((float)rnd.NextDouble(), 1.3f);
                if (ModelLib.TryBush(foot, h, h * (0.42f + 0.25f * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, lc, false, rnd)) UBush++;
            }
            else if (edgeZone && r < 0.68f)
            {
                if (UBramble >= maxBramble) continue;
                float h = 0.5f + 0.5f * (float)rnd.NextDouble();
                if (ModelLib.TryBush(foot, h, 0.8f + 1.0f * (float)rnd.NextDouble(), (float)rnd.NextDouble() * 6.28f, lc, true, rnd)) UBramble++;
            }
            else if (m > 0.45f && UFern < maxFern)
            {
                // ferns in the shade (a few at the edge too), often two or three together
                int nf = 1 + (rnd.NextDouble() < 0.5 ? 1 : 0) + (rnd.NextDouble() < 0.25 ? 1 : 0);
                for (int f = 0; f < nf && UFern < maxFern; f++)
                {
                    float fx = x + ((float)rnd.NextDouble() - 0.5f) * 2.4f, fz = z + ((float)rnd.NextDouble() - 0.5f) * 2.4f;
                    if (Fern(new Vector3(fx, Mathf.Min(Ground(fx, fz), MeshY(fx, fz)) - 0.05f, fz), rnd)) UFern++;
                }
            }
            else if (UClump < maxClump && GrassClump(foot, 0.55f + 0.45f * (float)rnd.NextDouble(), rnd)) UClump++;
        }
        // ---- tufts of long grass (or a fern in the shade) at the feet of the trees near the track: no hard line where a trunk meets the ground
        foreach (var c in crowns)
        {
            if (UClump >= maxClump) break;
            if (rnd.NextDouble() > 0.45) continue;
            float a = (float)rnd.NextDouble() * 6.28f, o = 0.4f + 0.6f * (float)rnd.NextDouble(), x = c.x + Mathf.Cos(a) * o, z = c.y + Mathf.Sin(a) * o;
            float td = TrackDist(x, z, wallLat + 81f); if (td - wallLat > 80f || td < wallLat + 2.5f) continue;
            if (!PlantSpot(x, z, 0.6f)) continue;
            var foot = new Vector3(x, Mathf.Min(Ground(x, z), MeshY(x, z)) - 0.05f, z);
            bool ok = Bilinear(gFloor, x, z) > 0.7f && UFern < maxFern ? Fern(foot, rnd) : GrassClump(foot, 0.5f + 0.4f * (float)rnd.NextDouble(), rnd);
            if (ok) UClump++;
        }
        // ---- along the service roads (the side away from the track): a bush or a bramble patch every ~40-70 m
        foreach (var sr in svcRuns)
        {
            int n = sr.Length / 2; float acc = 0f, next = 20f + 30f * Hash(n, 91);
            for (int k = 1; k < n && UBush < maxBush; k++)
            {
                float x0 = sr[k * 2 - 2], z0 = sr[k * 2 - 1], dx = sr[k * 2] - x0, dz = sr[k * 2 + 1] - z0, len = Mathf.Sqrt(dx * dx + dz * dz);
                if (len < 0.01f) continue;
                dx /= len; dz /= len; float a0 = acc; acc += len;
                while (next <= acc)
                {
                    float cx = x0 + dx * (next - a0), cz = z0 + dz * (next - a0), ox = dz, oz = -dx;
                    if (TrackDist(cx + ox * 4f, cz + oz * 4f, 80f) < TrackDist(cx - ox * 4f, cz - oz * 4f, 80f)) { ox = -ox; oz = -oz; }
                    float lat = SvcHalf + 3.4f + 1.5f * (float)rnd.NextDouble(), x = cx + ox * lat, z = cz + oz * lat;
                    next += 40f + 30f * (float)rnd.NextDouble();
                    if (TrackDist(x, z, Near + 1f) > Near || !PlantSpot(x, z, 1.5f)) continue;
                    var foot = new Vector3(x, Mathf.Min(Ground(x, z), MeshY(x, z)) - 0.08f, z);
                    var lc = Color.Lerp(leaf, leaf2, (float)rnd.NextDouble() * env.tree2Share);
                    if (rnd.NextDouble() < 0.6) { float h = 1.4f + 1.6f * (float)rnd.NextDouble(); if (ModelLib.TryBush(foot, h, h * 0.5f, (float)rnd.NextDouble() * 6.28f, lc, false, rnd)) UBush++; }
                    else if (UBramble < maxBramble && ModelLib.TryBush(foot, 0.6f + 0.4f * (float)rnd.NextDouble(), 1.0f + 0.8f * (float)rnd.NextDouble(), (float)rnd.NextDouble() * 6.28f, lc, true, rnd)) UBramble++;
                }
            }
        }
        FenceBand(rnd, hi);
    }

    // a fern: two crossed cards of the fern tile, dark green, a little sway
    static bool Fern(Vector3 foot, System.Random rnd)
    {
        float w = 1.0f + 0.7f * (float)rnd.NextDouble(), h = 0.55f + 0.45f * (float)rnd.NextDouble(), a = (float)rnd.NextDouble() * 3.1416f, ph = (float)rnd.NextDouble() * 6.28f;
        float sh = 0.8f + 0.35f * (float)rnd.NextDouble();
        Color f0 = new Color(0.55f * sh, 0.6f * sh, 0.55f * sh, 1f), f1 = new Color(1.0f * sh, 1.05f * sh, 0.95f * sh, 1f);
        bool ok = false;
        for (int c = 0; c < 2; c++)
        {
            float ang = a + c * 1.5708f; var half = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (w * 0.5f);
            ok |= ModelLib.AddCard(1, foot, half, h, Vector3.zero, f0, f1, 0.25f, ph, rnd.NextDouble() < 0.5);
        }
        return ok;
    }
    // a clump of tall grass: two crossed grass cards, pale tips
    static bool GrassClump(Vector3 foot, float h, System.Random rnd)
    {
        float w = 0.9f + 0.6f * (float)rnd.NextDouble(), a = (float)rnd.NextDouble() * 3.1416f, ph = (float)rnd.NextDouble() * 6.28f;
        Color t = GrassTint(rnd, 0.3f + 0.4f * (float)rnd.NextDouble());
        bool ok = false;
        for (int c = 0; c < 2; c++)
        {
            float ang = a + c * 1.5708f; var half = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (w * 0.5f);
            ok |= ModelLib.AddCard(0, foot, half, h * (c == 0 ? 1f : 0.85f), Vector3.zero, t * 0.62f, t * 1.06f, 0.35f, ph, rnd.NextDouble() < 0.5);
        }
        return ok;
    }
    // the grass cards' tint on the painted tile: straw (dry, paler) by share, a shade
    static Color GrassTint(System.Random rnd, float straw)
    {
        float sh = 0.86f + 0.24f * (float)rnd.NextDouble();
        var c = Color.Lerp(new Color(0.95f, 1.0f, 0.92f), new Color(1.18f, 1.08f, 0.78f), straw) * sh; c.a = 1f;
        return c;
    }

    // the tall-grass band at the barrier / catch-fence feet: a card every ~1.5 m (Medium 2 m) on the park side (0.45-1.1 m tall,
    // gaps and heights from a slow noise along the lap), a second, crossing one on High; on the track side short tufts
    // where the verge is grass (no gravel, run-off or pit lane). Cards in the model trees' merged chunks.
    static void FenceBand(System.Random rnd, bool hi)
    {
        float ds = (float)trk.ds; int step = Mathf.Max(1, Mathf.RoundToInt((hi ? 2.5f : 3f) / ds)); // a card every ~2.5 m (High only)
        var L = Trackside.Lane; double len = trk.N * trk.ds;
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < trk.N; i += step)
            {
                var p = trk.pts[i]; float s = i * ds;
                if (L != null && L.side == side)
                {
                    double a = L.sEntry - 40.0, b = L.sExit + 40.0, u = s;
                    bool inPit = a <= b ? (u >= a && u <= b) : (u >= a || u <= b);
                    if (a < 0 && u >= a + len) inPit = true;
                    if (b > len && u <= b - len) inPit = true;
                    if (inPit) continue;
                }
                float nz = Noise(s / 19f, side * 5.3f + 11f, 61), nh = Noise(s / 7f, side * 3.1f, 63);
                if (nz < 0.3f) continue; // mown / trodden gaps
                var tan = new Vector3((float)p.tx, 0f, (float)p.ty); var nrm = new Vector3((float)p.nx, 0f, (float)p.ny) * side;
                for (int pass = 0; pass < 2; pass++)
                {
                    bool park = pass == 0;
                    if (!park)
                    {
                        if (trk.runL == null || trk.runR == null) continue;
                        var run = side > 0 ? trk.runL[i] : trk.runR[i];
                        if (run != SurfaceType.Grass || !WorldBuilder.GroundShaded || nz < 0.45f) continue;
                    }
                    float lat = park ? wallLat + 0.3f + 0.45f * (float)rnd.NextDouble() : wallLat - 0.22f - 0.25f * (float)rnd.NextDouble();
                    float x = (float)p.x + nrm.x * lat + tan.x * ((float)rnd.NextDouble() - 0.5f), z = (float)p.y + nrm.z * lat + tan.z * ((float)rnd.NextDouble() - 0.5f);
                    if (Trackside.Blocked(x, z, 0.6f) || PadDist(x, z) < 3f || (Waterfront.HasWater && Waterfront.InWater(x, z)) || Waterfront.InTunnel(x, z)) continue;
                    if (RoadOrBuilt(x, z) || TrackDist(x, z, lat + 1f) < lat - 0.6f) continue; // a road crossing / another leg of the lap
                    float h = (park ? 0.45f + 0.65f * nh : 0.22f + 0.3f * nh) * (0.8f + 0.4f * (float)rnd.NextDouble());
                    float ang = ((float)rnd.NextDouble() - 0.5f) * 0.5f, ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                    var along = tan * ca + nrm * sa;
                    float hw = (park ? 0.7f : 0.5f) + 0.35f * (float)rnd.NextDouble();
                    var lean = tan * (((float)rnd.NextDouble() - 0.5f) * 0.3f * h) + nrm * (0.1f * h);
                    var foot = new Vector3(x, Mathf.Min(Ground(x, z), MeshY(x, z)) - 0.04f, z);
                    if (!park) foot.y = Mathf.Max(foot.y, WorldBuilder.H(x, z) - 0.04f);
                    Color t = GrassTint(rnd, 0.25f + 0.55f * Noise(s / 53f, side * 2.7f, 67));
                    float ph = (float)rnd.NextDouble() * 6.28f;
                    if (!ModelLib.AddCard(0, foot, along * hw, h, lean, t * 0.6f, t * 1.08f, 0.35f, ph, rnd.NextDouble() < 0.5)) return;
                    UBand++;
                    if (park && (hi || rnd.NextDouble() < 0.35))
                    {
                        float a2 = ang + (rnd.NextDouble() < 0.5 ? 0.7f : -0.7f);
                        var al2 = tan * Mathf.Cos(a2) + nrm * Mathf.Sin(a2);
                        var f2 = foot + nrm * 0.25f + tan * (((float)rnd.NextDouble() - 0.5f) * 0.6f);
                        if (ModelLib.AddCard(0, f2, al2 * (hw * 0.8f), h * (0.75f + 0.3f * (float)rnd.NextDouble()), lean * 0.6f, t * 0.6f, t * 1.05f, 0.35f, ph + 1.3f, rnd.NextDouble() < 0.5)) UBand++;
                    }
                }
            }
    }
}
