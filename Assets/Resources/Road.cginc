// Road.cginc — shared code of Road.shader (both levels). Define ROAD_HQ before including for the Medium/High path.
// Weather: the global _Wet (Weather.cs: 0 dry, 0.5 damp, 1 wet; set with Shader.SetGlobalFloat, not a material
// property) darkens the surface and mirrors the sky in it with a water Fresnel term. Damp: the racing line has dried.
// Wet: standing water in the low, off-line patches (HQ only). All of it sits in uniform branches on _Wet > 0, so a dry
// race (most of them) runs none of it: ~80 ALU a pixel less on High, ~35 on Low.
//
// The look is a used race track (Adi: "slightly dirty, used, black in the curves"), but calm: at 300 km/h and ~35 fps
// the road moves ~2.5 m per frame, so any contrast between ~5 cm and ~5 m wide strobes and "crawls" under the car. So:
//   - the rubbered line is wide and dark where tyres work hardest (WorldBuilder lays the rubber from a speed model:
//     braking, cornering and traction), widening through the corners (cars take different lines); the off-line
//     asphalt carries a light dust film, so the two read apart as on a real circuit;
//   - repair patches have crisp, box-filtered edges with a sealed joint round them (a transverse edge every ~50 m or
//     more, like the start line: nothing to strobe), and sealed cracks run ALONG the track (HQ);
//   - how worn each circuit is comes from _Wear (patches, rubber, crack seals, dust), set per circuit;
//   - tonal variation is long and soft: _F2RoadMacro (EnvTex.RoadMacro, global) read stretched 48 m across x 192 m
//     along, plus ~113 m paving sections a shade apart (blended over 12 m) and soft resurfaced patches;
//   - the rubbered racing line, its streaks and the tyre marks all run along the track (still under forward motion),
//     with soft edges; darker where the line carries more rubber (corners and the braking zones into them);
//   - fine grain (HQ only) comes from _F2RoadDetail (EnvTex.RoadDetail, global, 3.2 m per tile, RG8: R CC0 asphalt photo,
//     G the kerbs' CC0 concrete, one fetch), whose hand-made
//     mips fade it to flat grey once a pixel spans ~5 cm; it is also faded with distance and with the camera's speed
//     (_F2RoadMotion, RoadSurface.cs), as motion blur would. No per-pixel normals, no glints: the sun sheen is a broad,
//     smooth lobe off the geometric normal, so nothing sparkles.
//   - crisp paint and kerbs: box-filtered maths in metres (fwidth), sharp near, never aliased far away.
// Sharp sun shadows (RoadShadow.cs, both levels, one extra read): when the mask is built the vertex colour holds the
// sky/ambient light only and its alpha the bake's sun visibility; the sun comes back as _F2SunLin x N.L x alpha x mask.
// The mask (_F2RoadShadow, R8) is in track space: U across (_F2RoadShadowP.w either side of the centreline), V along,
// the lap cut into strips laid side by side; read with gradients of the continuous coordinates (no seam at a strip
// change). Without a mask _F2SunLin = 0 and the vertex colour is the whole baked light, as before.
// Per vertex, not per pixel: everything that depends only on the distance along the track, or on which stretch of it
// a point is in (the paving sections and their repair patches, the sealed cracks, the timing loops, the tyre-mark pairs,
// the edge-dirt reach, the tyre tracks over the kerbs), is worked out in the vertex shader and interpolated. Each such value is
// either smooth along the track (rows are ~2 m apart) or zero on the rows either side of a stretch's ends, so the
// interpolation is exact enough and nothing shows at the joins; the pixel shader keeps only the crisp edges. That
// took ~150 ALU (hashes, sines) off every road pixel, which pays for the kerb, grid and paint detail below.
// Kerbs: each colour block has its own paint age (some faded, some fresh), tyre tracks weave across them, the white
// lines wear through where tyres cross them, and every grid slot has the rubber of the starts ahead of it.
// Ultra (F2_ULTRA): the kerb relief (saw-tooth ridges, the rounded profile) is lit by the sun per pixel.
// Pit road (ROAD_PIT, RoadPit.shader: the pit lane and its entry / exit roads, Trackside.PitSurface): the same asphalt,
// with uv0 = the track's own coordinates (lateral, metres along the lap: the sharp shadow mask and the bake's split are
// in track space) and uv4 = the pit road's own (lateral from its centre, metres along it, its half width, line flags);
// white lines on both edges (the inner one the track's edge line while the road lies on the track), the lane's divider; no kerbs, no
// grid, no start line, no tyre-mark pairs. The Road variants compile exactly as before (HW = _HalfWidth).
// (float-only rule: no step() or compares on half values; FXC miscompiles them for GLES3 / Vulkan.)
#ifndef F2_ROAD_INCLUDED
#define F2_ROAD_INCLUDED
#include "UnityCG.cginc"
#include "Grade.cginc"

struct appdata
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float2 uv : TEXCOORD0;
    float2 uv2 : TEXCOORD2;
    float2 uv3 : TEXCOORD3;   // edge dirt (left, right) 0..1: gravel stones / dust / dragged-on dirt (WorldBuilder.EdgeDirt)
    float4 color : COLOR;
#ifdef ROAD_PIT
    float4 uv4 : TEXCOORD4;   // the pit road's own coordinates: lateral from its centre (m, - = the track side), metres along it, its half width (m), line flags
#endif
};
struct v2f
{
    float4 pos : SV_POSITION;
    float4 uv : TEXCOORD0;    // lateral m, along m, macro uv (48 m across x 192 m along)
    float4 misc : TEXCOORD1;  // x: lateral distance to the racing line (m) or kerb across, y: rubber amount (or -1 = kerb), z: grain fade (distance x speed), w: bake's sun visibility (vertex alpha)
    half4 color : TEXCOORD2;  // rgb: baked light (sky/ambient only when the shadow mask is on); a: the paving section's shade (0..1)
    half4 sunc : TEXCOORD6;   // rgb: full sun on this vertex (_F2SunLin x N.L), 0 without the mask; a: its repair patch's tone
    UNITY_FOG_COORDS(3)
    half4 dirt : TEXCOORD7;   // x: this side's edge dirt, y: the other component (kerb: saw-tooth ridges), z: where the edge-dirt film starts (m from the centreline), w: 1 / its ramp (m)
    float4 sec : TEXCOORD8;   // the paving section's repair patch: x metres outside it along (< 0 inside; 60 = none), y its centre (lateral m), z its half width (m); w: metres past the nearest timing-loop cut (60 = none near)
#ifdef ROAD_HQ
    float4 view : TEXCOORD4;  // xyz: surface -> camera (world); w: the sealed crack's lateral position (m)
    half4 n : TEXCOORD5;      // xyz: normal; w: the sealed crack's amount
#ifdef ROAD_PIT
    float4 pit : TEXCOORD9;   // pit road: the shadow mask's coordinates (across, strips along), its half width (m), line flags
#else
    half4 tp : TEXCOORD9;     // road: two tyre-mark pairs (offset from the line m, amount) x 2; kerb: two tyre tracks (m from the track edge, amount) x 2
    half2 lk : TEXCOORD10;    // road: the lock-up pair in braking zones (offset m, amount x 0.3)
#endif
#else
    half fres : TEXCOORD4;    // Low: Fresnel (1 - N.V)^5 per vertex, for the wet sky reflection
#ifdef ROAD_PIT
    float4 pit : TEXCOORD9;   // pit road: the shadow mask's coordinates (across, strips along), its half width (m), line flags
#endif
#endif
};

