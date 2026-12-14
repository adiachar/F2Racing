// RealWorldAerial.cs — the look of a circuit's surroundings from the air (the pre-race drone shots, Adi's top-down
// videos), another part of RealWorld (partial class). All of it is load time and goes into the land colour map
// (LandTexture): nothing more is drawn, no draw call, triangle or texture is added, nothing runs per frame.
// Each part is switched on per circuit by a Style field (RealWorld.StyleFor), so the other circuits stay as they were:
//  * roofPrints: every building of the map, drawn or not, printed into the colour map as its roof (tiles, flat roofs,
//    metal sheds; one byte per texel into a small palette), with a darker texel round it (the walls and eaves seen
//    from above). The building budget and the buildings' LOD distance end long before the towns do, so from the air
//    Monza's towns read as pale grey land with a few houses. From the car the prints lie behind the drawn buildings
//    and the park's trees; within 120 m of the track every building is drawn anyway, so none is printed there.
//  * gardens: the residential land between the roofs is gardens (lawn), garden trees (dark crowns with the canopy
//    detail) and paved yards and drives (more where the houses stand close: the prints' share round the texel), not
//    one grey-green tone; commercial / industrial land is asphalt yards with grass strips, not pale concrete.
//  * fields: the farmland colours (the default mix has ripe wheat and ploughed soil, read as yellow and khaki: Adi
//    wants the land green), with tramlines along each field's long side.
//  * woods: the deep woods seen from above are a dark, crown-textured canopy, not a bright lawn-green blanket, and
//    the forest floor between the planted edge trees takes floorCrowns of it (0.5: darker moss, not brown litter;
//    1: crowns right up to the edge trees).
// One home: every per-circuit aerial land-colour knob (fields, crowns, roofs, gardens) goes in this file, called from
// Aerial() / Crowns() / Palette, so the circuits share one set (Monza, Silverstone, Spielberg threads, Dec 14).
using UnityEngine;

public static partial class RealWorld
{
    static byte[] prIdx; static Color[] prPal;    // roof prints: palette index per land texel (0: none), linear colours
    static ushort[] prDen; static int pdx, pdz;   // share of roof prints round a texel (half-resolution grid, 0..196)
    static float[] fdCos, fdSin;                  // per land-use polygon: the field's long side (tramlines)

    // before the colour map's texel loop; false when the circuit uses none of it
    static bool AerialBegin()
    {
        if (!sty.roofPrints && !sty.gardens && sty.fields == null && sty.treeDiscs <= 0f) return false; // (woods: in the forest-floor pass)
        if (sty.roofPrints) RoofPrints();
        if (sty.treeDiscs > 0f) TreeDiscs();
        if (sty.fields != null) FieldDirs();
        return true;
    }
    static void AerialEnd() { prIdx = null; prPal = null; prDen = null; fdCos = fdSin = null; tdMap = null; }

