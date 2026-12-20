// PeopleCrew (PitGarage.cs): People.shader for the pit lane's baked engineers (the low-poly bodies), GPU-instanced: the
// palette comes from the bay's row of _PalTex (PeopleCrew.cginc) instead of _Pal, so every garage's engineers of one
// level of detail are one draw. The look is People.shader's. Precision: no comparisons at all (GLES3 / Vulkan rule).
Shader "F2/PeopleCrew"
{
    Properties { _PalTex ("Palettes", 2D) = "black" {} }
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

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR;
            #if defined(F2_CREW_ANIM)
                float4 anim : TEXCOORD1;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; half3 col : TEXCOORD0; UNITY_FOG_COORDS(1) };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
            #if defined(F2_CREW_ANIM)
                CrewSkin(v.vertex, v.normal, v.anim, v.color.a); // (the person posed at the bay's clock: PeopleCrew.cginc)
            #endif
                o.pos = UnityObjectToClipPos(v.vertex);
                float4 pal = CrewPal(v.color.r);
                float3 n = normalize(UnityObjectToWorldNormal(v.normal));
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - wp);
                float nl = dot(n, L);
                float diff = saturate((nl + 0.3) / 1.3);
                float3 amb = ShadeSH9(float4(n, 1.0));
                float gloss = pal.a;
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(n, H)), 8.0 + 56.0 * gloss) * gloss * saturate(nl * 4.0) * (0.25 + 1.25 * gloss);
                float fr = 1.0 - saturate(dot(n, V)); fr *= fr;
                float3 refl = ShadeSH9(float4(reflect(-V, n), 1.0)) * (gloss * gloss) * (0.15 + 0.6 * fr);
                o.col = pal.rgb * (diff * _LightColor0.rgb + amb * 1.1) + spec * _LightColor0.rgb + refl;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = fixed4(i.col, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.rgb = F2Grade(c.rgb);
                return c;
            }
            ENDCG
        }
    }
    Fallback "Legacy Shaders/VertexLit"
}
