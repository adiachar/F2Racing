// TracksideArt.cs — the procedural textures the trackside is drawn with (made once per circuit load, no files):
//  * Atlas (1024 x 512, 5 mip levels so regions never bleed into each other up close). The bottom-left 512 x 256 is the
//    old atlas (below) except that its two advertising blocks (y 128..255) now hold architecture detail: glass curtain
//    wall, steel truss, standing-seam roof, louvres, glass balustrade, vomitory, big screen, poured concrete, scaffold,
//    hazard stripes. The advertising boards moved to 16 boards of 256 x 64 (x 0..511 y 256..511 and x 512..1023
//    y 0..255) with smooth slanted lettering (VectorFont's stroke glyphs, antialiased) instead of 3 px blocks; x 512..1023 y 256..319 is the circuit's name sign.
//    x 512..1023 y 320..511: four grandstand name banners (512 x 32, invented names), the race-control sign and the
//    pit-lane floor lettering ("SPEED LIMIT 80", white paint on pit asphalt).
//    Old layout of the bottom-left block:
//      left half (x 0..255), as before:
//        y   0..63   64 flat colour swatches (16 x 4 cells of 16 px); flat-coloured parts point all their UVs at a cell centre
//        y  64..127  garage door | glass windows | tyre-wall tops | scuffed concrete (64 x 64 each)
//        y 128..255  eight 128 x 32 advertising boards with INVENTED names (no real teams, sponsors or car makers)
//      right half (x 256..511), surface detail so walls and barriers are not flat-coloured boxes:
//        y   0..63   precast concrete block (128 x 64: end joints, tie holes, rain streaks, splash dirt at the foot) |
//                    galvanised Armco rail (64 x 64: zinc mottling, rolled edges, splice bolts, grime low down) |
//                    conveyor belt red | white (32 x 64 each: bolt rows, overlap seam, tyre scuffs)
//        y  64..127  ribbed steel cladding (grandstands, garage backs) | composite wall panels (pit building) |
//                    a second, newer concrete block (128 x 64) so neighbouring blocks differ
//        y 128..255  eight more advertising boards (condensed lettering, a mark block on the left)
//    So every opaque trackside part still shares one material: one draw call.
//  * Crowd: 512 x 128, seated people (shirts, heads, caps, raised arms, flags, banners) in four bands, tiled along grandstand rows.
//  * Fence: chain-link diamonds and steel cables in alpha for the alpha-tested debris/catch fence; the mip levels keep
//    (nearly) the mesh's true coverage, which BakedCutout turns into a light veil in the distance (MSAA coverage).
//  * Grime: soft dark ground decals in four columns (base shadow, tyre mark, dirt, rubber smear).
//  Atlas alpha: 1 everywhere except glass (glazing, curtain-wall panes, balustrades, the dark-glass swatch), where it
//  is lower the more mirror-like the glass; Baked.shader's F2_GLASS (Medium / High) reflects the sky there.
using System.Collections.Generic;
using UnityEngine;
using static ProcNoise;

public static class TracksideArt
{
    public const int AS = 256, AW = 2048, AH = 512; // AS: the old 256 square part (swatches, regions, first ads)
    const int OW = 1024; // the original 1024 x 512 layout (x < OW); x 1024..2047: the photo-detailed barrier regions

    // ---------------------------------------------------------------- swatches
    public const int Concrete = 0, ConcreteDark = 1, PaintRed = 2, PaintWhite = 3, PaintYellow = 4, PaintBlue = 5, Steel = 6,
        PostDark = 7, TyreBlack = 8, GantryWhite = 9, GantryDark = 10, LampRed = 11, StandFrame = 12, RoofWhite = 13, RoofUnder = 14,
        SeatBlue = 15, SeatGrey = 16, BuildWhite = 17, BuildGrey = 18, GlassDark = 19, MarshalOrange = 20, PitAsphalt = 21,
        LineWhite = 22, BannerGreen = 23, Scaffold = 24, BeltRed = 25, BeltWhite = 26, BeltBlue = 27, LampYellow = 28,
        StripeRed = 29, StripeTeal = 30, StripeYellow = 31, StripeBlue = 32, SeatRed = 33, SeatGreen = 34, BannerBlue = 35,
        LampRedOff = 48, LampGreenOff = 49; // (36..47 lie under the run-off tile block: not swatches)

    static readonly Color32[] Swatch =
    {
        new Color32(170, 170, 162, 255), new Color32(118, 118, 113, 255), new Color32(196, 30, 32, 255), new Color32(236, 236, 230, 255),
        new Color32(228, 186, 30, 255), new Color32(32, 82, 176, 255), new Color32(186, 191, 197, 255), new Color32(68, 70, 74, 255),
        new Color32(24, 24, 26, 255), new Color32(226, 228, 231, 255), new Color32(24, 24, 27, 255), new Color32(255, 46, 30, 255),
        new Color32(168, 170, 168, 255), new Color32(232, 232, 236, 255), new Color32(104, 106, 112, 255), new Color32(34, 68, 148, 255),
        new Color32(138, 138, 143, 255), new Color32(236, 234, 226, 255), new Color32(158, 163, 168, 255), new Color32(38, 52, 66, 255),
        new Color32(238, 118, 22, 255), new Color32(82, 83, 87, 255), new Color32(240, 240, 238, 255), new Color32(22, 108, 60, 255),
        new Color32(58, 60, 64, 255), new Color32(204, 36, 34, 255), new Color32(232, 232, 230, 255), new Color32(34, 74, 168, 255),
        new Color32(255, 204, 44, 255), new Color32(178, 30, 40, 255), new Color32(20, 140, 140, 255), new Color32(236, 190, 30, 255),
        new Color32(30, 70, 160, 255), new Color32(170, 34, 38, 255), new Color32(30, 120, 64, 255), new Color32(28, 60, 130, 255),
        // 36..47: unused (the run-off tile block is drawn there)
        new Color32(128, 128, 128, 255), new Color32(128, 128, 128, 255), new Color32(128, 128, 128, 255), new Color32(128, 128, 128, 255),
        new Color32(128, 128, 128, 255), new Color32(128, 128, 128, 255), new Color32(128, 128, 128, 255), new Color32(128, 128, 128, 255),
        new Color32(128, 128, 128, 255), new Color32(128, 128, 128, 255), new Color32(128, 128, 128, 255), new Color32(128, 128, 128, 255),
        // 48, 49: the start lights' lamps switched off (dark red and dark green glass)
        new Color32(44, 9, 9, 255), new Color32(9, 32, 19, 255),
    };

