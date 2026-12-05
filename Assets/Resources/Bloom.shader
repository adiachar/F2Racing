// Bloom.shader — Ultra graphics only (UltraLook.cs; RenderScaleRT builds the chain): the glow round bright things that
// a real lens and eye give (the sun, sunlit white paint and kerbs, the sky by the sun, brake glow), as the sim shots
// show. The 3D picture is already graded (LDR, linear 0..1), so the bright part is taken with a soft knee near white.
//   pass 0 (prefilter): picture -> 1/4 size. 4 bilinear taps at +-1 source texel (covers 4x4 texels), luminance knee
//           0.74 .. 1.0, squared, so only near-white light glows (the sun, glare, white paint in sun); a bright sky
//           glows a little, a mid-grey road not at all.
//   pass 1 (down):      1/4 -> 1/8 -> 1/16, the same 4-tap box: each level twice as wide a glow.
// Upscale.shader adds the three levels (bilinear: smooth) to the picture in its one pass. ~0.6-1 ms on a Mali-G68 at
// 1.3 Mpx (bound by the one full read in pass 0), only while Ultra is on. float maths (no half compares, no step()).
Shader "Hidden/F2/Bloom"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    float3 Box4(float2 uv)
    {
        float2 d = _MainTex_TexelSize.xy;
        return 0.25 * (tex2D(_MainTex, uv + float2(-d.x, -d.y)).rgb + tex2D(_MainTex, uv + float2(d.x, -d.y)).rgb
                     + tex2D(_MainTex, uv + float2(-d.x, d.y)).rgb + tex2D(_MainTex, uv + float2(d.x, d.y)).rgb);
    }
    ENDCG
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag (v2f_img i) : SV_Target
            {
                float3 c = Box4(i.uv);
                float l = max(c.r, max(c.g, c.b));
                float k = saturate((l - 0.74) / 0.26); k *= k;
                return float4(c * k, 1.0);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag (v2f_img i) : SV_Target { return float4(Box4(i.uv), 1.0); }
            ENDCG
        }
    }
    Fallback Off
}
