// RealWorldAerial.cs — the look of a circuit's surroundings from the air (the pre-race drone shots, Adi's top-down
// videos), another part of RealWorld (partial class). All of it is load time and goes into the land colour map
// (LandTexture): nothing more is drawn, no draw call, triangle or texture is added, nothing runs per frame.
// Each part is switched on per circuit by a Style field (RealWorld.StyleFor), so the other circuits stay as they were:
//  * roofPrints: every building of the map, drawn or not, printed into the colour map as its roof (tiles, flat roofs,
//    metal sheds; one byte per texel into a small palette), with its sun shadow from LandShadowPrint like the drawn
//    houses' (PrintShadows; without that print, e.g. at night: a darker texel round it, the walls and eaves). The building budget and the buildings' LOD distance end long before the towns do, so from the air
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
//  * crownSun: those painted crowns (woods, garden trees, scrub) lit on the sun's side and dark on the far side, from
//    the load's sun (RenderSettings.sun), so the woods take the same light as the houses' and the trees' shadows.
// One home: every per-circuit aerial land-colour knob (fields, crowns, roofs, gardens) goes in this file, called from
// Aerial() / Crowns() / Palette, so the circuits share one set (Monza, Silverstone, Spielberg threads, Dec 14).
using System.Collections.Generic;
using UnityEngine;

public static partial class RealWorld
{
    static byte[] prIdx; static Color[] prPal;    // roof prints: palette index per land texel (0: none), linear colours
    static byte[] prDen; static int pdx, pdz;     // share of roof prints round a texel (half-resolution grid, 0..196)
    static float[] fdCos, fdSin;                  // per land-use polygon: the field's long side (tramlines)
    static Color aLeaf, aLeaf2, aPave, aAsph;      // linear colours (AerialBegin)
    static Color aTrack, aYard0, aYard1; static Color[] aFields; // (Suzuka's paddies, yards)

    // before the colour map's texel loop; false when the circuit uses none of it
    static bool AerialBegin()
    {
        // (linear colours once, not per texel: Color.linear is three pow calls)
        aLeaf = env.leaf.linear; aLeaf2 = env.leaf2.linear; aPave = Lin(C(0.50f, 0.49f, 0.47f)); aAsph = Lin(C(0.36f, 0.36f, 0.37f));
        aTrack = Lin(C(0.47f, 0.47f, 0.44f)); aYard0 = Lin(C(0.40f, 0.40f, 0.41f)); aYard1 = Lin(C(0.56f, 0.55f, 0.53f));
        aFields = null;
        if (sty.fields != null) { aFields = new Color[sty.fields.Length]; for (int q = 0; q < aFields.Length; q++) aFields[q] = Lin(sty.fields[q]); }
        CrownSun(); // (the woods' crowns: the forest-floor pass uses them even when nothing below is on)
        cOn = false;
        if (copseStamps != null) { foreach (var st in copseStamps) Stamp(st.x, st.y, st.z); copseStamps = null; } // (Style.copses: rough grass under the moved trees)
        if (!sty.roofPrints && !sty.gardens && sty.fields == null && !sty.paddies && !sty.scrub && !CountryOn && sty.treeDiscs <= 0f) return false; // (woods: in the forest-floor pass)
        LandLap("pal");
        if (sty.roofPrints) RoofPrints();
        // (LandShadowPrint will print the far roofs' sun shadows: its Begin's test, on a fine enough map: PrintShadows)
        lspOn = LandShadowPrint.On && WorldBuilder.BakeReady && !LightBake.Night && Mathf.Max(lcx, lcz) <= 3.5f;
        if (sty.printShade && prIdx != null && !lspOn) PrintShade(); // (Suzuka's prints' shadows: only where LandShadowPrint prints none, one darkness)
        if (sty.treeDiscs > 0f) TreeDiscs();
        LandLap("prints");
        if (sty.fields != null || sty.paddies || sty.tram > 0f) FieldDirs();
        if (CountryOn) CountryPrep();
        LandLap("country");
        return true;
    }
    // a map building printed into the colour map as its roof (RoofPrints, PrintShadows)
    static bool PrintedRoof(int b, out float area)
    {
        area = 0f;
        int n = D.bCnt[b], o = D.bOff[b]; if (n < 3) return false;
        if (D.bKind[b] == 4) return false; // (stands and sports halls: drawn as stands near the track, open underneath)
        float cx = 0f, cz = 0f;
        for (int q = 0; q < n; q++) { cx += D.bX[o + q]; cz += D.bZ[o + q]; }
        cx /= n; cz /= n;
        if (cx < rx0 || cz < rz0 || cx > rx1 || cz > rz1 || Dist(cx, cz) < 120f) return false;
        area = Mathf.Abs(PolyArea(D.bX, D.bZ, o, n));
        return area >= 10f;
    }
    // the printed roofs' sun shadows (Style.roofPrints): every printed building RealWorld does not draw (not in selB: the
    // drawn ones are LandShadowPrint's own loop) hands its footprint and height to LandShadowPrint, which prints it with
    // the drawn trees' and houses' shadows: one sun, one darkness, its roof left in the sun (SHADOWS.md, Dec 17).
    // Called after LandShadowPrint.Begin (no queue, no load garbage but one bit per building). Only on a map of 3.5 m
    // texels or finer (High, Ultra; the low-end phone check, Monza Low at 5.4 m: a house's shadow is a texel or two there
    // and ~6000 more shapes cost ~0.15 s of load on a slow phone): coarser maps keep printShade's cheap shadows (lspOn).
    static bool lspOn;
    static System.Collections.BitArray drawnB;
    static void PrintShadows()
    {
        if (!sty.roofPrints || !lspOn || D.bN <= 0) return;
        if (drawnB == null || drawnB.Length < D.bN) drawnB = new System.Collections.BitArray(D.bN); else drawnB.SetAll(false);
        for (int q = 0; q < selB.Count; q++) drawnB[selB[q]] = true;
        for (int b = 0; b < D.bN; b++)
        {
            if (drawnB[b] || !PrintedRoof(b, out float area)) continue;
            int o = D.bOff[b], n = D.bCnt[b];
            float h = BuildingHeight(b, area), m = D.bMinH[b]; if (m >= h - 1f) m = 0f;
            float g = float.MaxValue; // (it stands on its lowest corner, as Building would draw it)
            for (int k = 0; k < n; k++) g = Mathf.Min(g, Ground(D.bX[o + k], D.bZ[o + k]));
            LandShadowPrint.Block(D.bX, D.bZ, o, n, h, m, g);
        }
    }
    static void AerialEnd() { prIdx = null; prPal = null; prDen = null; fdCos = fdSin = null; shN = 0; aFields = null; } // (treeDiscs' cells: freed in FreeGrids)

