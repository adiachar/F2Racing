// CarMicro.cs — two tiny textures for the car shader's close-up detail (CarPaint.shader): the clear coat's orange peel,
// the rubber's grain and pale marbles, and the lettering on the tyre sidewalls. Drawing only.
// Made once, before the first scene (a few ms): a 64 x 64 tile of random values (RGBA, linear, repeat, mipmapped: bilinear
// makes it a smooth value noise, and the mips fade it to neutral by themselves, so the detail costs nothing in the
// distance), and a 256 x 48 coverage strip of the lettering (R8, stroke font, mipmapped). ~25 KB with mips in all.
// Globals: _F2Micro, _F2TyreLabel, _F2MicroK (1 = on; 0 until the textures exist, which turns the detail off).
// The shader reads them with tex2Dlod only inside part branches, only for pixels where a texel is bigger than a pixel's
// footprint (about 1 m from the camera for the paint, ~4 m for the tyres), so a rival or a chase-cam car pays nothing.
using UnityEngine;

public static class CarMicro
{
    public const string Brand = "BRELTO"; // an invented tyre maker (the same name is on a trackside board)
    const int LabelW = 256, LabelH = 48;
    static Texture2D microTex, labelTex; // kept, and flagged DontUnloadUnusedAsset: a texture only a global shader property points to is otherwise unloaded at the first scene load (the shader then reads white)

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

        bool r8 = SystemInfo.SupportsTextureFormat(TextureFormat.R8);
        var lab = new Texture2D(LabelW, LabelH, r8 ? TextureFormat.R8 : TextureFormat.RGBA32, true, true) { name = "F2TyreLabel", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 0 };
        var lp = new byte[LabelW * LabelH];
        // 6 letters, 6 cells each (5 + 1 gap): 35 cells wide, 7 tall, 6 px per cell; row 0 is the bottom (the letters' feet point at the rim)
        const float ppc = 6f;
        float x0 = (LabelW - 35f * ppc) * 0.5f, y0 = (LabelH - 7f * ppc) * 0.5f;
        for (int y = 0; y < LabelH; y++)
            for (int x = 0; x < LabelW; x++)
            {
                float gx = (x + 0.5f - x0) / ppc, gy = 7f - (y + 0.5f - y0) / ppc; // glyph cell: gy 0 at the top
                float cov = 0f;
                int ci = Mathf.FloorToInt(gx / 6f);
                if (ci >= 0 && ci < Brand.Length && gy > -0.5f && gy < 7.5f)
                    cov = VectorFont.Cov(Brand[ci], gx - ci * 6f, gy, ppc, 1.4f); // bold: rubber lettering is thick
                lp[y * LabelW + x] = (byte)Mathf.RoundToInt(Mathf.Clamp01(cov) * 255f);
            }
        if (r8) lab.SetPixelData(lp, 0);
        else
        {
            var c32 = new Color32[lp.Length];
            for (int i = 0; i < lp.Length; i++) c32[i] = new Color32(lp[i], lp[i], lp[i], lp[i]);
            lab.SetPixels32(c32);
        }
        lab.hideFlags = HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        lab.Apply(true, true);
        labelTex = lab;
        Shader.SetGlobalTexture("_F2TyreLabel", lab);
        Shader.SetGlobalFloat("_F2MicroK", 1f);
    }
}