    // ---------------------------------------------------------------- roof prints
    static void RoofPrints()
    {
        var tl = sty.tiles; var fl = sty.flats ?? new[] { sty.flat };
        int nt = tl.Length, nf = fl.Length, per = nt + nf + 1;
        prPal = new Color[1 + 3 * per];
        for (int s = 0; s < 3; s++)
        {
            float k = 0.86f + 0.1f * s;
            // (the roof's tint times the atlas cell it is drawn with: coppi 0.62, gravel 0.46, metal sheets 0.66)
            for (int q = 0; q < nt; q++) prPal[1 + s * per + q] = Lin(tl[q] * (0.62f * k));
            for (int q = 0; q < nf; q++) prPal[1 + s * per + nt + q] = Lin(fl[q] * (0.5f * k));
            prPal[1 + s * per + nt + nf] = Lin(C(0.68f, 0.69f, 0.70f) * (0.66f * k));
        }
        prIdx = new byte[lnx * lnz];
        for (int b = 0; b < D.bN; b++)
        {
            int n = D.bCnt[b], o = D.bOff[b]; if (n < 3) continue;
            int kind = D.bKind[b];
            if (kind == 4) continue; // (stands and sports halls: drawn as stands near the track, open underneath)
            float cx = 0f, cz = 0f;
            for (int q = 0; q < n; q++) { cx += D.bX[o + q]; cz += D.bZ[o + q]; }
            cx /= n; cz /= n;
            if (cx < rx0 || cz < rz0 || cx > rx1 || cz > rz1 || Dist(cx, cz) < 120f) continue;
            float area = Mathf.Abs(PolyArea(D.bX, D.bZ, o, n)); if (area < 10f) continue;
            float h1 = Hash(b, 2), h2 = Hash(b, 3), h3 = Hash(b, 4);
            // the roof as Building() picks it (near enough from the air): metal on sheds and big low halls, tiles on
            // the pitched houses, else a flat roof from the circuit's palette
            int roof = D.bRoof[b];
            bool metal = kind == 3 || kind == 7 && area > 90f || kind == 0 && area > 1500f;
            bool tiles = !metal && (roof == 1 || roof == 2 || roof == 4 || roof == 0 && area < 450f && (kind == 1 || kind == 0) && h1 < sty.pitched);
            int q2 = tiles ? (int)(h2 * 7919f) % nt : metal ? nt + nf : nt + (int)(h2 * 7919f) % nf;
            curPrint = (byte)(1 + Mathf.Min(2, (int)(h3 * 3f)) * per + q2);
            WorldGeo.Fill(D.bX, D.bZ, o, n, rx0, rz0, lcx, lcz, lnx, lnz, PrintSpan);
        }
        // the share of prints round each texel, on a half-resolution grid, a 7 x 7 box (~40 m on High)
        pdx = (lnx + 1) / 2; pdz = (lnz + 1) / 2;
        var cnt = new byte[pdx * pdz];
        for (int j = 0; j < lnz; j++) for (int i = 0; i < lnx; i++) if (prIdx[j * lnx + i] != 0) cnt[(j >> 1) * pdx + (i >> 1)]++;
        var row = new ushort[pdx * pdz]; prDen = new ushort[pdx * pdz];
        const int R = 3;
        for (int j = 0; j < pdz; j++)
        {
            int s = 0, w = j * pdx;
            for (int i = -R; i < pdx; i++)
            {
                int add = i + R, sub = i - R - 1;
                if (add < pdx) s += cnt[w + add];
                if (sub >= 0) s -= cnt[w + sub];
                if (i >= 0) row[w + i] = (ushort)s;
            }
        }
        for (int i = 0; i < pdx; i++)
        {
            int s = 0;
            for (int j = -R; j < pdz; j++)
            {
                int add = j + R, sub = j - R - 1;
                if (add < pdz) s += row[add * pdx + i];
                if (sub >= 0) s -= row[sub * pdx + i];
                if (j >= 0) prDen[j * pdx + i] = (ushort)s;
            }
        }
    }
    static byte curPrint;
    static readonly System.Action<int, int, int> PrintSpan = (r, a, e) => { int w = r * lnx; for (int k = a; k <= e; k++) prIdx[w + k] = curPrint; };
    static Color Lin(Color c) { c.a = 1f; return c.linear; }
    static float PrintShare(int i, int j) => prDen == null ? 0f : prDen[Mathf.Min(j >> 1, pdz - 1) * pdx + Mathf.Min(i >> 1, pdx - 1)] * (1f / 196f);

    // ---------------------------------------------------------------- fields: the long side of each farmland polygon
    static void FieldDirs()
    {
        fdCos = new float[D.aN]; fdSin = new float[D.aN];
        for (int p = 0; p < D.aN; p++)
        {
            if (D.aKind[p] != 2) continue;
            int n = D.aCnt[p], o = D.aOff[p]; float best = 0f, bx = 1f, bz = 0f;
            for (int q = 0; q < n; q++)
            {
                int q2 = (q + 1) % n; float dx = D.aX[o + q2] - D.aX[o + q], dz = D.aZ[o + q2] - D.aZ[o + q], l = dx * dx + dz * dz;
                if (l > best) { best = l; bx = dx; bz = dz; }
            }
            float m = Mathf.Sqrt(Mathf.Max(best, 1e-6f));
            fdCos[p] = bz / m; fdSin[p] = -bx / m; // (across the long side: the lines run along it)
        }
    }

    // ---------------------------------------------------------------- the deep woods from above (Style.woods)
    // canopy colour (linear, times Style.woods in the woods): dark crowns, lighter where the sun catches a crown, darker gaps; patches of the second
    // leaf colour (other species) ~30-100 m across
    static Color Crowns(float x, float z)
    {
        float nc = noiseTab[(((int)(z * 0.9f + 7f) & 255) << 8) + ((int)(x * 0.9f + 3f) & 255)];   // crowns, ~9 m
        float nb = noiseTab[(((int)(z * 0.3f + 0.2f * x + 19f) & 255) << 8) + ((int)(x * 0.3f - 0.2f * z + 51f) & 255)];
        Color l = Color.Lerp(env.leaf.linear, env.leaf2.linear, Smooth((nb - 0.4f) / 0.3f));
        return l * (0.5f + 0.75f * Smooth((nc - 0.3f) / 0.4f));
    }