    // ---------------------------------------------------------------- roof prints
    static void RoofPrints()
    {
        var tl = sty.tiles; var fl = sty.flats ?? new[] { sty.flat };
        int nt = tl.Length, nf = fl.Length, per = nt + nf + 1;
        prPal = new Color[1 + 3 * per];
        for (int s = 0; s < 3; s++)
        {
            float k = 0.86f + 0.1f * s;
            // (the roof's tint times the atlas cell it is drawn with: coppi 0.62, gravel 0.46, metal sheets 0.66; a little
            // lighter and less saturated, as the drawn roofs come out in game: the print alone read as dark brick red)
            for (int q = 0; q < nt; q++) prPal[1 + s * per + q] = Lin(Color.Lerp(tl[q], C(0.85f, 0.80f, 0.75f), 0.15f) * (0.78f * k));
            for (int q = 0; q < nf; q++) prPal[1 + s * per + nt + q] = Lin(fl[q] * (0.62f * k));
            prPal[1 + s * per + nt + nf] = Lin(C(0.68f, 0.69f, 0.70f) * (0.8f * k));
        }
        prIdx = new byte[lnx * lnz];
        for (int b = 0; b < D.bN; b++)
        {
            if (!PrintedRoof(b, out float area)) continue;
            int n = D.bCnt[b], o = D.bOff[b], kind = D.bKind[b];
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
        var row = new byte[pdx * pdz]; // (bytes: a row of 7 cells holds at most 28 prints, the 7 x 7 box 196; a grown WebGL heap never shrinks)
        const int R = 3;
        for (int j = 0; j < pdz; j++)
        {
            int s = 0, w = j * pdx;
            for (int i = -R; i < pdx; i++)
            {
                int add = i + R, sub = i - R - 1;
                if (add < pdx) s += cnt[w + add];
                if (sub >= 0) s -= cnt[w + sub];
                if (i >= 0) row[w + i] = (byte)s;
            }
        }
        prDen = cnt; // (the counts are all in row now: their array takes the box sums, one map less at load)
        for (int i = 0; i < pdx; i++)
        {
            int s = 0;
            for (int j = -R; j < pdz; j++)
            {
                int add = j + R, sub = j - R - 1;
                if (add < pdz) s += row[add * pdx + i];
                if (sub >= 0) s -= row[sub * pdx + i];
                if (j >= 0) prDen[j * pdx + i] = (byte)s;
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
        float sp = Smooth((nb - 0.4f) / 0.3f);
        Color l = sty.stands > 0f ? Stand(x, z, sp, nb) : Color.Lerp(aLeaf, aLeaf2, sp);
        l *= 0.5f + 0.75f * Smooth((nc - 0.3f) / 0.4f);
        if (csOn)
        {
            // (Style.crownSun: the canopy as a surface, nc its height: where it is higher than ~4 m towards the sun the
            // crowns face the sun, where lower they lie in the shade of the next crowns; so every clump of the woods is
            // lit on one side and dark on the other, the same way as the houses' and the trees' shadows)
            float ns = noiseTab[(((int)(z * 0.9f + 7f + csZ) & 255) << 8) + ((int)(x * 0.9f + 3f + csX) & 255)];
            l *= Mathf.Clamp(1f + csK * (nc - ns), 0.55f, 1.35f);
        }
        return l;
    }
    static bool csOn; static float csX, csZ, csK = 5f;
    static void CrownSun()
    {
        csOn = false;
        var sun = RenderSettings.sun; if (!sty.crownSun || sun == null || TimeOfDay.Night) return; // (at night: the moon, no shadows)
        Vector3 to = -sun.transform.forward; float hz = Mathf.Sqrt(to.x * to.x + to.z * to.z);
        if (to.y < 0.05f || hz < 0.05f) return; // (the sun straight overhead)
        csX = to.x / hz * 3.6f; csZ = to.z / hz * 3.6f; // (4 m towards the sun, in the noise table's cells: 0.9 a metre)
        csK = DebugShots.GetF(DebugShots.Query(), "acsun", 5f); // (shot-only tuning: acsun= on the WebGL page, null on the phone)
        csOn = csK > 0f;
    }
    // Style.stands (Spa): the Ardennes woods from above are a patchwork of straight-edged plantation stands (refs/spa SkySat),
    // not one canopy with round species blobs: a rotated grid of ~260 x 180 m blocks (alternate rows shifted half a block,
    // the edges wobbled a few metres), each of its own age (darker or lighter) and kind: ~3 in 4 spruce, a cool dark
    // blue-green; the rest beech / larch, the second leaf colour with the finer species mix (sp) inside
    static Color Stand(float x, float z, float sp, float nb)
    {
        float m = sty.stands, w = (nb - 0.5f) * 0.06f;
        float u = (x * 0.89f + z * 0.45f) * (1f / 260f) + w, v = (z * 0.89f - x * 0.45f) * (1f / 180f) - w;
        int bv = Mathf.FloorToInt(v), bu = Mathf.FloorToInt((bv & 1) != 0 ? u + 0.5f : u);
        float h = Hash(bu + 7001, bv + 9013), h2 = Hash(bu + 7103, bv + 9127);
        float broad = h > 0.74f ? 0.55f + 0.45f * sp : 0.12f * sp;
        // (linear tints: the afternoon light and the grade take about half the blue off the land, so a spruce canopy
        // needs this much blue to land on the photos' cool dark green, ~30 / 62 / 30 on screen, not lime)
        Color spruce = aLeaf, beech = aLeaf2;
        spruce = new Color(spruce.r * 1.3f, spruce.g, spruce.b * 2.2f); beech = new Color(beech.r * 0.85f, beech.g * 0.85f, beech.b * 1.1f);
        Color l = Color.Lerp(spruce, beech, Mathf.Lerp(sp, broad, m));
        return l * (1f + m * 0.34f * (h2 - 0.5f));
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
            rim = shN == 0 && !lspOn && (i > 0 && prIdx[k - 1] != 0 || i < lnx - 1 && prIdx[k + 1] != 0 || j > 0 && prIdx[k - lnx] != 0 || j < lnz - 1 && prIdx[k + lnx] != 0); // (no ring all round when the roofs cast their shadows along the sun: printShade)
        }
        if (sty.gardens && (lflag[k] & 3) == 0)
        {
            if (kind == 3 && !LawnPoly(id))
            {
                // gardens: lawn, garden trees and paved yards (u: the roofs' share round here, 0 .. ~0.6 in the old town)
                float u = PrintShare(i, j);
                float nf = noiseTab[(((int)(z * 1.3f + 11f) & 255) << 8) + ((int)(x * 1.3f + 37f) & 255)];          // ~6 m
                float nt = noiseTab[(((int)(z * 0.55f + 0.3f * x + 3f) & 255) << 8) + ((int)(x * 0.55f - 0.3f * z + 77f) & 255)]; // ~15 m
                // (the satellite photo: between the roofs about a third paving, a third garden trees, the rest small lawns,
                // hedges and vegetable plots; a bright lawn between the houses read as houses dropped in a field)
                Color lawn = aerGrass * (0.72f + 0.16f * n2);
                float pave = Smooth((u - 0.04f) / 0.22f) * Smooth((nf - 0.4f) / 0.22f);
                float tree = Smooth((nt - 0.42f) / 0.1f) * (1f - 0.5f * Smooth((u - 0.25f) / 0.3f));
                c = lawn; a = 85;
                if (pave > 0f) { c = Color.Lerp(c, aPave * (0.8f + 0.3f * nf), pave); if (pave > 0.5f) a = 0; }
                if (csOn && tree < 1f)
                {
                    // (Style.crownSun: the painted garden trees, ~8 m, throw their shadows on the lawn and paving away from
                    // the sun: shade where a crown stands up to one shadow length towards the sun, 0.62 as the hedgerow trees')
                    float d = 8f * shadowLen, tw = 1f - 0.5f * Smooth((u - 0.25f) / 0.3f);
                    float xa = x + sunXZ.x * d * 0.5f, za = z + sunXZ.y * d * 0.5f, xb = x + sunXZ.x * d, zb = z + sunXZ.y * d;
                    float ta = noiseTab[(((int)(za * 0.55f + 0.3f * xa + 3f) & 255) << 8) + ((int)(xa * 0.55f - 0.3f * za + 77f) & 255)];
                    float tb = noiseTab[(((int)(zb * 0.55f + 0.3f * xb + 3f) & 255) << 8) + ((int)(xb * 0.55f - 0.3f * zb + 77f) & 255)];
                    float sh = Smooth((Mathf.Max(ta, tb) - 0.42f) / 0.1f) * tw * (1f - tree);
                    c *= 1f - 0.38f * sh;
                }
                if (tree > 0f) { c = Color.Lerp(c, Crowns(x, z) * 0.75f, tree); if (tree > 0.5f) a = 255; }
            }
            else if (kind == 4)
            {
                // commercial / industrial yards: asphalt and concrete, a few grass strips and trees
                float nf = noiseTab[(((int)(z * 1.1f + 5f) & 255) << 8) + ((int)(x * 1.1f + 91f) & 255)];
                c = Color.Lerp(aAsph, aPave, Smooth((n2 - 0.4f) / 0.3f)) * (0.88f + 0.2f * nf);
                a = 0;
                float g = Smooth((nf - 0.7f) / 0.08f);
                if (g > 0f) { c = Color.Lerp(c, aerGrass * 0.85f, g); if (g > 0.5f) a = 85; }
            }
        }
        if (sty.yards > 0f && kind == 3 && (lflag[k] & 3) == 0) Yards(i, j, x, z, n1, ref c, ref a);    // (lanes and yards: Suzuka)
        if (sty.paddies && kind == 2 && id > 0 && fdCos != null) Paddy(x, z, id, n1, ref c, ref a); // (rice plots: Suzuka)
        if (sty.scrub && kind == 9) Scrub(x, z, n1, n2, ref c, ref a);                       // (overgrown scraps: Suzuka)
        if (sty.fields != null && kind == 2 && id > 0 && fdCos != null && sty.tram <= 0f)
        {
            // tramlines every ~16 m along the field
            float t = (x * fdCos[id - 1] + z * fdSin[id - 1]) * (1f / 16f);
            c *= 0.95f + 0.05f * Mathf.Cos(t * 6.2832f);
        }
        if (CountryOn) Country(k, x, z, kind, id, n1, n2, ref c, ref a); // (tram, mow, pasture, lawnRes, grass car parks)
        if (shN > 0 && PrintShare(i, j) > 0f && Shaded(i, j)) c *= 0.72f; // (Style.printShade; only near prints)
        if (sty.treeDiscs > 0f) TreeDisc(k, x, z, ref c, ref a);
        if (rim) c *= 0.8f;
    }

    // ---------------------------------------------------------------- natural land green (Style.natLand)
    // The verges are drawn in the lawn's natural colour (EnvTex.Lawn: red ~0.65 and blue ~0.4 of the green, Adi Dec 10),
    // but the colour map took the raw palette green, which the grade deepens to neon from the air (Spielberg's meadows
    // 51, 134, 8 on the screen beside ~100, 120, 50 verges). With natLand the land's grass and dry patches take the
    // verges' colour, so the land past the verge is the same lawn. aerGrass: the gardens' lawn (the palette green without).
    static Color aerGrass;
    // Style.meadow (Spa): the land's own grass and dry, in place of EnvDef's, for the colour map only. The verges keep
    // EnvDef's (their material, their baked tint and with it RibbonLod's kept rows and the race's draw calls stay exact),
    // where a new EnvDef grass moved them; natLand's natural lawn read olive from the air on Spa (Adi: green, not yellow).
    static void AerialGrass(ref Color grass, ref Color dry)
    {
        ShotTune();
        Color raw = env.grass;
        if (sty.meadow.a > 0f)
        {
            raw = sty.meadow;
            grass = (EnvTex.IsGreen(raw) ? new Color(raw.r * 1.12f, raw.g * 1.08f, raw.b * 0.95f) : raw).linear;
            dry = (sty.meadowDry.a > 0f ? sty.meadowDry : raw).linear;
        }
        if (sty.natLand) { grass = EnvTex.GroundMean(grass); dry = EnvTex.GroundMean(dry); }
        aerGrass = sty.natLand ? grass : Lin(raw);
        lnGrass = grass; lnDry = dry; // (the land's own grass and dry, for the countryside below)
    }

    // ================================================================ the countryside (Silverstone; Spa, Catalunya by knob)
    // What an afternoon aerial of English farmland shows and the flat land-use colours did not (refs/silverstone: the SkySat
    // top-down, the Grand Prix day aerial). Knobs on Style, each off by default:
    //  * tram: crisp tramlines every 24 m along the field's long side (the sprayer's wheel marks) and a headland round it
    //  * hedges: dark hedgerows one texel wide on the field / pasture / lane edges past the circuit (gaps and gateways), a
    //    tree on them every ~50 m, lit on its sun side, with its shadow on the field (after SoftEdges: crisp)
    //  * mow: the lawns near the track mown in ~7 m stripes along it
    //  * pasture: grass fields away from the circuit each in its own tone (lush, grazed, cut for hay); pastureFrom, pastureMix:
    //    where the tones start and how strong (Spielberg: from the verge, twice as strong: the valley's hay meadows)
    //  * paintCars: CarParks' own rows painted into the colour map, every car park to the fog (under the 3D cars near the
    //    track, alone past their 700 m reach and budget); lots over 15 ha are grass overflow fields
    //  * lawnRes: a "residential" polygon that holds the circuit (Silverstone, Spa: the circuit grounds) is mown lawn
    static bool CountryOn => sty.tram > 0f || sty.hedges > 0f || sty.mow > 0f || sty.pasture || sty.paintCars || sty.lawnRes;
    static bool cOn; static float[] cArea; static bool[] cLawn;         // per polygon (id); per texel the edge distance sits in lflag (Bnd)
    // texels to the nearest edge of the land-use polygon (0..7) in lflag's spare bits 16..64 while the colour map is drawn
    // (no 4 MB array of its own: on WebGL / IL2CPP a grown heap never shrinks); AerialOverlay clears them
    static int Bnd(int k) => (lflag[k] >> 4) & 7;
    static Vector2 sunXZ = new Vector2(-0.47f, -0.67f); static float shadowLen = 1.28f; static bool aNight; // the scene's sun (AerialSun)
    static bool FieldLike(int kind) => kind == 0 || kind == 2 || kind == 3 || kind == 8 || kind == 10;
    static bool LawnPoly(int id) => cLawn != null && id > 0 && cLawn[id];
    static Color lnGrass, lnDry; // the land's grass and dry as LandTexture draws them (natLand included)
    static Color GrassLin => lnGrass;

    // RealWorld.Build, first: the sun (RenderSettings.sun: WorldBuilder's "Sun", set per time of day by Sky.Setup), so every
    // shadow painted into the colour map falls the way the scene's real shadows do (Adi Dec 14)
    static void AerialSun(Transform root)
    {
        var t = RenderSettings.sun != null ? RenderSettings.sun.transform : root != null ? root.Find("Sun") : null; if (t == null) return;
        var f = -t.forward; float hl = Mathf.Sqrt(f.x * f.x + f.z * f.z); if (hl < 0.01f) return;
        sunXZ = new Vector2(f.x / hl, f.z / hl); shadowLen = Mathf.Clamp(hl / Mathf.Max(f.y, 0.25f), 0.4f, 2.5f);
        aNight = TimeOfDay.Night || f.y < 0.05f; // (at night: the moon, no painted shadows)
    }
    // RealWorld.Build, first (before Trees): the circuit's own grounds, a residential polygon round any of the track's points
    static void LawnPrep()
    {
        cLawn = null; if (!sty.lawnRes || D == null || trk == null) return;
        // (shot-only tuning on the WebGL page, null on the phone: acop= the copses' pull, 0 the trees where they were;
        // ckeep= metres from the wall the trees stay put, ctall= the same per metre of a low plant's height; cgrid= / cshare= the copses' spacing and how many cells have one; cfence= Style.copseFence)
        var dq = DebugShots.Query(); sty.copses = DebugShots.GetF(dq, "acop", sty.copses);
        copseKeep = DebugShots.GetF(dq, "ckeep", 50f); copseTall = DebugShots.GetF(dq, "ctall", 4.5f); copseG = DebugShots.GetF(dq, "cgrid", 72f); copseShare = DebugShots.GetF(dq, "cshare", 0.6f);
        copseFence = DebugShots.GetF(dq, "cfence", sty.copseFence);
        int na = D.aN; cLawn = new bool[na + 1];
        for (int p = 0; p < na; p++)
        {
            int o = D.aOff[p], n = D.aCnt[p]; if (n < 3 || D.aKind[p] != 3) continue;
            for (int q = 0; q < trk.N && !cLawn[p + 1]; q += 25)
                if (InPoly(D.aX, D.aZ, o, n, (float)trk.pts[q].x, (float)trk.pts[q].y)) cLawn[p + 1] = true;
        }
    }
    // Trees(), Outfield(): the circuit's grounds are no suburb (Style.copses). Garden trees and lone bushes spread evenly
    // over an old airfield read as planted dots; real grounds keep their trees in copses and belts with open grass
    // between (Silverstone photos: almost none inside, woods at the fence). Nothing is added and nothing redrawn: Trees()
    // and Outfield() plant exactly as before (the same candidates, random stream, sizes, cards) and note the trees and
    // lone bushes on the open grass (the grounds' lawn, plain grass, wetland; not parks, gardens or fields); Copses() then
    // slides each of them, inside its own mesh, towards the nearest copse centre (a jittered grid, six cells in ten taken,
    // each an ellipse of its own size and heading; the bushes its fringe). The race cannot change by construction:
    //  * a plant stays in its mesh buffer and inside that buffer's bounds, and the plants that make those bounds stay put:
    //    every tree renderer keeps its triangles and its exact bounds, so the culling, the sectors' sets and the draw
    //    calls are the same from everywhere;
    //  * the plants within copseKeep of the wall (a low bush: 6 m + copseTall x its height) stay put and none moves in
    //    there, so the shade baked on the verges and the road, and with it RibbonLod's kept rows and twins, is the same
    //    (50 m: measured the same as main in morning, afternoon and evening light; 36 m moved a few rows at 13 degrees).
    // Style.copseFence (0..1): this share of the copses stands in a band just past copseKeep, as belts along the fence
    // (longer, along the track), and takes the trees from further out: tree mass where the driver sees it.
    struct CopseT { public MB mb; public int v0, v1, crown, tv; public float x, y, z, d, stamp; public bool bush; }
    static List<CopseT> copseT; static List<Vector3> copseStamps; static float copseKeep = 50f, copseTall = 4.5f, copseG = 72f, copseShare = 0.6f, copseFence;
    static bool CopseLand(float x, float z) { int kind = KindAt(x, z, out int id); return kind == 0 || kind == 10 || kind == 3 && LawnPoly(id); }
    static void Copses(float near)
    {
        var list = copseT; copseT = null; if (list.Count == 0) return;
        int moved = 0, cand = 0;
        var box = new Dictionary<MB, Bounds>();
        foreach (var t in list)
        {
            if (box.ContainsKey(t.mb)) continue;
            var v = t.mb.v; Vector3 lo = v[0], hi = v[0];
            for (int q = 1; q < v.Count; q++) { lo = Vector3.Min(lo, v[q]); hi = Vector3.Max(hi, v[q]); }
            var bb = new Bounds(); bb.SetMinMax(lo, hi); box[t.mb] = bb;
        }
        float G = Mathf.Max(30f, copseG); const float Eps = 0.02f;
        for (int n = 0; n < list.Count; n++)
        {
            var t = list[n];
            if (t.d > 520f || !CopseLand(t.x, t.z)) continue;
            var v = t.mb.v; Vector3 lo = v[t.v0], hi = v[t.v0];
            for (int q = t.v0 + 1; q < t.v1; q++) { lo = Vector3.Min(lo, v[q]); hi = Vector3.Max(hi, v[q]); }
            float keepT = near + Mathf.Min(copseKeep, 6f + copseTall * (hi.y - lo.y)); // (a tall tree's shade reaches further than a bush's)
            if (t.d < keepT) continue;
            cand++;
            var bb = box[t.mb]; Vector3 bl = bb.min, bh = bb.max;
            // (a plant that makes its mesh's bounds stays where it is)
            if (lo.x - bl.x < Eps || lo.y - bl.y < Eps || lo.z - bl.z < Eps || bh.x - hi.x < Eps || bh.y - hi.y < Eps || bh.z - hi.z < Eps) continue;
            // the nearest copse centre that can take it: on open grass, past the verges' shade, inside this mesh
            int cx = Mathf.FloorToInt(t.x / G), cz = Mathf.FloorToInt(t.z / G); float best = 1e9f, bx = 0f, bz = 0f; int bi = 0, bj = 0; bool fence = false;
            for (int j = cz - 2; j <= cz + 2; j++)
                for (int i = cx - 2; i <= cx + 2; i++)
                {
                    float px = (i + 0.2f + 0.6f * Hash(i, j * 3 + 17)) * G, pz = (j + 0.2f + 0.6f * Hash(i * 5 + 29, j)) * G;
                    float q2 = (px - t.x) * (px - t.x) + (pz - t.z) * (pz - t.z); if (q2 >= best) continue;
                    if (px < bl.x + 20f || px > bh.x - 20f || pz < bl.z + 20f || pz > bh.z - 20f) continue;
                    float pd = Dist(px, pz) - near - copseKeep; if (pd < 10f) continue;
                    // (copseFence: the cells in the 75 m past the kept band all have a copse, the ones further out fewer)
                    float share = pd < 85f ? Mathf.Lerp(copseShare, 1f, copseFence) : copseShare * (1f - copseFence);
                    if (Hash(i * 7 + 3, j * 13 + 911) > share || !CopseLand(px, pz)) continue;
                    best = q2; bx = px; bz = pz; bi = i; bj = j; fence = pd < 85f;
                }
            if (best > 1e8f) continue;
            // its own offset from the centre, scaled into the copse (an ellipse 18-30 m by 11-17 m, its own heading); a bush on the rim
            float r = Mathf.Sqrt(best), ang = Hash(bi * 3 + 1, bj * 11 + 5) * Mathf.PI, ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
            float len = 18f + 12f * Hash(bi + 41, bj * 7 + 2), wid = 11f + 6f * Hash(bi * 9 + 6, bj + 77), from = 85f;
            if (fence && copseFence > 0f)
            {
                // a belt along the fence: its long side across the way to the track, longer, its trees from further out
                float gx = Dist(bx + 3f, bz) - Dist(bx - 3f, bz), gz = Dist(bx, bz + 3f) - Dist(bx, bz - 3f), gl = Mathf.Sqrt(gx * gx + gz * gz);
                if (gl > 0.01f) { ca = -gz / gl; sa = gx / gl; }
                len = Mathf.Lerp(len, 30f + 14f * Hash(bi + 41, bj * 7 + 2), copseFence); wid = Mathf.Lerp(wid, 12f + 5f * Hash(bi * 9 + 6, bj + 77), copseFence); from = 150f;
            }
            float ux = r > 0.01f ? (t.x - bx) / r : 1f, uz = r > 0.01f ? (t.z - bz) / r : 0f;
            float k = t.bush ? 0.92f + 0.3f * Hash(Mathf.FloorToInt(t.x * 3f), Mathf.FloorToInt(t.z * 3f)) : Mathf.Pow(Mathf.Min(1f, r / from), 0.8f);
            float al = (ux * ca + uz * sa) * len * k, ac = (-ux * sa + uz * ca) * wid * k, clr = t.bush ? 1.5f : 2.5f;
            for (int tryN = 0; tryN < 3; tryN++)
            {
                float sc = tryN == 0 ? 1f : tryN == 1 ? 1.3f : 0.65f;
                float nx = Mathf.Lerp(t.x, bx + (al * ca - ac * sa) * sc, sty.copses), nz = Mathf.Lerp(t.z, bz + (al * sa + ac * ca) * sc, sty.copses);
                if (Dist(nx, nz) < keepT || !CopseLand(nx, nz)) continue;
                if (Trackside.Blocked(nx, nz, t.bush ? 4f : 7.5f) || PadDist(nx, nz) < 8f || Waterfront.HasWater && Waterfront.InWater(nx, nz)) continue;
                if (RoadOrBuilt(nx, nz) || RoadOrBuilt(nx + clr, nz) || RoadOrBuilt(nx - clr, nz) || RoadOrBuilt(nx, nz + clr) || RoadOrBuilt(nx, nz - clr) || !Environment.Free(nx, nz, t.bush ? 1.5f : 3f)) continue;
                var dl = new Vector3(nx - t.x, Mathf.Min(Ground(nx, nz), MeshY(nx, nz)) - Mathf.Min(Ground(t.x, t.z), MeshY(t.x, t.z)), nz - t.z);
                Vector3 nlo = lo + dl, nhi = hi + dl;
                if (nlo.x - bl.x < Eps || nlo.y - bl.y < Eps || nlo.z - bl.z < Eps || bh.x - nhi.x < Eps || bh.y - nhi.y < Eps || bh.z - nhi.z < Eps) continue;
                for (int q = t.v0; q < t.v1; q++) v[q] += dl;
                if (t.crown >= 0) { var c = crowns[t.crown]; crowns[t.crown] = new Vector3(nx, nz, c.z); }
                if (t.tv >= 0) { var c = CardCrowns[t.tv]; CardCrowns[t.tv] = new Vector4(c.x + dl.x, c.y + dl.y, c.z + dl.z, c.w); }
                t.x = nx; t.z = nz; if (!t.bush) t.stamp = 4.5f; list[n] = t; // (a copse stands on its own rough grass, like Outfield's)
                moved++; break;
            }
        }
        // the land under them: rough, shaded grass where they stand now (Outfield's stamp, kept back for the noted bushes;
        // the moved trees' own once everything is planted, AerialBegin, so no later planting step reads it)
        foreach (var t in list)
            if (t.stamp > 0f) { if (t.bush) Stamp(t.x, t.z, t.stamp); else (copseStamps ?? (copseStamps = new List<Vector3>())).Add(new Vector3(t.x, t.z, t.stamp)); }
        Debug.Log("RealWorld copses: " + moved + " of " + cand + " free " + (list[0].bush ? "bushes" : "trees") + " moved into copses (" + list.Count + " noted, keep " + copseKeep.ToString("F0") + " m)");
    }

    static void CountryPrep()
    {
        int na = D.aN;
        cArea = new float[na + 1];
        for (int p = 0; p < na; p++)
        {
            int o = D.aOff[p], n = D.aCnt[p]; if (n < 3) continue;
            cArea[p + 1] = Mathf.Abs(PolyArea(D.aX, D.aZ, o, n));
        }
        // texels to the nearest edge of their land-use polygon, a road or a building (0 on a road / building, 1 on the
        // edge, up to 7; two chamfer passes)
        cOn = true;
        for (int j = 0; j < lnz; j++)
            for (int i = 0; i < lnx; i++)
            {
                int k = j * lnx + i, id = lid[k], f = lflag[k] & 15;
                if ((f & 3) != 0) { lflag[k] = (byte)f; continue; }
                bool e = i > 0 && lid[k - 1] != id || i < lnx - 1 && lid[k + 1] != id || j > 0 && lid[k - lnx] != id || j < lnz - 1 && lid[k + lnx] != id;
                lflag[k] = (byte)(f | (e ? 1 : 7) << 4);
            }
        for (int j = 0; j < lnz; j++)
            for (int i = 0; i < lnx; i++)
            {
                int k = j * lnx + i, v = Bnd(k);
                if (i > 0 && Bnd(k - 1) + 1 < v) v = Bnd(k - 1) + 1;
                if (j > 0 && Bnd(k - lnx) + 1 < v) v = Bnd(k - lnx) + 1;
                lflag[k] = (byte)(lflag[k] & 15 | v << 4);
            }
        for (int j = lnz - 1; j >= 0; j--)
            for (int i = lnx - 1; i >= 0; i--)
            {
                int k = j * lnx + i, v = Bnd(k);
                if (i < lnx - 1 && Bnd(k + 1) + 1 < v) v = Bnd(k + 1) + 1;
                if (j < lnz - 1 && Bnd(k + lnx) + 1 < v) v = Bnd(k + lnx) + 1;
                lflag[k] = (byte)(lflag[k] & 15 | v << 4);
            }
    }

    // per texel (Aerial, last)
    static void Country(int k, float x, float z, int kind, int id, float n1, float n2, ref Color c, ref byte a)
    {
        if (!cOn || (lflag[k] & 3) != 0) return; // (roads and buildings: their own meshes)
        if (kind == 2)
        {
            if (sty.tram <= 0f || fdCos == null || id <= 0) return;
            float v = (x * fdCos[id - 1] + z * fdSin[id - 1]) * (1f / 24f), f = v - Mathf.Floor(v);
            float line = Smooth(1f - Mathf.Abs(f - 0.5f) * 24f / 1.7f);
            int b = Bnd(k); float head = b <= 3 ? 1f : b == 4 ? 0.5f : 0f;
            c *= (1f - sty.tram * line * (1f - head)) * (1f + sty.tram * 0.5f * head) * (b == 3 ? 1f - sty.tram * 0.7f : 1f);
            // the crop's growth drifts across a field (damp hollows, soil): +-6 % over ~150 m
            float g = noiseTab[(((int)(z * 0.11f + 0.21f * x + 57f) & 255) << 8) + ((int)(x * 0.11f - 0.17f * z + 211f) & 255)];
            c *= 0.94f + 0.12f * g;
            return;
        }
        if (kind == 7)
        {
            if (sty.paintCars && id > 0 && cArea[id] > 150000f) { c = Color.Lerp(GrassLin, lnDry, 0.35f) * (0.88f + 0.12f * n1); a = 85; }
            return;
        }
        bool lawn = LawnPoly(id);
        if (!(kind == 0 || kind == 8 || lawn) || (lflag[k] & 4) != 0) return;
        if (lawn) { c = GrassLin * (0.95f + 0.08f * n2); a = 85; }
        float d = Dist(x, z);
        if (sty.mow > 0f && d < 170f)
        {
            // mown in stripes along the track (~7 m passes: Dist's contours), from past the verge out to ~150 m (further out
            // the contours of two straights meet and the stripes read as dark streaks from the air)
            float st = Mathf.Clamp(Mathf.Sin(d * (Mathf.PI / 7f)) * 2.5f, -1f, 1f);
            c *= 1f + sty.mow * st * Smooth((d - 22f) / 14f) * (1f - Smooth((d - 110f) / 60f));
        }
        if (sty.pasture && kind == 0 && id > 0 && d > sty.pastureFrom)
        {
            // (pastureMix past 1: LerpUnclamped scales the tone's step, Spielberg's meadows each mown on its own day)
            float h = Hash(id, 613), w = Smooth((d - sty.pastureFrom) / 200f) * (cArea[id] > 8000f ? 1f : 0.4f) * sty.pastureMix;
            Color tone = h < 0.3f ? new Color(0.9f, 0.97f, 0.92f) : h < 0.55f ? new Color(1.07f, 1.04f, 0.96f) : h < 0.75f ? new Color(1.02f, 0.97f, 0.9f) : new Color(0.96f, 1.02f, 0.94f);
            c = Color.LerpUnclamped(c, new Color(c.r * tone.r, c.g * tone.g, c.b * tone.b), w);
        }
    }

    // after SoftEdges (crisp): hedgerows and their trees, the painted parked cars
    static readonly Color32[] PaintCarCols =
    {
        new Color32(236, 236, 232, 255), new Color32(226, 227, 228, 255), new Color32(22, 22, 25, 255), new Color32(34, 35, 38, 255),
        new Color32(78, 80, 84, 255), new Color32(118, 120, 124, 255), new Color32(176, 179, 183, 255), new Color32(160, 163, 167, 255),
        new Color32(30, 42, 88, 255), new Color32(150, 26, 22, 255), new Color32(40, 62, 46, 255), new Color32(162, 146, 118, 255),
    };
    static void AerialOverlay(Color32[] px)
    {
        if (cOn && sty.hedges > 0f) Hedges(px);
        cArea = null; cLawn = null;
        if (cOn) { for (int k = 0; k < lflag.Length; k++) lflag[k] &= 15; cOn = false; } // (Bnd's bits off: lflag as the rest of the load reads it)
        LandLap("hedges");
        if (sty.paintCars && !street) { CarParks(px); LandLap("cars"); } // (the race-day rows, painted: nothing kept)
    }
    // Shot builds' map mode (bake=1, the track guide; never in the game): every tree painted into the colour map at its
    // own resolution, the 3D foliage hidden (RealWorld.BakeCrown): first all shadows (an oval away from the sun under the
    // crown's height; overlapping ones do not stack), then the crowns (a soft disc in the leaf colour, lit on the sun's
    // side, alpha 255: the canopy detail). Card trees from BakeCrown (x, z, crown height over the foot, radius), the
    // model trees from ModelLib. LightBake leaves the trees out of the land tiles' light in this mode.
    static readonly List<Vector4> bakeTrees = new List<Vector4>(); static readonly List<Color> bakeCols = new List<Color>();
    static void BakeShadows(Color32[] px)
    {
        for (int k = 0; k < ModelLib.TreeFeet.Count; k++)
        {
            var f = ModelLib.TreeFeet[k];
            bakeTrees.Add(new Vector4(f.x, f.z, f.w * 0.75f, ModelLib.TreeWidth[k] * 0.42f)); bakeCols.Add(env.leaf.linear);
        }
        if (bakeTrees.Count == 0) return;
        float tx = Mathf.Min(lcx, lcz), st = Mathf.Sqrt(1f + shadowLen * shadowLen);
        if (!aNight)
        {
            var cov = new byte[px.Length];
            foreach (var t in bakeTrees)
            {
                float r = t.w, cx = t.x - sunXZ.x * t.z * shadowLen, cz = t.y - sunXZ.y * t.z * shadowLen, R = r * st + tx;
                int i0 = Mathf.Max(0, (int)((cx - R - rx0) / lcx)), i1 = Mathf.Min(lnx - 1, (int)((cx + R - rx0) / lcx));
                int j0 = Mathf.Max(0, (int)((cz - R - rz0) / lcz)), j1 = Mathf.Min(lnz - 1, (int)((cz + R - rz0) / lcz));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        float qx = rx0 + (i + 0.5f) * lcx - cx, qz = rz0 + (j + 0.5f) * lcz - cz;
                        float al = qx * sunXZ.x + qz * sunXZ.y, ac = qx * sunXZ.y - qz * sunXZ.x;
                        float w = Mathf.Clamp01((r - Mathf.Sqrt(al * al / (st * st) + ac * ac)) / tx + 0.5f);
                        int k = j * lnx + i; byte b = (byte)(w * 255f); if (b > cov[k]) cov[k] = b;
                    }
            }
            for (int k = 0; k < px.Length; k++)
            {
                if (cov[k] == 0 || (lflag[k] & 3) != 0) continue; // (not on roads or under buildings: their own light)
                float m = 1f - 0.42f * cov[k] * (1f / 255f); var o = px[k];
                px[k] = new Color32((byte)(o.r * m), (byte)(o.g * m), (byte)(o.b * m), o.a);
            }
        }
        // the crowns (sRGB leaf colour a little darker, as the lit 3D crowns come out; each crown its own shade)
        for (int q = 0; q < bakeTrees.Count; q++)
        {
            var t = bakeTrees[q]; Color l = bakeCols[q].gamma * (0.62f + 0.16f * Hash((int)(t.x * 3f), (int)(t.y * 3f)));
            var col = new Color32((byte)Mathf.Min(255f, l.r * 255f), (byte)Mathf.Min(255f, l.g * 255f), (byte)Mathf.Min(255f, l.b * 255f), 255);
            Disc(px, t.x, t.y, t.w, sunXZ, 1f, col, 0f, tx);
        }
        bakeTrees.Clear(); bakeCols.Clear();
    }
    // one parked car in the colour map: two texels (its nose and its tail), the colour mix of CarParks' 3D cars
    static void PaintCar(Color32[] px, float x, float z, float ax, float az)
    {
        float hsh = Hash((int)(x * 3.1f), (int)(z * 2.3f)), acc = 0f; int ci = CarPaintW.Length - 1;
        for (int m = 0; m < CarPaintW.Length; m++) { acc += CarPaintW[m]; if (hsh < acc) { ci = m; break; } }
        var col = PaintCarCols[Mathf.Min(ci, PaintCarCols.Length - 1)];
        for (int e = -1; e <= 1; e += 2)
        {
            int kk = Texel(x + ax * 1.2f * e, z + az * 1.2f * e); if (kk < 0 || (lflag[kk] & 3) != 0) continue;
            var o = px[kk];
            // (40 %: a 2.8 m texel holds about half a car and the gap beside it; 75 % read as coarse confetti from the air,
            // and close up from a drone any more is a blur of colour)
            px[kk] = new Color32((byte)((o.r * 154 + col.r * 102) >> 8), (byte)((o.g * 154 + col.g * 102) >> 8), (byte)((o.b * 154 + col.b * 102) >> 8), o.a);
        }
    }
    static void Hedges(Color32[] px)
    {
        float tx = Mathf.Min(lcx, lcz);
        Color hl = env.leaf * 0.62f, tl = env.leaf * 0.8f; // (sRGB: the hedge darker than the trees over it)
        var trees = new List<Vector3>();
        // the hedge's own shadow (~2.5 m tall): the texel beside it away from the sun, darker
        float sl = 2.5f * shadowLen;
        int si = Mathf.RoundToInt(-sunXZ.x * Mathf.Max(sl, lcx) / lcx), sj = Mathf.RoundToInt(-sunXZ.y * Mathf.Max(sl, lcz) / lcz), so = aNight ? 0 : sj * lnx + si;
        for (int j = 1; j < lnz - 1; j++)
            for (int i = 1; i < lnx - 1; i++)
            {
                int k = j * lnx + i; if (Bnd(k) != 1 || (lflag[k] & 7) != 0 || px[k].a == 0) continue;
                int id = lid[k], kind = id == 0 ? 0 : D.aKind[id - 1];
                if (!FieldLike(kind) || LawnPoly(id) || id > 0 && cArea[id] < 10000f) continue; // (under a hectare: gardens, golf greens)
                // one hedge per boundary (the side with the higher polygon id), or a lane's verge
                bool edge = false;
                for (int q = 0; q < 4 && !edge; q++)
                {
                    int kk = q == 0 ? k - 1 : q == 1 ? k + 1 : q == 2 ? k - lnx : k + lnx;
                    if ((lflag[kk] & 3) != 0) { edge = (lflag[kk] & 10) == 8; continue; } // (a lane's verge; not a farm track or path)
                    int id2 = lid[kk]; if (id2 == id) continue;
                    int k2 = id2 == 0 ? 0 : D.aKind[id2 - 1];
                    // (a park's lawns and a golf course's fairways: no hedge between them)
                    bool park = (kind == 8 || k2 == 8) && (kind == 0 || kind == 8) && (k2 == 0 || k2 == 8);
                    edge = FieldLike(k2) && !LawnPoly(id2) && id > id2 && !park && (id2 == 0 || cArea[id2] >= 10000f);
                }
                if (!edge) continue;
                float x = rx0 + (i + 0.5f) * lcx, z = rz0 + (j + 0.5f) * lcz;
                if (Dist(x, z) < 140f) continue;                                    // (the circuit's own grounds: open, its own planting)
                if (Noise(x / 26f, z / 26f, 71) < 1f - 0.8f * sty.hedges) continue;  // (gaps and gateways)
                float v = 0.82f + 0.3f * Hash(i, j * 3 + 1);
                px[k] = new Color32((byte)Mathf.Min(255f, hl.r * v * 255f), (byte)Mathf.Min(255f, hl.g * v * 255f), (byte)Mathf.Min(255f, hl.b * v * 255f), 255);
                int ks = k + so;
                if (so != 0 && ks >= 0 && ks < px.Length && (lflag[ks] & 3) == 0)
                {
                    var o = px[ks];
                    if (!(o.a == 255 && o.g < 90)) px[ks] = new Color32((byte)(o.r * 0.7f), (byte)(o.g * 0.7f), (byte)(o.b * 0.7f), o.a); // (not on another hedge, a crown)
                }
                if (Hash(i * 7 + 3, j * 13 + 5) < 0.075f * sty.hedges) trees.Add(new Vector3(x, z, 3.2f + 2.8f * Hash(i, j + 17)));
            }
        // the hedgerow trees: the shadow on the ground first (an oval away from the sun), then the crown, lit on its sun side
        var crown = new Color32((byte)(tl.r * 255f), (byte)(tl.g * 255f), (byte)(tl.b * 255f), 255);
        foreach (var t in trees)
        {
            float r = t.z, h = r * 2.2f;
            Vector2 sc = new Vector2(t.x, t.y) - sunXZ * (h * shadowLen * 0.75f);
            if (!aNight) Disc(px, sc.x, sc.y, r * 1.05f, sunXZ, 1f + 0.5f * Mathf.Min(shadowLen, 2f), new Color32(0, 0, 0, 0), 0.62f, tx);
            Disc(px, t.x, t.y, r, sunXZ, 1f, crown, 0f, tx);
        }
    }
    // a soft disc in the colour map, stretched along lit: a crown (col; brighter on the lit side) or a shadow (col.a 0: the
    // ground times dark)
    static void Disc(Color32[] px, float cx, float cz, float r, Vector2 lit, float stretch, Color32 col, float dark, float tx)
    {
        float R = r * stretch + tx;
        int i0 = Mathf.Max(0, (int)((cx - R - rx0) / lcx)), i1 = Mathf.Min(lnx - 1, (int)((cx + R - rx0) / lcx));
        int j0 = Mathf.Max(0, (int)((cz - R - rz0) / lcz)), j1 = Mathf.Min(lnz - 1, (int)((cz + R - rz0) / lcz));
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                int k = j * lnx + i; if ((lflag[k] & 3) != 0) continue;
                float qx = rx0 + (i + 0.5f) * lcx - cx, qz = rz0 + (j + 0.5f) * lcz - cz;
                float al = qx * lit.x + qz * lit.y, ac = qx * lit.y - qz * lit.x;
                float rr = Mathf.Sqrt(al * al / (stretch * stretch) + ac * ac);
                float w = Mathf.Clamp01((r - rr) / tx + 0.5f); if (w <= 0f) continue;
                var o = px[k];
                if (col.a == 0)
                {
                    float m = 1f - (1f - dark) * w;
                    px[k] = new Color32((byte)(o.r * m), (byte)(o.g * m), (byte)(o.b * m), o.a);
                }
                else
                {
                    float sh = 0.78f + 0.4f * Mathf.Clamp(al / r, -1f, 1f);
                    float rC = Mathf.Min(255f, col.r * sh), gC = Mathf.Min(255f, col.g * sh), bC = Mathf.Min(255f, col.b * sh);
                    px[k] = new Color32((byte)(o.r + (rC - o.r) * w), (byte)(o.g + (gC - o.g) * w), (byte)(o.b + (bC - o.b) * w), w > 0.5f ? (byte)255 : o.a);
                }
            }
    }

