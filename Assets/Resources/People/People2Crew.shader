// People2Crew (PitGarage.cs): People2.shader for the pit lane's baked crews, GPU-instanced: the palette comes from the
// bay's row of _PalTex (PeopleCrew.cginc) instead of _Pal, so every garage's crew of one level of detail is one draw
// (Adi, Dec 19: all the teams' garages open with their crews, at no frame cost). The look is People2's, without the
// player's helmet design (no crew has one). Precision: no comparisons on half, no step(); the fragment maths in float.
Shader "F2/People2Crew"
{
    Properties { _MainTex ("Atlas", 2D) = "white" {} _PalTex ("Palettes", 2D) = "black" {} }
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
            #pragma multi_compile_instancing
            #pragma multi_compile __ F2_GRADE_LOW
            #pragma multi_compile_local __ F2_CREW_ANIM
            #include "UnityCG.cginc"
            #include "../Grade.cginc"
            #include "Lighting.cginc"
            #include "PeopleCrew.cginc"

            sampler2D _MainTex;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0;
            #if defined(F2_CREW_ANIM)
                float4 anim : TEXCOORD1;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 pos : SV_POSITION; float2 uv : TEXCOORD0;
                float3 pal : TEXCOORD1; float3 lit : TEXCOORD2; float3 add : TEXCOORD3; float3 acc : TEXCOORD4;
                UNITY_FOG_COORDS(5)
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
            #if defined(F2_CREW_ANIM)
                CrewSkin(v.vertex, v.normal, v.anim, v.color.a); // (the person posed at the bay's clock: PeopleCrew.cginc)
            #endif
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                float4 pal = CrewPal(v.color.r);
                float rg = v.color.r * 255.0;
                float isV = (rg > 15.5 && rg < 16.5) ? 1.0 : 0.0;   // (the visor's G holds its own coordinates: its accent is region 0, as People2)
                o.acc = CrewPal(v.color.g * (1.0 - isV)).rgb;
                float3 n = normalize(UnityObjectToWorldNormal(v.normal));
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - wp);
                float nl = dot(n, L);
                float diff = saturate((nl + 0.25) / 1.25);
                float3 amb = ShadeSH9(float4(n, 1.0));
                float gloss = pal.a;
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(n, H)), 8.0 + 56.0 * gloss) * gloss * saturate(nl * 4.0) * (0.25 + 1.25 * gloss);
                float fr = 1.0 - saturate(dot(n, V)); fr *= fr;
                float3 refl = ShadeSH9(float4(reflect(-V, n), 1.0)) * (gloss * gloss) * (0.15 + 0.6 * fr);
                o.pal = pal.rgb;
                o.lit = diff * _LightColor0.rgb + amb * 1.1;
                o.add = spec * _LightColor0.rgb + refl + fr * 0.06 * amb;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float4 t = tex2D(_MainTex, i.uv);
                float amt = saturate(t.a * 2.0), share = saturate(t.a * 2.0 - 1.0);
                float3 alb = lerp(t.rgb, lerp(i.pal, i.acc, share) * t.rgb * 2.0, amt);
                fixed4 c = fixed4(alb * i.lit + i.add, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.rgb = F2Grade(c.rgb);
                return c;
            }
            ENDCG
        }
    }
    Fallback "Legacy Shaders/VertexLit"
}