    // ---------------------------------------------------------------- per texel, after the circuit's own passes
    static void Aerial(int k, int i, int j, float x, float z, int kind, int id, float n1, float n2, ref Color c, ref byte a)
    {
        if (kind == 5 || kind == 11) return; // (water, the circuit's own paving)
        bool rim = false;
        if (prIdx != null)
        {
            int r = prIdx[k];
            if (r != 0) { c = prPal[r] * (0.94f + 0.12f * n1); a = 0; return; }
            rim = i > 0 && prIdx[k - 1] != 0 || i < lnx - 1 && prIdx[k + 1] != 0 || j > 0 && prIdx[k - lnx] != 0 || j < lnz - 1 && prIdx[k + lnx] != 0;
        }
        if (sty.gardens && (lflag[k] & 3) == 0)
        {
            if (kind == 3)
            {
                // gardens: lawn, garden trees and paved yards (u: the roofs' share round here, 0 .. ~0.6 in the old town)
                float u = PrintShare(i, j);
                float nf = noiseTab[(((int)(z * 1.3f + 11f) & 255) << 8) + ((int)(x * 1.3f + 37f) & 255)];          // ~6 m
                float nt = noiseTab[(((int)(z * 0.55f + 0.3f * x + 3f) & 255) << 8) + ((int)(x * 0.55f - 0.3f * z + 77f) & 255)]; // ~15 m
                Color lawn = aerGrass * (0.8f + 0.2f * n2);
                float pave = Smooth((u - 0.1f) / 0.3f) * Smooth((nf - 0.32f) / 0.3f);
                float tree = Smooth((nt - 0.5f) / 0.1f) * (1f - 0.55f * Smooth((u - 0.2f) / 0.3f));
                c = lawn; a = 85;
                if (pave > 0f) { c = Color.Lerp(c, Lin(C(0.50f, 0.49f, 0.47f)) * (0.8f + 0.3f * nf), pave); if (pave > 0.5f) a = 0; }
                if (tree > 0f) { c = Color.Lerp(c, Crowns(x, z) * 0.75f, tree); if (tree > 0.5f) a = 255; }
            }
            else if (kind == 4)
            {
                // commercial / industrial yards: asphalt and concrete, a few grass strips and trees
                float nf = noiseTab[(((int)(z * 1.1f + 5f) & 255) << 8) + ((int)(x * 1.1f + 91f) & 255)];
                c = Color.Lerp(Lin(C(0.36f, 0.36f, 0.37f)), Lin(C(0.50f, 0.49f, 0.47f)), Smooth((n2 - 0.4f) / 0.3f)) * (0.88f + 0.2f * nf);
                a = 0;
                float g = Smooth((nf - 0.7f) / 0.08f);
                if (g > 0f) { c = Color.Lerp(c, aerGrass * 0.85f, g); if (g > 0.5f) a = 85; }
            }
        }
        if (sty.fields != null && kind == 2 && id > 0 && fdCos != null)
        {
            // tramlines every ~16 m along the field
            float t = (x * fdCos[id - 1] + z * fdSin[id - 1]) * (1f / 16f);
            c *= 0.95f + 0.05f * Mathf.Cos(t * 6.2832f);
        }
        if (tdMap != null) TreeDisc(k, x, z, ref c, ref a);
        if (rim) c *= 0.8f;
    }

    // ---------------------------------------------------------------- natural land green (Style.natLand)
    // The verges are drawn in the lawn's natural colour (EnvTex.Lawn: red ~0.65 and blue ~0.4 of the green, Adi Dec 10),
    // but the colour map took the raw palette green, which the grade deepens to neon from the air (Spielberg's meadows
    // 51, 134, 8 on the screen beside ~100, 120, 50 verges). With natLand the land's grass and dry patches take the
    // verges' colour, so the land past the verge is the same lawn. aerGrass: the gardens' lawn (the palette green without).
    static Color aerGrass;
    static void AerialGrass(ref Color grass, ref Color dry)
    {
        ShotTune();
        if (sty.natLand) { grass = EnvTex.GroundMean(grass); dry = EnvTex.GroundMean(dry); }
        aerGrass = sty.natLand ? grass : Lin(env.grass);
    }

