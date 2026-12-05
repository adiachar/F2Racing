// People2Hero (People.cs): People2.shader lit per pixel, for the hero driver's nearest LOD only (the menu, the podium,
// close-ups; every other person and LOD stays on the per-vertex People2). Same atlas, same tint / accent palette encoding
// (see People2.shader), plus the pack's detail normal layer (_NrmTex = Resources/People2/people2_nrm.png, linear: rg =
// tangent-space normal xy with Unity's tangents (u right, v up), b = cavity): the suit's designed folds, pressed seams,
// topstitching and proud patches (Tools/People2/anny/suit_normal.py). Lighting as People2: the sun with a little wrap,
// the sky's SH, gloss from _Pal.a (helmet shell, visor), plus a soft fabric sheen at grazing angles and the cavity
// darkening the fold valleys and seams. Close up the team-coloured cloth shows a fine knit (a diamond weave in the
// atlas' texel grid, bumped and shaded; faded out once a stitch is smaller than ~a pixel so it never shimmers; never
// on the printed logos), and the lacquered helmet / visor mirror a studio's soft boxes (an overhead strip and a side
// panel in the reflection) instead of only the soft SH. The atlas is read with a small negative mip bias (sharper logo
// and name prints on the suit). The matte team cloth is a little greyer than the palette, and the result goes through a
// soft camera shoulder (in the grade's exposure) before the grade (lit white keeps its folds, bright red does not clip flat); the folds' shadows
// are baked into the atlas (Tools/People2/anny/ao_bake.py). Precision: no comparisons, no step() (GLES3 / Vulkan rule);
// float maths.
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
            #pragma multi_compile __ F2_ULTRA_SHADOWS // Ultra level only: real key-light / sun shadows on the suit (UltraShadow.cs)
            #include "UnityCG.cginc"
            #include "../Grade.cginc"
            #include "Lighting.cginc"
            #include "../UltraShadow.cginc"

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
                float4 t = tex2Dbias(_MainTex, float4(i.uv, 0.0, -0.6));
                float3 d = tex2D(_NrmTex, i.uv).rgb;
                float amt = saturate(t.a * 2.0), share = saturate(t.a * 2.0 - 1.0);
                float3 alb = lerp(t.rgb, lerp(i.pal.rgb, i.acc, share) * t.rgb * 2.0, amt);
                float gloss = i.pal.a;
                float matte = 1.0 - saturate(gloss * 3.0);
                // dyed cloth is never as pure as paint: the matte team colour a little greyer (not the lacquered helmet)
                float la = dot(alb, float3(0.299, 0.587, 0.114));
                alb = lerp(alb, float3(la, la, la), 0.2 * matte * amt);

                // the knit: a diamond weave every ~4 atlas texels (~3 mm on the suit), on tinted matte cloth only
                float2 q = i.uv * float2(4096.0, 2048.0) * 1.5708;          // (2 pi / 4 texels)
                float wa = q.x + q.y, wb = q.x - q.y;
                float2 fw = fwidth(i.uv * float2(4096.0, 2048.0));
                float knit = amt * matte * saturate(2.0 - max(fw.x, fw.y) * 0.9); // (gone at ~2 texels a pixel)
                float hk = sin(wa) * sin(wb);
                alb *= 1.0 + 0.07 * knit * hk;

                // detail normal: tangent frame from the mesh (renormalised after interpolation)
                float3 N0 = normalize(i.wn);
                float3 T = normalize(i.wt.xyz - N0 * dot(i.wt.xyz, N0));
                float3 Bt = cross(N0, T) * i.wt.w;
                float2 nxy = d.rg * 2.0 - 1.0 + float2(sin(wa + wb), sin(wb - wa)) * (0.10 * knit);
                float nz = sqrt(saturate(1.0 - dot(nxy, nxy)));
                float3 n = normalize(T * nxy.x + Bt * nxy.y + N0 * nz);
                float cav = d.b;

                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.wp);
                float nl = dot(n, L);
                float ush = F2UltraShadow(i.wp, N0, dot(N0, L)); // Ultra: arms, helmet, collar shadows (geometric normal; 1 below Ultra)
                float diff = saturate((nl + 0.25) / 1.25) * ush;
                float3 amb = ShadeSH9(float4(n, 1.0));
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(n, H)), 8.0 + 56.0 * gloss) * gloss * saturate(nl * 4.0) * (0.25 + 1.25 * gloss) * ush;
                float nv = saturate(dot(n, V));
                float fr = 1.0 - nv; fr *= fr;
                float3 R = reflect(-V, n);
                float3 refl = ShadeSH9(float4(R, 1.0)) * (gloss * gloss) * (0.15 + 0.6 * fr);
                // lacquer (helmet shell, visor): two studio soft boxes in the reflection, an overhead strip and a side panel
                float lac = saturate((gloss - 0.55) * 3.0);
                float box = smoothstep(0.78, 0.92, R.y) * (1.0 - smoothstep(0.22, 0.40, abs(R.x)))
                          + 0.5 * smoothstep(0.80, 0.93, R.x) * (1.0 - smoothstep(0.15, 0.35, abs(R.y)));
                refl += box * lac * (0.30 + 0.30 * fr) * (0.5 * _LightColor0.rgb + 0.3);
                // fabric sheen: soft light skimming the cloth at grazing angles, tinted by the cloth (matte parts only)
                float3 sheen = alb * (fr * fr * 0.9 + fr * 0.15) * (diff * _LightColor0.rgb * 0.6 + amb * 0.5) * matte;
                float3 lit = (diff * _LightColor0.rgb + amb * 0.9) * (0.35 + 0.65 * cav);   // (ambient 1.1 -> 0.9: more shape from the key light, less flat fill)
                float3 col = alb * lit + sheen * cav + (spec * _LightColor0.rgb + refl) * cav + fr * 0.04 * amb;
                // a camera's shoulder (Adi: under the bright menu light the suit looked flat and fake, the red at full
                // strength and the white blown out): the brightest channel rolls off above 0.5 towards 0.88 with the hue
                // kept, so lit white still shows its folds, and strong highlights lose a little colour as on film
                // (worked out as the grade will see it, after its exposure, so the bright menu grade cannot clip it again)
                float ex = max((float)_GradeExposure, 0.05);
                float3 cg = col * ex;
                float m = max(cg.r, max(cg.g, cg.b)) + 1e-4;
                float e = max(m - 0.5, 0.0);
                float m2 = m - e + 0.38 * (1.0 - exp(-e * 2.6));    // (knee 0.5, towards 0.88)
                cg *= m2 / m;
                cg = lerp(cg, float3(m2, m2, m2), 0.25 * saturate(e));
                col = cg / ex;
                fixed4 c = fixed4(col, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.rgb = F2Grade(c.rgb);
                return c;
            }
            ENDCG
        }
    }
    Fallback "F2/People2"
}
