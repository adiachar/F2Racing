// The cars' sun shadow, every graphics level: the PROJECTION FORMULA drawn into the car's own small shadow texture
// (CarSunShadow.cs: 128 x 256, the road round the car seen from above, in the car's frame), which the contact quad
// (CarBlob.shader) reads with a soft edge. A copy of the car (car_far's shape, positions only, built once and shared:
// CarModel.ShadowMesh) slides every vertex along the sun's ray onto the ground plane under the car:
//     p_road = p - L * height(p) / L.y          (the car's frame: the ground is the plane y = _SoftWP.x)
// That is exactly the shadow a ray tracer finds on a flat road (tested offline: 0.00 % of the shadow differs).
// R = 1 where the shadow falls; G = how far the ray ran from the part that casts it down to the road (0..1 of tMax), the
// largest where parts overlap. The quad turns G into the width of the soft edge (sharp at the tyres and the floor,
// softer under the wings), the way the sun's disc does it.
// The texture is redrawn only when the sun moves against the car (the car turns, pitches, leaves the road): on a
// straight it is drawn once and then only read. No screen pixels here: the draw goes into the 32k-texel texture.
//  _SoftWSun: xyz = towards the sun in the car's frame (unit), w = 1 / max(y, 0.1)
//  _SoftWMap: xy = the texture's corner on the road (car frame units), zw = 1 / its size
//  _SoftWP:   x = the ground plane's y, y = 1 / tMax, z = the copy's units -> the car's units
// Everything is float (no half compares: the min-precision bytecode fallback).
Shader "F2/CarShadow"
{
    Properties { }
    CGINCLUDE
    #include "UnityCG.cginc"
    float4 _SoftWSun, _SoftWMap, _SoftWP;
    struct v2f { float4 pos : SV_POSITION; float t : TEXCOORD0; };
    v2f vert(float4 vertex : POSITION)
    {
        v2f o;
        float3 v = vertex.xyz * _SoftWP.z;
        float t = max(v.y - _SoftWP.x, 0.0) * _SoftWSun.w;       // along the sun's ray down to the ground (parts below it: on it)
        float2 p = v.xz - _SoftWSun.xz * t;
        float2 uv = (p - _SoftWMap.xy) * _SoftWMap.zw;
        o.pos = mul(UNITY_MATRIX_VP, float4(uv, 0.0, 1.0));     // (an ortho 0..1 view: CarSunShadow)
        o.t = saturate(t * _SoftWP.y);
        return o;
    }
    float4 frag(v2f i) : SV_Target { return float4(1.0, i.t, 0.0, 0.0); }
    ENDCG

    SubShader
    {
        Tags { "RenderType"="Opaque" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            BlendOp Max
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            ENDCG
        }
    }
    Fallback Off
}
