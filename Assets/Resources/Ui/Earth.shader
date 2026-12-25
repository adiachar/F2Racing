// Earth.shader — the menu's Earth (EarthHome.cs): ONE quad, the sphere is worked out per pixel (no mesh, no camera, no
// depth). _MainTex = the day map (equirect), _Fx = city lights (r), clouds (g), height (b). The quad covers the globe
// and its air glow: uv 0..1, the globe's radius is 1 / _Pad of the half quad. Drawn only on menu pages; never in a race.
// All maths in float (CLAUDE.md: no comparisons on half).
Shader "Ui/Earth"
{
    Properties { _MainTex ("Day", 2D) = "black" {} _Fx ("Lights clouds height", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" }
        Cull Off ZWrite Off ZTest Always Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Fx;
            float4 _R0, _R1, _R2, _Sun;   // the globe's turn (rows), the sun in view space
            float _Pad, _Lod, _Px, _Alpha, _Drift, _Rich;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }
            float4 frag(v2f i) : SV_Target
            {
                float2 p = (i.uv * 2.0 - 1.0) * _Pad;
                float r = length(p);
                float z = sqrt(max(0.0, 1.0 - r * r));
                float3 n = float3(p.x, p.y, z);
                float3 w = float3(dot(_R0.xyz, n), dot(_R1.xyz, n), dot(_R2.xyz, n));
                float2 uv = float2(atan2(w.x, w.z) * 0.15915494 + 0.5, asin(clamp(w.y, -1.0, 1.0)) * 0.31830989 + 0.5);
                float3 day = tex2Dlod(_MainTex, float4(uv, 0.0, _Lod)).rgb;
                float sun = dot(n, _Sun.xyz);
                float lit = saturate(sun * 1.25 + 0.22);
                float3 col = day * (0.05 + 1.05 * lit);
                if (_Rich > 0.5)
                {
                    float3 fx = tex2Dlod(_Fx, float4(uv, 0.0, _Lod)).rgb;
                    float cloud = tex2Dlod(_Fx, float4(uv.x + _Drift, uv.y, 0.0, _Lod)).g;
                    col = lerp(col, float3(1.0, 1.0, 1.0) * (0.06 + 0.94 * lit), cloud * 0.75);
                    col += float3(1.0, 0.72, 0.38) * fx.r * saturate(0.35 - lit * 2.0) * 1.6;
                }
                // the air: a blue rim inside the edge, a soft glow outside it, both on the lit side
                float air = saturate(sun * 0.9 + 0.55);
                float rim = pow(1.0 - z, 3.0);
                col += float3(0.25, 0.5, 1.0) * rim * air * 0.85;
                float inside = saturate((1.0 - r) * _Px);
                float halo = exp(-max(0.0, r - 1.0) * 26.0) * 0.55 * air;
                float3 outc = lerp(float3(0.3, 0.55, 1.0), col, inside);
                float a = lerp(halo, 1.0, inside);
                return float4(outc, a * _Alpha);
            }
            ENDCG
        }
    }
}
