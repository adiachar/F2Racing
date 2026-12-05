// UltraShadow.cginc — real sun shadows on the cars and the drivers, Ultra and High graphics levels (UltraShadow.cs).
// UltraShadow.cs draws the cars / the menu driver into one tight depth map seen from the sun (a box of ~7 m round the
// player's car in a race, ~2.6 m round the menu driver) and switches the global keyword F2_ULTRA_SHADOWS on while that
// map is live. Without the keyword (Low, Medium, High / Ultra with Shadows off) F2UltraShadow is the constant 1 and the
// compiled shader is exactly the one before (no extra read, no extra ALU).
//
// Use (a ForwardBase pass lit by the main directional light):
//   #pragma multi_compile __ F2_ULTRA_SHADOWS
//   #include "UltraShadow.cginc"
//   float sh = F2UltraShadow(worldPos, geometricNormal, dot(geometricNormal, L)); // 1 lit .. 0 in shadow
//   multiply the SUN terms by sh (diffuse and highlight), never the sky / ambient terms.
//   (The cars' shadows on the road are CarShadow.shader's projection on every level: no ground receivers here.)
//
// Filter: 9 hardware-PCF reads (each a bilinear 2x2 compare) at one-texel steps, weighted 1-2-1: a smooth, stable soft
// edge about three texels wide (~1.5 cm on the car, ~4 mm on the menu driver), no noise, no shimmer. High
// (_F2UShadowParams.w = 1, its 1024 map): 4 reads half a texel apart, the same kernel when centred (~1.3 cm edge).
// Pixels turned from the sun or outside the box read nothing (a branch: whole rival cars and the shade side skip it).
// Bias: the point is moved along its normal by 1-3 texels (more at grazing light) and one texel towards the sun, so
// lit surfaces never shadow themselves (acne); the menu adds a slope bias towards the light as wide as the filter's
// reach x tan(angle) (_F2UShadowDir.w: the hero's fingers in close-up); the shadow fades out where the surface turns from the sun (nl < 0.25),
// where the wrap lighting already darkens it, so the terminator never gets a hard step. Outside the box: lit, with a
// soft fade over its last ~8 % (a rival entering the box does not pop).
// Precision: float everywhere (GLES3 / Vulkan rule: no comparisons or step() on half).
#ifndef F2_ULTRA_SHADOW_INCLUDED
#define F2_ULTRA_SHADOW_INCLUDED

#if defined(F2_ULTRA_SHADOWS)
UNITY_DECLARE_SHADOWMAP(_F2UShadowMap);
float4x4 _F2UShadowMat;     // world -> shadow map (xy: uv, z: depth in the platform's convention)
float4 _F2UShadowParams;    // x: 1 / map size, y: one texel in metres, z: strength (0..1), w: 1 = High (4 reads), 0 = Ultra (9)
float4 _F2UShadowDir;       // xyz: towards the light the map was drawn from (world), w: slope bias (texels per unit tan)

float F2UltraShadow(float3 wp, float3 wn, float nl)
{
    float t = _F2UShadowParams.x, tw = _F2UShadowParams.y;
    float g = 1.0 - saturate(nl);
    // slope bias (the menu's close-ups, w > 0): a surface lit at a slant changes depth across the filter's reach by
    // reach x tan(angle); without this, curved fingers and thumbs showed mottled bands (acne) at zoom
    float nc = clamp(nl, 0.05, 1.0);
    float tn = min(sqrt(1.0 - nc * nc) / nc, 4.0);
    float3 p = wp + wn * (tw * (1.0 + 2.0 * g)) + _F2UShadowDir.xyz * (tw * (1.0 + _F2UShadowDir.w * tn));
    float3 sc = mul(_F2UShadowMat, float4(p, 1.0)).xyz;
    // the box's edge (uv 0..1) and depth range: fade to lit
    float2 e = abs(sc.xy - 0.5);
    float inside = saturate((0.5 - max(e.x, e.y)) * 12.0) * saturate((1.0 - abs(sc.z - 0.5) * 2.0) * 50.0);
    // turned from the sun: the wrap light there is not shadowed (no step at the terminator)
    float facing = saturate(nl * 4.0);
    float k = inside * facing * _F2UShadowParams.z;
    float s = 1.0;
    // no reads where they cannot show: turned from the sun, outside the box (every rival away from the player's car)
    UNITY_BRANCH
    if (k > 0.0)
    {
        UNITY_BRANCH
        if (_F2UShadowParams.w > 0.5)
        {
            // High: 4 reads half a texel apart (centred, the same 1-2-1 x 1-2-1 kernel as the 9 below)
            float h = 0.5 * t;
            s = 0.25 * (UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - h, sc.y - h, sc.z))
                      + UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + h, sc.y - h, sc.z))
                      + UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - h, sc.y + h, sc.z))
                      + UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + h, sc.y + h, sc.z)));
        }
        else
        {
            s = 4.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, sc);
            s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - t, sc.y, sc.z));
            s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + t, sc.y, sc.z));
            s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x, sc.y - t, sc.z));
            s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x, sc.y + t, sc.z));
            s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - t, sc.y - t, sc.z));
            s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + t, sc.y - t, sc.z));
            s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - t, sc.y + t, sc.z));
            s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + t, sc.y + t, sc.z));
            s *= 0.0625;
        }
    }
    return 1.0 - (1.0 - s) * k;
}

#else
#define F2UltraShadow(wp, wn, nl) 1.0
#endif

#endif
