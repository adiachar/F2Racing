// Outer face of a wheel, drawn as one quad (2 triangles) over the modelled rim (player car only; CarModel).
// A real open F1 wheel face (Adi, 2026-12-05, from a photo: "no cover, the pit crew must reach the nut"): satin black rim
// lip, ten straight spokes, the dark brake disc and drum between them, and a small plain centre nut. All drawn from the
// face's own coordinates (no texture), opaque, so it also hides the modelled rim's rough geometry behind it.
//  * at speed (_Blur 0..1) the spokes smear: the share of the ring they cover takes their place, with fine concentric
//    streaks, so fast wheels stop strobing; the brake glow (_Glow) shows through between the spokes (always).
//  * shaded as curved surfaces although the quad is flat: the normal leans with the position on the face (the rim a
//    dish, the hub a dome), so the sky reflection (probe) and the sun highlight slide across them as the car moves.
// The quad turns with the wheel. uv: -1..1 across the rim face.
Shader "F2/CarWheelFace"
{
    Properties
    {
        _Color ("Rim, spokes and hub colour", Color) = (0.012, 0.012, 0.014, 1)
        _Cover ("Brake disc / drum colour", Color) = (0.02, 0.02, 0.023, 1)
        _Blur ("Spin blur", Range(0, 1)) = 0
        _Glow ("Brake glow", Color) = (0, 0, 0, 0)
        _Dust ("Brake dust", Range(0, 1)) = 0
        _CoverR ("Cover radius (share of the face)", Range(0, 1)) = 0.5
        _Ghost ("Ghost fade (penalty, CarGhost.cs)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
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
            half4 _Color, _Cover; half4 _Glow; half _Blur, _Dust, _CoverR;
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
                float px = max(fwidth(i.uv.x), fwidth(i.uv.y)); // one pixel in face units (taken before any discard)
                float r = length(i.uv);
                float edgeA = 1.0 - smoothstep(1.0 - 1.5 * px, 1.0, r);
                if (edgeA <= 0.0) discard;
                float a = atan2(i.uv.y, i.uv.x);
                // ten straight spokes (wider at the hub, a small fillet where they meet the rim lip), the hub with its nut, the rim lip.
                // Everything is in float: masks and compares never go through half.
                float dA = abs(frac(a * 1.5915494 + 0.5) - 0.5) * 0.62831853; // angle to the nearest spoke's centre line
                float arc = dA * r;                                          // distance across the spoke
                float hw = lerp(0.075, 0.036, smoothstep(0.16, 0.93, r)) + 0.03 * smoothstep(0.84, 0.93, r);
                float spoke = 1.0 - smoothstep(hw - px, hw + px, arc);
                float hubM = 1.0 - smoothstep(0.17 - px, 0.19 + px, r);
                float lipM = smoothstep(0.915 - px, 0.93 + px, r);
                // at speed the spokes smear: the share of the ring they cover (10 spokes of width 2 hw) takes their place
                float spokeAvg = saturate(hw * 3.1831 / max(r, 0.2));
                float solid = lerp(max(max(spoke, hubM), lipM), max(max(spokeAvg, hubM), lipM), _Blur * 0.92);
                float disc = smoothstep(0.28, 0.4, r) * (1.0 - smoothstep(0.82, 0.9, r)); // the brake disc seen between the spokes
                float nutM = 1.0 - smoothstep(0.075 - px, 0.075 + px, r);
                float nutRing = smoothstep(0.075, 0.09, r) * (1.0 - smoothstep(0.1, 0.115, r));
                // curved-surface normal: uv.x runs along the quad's local z, uv.y along its local y (a shallow dish; the hub a dome)
                half3 n0 = normalize(i.n);
                half3 tz = UnityObjectToWorldDir(float3(0, 0, 1)), ty = UnityObjectToWorldDir(float3(0, 1, 0));
                half3 N = normalize(n0 + (tz * i.uv.x + ty * i.uv.y) * lerp(-0.35, 0.3, hubM));
                half3 V = normalize(_WorldSpaceCameraPos.xyz - i.wp);
                half3 L = normalize(_WorldSpaceLightPos0.xyz);
                half ndl = saturate(dot(N, L));
                half3 R = reflect(-V, N);
                half3 env = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, R, 2.0), unity_SpecCube0_HDR);
                half3 envSH = ShadeSH9(half4(R, 1)) * 0.9;
                env = max(env, envSH);
                half grL = dot(envSH, half3(0.2126, 0.7152, 0.0722));
                half3 gr = max(_GroundRefl.rgb, half3(grL, grL, grL)); // (as CarPaint)
                env = lerp(env, gr, 1.0 - smoothstep(-0.2, 0.015, R.y));
                env *= lerp(0.35, 1.0, _CarLit);
                float nh = saturate(dot((float3)N, (float3)normalize(L + V)));
                half3 sun = _LightColor0.rgb * (half)F2UltraShadow(i.wp, (float3)n0, (float)dot(n0, L)); // Ultra: bodywork / suspension shadows on the wheel (1 below Ultra)
                half3 light = ndl * sun + i.amb;
                half x = 1.0 - saturate(dot(N, V)), x2 = x * x;
                half fr = 0.04 + 0.6 * x2 * x2;
                // spokes, hub and rim lip: satin black metal (little diffuse, a faint sky sheen, a soft highlight)
                half3 spokeC = _Color.rgb * light + env * fr + (half)pow(nh, 60.0) * ndl * 0.25 * sun;
                // between the spokes: the dark brake disc and drum, shadowed under the lip; a little brake dust lightens it
                half3 dcol = (_Cover.rgb * (0.55 + 0.9 * (half)disc) + 0.02 * _Dust) * lerp(1.0, 0.45, smoothstep(0.78, 0.92, r));
                half3 depthC = dcol * (i.amb + ndl * sun * 0.25);
                half streak = 0.9 + 0.1 * sin(r * 70.0) * sin(r * 23.0 + 1.3);
                depthC *= lerp(1.0, streak, _Blur);
                depthC += _Glow.rgb * (half)disc * (0.8 + 0.4 * _Blur);          // the brake glow shows through the spokes
                half3 col = lerp(depthC, spokeC, (half)solid);
                // the centre nut: a small plain metal nut in a dark ring (the wheel is serviced through it)
                half3 nutC = half3(0.2, 0.21, 0.23) * light * 0.6 + env * 0.6 + (half)pow(nh, 120.0) * ndl * 0.6 * sun;
                col = lerp(col * lerp(1.0, 0.5, (half)nutRing), nutC, (half)nutM);
                half alpha = (half)edgeA;
                #if defined(F2_GHOST)
                F2GhostClip(i.pos.xy, _Ghost); col = (half3)F2GhostTint((float3)col, _Ghost, (float)x2); // ghost (CarGhost.cginc)
                #endif
                fixed4 c = fixed4(col, alpha);
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.rgb = F2Grade(c.rgb); // colour grade + tone curve (Grade.cginc)
                return c;
            }
            ENDCG
        }
    }
}