sampler2D _F2RoadMacro;  // global (RoadSurface.cs): R tone drift, G mottle, B resurfaced patches
#ifdef ROAD_HQ
sampler2D _F2RoadDetail; // global (RoadSurface.cs): R asphalt grain, G kerb concrete grain, 0.5 = neutral, fades out down the mips
#endif
fixed4 _Asphalt, _Dust, _Paint, _KerbRed, _KerbYellow, _SunCol;
sampler2D _F2RoadShadow; // global (RoadShadow.cs)
float4 _F2RoadShadowP;   // x: strips per metre along, y: 1 / strips, z: 1 / width covered (m), w: half width (m)
#ifdef ROAD_PIT
float4 _F2RoadShadowQ;   // the mask's coarser outer zone (the pit lane lies partly in it): x where it starts (m), y its scale (1/m), z its first column
#endif
half4 _F2SunLin;         // the sun's linear colour x intensity, as baked (0: no mask, the vertex colour is all the light)
float _F2RoadMotion;     // global (RoadSurface.cs): 0 at walking pace .. 1 above ~200 km/h (camera speed)
float _F2RoadNear;       // global (RoadSurface.cs): extra metres of close-up detail (grain, repairs, cracks): 0 up to High, 45 on Ultra
float _HalfWidth;
float4 _Grid, _SunDir;
float4 _Loops;           // x: timing-loop pitch (m), y / z: the sector ends (m along), w: 1 on a street circuit (grates, covers)
float4 _Look;            // per circuit (WorldBuilder.RoadLook): gains of x fine grain, y metre clusters, z long drifts, w mottle (0.6, 0.45, 0.14, 0.06 = the standard road)
float4 _Wear;            // per circuit (WorldBuilder): x repair patches, y rubber, z sealed cracks, w off-line dust (0..1)
float _Wet; // global (Weather.cs: 0, 0.5 or 1; float: it is compared, below)
float _F2EnvOn; UNITY_DECLARE_TEXCUBE(_F2EnvCube); // global (CarEnv.cs): the wet mirror's one read (HQ, wet only)
float _F2SheenOff, _F2SheenTune; // globals, screenshots only (DebugShots sheen=0 / sheenk=): the into-the-sun sheen off / its strength - 1 (unset: on, x1)

// box-filtered coverage of the band a..b along x, for a pixel w wide (same units): crisp, never aliased
half Band(float x, float a, float b, float w)
{
    return (half)(saturate((x - a) / w + 0.5) - saturate((x - b) / w + 0.5));
}
// one-sided: coverage of x < b (BandL) or x > a (BandR); for distances, which are >= 0 (half the ops of a Band)
half BandL(float x, float b, float w) { return (half)saturate((b - x) / w + 0.5); }
half BandR(float x, float a, float w) { return (half)saturate((x - a) / w + 0.5); }
// 0..1 hash of a float (no sin: stays exact on mobile GPUs)
float Hash1(float n)
{
    float h = frac(n * 0.1031);
    h *= h + 33.33;
    h *= h + h;
    return frac(h);
}

#ifdef ROAD_HQ
// one car's pair of tyre marks (wheels ~1.6 m apart), per vertex: (offset from the racing line, amount). The pair has
// its own offset (within +-spread/2) per stretch of len metres, wanders a little, and fades in and out slowly along the
// stretch; some stretches have none. The fade (sin x 1.6 - thr) is zero within ~2.1 m of a stretch's ends, so the rows
// either side of a join both carry 0 and the offset's jump there never shows. The pixel shader draws it (PairBand).
float2 TyrePair(float along, float len, float seed, float spread, float thr)
{
    float c = floor(along / len), f = along / len - c;
    float h = Hash1(c * 7.13 + seed * 11.0), h2 = Hash1(c * 3.71 + seed * 5.3);
    float on = saturate(sin(f * 3.14159) * 1.6 - thr) * (h2 > 0.3 ? 1.0 : 0.0);
    return float2((h - 0.5) * spread + 0.15 * sin(along * 0.047 + seed * 4.0), on * (0.55 + 0.45 * h2));
}
// the pair's two soft marks, mw wide (m), x metres from the racing line, o / a its offset and amount: soft-edged (at
// least ~6 cm of blur) and running along the track, so they stay still under the car at any speed
half PairBand(float x, half o, half a, float mw, float w)
{
    return Band(abs(x - (float)o), 0.8 - mw * 0.5, 0.8 + mw * 0.5, w + 0.06) * a;
}
#endif

