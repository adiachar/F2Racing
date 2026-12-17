// VideoYuv.shader — the replay's saved video (VideoExport.cs, Camera lane): one frame of the game's picture packed into
// what the phone's video encoder takes, NV12 (YUV 4:2:0, BT.709, studio range 16-235), so only 1.5 bytes a pixel are
// read back instead of 4 and the CPU converts nothing. The target is RGBA8 at a quarter of the video's width and 1.5x
// its height: each texel is 4 bytes of the NV12 layout in order (the read-back is the file's frame as it is):
//   layout rows 0 .. H-1      luma: 4 pixels a texel, sampled at their own texel centres;
//   layout rows H .. 1.5H-1   chroma: U V U V for 2 pairs of pixels, each the bilinear mean of its 2x2 block.
// _F2Vid: video width, height, target width, height. _F2VidFlip: x the read-back's rows come reversed, y the picture is
// upside down, z the picture holds linear colour (sRGB encode first). Both flips are measured by VideoExport.Calibrate.
// float maths throughout (no half compares, no step()). Runs only while a video is saved, never in a race.
Shader "Hidden/F2/VideoYuv"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
    }
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _F2Vid;
            float4 _F2VidFlip;

            float Enc1(float c)
            {
                c = saturate(c);
                return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(c, 1.0 / 2.4) - 0.055;
            }
            float3 Px(float x, float v)
            {
                float3 c = tex2Dlod(_MainTex, float4(x, v, 0.0, 0.0)).rgb;
                if (_F2VidFlip.z > 0.5) c = float3(Enc1(c.r), Enc1(c.g), Enc1(c.b));
                return saturate(c);
            }
            float Luma(float3 c) { return (16.0 + 219.0 * dot(c, float3(0.2126, 0.7152, 0.0722))) / 255.0; }
            float CbOf(float3 c) { return (128.0 + 224.0 * dot(c, float3(-0.114572, -0.385428, 0.5))) / 255.0; }
            float CrOf(float3 c) { return (128.0 + 224.0 * dot(c, float3(0.5, -0.454153, -0.045847))) / 255.0; }

            float4 frag (v2f_img i) : SV_Target
            {
                float W = _F2Vid.x, H = _F2Vid.y;
                float px = floor(i.uv.x * _F2Vid.z), py = floor(i.uv.y * _F2Vid.w);
                float L = _F2VidFlip.x > 0.5 ? _F2Vid.w - 1.0 - py : py;
                float x0 = px * 4.0;
                if (L < H)
                {
                    float v = 1.0 - (L + 0.5) / H;
                    if (_F2VidFlip.y > 0.5) v = 1.0 - v;
                    return float4(Luma(Px((x0 + 0.5) / W, v)), Luma(Px((x0 + 1.5) / W, v)),
                                  Luma(Px((x0 + 2.5) / W, v)), Luma(Px((x0 + 3.5) / W, v)));
                }
                float r = L - H;
                float v2 = 1.0 - (2.0 * r + 1.0) / H;
                if (_F2VidFlip.y > 0.5) v2 = 1.0 - v2;
                float3 a = Px((x0 + 1.0) / W, v2), b = Px((x0 + 3.0) / W, v2);
                return float4(CbOf(a), CrOf(a), CbOf(b), CrOf(b));
            }
            ENDCG
        }
    }
    Fallback Off
}
