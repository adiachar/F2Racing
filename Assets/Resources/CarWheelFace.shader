// Outer face of a wheel, drawn as a flat opaque disc (a 32-gon fan: no alpha, no discard) over the modelled rim (player car
// only; CarModel.WheelFace). A real open F1 wheel face (Adi, 2026-12-05, from his photo: "no cover, the pit crew must reach the
// nut"): satin black rim lip with a bright anodised edge, ten bevelled spokes, the dark brake disc and drum between them
// (shadowed beside the spokes and under the lip), a hub ring and a small plain centre nut. All drawn from the face's own
// coordinates (no texture, no cube map read), so it also hides the modelled rim's rough geometry behind it.
//  * the spokes are lit as bevelled bars: each side tilts away from the spoke's centre line, so the side that faces the sun
//    catches a highlight and the other falls dark, and the lighting turns with the wheel
//  * at speed (_Blur 0..1) the spokes smear: the share of the ring they cover takes their place, with fine concentric
//    streaks, so fast wheels stop strobing; the brake glow (_Glow) shows through between the spokes (always)
//  * shaded as curved surfaces although the disc is flat: the normal leans with the position on the face (the rim a dish,
//    the hub a dome), so the sky light and the sun highlight slide across them as the car moves
// uv: -1..1 across the rim face; the disc turns with the wheel.
Shader "F2/CarWheelFace"
{
    Properties
    {
        _Color ("Rim, spokes and hub colour", Color) = (0.008, 0.008, 0.009, 1)
        _Cover ("Brake disc / drum colour", Color) = (0.03, 0.03, 0.033, 1)
        _Blur ("Spin blur", Range(0, 1)) = 0
        _Glow ("Brake glow", Color) = (0, 0, 0, 0)
        _Dust ("Brake dust", Range(0, 1)) = 0
        _Ghost ("Ghost fade (penalty, CarGhost.cs)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry+10" "RenderType"="Opaque" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #pragma multi_compile_local __ F2_GHOST // ghost twin material only (CarGhost.cs)
            #pragma multi_compile __ F2_ULTRA_SHADOWS // Ultra level only: the car's real sun shadow (UltraShadow.cs)
            #include "UnityCG.cginc"
            #include "Grade.cginc"
            #include "Lighting.cginc"
            #include "CarGhost.cginc"
            #include "UltraShadow.cginc"

            float _Ghost;
            half4 _Color, _Cover; half4 _Glow; half _Blur, _Dust;
            half4 _GroundRefl; half _CarLit;

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half3 amb : TEXCOORD1; UNITY_FOG_COORDS(2) half3 n : TEXCOORD3; float3 wp : TEXCOORD4; };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy * 2.0 - 1.0;
                o.n = UnityObjectToWorldNormal(v.normal);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.amb = ShadeSH9(half4(o.n, 1));
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Everything that is a mask or a compare is float (never half).
                float px = max(fwidth(i.uv.x), fwidth(i.uv.y)); // one pixel in face units
                float r = length(i.uv);
                float a = atan2(i.uv.y, i.uv.x);
                // ten straight spokes: sf = where we are across the spoke pitch (0 on a spoke's centre line), arc = the distance from it
                float sf = frac(a * 1.5915494 + 0.5) - 0.5;
                float arc = abs(sf) * 0.62831853 * r;
                float hw = lerp(0.10, 0.052, smoothstep(0.2, 0.9, r)) + 0.035 * smoothstep(0.8, 0.88, r); // half width: wide at the hub, a fillet at the lip
                float spoke = 1.0 - smoothstep(hw - px, hw + px, arc);
                float hubM = 1.0 - smoothstep(0.2 - px, 0.225 + px, r);
                float lipM = smoothstep(0.885 - px, 0.9 + px, r);
                // at speed the spokes smear: the share of the ring they cover (10 spokes of width 2 hw) takes their place
                float spokeAvg = saturate(hw * 3.1831 / max(r, 0.2));
                float solid = lerp(max(max(spoke, hubM), lipM), max(max(spokeAvg, hubM), lipM), _Blur * 0.92);
                float disc = smoothstep(0.3, 0.42, r) * (1.0 - smoothstep(0.76, 0.86, r)); // the brake disc between the spokes
                float nutM = 1.0 - smoothstep(0.08 - px, 0.08 + px, r);
                float nutRing = smoothstep(0.08, 0.095, r) * (1.0 - smoothstep(0.11, 0.13, r));
                // light: the surface normal leans with the position (a shallow dish; the hub a dome); no cube map read, the sky comes from the SH
                half3 n0 = normalize(i.n);
                half3 tz = UnityObjectToWorldDir(float3(0, 0, 1)), ty = UnityObjectToWorldDir(float3(0, 1, 0));
                half3 N = normalize(n0 + (tz * i.uv.x + ty * i.uv.y) * lerp(-0.35, 0.3, hubM));
                half3 V = normalize(_WorldSpaceCameraPos.xyz - i.wp);
                half3 L = normalize(_WorldSpaceLightPos0.xyz);
                half ndl = saturate(dot(N, L));
                half3 R = reflect(-V, N);
                half3 env = ShadeSH9(half4(R, 1)) * 0.9;
                half grL = dot(env, half3(0.2126, 0.7152, 0.0722));
                half3 gr = max(_GroundRefl.rgb, half3(grL, grL, grL)); // (as CarPaint)
                env = lerp(env, gr, 1.0 - smoothstep(-0.2, 0.015, R.y));
                env *= lerp(0.35, 1.0, _CarLit);
                float nh = saturate(dot((float3)N, (float3)normalize(L + V)));
                float nh2 = nh * nh, nh4 = nh2 * nh2, nh8 = nh4 * nh4, nh16 = nh8 * nh8, nh64 = nh16 * nh16 * nh16 * nh16;
                half3 sun = _LightColor0.rgb * (half)F2UltraShadow(i.wp, (float3)n0, (float)dot(n0, L)); // Ultra: bodywork / suspension shadows on the wheel (1 below Ultra)
                half3 light = ndl * sun + i.amb;
                half x = 1.0 - saturate(dot(N, V)), x2 = x * x;
                half fr = 0.04 + 0.6 * x2 * x2;
                // spokes as bevelled bars: c = 0 on the centre line .. 1 at the edge; the side that faces the sun (dl > 0) is lit, the other side dark
                float a0 = a - sf * 0.62831853;                          // angle of this spoke's centre line
                float2 across = float2(-sin(a0), cos(a0)) * (sf >= 0.0 ? 1.0 : -1.0); // face-plane direction from the centre line out to this side
                float2 l2 = float2(dot(L, tz), dot(L, ty));              // the sun in the face plane (uv axes)
                float c = saturate(arc / max(hw, 0.001));
                float bevel = clamp(1.0 + 1.3 * c * c * dot(across, l2), 0.25, 1.9);
                half3 spokeC = _Color.rgb * light * (half)bevel + env * fr + (half)nh64 * ndl * 0.25 * sun;
                // the lip's anodised edge, the hub's step ring: a thin lighter line each
                float lipEdge = smoothstep(0.95 - px, 0.965, r) * (1.0 - smoothstep(0.985, 1.0, r));
                float hubRing = smoothstep(0.215, 0.225, r) * (1.0 - smoothstep(0.235, 0.245, r));
                spokeC += (half)(lipEdge * 0.7 + hubRing * 0.4) * (_Color.rgb * 6.0 * light + env * 0.15);
                // between the spokes: the brake disc (lighter, fine grooves) and the drum, in shadow beside the spokes, under the lip and round the hub
                half groove = 0.88 + 0.12 * (half)sin(r * 150.0);
                half3 dcol = (_Cover.rgb * (0.5 + 1.1 * (half)disc * groove) + 0.02 * _Dust);
                half occ = (half)((0.5 + 0.5 * smoothstep(hw, hw + 0.08, arc)) * lerp(1.0, 0.45, smoothstep(0.7, 0.88, r)) * (0.55 + 0.45 * smoothstep(0.22, 0.36, r)));
                half3 depthC = dcol * occ * (i.amb + ndl * sun * 0.25);
                half streak = 0.9 + 0.1 * sin(r * 70.0) * sin(r * 23.0 + 1.3);
                depthC *= lerp(1.0, streak, _Blur);
                depthC += _Glow.rgb * (half)disc * (0.8 + 0.4 * _Blur);          // the brake glow shows through the spokes
                half3 col = lerp(depthC, spokeC, (half)solid);
                // the centre nut: a small plain metal nut in a dark ring (the wheel is serviced through it)
                float nh128 = nh64 * nh64;
                half3 nutC = half3(0.07, 0.072, 0.08) * light + env * 0.25 + (half)nh128 * ndl * 0.3 * sun;
                col = lerp(col * lerp(1.0, 0.5, (half)nutRing), nutC, (half)nutM);
                #if defined(F2_GHOST)
                F2GhostClip(i.pos.xy, _Ghost); col = (half3)F2GhostTint((float3)col, _Ghost, (float)x2); // ghost (CarGhost.cginc)
                #endif
                fixed4 cc = fixed4(col, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, cc);
                cc.rgb = F2Grade(cc.rgb); // colour grade + tone curve (Grade.cginc)
                return cc;
            }
            ENDCG
        }
    }
}
