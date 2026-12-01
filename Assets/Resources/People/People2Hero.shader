// People2Hero (People.cs): People2.shader lit per pixel, for the hero driver's nearest LOD only (the menu, the podium,
// close-ups; every other person and LOD stays on the per-vertex People2). Same atlas, same tint / accent palette encoding
// (see People2.shader), plus the pack's detail normal layer (_NrmTex = Resources/People2/people2_nrm.png, linear: rg =
// tangent-space normal xy with Unity's tangents (u right, v up), b = cavity): the suit's designed folds, pressed seams,
// topstitching and proud patches (Tools/People2/anny/suit_normal.py). Lighting as People2: the sun with a little wrap,
// the sky's SH, gloss from _Pal.a (helmet shell, visor), plus a soft fabric sheen at grazing angles and the cavity
// darkening the fold valleys and seams. Precision: no comparisons, no step() (GLES3 / Vulkan rule); float maths.
Shader "F2/People2Hero"
{
    Properties { _MainTex ("Atlas", 2D) = "white" {} _NrmTex ("Detail normals", 2D) = "bump" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #pragma multi_compile __ F2_GRADE_LOW
            #include "UnityCG.cginc"
            #include "../Grade.cginc"
            #include "Lighting.cginc"

            sampler2D _MainTex, _NrmTex;
            float4 _Pal[24];

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f
            {
                float4 pos : SV_POSITION; float2 uv : TEXCOORD0;
                float4 pal : TEXCOORD1; float3 acc : TEXCOORD2;
                float3 wn : TEXCOORD3; float4 wt : TEXCOORD4; float3 wp : TEXCOORD5;
                UNITY_FOG_COORDS(6)
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.pal = _Pal[(int)(v.color.r * 255.0 + 0.5)];
                o.acc = _Pal[(int)(v.color.g * 255.0 + 0.5)].rgb;
                o.wn = UnityObjectToWorldNormal(v.normal);
                o.wt = float4(UnityObjectToWorldDir(v.tangent.xyz), v.tangent.w * unity_WorldTransformParams.w);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float4 t = tex2D(_MainTex, i.uv);
                float3 d = tex2D(_NrmTex, i.uv).rgb;
                float amt = saturate(t.a * 2.0), share = saturate(t.a * 2.0 - 1.0);
                float3 alb = lerp(t.rgb, lerp(i.pal.rgb, i.acc, share) * t.rgb * 2.0, amt);

                // detail normal: tangent frame from the mesh (renormalised after interpolation)
                float3 N0 = normalize(i.wn);
                float3 T = normalize(i.wt.xyz - N0 * dot(i.wt.xyz, N0));
                float3 Bt = cross(N0, T) * i.wt.w;
                float2 nxy = d.rg * 2.0 - 1.0;
                float nz = sqrt(saturate(1.0 - dot(nxy, nxy)));
                float3 n = normalize(T * nxy.x + Bt * nxy.y + N0 * nz);
                float cav = d.b;

                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.wp);
                float nl = dot(n, L);
                float diff = saturate((nl + 0.25) / 1.25);
                float3 amb = ShadeSH9(float4(n, 1.0));
                float gloss = i.pal.a;
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(n, H)), 8.0 + 56.0 * gloss) * gloss * saturate(nl * 4.0) * (0.25 + 1.25 * gloss);
                float nv = saturate(dot(n, V));
                float fr = 1.0 - nv; fr *= fr;
                float3 refl = ShadeSH9(float4(reflect(-V, n), 1.0)) * (gloss * gloss) * (0.15 + 0.6 * fr);
                // fabric sheen: soft light skimming the cloth at grazing angles, tinted by the cloth (matte parts only)
                float matte = 1.0 - saturate(gloss * 3.0);
                float3 sheen = alb * (fr * fr * 0.9 + fr * 0.15) * (diff * _LightColor0.rgb * 0.6 + amb * 0.5) * matte;
                float3 lit = (diff * _LightColor0.rgb + amb * 1.1) * (0.35 + 0.65 * cav);
                fixed4 c = fixed4(alb * lit + sheen * cav + (spec * _LightColor0.rgb + refl) * cav + fr * 0.04 * amb, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.rgb = F2Grade(c.rgb);
                return c;
            }
            ENDCG
        }
    }
    Fallback "F2/People2"
}
