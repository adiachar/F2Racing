// The car's shade on the road (CarModel.ContactShadowMat), every graphics level: ONE quad under the car, two textures.
//  * the SKY the car hides (_MainTex A, ray-traced offline: Tools/Shadow/bake_car_shadow.py, car_skyshade.bytes):
//    near-black under the floor and at the tyres' contact patches, fading to nothing ~1 m round the car;
//  * the SUN it hides (_SoftTex, CarSunShadow.cs + CarShadow.shader: the projection formula drawn into a small texture
//    in the car's frame, redrawn only when the sun moves against the car). R = shadow, G = how far each part that casts
//    it is from the road along the sun's ray.
// Soft edges like the real sun's (contact hardening): a wider look round (mip 3-5) finds the mean distance to the parts
// casting the shadow there; the edge is as wide as that distance x _SoftK (the sun's disc, a little widened by the
// haze round it), and the matching mip level of the shadow texture IS that blur (the GPU's own mip filter: no taps).
// Sharp where the tyres and the floor meet the road, soft under the rear wing and at a low sun's long shadow tips.
// Cost: 1 read where the sun shadow is off; 2 where nothing casts nearby; 6 at the shadow. No stencil, one pass.
// The road's light is sky + sun:  light = 1 - k_sky x A - sun's share x cover   (each per colour, through the grade)
//  _BlobSun: x = the sun shadow's strength (0 = none / not drawn yet), y = the sun on this spot (1 = sunlit road,
//            0 = night / baked shade: all the light left is sky). Set per car (CarSunShadow).
//  _SoftRect: the quad on the road (car frame units): x0, z0, x1, z1 (the shadow texture covers it exactly)
//  _SoftP:    x = the ground plane's y, y = texels per unit, z = tMax (G = 1), w = the mip level of the look round
//  _SkyArea:  the sky texture's corner (xy) and 1 / its size (zw)
// skyShare per colour channel = graded(ambient) / graded(ambient + sun), the baked shade's own ratio on the road
// (_F2RoadAmb, RoadShadow.cs; _F2SunLin), so a car's shadow and a tree's shadow on the asphalt are the same darkness.
// The ghost fade (CarGhost.cs, penalty) pales the sky shade with _Ghost. Everything is float (no half compares).
Shader "F2/CarBlob"
{
    Properties
    {
        _MainTex ("Sky hidden by the car (A)", 2D) = "black" {}
        _SoftTex ("Sun shadow (R cover, G distance)", 2D) = "black" {}
        _Ghost ("Ghost fade (penalty, CarGhost.cs)", Range(0, 1)) = 0
        _BlobSun ("x: sun shadow strength, y: sun on the spot", Vector) = (0, 1, 0, 0)
        _ShadowCol ("Fallback shade ratio (no road data)", Color) = (0.50, 0.55, 0.66, 1)
        _SoftRect ("Quad x0 z0 x1 z1", Vector) = (-2.2, -3.6, 2.2, 3.8)
        _SoftP ("plane y, texels per unit, tMax, look-round mip", Vector) = (0, 30, 2, 4)
        _SkyArea ("Sky texture corner, 1/size", Vector) = (-2.2, -3.6, 0.22727, 0.13514)
        _SoftK ("Edge width per unit of distance, min width", Vector) = (0.05, 0.01, 0, 0)
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Grade.cginc"
    sampler2D _MainTex, _SoftTex; float4 _SoftTex_TexelSize; float _Ghost;
    float4 _BlobSun, _ShadowCol, _SoftRect, _SoftP, _SkyArea, _SoftK;
    float4 _F2RoadAmb, _F2SunLin;
    struct appdata { float4 vertex : POSITION; };
    struct v2f
    {
        float4 pos : SV_POSITION;
        float4 uv : TEXCOORD0;      // xy: sky texture, zw: sun shadow texture
        float3 kSun : TEXCOORD1;    // sunlit: the sky's share of the whole light
        float3 kShadow : TEXCOORD2; // in the sun shadow: the sky's share of what is left
        float3 shadowMul : TEXCOORD3; // the sun shadow itself
        UNITY_FOG_COORDS(4)
    };
    // the sky's share of the road's light, through the grade
    float3 SkyShare()
    {
        float3 r = _ShadowCol.rgb;
        if (_F2RoadAmb.w > 0.05)
        {
            float3 amb = _F2RoadAmb.rgb * 0.13, lit = amb + _F2SunLin.rgb * (_F2RoadAmb.w * 0.13);
            r = saturate(F2Grade((half3)amb) / max(F2Grade((half3)lit), 1e-3));
        }
        return r;
    }
    v2f vert(appdata v)
    {
        v2f o;
        float2 q = v.vertex.xy + 0.5;                           // the quad's corner, 0..1
        float2 xz = lerp(_SoftRect.xy, _SoftRect.zw, q);        // on the road, car frame
        // 2 cm over the ground plane (the transform), and a hair more far from the car: no z-fight on slopes ahead
        float lift = 0.003 * max(length(xz) - 3.0, 0.0);
        o.pos = UnityObjectToClipPos(float4(xz.x, xz.y, -(_SoftP.x + lift), 1.0)); // (the quad lies flat: object y -> car z, -z -> up)
        o.uv = float4((xz - _SkyArea.xy) * _SkyArea.zw, q);
        UNITY_TRANSFER_FOG(o, o.pos);
        float3 r = SkyShare();
        float s = saturate(_BlobSun.x), on = saturate(_BlobSun.y), g = 1.0 - 0.6 * _Ghost;
        o.kShadow = r / max(r + (1.0 - s) * (1.0 - r), 1e-3) * g;
        o.kSun = lerp(float3(1.0, 1.0, 1.0), r, on) * g;
        o.shadowMul = lerp(float3(1.0, 1.0, 1.0), r, s);
        return o;
    }
    float4 frag(v2f i) : SV_Target
    {
        float a = tex2D(_MainTex, i.uv.xy).a;
        float c = 0.0;
        if (_BlobSun.x > 0.001)
        {
            float2 b = tex2Dlod(_SoftTex, float4(i.uv.zw, 0.0, _SoftP.w)).rg;   // look round: is anything casting here?
            if (b.r > 0.002)
            {
                float t = b.g / b.r * _SoftP.z;                                  // mean distance to the casting parts
                float w = max((t * _SoftK.x + _SoftK.y) * _SoftP.y, 1.0);       // edge width in texels (at least one)
                // four bilinear reads one mip finer, on a rotated grid as wide as the edge: a smooth ramp with no
                // stair steps (one read of the matching mip shows its texel grid as blocks along slanted edges)
                float lod = max(log2(w) - 1.0, 0.0);
                float2 d1 = float2(0.5, 0.25) * w * _SoftTex_TexelSize.xy, d2 = float2(-0.25, 0.5) * w * _SoftTex_TexelSize.xy;
                c = 0.25 * (tex2Dlod(_SoftTex, float4(i.uv.zw + d1, 0.0, lod)).r + tex2Dlod(_SoftTex, float4(i.uv.zw - d1, 0.0, lod)).r
                          + tex2Dlod(_SoftTex, float4(i.uv.zw + d2, 0.0, lod)).r + tex2Dlod(_SoftTex, float4(i.uv.zw - d2, 0.0, lod)).r);
            }
        }
        float3 m = lerp(1.0 - i.kSun * a, i.shadowMul * (1.0 - i.kShadow * a), c);
        float4 col = float4(m, 1.0);
        UNITY_APPLY_FOG_COLOR(i.fogCoord, col, float4(1.0, 1.0, 1.0, 1.0)); // (a multiply: fog fades it to 1)
        return col;
    }
    ENDCG
    SubShader
    {
        // after every opaque (the road and the cars write depth first)
        Tags { "Queue"="Transparent-110" "IgnoreProjector"="True" "RenderType"="Transparent" "DisableBatching"="True" }
        LOD 100
        Pass
        {
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend DstColor Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #pragma multi_compile __ F2_GRADE_LOW
            ENDCG
        }
    }
}
