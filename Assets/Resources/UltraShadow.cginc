// UltraShadow.cginc — real sun shadows on the cars and the drivers, Ultra graphics level only (UltraShadow.cs).
// UltraShadow.cs draws the cars / the menu driver into one tight depth map seen from the sun (a box of ~10 m round the
// player's car in a race, ~2.6 m round the menu driver) and switches the global keyword F2_ULTRA_SHADOWS on while that
// map is live. Without the keyword (Low, Medium, High, Ultra with Shadows off) F2UltraShadow is the constant 1 and the
// compiled shader is exactly the one before (no extra read, no extra ALU).
//
// Use (a ForwardBase pass lit by the main directional light):
//   #pragma multi_compile __ F2_ULTRA_SHADOWS
//   #include "UltraShadow.cginc"
//   float sh = F2UltraShadow(worldPos, geometricNormal, dot(geometricNormal, L)); // 1 lit .. 0 in shadow
//   multiply the SUN terms by sh (diffuse and highlight), never the sky / ambient terms.
//   Ground receivers (Road.cginc, Ground.cginc): F2UltraShadowGround(worldPos); the car's blob: F2UltraBox(worldPos).
//
// Filter: 9 hardware-PCF reads (each a bilinear 2x2 compare) at one-texel steps, weighted 1-2-1: a smooth, stable soft
// edge about three texels wide (~1.5 cm on the car, ~4 mm on the menu driver), no noise, no shimmer.
// Bias: the point is moved along its normal by 1-3 texels (more at grazing light) and one texel towards the sun, so
// lit surfaces never shadow themselves (acne); the shadow fades out where the surface turns from the sun (nl < 0.25),
// where the wrap lighting already darkens it, so the terminator never gets a hard step. Outside the box: lit, with a
// soft fade over its last ~8 % (a rival entering the box does not pop).
// Precision: float everywhere (GLES3 / Vulkan rule: no comparisons or step() on half).
#ifndef F2_ULTRA_SHADOW_INCLUDED
#define F2_ULTRA_SHADOW_INCLUDED

#if defined(F2_ULTRA_SHADOWS)
UNITY_DECLARE_SHADOWMAP(_F2UShadowMap);
float4x4 _F2UShadowMat;     // world -> shadow map (xy: uv, z: depth in the platform's convention)
float4 _F2UShadowParams;    // x: 1 / map size, y: one texel in metres, z: strength (0..1), w: unused
float4 _F2UShadowDir;       // xyz: towards the light the map was drawn from (world)

float F2UltraShadow(float3 wp, float3 wn, float nl)
{
    float t = _F2UShadowParams.x, tw = _F2UShadowParams.y;
    float g = 1.0 - saturate(nl);
    float3 p = wp + wn * (tw * (1.0 + 2.0 * g)) + _F2UShadowDir.xyz * tw;
    float3 sc = mul(_F2UShadowMat, float4(p, 1.0)).xyz;
    float s = 4.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, sc);
    s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - t, sc.y, sc.z));
    s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + t, sc.y, sc.z));
    s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x, sc.y - t, sc.z));
    s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x, sc.y + t, sc.z));
    s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - t, sc.y - t, sc.z));
    s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + t, sc.y - t, sc.z));
    s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - t, sc.y + t, sc.z));
    s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + t, sc.y + t, sc.z));
    s *= 0.0625;
    // the box's edge (uv 0..1) and depth range: fade to lit
    float2 e = abs(sc.xy - 0.5);
    float inside = saturate((0.5 - max(e.x, e.y)) * 12.0) * saturate((1.0 - abs(sc.z - 0.5) * 2.0) * 50.0);
    // turned from the sun: the wrap light there is not shadowed (no step at the terminator)
    float facing = saturate(nl * 4.0);
    return 1.0 - (1.0 - s) * inside * facing * _F2UShadowParams.z;
}

// The same map read from the ground (road, kerbs, verges, run-offs): the car's and its neighbours' sun shadow on the
// tarmac. The receiver is flat, so its sun angle is the map's own (_F2UShadowDir.y) and the point is lifted straight up.
// Soft edge ~1.6 texels per tap (~8 mm: a little wider than on the car, the sun's penumbra plus the map's texel).
// Only the pixels inside the box (~10 m round the car) read the map: the rest of the road costs one matrix multiply.
float F2UltraShadowGround(float3 wp)
{
    float nl = _F2UShadowDir.y;
    float tw = _F2UShadowParams.y;
    float3 p = wp + float3(0.0, tw * (1.0 + 2.0 * (1.0 - saturate(nl))), 0.0) + _F2UShadowDir.xyz * tw;
    float3 sc = mul(_F2UShadowMat, float4(p, 1.0)).xyz;
    float2 e = abs(sc.xy - 0.5);
    float inside = saturate((0.5 - max(e.x, e.y)) * 12.0) * saturate((1.0 - abs(sc.z - 0.5) * 2.0) * 50.0);
    if (inside <= 0.0) return 1.0;
    float t = _F2UShadowParams.x * 1.6;
    float s = 4.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, sc);
    s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - t, sc.y, sc.z));
    s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + t, sc.y, sc.z));
    s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x, sc.y - t, sc.z));
    s += 2.0 * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x, sc.y + t, sc.z));
    s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - t, sc.y - t, sc.z));
    s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + t, sc.y - t, sc.z));
    s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x - t, sc.y + t, sc.z));
    s += UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(sc.x + t, sc.y + t, sc.z));
    s *= 0.0625;
    return 1.0 - (1.0 - s) * inside * saturate(nl * 10.0) * _F2UShadowParams.z;
}

// 1 in the middle of the box (a whole car fits: within ~2.6 m of its centre), 0 from ~4.2 m out: where the car's cast
// shadow is drawn, so its contact blob (CarBlob.shader) can give up its broad sun-blind halo there and keep only the
// tight occlusion. Cars outside the box (distant rivals) keep the full blob.
float F2UltraBox(float3 wp)
{
    float2 e = abs(mul(_F2UShadowMat, float4(wp, 1.0)).xy - 0.5);
    return saturate((0.40 - max(e.x, e.y)) / 0.15);
}
#else
#define F2UltraShadow(wp, wn, nl) 1.0
#define F2UltraShadowGround(wp) 1.0
#define F2UltraBox(wp) 0.0
#endif

#endif