    // UV rect (u0, v0, u1, v1) of a swatch: a single point at the cell centre
    public static Vector4 Sw(int s)
    {
        float u = ((s % 16) * 16 + 8) / (float)AW, v = ((s / 16) * 16 + 8) / (float)AH;
        return new Vector4(u, v, u, v);
    }
    static Vector4 Reg(int x, int y, int w, int h) => new Vector4((x + 1f) / AW, (y + 1f) / AH, (x + w - 1f) / AW, (y + h - 1f) / AH);
    public static readonly Vector4 Door = Reg(0, 64, 64, 64), Glass = Reg(64, 64, 64, 64);
    // surface detail regions (each is mapped whole onto one block / rail / panel, see Trackside.Pieces)
    public static readonly Vector4 Cladding = Reg(256, 64, 64, 64), PanelWall = Reg(320, 64, 64, 64);
    // photo wave 2 (Docs/ASSETS.md): the barrier regions at 4x the texels in x 1024..2047, each the original painted
    // region (bilinear x 4: joints, bolts, streaks, dirt as before) times a CC0 photo's fine structure (zinc spangle,
    // cast-concrete pores and trowel marks, worn rubber), so the barriers by the road stop reading as flat paint near
    // the car. The original 64 / 128 px regions stay painted in the left half (unused by the meshes now). The tyre tops
    // and the belts are no longer upscaled (BarrierArt paints them at full size; their sources stay unused, the tyre-top
    // one now holds BarrierArt's tyre-stack side), and the scuffed block is 256 x 128 (its top half: Tecpro).
    static readonly RectInt[] HrSrc = { new RectInt(256, 0, 128, 64), new RectInt(384, 64, 128, 64), new RectInt(384, 0, 64, 64), new RectInt(128, 64, 64, 64), new RectInt(448, 0, 32, 64), new RectInt(480, 0, 32, 64), new RectInt(192, 64, 64, 64) };
    static readonly RectInt[] HrDst = { new RectInt(1024, 0, 512, 256), new RectInt(1536, 0, 512, 256), new RectInt(1024, 256, 256, 256), new RectInt(1280, 256, 256, 256), new RectInt(1536, 256, 128, 256), new RectInt(1664, 256, 128, 256), new RectInt(1792, 256, 256, 128) };
    public static readonly Vector4 ConcreteBlock = Reg(1024, 0, 512, 256), ConcreteBlock2 = Reg(1536, 0, 512, 256), Armco = Reg(1024, 256, 256, 256),
        Scuff = Reg(1792, 256, 256, 128);
    // barrier regions painted at full size by BarrierArt (Tecpro modules, tyre-wall belts, tyre tops / sides). Belts: v
    // runs from the foot (v0) to the top (v1); the white one lies upside down in the atlas (v0 > v1), see BarrierArt.
    static Vector4 R(int[] a) => Reg(a[0], a[1], a[2], a[3]);
    public static readonly Vector4 TyreTops = R(BarrierArt.TyreTop), TyreSide = R(BarrierArt.TyreSide), BeltRedR = R(BarrierArt.BeltRed),
        BeltWhiteR = Flip(R(BarrierArt.BeltWhite));
    static Vector4 Flip(Vector4 r) => new Vector4(r.x, r.w, r.z, r.y);
    // a Tecpro module (variant 0 clean, 1 tyre-rubbed): its face (v 0..1 = 0..BarrierArt.TecFaceH m up) and its top (v 0..1
    // = front to back, BarrierArt.TopDepth m)
    public static Vector4 TecFace(bool red, int v) { var a = red ? BarrierArt.TecRed : BarrierArt.TecBlue; return Reg(a[0] + (v & 1) * 128, a[1], 128, 96); }
    public static Vector4 TecTop(bool red, int v) { var a = red ? BarrierArt.TecRed : BarrierArt.TecBlue; return Reg(a[0] + (v & 1) * 128, a[1] + 96, 128, 32); }
    // architecture detail (each mapped whole onto one bay / panel; see the pixel functions below)
    public static readonly Vector4 GlassWall = Reg(0, 128, 128, 128), Truss = Reg(128, 128, 128, 64), RoofSeam = Reg(128, 192, 64, 64),
        Louvre = Reg(192, 192, 64, 64), Balustrade = Reg(256, 128, 64, 64), Vomitory = Reg(320, 128, 64, 64), Screen = Reg(384, 128, 128, 64),
        ConcreteWall = Reg(256, 192, 128, 64), ScaffoldR = Reg(384, 192, 64, 64), Hazard = Reg(448, 192, 64, 64), NameSign = Reg(512, 256, 512, 64);
    // grandstand name banners (k 0..3), race control, pit-lane floor lettering
    public static Vector4 StandBanner(int k) { k = ((k % 4) + 4) % 4; return Reg(512, 320 + k * 32, 512, 32); }
    public static readonly Vector4 RaceControl = Reg(512, 448, 512, 32), PitText = Reg(512, 480, 512, 32);
    // run-off asphalt (Monza's asphalt run-offs, Trackside): one 32 x 16 tile of aggregate (4 m along x 2 m across, 8 px
    // per metre) that repeats seamlessly. The whole free swatch block (x 64..255, y 32..63) is filled with the same
    // periodic pattern, so the tile's edges and its mip levels only ever blend into more of itself: the UVs are exact
    // (no inset) and the quads join without a seam. Tone: a neutral mid grey like the road's (not the dark, blue-grey
    // pit swatch).
    public static readonly Vector4 RunOff = new Vector4(128f / AW, 40f / AH, 160f / AW, 56f / AH);
    static bool InRunOffBlock(int x, int y) => y >= 32 && y < 64 && x >= 64 && x < AS;
    static Color32 RunOffPixel(int x, int y)
    {
        int px = ((x % 32) + 32) % 32, py = ((y - 40) % 16 + 16) % 16;
        // coarse binder / aggregate drift: periodic value noise on 8 px cells (4 x 2 cells per tile), smoothly blended
        float fx = px / 8f, fy = py / 8f; int cx = (int)fx, cy = (int)fy; float tx = fx - cx, ty = fy - cy;
        tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
        float V(int a, int b) => Hash(((a % 4) + 4) % 4, ((b % 2) + 2) % 2, 71);
        float coarse = Mathf.Lerp(Mathf.Lerp(V(cx, cy), V(cx + 1, cy), tx), Mathf.Lerp(V(cx, cy + 1), V(cx + 1, cy + 1), tx), ty);
        float n = Hash(px, py, 72), n2 = Hash(px / 2, py / 2, 73);
        float k = 0.93f + 0.10f * coarse + 0.07f * (n - 0.5f) + 0.05f * (n2 - 0.5f);
        if (n > 0.93f) k += 0.16f;      // light stones
        else if (n < 0.06f) k -= 0.14f; // binder pits
        return Mul(new Color32(124, 123, 120, 255), k);
    }
    static readonly string[] StandNamesIt = { "TRIBUNA AURORA", "TRIBUNA DEL PARCO", "TRIBUNA VELOCE", "TRIBUNA SOLE" };
    // (Italian names at Monza only: elsewhere a "TRIBUNA" sign read as the wrong country)
    static readonly string[] StandNamesEn = { "AURORA STAND", "PARK STAND", "VELOCITY STAND", "SUNSET STAND" };
    static string[] StandNames = StandNamesIt;
    static readonly Color32[] StandBack = { new Color32(150, 22, 30, 255), new Color32(22, 40, 92, 255), new Color32(18, 92, 52, 255), new Color32(26, 26, 30, 255) };
    // x 512..1023, y 320..511 (lx 0..511, ly 0..191)
    static Color32 ExtraPixel(int lx, int ly)
    {
        int row = ly / 32, y = ly % 32;
        string txt; Color32 bg, fg;
        if (row < 4) { txt = StandNames[row]; bg = StandBack[row]; fg = new Color32(246, 244, 236, 255); }
        else if (row == 4) { txt = "RACE CONTROL"; bg = new Color32(34, 36, 40, 255); fg = new Color32(240, 240, 236, 255); }
        else { txt = "SPEED LIMIT 80"; bg = Swatch[PitAsphalt]; fg = new Color32(232, 232, 228, 255); }
        float cw = 3.2f, adv = 6f, x0 = (512f - txt.Length * adv * cw) * 0.5f + cw * 0.5f;
        float cov = TextCov(txt, lx, y, x0, 28f, cw, 3.4f, adv, 0f);
        var c = Mix(bg, fg, cov);
        if (row <= 4)
        {
            // banners: a thin white keyline and a darker hem top and bottom (the cloth's tensioned edge)
            if (y < 2 || y > 29) c = Mul(bg, 0.7f);
            else if (y < 3 || y > 28) c = Mix(c, fg, 0.6f);
            if (row < 4 && (lx < 3 || lx > 508)) c = Mul(c, 0.6f); // eyelets / frame
        }
        else c = Mul(c, 0.94f + 0.08f * Hash(lx / 2, y / 2, 611)); // painted on asphalt
        return c;
    }
    // braking distance boards (Trackside): "300", "200", "100" before the big stops, 42 x 64 px each in x 384..509, y 64..127.
    // That block is the painted source of ConcreteBlock2 (HrSrc[1]), only read while PhotoDetail upscales it into x 1536+,
    // so it is free once PhotoDetail is done and no mesh maps it.
    public static Vector4 BrakeBoard(int k) { k = Mathf.Clamp(k, 0, 2); return Reg(384 + k * 42, 64, 42, 64); }
    static readonly string[] BoardText = { "300", "200", "100" };
    static void BrakeBoards(Color32[] px)
    {
        var white = new Color32(240, 240, 236, 255); var ink = new Color32(18, 18, 20, 255); var red = new Color32(200, 30, 34, 255);
        for (int k = 0; k < 3; k++)
            for (int ly = 0; ly < 64; ly++)
                for (int lx = 0; lx < 42; lx++)
                {
                    Color32 c;
                    if (lx < 2 || lx > 39 || ly < 2 || ly > 61) c = ink;                  // the board's dark frame
                    else if (ly > 50) c = red;                                              // red header band
                    else
                    {
                        float cov = TextCov(BoardText[k], lx, ly, 4f, 45f, 2f, 4.6f, 6f, 0f);
                        c = Mix(white, ink, cov);
                    }
                    c = Mul(c, 0.95f + 0.06f * Hash(lx, ly, 401 + k)); // painted panel, a little weathered
                    px[(64 + ly) * AW + 384 + k * 42 + lx] = c;
                }
    }
    public const int AdCount = 16;
    public static Vector4 Ad(int k)
    {
        k = ((k % AdCount) + AdCount) % AdCount;
        return k < 8 ? Reg((k % 2) * 256, 256 + (k / 2) * 64, 256, 64) : Reg(512 + (k % 2) * 256, ((k - 8) / 2) * 64, 256, 64);
    }
    // part of a region: u from a to b, v from c to d (fractions of the region)
    public static Vector4 Sub(Vector4 r, float a, float b, float c, float d)
        => new Vector4(r.x + (r.z - r.x) * a, r.y + (r.w - r.y) * c, r.x + (r.z - r.x) * b, r.y + (r.w - r.y) * d);

    // ---------------------------------------------------------------- invented advertisers
    static readonly string[] AdNames = { "VORLEK", "ZANTRO", "QUELBA", "NIMRAX", "KAVBRO", "OBRANI", "TEMPIX", "HULGEN",
                                         "TORVEX", "VASKIN", "MORLEX", "SKYRAL", "FENRIQ", "CORVIK", "YALDEN", "TALVEN" };
    static readonly Color32[] AdBack = {
        new Color32(24, 64, 160, 255), new Color32(240, 196, 30, 255), new Color32(20, 120, 70, 255), new Color32(236, 112, 24, 255),
        new Color32(240, 240, 236, 255), new Color32(20, 20, 24, 255), new Color32(196, 28, 34, 255), new Color32(18, 128, 136, 255),
        new Color32(248, 248, 246, 255), new Color32(28, 28, 32, 255), new Color32(118, 22, 38, 255), new Color32(78, 38, 136, 255),
        new Color32(0, 146, 200, 255), new Color32(236, 236, 234, 255), new Color32(18, 62, 40, 255), new Color32(250, 198, 0, 255) };
    static readonly Color32[] AdText = {
        new Color32(250, 250, 250, 255), new Color32(20, 20, 24, 255), new Color32(250, 250, 250, 255), new Color32(250, 250, 250, 255),
        new Color32(196, 28, 34, 255), new Color32(244, 200, 40, 255), new Color32(250, 250, 250, 255), new Color32(250, 250, 250, 255),
        new Color32(22, 42, 112, 255), new Color32(124, 204, 58, 255), new Color32(250, 250, 250, 255), new Color32(250, 214, 50, 255),
        new Color32(250, 250, 250, 255), new Color32(206, 28, 40, 255), new Color32(240, 200, 60, 255), new Color32(20, 20, 24, 255) };
    // text coverage at pixel (lx, ly): letters cw x ch px per font cell (VectorFont: a 5 x 7 cell box), adv cells per letter, top of the letters at yTop
    // (v runs up), slant = px of lean per px of height
    static float TextCov(string txt, float lx, float ly, float x0, float yTop, float cw, float ch, float adv, float slant)
    {
        float ty = (yTop - ly) / ch; if (ty < -0.6f || ty > 7.6f) return 0f;
        float u = (lx - x0 - (ly - (yTop - 3.5f * ch)) * slant) / cw; if (u < -0.6f) return 0f;
        int ci = Mathf.FloorToInt((u + 0.5f) / adv); if (ci < 0 || ci >= txt.Length) return 0f;
        return VectorFont.Cov(txt[ci], u - ci * adv, ty, Mathf.Min(cw, ch)); // smooth stroke font (VectorFont.cs)
    }
    static Color32 Mix(Color32 a, Color32 b, float t) => new Color32(B(a.r + (b.r - a.r) * t), B(a.g + (b.g - a.g) * t), B(a.b + (b.b - a.b) * t), 255);

    // Hash, Noise: shared, byte-identical copies in ProcNoise.cs (using static ProcNoise)
    static byte B(float v) => (byte)Mathf.Clamp(v, 0, 255);
    static Color32 Mul(Color32 c, float k) => new Color32(B(c.r * k), B(c.g * k), B(c.b * k), c.a);

