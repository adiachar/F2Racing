// BarrierArt.cs — the barrier textures of the trackside atlas (TracksideArt.Atlas), painted at their full size when the
// circuit loads (no files, no runtime cost: the same atlas, the same draw call). Before this they were small painted
// regions blown up 4x, so bolts and tyres read as soft dark blobs and the Tecpro blocks were flat swatch colours.
//  * Tecpro foam-block module (red, blue), 128 x 96 px a module face (1.2 m x 0.92 m) plus 128 x 32 px of its top, two
//    variants side by side (clean / tyre-rubbed): moulded recess panel, the white strap with its buckle, a lifting slot,
//    forklift pockets, sun fade, scratches, black tyre rubber at wheel height, road dust at the foot.
//  * Conveyor belt of a tyre wall (red, white), 256 x 128 px a ~2.4 m piece (107 x 128 texels a metre instead of the
//    old 53 x 256): the tyre columns pressing through (bulges and creases baked into the colour), rows of bolts with
//    washers and rust runs, the overlap seam, tyre-rubber smears and dust. The white belt lies upside down under the
//    red one, foot to foot: a face carried below the ground (Trackside's skirt on hills) samples past its region's foot,
//    and there it finds the other belt's dusty foot, not a different colour.
//  * Tyre tops seen from above (2.5 m x 1.25 m: 4 x 2 tyres), the tyre stack's end seen from the side (1.25 m x 1 m).
//  * The chain-link of the catch / debris fences (FenceAlpha: 6 cm diamonds, ~1 cm wire, two cables a metre).
// Pure functions of (pixel, seed): only Color32 and Mathf, so Tools can preview them outside Unity.
using UnityEngine;

public static class BarrierArt
{
    // ---------------------------------------------------------------- atlas rectangles (x, y, w, h), multiples of 64
    public static readonly int[] TecRed = { 1280, 384, 256, 128 }, TecBlue = { 1792, 384, 256, 128 };
    public static readonly int[] BeltRed = { 1536, 384, 256, 128 }, BeltWhite = { 1536, 256, 256, 128 }; // white: upside down
    public static readonly int[] TyreTop = { 1280, 256, 256, 128 }, TyreSide = { 128, 64, 64, 64 };
    public const float TecFaceH = 0.92f;   // m of module face in its 96 rows (the top bevel starts there)
    public const float TopLen = 2.5f, TopDepth = 1.25f, SideDepth = 1.25f; // m covered by the tyre-top / tyre-side regions

    public static void Paint(Color32[] px, int aw)
    {
        Region(px, aw, TecRed, (x, y) => Tecpro(x, y, true));
        Region(px, aw, TecBlue, (x, y) => Tecpro(x, y, false));
        Region(px, aw, BeltRed, (x, y) => Belt(x, y, true));
        Region(px, aw, BeltWhite, (x, y) => Belt(x, 127 - y, false));
        Region(px, aw, TyreTop, TyreTopPixel);
        Region(px, aw, TyreSide, TyreSidePixel);
    }
    static void Region(Color32[] px, int aw, int[] r, System.Func<int, int, Color32> f)
    {
        FormulaSim.Par.For(0, r[3], y =>
        {
            for (int x = 0; x < r[2]; x++) px[(r[1] + y) * aw + r[0] + x] = f(x, y);
        });
    }

