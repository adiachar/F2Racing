// RealWorldLandTexture.cs — the land colour map, painted in steps while the circuit loads. Part of RealWorld (partial class), moved out of RealWorld.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    static void Tables()
    {
        if (noiseTab != null) return;
        noiseTab = new float[256 * 256];
        for (int y = 0; y < 256; y++)
            for (int x = 0; x < 256; x++)
            {
                // tileable value noise, three octaves
                float s = 0, amp = 1, norm = 0; int c = 8;
                for (int o = 0; o < 3; o++)
                {
                    float fx = x / 256f * c, fy = y / 256f * c; int i = (int)fx, j = (int)fy; float a = fx - i, b = fy - j;
                    a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b);
                    int i1 = (i + 1) % c, j1 = (j + 1) % c;
                    s += amp * Mathf.Lerp(Mathf.Lerp(Hash(i + o * 977, j), Hash(i1 + o * 977, j), a), Mathf.Lerp(Hash(i + o * 977, j1), Hash(i1 + o * 977, j1), a), b);
                    norm += amp; amp *= 0.5f; c *= 2;
                }
                noiseTab[y * 256 + x] = s / norm;
            }
        toSrgb = new byte[1025];
        for (int i = 0; i <= 1024; i++) toSrgb[i] = (byte)Mathf.Clamp(Mathf.Pow(i / 1024f, 1f / 2.2f) * 255f + 0.5f, 0, 255);
    }
    static byte S(float lin) { int i = (int)(lin * 1024f); return toSrgb[i < 0 ? 0 : i > 1024 ? 1024 : i]; }

    // (Dec 19, loading lag) in pieces: the same work in the same order, a pause every ~30 ms of map rows and between its
    // stages (landSw stops over the pauses); the finished map goes to landNow
    static System.Collections.IEnumerator LandTextureSteps()
    {
        landSplit = ""; landSw.Restart(); var slice = System.Diagnostics.Stopwatch.StartNew();
        Tables();
        bool green = EnvTex.IsGreen(env.grass);
        Color grass = (green ? new Color(env.grass.r * 1.12f, env.grass.g * 1.08f, env.grass.b * 0.95f) : env.grass).linear;
        Color dry = env.dry.linear, soil = env.soil.linear;
        AerialGrass(ref grass, ref dry); // (RealWorldAerial.cs: natLand)
        Color dryK = new Color(dry.r / Mathf.Max(grass.r, 1e-3f), dry.g / Mathf.Max(grass.g, 1e-3f), dry.b / Mathf.Max(grass.b, 1e-3f));
        int na = D.aN; var pc = new Color[na + 1]; var pa = new byte[na + 1];
        pc[0] = grass; pa[0] = 85;
        for (int p = 0; p < na; p++) { Palette(D.aKind[p], p, grass, dry, soil, out pc[p + 1], out pa[p + 1]); }
        Color leafA = env.leaf.linear * (0.62f * EnvTex.ForestDark), leafB = env.leaf2.linear * (0.62f * EnvTex.ForestDark);
        Color litter = Color.Lerp(soil * 0.6f, C(0.34f, 0.25f, 0.15f).linear, 0.6f); // dead leaves (oak, hornbeam) on the soil
        var px = new Color32[lnx * lnz];
        float patch = Mathf.Clamp01(env.patch * 1.4f);
        // where no tree stands on the forest floor (deeper than the planted edge rows and the band cards, or past the trees'
        // reach) the woods are seen from above, across a valley: treetops (dark crowns, the crown detail of alpha 255), not
        // bare brown leaf litter (Greenwood's the uphill esses hill and Alpine Ring's slopes read as ploughed fields)
        float canFrom = BandAt + 8f;
        int unx = 0, unz = 0; float[] urb = sty.urban ? UrbanMap(out unx, out unz) : null;
        bool aer = AerialBegin(); // (RealWorldAerial.cs: roof prints, gardens, fields, woods; per circuit Style)
        LandLap("prep");
        landSw.Stop(); { WorldBuilder.LoadMark("RW"); yield return null; } landSw.Start(); slice.Restart();
        float[] wnear = sty.dunes ? WaterNear() : null;
        Vector2 sunM = Vector2.zero; float sunK = sty.dunes ? DuneSun(out sunM) : 0f; // (dune shrub clumps: lit / shaded along the sun)
        for (int j = 0; j < lnz; j++)
        {
            float z = rz0 + (j + 0.5f) * lcz; int nz1 = ((int)(z * 0.2f) & 255) << 8, nz2 = ((int)(z * 0.031f + 41f) & 255) << 8;
            float ez = Mathf.Min(z - rz0, rz1 - z);
            for (int i = 0; i < lnx; i++)
            {
                float x = rx0 + (i + 0.5f) * lcx; int k = j * lnx + i, id = lid[k];
                int kind = id == 0 ? 0 : D.aKind[id - 1];
                Color c = pc[id]; byte a = pa[id];
                if (kind == 7 && !street && Steep(x, z)) { kind = 0; c = grass; a = 85; }
                float n1 = noiseTab[nz1 + ((int)(x * 0.2f) & 255)], n2 = noiseTab[nz2 + ((int)(x * 0.031f + 97f) & 255)];
                // (pale gravel car parks, Texas: worn grass between the lanes in ~5 m patches, more of it on the far lots)
                if (kind == 7 && sty.paleLots) c = Color.Lerp(c, grass * 0.92f, 0.45f * Smooth((n1 - 0.42f) / 0.22f) * (0.6f + 0.4f * n2));
                // (and a pond's edge where its bed stays above the water, so no water is drawn there: a reed bed, not the
                // water's dark colour on dry ground, which read as a dark stair-stepped pit)
                if (sty.dunes && kind == 5 && !float.IsNaN(waterL[id - 1]) && Ground(x, z) > waterL[id - 1] + 0.05f)
                {
                    c = Color.Lerp(DuneReed.linear, DuneShrub.linear, Smooth((n1 - 0.35f) / 0.3f)) * (0.85f + 0.3f * n1);
                    a = 255; // (kind stays 5: none of the land passes below paints over it)
                }
                if (kind == 0 || kind == 3 || kind == 8 || kind == 10)
                {
                    // (mown lawns and verges, kinds 0 / 8: a third of the dry patching; real Parkside verges are evenly lush)
                    float t = Smooth((n2 - 0.55f) / 0.15f) * patch * (kind == 0 || kind == 8 ? 0.35f : 1f);
                    c = new Color(c.r * (1f + (dryK.r - 1f) * t), c.g * (1f + (dryK.g - 1f) * t), c.b * (1f + (dryK.b - 1f) * t));
                }
                // the forest floor (FloorMask: the mapped woods and the crowns planted near the track), blended in, never a
                // hard switch: dark, brown-green leaf litter with mossy patches (n1, ~5 m) and darker hollows
                float fm = gFloor != null ? Bilinear(gFloor, x, z) : (kind == 1 && Bilinear(gCan, x, z) > 0.3f ? 1f : 0f);
                if (fm > 0.01f && kind != 4 && kind != 5 && kind != 7 && kind != 11)
                {
                    float lit = Smooth((n1 - 0.38f) / 0.3f);
                    Color moss = Color.Lerp(leafA, leafB, env.tree2Share * n2) * 0.85f;
                    Color fl = Color.Lerp(moss, litter, 0.35f + 0.5f * lit) * (0.78f + 0.12f * n2);
                    float cw = 0f;
                    if (gEff != null)
                    {
                        float ef = Bilinear(gEff, x, z);
                        if (ef > 0f)
                        {
                            float pl = gPlant != null ? Mathf.Min(1f, Bilinear(gPlant, x, z)) : 1f; // (trees planted round here)
                            cw = Mathf.Max(Smooth((ef - canFrom) / 16f), Smooth(ef / 10f) * (1f - pl));
                        }
                    }
                    Color cr = sty.woods > 0f ? Crowns(x, z) * sty.woods : default; // (RealWorldAerial.cs)
                    if (sty.woods > 0f) fl = Color.Lerp(fl, cr * 0.8f, sty.floorCrowns);
                    if (cw > 0f) fl = Color.Lerp(fl, sty.woods > 0f ? cr : Color.Lerp(leafA, leafB, env.tree2Share * n2) * (1.0f + 0.22f * n1), cw);
                    c = Color.Lerp(c, fl, fm);
                    if (fm > 0.35f && a < 170) a = 170;
                    if (fm > 0.35f && cw > 0.5f) a = 255;
                }
                // under hedges, copses and bushes (Outfield): their shade and rough, uncut grass
                // (the dunes: the shrub's own crown, dark green with the crown detail, so from above each bush reads as a
                // round shrub and not as a thin dark card over bare grass)
                if ((lflag[k] & 4) != 0 && kind != 1 && sty.dunes) { c = Color.Lerp(c * 0.74f, Color.Lerp(leafA, leafB, n1) * 1.15f, 0.75f); a = 255; }
                else if ((lflag[k] & 4) != 0 && kind != 1) { c *= 0.74f; if (a < 170) a = 170; }
                // large lawns: slow lush / thin drift (~120 m) so a big field is never one flat tone
                else if (kind == 0 || kind == 8)
                {
                    float n3 = noiseTab[(((int)(z * 0.23f + 0.37f * x + 13f) & 255) << 8) + ((int)(x * 0.21f - 0.3f * z + 171f) & 255)]; // (~140 m blobs, rotated off n1)
                    float lush = (n3 - 0.5f) * 0.32f;
                    c = new Color(c.r * (1f - lush * 0.6f), c.g * (1f + lush * 0.25f), c.b * (1f - lush * 0.5f));
                    c *= 1f - 0.12f * Mathf.Abs(n3 - 0.5f);
                }
                // coastal dunes: marram grass (pale grey-green tussocks) with sand showing in the blowouts and on the crests
                if (sty.dunes && (kind == 0 || kind == 6 || kind == 10) && (lflag[k] & 7) == 0)
                {
                    float dw = gDune != null ? Mathf.Min(1f, Bilinear(gDune, x, z) * 1.4f) : gW != null ? Bilinear(gW, x, z) : 1f;
                    if (dw > 0.01f)
                    {
                        // (refs/sanddunes, from above: a mosaic of grey-green dune grass, dark green shrub in clumps, mossy
                        // hollows, and pale sand only in small blowouts and on the mapped sand. It was sand wherever the
                        // ~1 km noise n2 peaked: half the dune field one khaki-yellow plain)
                        float nb = noiseTab[(((int)(z * 0.9f - 0.21f * x + 11f) & 255) << 8) + ((int)(x * 0.9f + 0.27f * z + 53f) & 255)]; // (~35 m cells)
                        float sandy = kind == 6 ? 0.8f + 0.2f * n1 : Smooth((nb - DuneSandAt) / 0.07f) * 0.8f;
                        Color dc = Color.Lerp(DuneGrass.linear * (0.86f + 0.28f * n1), DuneSand.linear, sandy);
                        // grey moss and low heath in the hollows: a darker, browner green between the grass and the shrub
                        float moss = Smooth((0.42f - nb) / 0.1f) * (1f - sandy) * 0.55f;
                        dc = Color.Lerp(dc, DuneMoss.linear * (0.9f + 0.2f * n1), moss);
                        // sea buckthorn, privet and creeping willow: dark, dense shrub patches between the marram
                        // (the map's crown detail, alpha 255, gives them a bushy texture; no extra triangles). Their own finer
                        // noise (rotated, ~70 m cells with 35 / 18 m octaves) so they read as clumps of 20-60 m, not as whole
                        // hillsides (n2's cells are ~1 km); about a third of the dunes, as in the photos
                        float ns = noiseTab[(((int)(z * 0.45f + 0.3f * x + 71f) & 255) << 8) + ((int)(x * 0.45f - 0.25f * z + 29f) & 255)];
                        float scrub = Smooth((DuneShrubAt - ns) / 0.07f) * (1f - sandy);
                        dc = Color.Lerp(dc, DuneShrub.linear * (0.85f + 0.3f * n1), scrub * 0.92f);
                        // along the load's sun (as LandShadowPrint's tree and house shadows and Style.crownSun's crowns): a clump
                        // towards the sun and not here = its shadow on the grass or sand beside it; here and not towards
                        // the sun = the clump's sunlit side. One lookup at the shrubs' height, load time only
                        if (sunK > 0f)
                        {
                            float sd = DuneScrub(x + sunM.x * ShrubH, z + sunM.y * ShrubH) - scrub;
                            dc *= sd > 0f ? 1f - DuneShade * sunK * sd : 1f - DuneLit * sunK * sd;
                        }
                        c = Color.Lerp(c, dc, dw * 0.9f); if (a < 170) a = 170;
                        if (scrub * dw > 0.45f) a = 255;
                    }
                }
                // the dune lakes' banks (Sand Dunes): reed and willow scrub in a belt ~10 m wide round every pond, olive and
                // dark green in clumps, with the crown detail (was bare dune grass down to the water's edge)
                if (wnear != null && kind != 5 && (lflag[k] & 3) == 0)
                {
                    float wn = Bilinear(wnear, x, z);
                    if (wn > 0.03f)
                    {
                        float rb = Smooth((wn - 0.04f) / 0.22f) * Bilinear(gW, x, z);
                        Color reed = Color.Lerp(DuneReed.linear, DuneShrub.linear, Smooth((n1 - 0.35f) / 0.3f)) * (0.85f + 0.3f * n1);
                        c = Color.Lerp(c, reed, rb * 0.9f);
                        if (rb > 0.45f) a = 255; else if (rb > 0.1f && a < 170) a = 170;
                    }
                }
                // a dense city (Marina): the land between its buildings that the map leaves blank (or calls residential) is
                // streets, squares, courtyards and pavements, not dry grass (the aerial view read as an empty khaki plain
                // round the track). Paved where the blocks stand close (UrbanMap: footprint share round the texel), the
                // mapped parks and gardens stay green. Colour map only: nothing more is drawn
                bool paved = false;
                if (urb != null && (id == 0 || kind == 3 || kind == 6))
                {
                    // (and the first ~60 m off a street circuit: the town's streets and squares, whatever the map leaves out)
                    float u = Smooth((UrbanAt(urb, unx, unz, x, z) - 0.06f) / 0.1f);
                    if (street && u < 1f)
                    {
                        float nr = Smooth((60f - Dist(x, z)) / 25f);
                        if (nr > 0f)
                        {
                            // (not the steep banks: those stay maquis and garden terraces, below)
                            float sx = Ground(x + 4f, z) - Ground(x - 4f, z), sz2 = Ground(x, z + 4f) - Ground(x, z - 4f);
                            nr *= 1f - Smooth((Mathf.Sqrt(sx * sx + sz2 * sz2) * 0.125f - 0.2f) / 0.2f);
                            u = Mathf.Max(u, nr);
                        }
                    }
                    if (u > 0f)
                    {
                        // light limestone paving and pale concrete, asphalt lanes and darker worn patches (n1 ~5 m, n2 slow)
                        float pv = Smooth((n2 - 0.45f) / 0.2f);
                        // (grey, not beige: Adi, from above the warm stone read as yellow ground)
                        Color pc0 = Color.Lerp(C(0.42f, 0.42f, 0.43f).linear, C(0.60f, 0.60f, 0.59f).linear, pv) * (0.9f + 0.18f * n1);
                        c = Color.Lerp(c, pc0, u);
                        if (u > 0.5f) { a = 0; paved = true; }
                    }
                }
                // street circuits (Marina): steep unbuilt slopes are maquis (dark green scrub over pale limestone), not bare
                // beige ground: the banks over the track and the hills behind the town (load time only)
                if (street && (kind == 0 || sty.urban && (kind == 2 || kind == 6)) && !paved && (lflag[k] & 2) == 0) // (road margins too: the road meshes cover the road itself)
                {
                    float sx = Ground(x + 4f, z) - Ground(x - 4f, z), sz2 = Ground(x, z + 4f) - Ground(x, z - 4f);
                    float st = Smooth((Mathf.Sqrt(sx * sx + sz2 * sz2) * 0.125f - 0.28f) / 0.25f);
                    // (a dense city: its unbuilt, unpaved lots are gardens under umbrella pines and maquis, flat or not;
                    // the aerial photos show dark green between the blocks, never bare khaki ground)
                    if (sty.urban) st = Mathf.Max(st, 0.8f);
                    if (st > 0f)
                    {
                        // (patchy: ~40 % pale limestone shows between the scrub, and the scrub a dusty grey-green, not lawn)
                        float sc = sty.urban ? st * Smooth((0.6f * n1 + 0.4f * n2 - 0.18f) / 0.22f) // (clumps ~5-40 m, not km-wide blobs; mostly covered)
                                             : st * Smooth((0.35f * n1 + 0.65f * n2 - 0.42f) / 0.3f);
                        Color mq = Color.Lerp(leafA, leafB, n1) * (0.8f + 0.2f * n2);
                        float mg = (mq.r + mq.g + mq.b) * (1f / 3f);
                        mq = Color.Lerp(mq, new Color(mg, mg, mg), sty.urban ? 0.1f : 0.3f);
                        c = Color.Lerp(c, mq, sc * 0.8f);
                        if (sc > 0.4f && a < 170) a = 170;
                        if (sty.urban && sc > 0.6f) a = 255; // (crowns seen from above: the map's canopy detail)
                    }
                }
                if (aer) Aerial(k, i, j, x, z, kind, id, n1, n2, ref c, ref a);
                float bright = 0.9f + 0.2f * n1;
                float e = Mathf.Min(Mathf.Min(x - rx0, rx1 - x), ez);
                if (e < 150f) { float u = e / 150f; c = Color.Lerp(grass, c, u); if (u < 0.5f) a = 85; }
                px[k] = new Color32(S(c.r * bright), S(c.g * bright), S(c.b * bright), a);
            }
            if (slice.Elapsed.TotalMilliseconds > 30.0) { landSw.Stop(); { WorldBuilder.LoadMark("RW"); yield return null; } landSw.Start(); slice.Restart(); }
        }
        if (aer) AerialEnd();
        LandLap("texels");
        landSw.Stop(); { WorldBuilder.LoadMark("RW"); yield return null; } landSw.Start(); slice.Restart();
        SoftEdges(px, lnx, lnz);
        LandLap("soft");
        landSw.Stop(); { WorldBuilder.LoadMark("RW"); yield return null; } landSw.Start(); slice.Restart();
        // the sun shadows of the trees and buildings, offset and stretched along the sun, into the map (LandShadowPrint.cs;
        // load time only). Things painted into the map with no mesh hand theirs in before (LandShadowPrint.Crown / Block).
        if (LandShadowPrint.Begin(lnx, lnz, rx0, rz0, lcx, lcz, MeshY))
        {
            foreach (var kv in bufs) if (kv.Key % 8 == STree) foreach (var mb in kv.Value) LandShadowPrint.Cards(mb.v, mb.uv);
            if (farMB != null) LandShadowPrint.Strips(farMB.v, farMB.tri);
            for (int q = 0; q < selB.Count; q++)
            {
                int bi = selB[q], bo = D.bOff[bi], bn = D.bCnt[bi];
                float bh = BuildingHeight(bi, Mathf.Abs(PolyArea(D.bX, D.bZ, bo, bn)));
                float bm = D.bMinH[bi]; if (bm >= bh - 1f) bm = 0f;
                float bg = float.MaxValue; // (it stands on its lowest corner, as Building draws it)
                for (int k = 0; k < bn; k++) bg = Mathf.Min(bg, Ground(D.bX[bo + k], D.bZ[bo + k]));
                LandShadowPrint.Block(D.bX, D.bZ, bo, bn, bh, bm, bg);
            }
            LandShadowPrint.End(px);
        }
        landSw.Stop(); { WorldBuilder.LoadMark("RW"); yield return null; } landSw.Start(); slice.Restart();
        if (aer) AerialOverlay(px); // (crisp, after the blur: hedgerows, their trees, painted cars)
        if (bake) BakeShadows(px); // (map mode: the trees' shadows at the map's resolution, RealWorldAerial.cs)
        landSw.Stop(); { WorldBuilder.LoadMark("RW"); yield return null; } landSw.Start(); slice.Restart();
        var tex = new Texture2D(lnx, lnz, TextureFormat.RGBA32, true, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "RealLand" };
        tex.SetPixels32(px);
        // Every level: GPU-compressed (ETC2 / DXT5, 8 bits per texel instead of 32: 1280^2 = 2.2 MB instead of 8.7 MB, High's
        // 2048^2 = 5.6 MB instead of 22 MB, and a quarter of the texture bandwidth on every terrain pixel). The map is smooth
        // (~3 m per texel on Medium, ~2 m on High, multiplied by the detail texture), so the block coding does not show.
        // (High used to keep the exact RGBA32 map: gap list P3. Compress is load-time only, ~100 ms more at 2048^2.)
        if (SystemInfo.SupportsTextureFormat(TextureFormat.ETC2_RGBA8) || SystemInfo.SupportsTextureFormat(TextureFormat.DXT5)) { tex.Apply(true, false); tex.Compress(true); tex.Apply(false, true); }
        else tex.Apply(true, true);
        LandLap("upload");
        landNow = tex;
    }
    // load time: feather the land-use polygon edges (a [1 2 1] blur across and along, ~3-6 m) so a lawn of another tone
    // never shows as a hard-edged rectangle; colour only, and paved texels (alpha 0: roads, car parks) neither blur nor
    // bleed into the grass. The alpha (detail kind) stays exact.
    // (in place: across each row with the texel before kept aside, then down the map with two rows kept aside; the same
    // pixels as the old copy-and-back version without its second full map, 16 MB on High, that a WebGL heap never gives back)
    static void SoftEdges(Color32[] px, int nx, int nz)
    {
        for (int j = 0; j < nz; j++)
        {
            int w = j * nx; Color32 prev = default(Color32);
            for (int i = 0; i < nx; i++)
            {
                int k = w + i; var c = px[k]; var left = prev; prev = c;
                if (c.a == 0) continue;
                int r = c.r * 2, g = c.g * 2, b = c.b * 2, n = 2;
                if (i > 0 && left.a != 0) { r += left.r; g += left.g; b += left.b; n++; }
                if (i < nx - 1) { var q = px[k + 1]; if (q.a != 0) { r += q.r; g += q.g; b += q.b; n++; } }
                px[k] = new Color32((byte)((r + n / 2) / n), (byte)((g + n / 2) / n), (byte)((b + n / 2) / n), c.a);
            }
        }
        var up = new Color32[nx]; var cur = new Color32[nx];
        for (int j = 0; j < nz; j++)
        {
            int w = j * nx; System.Array.Copy(px, w, cur, 0, nx);
            for (int i = 0; i < nx; i++)
            {
                var c = cur[i];
                if (c.a == 0) continue;
                int k = w + i, r = c.r * 2, g = c.g * 2, b = c.b * 2, n = 2;
                if (j > 0) { var q = up[i]; if (q.a != 0) { r += q.r; g += q.g; b += q.b; n++; } }
                if (j < nz - 1) { var q = px[k + nx]; if (q.a != 0) { r += q.r; g += q.g; b += q.b; n++; } }
                px[k] = new Color32((byte)((r + n / 2) / n), (byte)((g + n / 2) / n), (byte)((b + n / 2) / n), c.a);
            }
            var t = up; up = cur; cur = t;
        }
    }
    // colour (linear albedo) and ground detail of a land-use polygon (alpha: 0 paved, 85 grass, 170 rough, 255 canopy)
    static void Palette(int kind, int p, Color grass, Color dry, Color soil, out Color c, out byte a)
    {
        float h = Hash(p, 501), k = 0.94f + 0.12f * Hash(p, 503);
        switch (kind)
        {
            case 0: c = grass; a = 85; break;
            case 1: // (Style.floorCrowns 1: crowns right up to the edge, so the polygon's own colour, which shows where the
                    // floor mask feathers out at the wood's edge, is the canopy too, not a brown rim)
                c = sty.woods > 0f && sty.floorCrowns >= 1f ? env.leaf.linear * (0.8f * sty.woods * EnvTex.ForestDark) : Color.Lerp(env.leaf.linear * (0.55f * EnvTex.ForestDark), soil, 0.35f); a = 170; break;
            case 2:
                if (sty.fields != null) { c = sty.fields[(int)(h * 7919f) % sty.fields.Length].linear; if (sty.natLand) c = EnvTex.GroundMean(c); a = 170; break; } // (Style.fields, RealWorldAerial.cs)
                c = h < 0.3f ? dry : h < 0.5f ? C(0.62f, 0.52f, 0.30f).linear : h < 0.7f ? C(0.40f, 0.31f, 0.22f).linear : h < 0.9f ? grass * 1.05f : C(0.55f, 0.55f, 0.36f).linear;
                a = 170; break;
            case 3: c = Color.Lerp(grass, C(0.46f, 0.45f, 0.43f).linear, 0.45f); a = 85; break;
            case 4: c = C(0.52f, 0.51f, 0.49f).linear; a = 0; break;
            case 5: c = C(0.12f, 0.17f, 0.18f).linear; a = 0; break;
            case 6: c = Color.Lerp(C(0.72f, 0.65f, 0.50f).linear, soil, 0.4f); a = 170; break;
            case 7: c = sty.paleLots ? C(0.55f, 0.55f, 0.53f).linear : C(0.36f, 0.36f, 0.37f).linear; a = 0; break;
            case 8: c = grass * 1.02f; a = 85; break; // (was 1.06: a lighter lawn rectangle between run-off and Armco)
            case 9: c = C(0.56f, 0.53f, 0.49f).linear; a = 170; break;
            case 10: c = C(0.30f, 0.36f, 0.22f).linear; a = 85; break;
            case 11: c = C(0.33f, 0.33f, 0.34f).linear; a = 0; break;
            default: c = grass; a = 85; break;
        }
        c = new Color(c.r * k, c.g * k, c.b * k, 1f);
    }
}
