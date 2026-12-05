// CarMicro.cs — one tiny texture for the car shader's close-up detail (CarPaint.shader): the clear coat's orange peel and
// the grain and pale scuffs on the tyre TREAD (the sidewalls stay clean). Drawing only.
// Made once, before the first scene (under a millisecond): a 64 x 64 tile of random values (RGBA, linear, repeat,
// mipmapped: bilinear makes it a smooth value noise, and the mips fade it to neutral by themselves, so the detail costs
// nothing in the distance). 21 KB with mips. Globals: _F2Micro, _F2MicroK (1 = on; 0 until the texture exists, which
// turns the detail off). The shader reads it with tex2Dlod only inside part branches, only for pixels where a texel is
// bigger than a pixel's footprint (about 1-2 m from the camera for the paint, ~3 m for the tread), so a rival or a
// chase-cam car pays nothing.
using UnityEngine;

public static class CarMicro
{
    // kept, and flagged DontUnloadUnusedAsset: a texture only a global shader property points to is otherwise unloaded at
    // the first scene load (the shader then reads white)
    static Texture2D microTex;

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
    }
}
