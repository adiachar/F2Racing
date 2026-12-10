// CarMicro.cs — two tiny textures for the car shader (CarPaint.shader): the close-up detail (the clear coat's orange peel
// and the fine grain on the tyre TREAD; no pale scuffs since Dec 2026) and the compound print on the tyre sidewalls. Drawing only.
// Made once, before the first scene (under a millisecond): a 64 x 64 tile of random values (RGBA, linear, repeat,
// mipmapped: bilinear makes it a smooth value noise, and the mips fade it to neutral by themselves, so the detail costs
// nothing in the distance). 21 KB with mips. Globals: _F2Micro, _F2MicroK (1 = on; 0 until the texture exists, which
// turns the detail off). The shader reads it with tex2Dlod only inside part branches, only for pixels where a texel is
// bigger than a pixel's footprint (about 1-2 m from the camera for the paint, ~3 m for the tread), so a rival or a
// chase-cam car pays nothing.
// The sidewall print (_F2Print, _F2PrintK; 1024 x 48 R8, ~65 KB with mips) is drawn like the real tyre (Adi, 2026-12-05, from
// photos of the 2026 tyres and then his own photo: "minimal like this reference"): matte black rubber with two solid arcs of the
// compound colour down the sides (thick in the middle, tapering to a point at both ends), a bold wordmark on top and a
// bigger short text upright at the bottom, all near the shoulder, the wordmark's feet to the rim. The strip is angle x
// radius across the print area (CarModel.PrintR0 .. PrintR1 of the tyre's outer radius); CarPaint's TyrePrint wraps it
// round the sidewall ring. The shader multiplies the compound colour by it only on the ring's faces (one read, only there).
using UnityEngine;

public static class CarMicro
{
    // kept, and flagged DontUnloadUnusedAsset: a texture only a global shader property points to is otherwise unloaded at
    // the first scene load (the shader then reads white)
    static Texture2D microTex, printTex;
    public const string Brand = "TORVEX";     // an invented tyre maker (the same name is on a trackside board; Dec 2026: was a pun on a real tyre brand)
    const string Second = "R SPEC";          // its tyre range, the short text at the bottom
    const int PrintW = 1024, PrintH = 48;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        Shader.SetGlobalFloat("_F2MicroK", 0f);
        var px = new Color32[64 * 64];
        uint s = 0x9E3779B9u;
        for (int i = 0; i < px.Length; i++)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5; uint a = s;
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            px[i] = new Color32((byte)(a & 255), (byte)((a >> 8) & 255), (byte)((a >> 16) & 255), (byte)(s & 255));
        }
        var micro = new Texture2D(64, 64, TextureFormat.RGBA32, true, true) { name = "F2Micro", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 0 };
        micro.hideFlags = HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        micro.SetPixels32(px); micro.Apply(true, true);
        microTex = micro;
        Shader.SetGlobalTexture("_F2Micro", micro);
        Shader.SetGlobalFloat("_F2MicroK", 1f);
        BakePrint();
    }

    // x = clockwise angle from the top of the wheel (the middle of the strip is the top, the seam the bottom), y = row 0
    // at the inner edge of the print area up to row 47 at the outer edge
    static void BakePrint()
    {
        Shader.SetGlobalFloat("_F2PrintK", 0f);
        bool r8 = SystemInfo.SupportsTextureFormat(TextureFormat.R8);
        var cov = new byte[PrintW * PrintH];
                // minimal, as the real tyre (Adi's photo): two solid arcs down the sides (thick in the middle, tapering to a point at both ends),
        // the wordmark on top and a bigger short text upright at the bottom
        const float arcA0 = 35f, arcA1 = 138f, arcHalf = 0.30f; // arcs: 35..138 deg clockwise from the top (and the mirror side); half thickness 0.30 of the print area's height (at the middle)
        var half3 = new float[PrintW * 3];                      // the arcs' half thickness per third of a column (antialiasing along the arc)
        for (int k = 0; k < half3.Length; k++)
        {
            float aph = Mathf.Abs((k + 0.5f) / 3f * (360f / PrintW) - 180f);
            if (aph > arcA0 && aph < arcA1) half3[k] = arcHalf * Mathf.Pow(Mathf.Sin(Mathf.PI * (aph - arcA0) / (arcA1 - arcA0)), 0.6f);
        }
        for (int y = 0; y < PrintH; y++)
            for (int x = 0; x < PrintW; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < 3; sy++)
                {
                    float v = (y + (sy + 0.5f) / 3f) / PrintH - 0.5f;
                    for (int sx = 0; sx < 3; sx++) if (Mathf.Abs(v) < half3[x * 3 + sx]) hits++;
                }
                float c = hits / 9f;
                // the wordmark on top (7 cells high, 30 rows), the short text at the bottom (bigger: 38 rows), both bold
                c = Mathf.Max(c, Text(Brand, x, y, PrintW * 0.5f, 3.5f, 30f / 7f, 4f, 9f, false, 1.4f));
                c = Mathf.Max(c, Text(Second, x, y, 0f, 4.3f, 38f / 7f, 4.5f, 5f, true, 1.5f));
                cov[y * PrintW + x] = (byte)Mathf.RoundToInt(Mathf.Clamp01(c) * 255f);
            }
        var tex = new Texture2D(PrintW, PrintH, r8 ? TextureFormat.R8 : TextureFormat.RGBA32, true, true) { name = "F2Print", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 0 };
        tex.wrapModeV = TextureWrapMode.Clamp;
        if (r8) tex.SetPixelData(cov, 0);
        else
        {
            var c32 = new Color32[cov.Length];
            for (int i = 0; i < cov.Length; i++) c32[i] = new Color32(cov[i], cov[i], cov[i], cov[i]);
            tex.SetPixels32(c32);
        }
        tex.hideFlags = HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        tex.Apply(true, true);
        printTex = tex;
        Shader.SetGlobalTexture("_F2Print", tex);
        Shader.SetGlobalFloat("_F2PrintK", 1f);
    }

    // coverage of `str` (centred on column xc, wrapping round the strip) at texel (x, y); 6-cell advance per letter; upright: turned half a round (for the bottom of the wheel)
    static float Text(string str, int x, int y, float xc, float cw, float chp, float ppc, float y0, bool upright, float weight)
    {
        float half = (6f * str.Length - 1f) * 0.5f;
        float dx = x + 0.5f - xc;
        dx = dx - PrintW * Mathf.Floor(dx / PrintW + 0.5f);              // wrapped to -W/2 .. W/2
        float gx = dx / cw + half;
        float gy = 7f - (y + 0.5f - y0) / chp;                           // glyph row 0 at the top (outer side)
        if (upright) { gx = 6f * str.Length - 1f - gx; gy = 7f - gy; }   // the text at the bottom: turned half a round, so it stands upright for the eye (feet to the tread)
        if (gx < -0.5f || gx > 6f * str.Length || gy < -0.7f || gy > 7.7f) return 0f;
        int li = Mathf.FloorToInt(gx / 6f);
        if (li < 0 || li >= str.Length || str[li] == ' ') return 0f;
        return VectorFont.Cov(str[li], gx - li * 6f, gy, ppc, weight);
    }
}