    // ---------------------------------------------------------------- atlas
    public static Texture2D Atlas(bool italian = true)
    {
        StandNames = italian ? StandNamesIt : StandNamesEn;
        var px = new Color32[AW * AH];
        for (int y = 0; y < AH; y++)
            for (int x = 0; x < OW; x++)
            {
                Color32 c;
                if (y >= 256)
                {
                    if (x < 512) c = AdPixel((x / 256) + ((y - 256) / 64) * 2, x % 256, (y - 256) % 64);
                    else if (y < 320) c = SignPixel(x - 512, y - 256);
                    else c = ExtraPixel(x - 512, y - 320);
                }
                else if (x >= 512) c = AdPixel(8 + ((x - 512) / 256) + (y / 64) * 2, (x - 512) % 256, y % 64);
                else if (y >= 128) c = ArchPixel(x, y - 128);
                else if (x >= AS) c = DetailPixel(x - AS, y);
                else if (InRunOffBlock(x, y)) c = RunOffPixel(x, y);
                else if (y < 64)
                {
                    int s = (y / 16) * 16 + x / 16;
                    c = s < Swatch.Length ? Swatch[s] : new Color32(128, 128, 128, 255);
                    if (s == GlassDark) c.a = 60; // glass (Baked F2_GLASS mirrors the sky in it)
                }
                else if (y < 128)
                {
                    int lx = x % 64, ly = y - 64, reg = x / 64;
                    float n = Hash(x, y, 5);
                    if (reg == 0)
                    {
                        // roller shutter: horizontal ribs, darker frame
                        bool frame = lx < 3 || lx > 60 || ly > 60;
                        float k = frame ? 0.5f : (ly % 4 == 0 ? 0.7f : 0.82f + 0.06f * n) * (ly > 50 ? 1f - 0.2f * (ly - 50) / 10f : 1f) * (ly < 8 ? 0.85f + 0.15f * ly / 8f : 1f); // (Dec 19: softer ribs, shade under the lintel, grime at the foot)
                        c = Mul(new Color32(196, 199, 204, 255), k);
                    }
                    else if (reg == 1)
                    {
                        // glazing: 2 x 2 panes with mullions, sky reflection brighter at the top
                        bool mull = lx % 32 < 2 || ly % 32 < 2;
                        float k = 0.75f + 0.5f * ly / 64f + 0.05f * n;
                        c = mull ? new Color32(60, 62, 66, 255) : Mul(new Color32(70, 98, 124, 70), k); // (alpha < 1: glass, Baked F2_GLASS)
                    }
                    else if (reg == 2)
                    {
                        // tyre tops seen from above: 4 x 4 rings, 16 px each
                        float cx = lx % 16 - 7.5f, cy = ly % 16 - 7.5f, r = Mathf.Sqrt(cx * cx + cy * cy);
                        float k = r < 3.2f ? 0.35f : r < 7.4f ? (r > 6.4f ? 1.25f : 0.85f + 0.1f * n) : 0.25f;
                        c = Mul(new Color32(40, 40, 42, 255), k);
                    }
                    else
                    {
                        // concrete with black rubber smears and scrapes low down (impact marks)
                        float k = 0.9f + 0.12f * n;
                        var bc = Mul(Swatch[Concrete], k);
                        float smear = Mathf.Clamp01(1.2f - ly / 30f) * (0.5f + 0.5f * Mathf.Sin(lx * 0.31f + Hash(lx / 9, 0, 7) * 6f));
                        if (Hash(lx, ly / 3, 9) > 0.86f && ly < 40) smear = Mathf.Max(smear, 0.8f);
                        c = Mul(bc, 1f - 0.75f * smear);
                    }
                }
                else c = new Color32(128, 128, 128, 255);
                px[y * AW + x] = c;
            }
        PhotoDetail(px);
        BrakeBoards(px); // after PhotoDetail: it paints over a source region PhotoDetail has already upscaled
        BarrierArt.Paint(px, AW); // Tecpro, belts, tyre tops / sides at full size (after PhotoDetail: the tyre side reuses a source)
        // aniso 8 + a slight negative mip bias (Docs/PERFORMANCE.md "Clarity"): boards and barriers line the track and are seen at grazing
        // angles, where 2x went to mush ~30 m out; the global setting is Enable on Medium/High (off on Low: no cost there)
        var t = new Texture2D(AW, AH, TextureFormat.RGBA32, 5, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8, mipMapBias = -0.25f };
        t.SetPixels32(px); t.Apply(true, true);
        return t;
    }

    // ---------------------------------------------------------------- photo detail (wave 2; CC0, Docs/ASSETS.md)
    // Resources/Textures: kerbconc (Poly Haven concrete_floor_worn_001), zinc (ambientCG Metal032), wallconc (Poly Haven
    // concrete_wall_008), corrugated / plaster (the building photos). Missing photo: the region is still upscaled, flat.
    static void PhotoDetail(Color32[] px)
    {
        var conc = EnvTex.LoadPhoto("kerbconc", true); var zinc = EnvTex.LoadPhoto("zinc", true);
        // tiles of the photo across x along each region: block 4 m (photo ~2 m), rail 4 m, belt / tyres / scuff ~2 m
        float[] pu = { 2f, 2f, 3f, 1f, 1f, 1f, 1f }, pv = { 0.5f, 0.5f, 0.75f, 1f, 2f, 2f, 1f }, ct = { 0.75f, 0.75f, 1.6f, 0.3f, 0.35f, 0.35f, 0.6f };
        for (int r = 0; r < HrSrc.Length; r++)
            if (r < 3 || r > 5) Upscale(px, HrSrc[r], HrDst[r], r == 2 ? zinc : conc, pu[r], pv[r], ct[r], r * 0.37f); // (3-5: BarrierArt)
        // regions kept at their size: in place, each texel the mean of 4 x 4 photo samples (no aliasing)
        InPlace(px, new RectInt(256, 192, 128, 64), EnvTex.LoadPhoto("wallconc", true), 2f, 0.5f, 0.8f);  // poured concrete wall
        InPlace(px, new RectInt(256, 64, 64, 64), EnvTex.LoadPhoto("corrugated", true), 1f, 1f, 0.5f);    // ribbed cladding
        InPlace(px, new RectInt(320, 64, 64, 64), EnvTex.LoadPhoto("plaster", true), 1f, 1f, 0.6f);        // wall panels
        foreach (var n in new[] { "kerbconc", "zinc", "wallconc", "corrugated", "plaster" }) EnvTex.ForgetPhoto(n);
    }
    static float Detail(EnvTex.Photo ph, float u, float v, float contrast) =>
        ph == null ? 1f : Mathf.Clamp(1f + contrast * (ph.L(u, v) - 1f), 0.55f, 1.5f);
    static void Upscale(Color32[] px, RectInt src, RectInt dst, EnvTex.Photo ph, float pu, float pv, float contrast, float off)
    {
        float sx = (float)src.width / dst.width, sy = (float)src.height / dst.height;
        FormulaSim.Par.For(0, dst.height, j =>
        {
            for (int i = 0; i < dst.width; i++)
            {
                // bilinear in the source region, clamped inside it (no bleeding from the neighbours)
                float fx = Mathf.Clamp((i + 0.5f) * sx - 0.5f, 0f, src.width - 1.001f), fy = Mathf.Clamp((j + 0.5f) * sy - 0.5f, 0f, src.height - 1.001f);
                int ix = (int)fx, iy = (int)fy; float tx = fx - ix, ty = fy - iy;
                int b = (src.y + iy) * AW + src.x + ix;
                Color32 c00 = px[b], c10 = px[b + 1], c01 = px[b + AW], c11 = px[b + AW + 1];
                float k = Detail(ph, off + (i + 0.5f) / dst.width * pu, off * 1.7f + (j + 0.5f) / dst.height * pv, contrast);
                float r = Mathf.Lerp(Mathf.Lerp(c00.r, c10.r, tx), Mathf.Lerp(c01.r, c11.r, tx), ty) * k;
                float g = Mathf.Lerp(Mathf.Lerp(c00.g, c10.g, tx), Mathf.Lerp(c01.g, c11.g, tx), ty) * k;
                float bl = Mathf.Lerp(Mathf.Lerp(c00.b, c10.b, tx), Mathf.Lerp(c01.b, c11.b, tx), ty) * k;
                float a = Mathf.Lerp(Mathf.Lerp(c00.a, c10.a, tx), Mathf.Lerp(c01.a, c11.a, tx), ty);
                px[(dst.y + j) * AW + dst.x + i] = new Color32(B(r), B(g), B(bl), B(a));
            }
        });
    }
    static void InPlace(Color32[] px, RectInt rc, EnvTex.Photo ph, float pu, float pv, float contrast)
    {
        if (ph == null) return;
        for (int j = 0; j < rc.height; j++) for (int i = 0; i < rc.width; i++)
        {
            float k = 0f;
            for (int q = 0; q < 16; q++) k += Detail(ph, (i + ((q & 3) + 0.5f) / 4f) / rc.width * pu, (j + ((q >> 2) + 0.5f) / 4f) / rc.height * pv, contrast);
            k /= 16f;
            int o = (rc.y + j) * AW + rc.x + i; var c = px[o];
            px[o] = new Color32(B(c.r * k), B(c.g * k), B(c.b * k), c.a);
        }
    }

    // one advertising board, 256 x 64 (~5.6 x 1.1 m): invented name in smooth slanted capitals with an invented mark;
    // a little road dirt along the foot and a darker edge
    static Color32 AdPixel(int k, int lx, int ly)
    {
        k = ((k % AdCount) + AdCount) % AdCount;
        var bg = AdBack[k]; var fg = AdText[k];
        float cov;
        if (k >= 8)
        {
            // second set: a block in the text colour with the mark (ring or chevron) cut out, condensed upright name
            if (lx >= 4 && lx <= 57)
            {
                float mx = (lx - 30.5f) * 0.5f, my = (ly - 31.5f) * 0.5f, r = Mathf.Sqrt(mx * mx + my * my);
                float mark = (k & 1) == 0 ? Mathf.Clamp01(1.75f - Mathf.Abs(r - 7.25f)) * 1f : Mathf.Clamp01(2.2f - Mathf.Abs(Mathf.Abs(my) * 0.9f - (mx + 4f))) * Mathf.Clamp01(9f - Mathf.Abs(my));
                cov = 1f - Mathf.Clamp01(mark * 2f);
            }
            else cov = TextCov(AdNames[k], lx, ly, 68f, 52f, 4.6f, 6f, 6.4f, 0f);
        }
        else
        {
            // first set: a slanted bar left of a slanted name
            float sx = lx - 8f - (ly - 10f) * 0.3f;
            float bar = Mathf.Clamp01(Mathf.Min(sx + 0.5f, 14.5f - sx)) * Mathf.Clamp01(Mathf.Min(ly - 9.5f, 53.5f - ly));
            cov = Mathf.Max(bar, TextCov(AdNames[k], lx, ly, 42f, 52f, 5.7f, 6f, 6.1f, 0.2f));
        }
        var c = Mix(bg, fg, cov);
        float sh = 0.96f + 0.06f * ly / 64f;
        sh *= 1f - 0.16f * Mathf.Clamp01(1f - ly / (5f + 5f * Noise(lx / 7f, 0f, 391 + k)));  // splash dirt at the foot
        if (ly < 2 || ly > 61 || lx < 1 || lx > 254) sh *= 0.7f;                               // frame
        return Mul(c, sh);
    }