    // ---------------------------------------------------------------- rice paddies (Style.paddies, Suzuka)
    // The GSI aerial photos round Suzuka: the farmland is a grid of small plots (~92 x 31 m, the 0.3 ha standard) along
    // the field's long side (FieldDirs), rows offset against each other, each plot its own green from Style.fields
    // (young rice light, older deeper: summer, Adi wants the land green), thin grass levees between them and a gravel
    // farm track on every other short side. Lines thinner than a texel are drawn by their coverage (no stair-steps).
    static void Paddy(float x, float z, int id, float n1, ref Color c, ref byte a)
    {
        float ax = fdCos[id - 1], az = fdSin[id - 1];         // across the long side
        float v = x * ax + z * az, u = z * ax - x * az;       // across, along
        float fv = v * (1f / 31f); int iv = Mathf.FloorToInt(fv);
        float fu = u * (1f / 92f) + Hash(iv, 7); int iu = Mathf.FloorToInt(fu);
        var f = sty.fields;
        Color pl = f != null ? aFields[(int)(Hash(iu * 7919 + iv, id + 3) * 7919f) % f.Length] : c;
        pl *= (0.93f + 0.14f * Hash(iu + 31, iv * 17 + id)) * (0.97f + 0.06f * n1);
        float du = Mathf.Min(fu - iu, iu + 1 - fu) * 92f, dv = Mathf.Min(fv - iv, iv + 1 - fv) * 31f;
        float lev = Mathf.Max(Cover(du, 0.7f, lcx), Cover(dv, 0.65f, lcx));
        float trk = ((iu + (fu - iu < 0.5f ? 0 : 1)) & 1) == 0 ? Cover(du, 1.5f, lcx) : 0f;
        c = Color.Lerp(Color.Lerp(pl, aerGrass * 1.12f, lev), aTrack, trk);
        a = 85;
    }
    // share of a texel (lc m wide, its centre d m from a line) that a strip of half-width hw along the line covers
    static float Cover(float d, float hw, float lc)
    {
        float lo = Mathf.Max(d - 0.5f * lc, -hw), hi = Mathf.Min(d + 0.5f * lc, hw);
        return Mathf.Clamp01((hi - lo) / lc);
    }

