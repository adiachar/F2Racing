// The pit road: the pit lane and its entry / exit roads (Trackside.PitSurface), drawn with the track's own asphalt
// (Road.cginc compiled with ROAD_PIT): the same tone, grain, dust, repair patches, sealed cracks, rubber, sun sheen and
// sharp shadow mask as the track, so the pit lane reads as part of the circuit and not as a separate dark patch.
// Mesh data (Trackside builds it):
//   uv0 = the track's coordinates (lateral from the centreline m, + = left; metres along the lap 0..lap): the shadow
//         mask and RoadShadow's split of the baked light are in track space
//   uv2 = (the pit road's driving line offset from its centre m, rubber 0..1)
//   uv3 = edge dirt (left, right) 0..1
//   uv4 = the pit road's own coordinates: lateral from its centre (m, - = the track side), metres along it, its half
//         width (m), line flags (the inner edge's line 0..1, + 2 on the lane: both edges and the divider)
// White lines 0.15..0.40 m in from both edges (the inner one only once the road has left the track); no kerbs, no grid,
// no start line. The material is a copy of the track's (WorldBuilder), so every circuit's tone and wear carry over.
// Same two levels as Road.shader (RoadSurface.cs sets both): LOD 300 Medium / High, LOD 150 Low.
Shader "F2/RoadPit"
{
    Properties
    {
        _MainTex ("Unused (Fallback only)", 2D) = "gray" {}
        _Asphalt ("Asphalt colour", Color) = (0.34, 0.34, 0.35, 1)
        _Dust ("Dusty edge colour", Color) = (0.50, 0.48, 0.45, 1)
        _Paint ("Paint", Color) = (0.93, 0.93, 0.90, 1)
        _HalfWidth ("Unused (per vertex)", Float) = 6
        _Loops ("Timing loops: pitch (m), sector 1 end (m), sector 2 end (m), street circuit (1/0)", Vector) = (100000, -10000, -10000, 0)
        _SunDir ("Towards the sun", Vector) = (0, 1, 0, 0)
        _SunCol ("Sun sheen colour", Color) = (1, 0.95, 0.86, 1)
        _Look ("Gains: grain, clusters, drifts, mottle (RoadLook)", Vector) = (0.6, 0.45, 0.14, 0.06)
        _Wear ("Wear per circuit: repair patches, rubber, sealed cracks, off-line dust (0..1)", Vector) = (0.5, 1, 0.5, 0.5)
    }

    // Medium / High
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile __ FOG_LINEAR
            #pragma target 3.0
            #define ROAD_HQ 1
            #define ROAD_PIT 1
            #include "Road.cginc"
            ENDCG
        }
    }
    // Low: one texture read, no grain, no sheen
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 150
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile __ F2_GRADE_LOW
            #pragma multi_compile __ FOG_LINEAR
            #pragma target 3.0
            #define ROAD_PIT 1
            #include "Road.cginc"
            ENDCG
        }
    }
    Fallback "F2/Baked"
}