    // the circuit's name on the pit building and the bridges, 512 x 64: dark blue capitals on white, tricolour line below
    // (Parkside: the circuit's own name, Adi Dec 18)
    static Color32 SignPixel(int lx, int ly)
    {
        var bg = new Color32(240, 240, 236, 255);
        if (ly < 7) bg = lx < 171 ? new Color32(30, 130, 70, 255) : lx < 342 ? new Color32(240, 240, 236, 255) : new Color32(196, 32, 38, 255);
        float cov = TextCov("PARKSIDE", lx, ly, 162f, 54f, 4f, 5.6f, 6f, 0f);
        var c = Mix(bg, new Color32(22, 40, 92, 255), cov);
        return ly > 61 || lx < 1 || lx > 510 ? Mul(c, 0.75f) : c;
    }

    // ---------------------------------------------------------------- architecture detail (x 0..511, y 128..255 of the atlas)
    // lx 0..511, ly 0..127
    static Color32 ArchPixel(int lx, int ly)
    {
        if (lx < 128) return GlassWallPixel(lx, ly);
        if (lx < 256)
        {
            if (ly < 64) return TrussPixel(lx - 128, ly);
            return lx < 192 ? RoofSeamPixel(lx - 128, ly - 64) : LouvrePixel(lx - 192, ly - 64);
        }
        if (ly < 64)
        {
            if (lx < 320) return BalustradePixel(lx - 256, ly);
            if (lx < 384) return VomitoryPixel(lx - 320, ly);
            return ScreenPixel(lx - 384, ly);
        }
        if (lx < 384) return ConcreteWallPixel(lx - 256, ly - 64);
        return lx < 448 ? ScaffoldPixel(lx - 384, ly - 64) : HazardPixel(lx - 448, ly - 64);
    }

    // glass curtain wall, one 8 m bay x one storey (128 x 128): four panes, aluminium mullions, a back-painted spandrel
    // at the floor, the sky and the tree line mirrored in the glass, a blind drawn here and there
    static Color32 GlassWallPixel(int lx, int ly)
    {
        int pane = lx / 32, ix = lx % 32;
        if (ix < 2 || ly == 22 || ly == 23 || ly > 125) return Mul(new Color32(168, 172, 176, 255), ix == 0 ? 0.8f : 1f);
        float n = Noise(lx / 46f + 3f, ly / 20f, 401), n2 = Noise(lx / 11f, ly / 9f, 402);
        if (ly < 22) return Mul(new Color32(58, 74, 88, 255), 0.9f + 0.12f * n2);                  // spandrel
        float t = (ly - 24f) / 102f;                                                              // 0 foot .. 1 head
        var sky = Mix(new Color32(92, 122, 150, 255), new Color32(168, 198, 222, 255), t);
        var c = Mix(sky, new Color32(236, 240, 244, 255), Mathf.Clamp01((n - 0.58f) * 3f) * (0.35f + 0.65f * t)); // clouds
        float trees = Mathf.Clamp01((0.34f + 0.16f * Noise(lx / 9f, 0f, 403) - t) * 9f);          // the tree line across the track
        c = Mix(c, new Color32(40, 60, 48, 255), trees * 0.85f);
        bool blind = Hash(pane, 7, 404) > 0.8f && t > 0.42f;
        if (blind) c = Mix(c, new Color32(206, 206, 198, 255), 0.75f);
        c.a = (byte)(blind ? 200 : 40); // glass: alpha < 1 (Baked F2_GLASS mirrors the real sky in it; a drawn blind less)
        return Mul(c, (0.95f + 0.06f * Hash(pane, 3, 405)) * (ix < 4 ? 0.82f : 1f));
    }

    // steel lattice girder (128 x 64) in front of the shade behind it: chords, posts every 32 px, alternating diagonals
    static Color32 TrussPixel(int lx, int ly)
    {
        int ix = lx % 32, bayNo = lx / 32;
        float dg = (bayNo & 1) == 0 ? ix - (ly - 8f) * (32f / 48f) : (31 - ix) - (ly - 8f) * (32f / 48f);
        bool steel = ly < 8 || ly > 55 || ix < 3 || Mathf.Abs(dg) < 2.2f;
        if (!steel) return Mul(new Color32(44, 47, 52, 255), 0.85f + 0.2f * ly / 64f);
        float k = 0.92f + 0.1f * Hash(lx, ly, 411);
        if (ly == 7 || ly == 56 || ix == 2) k *= 0.8f;
        return Mul(new Color32(206, 209, 212, 255), k);
    }

    // standing-seam metal roof (64 x 64, ~3 m): a seam every 8 px, faint streaks down the fall
    static Color32 RoofSeamPixel(int lx, int ly)
    {
        int r = lx % 8;
        float k = r == 0 ? 1.14f : r == 1 ? 0.78f : 0.97f + 0.05f * (Noise(lx / 3f, ly / 30f, 421) - 0.5f);
        k *= 0.96f + 0.08f * Noise(lx / 20f, ly / 20f, 422);
        return Tone(new Color32(178, 182, 186, 255), k, k, k * 1.01f);
    }

    // plant-room louvres in a frame (64 x 64)
    static Color32 LouvrePixel(int lx, int ly)
    {
        if (lx < 3 || lx > 60 || ly < 3 || ly > 60 || lx == 31 || lx == 32) return new Color32(150, 153, 156, 255);
        int r = ly % 5;
        return Mul(new Color32(142, 146, 150, 255), r == 0 ? 0.35f : r == 1 ? 0.6f : 0.9f + 0.03f * r);
    }

    // glass balustrade (64 x 64, ~2 m x 1.1 m): steel handrail, a post each end, clamps, greenish glass
    static Color32 BalustradePixel(int lx, int ly)
    {
        if (ly > 58) return new Color32(196, 200, 204, 255);
        if (lx < 2 || lx > 61) return new Color32(150, 154, 158, 255);
        if (ly < 3) return new Color32(120, 122, 126, 255);
        float t = ly / 58f;
        var c = Mix(new Color32(92, 124, 136, 255), new Color32(150, 186, 198, 255), t);
        c.a = 130; // glass, half mirror (Baked F2_GLASS)
        return Mul(c, 0.95f + 0.08f * Noise(lx / 14f, ly / 10f, 431));
    }

    // a vomitory in the stand's concrete (64 x 64, ~3 x 3 m): dark mouth, steps catching the light, centre handrail, a sign
    static Color32 VomitoryPixel(int lx, int ly)
    {
        float kc = 0.9f + 0.12f * (Noise(lx / 7f, ly / 7f, 441) - 0.5f);
        var conc = Mul(Swatch[Concrete], kc);
        if (ly >= 53 && ly <= 60 && lx >= 14 && lx <= 49) return ly >= 55 && ly <= 58 && lx >= 18 && lx <= 45 && (lx / 3) % 3 != 2 ? new Color32(236, 236, 232, 255) : new Color32(26, 70, 150, 255);
        if (lx < 10 || lx > 53 || ly > 49) return lx == 9 || lx == 54 || ly == 50 ? Mul(conc, 0.7f) : conc;
        if ((lx == 31 || lx == 32) && ly < 30) return new Color32(226, 186, 40, 255);
        float deep = ly / 50f;                                               // darker towards the head of the opening
        int step = ly % 6;
        float k = ly < 30 ? (step == 5 ? 0.75f : step == 4 ? 0.5f : 0.3f) * (1f - 0.7f * deep) : 0.1f;
        return Mul(Swatch[Concrete], Mathf.Max(0.07f, k));
    }

    // a big screen (128 x 64): bezel, a timing tower on the left, the "picture" (sky, trees, track, a red car) beside it
    static Color32 ScreenPixel(int lx, int ly)
    {
        if (lx < 3 || lx > 124 || ly < 3 || ly > 60) return new Color32(18, 18, 20, 255);
        Color32 c;
        if (lx < 34)
        {
            int row = (ly - 4) / 6, ry = (ly - 4) % 6;
            c = new Color32(16, 22, 44, 255);
            if (ry > 0 && ry < 5 && row < 9)
            {
                if (lx >= 5 && lx <= 7) c = AdBack[(row * 5 + 2) % AdBack.Length];
                else if (lx >= 10 && lx <= 21 && Hash(lx / 2, row, 451) > 0.3f) c = new Color32(230, 232, 236, 255);
                else if (lx >= 24 && lx <= 31 && Hash(lx / 2, row, 452) > 0.4f) c = row == 0 ? new Color32(180, 80, 220, 255) : new Color32(120, 220, 120, 255);
            }
        }
        else
        {
            float t = ly / 64f, hz = 0.52f + 0.06f * Noise(lx / 12f, 0f, 453);
            c = t > hz + 0.14f ? Mix(new Color32(120, 170, 230, 255), new Color32(70, 120, 210, 255), (t - hz) * 2f)
              : t > hz ? Mul(new Color32(44, 104, 52, 255), 0.8f + 0.4f * Noise(lx / 4f, ly / 4f, 454))
              : Mul(new Color32(98, 100, 106, 255), 0.85f + 0.2f * t);
            float cx = (lx - 82f) / 13f, cy = (ly - 24f) / 5f;
            if (cx * cx + cy * cy < 1f) c = cy < -0.45f ? new Color32(20, 20, 22, 255) : new Color32(214, 30, 34, 255);
            if (Mathf.Abs(ly - 12f - (lx - 34f) * 0.1f) < 1.2f && (lx / 6) % 2 == 0) c = new Color32(230, 230, 226, 255);
        }
        return Mul(c, (ly & 1) == 0 ? 1.12f : 0.98f); // LED rows
    }

    // poured concrete (128 x 64, ~6 x 3 m): board marks, pour lines, rain streaks from the top, green-brown damp at the foot
    static Color32 ConcreteWallPixel(int lx, int ly)
    {
        float k = 0.88f + 0.16f * (Noise(lx / 13f, ly / 8f, 461) - 0.5f) + 0.07f * (Noise(lx / 2.5f, ly / 2.5f, 462) - 0.5f) + 0.04f * (Hash(lx, ly, 463) - 0.5f);
        if (ly % 21 == 0) k *= 0.9f;
        if (lx % 64 == 0) k *= 0.86f;
        float streak = Mathf.Clamp01((Noise(lx / 2.2f, ly / 50f, 464) - 0.5f) * 3.5f) * Mathf.Clamp01(ly / 64f + 0.1f);
        k *= 1f - 0.22f * streak;
        float foot = Mathf.Clamp01(1f - ly / (7f + 9f * Noise(lx / 6f, 0f, 465)));
        var c = Tone(Swatch[Concrete], k, k, k * 0.98f);
        return Tone(c, 1f - 0.42f * foot, 1f - 0.34f * foot, 1f - 0.5f * foot);
    }