    // ---------------------------------------------------------------- overgrown scraps (Style.scrub, Suzuka)
    // The map's "bare / rock" land round Suzuka's woods (2.3 km2) is scrub, bamboo and young wood in the photos: rough
    // grass with patchy dark crowns (the canopy detail where they are dense), never grey-beige rock.
    static void Scrub(float x, float z, float n1, float n2, ref Color c, ref byte a)
    {
        float sc = Smooth((0.55f * n1 + 0.45f * n2 - 0.4f) / 0.22f);
        Color rough = Color.Lerp(aerGrass, aLeaf * 0.8f, 0.45f) * (0.92f + 0.16f * n2);
        c = Color.Lerp(rough, Crowns(x, z) * 0.85f, sc * 0.8f);
        a = sc > 0.55f ? (byte)255 : (byte)170;
    }

    // ---------------------------------------------------------------- the prints' shadows (Style.printShade, Suzuka)
    // From straight above a town of flat roof prints reads as a pattern on the ground; the houses' shadows on the
    // ground away from the sun make it read as standing houses. A texel that is not a roof is in shade when the land
    // ~1 house height (7 m) towards the sun, at a third, two thirds or the whole of the shadow's length, is a roof.
    // Soft (x 0.72), and the length capped at 1.4 x the height, since the map is made once for the load's sun.
    static int shN, shDx0, shDz0, shDx1, shDz1, shDx2, shDz2;
    static void PrintShade()
    {
        shN = 0;
        var sun = RenderSettings.sun; if (sun == null || TimeOfDay.Night) return; // (at night: the moon, no shadows)
        Vector3 to = -sun.transform.forward; float hz = Mathf.Sqrt(to.x * to.x + to.z * to.z);
        if (to.y < 0.05f || hz < 0.05f) return; // (night, or the sun straight overhead)
        float len = Mathf.Min(7f * hz / to.y, 7f * 1.4f);
        float ux = to.x / hz * len / lcx, uz = to.z / hz * len / lcz;
        shDx0 = Mathf.RoundToInt(ux / 3f); shDz0 = Mathf.RoundToInt(uz / 3f);
        shDx1 = Mathf.RoundToInt(ux * 2f / 3f); shDz1 = Mathf.RoundToInt(uz * 2f / 3f);
        shDx2 = Mathf.RoundToInt(ux); shDz2 = Mathf.RoundToInt(uz);
        if (shDx2 != 0 || shDz2 != 0) shN = 3;
    }
    static bool Shaded(int i, int j) => RoofAt(i + shDx0, j + shDz0) || RoofAt(i + shDx1, j + shDz1) || RoofAt(i + shDx2, j + shDz2);
    static bool RoofAt(int i, int j) => i >= 0 && j >= 0 && i < lnx && j < lnz && prIdx[j * lnx + i] != 0;

