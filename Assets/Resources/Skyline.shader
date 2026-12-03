// The real far horizon round the circuit (FarSkyline.cs): one band of mountains drawn like the sky.
// The mesh holds directions (sin bearing, tan elevation, cos bearing); the vertex shader puts them round the camera
// that renders it and at the far plane's depth, so with ZTest on (no depth write) every real object covers the band
// and it only fills sky pixels. Queue: right after the cloud / haze dome (Clouds.shader, Transparent-100), so the haze
// band does not wash over it; the sun glare (Transparent-90) and everything later draw on top.
// Colour, per vertex only (the fragment shader passes it on): the land colour as a multiplier of the live fog colour
// (unity_FogColor: follows weather, evening and night), aerial perspective by the ridge's effective haze distance
// against the live linear fog end (unity_FogParams: rain pulls the fog in and the mountains fade into it), then the
// colour grade (Grade.cginc) like every world shader. Blend: alpha only feathers the ridge line (0.06 degree).
// Vertex data: TEXCOORD0 = land colour multiplier (rgb, vs the reference haze FarSkyline.FogRef) and alpha;
// TEXCOORD1 = (effective haze distance km, fade to the haze colour 0..1, distance km for the parallax).
// Parallax (elevation only, the bearing stays): the angles were measured from _SkyCentre (x, z; y = the eye height);
// a camera elsewhere sees a ridge d km out along the bearing at (tan * d - (camera y - eye y)) / (d - camera offset
// along the bearing), so the band's foot keeps meeting the edge of the real terrain anywhere on the lap.
// Float maths throughout (no half compares, no step()).
Shader "F2/Skyline"
{
    Properties
    {
        _Tint ("Shaded land tint (time of day; a vector: no sRGB conversion)", Vector) = (1, 1, 1, 1)
        _SkyHaze ("Haze: x = haze length (x fog end), y = clearest, z = least haze distance km", Vector) = (8, 0.75, 3, 0)
        _SkyCentre ("Where the angles were measured from (x, eye y, z)", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-99" "RenderType"="Transparent" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" "PreviewType"="Skybox" }
        LOD 100
        Pass
        {
            ZWrite Off
            ZTest LEqual
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile __ F2_GRADE_LOW // Low graphics level: cheap grade (Grade.cginc)
            #include "UnityCG.cginc"
            #include "Grade.cginc"

            float4 _Tint;
            float4 _SkyHaze;
            float4 _SkyCentre;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 land : TEXCOORD0;
                float3 info : TEXCOORD1;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                half4 col : COLOR0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                // round this camera (any camera: the race view, the trackside reflection cubes), inside its far plane
                float dist = max(v.info.z, 0.1) * 1000.0;
                float along = dot(_WorldSpaceCameraPos.xz - _SkyCentre.xz, v.vertex.xz);
                float dn = max(dist - along, dist * 0.3); // (HLSL reserves "near" / "far")
                float3 dir = float3(v.vertex.x, (v.vertex.y * dist - (_WorldSpaceCameraPos.y - _SkyCentre.y)) / dn, v.vertex.z);
                float3 wp = _WorldSpaceCameraPos.xyz + dir * (_ProjectionParams.z * 0.5);
                o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1.0));
                // at the far plane's depth (like a skybox): only pixels nothing has been drawn on pass the depth test
            #if defined(UNITY_REVERSED_Z)
                o.pos.z = o.pos.w * 0.000001;
            #else
                o.pos.z = o.pos.w * 0.999999;
            #endif
                // linear fog: unity_FogParams.z = -1 / (end - start), .w = end / (end - start)
                float fogEnd = unity_FogParams.w / max(-unity_FogParams.z, 0.0000001);
                float len = max(fogEnd, 200.0) * 0.001 * _SkyHaze.x;          // km
                float q = max(v.info.x, _SkyHaze.z) / len;
                float vis = _SkyHaze.y / (1.0 + q * q) * saturate(1.0 - v.info.y);
                float3 fogc = unity_FogColor.rgb;
                float3 c = fogc * lerp(float3(1.0, 1.0, 1.0), v.land.rgb * _Tint.rgb, vis);
                o.col = half4(F2Grade((half3)c), (half)v.land.a);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                return i.col;
            }
            ENDCG
        }
    }
    Fallback Off
}
