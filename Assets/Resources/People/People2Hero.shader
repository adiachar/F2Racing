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
// soft camera shoulder (in the grade's exposure) before the grade (lit white keeps its folds, bright red does not clip flat). The
// pack's occlusion per vertex (v3, vertex colour b: Tools/People2/driver_new.py hero_ao, baked in the bind pose against the
// whole figure) darkens the sky light under the helmet, the arms and in the folds, and the key light a little (soft shadow
// below Ultra); 0 in older packs. The logos and words printed on the suit (the atlas' decal page) come from their own
// texture when the pack has one (F2_DECTEX, People.cs: <pack>_dec.png, the page drawn 2x finer and filtered down, ASTC
// 4x4 and sharp mips where the atlas is ASTC 6x6): read only for that page's pixels (a branch on a float test), so it costs the rest
// nothing. On the player's own figure the page's three driver stickers get his name and number from SuitName.cs (a small
// coverage texture, one read, only for those stickers' texels; the page keeps only their cloth). Precision: no comparisons on half, no step() (GLES3 / Vulkan rule); float maths.
Shader "F2/People2Hero"
{
    Properties { _MainTex ("Atlas", 2D) = "white" {} _NrmTex ("Detail normals", 2D) = "bump" {} _DecTex ("Decal page", 2D) = "white" {} _DecRect ("Decal page rect (x, y, 1/w, 1/h)", Vector) = (-10, -10, 1, 1) }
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
            #pragma multi_compile_local __ F2_DECTEX // the pack's logos from their own finer texture (People.cs)
            #include "UnityCG.cginc"
            #include "../Grade.cginc"
            #include "Lighting.cginc"
            #include "../UltraShadow.cginc"

            sampler2D _MainTex, _NrmTex, _DecTex;
            float4 _DecRect;
            sampler2D _F2NameTex; float4 _F2NameR[3];   // (SuitName.cs: the player's name and number, three bands; the stickers' areas)
            float4 _Pal[24];
            #include "People2Helm.cginc"
            float4 _F2Caps[36]; float _F2CapN;   // (PeopleCapsules.cs: the hero drivers' helmet / torso / arm capsules; 0 in a race)
            float4 _F2CapG[3];                   // (each driver's six in one sphere: centre, radius)

            // the key light past the capsules: per capsule the closest approach of the ray from p towards the light to its
            // axis, lit when it passes outside the radius, a penumbra widening with the distance to the caster (a soft
            // box), only casters on the light's side (a lit surface is never shadowed by its own convex capsule).
            // With more than one driver (a story scene, the podium) a driver whose sphere the ray passes clear of, penumbra
            // and all, is skipped whole: exactly the same light (each of its capsules would give 1), a third of the work
            float F2Capsules(float3 p, float3 L)
            {
                float vis = 1.0;
                int n = (int)(_F2CapN + 0.5);
                for (int g = 0; g < 3; g++)
                {
                    if (g * 6 >= n) break;
                    if (n > 6)
                    {
                        float4 G = _F2CapG[g];
                        float3 pc = G.xyz - p; float tc = dot(pc, L);
                        float3 dv = pc - L * max(tc, 0.0);
                        float lim = G.w + 0.02 + 0.22 * max(tc + G.w, 0.0);
                        if (tc + G.w <= 0.0 || dot(dv, dv) >= lim * lim) continue;
                    }
                    for (int j = 0; j < 6; j++)
                    {
                    int k = g * 6 + j;
                    if (k >= n) break;
                    float4 ca = _F2Caps[k * 2], cb = _F2Caps[k * 2 + 1];
                    float3 ba = cb.xyz - ca.xyz, pa = p - ca.xyz;
                    float bL = dot(ba, L), bb = dot(ba, ba);
                    float s = saturate((dot(pa, ba) - dot(pa, L) * bL) / max(bb - bL * bL, 1e-6));
                    float3 q = ca.xyz + ba * s;
                    float t = dot(q - p, L);
                    float d = length(q - (p + L * max(t, 0.0)));
                    float w = 0.02 + 0.22 * max(t, 0.0);
                    float o = 1.0 - smoothstep(ca.w - w, ca.w + w, d);
                    vis *= 1.0 - o * saturate(t * 12.0) * cb.w;   // (cb.w: the caster's strength)
                    }
                }
                return vis;
            }

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f
            {
                float4 pos : SV_POSITION; float2 uv : TEXCOORD0;
                float4 pal : TEXCOORD1; float3 acc : TEXCOORD2;
                float3 wn : TEXCOORD3; float4 wt : TEXCOORD4; float3 wp : TEXCOORD5;
                UNITY_FOG_COORDS(6)
                float occ : TEXCOORD7;
                float hm : TEXCOORD8;   // 1 on the helmet shell / brow (regions 14, 15): the player's helmet design
                float3 hv : TEXCOORD9;  // the visor (region 16): z = 1, xy = its own coordinates (People.cs puts them in the vertex colour B, G)
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.pal = _Pal[(int)(v.color.r * 255.0 + 0.5)];
                float rg = v.color.r * 255.0;
                float isV = (rg > 15.5 && rg < 16.5) ? 1.0 : 0.0;
                o.acc = _Pal[isV > 0.5 ? 0 : (int)(v.color.g * 255.0 + 0.5)].rgb;
                o.wn = UnityObjectToWorldNormal(v.normal);
                o.wt = float4(UnityObjectToWorldDir(v.tangent.xyz), v.tangent.w * unity_WorldTransformParams.w);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.hm = (rg > 13.5 && rg < 15.5) ? 1.0 : 0.0;
                o.hv = float3(v.color.b, v.color.g, isV);
                o.occ = isV > 0.5 ? 0.0 : v.color.b;   // (pack v3: the hero's occlusion baked in its bind pose; 0 = open)
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float4 t = tex2Dbias(_MainTex, float4(i.uv, 0.0, -0.6));
                float ncov = 0.0;   // the player's own words here (SuitName.cs)
                #ifdef F2_DECTEX
                // the decal page from its own texture (same -0.6 mip bias: the gradients x 2^-0.6)
                float2 du = (i.uv - _DecRect.xy) * _DecRect.zw;
                float2 dgx = ddx(du) * 0.66, dgy = ddy(du) * 0.66;
                float2 dq = abs(du - 0.5);
                UNITY_BRANCH if (max(dq.x, dq.y) < 0.5)
                {
                    t = tex2Dgrad(_DecTex, du, dgx, dgy);
                    // his name across the back, his number and name code on the belt (the page keeps only their cloth):
                    // on his figure only (palette slot 22's gloss = 2), from the band of the sticker this texel is in
                    UNITY_BRANCH if (_Pal[22].w > 1.5)
                    {
                        float2 nuv = float2(-1.0, -1.0), ngx = float2(0.0, 0.0), ngy = float2(0.0, 0.0);
                        for (int k = 0; k < 3; k++)
                        {
                            float4 nr = _F2NameR[k];
                            float2 ns = (du - nr.xy) * nr.zw;
                            float2 nq = abs(ns - 0.5);
                            float inK = max(nq.x, nq.y) < 0.5 ? 1.0 : 0.0;
                            float2 nsc = nr.zw * float2(1.0, 1.0 / 3.0);
                            nuv = lerp(nuv, float2(ns.x, (ns.y + (float)k) / 3.0), inK);
                            ngx = lerp(ngx, dgx * nsc, inK); ngy = lerp(ngy, dgy * nsc, inK);
                        }
                        UNITY_BRANCH if (nuv.x > -0.5) ncov = tex2Dgrad(_F2NameTex, nuv, ngx, ngy).r;
                        t.a = lerp(t.a, 1.0, ncov);   // (ink: the trim colour, as the print was)
                    }
                }
                #endif
                float3 d = tex2D(_NrmTex, i.uv).rgb;
                d = lerp(d, float3(0.5, 0.5, 1.0), ncov * float3(0.7, 0.7, 1.0));   // (a print is stiffer: the folds fade under it)
                float amt = saturate(t.a * 2.0), share = saturate(t.a * 2.0 - 1.0);
                float3 alb = lerp(t.rgb, lerp(i.pal.rgb, i.acc, share) * t.rgb * 2.0, amt);
                // the player's helmet design (People2Helm.cginc): the masks give the colours, the atlas and its detail normals step aside
                float hd = 0.0;   // 1 on a helmet design's paint
                UNITY_BRANCH if (i.hm > 0.5 && _Pal[23].w > 1.5) { alb = F2HelmAlbedo(i.uv, _Pal[23].w); d = float3(0.5, 0.5, 1.0); amt = 0.0; hd = 1.0; }
                float gloss = i.pal.a;
                float matte = 1.0 - saturate(gloss * 3.0);
                // dyed cloth is never as pure as paint: the matte team colour a little greyer (not the lacquered helmet)
                float la = dot(alb, float3(0.299, 0.587, 0.114));
                alb = lerp(alb, float3(la, la, la), 0.28 * matte * amt) * (1.0 - 0.06 * matte * amt);   // (and a little deeper, as dyed cloth in the previews)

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
                // occlusion (Adi: the game should look like the path-traced preview): the sky light cannot reach under the
                // helmet, the arms, into the folds; the key light only partly (no shadow maps below Ultra), reflections as the sky
                float occ = saturate(i.occ), ao = 1.0 - occ;
                float3 amb = ShadeSH9(float4(n, 1.0)) * ao;
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(n, H)), 8.0 + 56.0 * gloss) * gloss * saturate(nl * 4.0) * (0.25 + 1.25 * gloss) * ush;
                float nv = saturate(dot(n, V));
                float fr = 1.0 - nv; fr *= fr;
                float3 R = reflect(-V, n);
                float3 refl = ShadeSH9(float4(R, 1.0)) * (gloss * gloss) * (0.15 + 0.6 * fr) * ao * (1.0 - 0.88 * hd);
                // lacquer (helmet shell, visor): two studio soft boxes in the reflection, an overhead strip and a side panel
                float lac = saturate((gloss - 0.55) * 3.0);
                float box = smoothstep(0.78, 0.92, R.y) * (1.0 - smoothstep(0.22, 0.40, abs(R.x)))
                          + 0.5 * smoothstep(0.80, 0.93, R.x) * (1.0 - smoothstep(0.15, 0.35, abs(R.y)));
                refl += box * lac * (0.30 + 0.30 * fr) * (0.5 * _LightColor0.rgb + 0.3) * (1.0 - 0.85 * hd);   // (a design's paint keeps its colour: the studio boxes only touch it lightly)
                // fabric sheen: soft light skimming the cloth at grazing angles, tinted by the cloth (matte parts only)
            #if defined(F2_ULTRA_SHADOWS)
                float kocc = 1.0 - 0.2 * occ;    // (Ultra: real shadows on the key light, only the folds' share)
            #else
                // the folds' share of the occlusion, and the helmet's / arms' soft capsule shadows (PeopleCapsules.cs; the
                // point moved 2.5 cm out along its normal so a capsule a little bigger than the cloth does not shade it)
                float kocc = (1.0 - 0.3 * occ) * F2Capsules(i.wp + N0 * 0.025, L);
            #endif
                float3 sheen = alb * (fr * fr * 0.5 + fr * 0.12) * (diff * kocc * _LightColor0.rgb * 0.6 + amb * 0.5) * matte;   // (softer: the previews' cloth has no velvet rim)
                float3 lit = (diff * kocc * _LightColor0.rgb + amb * 0.9) * (0.35 + 0.65 * cav) * (1.0 - 0.25 * hd);   // (ambient 1.1 -> 0.9: more shape from the key light, less flat fill; a design's paint a little less lit: saturated colours stay below the shoulder)
                // (Adi: "the chest sides look off": the white side panels, side-on to the camera and lit as brightly as
                // the front by the studio's rims, read as holes cut through to the page) matte cloth turning away from
                // the camera falls off a little, as round a form under a soft box
                float form = lerp(1.0, 0.80 + 0.20 * sqrt(nv), matte);
                float3 hl = lerp(_LightColor0.rgb, min(_LightColor0.rgb, 1.0), hd);   // (a design's highlight: never brighter than the paint)
                float3 col = alb * lit * form + sheen * cav + (spec * kocc * hl + refl) * cav + fr * 0.04 * amb;
                // the helmet design's mirror visor (People2Helm.cginc): a dichroic gradient with a sun strip, not the flat smoked glass
                UNITY_BRANCH if (i.hv.z > 0.5 && _Pal[23].w > 1.5)
                {
                    float3 e = ShadeSH9(float4(R, 1.0)) * 0.9 * ao + box * (0.5 * _LightColor0.rgb + 0.3) * 1.8;
                    col = F2VisorColour(i.pal.rgb, _Pal[23].rgb, saturate(i.hv.y), R, nv, diff * kocc, e, spec * kocc * _LightColor0.rgb);
                }
                // a camera's shoulder (Adi: under the bright menu light the suit looked flat and fake, the red at full
                // strength and the white blown out): the brightest channel rolls off above 0.5 towards 0.88 with the hue
                // kept, so lit white still shows its folds, and strong highlights lose a little colour as on film
                // (worked out as the grade will see it, after its exposure, so the bright menu grade cannot clip it again)
                float ex = max((float)_GradeExposure, 0.05);
                float3 cg = col * ex;
                float m = max(cg.r, max(cg.g, cg.b)) + 1e-4;
                float e = max(m - 0.5, 0.0);
                // (matte cloth rolls off sooner, as the film-like previews: knee 0.45 towards 0.78; lacquer keeps 0.5 -> 0.88)
                float kn = lerp(0.5, 0.45, matte), cl = lerp(0.38, 0.33, matte);
                e = max(m - kn, 0.0);
                float m2 = m - e + cl * (1.0 - exp(-e / cl));
                cg *= m2 / m;
                cg = lerp(cg, float3(m2, m2, m2), lerp(0.25, 0.4, matte) * saturate(e * 1.5) * (1.0 - 0.7 * hd));   // (lacquered paint keeps its colour in the highlights)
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