v2f vert (appdata v)
{
    v2f o;
    o.pos = UnityObjectToClipPos(v.vertex);
    float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
    float lat = v.uv.x, along = v.uv.y;
#ifdef ROAD_PIT
    // uv0: the track's coordinates, for the shadow mask (fine texels near the track, coarser beyond _F2RoadShadowQ.x,
    // as Ground.cginc reads it; the road lies on one side, so per vertex is exact enough); then the road's own
    float aL = abs(lat);
    float gu = (aL < _F2RoadShadowQ.x || _F2RoadShadowQ.y <= 0.0) ? aL * _F2RoadShadowP.z : _F2RoadShadowQ.z + (aL - _F2RoadShadowQ.x) * _F2RoadShadowQ.y;
    o.pit = float4((lat > 0.0 ? gu : -gu) + 0.5, along * _F2RoadShadowP.x, v.uv4.z, v.uv4.w);
    lat = v.uv4.x; along = v.uv4.y;
    float HW = v.uv4.z;
    bool kerb = false;
#else
    float HW = _HalfWidth;
    bool kerb = v.uv2.y < -0.5;
#endif
    // macro layer stretched along the track: every tone change is a long drift, never a blotch flicking past
    o.uv = float4(lat, along, lat * (1.0 / 48.0), along * (1.0 / 192.0));
    o.misc.x = kerb ? v.uv2.x : lat - v.uv2.x;
    o.misc.y = v.uv2.y;
    float3 toCam = _WorldSpaceCameraPos - wp;
    float dist = length(toCam);
    // close-up zone (fine grain, repairs, sealed cracks): full up to 15 m, gone by 70 m (115 m on Ultra); at speed the
    // grain is held down, as the eye (or motion blur) would smear it
    float nearM = 70.0 + _F2RoadNear;
    o.misc.z = saturate((nearM - dist) / (nearM - 15.0)) * (1.0 - 0.45 * saturate(_F2RoadMotion));
    o.color.rgb = v.color.rgb * 2.0;           // stored light 0.5 = full brightness (LightBake)
    half3 nw = UnityObjectToWorldNormal(v.normal);
    o.sunc.rgb = _F2SunLin.rgb * saturate(dot(nw, _SunDir.xyz));
    o.misc.w = v.color.a;                      // the bake's sun visibility (RoadShadow; 1 without the mask)

    // ---- paving sections: ~113 m each, a shade apart, blended into the next over its last 12 m (continuous at the
    // join). A share of them (_Wear.x) has a repair patch: a stretch of relaid asphalt, often a lane wide, 12-56 m long,
    // at least 8 m from either end of its section (so the rows at a join are outside every patch); mostly fresher and
    // darker, now and then an older, greyer one. Sent as the distance outside it along (exact at its edges: it is
    // linear there) plus its centre and half width across; the pixel shader cuts the crisp edges.
    const float SecLen = 113.0;
    float sec = floor(along / SecLen), sa = along - sec * SecLen;
    float h1 = Hash1(sec + 0.5), h2 = Hash1(sec + 17.3), h3 = Hash1(sec + 41.7), h4 = Hash1(sec + 73.1);
    float hn = Hash1(sec + 1.5);                                 // the next section's shade
    o.color.a = lerp(h1, hn, smoothstep(SecLen - 12.0, SecLen, sa));
    float pa0 = 8.0 + h3 * 40.0, pa1 = pa0 + 12.0 + 44.0 * h4;
    o.sec.x = h2 < _Wear.x ? abs(sa - 0.5 * (pa0 + pa1)) - 0.5 * (pa1 - pa0) : 60.0;
    o.sec.y = (h1 * 2.0 - 1.0) * max(HW - 2.5, 0.0);
    o.sec.z = 1.2 + 2.0 * Hash1(sec + 93.7);
    o.sunc.a = h4 > 0.3 ? -0.15 : 0.07;                         // darker fresh asphalt / an older, greyer patch

    // ---- timing loops (pairs of sealed saw cuts across the road, evenly round the lap and at the two sector ends): the
    // metres past the nearest cut. Linear along the track, so exact between two rows that share a cut; 60 ("none") on
    // rows more than 10 m from any cut, and on rows with a second cut within 20 m, so the rows either side of a switch
    // from one cut to the next never interpolate through a false one. (Was ~40 ALU per pixel on both levels.)
    float lp = max(_Loops.x, 1.0);
    float dl = along - floor(along / lp + 0.5) * lp, d1 = along - _Loops.y, d2 = along - _Loops.z;
    float a0 = abs(dl), a1 = abs(d1), a2 = abs(d2);
    a1 = abs(d1 - dl) < 1.0 ? 1e5 : a1;                          // (a sector end on a loop: the same cut, not a second)
    a2 = (abs(d2 - dl) < 1.0 || abs(d2 - d1) < 1.0) ? 1e5 : a2;
    float dn = a1 < a0 ? d1 : dl;
    dn = a2 < abs(dn) ? d2 : dn;
    float second = max(min(a0, a1), min(max(a0, a1), a2));      // the second nearest of the three
    o.sec.w = (abs(dn) < 10.0 && second > 20.0) ? dn : 60.0;

    // ---- edge dirt (uv3: left, right): this side's amount, the other component (on a kerb: its saw-tooth ridges) and
    // how far in from the edge the dusty film reaches (0.5-2 m, wandering slowly along the track)
    float sideL = lat > 0.0 ? 1.0 : 0.0;
    float ed = lerp(v.uv3.y, v.uv3.x, sideL);
    float reach = 0.45 + 1.15 * ed + 0.3 * sin(along * 0.023 + sideL * 3.0) + 0.15 * sin(along * 0.071 + sideL);
    o.dirt = half4(ed, lerp(v.uv3.x, v.uv3.y, sideL), HW - reach, 1.0 / max(reach * 0.7, 0.2));
    UNITY_TRANSFER_FOG(o, o.pos);
#ifdef ROAD_HQ
    o.view.xyz = toCam;
    o.n.xyz = nw;
    // ---- sealed cracks: a wandering tar line along the paving-lane joint about a third of the width in from one side,
    // in some 71 m stretches (more on worn circuits); zero within ~3 m of a stretch's ends
    float ck = floor(along / 71.0), cf = along / 71.0 - ck;
    float c1 = Hash1(ck * 4.37 + 11.1), c2 = frac(c1 * 17.3 + 0.43);
    o.n.w = saturate(sin(cf * 3.14159) * 3.0 - 0.4) * (c1 < _Wear.z ? 1.0 : 0.0);
    o.view.w = (c2 > 0.5 ? 1.0 : -1.0) * HW * 0.36 + 0.22 * sin(along * 0.083 + c2 * 9.0) + 0.06 * sin(along * 0.37 + c1 * 5.0);
#ifndef ROAD_PIT
    if (kerb)
    {
        // ---- tyre tracks across the kerb: cars ride it at a slight angle, weaving on and off, so two soft paths wander
        // across it (metres from the track edge), each as heavy as the kerb's wear, coming and going along the lap
        float kcode = -v.uv2.y - 1.0, kt = floor(kcode + 0.02);
        float kw = saturate((kcode - kt) * (1.0 / 0.45));
        float sd = sideL * 2.3 + kt * 1.1, kb = kt > 1.5 ? 1.27 : 0.0;  // (a sausage sits 1.52-2.02 m out: its own paths)
        o.tp = half4(kb + 0.42 + 0.36 * sin(along * 0.21 + 1.3 + sd), kw * saturate(0.3 + 0.9 * sin(along * 0.071 + 0.7 + sd)),
                     kb * 1.1 + 0.8 + 0.5 * sin(along * 0.13 + 4.1 + sd), kw * saturate(0.1 + 0.9 * sin(along * 0.047 + 2.9 + sd)));
        o.lk = half2(0.0, 0.0);
    }
    else
    {
        // ---- tyre marks: two cars' pairs per stretch round the racing line, and in the braking zones (heavy rubber,
        // uv2.y > 0.7) short lock-up pairs from flat-spotting fronts
        // (amounts already hold how dark they are: darker where the line carries more rubber)
        float2 p1 = TyrePair(along, 53.0, 1.0, 1.3, 0.25), p2 = TyrePair(along, 79.0, 2.0, 2.6, 0.25);
        float2 p3 = TyrePair(along, 29.0, 3.0, 0.9, 0.45);
        float mk = 0.12 + 0.28 * saturate(v.uv2.y);
        o.tp = half4(p1.x, p1.y * mk, p2.x, p2.y * mk);
        o.lk = half2(p3.x, p3.y * saturate((v.uv2.y - 0.7) * 4.0) * 0.3);
    }
#endif
#else
    half fv = 1.0 - saturate(dot(toCam / max(dist, 1e-3), nw));
    half fv2 = fv * fv; o.fres = fv2 * fv2 * fv;
#endif
    return o;
}