    // ---------------------------------------------------------------- meadow parcels (Style.parcels)
    // From the air a valley of meadows is a patchwork: every parcel mown on its own day. Each grass / wetland polygon of
    // the map gets one of four greens: hay just cut (lighter, yellower), long grass (deeper, bluer), grazed pasture
    // (a little darker), fresh regrowth (brighter green). Per polygon, before the texel loop (pc: Palette's colours).
    static void AerialParcels(Color[] pc)
    {
        if (sty.parcels <= 0f) return;
        float t = sty.parcels;
        for (int p = 0; p < D.aN; p++)
        {
            int kd = D.aKind[p]; if (kd != 0 && kd != 10) continue;
            float h = Hash(p, 509);
            float mr = h < 0.25f ? 1.20f : h < 0.5f ? 0.80f : h < 0.75f ? 0.90f : 0.94f;
            float mg = h < 0.25f ? 1.12f : h < 0.5f ? 0.86f : h < 0.75f ? 0.93f : 1.06f;
            float mb = h < 0.25f ? 0.80f : h < 0.5f ? 0.96f : h < 0.75f ? 0.90f : 0.84f;
            var c = pc[p + 1];
            pc[p + 1] = new Color(c.r * Mathf.Lerp(1f, mr, t), c.g * Mathf.Lerp(1f, mg, t), c.b * Mathf.Lerp(1f, mb, t), c.a);
        }
    }

    // ---------------------------------------------------------------- treetops from above (Style.treeDiscs)
    // Card trees are upright crossed cards: from the air they are thin X lines over the ground, so the meadows read as
    // bare and the planted forest edge as a brown strip. Every tree planted near the track (crowns: x, z, crown radius)
    // gets its crown printed into the colour map (a soft disc, ~0.85 of its card's half width: a spruce is narrower at
    // the top), and the hedges / copses / bushes of the open land (lflag bit 4) their crowns too, in the woods' crown
    // colour with the canopy detail (alpha 255). From the car the disc is the shade under the tree.
    static byte[] tdMap;
    static void TreeDiscs()
    {
        tdMap = new byte[lnx * lnz];
        float px = Mathf.Max(lcx, lcz);
        foreach (var t in crowns)
        {
            float r = t.z * 0.85f, rr = r + px;
            int i0 = Mathf.Max(0, (int)((t.x - rr - rx0) / lcx)), i1 = Mathf.Min(lnx - 1, (int)((t.x + rr - rx0) / lcx));
            int j0 = Mathf.Max(0, (int)((t.y - rr - rz0) / lcz)), j1 = Mathf.Min(lnz - 1, (int)((t.y + rr - rz0) / lcz));
            for (int j = j0; j <= j1; j++)
            {
                float dz = rz0 + (j + 0.5f) * lcz - t.y;
                for (int i = i0; i <= i1; i++)
                {
                    float dx = rx0 + (i + 0.5f) * lcx - t.x, d = Mathf.Sqrt(dx * dx + dz * dz);
                    float cov = Mathf.Clamp01((r - d) / px + 0.5f); // (one texel of soft edge)
                    if (cov <= 0f) continue;
                    int k = j * lnx + i; byte v = (byte)(cov * 255f);
                    if (v > tdMap[k]) tdMap[k] = v;
                }
            }
        }
        for (int k = 0; k < tdMap.Length; k++) if ((lflag[k] & 4) != 0 && tdMap[k] < 200) tdMap[k] = 200; // (hedges, copses, bushes: Outfield's stamps)
    }
    static void TreeDisc(int k, float x, float z, ref Color c, ref byte a)
    {
        int v = tdMap[k]; if (v == 0 || (lflag[k] & 3) != 0) return; // (not on roads or under buildings)
        float cov = v * (1f / 255f) * sty.treeDiscs;
        c = Color.Lerp(c, Crowns(x, z) * 0.85f, cov);
        if (cov > 0.45f) a = 255;
    }

    // ---------------------------------------------------------------- shot builds: try the aerial knobs without a rebuild
    // (WebGL page URL only; DebugShots.Query is null everywhere else). anat=0|1, apar=, adisc=, awoods=, afc=,
    // agard=0|1, aroof=0|1, afields=0 (the default farmland mix). The colours: Environment.ShotTune (eg=, ed=, el= ...).
    static void ShotTune()
    {
        var q = DebugShots.Query(); if (q == null) return;
        if (q.ContainsKey("anat")) sty.natLand = DebugShots.GetInt(q, "anat", 0) != 0;
        Environment.TuneF(q, "apar", ref sty.parcels); Environment.TuneF(q, "adisc", ref sty.treeDiscs);
        Environment.TuneF(q, "awoods", ref sty.woods); Environment.TuneF(q, "afc", ref sty.floorCrowns);
        if (q.ContainsKey("agard")) sty.gardens = DebugShots.GetInt(q, "agard", 0) != 0;
        if (q.ContainsKey("aroof")) sty.roofPrints = DebugShots.GetInt(q, "aroof", 0) != 0;
        if (q.ContainsKey("afields") && DebugShots.GetInt(q, "afields", 1) == 0) sty.fields = null;
    }
}