    // scaffold tower face (64 x 64, ~2 x 2 m) wrapped in dark mesh: standards, ledgers, a brace
    static Color32 ScaffoldPixel(int lx, int ly)
    {
        bool tube = lx < 3 || lx > 60 || lx == 31 || lx == 32 || ly % 32 < 2 || Mathf.Abs((lx % 64) - (ly % 64)) < 2;
        if (tube) return Mul(new Color32(176, 180, 184, 255), 0.85f + 0.2f * Hash(lx, ly, 471));
        return Mul(new Color32(38, 42, 46, 255), ((lx + ly) & 1) == 0 ? 1.25f : 0.85f);
    }

    // yellow / black hazard chevrons (64 x 64)
    static Color32 HazardPixel(int lx, int ly)
    {
        bool y = ((lx + ly) / 8) % 2 == 0;
        float k = 0.92f + 0.1f * Noise(lx / 5f, ly / 5f, 481);
        return Mul(y ? new Color32(236, 190, 24, 255) : new Color32(26, 26, 28, 255), k);
    }

    // ---------------------------------------------------------------- surface detail (right half of the atlas)
    static Color32 Tone(Color32 c, float r, float g, float b) => new Color32(B(c.r * r), B(c.g * g), B(c.b * b), 255);

    // x 0..255, y 0..255 within the right half
    static Color32 DetailPixel(int x, int y)
    {
        if (y < 64)
        {
            if (x < 128) return ConcretePixel(x, y, 0);
            if (x < 192) return ArmcoPixel(x - 128, y);
            return BeltPixel((x - 192) % 32, y, x < 224);
        }
        if (y < 128)
        {
            if (x < 64) return CladPixel(x, y - 64);
            if (x < 128) return PanelPixel(x - 64, y - 64);
            return ConcretePixel(x - 128, y - 64, 1);
        }
        return new Color32(128, 128, 128, 255);
    }

    // one precast concrete block, 128 x 64 (~4 m x 1 m); v = 0 at the foot
    static Color32 ConcretePixel(int lx, int ly, int variant)
    {
        int sd = 300 + variant * 40;
        float k = 0.9f + 0.14f * (Noise(lx / 9f, ly / 6f, sd) - 0.5f) + 0.08f * (Noise(lx / 3f, ly / 2f, sd + 1) - 0.5f) + 0.05f * (Hash(lx, ly, sd + 2) - 0.5f);
        if (variant == 1) k += 0.05f;                                                   // the newer block is a little paler
        // rain streaks running down from the top, stronger near it
        float streak = Mathf.Clamp01((Noise(lx / 2.5f, ly / 40f, sd + 3) - 0.55f) * 4f) * Mathf.Clamp01(ly / 64f + 0.15f);
        k *= 1f - (variant == 1 ? 0.10f : 0.18f) * streak;
        // splash dirt at the foot, ragged
        float foot = Mathf.Clamp01(1f - ly / (9f + 6f * Noise(lx / 4f, 0, sd + 4)));
        // pour line and tie holes
        if (ly == 33) k *= 0.93f;
        float hx = Mathf.Min(Mathf.Abs(lx - 32f), Mathf.Abs(lx - 96f)), hy = Mathf.Min(Mathf.Abs(ly - 20f), Mathf.Abs(ly - 46f));
        if (hx * hx + hy * hy < 2.3f) k *= 0.6f;
        // block ends: a dark gap and a chamfered, lighter arris
        if (lx < 2 || lx > 125) k *= 0.5f; else if (lx < 4 || lx > 123) k *= 1.1f;
        var c = Tone(Swatch[Concrete], k, k, k * 0.99f);
        return Tone(c, 1f - 0.35f * foot, 1f - 0.38f * foot, 1f - 0.45f * foot);
    }

    // a galvanised W-beam rail section, 64 x 64 (~4 m); v 0..0.5 the lower face, 0.5..1 the upper face
    static Color32 ArmcoPixel(int lx, int ly)
    {
        float k = 0.88f + 0.16f * (Noise(lx / 3f, ly / 3f, 351) - 0.5f) + 0.06f * (Hash(lx, ly, 352) - 0.5f); // zinc spangle
        if (ly < 2 || ly > 61) k *= 1.12f;                 // rolled edges catch the light
        else if (ly == 31 || ly == 32) k *= 0.82f;         // the fold of the W
        // splice bolts at both ends and the post bolt in the middle
        foreach (float bx in new[] { 3.5f, 60.5f, 31.5f })
            foreach (float by in new[] { 16f, 47f })
            {
                if (bx == 31.5f && by == 47f) continue;
                float dx = lx - bx, dy = ly - by, d = dx * dx + dy * dy;
                if (d < 1.6f) k *= 0.45f; else if (d < 3.2f) k *= 1.15f;
            }
        if (lx < 1 || lx > 62) k *= 0.6f;                  // overlap of the next rail
        // road grime and a few rust-brown runs on the lower face
        float g = Mathf.Clamp01(1f - ly / 18f) * (0.5f + 0.5f * Noise(lx / 5f, 0, 353));
        float rust = Mathf.Clamp01((Noise(lx / 1.5f, ly / 20f, 354) - 0.78f) * 5f) * Mathf.Clamp01(1f - ly / 40f);
        var c = Tone(Swatch[Steel], k, k, k);
        return Tone(c, 1f - 0.3f * g - 0.1f * rust, 1f - 0.32f * g - 0.2f * rust, 1f - 0.34f * g - 0.32f * rust);
    }

    // tyre-wall conveyor belt, 32 x 64 (one ~2.4 m piece): bolt rows, an overlap seam, black tyre scuffs
    static Color32 BeltPixel(int lx, int ly, bool red)
    {
        var bc = red ? Swatch[BeltRed] : Swatch[BeltWhite];
        float k = 0.93f + 0.08f * (Noise(lx / 4f, ly / 4f, 361 + (red ? 0 : 7)) - 0.5f);
        if (ly < 2 || ly > 61) k *= 0.72f;
        if (lx < 2) k *= 0.6f;                                                     // overlap seam
        foreach (float by in new[] { 9f, 33f, 55f })
            for (int b = 0; b < 4; b++)
            {
                float dx = lx - (4f + b * 8f), dy = ly - by, d = dx * dx + dy * dy;
                if (d < 1.3f) { var bolt = new Color32(70, 72, 76, 255); return Tone(bolt, 1f, 1f, 1f); }
                if (d < 2.6f) k *= 0.8f;
            }
        float scuff = Mathf.Clamp01((Noise(lx / 5f, ly / 3f, 365 + (red ? 0 : 3)) - 0.62f) * 3f) * Mathf.Clamp01(1.2f - ly / 40f);
        k *= 1f - 0.55f * scuff;
        return Tone(bc, k, k, k);
    }

    // ribbed steel cladding, 64 x 64: a rib every 8 px (~0.5 m), weathered low down
    static Color32 CladPixel(int lx, int ly)
    {
        int r = lx % 8;
        float k = r == 0 ? 0.70f : r == 1 ? 0.86f : r == 4 ? 1.10f : r == 5 ? 1.04f : 0.97f;
        k *= 0.95f + 0.08f * (Noise(lx / 6f, ly / 10f, 371) - 0.5f);
        k *= 1f - 0.15f * Mathf.Clamp01(1f - ly / 10f);
        if (ly > 61) k *= 0.8f;                                  // flashing at the top
        return Tone(new Color32(168, 170, 168, 255), k, k, k * 1.01f);
    }

    // composite wall panels, 64 x 64: two panels each way with joints, a slight tone per panel, fixings
    static Color32 PanelPixel(int lx, int ly)
    {
        int px = lx / 32, py = ly / 32, ix = lx % 32, iy = ly % 32;
        float k = 0.97f + 0.05f * Hash(px, py, 381) + 0.03f * (Noise(lx / 8f, ly / 8f, 382) - 0.5f);
        if (ix == 0 || iy == 0) k *= 0.72f; else if (ix == 1 || iy == 1) k *= 1.04f;
        if ((ix == 3 || ix == 29) && (iy == 3 || iy == 29)) k *= 0.7f;
        k *= 1f - 0.12f * Mathf.Clamp01(1f - ly / 8f);
        return Tone(Swatch[BuildWhite], k, k, k);
    }