    // ---------------------------------------------------------------- lanes and yards (Style.yards, Suzuka)
    // A Japanese town from the air is grey: houses packed close, asphalt lanes, concrete drives and parking between
    // them, only small gardens. Where the roof prints stand close (their share round the texel), this much of the
    // garden lawn becomes asphalt and concrete (fewer under the garden trees).
    static void Yards(int i, int j, float x, float z, float n1, ref Color c, ref byte a)
    {
        float y = sty.yards * Smooth((PrintShare(i, j) - 0.05f) / 0.2f);
        if (y <= 0f) return;
        if (a == 255) y *= 0.55f; // (the garden trees: fewer, not gone)
        float nf = noiseTab[(((int)(z * 1.7f + 23f) & 255) << 8) + ((int)(x * 1.7f + 61f) & 255)]; // (~4 m)
        Color pv = Color.Lerp(aYard0, aYard1, Smooth((nf - 0.35f) / 0.3f)) * (0.92f + 0.12f * n1);
        c = Color.Lerp(c, pv, y);
        if (y > 0.5f) a = 0;
    }

    // ---------------------------------------------------------------- treetops from above (Style.treeDiscs)
    // Card trees are upright crossed cards: from the air they are thin X lines over the ground, so the meadows read as
    // bare and the planted forest edge as a brown strip. Every tree planted near the track (crowns: x, z, crown radius)
    // gets its crown printed into the colour map (a soft disc, ~0.85 of its card's half width: a spruce is narrower at
    // the top), and the hedges / copses / bushes of the open land (lflag bit 4) their crowns too, in the woods' crown
    // colour with the canopy detail (alpha 255). From the car the disc is the shade under the tree.
    // No byte per land texel (4 MB at High, and the WebGL heap never shrinks: Catalunya's find, Dec 15): the crowns are
    // bucketed in 8 m cells over their own bounding box (a few hundred KB) and each texel tests the crowns of its cell.
    static int[] tdHead, tdList; static float tdX0, tdZ0, tdPx; static int tdNx, tdNz;
    const float TdCell = 8f;
    static void TreeDiscs()
    {
        tdHead = tdList = null; tdNx = tdNz = 0; tdPx = Mathf.Max(lcx, lcz);
        int C = crowns.Count; if (C == 0) return;
        float x0 = 1e9f, z0 = 1e9f, x1 = -1e9f, z1 = -1e9f, rm = 0f;
        for (int q = 0; q < C; q++)
        {
            var t = crowns[q];
            x0 = Mathf.Min(x0, t.x); x1 = Mathf.Max(x1, t.x); z0 = Mathf.Min(z0, t.y); z1 = Mathf.Max(z1, t.y); rm = Mathf.Max(rm, t.z);
        }
        float pad = rm * 0.85f + tdPx;
        tdX0 = x0 - pad; tdZ0 = z0 - pad;
        tdNx = (int)((x1 + pad - tdX0) / TdCell) + 1; tdNz = (int)((z1 + pad - tdZ0) / TdCell) + 1;
        int n = tdNx * tdNz; var head = new int[n + 1];
        // a counting sort: each crown into every cell its disc (and soft edge) touches
        for (int pass = 0; pass < 2; pass++)
        {
            for (int q = 0; q < C; q++)
            {
                var t = crowns[q]; float rr = t.z * 0.85f + tdPx;
                int i0 = (int)((t.x - rr - tdX0) / TdCell), i1 = Mathf.Min(tdNx - 1, (int)((t.x + rr - tdX0) / TdCell));
                int j0 = (int)((t.y - rr - tdZ0) / TdCell), j1 = Mathf.Min(tdNz - 1, (int)((t.y + rr - tdZ0) / TdCell));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                        if (pass == 0) head[j * tdNx + i]++; else tdList[--head[j * tdNx + i]] = q;
            }
            if (pass == 0)
            {
                for (int c = 1; c < n; c++) head[c] += head[c - 1];
                head[n] = head[n - 1]; tdList = new int[head[n]];
            }
        }
        tdHead = head; // (head[c] .. head[c + 1]: cell c's crowns)
    }
    // the treetop over a point: cover 0..1 and how far it faces the sun (-1 .. 1; 0 at the middle of the crown)
    static float CrownAt(float x, float z, out float sun)
    {
        sun = 0f; if (tdHead == null || x < tdX0 || z < tdZ0) return 0f;
        int ci = (int)((x - tdX0) / TdCell), cj = (int)((z - tdZ0) / TdCell); if (ci >= tdNx || cj >= tdNz) return 0f;
        int c = cj * tdNx + ci; float cov = 0f;
        for (int e = tdHead[c], e1 = tdHead[c + 1]; e < e1; e++)
        {
            var t = crowns[tdList[e]]; float dx = x - t.x, dz = z - t.y, d = Mathf.Sqrt(dx * dx + dz * dz), r = t.z * 0.85f;
            float cv = Mathf.Clamp01((r - d) / tdPx + 0.5f); // (one texel of soft edge)
            if (cv <= cov) continue;
            cov = cv; sun = d > 0.01f ? (dx * sunXZ.x + dz * sunXZ.y) / Mathf.Max(d, 1f) * Mathf.Min(d / r, 1f) : 0f;
        }
        return cov;
    }
    // the Lighting lane's tree shadows keep off the treetops (TreeShadowPrint.CrownCover, when both are merged)
    internal static float CrownCoverAt(float x, float z) => CrownAt(x, z, out _);
    static void TreeDisc(int k, float x, float z, ref Color c, ref byte a)
    {
        if ((lflag[k] & 3) != 0) return; // (not on roads or under buildings)
        float cov = CrownAt(x, z, out float lit);
        if ((lflag[k] & 4) != 0 && cov < 0.78f)
        {
            // the hedges, copses and bushes of the open land (Outfield's stamps): their edge faces out of the stamp
            int N = lflag.Length;
            int gx = (k + 1 < N ? lflag[k + 1] & 4 : 4) - (k > 0 ? lflag[k - 1] & 4 : 4);
            int gz = (k + lnx < N ? lflag[k + lnx] & 4 : 4) - (k >= lnx ? lflag[k - lnx] & 4 : 4);
            cov = 0.78f; lit = gx == 0 && gz == 0 ? 0f : -(gx * sunXZ.x + gz * sunXZ.y) / Mathf.Sqrt(gx * gx + gz * gz) * 0.7f;
        }
        if (cov <= 0f) return;
        cov *= sty.treeDiscs;
        // lit on the sun's side, shaded on the far side (Adi Dec 15: everything with the sun's direction); sunXZ: AerialSun
        float sh = !csOn ? 1f : lit > 0f ? 1f + 0.4f * lit : 1f + 0.28f * lit; // (Style.crownSun, Suzuka's: off at night)
        c = Color.Lerp(c, Crowns(x, z) * (0.85f * sh), cov);
        if (cov > 0.45f) a = 255;
    }

