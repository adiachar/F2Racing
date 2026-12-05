// The car's soft contact shadow (CarModel.ContactShadowMat): what Unity's Unlit/Transparent did (alpha-blended
// texture, fog), plus the ghost fade (CarGhost.cs, penalty): the blob pales with _Ghost instead of dithering
// (it is already transparent). Used only by the cars' blob quads.
Shader "F2/CarBlob"
{
    Properties
    {
        _MainTex ("Base (RGB) Trans (A)", 2D) = "white" {}
        _UltraTex ("Ultra: tight contact only (A)", 2D) = "white" {}
        _Ghost ("Ghost fade (penalty, CarGhost.cs)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        LOD 100
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile __ F2_ULTRA_SHADOWS // Ultra level only (UltraShadow.cs): where the car casts a real shadow, the blob keeps only its tight contact
            #include "UnityCG.cginc"
            #include "UltraShadow.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; float _Ghost;
            #if defined(F2_ULTRA_SHADOWS)
            sampler2D _UltraTex;
            #endif
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_FOG_COORDS(1)
            #if defined(F2_ULTRA_SHADOWS)
                float ultra : TEXCOORD2;
            #endif
            };
            v2f vert(appdata v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = TRANSFORM_TEX(v.uv, _MainTex); UNITY_TRANSFER_FOG(o, o.pos);
                #if defined(F2_ULTRA_SHADOWS)
                o.ultra = F2UltraBox(float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23)); // (the quad's centre)
                #endif
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                #if defined(F2_ULTRA_SHADOWS)
                c.a = lerp(c.a, tex2D(_UltraTex, i.uv).a, i.ultra);
                #endif
                c.a *= (fixed)(1.0 - 0.6 * _Ghost); // (a multiply: nothing to branch on)
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