    // ---------------------------------------------------------------- crowd: 32 seats x 4 bands, 1024 x 256 (wave 2: twice the
    // texels of the old 512 x 128; the same layout, so Baked F2_CROWD and the stand UVs are unchanged)
    // band 0 mixed fans, band 1 mostly red (Ferrari), band 2 mixed and thinner, band 3 sparse. Seated people: shoulders,
    // head, hair or cap, sometimes both arms up, a flag pole, and now and then a banner across four seats. Shapes are
    // drawn in the old 16 x 32 seat units as floats, so edges are twice as fine; an empty seat is a moulded plastic shell
    // (a lit rounded back rim, the shaded seat pan, a dark gap under the back). Only mid-sized contrasts.
    static float Cov(float d, float w) => Mathf.Clamp01(0.5f - d / w); // signed distance (seat units) -> coverage, w wide
    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
    static Color32 Over(Color32 a, Color32 b, float t) { if (t <= 0f) return a; if (t >= 1f) return b; return new Color32(B(a.r + (b.r - a.r) * t), B(a.g + (b.g - a.g) * t), B(a.b + (b.b - a.b) * t), 255); }
    // Resources/Textures/crowd_people: PNG RGBA 1024 x 128, two rows of 32 x 64 cells (top: arms down, bottom: arms up);
    // null (painted people) if missing or NoPackCrowd
    const int PCW = 32, PCH = 64, PPW = 1024;
    public static bool NoPackCrowd;
    static Color32[] CrowdPeople(out int nDown, out int nUp)
    {
        nDown = nUp = 0;
        if (NoPackCrowd) return null;
        var ta = Resources.Load<TextAsset>("Textures/crowd_people");
        if (ta == null) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        Color32[] px = null;
        if (ImageConversion.LoadImage(t, ta.bytes, false) && t.width == PPW && t.height == 2 * PCH) px = t.GetPixels32();
        Object.Destroy(t); Resources.UnloadAsset(ta);
        if (px == null) return null;
        // count the filled cells per row (a cell with any opaque texel)
        for (int r = 0; r < 2; r++)
            for (int k = 0; k < PPW / PCW; k++)
            {
                bool any = false; int y0 = (r == 0 ? PCH : 0);
                for (int y = y0; y < y0 + PCH && !any; y += 2) for (int x = k * PCW; x < (k + 1) * PCW; x += 2) if (px[y * PPW + x].a > 128) { any = true; break; }
                if (!any) break;
                if (r == 0) nDown++; else nUp++;
            }
        return nDown > 0 ? px : null;
    }
    public static Texture2D Crowd()
    {
        const int S = 2, W = 512 * S, H = 128 * S, CW = 16 * S, CH = 32 * S;
        const float px1 = 1f / S; // one texel in seat units (the antialiasing width)
        Color32[] shirts = {
            new Color32(230, 40, 40, 255), new Color32(245, 245, 245, 255), new Color32(30, 30, 34, 255), new Color32(240, 130, 20, 255),
            new Color32(250, 210, 40, 255), new Color32(40, 90, 200, 255), new Color32(30, 140, 70, 255), new Color32(120, 120, 128, 255),
            new Color32(200, 60, 140, 255), new Color32(90, 170, 220, 255), new Color32(150, 20, 30, 255), new Color32(60, 40, 90, 255) };
        Color32[] reds = { new Color32(225, 30, 35, 255), new Color32(190, 20, 30, 255), new Color32(240, 70, 60, 255) };
        Color32[] skin = { new Color32(236, 196, 160, 255), new Color32(214, 164, 124, 255), new Color32(168, 116, 80, 255), new Color32(110, 74, 50, 255), new Color32(80, 54, 40, 255) };
        Color32[] hair = { new Color32(30, 24, 20, 255), new Color32(70, 46, 28, 255), new Color32(150, 110, 60, 255), new Color32(210, 190, 140, 255), new Color32(120, 120, 120, 255) };
        float[] fill = { 0.97f, 0.97f, 0.94f, 0.72f }; // Adi (Dec 19, RR3): full stands (was 0.9, 0.9, 0.82, 0.55)
        var px = new Color32[W * H];
        int nDown, nUp; var ppl = CrowdPeople(out nDown, out nUp);
        FormulaSim.Par.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                int band = y / CH, seat = x / CW;
                float lx = (x % CW + 0.5f) * px1, ly = (y % CH + 0.5f) * px1; // seat units: 0..16 across, 0..32 up
                int ily = (int)ly;
                // the empty seat, neutral light grey (Baked F2_CROWD colours it per seat block where alpha is 1): a moulded
                // shell, its back rounded (lit at the rim, shaded towards the sides), the dark gap under the back
                Color32 seatCol = ppl != null && fill[band] > 0.9f ? new Color32(150, 150, 154, 255) : new Color32(206, 206, 210, 255); // (Dec 19, Adi: full stands) the seat backs between people in shade, so the people read first
                float sideD = Mathf.Abs(lx - 8f) / 6.5f;                                   // 0 centre .. 1 shell edge
                float shell = 0.86f + 0.14f * (1f - sideD * sideD) + 0.08f * Cov(Mathf.Abs(ly - 12.5f) - 0.6f, px1); // lit rim
                if (ly < 9f) shell *= 0.82f + 0.03f * ly;                                 // the pan, under the back's shade
                float edge = Cov(Mathf.Abs(lx - 8f) - 6.5f, px1);                         // between seats: the shell's edge
                Color32 c = Mul(seatCol, Mathf.Lerp(0.8f, shell, edge));
                c = Over(c, Mul(seatCol, 0.45f), Cov(ly - 4f, px1));                      // dark gap at the foot
                bool person = false;
                if (ppl != null)
                {
                    // Adi (Dec 20: the seated fans looked like flat pasted photos): the seat back ends at ~0.66 m with
                    // rounded corners, below the shoulders, so each fan sits in a seat; above it the dark space towards
                    // the row behind (untinted, alpha 0), so the edge of the row in front blends into shadow, not a shelf
                    float ex = Mathf.Max(0f, Mathf.Abs(lx - 8f) - 4.5f), gap = Cov(21f - ex * ex * 0.35f - ly, px1);
                    if (gap > 0f) { c = Over(c, Mul(new Color32(124, 122, 128, 255), 0.8f + 0.2f * Smooth(21f, 32f, ly)), gap); person = gap > 0.5f; }
                }
                if (ppl != null && Hash(seat, band, 21) < fill[band])
                {
                    // photo people (Adi's asset pack: Rocketbox renders, Tools/Photo/pack_crowd.py): one 32 x 64 sprite per
                    // seat, arms up now and then (more in the red band); the seat shows around it
                    bool up = nUp > 0 && Hash(seat, band, 30) < (band == 1 ? 0.22f : 0.12f);
                    int n = up ? nUp : nDown, k = (int)(Hash(seat, band, 22) * n) % n;
                    // (Dec 20) each fan a little off the seat's centre and slouched by up to 3 texels, so the rows are
                    // no grid; lit from above: the lower body in the shade of the row in front (x0.86 at the lap, x1.06 at the head)
                    int jx = (int)(Hash(seat, band, 33) * 5f) - 2, jy = (int)(Hash(seat, band, 34) * 4f);
                    float shadeP = 0.86f + 0.2f * Smooth(13f, 23f, ly);
                    int sxl = x % CW - jx, syl = y % CH + jy;
                    bool inCell = sxl >= 0 && sxl < CW && syl < CH;
                    int sx = k * PCW + (inCell ? sxl : 0), sy = (up ? 0 : PCH) + (inCell ? syl : 0); // PNG rows bottom-up: the top row (arms down) is y 64..127
                    if (CW == PCW && CH == PCH)
                    {
                        var sp = ppl[sy * PPW + sx];
                        float al = inCell ? sp.a / 255f : 0f;
                        // Adi (Dec 19, RR3: full stands, not empty seats): a second person between each two seats, a
                        // little lower and in the shade (the row behind), drawn first, so the seat backs between people
                        // are covered too
                        {
                            int xs2 = x + CW / 2, seat2 = xs2 / CW, sy2 = y % CH + 6 + (int)(Hash(seat2, band, 34) * 4f);
                            if (sy2 < CH && Hash(seat2, band, 32) < fill[band])
                            {
                                int k2 = (int)(Hash(seat2, band, 31) * nDown) % nDown;
                                var s2 = ppl[(PCH + sy2) * PPW + k2 * PCW + xs2 % CW];
                                float a2 = s2.a / 255f;
                                if (a2 > 0f) { c = Over(c, Mul(new Color32(s2.r, s2.g, s2.b, 255), 0.9f * shadeP), a2); person |= a2 > 0.5f; }
                            }
                        }
                        if (al > 0f) { c = Over(c, Mul(new Color32(sp.r, sp.g, sp.b, 255), shadeP), al); person |= al > 0.5f; }
                    }
                }
                else if (Hash(seat, band, 21) < fill[band])
                {
                    bool redBand = band == 1;
                    Color32 sh = (redBand ? Hash(seat, band, 40) < 0.7f : Hash(seat, band, 40) < 0.16f)
                        ? reds[(int)(Hash(seat, band, 41) * 3f) % 3]
                        : shirts[(int)(Hash(seat, band, 22) * shirts.Length) % shirts.Length];
                    Color32 sk = skin[(int)(Hash(seat, band, 23) * skin.Length) % skin.Length];
                    Color32 hr = hair[(int)(Hash(seat, band, 27) * hair.Length) % hair.Length];
                    int dx = (int)(Hash(seat, band, 24) * 3f) - 1;                        // lean -1, 0, +1
                    float cx = 8 + dx + 0.5f, hy = 21 + (int)(Hash(seat, band, 28) * 3f) + 0.5f; // head centre
                    bool cap = Hash(seat, band, 29) < (redBand ? 0.35f : 0.14f), arms = Hash(seat, band, 30) < 0.09f;
                    float sw = 0.88f + 0.22f * Hash(x / 2, y / 3, 25);
                    // torso with rounded shoulders, folds (lighter / darker vertical shading) and a shaded belly
                    float half = ly >= 15f ? 5f - (ly - 14f) * 0.5f : 5.5f;
                    float torso = Cov(Mathf.Abs(lx - cx) - half, px1) * Cov(4f - ly, px1) * Cov(ly - 18f, px1);
                    float fold = 0.94f + 0.1f * (lx > cx ? 1f : 0f) - 0.06f * Mathf.Abs(lx - cx) / 5.5f;
                    var tc = Mul(sh, sw * fold * (ly < 7f ? 0.7f : 1f));
                    if (torso > 0f) { c = Over(c, tc, torso); person |= torso > 0.5f; }
                    // arms up: two skin columns beside the head
                    if (arms && ly >= 14f && ly <= 30f)
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float ax = cx + 5f * side, ac = Cov(Mathf.Abs(lx - ax) - 0.6f, px1);
                            if (ac > 0f && ax > 0.5f && ax < 15.5f) { c = Over(c, sk, ac); person |= ac > 0.5f; }
                        }
                    // head (round, a lit side), hair or cap
                    float dxh = lx - cx, dyh = (ly - hy) * 0.9f, hd = Mathf.Sqrt(dxh * dxh + dyh * dyh);
                    float headC = Cov(hd - 3.24f, px1);
                    if (headC > 0f)
                    {
                        Color32 hc = ly > hy + 1.5f && !cap ? hr : Mul(sk, 0.92f + 0.12f * Mathf.Clamp(dxh / 3f, -1f, 1f));
                        c = Over(c, hc, headC); person |= headC > 0.5f;
                    }
                    if (cap) { float capC = Cov(Mathf.Abs(ly - (hy + 2.5f)) - 1f, px1) * Cov(Mathf.Abs(lx - cx) - 4.5f, px1); if (capC > 0f) { c = Over(c, Mul(sh, 1.1f), capC); person = true; } }
                    float neck = Cov(Mathf.Abs(ly - 18f) - 1f, px1) * Cov(Mathf.Abs(lx - cx) - 1.5f, px1) * (headC < 0.5f ? 1f : 0f);
                    if (neck > 0f) { c = Over(c, Mul(sk, 0.9f), neck); person |= neck > 0.5f; }
                    if (Hash(seat, band, 26) > 0.94f)                                      // flag on a pole
                    {
                        float pole = Cov(Mathf.Abs(lx - 13.5f) - 0.4f, px1) * Cov(8f - ly, px1);
                        if (pole > 0f) { c = Over(c, new Color32(210, 210, 210, 255), pole); person = true; }
                        if (lx >= 9f && lx < 13f && ly >= 24f && ly < 31f)
                        {
                            c = (seat & 1) == 0 ? (lx < 11f ? new Color32(30, 150, 60, 255) : new Color32(230, 40, 40, 255)) : (ly >= 28f ? new Color32(245, 245, 245, 255) : new Color32(230, 40, 40, 255));
                            c = Mul(c, 0.92f + 0.12f * Mathf.Sin(lx * 1.7f + ly * 0.4f)); person = true; // cloth folds
                        }
                    }
                }
                // banner stretched over a run of four seats
                int run = seat / 4;
                if (Hash(run, band, 50) > 0.955f && ly >= 8f && ly < 16f)
                {
                    bool two = Hash(run, band, 51) > 0.5f;
                    Color32 b0 = two ? new Color32(220, 30, 35, 255) : new Color32(25, 60, 150, 255), b1 = new Color32(245, 240, 225, 255);
                    int lgx = x / S;
                    bool txt = ily >= 10 && ily <= 13 && ((lgx / 3) % 3 != 2) && Hash(lgx / 3, run, 52) > 0.3f;
                    c = txt ? b1 : (ily == 8 || ily == 15 ? Mul(b1, 0.9f) : b0); person = true;
                }
                c.a = person ? (byte)0 : (byte)255; // seat (tinted) or person
                px[y * W + x] = c;
            }
        });
        var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        t.SetPixels32(px); t.Apply(true, true);
        return t;
    }

    // ---------------------------------------------------------------- standing fans (race-day fan zones), alpha-tested
    // Trackside's general-admission crowds behind the catch fences (BakedCutout, cut out against whatever is behind).
    // 1024 x 256 RGBA32 at 40 texels a metre: three bands (84 rows each: 2.1 m, people up to ~1.9 m, the top rows
    // clear so a band never bleeds into the next one's feet), each a tiling 25.6 m row of people seen from the front,
    // shoulder to shoulder (a person every ~0.5 m, arms overlapping), heads at 1.6-1.9 m, drawn back to front. Upper
    // bodies from the pack's crowd sprites (Resources/Textures/crowd_people, 32 x 64 cells: head and torso look the same
    // seated or standing; one in six cheering, arms up), legs painted below (jeans, dark or light trousers, shorts,
    // shoes). Without the pack: painted torsos and heads. Mips keep the full size's coverage at the cut-off (each level's
    // alpha scaled so as many texels pass the test), so a crowd 100 m away stays a crowd, not a row of floating heads.
    public const int FanW = 1024, FanH = 256, FanBand = 84, FanRows = 80; // FanRows: the rows a card shows (2.0 m)
    public const float FanPxM = 40f; // texels a metre (both ways)
    // c over dst with coverage cov, straight alpha (dst may be clear): the cut-out's soft edge stays soft
    static Color32 Paint(Color32 dst, Color32 c, float cov)
    {
        if (cov <= 0f) return dst;
        if (cov >= 1f) return new Color32(c.r, c.g, c.b, 255);
        float da = dst.a / 255f, a = cov + da * (1f - cov), w = a > 0f ? cov / a : 1f;
        return new Color32(B(dst.r + (c.r - dst.r) * w), B(dst.g + (c.g - dst.g) * w), B(dst.b + (c.b - dst.b) * w), B(a * 255f));
    }
    public static Texture2D CrowdStanding()
    {
        const int W = FanW, H = FanH;
        var px = new Color32[W * H];
        for (int k = 0; k < px.Length; k++) px[k] = new Color32(70, 66, 62, 0);
        int nDown, nUp; var ppl = CrowdPeople(out nDown, out nUp);
        Color32[] shirts = {
            new Color32(230, 40, 40, 255), new Color32(245, 245, 245, 255), new Color32(30, 30, 34, 255), new Color32(240, 130, 20, 255),
            new Color32(250, 210, 40, 255), new Color32(40, 90, 200, 255), new Color32(30, 140, 70, 255), new Color32(120, 120, 128, 255),
            new Color32(200, 60, 140, 255), new Color32(90, 170, 220, 255), new Color32(150, 20, 30, 255), new Color32(60, 40, 90, 255) };
        Color32[] skin = { new Color32(236, 196, 160, 255), new Color32(214, 164, 124, 255), new Color32(168, 116, 80, 255), new Color32(110, 74, 50, 255) };
        Color32[] legs = { new Color32(52, 70, 110, 255), new Color32(40, 52, 82, 255), new Color32(70, 90, 130, 255), new Color32(32, 32, 36, 255),
                           new Color32(150, 135, 105, 255), new Color32(90, 90, 92, 255), new Color32(60, 78, 120, 255) };
        for (int band = 0; band < 3; band++)
        {
            int y0 = band * FanBand + 2; // feet
          // Adi (Dec 19, RR3): a crowd, not a flat row of cut-outs. Two rows: the back row first (a step behind, so its
          // heads stand a little higher, shaded darker), its people in the front row's gaps, so the band below the heads
          // is one solid mass and only the bumpy line of heads is cut out. Same card, same texture size: zero cost.
          for (int row = 0; row < 2; row++)
          {
            bool back = row == 0; float shade = back ? 0.66f : 1f;
            // a person every 18-22 texels (back row: every 15-19); drawn in a shuffled order so the overlaps go both ways
            var xs = new List<int>(); for (float x = Hash(band, row, 140) * 8f + (back ? 9f : 0f); x < W; x += (back ? 15f : 18f) + 4f * Hash((int)x, band + 7 * row, 141)) xs.Add((int)x);
            int n = xs.Count; var order = new int[n]; for (int k = 0; k < n; k++) order[k] = k;
            for (int k = n - 1; k > 0; k--) { int j = (int)(Hash(k, band + 7 * row, 142) * (k + 1)) % (k + 1); int tmp = order[k]; order[k] = order[j]; order[j] = tmp; }
            foreach (int oi in order)
            {
                int cx = xs[oi], id = oi * 7 + band * 1009 + row * 50021;
                float hgt = back ? 1.74f + 0.22f * Hash(id, 1, 143) : 1.6f + 0.3f * Hash(id, 1, 143); // height (m) of the head's top
                int top = y0 + Mathf.RoundToInt(hgt * FanPxM);                // head's top row
                bool up = ppl != null && nUp > 0 && Hash(id, 2, 144) < 0.16f;
                // the sprite's head and torso (its rows 29..63; PNG rows bottom-up, arms-down cells in y 64..127)
                const int s0 = 29, s1 = 64;
                int hip = top - (s1 - s0);                                     // where the torso's bottom lands
                Color32 lc = legs[(int)(Hash(id, 3, 145) * legs.Length) % legs.Length], sk = skin[(int)(Hash(id, 4, 146) * skin.Length) % skin.Length];
                bool shorts = Hash(id, 5, 147) < 0.22f;
                // legs: two columns from the hip to the feet, shaded at the sides, shoes at the bottom
                for (int y = y0; y < hip + 2 && y < y0 + FanBand - 3; y++)
                    for (int lgx = -1; lgx <= 1; lgx += 2)
                    {
                        float lx = cx + 16 + lgx * 3.2f; int xa = Mathf.FloorToInt(lx - 3f), xb = Mathf.CeilToInt(lx + 3f);
                        for (int x = xa; x <= xb; x++)
                        {
                            float cov = Cov(Mathf.Abs(x + 0.5f - lx) - 2.6f, 1f); if (cov <= 0f) continue;
                            float f = (y - y0) / (float)Mathf.Max(1, hip - y0);
                            Color32 c = y < y0 + 3 ? new Color32(28, 26, 26, 255) : shorts && f < 0.55f ? sk : lc;
                            c = Mul(c, (0.85f + 0.2f * (1f - Mathf.Abs(x + 0.5f - lx) / 3f)) * shade);
                            int xx = ((x % W) + W) % W;
                            px[y * W + xx] = Paint(px[y * W + xx], c, cov);
                        }
                    }
                // upper body
                if (ppl != null)
                {
                    int cell = (int)(Hash(id, 6, 148) * (up ? nUp : nDown)) % (up ? nUp : nDown);
                    for (int sy = s0; sy < s1; sy++)
                    {
                        int y = hip + (sy - s0); if (y < y0 || y >= y0 + FanBand - 3) continue;
                        for (int sx = 0; sx < PCW; sx++)
                        {
                            var sp = ppl[((up ? 0 : PCH) + sy) * PPW + cell * PCW + sx];
                            if (sp.a < 8) continue;
                            int xx = ((cx + sx) % W + W) % W;
                            px[y * W + xx] = Paint(px[y * W + xx], Mul(new Color32(sp.r, sp.g, sp.b, 255), shade), sp.a / 255f);
                        }
                    }
                }
                else
                {
                    // painted: a torso in a shirt colour and a round head
                    Color32 sh = shirts[(int)(Hash(id, 7, 149) * shirts.Length) % shirts.Length];
                    for (int y = hip; y <= top && y < y0 + FanBand - 3; y++)
                        for (int x = cx + 6; x < cx + 26; x++)
                        {
                            float lx = x + 0.5f - (cx + 16), ly = y - hip;
                            float headR = 4.2f, hy = (top - hip) - headR - 0.5f;
                            float head = Cov(Mathf.Sqrt(lx * lx + (ly - hy) * (ly - hy)) - headR, 1f);
                            float torso = Cov(Mathf.Abs(lx) - (ly < hy - headR - 2f ? 7f : 3f), 1f) * Cov(ly - (hy - headR + 0.5f), 1f);
                            float cov = Mathf.Max(head, torso); if (cov <= 0f) continue;
                            int xx = ((x % W) + W) % W;
                            px[y * W + xx] = Paint(px[y * W + xx], Mul(head > torso ? sk : sh, shade), cov);
                        }
                }
            }
          }
        }
        // mips by hand: colour averaged over the opaque texels only (no dark fringe), alpha scaled per level so the
        // share of texels at or above the cut-off (0.5) stays the full size's
        var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
        t.SetPixels32(px, 0);
        int cover0 = 0; for (int k = 0; k < px.Length; k++) if (px[k].a >= 128) cover0++;
        float share = cover0 / (float)px.Length;
        var cur = px; int cw = W, ch = H;
        for (int lv = 1; lv < t.mipmapCount; lv++)
        {
            int nw = Mathf.Max(1, cw / 2), nh = Mathf.Max(1, ch / 2);
            var nx = new Color32[nw * nh]; var al = new float[nw * nh];
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int q = 0; q < 4; q++)
                    {
                        int sx = Mathf.Min(cw - 1, x * 2 + (q & 1)), sy = Mathf.Min(ch - 1, y * 2 + (q >> 1));
                        var c = cur[sy * cw + sx]; float w = c.a / 255f; r += c.r * w; g += c.g * w; b += c.b * w; a += w;
                    }
                    al[y * nw + x] = a * 0.25f;
                    nx[y * nw + x] = a > 0f ? new Color32(B(r / a), B(g / a), B(b / a), 0) : new Color32(70, 66, 62, 0);
                }
            // the scale that keeps the share: binary search on the count above 0.5
            float lo = 1f, hi = 4f;
            for (int it = 0; it < 10; it++)
            {
                float m = (lo + hi) * 0.5f; int cnt = 0;
                for (int k = 0; k < al.Length; k++) if (al[k] * m >= 0.5f) cnt++;
                if (cnt / (float)al.Length < share) lo = m; else hi = m;
            }
            float sc = (lo + hi) * 0.5f;
            for (int k = 0; k < nx.Length; k++) nx[k].a = B(Mathf.Min(1f, al[k] * sc) * 255f);
            t.SetPixels32(nx, lv);
            cur = nx; cw = nw; ch = nh;
        }
        t.Apply(false, true);
        return t;
    }

    // ---------------------------------------------------------------- chain-link fence (1 m tile), alpha-tested
    public static Texture2D Fence()
    {
        // 128 texels a metre (was 64): real chain-link, 6 cm diamonds of ~1 cm wire (BarrierArt.FenceAlpha), instead of 12.5 cm
        // diamonds of 3 cm bars that read as a cartoon grid next to the car (Monaco). Further out BakedCutout's veil takes
        // over a little sooner (the texel reaches the pixel size at ~7 m instead of ~14 m), which is how fine mesh looks.
        // Same draw, same sampling; 85 KB of texture instead of 21.
        const int S = 128;
        // trilinear: the wire's alpha is blended between mip levels before the alpha test, so it does not pop or crawl
        var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
        var a = new float[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
                a[y * S + x] = BarrierArt.FenceAlpha(x, y, S); // steel cables at each metre (y < 4: FenceSolid) and half way up
        // level 0 and boosted-alpha box-filtered levels
        int size = S; var cur = a;
        for (int m = 0; m < t.mipmapCount; m++)
        {
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++)
            {
                float al = Mathf.Clamp01(cur[i]);
                px[i] = new Color32(86, 96, 94, B(al * 255)); // galvanised mesh gone dull (grey with a breath of green)
            }
            t.SetPixels32(px, m);
            if (size == 1) break;
            int ns = size / 2; var nx = new float[ns * ns];
            for (int y = 0; y < ns; y++)
                for (int x = 0; x < ns; x++)
                {
                    float s = cur[(2 * y) * size + 2 * x] + cur[(2 * y) * size + 2 * x + 1] + cur[(2 * y + 1) * size + 2 * x] + cur[(2 * y + 1) * size + 2 * x + 1];
                    // a mild boost only: far away the mesh must thin to a veil (BakedCutout: MSAA coverage) or vanish (no MSAA),
                    // never close up into an opaque wall that hides the trees behind it
                    nx[y * ns + x] = Mathf.Min(1f, s * 0.25f * 1.12f);
                }
            cur = nx; size = ns;
        }
        t.Apply(false, true);
        return t;
    }

    // ---------------------------------------------------------------- ground grime: 4 columns of 16 px, v along the strip
    public const int GrimeShade = 0, GrimeTyre = 1, GrimeDirt = 2, GrimeSmear = 3;
    public static Vector4 GrimeCol(int k) => new Vector4((k * 16 + 1.5f) / 64f, 0, (k * 16 + 14.5f) / 64f, 1);
    public static Texture2D Grime()
    {
        const int S = 64;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int col = x / 16; float u = (x % 16 + 0.5f) / 16f, n = Hash(x, y, 31), n2 = Hash(x / 4, y / 6, 32);
                Color32 c;
                switch (col)
                {
                    case 0:
                        {
                            // darkest against the wall (u = 1): a tight contact line (half dark within ~8 cm of the
                            // foot, where hardly any sky reaches) over a soft occlusion tail. t = 0 at the wall-side
                            // texel the strip's uv reaches (14.5 / 16), 1 at the open edge (1.5 / 16)
                            float tt = Mathf.Clamp01((14f - x % 16) / 13f);
                            c = new Color32(0, 0, 0, B(255f * (0.36f * Mathf.Exp(-7f * tt) + 0.26f * (1f - tt) * (1f - tt))));
                            break;
                        }
                    case 1:
                        {
                            float e = 1f - Mathf.Abs(u - 0.5f) * 2.2f; e = Mathf.Clamp01(e * 2f);
                            c = new Color32(8, 8, 9, B(200 * e * (0.55f + 0.45f * n2)));
                            break;
                        }
                    case 2:
                        {
                            float e = Mathf.Clamp01(1f - Mathf.Abs(u - 0.5f) * 2f);
                            c = new Color32(96, 84, 66, B(170 * e * (n > 0.4f ? 1f : 0.3f) * (0.4f + 0.6f * n2)));
                            break;
                        }
                    default:
                        {
                            float e = Mathf.Clamp01(1f - Mathf.Abs(u - 0.5f) * 2f), v = Mathf.Sin(y / (float)S * Mathf.PI);
                            c = new Color32(10, 10, 11, B(150 * e * v * (0.7f + 0.3f * n)));
                            break;
                        }
                }
                px[y * S + x] = c;
            }
        var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
        t.SetPixels32(px); t.Apply(true, true);
        return t;
    }

    // ---------------------------------------------------------------- start lights
    // The gantry's lamps are unlit glass in the merged trackside mesh (Trackside: five units of four hooded lamps, the
    // two lower rows red, and a small repeater panel on the left column). The LIT red lamps are one small extra mesh
    // laid just in front of that glass: per lamp a disc (a hot centre fading to deep red at the rim, like an LED
    // cluster) and a soft glow ring that fades to nothing. One draw call, on screen only from the first red light to
    // lights out (hidden otherwise: nothing drawn during the race); its colours are rewritten only when the count
    // changes. litCount 0..5 = columns lit from the driver's left; 0 hides it.
    // Layout shared with Trackside's gantry (m): Sl = the main units (column pitch, row pitch, lamp radius, height of
    // the units' middle, how far before the line the units hang, half their depth), Sr = the repeater (5 x 2 lamps).
    public const float SlDx = 0.95f, SlDy = 0.38f, SlR = 0.15f, SlY = 5.45f, SlBack = 0.35f, SlDepth = 0.09f;
    public const float SrDx = 0.21f, SrDy = 0.22f, SrR = 0.075f, SrY = 3.1f, SrHalfW = 0.6f, SrBack = 0.1f, SrDepth = 0.06f;
    public static float GantryPo;   // the columns' offset from the centreline (set by Trackside when it builds the gantry)
    public static int ShotLights = -1; // screenshots (DebugShots lights=N): this many columns lit, whatever the race says
    const int SlSeg = 12, SlPer = 1 + 3 * SlSeg, SlLamps = 20;
    static GameObject lightsGo; static Mesh lightsMesh; static FormulaSim.Track lightsFor; static int lightsLit = -1;
    static Color32[] lightsCol; static Material lightsMat;
    // centre of a main lamp (row 0 = top; rows 2, 3 = the red ones) and of a repeater lamp, on the glass, before draping
    public static Vector3 StartLamp(Vector3 c, Vector3 T, Vector3 Nn, int col, int row)
        => c - T * (SlBack + SlDepth) + Nn * ((2 - col) * SlDx) + Vector3.up * (SlY + (1.5f - row) * SlDy);
    public static Vector3 RepeaterLamp(Vector3 c, Vector3 T, Vector3 Nn, int col, int row)
        => c - T * (SrBack + SrDepth) + Nn * (GantryPo - 0.22f - SrHalfW + (2 - col) * SrDx) + Vector3.up * (SrY + (0.5f - row) * SrDy);
    public static void SetStartLights(int litCount, FormulaSim.Track t = null, Transform parent = null)
    {
        if (ShotLights >= 0) litCount = ShotLights;
        litCount = Mathf.Clamp(litCount, 0, 5);
        if (t != null && (lightsGo == null || lightsFor != t)) BuildStartLights(t, parent);
        if (lightsGo == null) return;
        if (litCount == lightsLit) return;
        lightsLit = litCount;
        lightsGo.SetActive(litCount > 0);
        if (litCount == 0) return;
        Color32 hot = new Color32(255, 84, 48, 255), red = new Color32(244, 10, 6, 255), glow = new Color32(255, 22, 10, 96),
                edge = new Color32(255, 22, 10, 0), off = new Color32(0, 0, 0, 0);
        for (int q = 0; q < SlLamps; q++)
        {
            bool on = (q % 10) / 2 < litCount; int b = q * SlPer;
            lightsCol[b] = on ? hot : off;
            for (int k = 0; k < SlSeg; k++)
            {
                lightsCol[b + 1 + k] = on ? red : off; lightsCol[b + 1 + SlSeg + k] = on ? glow : off; lightsCol[b + 1 + 2 * SlSeg + k] = on ? edge : off;
            }
        }
        lightsMesh.colors32 = lightsCol;
    }

    static void BuildStartLights(FormulaSim.Track t, Transform parent)
    {
        if (lightsGo != null) Object.Destroy(lightsGo);
        if (lightsMesh != null) Object.Destroy(lightsMesh);
        var p = t.pts[0];
        Vector3 c = new Vector3((float)p.x, 0f, (float)p.y), T = new Vector3((float)p.tx, 0f, (float)p.ty).normalized;
        Vector3 Nn = new Vector3((float)p.nx, 0f, (float)p.ny).normalized, up = Vector3.up;
        var v = new Vector3[SlLamps * SlPer]; var tri = new int[SlLamps * SlSeg * 9];
        for (int q = 0; q < SlLamps; q++)
        {
            // lamps 0..9: the main units' two red rows (column by column); 10..19: the repeater
            bool rep = q >= 10; int col = (q % 10) / 2, row = q % 2, b = q * SlPer, ti = q * SlSeg * 9;
            Vector3 lc = (rep ? RepeaterLamp(c, T, Nn, col, row) : StartLamp(c, T, Nn, col, 2 + row)) - T * 0.02f;
            float r = rep ? SrR : SlR, rg = r * (rep ? 2.3f : 2.5f);
            v[b] = lc;
            for (int k = 0; k < SlSeg; k++)
            {
                float a = k * Mathf.PI * 2f / SlSeg; Vector3 d = Nn * Mathf.Cos(a) + up * Mathf.Sin(a);
                v[b + 1 + k] = lc + d * r; v[b + 1 + SlSeg + k] = lc + d * r; v[b + 1 + 2 * SlSeg + k] = lc + d * rg;
                int k1 = (k + 1) % SlSeg, i0 = b + 1 + k, i1 = b + 1 + k1, g0 = i0 + SlSeg, g1 = i1 + SlSeg, e0 = g0 + SlSeg, e1 = g1 + SlSeg;
                tri[ti++] = b; tri[ti++] = i0; tri[ti++] = i1;                       // the lamp
                tri[ti++] = g0; tri[ti++] = e0; tri[ti++] = e1; tri[ti++] = g0; tri[ti++] = e1; tri[ti++] = g1; // its glow
            }
        }
        for (int k = 0; k < v.Length; k++) v[k].y += WorldBuilder.H(v[k].x, v[k].z);
        lightsCol = new Color32[v.Length];
        lightsMesh = new Mesh { name = "StartLights", vertices = v, triangles = tri, colors32 = lightsCol };
        lightsMesh.RecalculateBounds();
        lightsGo = new GameObject("StartLights");
        if (parent != null) lightsGo.transform.SetParent(parent, false);
        lightsGo.AddComponent<MeshFilter>().sharedMesh = lightsMesh;
        var mr = lightsGo.AddComponent<MeshRenderer>();
        if (lightsMat == null) lightsMat = new Material(Shader.Find("Sprites/Default")); // always in builds; vertex colour, no lighting, both faces
        mr.sharedMaterial = lightsMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        lightsGo.SetActive(false);
        lightsFor = t; lightsLit = -1;
    }
}
