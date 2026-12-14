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
using System.Collections.Generic;
using UnityEngine;

public static partial class RealWorld
{
    static byte[] prIdx; static Color[] prPal;    // roof prints: palette index per land texel (0: none), linear colours
    static ushort[] prDen; static int pdx, pdz;   // share of roof prints round a texel (half-resolution grid, 0..196)
    static float[] fdCos, fdSin;                  // per land-use polygon: the field's long side (tramlines)

    // before the colour map's texel loop; false when the circuit uses none of it
    static bool AerialBegin()
    {
        if (!sty.roofPrints && !sty.gardens && sty.fields == null && !CountryOn) return false; // (woods: in the forest-floor pass)
        if (sty.roofPrints) RoofPrints();
        if (sty.fields != null || sty.tram > 0f) FieldDirs();
        cOn = false; if (CountryOn) CountryPrep();
        return true;
    }
    static void AerialEnd() { prIdx = null; prPal = null; prDen = null; fdCos = fdSin = null; }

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
        if (sty.fields != null && kind == 2 && id > 0 && fdCos != null && sty.tram <= 0f)
        {
            // tramlines every ~16 m along the field
            float t = (x * fdCos[id - 1] + z * fdSin[id - 1]) * (1f / 16f);
            c *= 0.95f + 0.05f * Mathf.Cos(t * 6.2832f);
        }
        if (CountryOn) Country(k, x, z, kind, id, n1, n2, ref c, ref a); // (tram, mow, pasture, lawnRes, grass car parks)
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
        lnGrass = grass; lnDry = dry; // (the land's own grass and dry, for the countryside below)
    }

    // ================================================================ the countryside (Silverstone; Spa, Catalunya by knob)
    // What an afternoon aerial of English farmland shows and the flat land-use colours did not (refs/silverstone: the SkySat
    // top-down, the Grand Prix day aerial). Knobs on Style, each off by default:
    //  * tram: crisp tramlines every 24 m along the field's long side (the sprayer's wheel marks) and a headland round it
    //  * hedges: dark hedgerows one texel wide on the field / pasture / lane edges past the circuit (gaps and gateways), a
    //    tree on them every ~50 m, lit on its sun side, with its shadow on the field (after SoftEdges: crisp)
    //  * mow: the lawns near the track mown in ~7 m stripes along it
    //  * pasture: grass fields away from the circuit each in its own tone (lush, grazed, cut for hay)
    //  * paintCars: CarParks' own rows painted into the colour map, every car park to the fog (under the 3D cars near the
    //    track, alone past their 700 m reach and budget); lots over 15 ha are grass overflow fields
    //  * lawnRes: a "residential" polygon that holds the circuit (Silverstone, Spa: the circuit grounds) is mown lawn
    static bool CountryOn => sty.tram > 0f || sty.hedges > 0f || sty.mow > 0f || sty.pasture || sty.paintCars || sty.lawnRes;
    static bool cOn; static float[] cArea; static bool[] cLawn;         // per polygon (id); per texel the edge distance sits in lflag (Bnd)
    // texels to the nearest edge of the land-use polygon (0..7) in lflag's spare bits 16..64 while the colour map is drawn
    // (no 4 MB array of its own: on WebGL / IL2CPP a grown heap never shrinks); AerialOverlay clears them
    static int Bnd(int k) => (lflag[k] >> 4) & 7;
    static Vector2 sunXZ = new Vector2(-0.47f, -0.67f); static float shadowLen = 1.28f; // the scene's sun (AerialSun)
    static readonly List<Vector4> paintCars = new List<Vector4>();      // x, z, the car's axis x, z (CarParks)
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
    }

    static void CountryPrep()
    {
        int na = D.aN;
        cArea = new float[na + 1]; cLawn = new bool[na + 1];
        for (int p = 0; p < na; p++)
        {
            int o = D.aOff[p], n = D.aCnt[p]; if (n < 3) continue;
            cArea[p + 1] = Mathf.Abs(PolyArea(D.aX, D.aZ, o, n));
            // the circuit's own grounds: a residential polygon round any of the track's points
            if (sty.lawnRes && D.aKind[p] == 3)
                for (int q = 0; q < trk.N && !cLawn[p + 1]; q += 25)
                    if (InPoly(D.aX, D.aZ, o, n, (float)trk.pts[q].x, (float)trk.pts[q].y)) cLawn[p + 1] = true;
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
        if (sty.pasture && kind == 0 && id > 0 && d > 250f)
        {
            float h = Hash(id, 613), w = Smooth((d - 250f) / 200f) * (cArea[id] > 8000f ? 1f : 0.4f);
            Color tone = h < 0.3f ? new Color(0.9f, 0.97f, 0.92f) : h < 0.55f ? new Color(1.07f, 1.04f, 0.96f) : h < 0.75f ? new Color(1.02f, 0.97f, 0.9f) : new Color(0.96f, 1.02f, 0.94f);
            c = Color.Lerp(c, new Color(c.r * tone.r, c.g * tone.g, c.b * tone.b), w);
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
        for (int q = 0; q < paintCars.Count; q++)
        {
            // two texels a car (its nose and its tail), the colour mix of CarParks' 3D cars
            var pc = paintCars[q];
            float hsh = Hash((int)(pc.x * 3.1f), (int)(pc.y * 2.3f)), acc = 0f; int ci = CarPaintW.Length - 1;
            for (int m = 0; m < CarPaintW.Length; m++) { acc += CarPaintW[m]; if (hsh < acc) { ci = m; break; } }
            var col = PaintCarCols[Mathf.Min(ci, PaintCarCols.Length - 1)];
            for (int e = -1; e <= 1; e += 2)
            {
                int kk = Texel(pc.x + pc.z * 1.2f * e, pc.y + pc.w * 1.2f * e); if (kk < 0 || (lflag[kk] & 3) != 0) continue;
                var o = px[kk];
                // (40 %: a 2.8 m texel holds about half a car and the gap beside it; 75 % read as coarse confetti from the air,
                // and close up from a drone any more is a blur of colour)
                px[kk] = new Color32((byte)((o.r * 154 + col.r * 102) >> 8), (byte)((o.g * 154 + col.g * 102) >> 8), (byte)((o.b * 154 + col.b * 102) >> 8), o.a);
            }
        }
        paintCars.Clear(); cArea = null; cLawn = null;
        if (cOn) { for (int k = 0; k < lflag.Length; k++) lflag[k] &= 15; cOn = false; } // (Bnd's bits off: lflag as the rest of the load reads it)
    }
    static void Hedges(Color32[] px)
    {
        float tx = Mathf.Min(lcx, lcz);
        Color hl = env.leaf * 0.62f, tl = env.leaf * 0.8f; // (sRGB: the hedge darker than the trees over it)
        var trees = new List<Vector3>();
        // the hedge's own shadow (~2.5 m tall): the texel beside it away from the sun, darker
        float sl = 2.5f * shadowLen;
        int si = Mathf.RoundToInt(-sunXZ.x * Mathf.Max(sl, lcx) / lcx), sj = Mathf.RoundToInt(-sunXZ.y * Mathf.Max(sl, lcz) / lcz), so = sj * lnx + si;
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
            Disc(px, sc.x, sc.y, r * 1.05f, sunXZ, 1f + 0.5f * Mathf.Min(shadowLen, 2f), new Color32(0, 0, 0, 0), 0.62f, tx);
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
}
