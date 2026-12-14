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
//  * crownSun: those painted crowns (woods, garden trees, scrub) lit on the sun's side and dark on the far side, from
//    the load's sun (RenderSettings.sun), so the woods take the same light as the houses' and the trees' shadows.
// One home: every per-circuit aerial land-colour knob (fields, crowns, roofs, gardens) goes in this file, called from
// Aerial() / Crowns() / Palette, so the circuits share one set (Monza, Silverstone, Spielberg threads, Dec 14).
using UnityEngine;

public static partial class RealWorld
{
    static byte[] prIdx; static Color[] prPal;    // roof prints: palette index per land texel (0: none), linear colours
    static ushort[] prDen; static int pdx, pdz;   // share of roof prints round a texel (half-resolution grid, 0..196)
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
        if (!sty.roofPrints && !sty.gardens && sty.fields == null && !sty.paddies && !sty.scrub) return false; // (woods: in the forest-floor pass)
        if (sty.roofPrints) RoofPrints();
        if (sty.printShade && prIdx != null) PrintShade(); // (Suzuka: the prints' shadows)
        if (sty.fields != null || sty.paddies) FieldDirs();
        return true;
    }
    static void AerialEnd() { prIdx = null; prPal = null; prDen = null; fdCos = fdSin = null; shN = 0; aFields = null; }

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
        Color l = Color.Lerp(aLeaf, aLeaf2, Smooth((nb - 0.4f) / 0.3f));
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
                // (the satellite photo: between the roofs about a third paving, a third garden trees, the rest small lawns,
                // hedges and vegetable plots; a bright lawn between the houses read as houses dropped in a field)
                Color lawn = aerGrass * (0.72f + 0.16f * n2);
                float pave = Smooth((u - 0.04f) / 0.22f) * Smooth((nf - 0.4f) / 0.22f);
                float tree = Smooth((nt - 0.42f) / 0.1f) * (1f - 0.5f * Smooth((u - 0.25f) / 0.3f));
                c = lawn; a = 85;
                if (pave > 0f) { c = Color.Lerp(c, aPave * (0.8f + 0.3f * nf), pave); if (pave > 0.5f) a = 0; }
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
        if (sty.fields != null && kind == 2 && id > 0 && fdCos != null)
        {
            // tramlines every ~16 m along the field
            float t = (x * fdCos[id - 1] + z * fdSin[id - 1]) * (1f / 16f);
            c *= 0.95f + 0.05f * Mathf.Cos(t * 6.2832f);
        }
        if (shN > 0 && PrintShare(i, j) > 0f && Shaded(i, j)) c *= 0.72f; // (Style.printShade; only near prints)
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
        if (sty.natLand) { grass = EnvTex.GroundMean(grass); dry = EnvTex.GroundMean(dry); }
        aerGrass = sty.natLand ? grass : Lin(env.grass);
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
}