    // ---------------------------------------------------------------- helpers
    static float Hash(int x, int y, int s)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + s * 2147483;
            h = (h ^ (int)((uint)h >> 13)) * 1274126177;
            return (uint)(h ^ (int)((uint)h >> 16)) / 4294967296f;
        }
    }
    static float Noise(float x, float y, int s)
    {
        int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y); float a = x - i, b = y - j;
        a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b);
        return Mathf.Lerp(Mathf.Lerp(Hash(i, j, s), Hash(i + 1, j, s), a), Mathf.Lerp(Hash(i, j + 1, s), Hash(i + 1, j + 1, s), a), b);
    }
    static float Fbm(float x, float y, int s) => 0.5f * Noise(x, y, s) + 0.3f * Noise(x * 2.1f + 7.3f, y * 2.1f, s + 1) + 0.2f * Noise(x * 4.3f, y * 4.3f + 3.1f, s + 2);
    static float SStep(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
    static byte B(float v) => (byte)Mathf.Clamp(v + 0.5f, 0f, 255f);
    struct C3
    {
        public float r, g, b;
        public C3(float r, float g, float b) { this.r = r; this.g = g; this.b = b; }
        public static C3 operator *(C3 c, float k) => new C3(c.r * k, c.g * k, c.b * k);
        public static C3 Lerp(C3 a, C3 b, float t) => new C3(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t);
        public Color32 Out => new Color32(B(r), B(g), B(b), 255);
    }
    // distance (m) from p to a rounded rectangle (centre c, half sizes h, corner radius rad); negative inside
    static float RoundRect(float px, float py, float cx, float cy, float hx, float hy, float rad)
    {
        float qx = Mathf.Abs(px - cx) - hx + rad, qy = Mathf.Abs(py - cy) - hy + rad;
        float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
        return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - rad;
    }
    // distance from (px, py) to the segment a-b
    static float Seg(float px, float py, float ax, float ay, float bx, float by)
    {
        float vx = bx - ax, vy = by - ay, wx = px - ax, wy = py - ay;
        float t = Mathf.Clamp01((wx * vx + wy * vy) / Mathf.Max(1e-6f, vx * vx + vy * vy));
        float dx = wx - vx * t, dy = wy - vy * t;
        return Mathf.Sqrt(dx * dx + dy * dy);
    }
    // a bolt with a washer seen face-on, lit from above: returns the colour factor and sets metal (0..1, how much of the
    // pixel is steel); dx, dy in m from the bolt centre (y up)
    static float Bolt(float dx, float dy, float washer, float head, out float metal)
    {
        float r = Mathf.Sqrt(dx * dx + dy * dy);
        metal = 0f;
        if (r > washer * 1.35f) return 1f;
        if (r > washer)
        {
            // the washer's shadow on the belt below it, a highlight on the belt above it (its rim stands proud)
            float t = (r - washer) / (washer * 0.35f);
            return dy < 0f ? Mathf.Lerp(0.62f, 1f, t) : Mathf.Lerp(1.06f, 1f, t);
        }
        metal = 1f;
        float lit = 0.5f + 0.5f * dy / Mathf.Max(1e-4f, r); // 1 on the top edge, 0 on the bottom
        if (r > head) return 0.78f + 0.28f * lit * SStep(washer * 0.6f, washer, r) + 0.06f * (r < head * 1.25f ? -1f : 0f);
        return 0.55f + 0.5f * Mathf.Clamp01(0.5f + dy / head * 0.9f) * (Mathf.Abs(dx) < head * 0.25f ? 0.85f : 1f); // hex head, slot
    }

    // ---------------------------------------------------------------- Tecpro module
    // x 0..255 (two modules of 128: 0 clean, 1 rubbed), y 0..95 the face (0 at the ground), 96..127 the top (0 = front)
    static readonly C3 TecR = new C3(170, 30, 34), TecB = new C3(30, 74, 156), Strap = new C3(226, 226, 218), Dust = new C3(140, 128, 108);
    static Color32 Tecpro(int x, int y, bool red)
    {
        int v = x >> 7, lx = x & 127, sd = (red ? 500 : 520) + v * 7;
        C3 baseC = red ? TecR : TecB, pale = C3.Lerp(baseC, new C3(222, 216, 210), 0.45f);
        float u = (lx + 0.5f) / 128f * 1.2f; // m along the module
        if (y >= 96)
        {
            // top: sun-bleached plastic, a mould seam down the middle, the filler cap, lifting slots, dust in the low spots
            float d = (y - 96 + 0.5f) / 32f * 1.25f; // m from the front edge
            float k = 1f + 0.05f * (Fbm(u * 6f, d * 6f, sd + 1) - 0.5f) + 0.015f * (Hash(lx, y, sd) - 0.5f);
            var c = C3.Lerp(baseC, pale, 0.32f + 0.08f * Noise(u * 3f, d * 3f, sd + 2));
            if (Mathf.Abs(d - 0.62f) < 0.012f) k *= 0.88f;
            float cap = Mathf.Sqrt((u - 0.6f) * (u - 0.6f) + (d - 0.62f) * (d - 0.62f));
            if (cap < 0.075f) k *= cap > 0.062f ? 0.7f : 0.86f + 0.1f * Mathf.Clamp01((0.62f - d) / 0.06f + 0.5f);
            for (int q = 0; q < 2; q++)
            {
                float sx = q == 0 ? 0.25f : 0.95f, dd = RoundRect(u, d, sx, 0.62f, 0.07f, 0.03f, 0.025f);
                if (dd < 0f) k *= 0.3f; else if (dd < 0.012f) k *= 0.85f;
            }
            float dust = SStep(0.55f, 0.85f, Fbm(u * 2.5f, d * 2.5f, sd + 3)) * 0.55f;
            c = C3.Lerp(c * k, Dust, dust);
            // the seam to the next module (they butt together): a tight dark line, the rounded edges either side of it
            float eu = Mathf.Min(u, 1.2f - u);
            c = c * (0.5f + 0.5f * SStep(0.004f, 0.016f, eu)) * (0.86f + 0.14f * SStep(0.016f, 0.04f, eu));
            return c.Out;
        }
        float h = (y + 0.5f) / 96f * TecFaceH; // m up
        var col = C3.Lerp(baseC, pale, 0.1f + 0.16f * SStep(0.05f, TecFaceH, h) + 0.05f * (Noise(u * 2f, h * 2f, sd + 4) - 0.5f));
        float kk = 1f + 0.045f * (Fbm(u * 7f, h * 5f, sd + 5) - 0.5f) + 0.018f * (Hash(lx, y, sd + 6) - 0.5f);
        // the rounded vertical ends (the bevels map u < 0.08 m and > 1.12 m)
        kk *= 0.86f + 0.14f * SStep(0f, 0.08f, Mathf.Min(u, 1.2f - u));
        // the bottom of the V between two modules (butted together, Trackside): little sky gets in, a dark crease
        kk *= 0.45f + 0.55f * SStep(0.002f, 0.02f, Mathf.Min(u, 1.2f - u));
        // moulded recess panel (light from above: its top lip shades the inside, its bottom lip catches the light)
        float pr = RoundRect(u, h, 0.6f, 0.34f, 0.5f, 0.26f, 0.05f);
        if (pr < 0f)
        {
            kk *= 0.955f;
            if (pr > -0.014f)
            {
                bool vert = Mathf.Abs(u - 0.6f) / 0.5f > Mathf.Abs(h - 0.34f) / 0.26f;
                kk *= vert ? 0.9f : h > 0.34f ? 0.78f : 1.1f;
            }
        }
        else if (pr < 0.008f) kk *= h > 0.34f && Mathf.Abs(u - 0.6f) < 0.45f ? 1.08f : 0.95f;
        // forklift pockets at the foot
        for (int q = 0; q < 2; q++)
        {
            float fx = q == 0 ? 0.3f : 0.9f, fp = RoundRect(u, h, fx, 0.035f, 0.11f, 0.045f, 0.012f);
            if (fp < 0f) kk *= h > 0.06f ? 0.22f : 0.38f;
            else if (fp < 0.008f) kk *= 0.85f;
        }
        // lifting slot above the strap
        float ls = RoundRect(u, h, 0.6f, 0.855f, 0.09f, 0.022f, 0.02f);
        if (ls < 0f) kk *= h < 0.85f ? 0.42f : 0.25f; else if (ls < 0.007f) kk *= h < 0.855f ? 1.1f : 0.85f;
        col = col * kk;
        // the strap: white webbing (woven, stitched at its edges), its shadow on the plastic below, a steel buckle plate
        if (h >= 0.66f && h <= 0.78f)
        {
            float wv = 0.96f + 0.04f * (((lx + y * 2) & 3) < 2 ? 1f : -1f) + 0.03f * (Noise(u * 20f, h * 30f, sd + 7) - 0.5f);
            if (h < 0.668f || h > 0.772f) wv *= 0.84f;
            else if ((Mathf.Abs(h - 0.676f) < 0.003f || Mathf.Abs(h - 0.764f) < 0.003f) && (lx & 3) < 2) wv *= 0.8f;
            col = C3.Lerp(Strap, Dust, 0.12f * (1f - (h - 0.66f) / 0.12f)) * wv;
            float bp = RoundRect(u, h, 0.6f, 0.72f, 0.05f, 0.07f, 0.008f);
            if (bp < 0f)
            {
                float m; float bk = 1f;
                bk *= Bolt(u - 0.6f, h - 0.745f, 0.014f, 0.008f, out m) * Bolt(u - 0.6f, h - 0.695f, 0.014f, 0.008f, out m);
                col = new C3(150, 152, 156) * (0.95f + 0.12f * (h - 0.66f) / 0.12f) * bk;
            }
            else if (bp < 0.006f) col = col * 0.75f;
            if (u < 0.03f || u > 1.17f) col = col * 0.7f; // where it goes into the slot to the next module
        }
        else if (h > 0.636f && h < 0.66f) col = col * Mathf.Lerp(0.72f, 1f, (0.66f - h) / 0.024f);
        // scratches: cars sliding along (mostly horizontal, light), more on the rubbed module
        int ns = v == 1 ? 9 : 4;
        for (int q = 0; q < ns; q++)
        {
            float ax = Hash(q, v, sd + 8) * 1.2f, ay = 0.12f + 0.5f * Hash(q, v, sd + 9), len = 0.08f + 0.3f * Hash(q, v, sd + 10);
            float ang = (Hash(q, v, sd + 11) - 0.5f) * 0.35f;
            float dd = Seg(u, h, ax, ay, ax + len * Mathf.Cos(ang), ay + len * Mathf.Sin(ang));
            if (dd < 0.003f) col = C3.Lerp(col, new C3(206, 202, 198), 0.3f * (1f - dd / 0.003f));
        }
        // black tyre rubber at wheel height (streaky, horizontal)
        float env = SStep(0.14f, 0.22f, h) * (1f - SStep(0.42f, 0.6f, h));
        float rub = SStep(0.5f, 0.75f, Noise(u * 2.2f + v * 5f, h * 16f, sd + 12)) * SStep(0.35f, 0.65f, Noise(u * 1.3f, 0.5f, sd + 13 + v));
        rub *= env * (v == 1 ? 0.8f : 0.2f);
        col = C3.Lerp(col, new C3(24, 24, 26), rub);
        // road dust and splash at the foot
        float dh = 0.1f + 0.06f * Noise(u * 9f, 0.3f, sd + 14);
        float df = Mathf.Pow(Mathf.Clamp01(1f - h / dh), 1.3f) * 0.75f;
        col = C3.Lerp(col, Dust, df);
        if (h < 0.25f && Hash(lx, y, sd + 15) > 0.985f) col = C3.Lerp(col, new C3(84, 76, 64), 0.5f); // mud splash
        return col.Out;
    }

    // ---------------------------------------------------------------- tyre-wall conveyor belt (one ~2.4 m piece)
    // x 0..255 = along it (one piece; four tyre columns behind it), y 0..127 = up the belt (0 at the ground, 1 m)
    static readonly C3 BeltRedC = new C3(178, 32, 32), BeltWhiteC = new C3(228, 228, 222);
    static Color32 Belt(int x, int y, bool red)
    {
        int sd = red ? 600 : 640;
        float h = (y + 0.5f) / 128f, s = (x + 0.5f) / 256f, sm = s * 2.4f; // h, sm in m
        var col = red ? BeltRedC : BeltWhiteC;
        col = C3.Lerp(col, red ? new C3(196, 150, 140) : new C3(214, 206, 188), (red ? 0.14f : 0.18f) * SStep(0.3f, 1f, h) + 0.05f * Noise(sm * 1.5f, h * 2f, sd));
        float k = 1f + 0.035f * (Fbm(sm * 9f, h * 9f, sd + 1) - 0.5f) + 0.015f * (Hash(x, y, sd + 2) - 0.5f);
        // fabric-ply imprint of the belt rubber (fine diagonal)
        k *= 1f + 0.012f * ((((x + y) / 2) & 1) == 0 ? 1f : -1f);
        // the tyres behind press through: a bulge for each of the four columns, a crease between them; a faint ridge at
        // each of the five tyres stacked in a column
        float f = s * 4f - Mathf.Floor(s * 4f), pc = 1f - (2f * f - 1f) * (2f * f - 1f);
        k *= 0.84f + 0.19f * Mathf.Sqrt(pc);
        if (f < 0.012f || f > 0.988f) k *= 0.88f; // the crease where two columns meet
        float fr = h * 5f - Mathf.Floor(h * 5f);
        k *= 0.985f + 0.03f * (1f - (2f * fr - 1f) * (2f * fr - 1f));
        // rolled top edge, overlap seam at the piece's start (the next belt's edge lies over it), a cut edge at its end
        if (h > 0.985f) k *= 0.7f; else if (h > 0.972f) k *= 1.08f;
        if (s < 0.004f) k *= 0.45f; else if (s < 0.012f) k *= 1.1f;
        if (s > 0.996f) k *= 0.8f;
        col = col * k;
        // bolts: three rows into each tyre column, a row down the overlap seam; some weep rust onto the belt below
        float metal = 0f, bk = 1f, rust = 0f;
        {
            int ci = Mathf.Clamp(Mathf.FloorToInt(s * 4f), 0, 3);
            float bx = (ci + 0.5f) / 4f * 2.4f + (Hash(ci, 1, sd + 3) - 0.5f) * 0.03f;
            for (int r = 0; r < 3; r++)
            {
                float by = 0.2f + 0.3f * r + (Hash(ci, r, sd + 4) - 0.5f) * 0.02f, m;
                bk *= Bolt(sm - bx, h - by, 0.04f, 0.015f, out m); metal = Mathf.Max(metal, m);
                if (!red && Hash(ci, r, sd + 5) < 0.55f && h < by - 0.03f && h > by - 0.03f - 0.12f * Hash(ci, r, sd + 6))
                    rust = Mathf.Max(rust, (1f - Mathf.Abs(sm - bx) / 0.012f) * (1f - (by - 0.03f - h) / 0.12f) * 0.5f);
            }
            for (int r = 0; r < 6; r++)
            {
                float m; bk *= Bolt(sm - 0.035f, h - (0.1f + 0.16f * r), 0.022f, 0.009f, out m); metal = Mathf.Max(metal, m);
            }
        }
        if (metal > 0f) col = C3.Lerp(col, new C3(128, 130, 134), metal);
        col = col * bk;
        if (rust > 0f) col = C3.Lerp(col, new C3(140, 82, 46), Mathf.Clamp01(rust));
        // tyre rubber from cars that touched it: black horizontal smears at wheel height, patchy along the piece
        float env = SStep(0.1f, 0.18f, h) * (1f - SStep(0.38f, 0.55f, h));
        float sm1 = SStep(0.5f, 0.78f, Noise(sm * 1.4f, h * 14f, sd + 7)) * SStep(0.3f, 0.7f, Noise(sm * 0.8f, 0.5f, sd + 8));
        col = C3.Lerp(col, new C3(30, 30, 32), sm1 * env * (red ? 0.7f : 0.85f));
        // road grime: a faint darker film low down, thinning upwards in uneven patches
        col = col * (1f - 0.1f * SStep(0.45f, 0.75f, Fbm(sm * 2f, h * 3f, sd + 9)) * (1f - SStep(0.2f, 0.7f, h)));
        float dh = 0.09f + 0.06f * Noise(sm * 7f, 0.2f, sd + 10);
        float df = Mathf.Pow(Mathf.Clamp01(1f - h / dh), 1.2f) * 0.7f;
        col = C3.Lerp(col, new C3(128, 116, 98), df);
        if (h < 0.22f && Hash(x, y, sd + 11) > 0.985f) col = C3.Lerp(col, new C3(84, 76, 64), 0.5f); // mud splash
        return col.Out;
    }

    // ---------------------------------------------------------------- tyre tops (2.5 m along x 1.25 m deep: 4 x 2 tyres)
    static Color32 TyreTopPixel(int x, int y)
    {
        const float ppm = 102.4f, pitch = 0.625f;
        float px = (x + 0.5f) / ppm, pz = (y + 0.5f) / ppm;
        int ix = Mathf.Clamp(Mathf.FloorToInt(px / pitch), 0, 3), iz = Mathf.Clamp(Mathf.FloorToInt(pz / pitch), 0, 1);
        float cx = (ix + 0.5f) * pitch + (Hash(ix, iz, 701) - 0.5f) * 0.02f, cz = (iz + 0.5f) * pitch + (Hash(ix, iz, 702) - 0.5f) * 0.02f;
        float dx = px - cx, dz = pz - cz, r = Mathf.Sqrt(dx * dx + dz * dz), ang = Mathf.Atan2(dz, dx);
        float age = Hash(ix, iz, 703); // some tyres are older, sun-bleached grey
        var rubber = C3.Lerp(new C3(40, 40, 42), new C3(74, 73, 72), age * age * 0.8f);
        float n = Hash(x, y, 704);
        C3 c;
        if (r > 0.302f)
        {
            // the gaps between the tyres: down into the stack, dust and the odd leaf
            c = new C3(28, 26, 24) * (0.85f + 0.3f * n);
            if (Noise(px * 30f, pz * 30f, 705) > 0.9f) c = new C3(78, 66, 48) * (0.8f + 0.3f * n);
        }
        else if (r > 0.285f) c = rubber * (0.62f + 0.25f * (r - 0.285f) / 0.017f * 0f + 0.08f * n); // shoulder rolling over
        else if (r > 0.185f)
        {
            // sidewall: a soft bulge (light from above), raised lettering in two arcs, fine moulding ribs
            float t = (r - 0.185f) / 0.1f, bulge = Mathf.Sin(t * Mathf.PI);
            float k = 0.84f + 0.26f * bulge + 0.06f * (n - 0.5f);
            float arc = ang + Hash(ix, iz, 706) * 6.283f;
            float sa = arc - Mathf.Floor(arc / 3.1416f) * 3.1416f;
            if (t > 0.48f && t < 0.68f && sa > 0.5f && sa < 2.2f && Hash(Mathf.FloorToInt(sa * 22f), ix + iz * 4, 707) > 0.3f) k *= 1.22f;
            if (Mathf.Abs(t - 0.2f) < 0.03f) k *= 0.9f;
            c = rubber * k;
        }
        else if (r > 0.165f) c = rubber * Mathf.Lerp(0.42f, 0.85f, (r - 0.165f) / 0.02f); // bead rolling into the hole
        else
        {
            // the hole: the stack below in deep shade, a faint ring where the next tyre's bead is
            float k = r > 0.13f && r < 0.15f ? 0.55f : 0.3f;
            c = new C3(22, 22, 24) * (k + 0.1f * n);
        }
        // bolts tying each tyre to its neighbours (on the contact points)
        for (int q = 0; q < 2; q++)
        {
            float bxp = q == 0 ? Mathf.Round(px / pitch) * pitch : cx, bzp = q == 0 ? cz : Mathf.Round(pz / pitch) * pitch;
            float m, bk = Bolt(px - bxp, -(pz - bzp), 0.024f, 0.01f, out m);
            if (m > 0f) c = C3.Lerp(c, new C3(108, 108, 110), m);
            c = c * Mathf.Lerp(1f, bk, 0.6f);
        }
        float dust = SStep(0.6f, 0.85f, Fbm(px * 3f, pz * 3f, 708)) * 0.35f;
        c = C3.Lerp(c, new C3(120, 110, 94), dust);
        return c.Out;
    }

    // ---------------------------------------------------------------- tyre stack end (1.25 m deep x 1 m: 2 x 5 tyres)
    static Color32 TyreSidePixel(int x, int y)
    {
        float pz = (x + 0.5f) / 64f * SideDepth, h = (y + 0.5f) / 64f;
        int iz = Mathf.Clamp(Mathf.FloorToInt(pz / 0.625f), 0, 1), ih = Mathf.Clamp(Mathf.FloorToInt(h / 0.2f), 0, 4);
        float fz = pz / 0.625f - iz, fh = h / 0.2f - ih;
        var rubber = C3.Lerp(new C3(40, 40, 42), new C3(70, 69, 68), Hash(iz, ih, 721) * Hash(iz, ih, 722));
        // the tread is a vertical cylinder seen from the side: bright down the middle, dark where it turns away
        float cyl = Mathf.Sqrt(Mathf.Max(0f, 1f - (2f * fz - 1f) * (2f * fz - 1f)));
        float k = 0.35f + 0.75f * cyl;
        // rounded shoulders top and bottom, a dark gap between stacked tyres; grooves around and across the tread
        float sh = Mathf.Min(fh, 1f - fh);
        k *= sh < 0.06f ? 0.35f : sh < 0.16f ? 0.7f + 0.3f * (sh - 0.06f) / 0.1f : 1f;
        if (Mathf.Abs(fh - 0.38f) < 0.03f || Mathf.Abs(fh - 0.62f) < 0.03f) k *= 0.7f;
        if (((x + ih * 3) % 3) == 0 && sh > 0.16f) k *= 0.85f;
        k *= 0.92f + 0.16f * Hash(x, y, 723);
        var c = rubber * k;
        float df = Mathf.Clamp01(1f - h / 0.12f) * 0.6f;
        c = C3.Lerp(c, new C3(120, 108, 90), df);
        return c.Out;
    }

    // ---------------------------------------------------------------- chain-link (catch / debris fence), alpha only
    // one tile = 1 m x 1 m at S x S texels: wire diamonds of S / 16 texels (6.25 cm at S = 128), ~1 cm wire, a steel cable
    // at the bottom of every metre (the opaque rows FenceSolid points the posts at) and a thinner one half way up
    public static float FenceAlpha(int x, int y, int S)
    {
        float per = S / 16f, half = Mathf.Max(0.55f, S / 220f); // wire half width (texels)
        float t1 = (x + y + 1f) % per, t2 = ((x - y) % per + per) % per;
        float d1 = Mathf.Min(t1, per - t1) * 0.7071f, d2 = Mathf.Min(t2, per - t2) * 0.7071f;
        float w = Mathf.Max(Mathf.Clamp01(half + 0.5f - d1), Mathf.Clamp01(half + 0.5f - d2));
        // the knuckles where the zig-zag wires hook into each other are a little thicker
        if (d1 < 1.2f && d2 < 1.2f) w = Mathf.Max(w, 0.85f);
        int cb = Mathf.Max(2, S / 32);
        if (y < cb || Mathf.Abs(y + 0.5f - S * 0.5f) < cb * 0.4f) w = 1f;
        return w;
    }
}
