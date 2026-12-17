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
// Filter: 9 virtual hardware-PCF taps packed into 4 reads (each a bilinear 2x2 compare) at one-texel steps, weighted 1-2-1: a smooth, stable soft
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
float4 _F2UShadowParams;    // x: 1 / map size, y: one texel in metres, z: strength (0..1), w: 1 = High (4 reads), 0 = Ultra (4 paired)
float4 _F2UShadowDir;       // xyz: towards the light the map was drawn from (world), w: slope bias (texels per unit tan)

// ---- the trees' and stands' shadows on the cars, per pixel (UltraShadow.cs Dapple, RoadShadow.cs Frame / CarSun)
// The road's sun mask (RoadShadow.cs, track space, ~0.3 m texels: dappled tree crowns, stands, bridges, fences) is read
// where this pixel's ray to the sun leaves the ground, so the leaf flecks slide over the body, the halo, the helmet and
// the gloves as the car drives under them (GameManager dims the cars' light as a whole by the mask's mean round the
// car: the factor turns that back into the light at the pixel). Inside the box only (the player's car and a car beside
// it); off in the menu, at night and without a mask (_F2Dapple2.w = 0). One R8 read and ~30 ALU per car pixel facing
// the sun; none on the shade side.
sampler2D _F2RoadShadow;    // global (RoadShadow.cs)
float4 _F2RoadShadowP;      // x: strips per metre along, y: 1 / strips, z: across scale of the fine zone (1/m), w: outer half width (m)
float4 _F2RoadShadowQ;      // the coarser outer zone: x: where it starts (m), y: its across scale (1/m), z: its first column (0..0.5)
float4 _F2Dapple0;          // xy: the track's centreline foot at the player's car (world x, z), z: ground height there, w: along (m)
float4 _F2Dapple1;          // xy: track tangent (x, z), zw: left normal (x, z)
float4 _F2Dapple2;          // x: curvature (1/m, + towards the left normal), y, z: light at the pixel = y + z x mask, w: 1 on

// the sun at a pixel of the car relative to the car's light now (1 = as the light is), wp = world position
float F2Dapple(float3 wp)
{
    float3 sd = _F2UShadowDir.xyz;
    // where the ray to the sun leaves the ground, in the track's frame at the car
    float2 g = wp.xz - sd.xz * (max(wp.y - _F2Dapple0.z, 0.0) / max(sd.y, 0.08));
    float2 d = g - _F2Dapple0.xy;
    float dt = dot(d, _F2Dapple1.xy), dn = dot(d, _F2Dapple1.zw);
    float along = _F2Dapple0.w + dt / max(1.0 - _F2Dapple2.x * dn, 0.25);
    float lat = dn - 0.5 * _F2Dapple2.x * dt * dt;
    // the mask's columns: fine texels out to _F2RoadShadowQ.x, coarser beyond (as Ground.cginc)
    float a = abs(lat);
    float gu = (a < _F2RoadShadowQ.x || _F2RoadShadowQ.y <= 0.0) ? a * _F2RoadShadowP.z : _F2RoadShadowQ.z + (a - _F2RoadShadowQ.x) * _F2RoadShadowQ.y;
    float u = saturate(0.5 + (lat < 0.0 ? -gu : gu));
    // strips along the lap, wrapped round the start line
    float sv = along * _F2RoadShadowP.x;
    sv -= floor(sv * _F2RoadShadowP.y) / _F2RoadShadowP.y;
    float strip = floor(sv);
    float m = tex2Dlod(_F2RoadShadow, float4((strip + u) * _F2RoadShadowP.y, sv - strip, 0.0, 0.5)).r;
    return _F2Dapple2.y + _F2Dapple2.z * m;
}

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
            // Per axis the old bilinear 1-2-1 filter covers four texels with weights
            // [1-f, 2-f, 1+f, f]. Pair adjacent texels using the hardware interpolation.
            float2 f = frac(sc.xy / t - 0.5);
            float2 lo = 3.0 - 2.0 * f, hi = 1.0 + 2.0 * f;
            float2 baseUV = sc.xy - f * t;
            float2 uv0 = baseUV - t * ((1.0 - f) / lo);
            float2 uv1 = baseUV + t * (1.0 + f / hi);
            float row0 = lo.x * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(uv0, sc.z))
                       + hi.x * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(uv1.x, uv0.y, sc.z));
            float row1 = lo.x * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(uv0.x, uv1.y, sc.z))
                       + hi.x * UNITY_SAMPLE_SHADOW(_F2UShadowMap, float3(uv1, sc.z));
            s = (lo.y * row0 + hi.y * row1) * 0.0625;
        }
    }
    float lit = 1.0 - (1.0 - s) * k;
    // the trees' and stands' shadows (F2Dapple above): in the box, on the side facing the sun (the wrap light included)
    float dk = inside * _F2Dapple2.w * saturate(nl * 4.0 + 1.4);
    UNITY_BRANCH
    if (dk > 0.0)
        lit *= lerp(1.0, F2Dapple(wp), dk);
    return lit;
}

#else
#define F2UltraShadow(wp, wn, nl) 1.0
#endif

#endif