    // ---------------------------------------------------------------- shot builds: try the aerial knobs without a rebuild
    // (WebGL page URL only; DebugShots.Query is null everywhere else). anat=0|1, apas=0|1, apfrom=, apmix=, adisc=, awoods=, afc=,
    // agard=0|1, aroof=0|1, afields=0 (the default farmland mix). The colours: Environment.ShotTune (eg=, ed=, el= ...).
    static void ShotTune()
    {
        var q = DebugShots.Query(); if (q == null) return;
        if (q.ContainsKey("anat")) sty.natLand = DebugShots.GetInt(q, "anat", 0) != 0;
        if (q.ContainsKey("apas")) sty.pasture = DebugShots.GetInt(q, "apas", 0) != 0;
        Environment.TuneF(q, "apfrom", ref sty.pastureFrom); Environment.TuneF(q, "apmix", ref sty.pastureMix);
        Environment.TuneF(q, "adisc", ref sty.treeDiscs);
        Environment.TuneF(q, "awoods", ref sty.woods); Environment.TuneF(q, "afc", ref sty.floorCrowns);
        if (q.ContainsKey("agard")) sty.gardens = DebugShots.GetInt(q, "agard", 0) != 0;
        if (q.ContainsKey("aroof")) sty.roofPrints = DebugShots.GetInt(q, "aroof", 0) != 0;
        if (q.ContainsKey("afields") && DebugShots.GetInt(q, "afields", 1) == 0) sty.fields = null;
    }
}
