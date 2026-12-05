// The car's SKY shade on the road (CarModel.ContactShadowMat), every graphics level: one quad under the car with one
// small texture, ray-traced offline (Tools/Shadow/bake_car_shadow.py: car_skyshade.bytes, A = the share of the sky the
// car hides from that road point: near-black under the floor and at the tyres' contact patches, fading to nothing
// ~1 m round the car). It does not move with the sun, so it is read, not worked out; the sun's part is
// CarShadow.shader's projection, drawn just before.
// The road's light is sky + sun. Where the car's sun shadow already fell (CarShadow's stencil bit), only sky light is
// left there, so the quad takes away its share of the sky: x (1 - A). Where the sun still reaches, the same hidden sky is
// only part of the light: x (1 - skyShare x A). Two passes split by the stencil bit, each pixel drawn once.
//  _BlobSun: x = the car's sun shadow strength (CarShadow's _ShadowSun.w: 0 = no sun blocked), y = the sun on this spot
//            (1 = sunlit road, 0 = night / baked shade: all the light left is sky). Set per car (CarModel.SunShadowFollow).
// skyShare per colour channel = graded(ambient) / graded(ambient + sun), the same ratio the sun shadow uses.
// The ghost fade (CarGhost.cs, penalty) pales it with _Ghost. Everything is float (no half compares).
Shader "F2/CarBlob"
{
    Properties
    {
        _MainTex ("Sky hidden by the car (A)", 2D) = "black" {}
        _Ghost ("Ghost fade (penalty, CarGhost.cs)", Range(0, 1)) = 0
        _BlobSun ("x: sun shadow strength, y: sun on the spot", Vector) = (0, 1, 0, 0)
        _ShadowCol ("Fallback shade ratio (no road data)", Color) = (0.50, 0.55, 0.66, 1)
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Grade.cginc"
    sampler2D _MainTex; float4 _MainTex_ST; float _Ghost;
    float4 _BlobSun, _ShadowCol;
    float4 _F2RoadAmb, _F2SunLin;
    struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 k : TEXCOORD1; UNITY_FOG_COORDS(2) };
    // the sky's share of the road's light, through the grade (as CarShadow.shader)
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
    v2f vertQuad(appdata v, float inSunShadow)
    {
        v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = TRANSFORM_TEX(v.uv, _MainTex); UNITY_TRANSFER_FOG(o, o.pos);
        float3 r = SkyShare();
        float s = saturate(_BlobSun.x), on = saturate(_BlobSun.y);
        // in the car's sun shadow: the sky's share of what is left (all of it at full strength)
        float3 kShadow = r / max(r + (1.0 - s) * (1.0 - r), 1e-3);
        // in the sun: the sky's share of the whole light (all of it at night / in baked shade)
        float3 kSun = lerp(float3(1.0, 1.0, 1.0), r, on);
        o.k = lerp(kSun, kShadow, inSunShadow) * (1.0 - 0.6 * _Ghost);
        return o;
    }
    v2f vertShadowed(appdata v) { return vertQuad(v, 1.0); }
    v2f vertSunlit(appdata v) { return vertQuad(v, 0.0); }
    float4 frag(v2f i) : SV_Target
    {
        float a = tex2D(_MainTex, i.uv).a;
        float4 c = float4(1.0 - i.k * a, 1.0);
        UNITY_APPLY_FOG_COLOR(i.fogCoord, c, float4(1.0, 1.0, 1.0, 1.0)); // (a multiply: fog fades it to 1)
        return c;
    }
    ENDCG
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        LOD 100
        ZWrite Off
        Blend DstColor Zero
        Pass // where the car's sun shadow fell (CarShadow's stencil bit)
        {
            Stencil { Ref 64 ReadMask 64 Comp Equal }
            CGPROGRAM
            #pragma vertex vertShadowed
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile __ F2_GRADE_LOW
            ENDCG
        }
        Pass // everywhere else
        {
            Stencil { Ref 64 ReadMask 64 Comp NotEqual }
            CGPROGRAM
            #pragma vertex vertSunlit
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile __ F2_GRADE_LOW
            ENDCG
        }
    }
}
