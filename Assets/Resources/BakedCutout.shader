// See-through world surfaces (debris and catch fences) with lighting baked into the vertex colours, like Baked.shader:
// one texture read and an alpha test per pixel, both faces drawn, fog kept. Trackside.cs swaps fence materials to it
// after LightBake has lit them; the tree cards fall back to it (Foliage.shader). Edges: alpha to coverage (MSAA)
// on an alpha sharpened to a one-pixel ramp at the cut-off; without MSAA the clip keeps the hard cut-out.
Shader "F2/BakedCutout"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.5
        _Veil ("Distance veil (fences)", Range(0,1)) = 0
        _Mean ("Mean coverage of the wire mesh (fences)", Range(0,1)) = 0.45
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "IgnoreProjector"="True" }
        LOD 100
        Cull Off
        AlphaToMask On
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile __ F2_GRADE_LOW // Low graphics level: cheap grade (Grade.cginc)
            #pragma multi_compile __ FOG_LINEAR // the game only uses linear fog (Sky.cs): 2 variants, not 4 (multi_compile_fog)
            #include "UnityCG.cginc"
            #include "Grade.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                float2 dz : TEXCOORD3; // x: view depth (m) / lens zoom (the fence veil also grows with distance); y: 0..1 long lens
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            fixed _Cutoff;
            float4 _MainTex_TexelSize;
            float _Veil, _Mean;
            float _F2Msaa; // global, 1 while MSAA is on (TracksideLod.cs); unset = 0

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color * _Color * 2.0;
                // the veil's distance term counts how far the camera's own view puts the fence, so a zoomed lens counts
                // it nearer: a TV camera (3-55 deg) magnifies the fence and resolves its wires many times further away,
                // and a fence 40-80 m from it turned into one flat grey slab over the frame (Parkside, s=1450 TV). The
                // factor is 1 at a vertical field of view of 35 deg or wider (0.315 = tan 17.5 deg), so the chase,
                // cockpit and halo cameras (36-80 deg after the wide-screen fit) and the cube reflections are unchanged;
                // rho in the pixel shader still veils the wires wherever they get near the pixel size (grazing views).
                // y: how much of a long lens this is (0 at 35 deg and wider, 1 from ~18 deg in): the grazing veil's tone
                float zoom = max(1.0, abs(UNITY_MATRIX_P[1][1]) * 0.315);
                o.dz = float2(-UnityObjectToViewPos(v.vertex.xyz).z / zoom, saturate(zoom - 1.0));
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                float al = c.a;
                float a = (al - _Cutoff) / max(fwidth(al), 0.0001) + 0.5;
                // fences (_Veil 1): where the wire pattern gets near the pixel size (moire, crawl at speed) or far away
                // the mesh fades to one flat strip of its mean coverage (_Mean) in the wire's tint: with MSAA that is
                // the alpha-to-coverage output (an even veil), without it a fixed screen dither of the same mean (no
                // texture-locked pattern left to alias). Anisotropic: the longer screen axis of the texel footprint
                // (grazing TV views). Floats only (no half compares). The top cable is in the texture: the same.
                float2 tx = i.uv * _MainTex_TexelSize.zw;
                float2 dx = ddx(tx), dy = ddy(tx);                             // (derivatives outside the branches)
                // Uniform branches: the tree cards (_Veil 0) skip the veil, and with MSAA on (always, wherever the
                // fence is drawn: Medium / High run 4x) the screen-dither path's second hash is not computed.
                UNITY_BRANCH
                if (_Veil > 0.5)
                {
                    float rho = max(dot(dx, dx), dot(dy, dy));                 // (texels per pixel)^2 along the long axis
                    float veil = max(saturate((rho - 1.0) * 0.5), saturate((i.dz.x - 22.0) / 38.0));
                    // Seen along the track the mesh closes up: the openings shrink with the cosine of the view angle
                    // while the round wires keep their width, so a fence that is ~28 % wire face-on is a grey haze
                    // band far down the straight, not a clear pane. an = how stretched the pixel's footprint is on the
                    // texture (1 face-on, ~1 / cos at a grazing angle); f = the wire's share across one axis.
                    float det = abs(dx.x * dy.y - dx.y * dy.x);
                    float an = clamp(rho / max(det, 1e-6), 1.0, 12.0);
                    float f = 1.0 - sqrt(1.0 - _Mean);
                    float mean = min(1.0 - (1.0 - saturate(f * an)) * (1.0 - f), 0.62);
                    // a long lens (TV) sees a fence edge-on over much of its frame: the veil there rises only to 0.38
                    // (face-on still _Mean), so a fence between the camera and the cars reads as a light haze, not a
                    // grey sheet; the wide views (chase, cockpit: dz.y = 0) keep the look as it was
                    mean = lerp(mean, lerp(_Mean, max(_Mean, 0.38), saturate((an - 1.0) * 0.2)), i.dz.y);
                    float aW = saturate(a);
                    float2 sp = i.pos.xy;
                    float ign = frac(52.9829189 * frac(dot(sp, float2(0.06711056, 0.00583715)))); // screen noise 0..1
                    UNITY_BRANCH
                    if (_F2Msaa > 0.5)
                    {
                        // MSAA: coverage. 4x MSAA has only 0, 1/4, 2/4, 3/4 and 4/4 to give, so a coverage that changes
                        // over the fence would show as flat bands with stepped edges: a quarter-step of screen noise
                        // spreads each step over the pixels instead (reads as the mesh's own grain)
                        a = lerp(aW, mean + (ign - 0.5) * 0.25, veil);
                    }
                    else
                    {
                        float ign2 = frac(52.9829189 * frac(dot(sp.yx + float2(17.0, 5.0), float2(0.06711056, 0.00583715))));
                        a = lerp(step(0.5, aW), step(ign, mean), step(ign2, veil)); // no MSAA: 0 / 1 per pixel
                    }
                }
                clip(a - 0.02);
                c.a = saturate(a);
                c.rgb *= i.color.rgb;
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.rgb = F2Grade(c.rgb); // colour grade + tone curve (Grade.cginc)
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
