// TracksideArtFans.cs — the race-day fan zones' standing crowd texture (TracksideArt.CrowdStanding). Moved out of
// TracksideArt.cs (Dec 24) to keep that file under its size lock; the code is unchanged.
using System.Collections.Generic;
using UnityEngine;
using static ProcNoise;

public static partial class TracksideArt
{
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
}