fixed4 frag (v2f i) : SV_Target
{
    float lat = i.uv.x, along = i.uv.y;
#ifdef ROAD_PIT
    // the pit road's half width (per vertex), and its edges' lines: the inner (track-side, lat < 0) one fades in as the
    // road leaves the track (flag 0..1); on the lane (flag + 2) both edges and the fast lane / working lane divider
    float HW = i.pit.z;
    float pf = i.pit.w, onLane = pf > 1.5 ? 1.0 : 0.0;
    half edgeK = lat < 0.0 ? (half)saturate(pf - 2.0 * onLane) : (half)1.0;
#else
    float HW = _HalfWidth;
    half edgeK = 1.0;
#endif
    // pixel footprints (outside any branch): metres across / along the road, kerb "across" units. The length of the
    // screen gradient, not fwidth (|ddx| + |ddy|): the same where an edge runs along a screen axis, up to ~30% narrower
    // on the diagonal edges that converge to the horizon (the white lines, kerb ends), which fwidth over-blurred
    // (Docs/PERFORMANCE.md "Clarity"; ~6 ALU, no texture read)
    float wl = max(length(float2(ddx(lat), ddy(lat))), 1e-4), wa = max(length(float2(ddx(along), ddy(along))), 1e-4);
    float wk = max(length(float2(ddx(i.misc.x), ddy(i.misc.x))), 1e-4);
#if defined(ROAD_HQ) && defined(F2_ULTRA)
    // Ultra, the kerb relief's sun light: screen derivatives of the world position and of the distance along (taken
    // here, outside any branch, where they are defined)
    float3 dpx = -ddx(i.view.xyz), dpy = -ddy(i.view.xyz);         // (view = camera - surface)
    float2 dAl = float2(ddx(along), ddy(along));
#endif
#ifdef ROAD_PIT
    bool kerb = false;
    half kerbF = 0.0;
#else
    bool kerb = i.misc.y < -0.5;
    half kerbF = kerb ? 1.0 : 0.0;
#endif

    // ---- asphalt textures: the long macro drifts (both levels), the fine grain (HQ)
    half4 mac = tex2D(_F2RoadMacro, i.uv.zw);
    half drift = mac.r, blotch = mac.g, patch = mac.b;
#ifdef ROAD_HQ
    // fine aggregate, 3.2 m per tile (1024 texels of a CC0 asphalt photo, 3 mm each), turned ~23 degrees against the
    // road so no texel row lines up with it; signed, mean 0, std ~0.15 at mip 0 and flat beyond ~5 cm per pixel
    // (EnvTex.RoadDetail). G of the same fetch: the kerbs' concrete grain (CC0 worn concrete), used in the kerb branch.
    float2 fu = i.uv.xy * (1.0 / 3.2);
    half2 det = (half2)tex2D(_F2RoadDetail, float2(fu.x * 0.92 - fu.y * 0.39, fu.x * 0.39 + fu.y * 0.92)).rg;
    half grain = (det.r - 0.502) * (half)i.misc.z;
    half kgrain = (det.g - 0.502) * (half)i.misc.z;
    // coarse clusters (same texture, 14 m per tile, other angle: the same stone-to-cluster ratio as before): metre-wide
    // lighter/darker aggregate and binder areas that keep the surface reading as asphalt out to ~150 m; its mips
    // flatten it smoothly, nothing strobes
    float2 fc = i.uv.xy * (1.0 / 14.0);
    half clus = (tex2D(_F2RoadDetail, float2(fc.x * 0.77 + fc.y * 0.64, -fc.x * 0.64 + fc.y * 0.77)).r - 0.502);
#else
    half grain = 0.0;
    half kgrain = 0.0;
    half clus = 0.0;
#endif

    // ---- light: ambient + sun x the sharp shadow mask (tree dapples, stands, bridges, fences)
#ifdef ROAD_PIT
    float2 sp = i.pit.xy; // (per vertex: the pit road's track-space position)
#else
    float2 sp = float2(lat * _F2RoadShadowP.z + 0.5, along * _F2RoadShadowP.x); // across 0..1, strips along
#endif
    float2 sgx = ddx(sp), sgy = ddy(sp);
    float strip = floor(sp.y);
    float2 suv = float2((strip + saturate(sp.x)) * _F2RoadShadowP.y, sp.y - strip);
#ifdef ROAD_HQ
    float2 gsc = float2(_F2RoadShadowP.y, 1.0) * 1.5; // a touch of blur: softer penumbrae, no crawling far away
#else
    float2 gsc = float2(_F2RoadShadowP.y, 1.0);
#endif
    half shade = tex2Dgrad(_F2RoadShadow, suv, sgx * gsc, sgy * gsc).r;
    half3 sunc = i.sunc.rgb; // (Ultra: the kerbs relight it per pixel, below)
    half3 light = i.color.rgb + sunc * (i.misc.w * shade);
    // ~0.9 in shade, ~1.75 in the sun: how much sun reaches this point (sheen, wet glints)
    half sunVis = saturate((dot(light, half3(0.3, 0.59, 0.11)) - 1.0) * 1.5);

    // ---- paving sections and their repair patches (worked out per vertex, see vert): the section's shade, and the
    // patch's crisp edges, box-filtered in metres (never aliased far off): along from the distance outside it, across
    // from its centre and half width
    half secShade = i.color.a;
    float pOut = abs(lat - i.sec.y) - i.sec.z;                   // metres outside the patch across (< 0 inside)
    half inPatch = (half)(saturate(0.5 - i.sec.x / wa) * saturate(0.5 - pOut / wl));
    half patchK = i.sunc.a;                                      // darker fresh asphalt / an older, greyer patch

    // ---- asphalt tone: long drifts (macro R), slow mottle (G), darker resurfaced areas (B and the section patches),
    // section shades, and the fine grain near the car
    half tone = (1.0 + (half)_Look.z * (drift - 0.5)) * (1.0 + (half)_Look.w * (blotch - 0.5)) * (1.0 - 0.08 * patch); // (standard road: 0.14, 0.06)
    tone *= 1.0 + 0.08 * (half)(secShade - 0.5);
    tone *= 1.0 + patchK * inPatch;
#ifdef ROAD_HQ
    // (the old 59 m lane-shade stretches are gone: the repair patches above now vary the mid distance, and their
    // ~35 ALU pay for the close-up repairs below)
    // ---- close-up repairs, worked out only within ~70 m of the camera (i.misc.z > 0: the same near zone as the grain),
    // where a pixel is small enough to show them; faded in over their last ~10 m so nothing pops
    half seal = 0.0, inSq = 0.0;
    UNITY_BRANCH
    if (i.misc.z > 0.004)
    {
        // the repair patch's sealed joint: a ~6 cm dark tar ring round its edge (a slightly bigger box minus the patch)
        seal = (half)(saturate(0.5 - (i.sec.x - 0.06) / wa) * saturate(0.5 - (pOut - 0.06) / wl)) - inPatch;
        // small repairs (cut-out squares relaid after a pothole or an oil spill): 2-5 m long, 1-2.5 m wide, on worn
        // circuits about one every ~100 m, anywhere across; darker, with the same sealed ring
        float sq = floor(along / 37.0), sqa = along - sq * 37.0;
        float g1 = Hash1(sq * 5.17 + 3.3), g2 = frac(g1 * 13.7 + 0.31), g3 = frac(g1 * 29.3 + 0.67);
        float sqOn = g1 < _Wear.x * 0.45 ? 1.0 : 0.0;
        float sa0 = 6.0 + 22.0 * g2, sa1 = sa0 + 2.0 + 3.0 * g3;
        float sc = (g3 * 2.0 - 1.0) * max(HW - 1.8, 0.0), shw = 0.5 + 0.75 * g2;
        inSq = Band(sqa, sa0, sa1, wa) * Band(lat, sc - shw, sc + shw, wl) * (half)sqOn;
        seal = max(seal, Band(sqa, sa0 - 0.06, sa1 + 0.06, wa) * Band(lat, sc - shw - 0.06, sc + shw + 0.06, wl) * (half)sqOn - inSq);
        // sealed cracks (where and how strong: per vertex): wandering tar lines along the paving-lane joint. They run
        // ALONG the track, so they stay still under the car; box-filtered (~7 cm), so further off they fade to a faint
        // mean instead of aliasing
        seal = max(seal, BandL(abs(lat - i.view.w), 0.035, wl + 0.01) * i.n.w);
        // street circuits (public roads the rest of the year): cast-iron drain grates in the gutter just inside each
        // edge line (0.9 m x 0.45 m, every ~18 m, staggered left / right) and now and then a round manhole cover
        // (0.65 m) in the lane. Their dark iron mean and a lighter frame only, no bars (fine bars would crawl at speed).
        // A uniform branch: the permanent circuits never run it.
        UNITY_BRANCH
        if (_Loops.w > 0.5)
        {
            float ga = along + (lat > 0.0 ? 0.0 : 9.0);
            float gd = abs(ga - floor(ga / 18.0 + 0.5) * 18.0);                // metres to this side's nearest grate
            half gIn = BandL(gd, 0.45, wa) * Band(abs(lat), HW - 0.95, HW - 0.5, wl);
            half gOut = BandL(gd, 0.52, wa) * Band(abs(lat), HW - 1.02, HW - 0.43, wl);
            float mk = floor(along / 43.0), mh = Hash1(mk * 3.77 + 21.3);
            float2 md = float2(along - (mk * 43.0 + 8.0 + 27.0 * mh), lat - (frac(mh * 11.3) * 2.0 - 1.0) * max(HW - 2.0, 0.0));
            float mr = length(md), mw = max(wa, wl);
            half cover = (half)(saturate((0.33 - mr) / mw + 0.5) * (mh < 0.6 ? 1.0 : 0.0));
            half rim = (half)(saturate((0.36 - mr) / mw + 0.5) * (mh < 0.6 ? 1.0 : 0.0)) - cover;
            // grate: dark iron slots inside a lighter steel frame; cover: dark iron with a darker joint round it
            seal = max(seal, max(gIn * 0.95, rim));
            inSq = max(inSq, cover * 1.6);
            tone *= 1.0 + 0.1 * (gOut - gIn) * (half)saturate(i.misc.z * 5.0);
        }
    }
    half nearF = (half)saturate(i.misc.z * 5.0);
    tone *= 1.0 - (0.13 * inSq * (1.0 - inPatch) + 0.42 * saturate(seal)) * nearF;
#endif
    tone *= 1.0 + (half)_Look.x * grain;                         // stones and binder, +-9 % close up (rough road +-14 %), fading by 70 m
    tone *= 1.0 + (half)_Look.y * clus;                          // metre-scale clusters, +-6 % (rough road +-10 %), to ~150 m
    half3 col = _Asphalt.rgb * tone;

    // ---- rubber laid along the racing line: a broad soft band plus the two tyre tracks; darker the more rubber the
    // line carries (WorldBuilder: braking zones, corners, traction out of slow corners), lighter on the straights.
    // The band widens with the rubber, ~2.1 m half width on the straights to ~3.2 m through the corners (every car
    // takes its own line there), and is scaled per circuit (_Wear.y)
    half x = (half)i.misc.x;
    half rubAmt = (half)saturate(i.misc.y);
    half broad = saturate(1.0 - x * x * (0.22 - 0.12 * rubAmt * rubAmt)); // (~2.1 m half width on the straights, ~3.2 m in the corners)
    half tracks = saturate(1.0 - abs(abs(x) - 0.8) * 2.0);     // wheels ~1.6 m apart
    // (rubAmt x (0.3 + 0.7 rubAmt), was rubAmt^2: the line now reads on the straights too, a little)
    half rub = kerb ? 0.0 : saturate(rubAmt * (0.3 + 0.7 * rubAmt) * broad * (0.5 + 0.5 * tracks) * (0.75 + 0.5 * blotch) * (half)_Wear.y);
#ifdef ROAD_HQ
    // soft streaks along the direction of travel (each tyre lays its own); faded once a pixel spans ~17 cm across
    float xs = i.misc.x;
    half streak = (half)(0.5 + 0.5 * sin(xs * 21.0 + sin(xs * 6.3 + along * 0.013) * 1.7));
    rub *= lerp(1.0, 0.7 + 0.6 * streak, (half)saturate(1.0 - wl * 5.0));
#endif
    col *= 1.0 - 0.72 * rub; // (0.58 -> 0.72: through the corners the line is near black, as after a race weekend)
#if defined(ROAD_HQ) && !defined(ROAD_PIT)
    // ---- tyre marks: single cars' pairs of soft dark lines along and around the racing line, more where the line
    // carries more rubber
    // (offsets and amounts per vertex; on a kerb vertex tp holds its tyre tracks instead, hence the kerbF)
    half marks = PairBand(xs, i.tp.x, i.tp.y, 0.24, wl) + PairBand(xs, i.tp.z, i.tp.w, 0.22, wl);
    // (the darkness is in the per-vertex amounts; at most the old cap where two pairs overlap)
    col *= 1.0 - min(marks, (half)(0.12 + 0.28 * rubAmt)) * (0.7 + 0.6 * blotch) * (1.0 - kerbF);
    // braking zones (heavy rubber): short, dark lock-up streak pairs from flat-spotting fronts, along the line (its
    // amount already holds the braking-zone weight and the darkness; 0 elsewhere and on the kerbs)
    col *= 1.0 - PairBand(xs, i.lk.x, i.lk.y, 0.2, wl);
#endif

    // ---- dust off-line: lighter towards the edges where nobody drives (less on fresh patches)
    half edge = smoothstep(HW - 3.2, HW - 0.3, abs(lat));
    // (a light veil only: at 0.45 the outer thirds of the road went chalk white in the sun)
    // and a light dust film over all the asphalt off the line (_Wear.w), from ~2.2 m beside it: the swept, rubbered
    // line and the dusty rest read apart, as on a real circuit (not on the kerbs)
    half offL = saturate(x * x * 0.09 - 0.55) * (1.0 - kerbF);
    col = lerp(col, _Dust.rgb * (1.0 + 0.3 * grain), (edge * 0.2 + offL * (half)_Wear.w * 0.3) * (1.0 - rub) * (1.0 - 0.3 * inPatch));

    // ---- the outer edge of the mesh: the last ~1.5 pixels fade to a dark dirt tone, so the polygon edge against the
    // verge or the kerb has far less contrast to step (no hard, jagged line in bends without MSAA)
    half rimW = (half)min(1.5 * wl, 2.0); // (clamped: no half overflow at the horizon)
    // (pit road: not along its inner edge while it still lies on the track, where it joins the track's asphalt)
    col = lerp(col, _Dust.rgb * 0.45, 0.6 * edgeK * (half)saturate((abs(lat) - (HW - rimW)) / max(rimW, 1e-4)));
    // grime against the kerb / verge: the strip outside the white line is never swept by tyres (oil, rubber dust)
    col *= 1.0 - 0.14 * edgeK * BandR(abs(lat), HW - 0.16, max(wl, 0.04)) * (1.0 - kerbF);

    // ---- marbles: off the line in the corners (where the rubber is heaviest) worn-off pellets darken the surface a
    // little (their mean only: single pellets boiled under the car at speed)
    float ae = abs(lat);
    // (from 3.2 m beside the line: the rubbered band is wider through the corners now)
    half marbZ = (half)(saturate((i.misc.y - 0.62) * 3.0) * saturate(abs(i.misc.x) - 3.2) * saturate((HW - 0.3 - ae) * 2.0)) * (1.0 - kerbF);
    col *= 1.0 - marbZ * 0.12 * (1.0 - 0.5 * inPatch);

    // ---- timing loops: a pair of sealed saw cuts 0.6 m apart across the road, evenly round the lap and at the sector
    // ends; faint (a dark line every few metres across the road is what made it flicker at speed)
    // (the metres past the nearest cut: per vertex)
    half tar = BandL(abs(abs(i.sec.w) - 0.3), 0.025, wa) * BandL(ae, HW - 0.2, wl) * 0.6 * (1.0 - kerbF);
    col *= 1.0 - 0.3 * tar;

    // ---- painted lines: white edge lines 0.15..0.40 m in from each edge
    half paint = Band(abs(lat), HW - 0.40, HW - 0.15, wl);
#ifdef ROAD_PIT
    // pit road: both edges' lines all along (the inner one is the track's edge line while the road lies on the track,
    // then the pit entry / exit line: Trackside.RampVis); along the lane the divider between the fast lane and the
    // working lane, 0.10..0.35 m past its centre (where the ramps' outer lines run into it)
    paint = max(paint, Band(lat, 0.10, 0.35, wl) * (half)onLane);
    half gridM = 0.0;
#else
    // start/finish line just past track point 0
    paint = max(paint, Band(along, 0.1, 1.0, wa));
    // grid slots (one every _Grid.y metres before the line, alternating left/right): a 2 m bar across the slot
    // with short side marks reaching back towards the car; and what the starts left there: the black launch marks of
    // the rear wheels from every slot (heavy where they spun, fading over ~30 m, over the paint) and a little oil and
    // rubber dust where the cars stand. The whole grid area is one coherent branch: the rest of the lap skips it.
    half gridM = 0.0;
    UNITY_BRANCH
    if (along > _Grid.x - _Grid.z * _Grid.y - 2.0 && along < _Grid.x + 32.0)
    {
        float gk = clamp(floor((_Grid.x - along) / _Grid.y + 0.5), 0.0, _Grid.z - 1.0); // the nearest slot
        float a = along - (_Grid.x - gk * _Grid.y);           // metres past its bar
        float side = (1.0 - 4.0 * frac(gk * 0.5)) * _Grid.w;  // even slots left, odd right
        float l = lat - side;
        half bar = Band(a, -0.15, 0.15, wa) * Band(l, -1.0, 1.0, wl);
        half arms = Band(a, -1.2, 0.15, wa) * (Band(l, 0.85, 1.0, wl) + Band(l, -1.0, -0.85, wl));
        paint = max(paint, max(bar, arms));
        // launch marks on this side of the grid: from the nearest same-side slot whose rear wheels (4.6 m behind its
        // bar) are at or behind this point (and, HQ, the one before it, 16 m further back), each a pair of 0.42 m wide
        // wheel tracks 1.6 m apart round its slot's line, drifting a little per start: black where the wheels spun in
        // the first metres, then a long, fading tail
        float S = lat > 0.0 ? 1.0 : -1.0, par = lat > 0.0 ? 0.0 : 1.0; // left: even slots, right: odd
        float u = (_Grid.x - 4.6 - along) / _Grid.y;
        float k1 = max(2.0 * ceil((u - par) * 0.5) + par, par);
        float d1 = along - (_Grid.x - 4.6 - k1 * _Grid.y);           // metres past its rear wheels
        float g1 = Hash1(k1 * 3.1 + 0.7), g2 = frac(g1 * 31.7 + 0.29);
        float ls = lat - S * _Grid.w;
        float x1 = abs(ls - (g1 - 0.5) * 0.3 - (g2 - 0.5) * 0.02 * d1);
        float f1 = saturate(d1 * 3.0) * (0.25 + 0.75 * exp2(-d1 * 0.6)) * saturate(1.0 - d1 / 28.0) * (k1 < _Grid.z ? 1.0 : 0.0);
        half launch = Band(x1, 0.59, 1.01, wl + 0.08) * (half)f1;
#ifdef ROAD_HQ
        float d2 = d1 + 2.0 * _Grid.y;
        float x2 = abs(ls - (g2 - 0.5) * 0.3 - (g1 - 0.5) * 0.02 * d2);
        float f2 = 0.25 * saturate(1.0 - d2 / 28.0) * (k1 + 2.0 < _Grid.z ? 1.0 : 0.0); // (16 m on: the tail only)
        launch += Band(x2, 0.59, 1.01, wl + 0.08) * (half)f2;
        // oil drops and rubber dust under the standing car (its middle ~2.8 m behind the bar)
        float2 st = float2((a + 2.8) / 1.7, l / 0.6);
        half stain = (half)saturate(1.0 - dot(st, st));
#else
        half stain = 0.0;
#endif
        gridM = (saturate(launch) * 0.62 + stain * 0.18) * (1.0 - kerbF);
    }
#endif
    paint *= 1.0 - kerbF;
    // paint on asphalt: a hint of the grain, and tyres wear it where the line crosses it
    half3 paintCol = _Paint.rgb * (0.95 + 0.2 * grain) * (1.0 - 0.3 * rub);
#ifdef ROAD_HQ
    // worn paint, near: where tyres run over a line (its rubber) the paint is worn thin and the asphalt shows through
    // in the stones' low spots; elsewhere only a faint texture. Soft (the grain's own fade), no speckle
    paint *= 1.0 - 0.55 * saturate(-grain * 4.0) * (0.12 + 0.88 * saturate(rub * 2.5));
#endif
    col = lerp(col, paintCol, paint);
    col *= 1.0 - gridM;

    // ---- kerbs (uv2.y = -(1 + type + 0.45 x wear): type 0 kerb, 1 stepped kerb, 2 sausage; uv3 = this side's dirt
    // and, in the other component, the saw-tooth ridge amount). Branched: the asphalt pixels pay nothing for this.
    // (none on the pit road)
#ifndef ROAD_PIT
    UNITY_BRANCH
    if (i.misc.y < -0.5)
    {
        float kcode = -i.misc.y - 1.0;
        float kt = floor(kcode + 0.02);
        float kwear = saturate((kcode - kt) * (1.0 / 0.45));
        float isStep = (kt > 0.5 && kt < 1.5) ? 1.0 : 0.0;
        float isSaus = kt > 1.5 ? 1.0 : 0.0;
        float ac = i.misc.x;                                          // 0 at the track side .. 1 at the outer lip
        float kRidge = i.dirt.y;                                      // (per vertex: this kerb's side)
        float kDirt = i.dirt.x;
        float wkm = wk * lerp(1.4, 0.5, isSaus);                      // pixel across, metres
        // fine detail (chips, specks, single serrations) only while a pixel is under ~2.5 cm, and near the camera and
        // slow (the road grain's distance x speed fade): never a single-pixel contrast
        float fine = saturate(1.6 - max(wa, wkm) * 45.0) * i.misc.z;
        // blocks: 1.5 m red / white (stepped kerb: 0.75 m on its raised outer tier); a sausage is yellow throughout
        float tierO = isStep * (ac > 0.445 ? 1.0 : 0.0);
        float per = lerp(3.0, 1.5, tierO);
        float tri = abs(frac(along / per) - 0.5) * 2.0;              // 0..1 triangle wave
        half red = (half)saturate((tri - 0.5) / (wa * (2.0 / per)) + 0.5);
        float jb = abs(tri - 0.5) * per * 0.5;                        // metres to the nearest colour change
        // each block was painted on its own day: a paint age per block (most fairly fresh, now and then an old one; a
        // stepped kerb's two tiers and the two sides apart). Old red dulls towards a dirty brick red, old white greys
        // and yellows, an old sausage goes ochre; and every block is +-5 % lighter or darker. Faded to the mean once a
        // pixel spans half a block (far off, no flicker from block to block)
        float blk = floor(along * 2.0 / per + 0.5);                   // this colour block (they change at tri = 0.5)
        float bh = Hash1(blk * 1.37 + tierO * 7.7 + (lat > 0.0 ? 0.0 : 29.0));
        half bF = (half)saturate(2.0 - wa * (4.0 / per));
        half age = lerp(0.33, (half)(bh * bh), bF);
        half bt = 1.0 + (half)(0.1 * (frac(bh * 23.1 + 0.37) - 0.5)) * bF;
        // (kerb white 0.62 x the line paint: in the sun the blocks clipped to 251; the red is held down in _KerbRed)
        // (old red: a dirty brick red, not orange (was 0.40, 0.095, 0.08); old white greys more than it yellows)
        half3 kRed = lerp(_KerbRed.rgb, half3(0.37, 0.060, 0.055), age * 0.75);
        half3 kWhite = _Paint.rgb * 0.62 * lerp(half3(1.0, 1.0, 1.0), half3(0.86, 0.85, 0.80), age);
        half3 kc = lerp(kWhite, kRed, red);
        kc = lerp(kc, lerp(_KerbYellow.rgb, half3(0.66, 0.52, 0.14), age * 0.7), (half)isSaus) * bt;
        // the cast concrete under the paint (pores, trowel marks, hairline cracks; RoadDetail G, std 0.15 near the
        // camera, flat by ~5 cm per pixel) and a trace of the asphalt grain (stones the tyres dragged on)
        kc *= 0.96 + 0.42 * kgrain + 0.06 * grain;
        // raised look: a shadowed step against the asphalt, a lit rounded nose just above it, a dark joint between the
        // blocks (all box-filtered, ~2-4 cm wide); stepped: shade at the foot of the step and a lit edge on top of it
        half notS = (half)(1.0 - isSaus);
        kc *= 1.0 - 0.45 * BandL(ac, 0.018, wk) * notS;
        kc *= 1.0 + 0.12 * Band(ac, 0.025, 0.09, wk) * notS;
        kc *= 1.0 - 0.3 * BandL(jb, 0.012, wa) * notS;
        kc *= 1.0 - 0.32 * Band(ac, 0.40, 0.445, wk) * (half)isStep;
        kc *= 1.0 + 0.14 * Band(ac, 0.47, 0.53, wk) * (half)isStep;
        // sausage: a lit crown, dark feet, serrated notches across its top every 0.25 m (box-filtered, fading to their
        // mean once a pixel spans ~1/4 of a tooth) and a joint between the 2 m pieces
        float sn = abs(frac(along * 4.0) - 0.5);                      // 0..0.5, a notch at 0.5
        half top = Band(ac, 0.12, 0.88, wk);
        half notch = BandR(sn, 0.36, wa * 4.0) * top;
        notch = lerp(0.14 * top, notch, (half)saturate(1.5 - wa * 6.0));
        half sj = BandR(abs(frac(along * 0.5) - 0.5), 0.485, wa * 0.5);
        kc *= 1.0 + (half)isSaus * (0.16 * Band(ac, 0.36, 0.64, wk) - 0.4 * (BandL(ac, 0.07, wk) + BandR(ac, 0.93, wk)) - 0.5 * notch - 0.5 * sj);
        // saw-tooth rumble ridges (outside of corner exits), 0.3 m pitch on the outer part: each ridge's long face
        // brightens towards its crest (it faces the cars coming), then a short dark drop; zero-mean shading, faded to
        // flat once a pixel spans ~1/5 of a ridge, so far away it is just the kerb's colour
        float rs = frac(along * (1.0 / 0.3));
        float rd = abs(rs - 0.5);                                     // the drop at the crest (rs -> 1 / 0)
        half drop = BandR(rd, 0.41, wa * (1.0 / 0.3));
        half ridgeM = (half)(kRidge * saturate((ac - 0.3) * 8.0) * (1.0 - isSaus) * (isStep > 0.5 ? tierO : 1.0) * saturate(1.6 - wa * 16.0));
        kc *= 1.0 + ridgeM * (0.14 * (half)(rs - 0.5) - 0.38 * (drop - 0.18));
#if defined(ROAD_HQ) && defined(F2_ULTRA)
        // Ultra: the relief lit by the sun per pixel. The saw-tooth ridges (a 2 cm tooth: a long face rising towards the
        // crest over 27 cm, then a 3 cm drop) and a sausage's serration grooves (1.2 cm deep, 7 cm wide) tilt the normal
        // along the track (the surface gradient of "along", from the screen derivatives); the profile's own normal (the
        // rounded nose, the step) is renormalised per pixel. Faded as the shading above is, so far off it is flat.
        {
            float3 Nn = normalize((float3)i.n.xyz);
            float3 r1 = cross(dpy, Nn), r2 = cross(Nn, dpx);
            float det = dot(dpx, r1);
            float3 gA = (r1 * dAl.x + r2 * dAl.y) / (abs(det) > 1e-14 ? det : 1e-14); // ~ the track direction, 1/m
            float xg = frac(along * 4.0 + 0.5) - 0.5;                 // a sausage groove centred on 0, quarter metres
            float slope = (rs < 0.9 ? 0.074 : -0.67) * (float)ridgeM
                        + (abs(xg) < 0.14 ? (xg > 0.0 ? 0.34 : -0.34) : 0.0) * isSaus * saturate(1.5 - wa * 6.0) * saturate((ac - 0.12) * 12.0) * saturate((0.88 - ac) * 12.0);
            float3 Np = normalize(Nn - gA * slope);
            sunc = _F2SunLin.rgb * (half)saturate(dot(Np, _SunDir.xyz));
        }
#endif
#ifdef ROAD_HQ
        // rubber smeared on where tyres ride the kerb: heaviest on the inner half, in soft streaks along the track
        // (still under the car at speed), more at apexes and exits (wear)
        half wsk = (half)(0.5 + 0.5 * sin(ac * 17.0 + sin(along * 0.11 + ac * 3.0) * 1.3));
        half innerH = (half)saturate(1.0 - ac * 1.6);
        half smear = (half)kwear * (0.3 + 0.7 * innerH * innerH) * lerp(0.75, 0.45 + 0.8 * wsk, (half)saturate(1.0 - wkm * 6.0)) * (0.6 + 0.8 * blotch);
        kc *= 1.0 - 0.7 * saturate(smear) * (1.0 - 0.4 * (half)isSaus); // (0.45 -> 0.6 -> 0.7: the kerbs looked new)
        // tyre tracks: two cars' paths weaving across the kerb at a slight angle (per vertex: where, and how heavy as
        // the kerb's wear), ~0.35 m wide, soft-edged, a hint of tread streaks in them; they run nearly along the track,
        // so they stay still under the car
        float km = abs(lat) - HW;                             // metres from the track edge
        half trk = BandL(abs(km - (float)i.tp.x), 0.16, wl + 0.03) * i.tp.y + BandL(abs(km - (float)i.tp.z), 0.18, wl + 0.03) * i.tp.w;
        kc *= 1.0 - 0.6 * saturate(trk * 1.3) * (0.8 + 0.4 * wsk);
        // paint chipped off at the block edges (grey base showing), a ragged edge in ~6 cm cells across; near only
        float cell = floor(ac * 23.0);
        float chipW = 0.012 + 0.08 * Hash1(cell * 7.31 + blk * 13.17) * Hash1(cell * 3.1 + blk * 5.7 + 2.0);
        half chip = BandL(jb, chipW, wa) * (half)(fine * (0.45 + 0.55 * kwear) * (1.0 - isSaus));
        kc = lerp(kc, half3(0.40, 0.39, 0.37) * (0.9 + 0.5 * grain), chip * 0.8);
        // dirt and gravel dust on the outer part: a soft film (more beside the traps and on exits), grit specks near
        half outerD = (half)saturate(ac * 2.6 - 1.45 + isSaus * 0.5);
        kc = lerp(kc, _Dust.rgb * (0.72 + 0.5 * grain), saturate(outerD * (0.15 + 0.55 * (half)kDirt) * (0.5 + blotch)) * 0.55);
        half spk = saturate((grain - 0.1) * 7.0) * (half)fine * outerD * (half)saturate(kDirt * 2.0 - 0.3);
        kc = lerp(kc, half3(0.60, 0.56, 0.50), spk * 0.55);
#else
        kc *= 1.0 - 0.38 * saturate(1.0 - (half)ac * 3.0) * blotch * (half)(0.4 + 0.6 * kwear); // rubber, its mean
        kc = lerp(kc, _Dust.rgb * 0.75, (half)saturate(ac * 2.6 - 1.45) * 0.2 * (0.5 + (half)kDirt));
#endif
        // outer lip (and a sausage's inner foot): the last ~1.5 pixels fade to dark dirt, as the road edge does
        // (softer polygon edge against the verge)
        half lipW = (half)min(1.5 * wk, 0.5);
        kc = lerp(kc, _Dust.rgb * 0.4, 0.7 * (half)saturate((ac - (1.0 - lipW)) / max(lipW, 1e-4)));
        kc = lerp(kc, _Dust.rgb * 0.4, 0.6 * (half)isSaus * (half)saturate((lipW - ac) / max(lipW, 1e-4)));
        col = kc;
    }
#endif

    // ---- edge dirt (this side's amount and reach: per vertex): a dusty film reaching 0.5-2 m in from the edge
    // (wandering), over the kerb too, with a fine scatter of gravel thrown onto it next to the traps (its mean tone only)
    half ed = i.dirt.x;
    half eb = (half)saturate((ae - (float)i.dirt.z) * (float)i.dirt.w);
    eb *= eb;
    half3 soil = _Dust.rgb * half3(0.98, 0.9, 0.78) * (0.95 + 0.3 * grain);
    // (kerbs 0.35 -> 0.23: the even tan film turned the red blocks orange; their own outer dust and specks stay)
    col = lerp(col, soil, eb * ed * (0.5 - 0.27 * kerbF) * (0.55 + 0.45 * blotch) * (1.0 - 0.6 * rub));
    half stoneP = saturate(eb * (ed - 0.25) * 0.75);
    col = lerp(col, half3(0.62, 0.58, 0.52), stoneP * 0.12);

#if defined(ROAD_HQ) && defined(F2_ULTRA)
    light = i.color.rgb + sunc * (i.misc.w * shade); // (the kerbs relit sunc per pixel)
#endif

    // ---- wet (Weather.cs: damp 0.5, wet 1). A uniform branch: on a dry race, most of them, none of the wet maths runs
    // (~80 ALU a pixel on High, ~35 on Low); the picture is the same as before
#ifdef ROAD_HQ
    half wetG = 0.0;
#endif
    UNITY_BRANCH
    if (_Wet > 0.0)
    {
        // damp already looks well wet off the line; in the damp the racing line has dried (none of that when wet)
        half wetH = (half)_Wet;
        half wv = saturate(wetH * 1.6);
        half dryLine = kerb ? 0.0 : broad * saturate(2.0 - 2.0 * wetH);
        half wet = wv * (1.0 - 0.85 * dryLine);
#ifdef ROAD_HQ
        // standing water (wet only): in the low, resurfaced patches and dips of the macro layer, off the line and
        // towards the edges where the camber drains to
        half low = saturate((blotch + 0.6 * patch - 0.58) * 5.0) + edge * 0.5;
        half pool = kerb ? 0.0 : saturate(low * saturate(abs(x) * 0.8 - 1.0) * saturate(wetH * 2.0 - 1.0));
#else
        half pool = 0.0;
#endif
        // wet asphalt is about half as bright; paint and kerbs (smooth, light) darken less; water darkens more still
        half darken = kerb ? 0.28 : 0.45 - 0.23 * paint;
        col *= (1.0 - wet * darken) * (1.0 - 0.3 * pool);
        // rain (wet only): the cloud deck takes most of the direct sun and blurs what is left, so the sun share on the
        // road drops and the sharp mask fades towards a soft mean; a little more sky light (no extra read)
        half rainK = saturate(wetH * 2.0 - 1.0);
        light = i.color.rgb * (1.0 + 0.2 * rainK) + sunc * (i.misc.w * lerp(shade, 0.75, 0.8 * rainK) * (1.0 - 0.5 * rainK));
        sunVis *= 1.0 - 0.8 * rainK;
#ifdef ROAD_HQ
        // rubber, paint and puddles are the smoothest, so they shine most
        wetG = saturate(wet * (0.75 + 0.25 * paint + 0.3 * rub + 0.3 * tar) + pool);
#else
        // Low: the sky mirror (the sky over the road as bright as the open sky, less in tunnels and deep shade), with
        // the Fresnel term from the vertex shader; no glint
        col *= light;
        half skyVis = saturate(dot(light, half3(0.3, 0.59, 0.11)) * 1.4);
        col = lerp(col, unity_FogColor.rgb * skyVis, saturate((0.02 + 0.98 * i.fres) * wet * 0.85));
        light = half3(1.0, 1.0, 1.0);
#endif
    }
    col *= light;

#ifdef ROAD_HQ
    // ---- sheen: a soft, broad forward-scatter lobe off the geometric normal (the road brightens looking towards the
    // sun), smoother on rubber, paint and kerbs; the sky at grazing angles. No per-pixel normal, no glints.
    float3 V = normalize(i.view.xyz);
    half3 N = normalize(i.n.xyz);
    half3 R = reflect(-(half3)_SunDir.xyz, N);
    half s = saturate(dot((half3)V, R));
    half lobe = saturate(s * 1.6 - 0.6); lobe *= lobe;
    half s2 = s * s, s4 = s2 * s2, s8 = s4 * s4, s16 = s8 * s8;
    half gloss = 0.35 + 0.2 * rub + 0.4 * paint + 0.35 * tar; // (kerbs: no extra gloss; their sheen is held down in kv below)
    // (dry sheen held down: RR3's sunlit asphalt is a neutral mid grey, about 150-160 sRGB)
    half f = 1.0 - saturate(dot((half3)V, N)); half f2 = f * f; half fres = f2 * f2 * f;
    // the dry sheen fades at steep views (TV cameras, high replays): it made the road pale and pinkish from above;
    // full at chase / cockpit angles (N.V < ~0.2)
    // kerbs: a quarter of the sheen at most (matt non-slip paint; the white sheen and the sun's broad lobe below turned
    // the red blocks salmon pink looking towards the sun). The gloss term's kerb share went, so the op count is the same
    half kv = saturate(f + 0.2 - 0.5 * kerbF); kv *= kv;
    half3 spec = _SunCol.rgb * ((lobe * 0.24 + s16 * 0.28) * gloss * sunVis * kv);
    half3 skyF = unity_FogColor.rgb * (fres * 0.13 * (0.6 + 0.4 * gloss));
    half3 add = spec + skyF;
    // ---- into the sun (lighting lane, Dec 2026): rough asphalt's own sun sheen, a GGX lobe (roughness 0.6, F0 0.04).
    // Looking along the road towards the sun it shines in a broad bright band, brightest at the grazing chase / cockpit
    // views and under a low sun; the rubbered line and the paint a little more; nothing looking away from the sun, and
    // faded from above (kv). Scaled by the sun that reaches the pixel (the bake's visibility x the shade mask), so tree
    // and stand shadows cut it; capped (a low sun's glare would white the road out). ~15 ALU, no reads. Float maths.
    {
        float3 Ls = _SunDir.xyz;
        float3 Hs = normalize(Ls + V);
        float3 Nf = (float3)N;
        float nh = saturate(dot(Nf, Hs)), nls = saturate(dot(Nf, Ls)), nvs = saturate(dot(Nf, V)), vh = saturate(dot(V, Hs));
        float dd = nh * nh * (0.36 - 1.0) + 1.0;
        float fv = 1.0 - vh, fv2 = fv * fv;
        float Fs = 0.04 + 0.96 * fv2 * fv2 * fv;
        // pi x the BRDF (D's 1/pi cancels): the same units as the diffuse (col = albedo x light)
        float bp = 0.36 / (dd * dd) * Fs / (4.0 * (nls * 0.7 + 0.3) * (nvs * 0.7 + 0.3));
        float sk = min(bp, 1.5) * (0.75 + 0.7 * (float)(gloss - 0.35)) * (1.0 + _F2SheenTune) * (1.0 - _F2SheenOff) * (1.0 - 0.7 * _Wet);
        add += sunc * (half)((float)i.misc.w * (float)shade * sk * (float)kv);
    }
    UNITY_BRANCH
    if (_Wet > 0.0)
    {
        // wet: a water film mirrors the sky (Schlick, F0 = 0.02 for water) and the sun in a bright streak (s^128 off
        // the smooth geometric normal), dimmed by the overcast
        half s32 = s16 * s16, s128 = s32 * s32; s128 *= s128;
        add += _SunCol.rgb * ((s32 * 0.8 + s128 * 3.0) * wetG * (1.0 - 0.7 * (half)_Wet) * (0.3 + 0.7 * sunVis)) - skyF * wetG;
        // the mirror: the trackside cube (CarEnv.cs, the one the car paint reads) along the reflected view, so stands,
        // trees and the cloud deck show in the water; ONE read, blurred a mip for the rain-rippled film. Skipped while
        // CarEnv bakes (neutral grade: the cube being drawn may be the bound one) and without a cube: the sky colour,
        // as bright as the open sky, less in tunnels and deep shade
        half skyVis = saturate(dot(light, half3(0.3, 0.59, 0.11)) * 1.4);
        half3 mir = unity_FogColor.rgb * skyVis;
        if (_F2EnvOn > 0.5 && (float)wetG > 0.02 && abs((float)_GradeExposure - 1.0) + abs((float)_GradeContrast - 1.0) > 0.001)
        {
            float3 Rv = reflect(-V, (float3)N);
            Rv.y = abs(Rv.y);
            mir = UNITY_SAMPLE_TEXCUBE_LOD(_F2EnvCube, Rv, 1.2).rgb * (0.6 + 0.4 * skyVis);
        }
        col = lerp(col, mir, saturate((0.02 + 0.98 * fres) * wetG * 0.95));
    }
    col += add;
#endif

    fixed4 c = fixed4(col, 1);
    UNITY_APPLY_FOG(i.fogCoord, c);
    c.rgb = F2Grade(c.rgb); // colour grade + tone curve (Grade.cginc)
    return c;
}
#endif
