// The cars' sun shadow on the road, every graphics level: the PROJECTION FORMULA. A copy of the car (car_far's shape,
// positions only, built once and shared: CarModel.ShadowMesh) is drawn with this shader, which slides every vertex
// along the sun's ray onto the ground plane under the car:   p_road = p - L * height(p) / dot(n, L)
// That is exactly the shadow a ray tracer finds on a flat road (tested offline: 0.00 % of the shadow differs), so the
// copy keeps only the triangles that can ever shape it (Tools/Shadow/bake_car_shadow.py: ~23 % fewer, same shadow).
// No shadow map, no texture, no render target: one draw of positions per near car.
// Edge: crisp, as the real thing. The sun's disc softens a car's road shadow by only ~1 % (38 deg sun) to ~3-5 %
// (8-13 deg) at its far tips, and the old fakes (a lighter rim pushed out round the car, fading with distance and with
// height, the rear wing squashed down) all moved it further from the truth: none of them are here.
// The sky light the car hides (the dark under and round it) is the contact quad's job (CarBlob.shader), which reads
// this pass's stencil bit to know where the sun is blocked too.
//  _ShadowPlane: xyz = ground normal, w = -dot(normal, point on the ground)       (world space, metres)
//  _ShadowSun:   xyz = towards the sun (unit), w = strength 0..1 (cloud, rain, the car lifted, the car in baked shade)
// Shade: a MULTIPLY (DstColor) by the same ratio the baked shade has on the road, worked out per vertex from the road's
// mean ambient (_F2RoadAmb, RoadShadow.cs) and sun (_F2SunLin) through the grade: graded(ambient) / graded(ambient + sun),
// so a car's shadow and a tree's shadow on the asphalt are the same darkness and the same cool blue-grey.
// A stencil bit makes every pixel darken once only, however many of the car's triangles (or other cars' shadows) land on it.
// Everything is float (no half compares: the min-precision bytecode fallback).
Shader "F2/CarShadow"
{
    Properties
    {
        _ShadowCol ("Fallback shade ratio (no road data)", Color) = (0.50, 0.55, 0.66, 1)
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Grade.cginc"

    float4 _ShadowCol, _ShadowPlane, _ShadowSun;
    float4 _F2RoadAmb, _F2SunLin;

    struct v2f { float4 pos : SV_POSITION; float4 col : TEXCOORD0; };

    v2f vertShadow(float4 vertex : POSITION)
    {
        v2f o;
        float3 wp = mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0)).xyz;
        float3 n = _ShadowPlane.xyz, l = _ShadowSun.xyz;
        float h = max(dot(n, wp) + _ShadowPlane.w, 0.0);       // height above the ground (parts below it: on it)
        float t = h / max(dot(n, l), 0.1);                     // along the sun's ray down to the ground
        float3 p = wp - l * t;
        p -= n * (dot(n, p) + _ShadowPlane.w);                 // exactly on the plane (also under a grazing sun)
        p += n * (0.02 + 0.003 * t);                          // a hair above the road: no z-fight on slopes ahead
        o.pos = mul(UNITY_MATRIX_VP, float4(p, 1.0));
        float fog = 1.0;
        #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
            UNITY_CALC_FOG_FACTOR(o.pos.z);
            fog = saturate(unityFogFactor);
        #endif
        // the baked shade's ratio on the road, through the grade (a mid asphalt albedo)
        float3 ratio = _ShadowCol.rgb;
        if (_F2RoadAmb.w > 0.05)
        {
            float3 amb = _F2RoadAmb.rgb * 0.13, lit = amb + _F2SunLin.rgb * (_F2RoadAmb.w * 0.13);
            float3 gs = F2Grade((half3)amb), gl = F2Grade((half3)lit);
            ratio = saturate(gs / max(gl, 1e-3));
        }
        o.col = float4(lerp(float3(1.0, 1.0, 1.0), ratio, saturate(_ShadowSun.w) * fog), 1.0);
        return o;
    }
    float4 frag(v2f i) : SV_Target { return i.col; }
    ENDCG

    SubShader
    {
        // after every opaque (the road and the cars write depth first), before the clouds and the contact quads
        Tags { "Queue"="Transparent-110" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="Always" }
            Blend DstColor Zero
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1
            Stencil
            {
                Ref 64
                ReadMask 64
                WriteMask 64
                Comp NotEqual
                Pass Replace
            }
            CGPROGRAM
            #pragma vertex vertShadow
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #pragma multi_compile __ F2_GRADE_LOW
            ENDCG
        }
    }
    Fallback Off
}
