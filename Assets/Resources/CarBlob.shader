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
// Shade: the sun shadow shows only where the road itself is sunlit, read per pixel from the road's sun-shadow mask
// (_F2RoadShadow, RoadShadow.cs, as Road.cginc / Ground.cginc read it): under a tree's dapples the car's shadow is cut
// by the flecks like the real one (one more read). _SoftTrk / _SoftTrkB: the track's frame at the car (CarSunShadow).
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
        _SoftTrk ("Track point x z, its distance along, w 1 = road mask on", Vector) = (0, 0, 0, 0)
        _SoftTrkB ("Track tangent xz, left normal xz", Vector) = (1, 0, 0, 1)
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Grade.cginc"
    sampler2D _MainTex, _SoftTex; float4 _SoftTex_TexelSize; float _Ghost;
    float4 _BlobSun, _ShadowCol, _SoftRect, _SoftP, _SkyArea, _SoftK, _SoftTrk, _SoftTrkB;
    float4 _F2RoadAmb, _F2SunLin;
    float _F2SkyShadeOld; // (global, shots only: DebugShots skyao=0)
    sampler2D _F2RoadShadow; float4 _F2RoadShadowP, _F2RoadShadowQ; // (RoadShadow.cs globals)
    struct appdata { float4 vertex : POSITION; };
    struct v2f
    {
        float4 pos : SV_POSITION;
        float4 uv : TEXCOORD0;      // xy: sky texture, zw: sun shadow texture
        float3 r : TEXCOORD1;       // the sky's share of a sunlit road's light (SkyShare)
        float4 sk : TEXCOORD2;      // x: sun shadow strength, y: sun on the spot, z: ghost keep, w: road mask on
        float2 trk : TEXCOORD3;     // the road mask's frame: lateral offset (m, + left), distance along the lap (m)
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
        // On the road. The transform sits 2 cm over the car's ground plane, but the asphalt is laid 3 cm over the ground
        // (WorldBuilder: the road at H + 0.03): the quad lay ~1 cm UNDER it and only the depth offset showed it, so
        // patches of the shade came and went with the view angle and the road's shape ("shadow flicking, sometimes
        // invisible", Adi). Now up 1.2 cm to the asphalt, and drawn 2.5 cm nearer the camera along its own ray (the same
        // pixels, only the depth moves): in front of the road's mesh from every view. A hair more far from the car.
        float lift = 0.012 + 0.003 * max(length(xz) - 3.0, 0.0);
        float3 wp = mul(unity_ObjectToWorld, float4(xz.x, xz.y, -(_SoftP.x + lift), 1.0)).xyz; // (the quad lies flat: object y -> car z, -z -> up)
        float3 tc = _WorldSpaceCameraPos - wp;
        o.pos = UnityWorldToClipPos(wp + tc * (0.025 / max(length(tc), 0.1)));
        o.uv = float4((xz - _SkyArea.xy) * _SkyArea.zw, q);
        UNITY_TRANSFER_FOG(o, o.pos);
        o.r = SkyShare();
        o.sk = float4(saturate(_BlobSun.x), saturate(_BlobSun.y), 1.0 - 0.6 * _Ghost, _SoftTrk.w);
        float2 w = wp.xz - _SoftTrk.xy;
        o.trk = float2(dot(w, _SoftTrkB.zw), _SoftTrk.z + dot(w, _SoftTrkB.xy));
        return o;
    }
    // the road's sun visibility here (1 sunlit .. 0 shade), read as Ground.cginc reads the mask (fine zone, then coarse)
    float RoadSun(float2 trk)
    {
        float al = abs(trk.x);
        float gu = (al < _F2RoadShadowQ.x || _F2RoadShadowQ.y <= 0.0) ? al * _F2RoadShadowP.z : _F2RoadShadowQ.z + (al - _F2RoadShadowQ.x) * _F2RoadShadowQ.y;
        float2 sp = float2((trk.x < 0.0 ? -gu : gu) + 0.5, trk.y * _F2RoadShadowP.x);
        float2 sgx = ddx(sp), sgy = ddy(sp);
        float strips = 1.0 / max(_F2RoadShadowP.y, 1e-4);
        float strip = floor(sp.y); strip -= strips * floor(strip / strips); // (the lap wraps at the line)
        float2 suv = float2((strip + saturate(sp.x)) * _F2RoadShadowP.y, frac(sp.y));
        float2 gsc = float2(_F2RoadShadowP.y, 1.0) * 1.5;
        return tex2Dgrad(_F2RoadShadow, suv, sgx * gsc, sgy * gsc).r;
    }
    float4 frag(v2f i) : SV_Target
    {
        float a = tex2D(_MainTex, i.uv.xy).a;
        float c = 0.0;
        float rs = i.sk.w > 0.5 ? RoadSun(i.trk) : 1.0;
        float s = i.sk.x * rs, on = i.sk.y * rs;   // a shaded patch of road: no sun to take away, the sky shade only
        // In shade (trees, stands, overcast, rain, night) the sky shade is the only shadow the car casts, and the bake's
        // thin tail (0.2 just behind the diffuser, 0.08 half a metre on) hardly showed: the car looked parked on the road
        // with no shadow at all; a light one was not enough either (Adi: "the shadows should be darker"). In shade the
        // light comes in low, between the trees and from the bright road round the car, so a car hides much more of it
        // than of the open sky: drawn as a dark, soft shadow, 1 - (1 - a')^10, black under the floor and the diffuser,
        // dark round the tyres, fading out ~0.5 m from the car. a' drops the bake's faint far tail (< 0.05: it is cut
        // at the texture's edge, ~0.2 m from it at most 0.043, so the 10th power would draw the quad's outline).
        // Faded back to the plain bake as the spot comes into the sun, where the sun shadow carries the shape (a strong
        // sky shade there reads as a dirty halo). ALU only. _F2SkyShadeOld = 1: the plain bake (shots, skyao=0).
        float ab = 1.0 - saturate((a - 0.05) * (1.0 / 0.95));
        float ab2 = ab * ab, ab4 = ab2 * ab2;
        a = lerp(1.0 - ab4 * ab4 * ab2, a, saturate(on + _F2SkyShadeOld));
        if (s > 0.001)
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
        // light = sky x (1 - a) + sun x (1 - c): the sky's share here is kSun (1 in shade, r in full sun), the car takes
        // the sun's share s x (1 - r) where its sun shadow lies. (The old mix weighed the sky shade inside the sun
        // shadow by r even where the road had no sun, so in shade the sky shade faded wherever the car's faint sun
        // shadow lay; in full sun the two are the same.)
        float3 r = i.r;
        float3 kSun = lerp(float3(1.0, 1.0, 1.0), r, on);
        float3 m = 1.0 - kSun * (a * i.sk.z) - (c * s) * (1.0 - r);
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
