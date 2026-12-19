// Car paint for phones: one pass, no textures. The look aims at the polished "showroom" cars of mobile racers:
//  * base colour lit by the car's sun (with a little wrap, so the flanks never go dead-dark) and the sky (SH),
//  * a clear coat that mirrors the sky probe almost unblurred on glossy paint (Medium / High with CarEnv.cs: a small
//    baked cube of the world round the player's stretch of the lap instead: trees, stands, fences in the paint); Fresnel F0 0.04 with an x^4 rise
//    (a touch broader than Schlick's x^5), so the sky reads on the flanks and not only at the silhouette; colour-
//    preserving on saturated paint (KeepHue): deep reds stay red instead of going pink under the sky,
//  * below the horizon the coat reflects the road instead of the sky, which gives the body its horizon line:
//    crisp on glossy paint, soft on rubber (the line's width follows the gloss),
//  * a sun highlight whose size follows the gloss (exp2 mapping: broad soft sheen on rubber, tight on metal, a
//    tight lobe plus a pin-point glint on clear coat), and a metallic tint for metal parts.
// _Wet (global, Weather.cs: 0 dry .. 1 wet): a water film on the body: slightly darker, deeper base, a glossier and
// stronger clear coat. No extra cost when dry beyond a few multiplies.
// _CarLit (global, 0..1) dims reflections when the car is in a baked shadow (tunnel, under buildings).
// Livery (_Livery = 1 + style 0..3, body paint only; LiverySplit): a second colour on the engine cover, sidepods / nose, with a
// thin accent line along its edge. The areas are curves of the car's object-space position (no UVs, no mask texture),
// smoothed over the pixel's footprint: clean edges at any distance. The lower sidepods are bare carbon (Skirt), the body
// has a couple of panel seams with fasteners (PanelLines), and a team can run matte paint (_DecoB.w).
// Stickers (CarDecals.cs, Tools/CarDecals): sponsors, the team's name and badge and the race number from ONE small
// R8 atlas (_F2Decals). The mesh's UV0.y holds the sticker slot of each triangle (made at load); a slot is a box in
// object space (_F2DSlots rows), so a pixel outside any sticker costs one compare, a sticker pixel one texture read.
// Detail (car.bytes F2M2 vertex colours): R = baked ambient occlusion (_AO = strength), G = brake-disc mask.
// One keyword per kind of part (set by CarModel, all variants always compiled), nothing extra for the body paint:
//  _CARBON  procedural 2x2 twill weave (~3 mm tows, as real cloth) from object position, faded out by its own pixel
//           size (fwidth) once a tow is narrower than ~4 pixels, so it never shimmers and never reads as "bricks" from
//           the cockpit; lacquered (sharp, faint coat); the halo (_Rim) is satin paint with no weave;
//           with _Under = 1 only down-facing surfaces become carbon (wing undersides of painted parts)
//  _TYRE    wheel frame (x = axle): tread sheen that dulls with _Wear and _Dirt, subtle moulded sidewall bands, and the
//           compound stripe in _Color2 on the sidewall ring CarModel.LatheTyre marks with vertex colour G = 1
//  _WHEEL   rims, discs, calipers: brake dust darkening (_Dust) and disc glow (_Glow, from the brake temperature)
//  _HELMET  Unity sphere: a mirrored visor band and a thin accent stripe (_Color3) over the top (fallback helmet only)
//  _MERGED  rival cars (CarModel.CreateMergedRival): the whole car in one mesh (car_far) or body + 4 wheels (car_lod),
//           ONE material shared by every rival. Vertex colour A = part ID (see MMat below), R = baked AO with its
//           strength already applied, G = brake-disc mask. Everything that differs per car (livery, stripe, brake
//           glow, dust, tyre wear, rear-light state) comes from a MaterialPropertyBlock, declared as GPU-instanced
//           properties (multi_compile_instancing): on GLES3/Vulkan/Metal equal meshes of all rivals draw as one
//           instanced call; on GLES2 (no instancing) the same properties are plain uniforms and each renderer is one
//           draw call with the shared material (no material switch between cars).
//           The driver (DriverModel.cs) uses this path too: merged into a rival's body, or as the player's own skinned
//           mesh with one non-instanced material (part IDs 12..19: matte suit and gloves, glossy helmet, dark visor).
// PRECISION RULE (GLES3 / Vulkan): every comparison, step() and ?: test, and every mask built from them, is FLOAT,
// never half. On mobile `half` compiles to min16float, and FXC turns step()/compare chains on min16float values into
// integer mask ops with min-precision operands ("Invalid Bytecode: Incompatible min precision type ... Expected int or
// uint"). That error fails the program, Unity then drops the WHOLE shader on gles3/vulkan and draws the cars with the
// Fallback (flat, unlit-looking colour, no livery split, no clear coat). Colours and lighting may stay half.
Shader "F2/CarPaint"
{
    Properties
    {
        _Color ("Color", Color) = (0.8, 0.05, 0.07, 1)
        _Coat ("Clear coat", Range(0, 1)) = 1
        _Gloss ("Gloss", Range(0, 1)) = 0.9
        _Metal ("Metal", Range(0, 1)) = 0.2
        _Color2 ("Livery secondary", Color) = (0.93, 0.93, 0.94, 1)
        _Color3 ("Livery accent", Color) = (0.1, 0.1, 0.11, 1)
        _Livery ("Livery split (0 off, 1 + style 0..3)", Float) = 0
        _AO ("Baked AO strength (vertex R)", Range(0, 1)) = 0
        _Under ("Carbon only underneath", Float) = 0
        _Wear ("Tyre wear", Range(0, 1)) = 0
        _Dirt ("Tyre dirt", Range(0, 1)) = 0
        _PrintBlur ("Tyre print smear (fast wheel: one red ring)", Range(0, 1)) = 0
        _TyreR ("Tyre radius (object units)", Float) = 0.33
        _Dust ("Brake dust", Range(0, 1)) = 0
        _Glow ("Brake disc glow", Color) = (0, 0, 0, 0)
        _TyreRad ("Merged: tyre radius front, rear", Vector) = (0.33, 0.33, 0, 0)
        _Far ("Merged: far model (no carbon weave, no tyre sheen)", Float) = 0
        _Mirror ("Mirror glass where |x| > 0.45 (metal part)", Float) = 0
        _Rim ("Carbon: halo look (titanium edge sheen, dark inside face)", Float) = 0
        _Cockpit ("Carbon: cockpit surround (padded headrest, shade inside the tub)", Float) = 0
        _Ghost ("Ghost fade (penalty; per renderer via MaterialPropertyBlock, CarGhost.cs)", Range(0, 1)) = 0
        _Flap ("Rear-wing flap open 0..1 (CarModelFlap.cs; a merged rival uses _GhostV.y)", Float) = 0
        _Cull ("Cull (2 back; 0 off: thin single-skin parts drawn from both sides, CarModel.FaceTwins)", Float) = 2
        _LivP ("Livery primary (stickers on the wings / carbon; the body paint's own is _Color)", Color) = (0.8, 0.05, 0.07, 1)
        _DecoA ("Stickers: sponsor cells 1..4 (x < 0: none)", Vector) = (-1, -1, -1, -1)
        _DecoB ("Stickers: team name cell, badge, number (< 0 none), matte 0..1", Vector) = (-1, -1, -1, 0)
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    #include "CarGhost.cginc"
    float _Ghost; // ghost fade 0..1 (CarGhost.cginc; plain uniform, set through a per-renderer MaterialPropertyBlock;
                  // read only in the F2_GHOST variant, which CarGhost.cs swaps in on a twin material while a car is a ghost)
    #define CARBON_BASE half3(0.022, 0.024, 0.028)
    // 2x2 twill from the object position: (brightness, highlight) multipliers; each tow is a little cylinder (brighter
    // along its crown) and catches the light more in one direction. fade 0 = plain (1, 1).
    float2 Weave(float3 op, float3 on, float fade)
    {
        float3 an = abs(on);
        float2 w = (an.x > max(an.y, an.z) ? op.zy : (an.y > an.z ? op.xz : op.xy)) * 300.0; // ~3.3 mm tows (was 6 mm: a coarse herringbone from the cockpit)
        float2 cell = floor(w), fr = frac(w);
        float sel = step(0.5, frac((cell.x + cell.y) * 0.25));
        float across = lerp(fr.y, fr.x, sel), prof = 4.0 * across * (1.0 - across);
        return float2(lerp(1.0, lerp(0.92, 1.04, prof) * lerp(0.97, 1.03, sel), fade), lerp(1.0, lerp(0.8, 1.2, sel) * prof * 0.8 + 0.6, fade)); // subtle: real twill reads as a shimmer in the clear coat, not as bricks
    }
    // how much weave to show: full while a tow covers 4+ pixels, gone below 2 (derivatives: call outside branches)
    float WeaveFade(float3 op) { float3 d = fwidth(op) * 300.0; return saturate(2.0 - 4.0 * max(d.x, max(d.y, d.z))); }
    // Close-up detail from a tiny global texture (CarMicro.cs; _F2MicroK 0 = off): a 64 px noise tile (RGBA).
    // tex2Dlod with the lod worked out from the pixel's footprint in object units (fwm, taken by
    // the caller OUTSIDE any branch), so there is no implicit derivative inside a branch, the mips fade the noise to
    // neutral by themselves, and every use below is skipped (no read at all) once a texel is smaller than a pixel.
    sampler2D _F2Micro;
    float _F2MicroK;
    // noise tile on the plane that faces the surface, `scale` tiles per object unit
    float4 Micro(float3 op, float3 on, float scale, float lod)
    {
        float3 an = abs(on);
        float2 w = (an.x > max(an.y, an.z) ? op.zy : (an.y > an.z ? op.xz : op.xy)) * scale;
        return tex2Dlod(_F2Micro, float4(w, 0.0, lod));
    }
    // lod of a tile with `scale` tiles per unit (64 texels each) for a footprint fwm, and how much of the detail is left
    float MicroLod(float fwm, float scale) { return log2(max(fwm * scale * 64.0, 1.0)); }
    // Rubber up close, on the TREAD and shoulders only (the sidewalls stay smooth and clean, as on a real F1 tyre): fine
    // grain in the highlight size and the sky mirror. (No pale scuffs / marbles any more, Dec 2026, Adi: "remove those
    // particles": the second, coarser read drew light grey flakes over the whole tread, near and in the chase view.)
    // op: the wheel frame (x = axle), on: its normal. Cylindrical (an integer number of tiles round the tyre: no seam).
    // Pixels where a 1.1 mm texel is smaller than a pixel (beyond ~3 m) and every sidewall pixel leave before any read.
    void TyreMicro(float3 op, float3 on, float fwm, inout half3 base, inout half coatK, inout half glossAdd)
    {
        float tw = 1.0 - smoothstep(0.55, 0.85, abs(on.x)); // 1 on the tread, 0 on the flat sidewall
        float th = atan2(op.z, op.y);
        if (tw > 0.5)
        {
            float lg = MicroLod(fwm, 14.0);
            float mk = _F2MicroK * tw * saturate(2.5 - lg);
            if (mk < 0.002) return;
            float4 g = tex2Dlod(_F2Micro, float4(th * 4.6208, op.x * 14.0, 0.0, lg));                  // 29 tiles round
            glossAdd += (half)((g.r - 0.5) * 0.16 * mk);
            coatK *= 1.0 + (half)((g.g - 0.5) * 0.5 * mk);
        }
        else
        {
            // the sidewall (Adi, Dec 19: "looks so clean and plain"): moulded rubber grain, a soft mottle in the tone and the
            // sheen (no light flakes: near-black rubber stays near-black). Polar: 24 tiles round (no seam), ~1.4 mm grain.
            // ONE read, only within ~3 m (the mips fade it to plain rubber; farther pixels leave before the read)
            float lg = MicroLod(fwm, 11.0);
            float mk = _F2MicroK * saturate(2.5 - lg);
            if (mk < 0.002) return;
            float4 g = tex2Dlod(_F2Micro, float4(th * 3.8197, length(op.yz) * 11.0, 0.0, lg));           // (24 / 2 pi)
            base *= 1.0 + (half)((g.b - 0.5) * 0.6 * mk);
            glossAdd += (half)((g.r - 0.5) * 0.22 * mk);
            coatK *= 1.0 + (half)((g.g - 0.5) * 0.7 * mk);
        }
    }
    // tyres near the road (Adi, Dec 19: "the bottom of the tire looks bright, not natural"): the road under the car
    // hides the sky there and sends back little light. 0 at the axle and above, 1 at the contact patch. Wheel objects:
    // object space is the wheel frame (x = axle), rObj = the tyre radius in object units.
    float TyreLow(float3 wp, float rObj)
    {
        float sc = length(float3(unity_ObjectToWorld._m01, unity_ObjectToWorld._m11, unity_ObjectToWorld._m21));
        return saturate((unity_ObjectToWorld._m13 - wp.y) / max(rObj * sc, 1e-3));
    }
    // ground shade: the tyre's lower half (smooth, ~0.2 of the light left at the patch) and every surface facing the road
    // (floor, diffuser, wing undersides: they see the shaded asphalt under the car, not the sky)
    half GroundOcc(float tyLow, float ny)
    {
        float t = tyLow * tyLow * (3.0 - 2.0 * tyLow);
        return (half)((1.0 - 0.8 * t) * (1.0 - 0.45 * saturate(-ny)));
    }
    // how much of the haze veil (CAR_AIR) a vertex takes: none on the tyres (Adi, Dec 19: it greyed their black, most
    // at the bottom) and less on surfaces facing the road (in the car's own shade)
    float CarAirW(float ny, float colA)
    {
        float w = saturate(ny * 0.7 + 0.3);
        #if defined(_TYRE)
        w = 0.0;
        #elif defined(_MERGED)
        float vid = floor(colA * 255.0 + 0.5);
        w *= 1.0 - saturate(step(3.5, vid) * step(vid, 5.5) + step(abs(vid - 9.0), 0.5));
        #endif
        return w;
    }
    // the compound print on rubber (Adi, Dec 19: the red "looks lit", "like it has thickness"): ink soaked into black
    // rubber is darker and a touch duller than the paint colour, and matte
    #define PRINT_COL(c) ((lerp((c), dot((c), half3(0.333, 0.333, 0.333)).xxx, 0.12)) * 0.5)
    // The compound print on the sidewall ring, minimal like the real tyre (CarMicro.cs bakes it into a 1024 x 48 R8 strip: the angle round
    // the wheel across, the print area's radius up: two solid arcs down the sides, the wordmark on top, a short text at the
    // bottom (upright); coverage 1 = the compound colour, 0 = black rubber). op: the wheel frame (x = axle); v: 0 at the inner edge of
    // the print area, 1 at the outer edge. The wordmark reads clockwise with its feet to the rim, on both sidewalls. tex2Dlod with
    // the lod from the footprint (the mips average the print to a half-tone ring in the distance).
    sampler2D _F2Print;
    float _F2PrintK; // 0 = off (the solid ring); compared: float
    float TyrePrint(float3 op, float v, float fwm)
    {
        float side = op.x >= 0.0 ? 1.0 : -1.0;
        float u = frac(0.5 + side * atan2(op.z, op.y) * 0.15915494); // (+: clockwise seen from outside the sidewall; checked on shots of both sides)
        return tex2Dlod(_F2Print, float4(u, v, 0.0, MicroLod(fwm, 10.4))).r;
    }
    // A fast wheel shows no words: pb (0..1, CarModel: how far the wheel turns per frame, the same smear as the rim's spokes) blends the
    // print into ONE soft red ring round the middle of the print area, like the real tyre's colour band at speed. Only the needed side is
    // computed: a still wheel reads the texture (as before), a fast one skips the texture read and does a few ALU ops (cheaper than before).
    // Wet-weather tread (Adi, Dec 13): the full wet and the intermediate are grooved, the slicks stay smooth. kind = the compound
    // stripe's alpha (CarModel.SetStripe): 1 slick (the caller skips this: no cost in the dry), 0.5 intermediate, 0 full wet.
    // Analytic, no texture: wet = channels round the wheel + curved drains (same cost as one chevron set); inter = fine chevron sipes. Anti-aliased from the pixel footprint (fwm, no derivatives in the branch); grooves too small to see
    // (far away) or smeared by a fast wheel (pb) turn into their average, a slightly darker tread. Returns 0..1 = in a groove.
    float TreadGroove(float3 op, float rT, float kind, float fwm, float pb)
    {
        float s = abs(op.x) / (0.45 * rT);                                 // 0 at the centre line .. ~1 at the shoulder
        float th = atan2(op.z, op.y) * 0.15915494;                         // turns round the wheel
        float lat = smoothstep(0.08, 0.15, s) * (1.0 - smoothstep(0.90, 0.98, s));
        float aw = fwm / (0.45 * rT) * 0.7 + 0.002;                        // footprint across the tread (s units)
        float g, mean;
        if (kind < 0.25)
        {
            // full wet: four deep channels round the wheel (s = 0.22, 0.62 each side) and wide curved drains from the outer
            // channel out to the shoulder, staggered (18 round the wheel), sweeping back like the real wet tyre
            float ch = max(1.0 - smoothstep(0.05 - aw, 0.05 + aw, abs(s - 0.22)), 1.0 - smoothstep(0.045 - aw, 0.045 + aw, abs(s - 0.62)));
            float n = 18.0, u = s - 0.62;
            float t = th * n + u * u * 2.2 + u * 0.8;                       // a curve, not a straight chevron
            float aa = fwm * (n / (6.2832 * rT) + 2.0 / (0.45 * rT)) * 0.7 + 0.002;
            float e = 0.5 - abs(frac(t) - 0.5);
            float drain = (1.0 - smoothstep(0.13 - aa, 0.13 + aa, e)) * smoothstep(0.60, 0.66, s) * (1.0 - smoothstep(0.92, 0.98, s));
            g = max(ch, drain);
            mean = 0.30 * lat;
            g = lerp(g, mean, saturate(max(pb, max(aa, aw * 10.0) * 3.0 - 0.3)));
        }
        else
        {
            // intermediate: finer chevron sipes sweeping out from the centre
            float n = 40.0, k = 2.6, w = 0.10;
            float t = th * n + s * k;
            float aa = fwm * (n / (6.2832 * rT) + k / (0.45 * rT)) * 0.7 + 0.002;
            float e = 0.5 - abs(frac(t) - 0.5);
            g = (1.0 - smoothstep(w - aa, w + aa, e)) * lat;
            mean = 2.0 * w * lat * 0.9;
            g = lerp(g, mean, saturate(max(pb, aa * 3.0 - 0.3)));
        }
        return g;
    }
    float TyrePrintB(float3 op, float v, float fwm, float pb)
    {
        float c = 0.0, l = 0.0;
        if (pb < 0.995) c = TyrePrint(op, v, fwm);
        if (pb > 0.005) l = 0.92 * (1.0 - smoothstep(0.09, 0.21, abs(v - 0.5)));
        return lerp(c, l, pb);
    }
    // Highlight shoulder for the lit base colour (hue kept: the whole colour is scaled by one factor, so a white stays
    // white and never turns grey or tinted). The grade clips a neutral at ~0.6 (Monza), and sunlit white paint arrives
    // at 1.3-1.7: the whole engine cover was one flat 255. Unsaturated paint rolls off softly from 0.3 towards 0.58
    // (sunlit ~247, a flank turned away ~228, shade ~193); saturated paint (and 'satW', the driver's fabric) keeps the
    // existing roll-off on its strongest channel. All float (see the PRECISION RULE above).
    // December 2026: the grade's filmic curve (Grade.cginc F2Tone) now has the long, soft shoulder itself, so this roll
    // starts much higher (Grade.cs PaintRoll: knee / ceiling for unsaturated paint, knee / slope for saturated paint)
    // and only catches what the curve would still clip. (Before: knee 0.3, ceiling 0.58, the sunlit flank and the shade
    // side of a white car came out 247 / 193: one flat tone.)
    float4 _F2PaintRoll; // x: knee (unsaturated), y: 1 / (ceiling - knee), z: knee (saturated), w: slope (saturated)
    float3 PaintRoll(float3 df, float satW)
    {
        float mxc = max(df.r, max(df.g, df.b)), mnc = min(df.r, min(df.g, df.b));
        float satc = saturate((mxc - mnc) / max(mxc, 0.002));
        float rollS = 1.0 / (1.0 + _F2PaintRoll.w * max(mxc - _F2PaintRoll.z, 0.0));
        float h = max(mxc - _F2PaintRoll.x, 0.0);
        float rollW = (min(mxc, _F2PaintRoll.x) + h / (1.0 + h * _F2PaintRoll.y)) / max(mxc, 0.002);
        return df * lerp(rollW, rollS, max(satc * satc, satW));
    }
    // Livery areas from the car's own shape (object space: +z forward, nose tip at z 2.8, x across, y up). style 0:
    // engine cover + sidepod tops + nose tip; 1: engine cover + the whole nose cone; 2: the whole sidepods + nose tip;
    // 3: a centre stripe down nose and engine cover. d is a distance-like function of the position (+ inside the
    // secondary, unit slope), so the edge is a clean curve smoothed over the pixel's footprint fwm (the old tests on
    // the facet normals tore along the mesh). Returns (secondary weight, accent weight): the accent is a 1.2 cm line
    // just outside the secondary. ~20 ALU (one style's branch: style is per material / per car).
    float2 LiverySplit(float3 p, float style, float fwm)
    {
        float ax = abs(p.x), y = p.y, z = p.z;
        float d;
        if (style < 0.5)
        {
            float t = saturate((z + 0.40) * 2.5); float xb = 0.30 * t * t * (3.0 - 2.0 * t);
            d = max(min(min((y - 0.505 - 0.15 * z) * 0.989, ax - xb), 0.93 - z), (z - 2.40 - 0.9 * ax) * 0.7435);
        }
        else if (style < 1.5)
        {
            float xc = 0.29 - 0.06 * saturate(-(z + 0.2) * 0.909);
            d = max(min(min(xc - ax, -0.02 - z), y - 0.60), (z - 1.45 - 1.2 * ax) * 0.640);
        }
        else if (style < 2.5) d = max(min(ax - 0.33, 0.90 - z), (z - 2.40 - 0.9 * ax) * 0.7435);
        else d = min(0.085 - ax, y - 0.62 + 0.20 * max(z - 1.05, 0.0) + 9.0 * step(z, 0.95));
        float w = fwm * 0.9 + 1e-4;
        float sec = smoothstep(-w, w, d);
        return float2(sec, saturate(smoothstep(-w, w, d + 0.024) - sec));
    }
    // bare carbon on the lower sidepods (below a line rising towards the front), as on the 2025-26 cars: 0..1
    float Skirt(float3 p, float fwm)
    {
        float k = min(min(0.335 + 0.035 * p.z - p.y, abs(p.x) - 0.26), min(p.z + 1.30, 0.78 - p.z));
        float w = fwm * 0.9 + 1e-4;
        return smoothstep(-w, w, k);
    }
    // two panel seams on the body paint (the nose cone's joint, z 1.42; the engine cover's rear seam, z -1.33) with
    // fasteners beside them every 5 cm: (seam, fastener) weights, faded out once a seam is under a pixel (no shimmer)
    float2 PanelLines(float3 p, float fwm)
    {
        float ax = abs(p.x);
        float fade = saturate(2.0 - fwm * 455.0);
        if (fade <= 0.0) return float2(0.0, 0.0);
        float w = 0.0009 + fwm * 0.6;
        float d1 = abs(p.z - 1.42) + 9.0 * step(0.17, ax) + 9.0 * step(p.y, 0.28);
        float d2 = abs(p.z + 1.33) + 9.0 * step(0.36, ax) + 9.0 * step(p.y, 0.42);
        float seam = (1.0 - smoothstep(0.0, w, d1)) + (1.0 - smoothstep(0.0, w, d2));
        float t = (p.x + p.y) * 20.0; float q = (t - floor(t) - 0.5) * 0.05;
        float f1 = length(float2(abs(p.z - 1.42) - 0.013, q)) + 9.0 * step(0.16, ax) + 9.0 * step(p.y, 0.30);
        float f2 = length(float2(abs(p.z + 1.33) - 0.013, q)) + 9.0 * step(0.34, ax) + 9.0 * step(p.y, 0.44);
        float fd = min(f1, f2);
        float ring = (1.0 - smoothstep(0.0035, 0.0045, fd)) * smoothstep(0.0018, 0.0028, fd) * 0.7 + (1.0 - smoothstep(0.0018, 0.0018 + w, fd)) * 0.35;
        return float2(saturate(seam), saturate(ring)) * fade;
    }
    // the body paint's own detail: bare carbon skirt (weave while big enough: wf), panel seams and fasteners, matte paint
    // (m 0..1: a dull coat and a broad sheen). ~25 ALU; the weave only on skirt pixels.
    void BodyDetail(float3 op, float3 on, float fwm, float wf, float m, inout half3 base, inout half coatK, inout half gloss0, inout half specK)
    {
        coatK *= (half)(1.0 - 0.7 * m); gloss0 = (half)lerp((float)gloss0, 0.62, m);
        float2 pl = PanelLines(op, fwm);
        base *= (half)((1.0 - 0.75 * pl.x) * (1.0 - 0.45 * pl.y)); coatK *= (half)(1.0 - 0.6 * pl.x);
        float sk = Skirt(op, fwm);
        if (sk > 0.0)
        {
            float2 wv = Weave(op, on, wf);
            base = (half3)lerp((float3)base, CARBON_BASE * wv.x, sk);
            coatK = (half)lerp((float)coatK, 0.35, sk); gloss0 = (half)lerp((float)gloss0, 0.88, sk); specK = (half)lerp((float)specK, wv.y, sk);
        }
    }
    // Stickers (see the top). slot: the triangle's sticker slot (mesh UV0.y, 0 = none); op / on: object position and
    // the normal as seen (back faces turned round); dpx / dpy: ddx / ddy of op, taken OUTSIDE any branch (the atlas
    // gradients come from them, so tex2Dgrad is exact inside this branch, also across a race number's two digits);
    // c1..c3: the livery's primary, secondary, accent; dA: the car's 4 sponsor cells; dB: team name cell, badge, number.
    // A single-skin part's back face uses the slot's twin (its own reading direction). The ink takes a livery colour
    // that stands out from the paint under it (team marks the accent first), numbers black or white; stickers are
    // glossy even on matte paint. A panel slot (rear wing endplates) first paints a team-colour plate behind it.
    sampler2D _F2Decals;
    float4 _F2DSlots[140]; // 5 rows per slot (U, V, W, info = role / twin / panel, facing), slot 0 unused (CarDecalsSlots.cs)
    float _F2DecalsOn;
    void Sticker(float slot, float3 op, float3 on, float3 dpx, float3 dpy, half3 c1, half3 c2, half3 c3, float4 dA, float4 dB,
                 inout half3 base, inout half coatK, inout half gloss0)
    {
        float k = floor(slot + 0.5);
        if (k < 0.5 || dA.x < -0.5 || _F2DecalsOn < 0.5) return;
        int b = (int)k * 5;
        float4 info = _F2DSlots[b + 3], outv = _F2DSlots[b + 4];
        if (dot(on, outv.xyz) < 0.0 && info.y > 0.5) { b = (int)(info.y + 0.5) * 5; info = _F2DSlots[b + 3]; outv = _F2DSlots[b + 4]; }
        float4 U = _F2DSlots[b], V = _F2DSlots[b + 1], W = _F2DSlots[b + 2];
        float u = dot(op, U.xyz) + U.w, v = dot(op, V.xyz) + V.w, w = dot(op, W.xyz) + W.w;
        float face = step(0.0, dot(on, outv.xyz)) * step(0.0, w) * step(w, 1.0);
        // a team-colour plate (a little larger than the sticker)
        float pan = info.z * face * step(-0.06, u) * step(u, 1.06) * step(-0.25, v) * step(v, 1.25);
        base = lerp(base, c1, (half)pan); coatK = lerp(coatK, (half)1.0, (half)pan); gloss0 = lerp(gloss0, (half)0.95, (half)pan);
        float inR = face * step(0.0, u) * step(u, 1.0) * step(0.0, v) * step(v, 1.0);
        if (inR < 0.5) return;
        float role = info.x;
        float isWord = step(role, 4.5), isBadge = step(4.5, role) * step(role, 5.5), isNum = step(5.5, role);
        // which cell: a sponsor (roles 0..3), the team's name (4), its badge (5), the number (6)
        float4 oh = saturate(1.0 - abs(role - float4(0.0, 1.0, 2.0, 3.0)));
        float cell = lerp(dot(dA, oh), dB.x, step(3.5, role));
        float row = floor(cell * 0.25 + 0.01), col = cell - 4.0 * row;
        float2 aw = float2((col + u) * 0.25, 1.0 - (row + 1.0 - v) * 0.0625);   // 256 x 64 cells, 4 x 11 from the top
        float br = floor(dB.y * 0.125 + 0.01), bc = dB.y - 8.0 * br;
        float2 ab = float2((bc + u) * 0.125, 0.1875 - br * 0.125 + v * 0.125);  // 128 x 128 badges from y 704 (v up: 1 - 832/1024 = 0.1875)
        float n = dB.z, two = step(9.5, n), hi = floor(n * 0.1 + 0.01), right = step(0.5, u);
        float d = lerp(n, lerp(hi, n - 10.0 * hi, right), two);
        float lu = lerp((u - 0.25) * 2.0, u * 2.0 - right, two);
        float2 an = float2((d + saturate(lu)) * 0.046875, v * 0.0625);            // 48 x 64 digits along the bottom
        float2 auv = aw * isWord + ab * isBadge + an * isNum;
        float2 sc = float2(0.25, 0.0625) * isWord + float2(0.125, 0.125) * isBadge + float2(0.09375, 0.0625) * isNum;
        float2 gx = float2(dot(dpx, U.xyz), dot(dpx, V.xyz)) * sc, gy = float2(dot(dpy, U.xyz), dot(dpy, V.xyz)) * sc;
        float ok = lerp(1.0, step(-0.5, dB.y), isBadge) * lerp(1.0, step(-0.5, n) * lerp(step(0.25, u) * step(u, 0.75), 1.0, two), isNum) * step(-0.5, cell);
        float a = tex2Dgrad(_F2Decals, auv, gx, gy).r * ok;
        // the ink: a livery colour that stands out from the paint here (perceived lightness apart by 0.28+), else black / white
        float3 lw = float3(0.2126, 0.7152, 0.0722);
        float lb = sqrt(dot((float3)base, lw));
        float3 bw = lerp(float3(0.86, 0.86, 0.88), float3(0.012, 0.012, 0.014), step(0.45, lb));
        float k1 = step(0.28, abs(sqrt(dot((float3)c1, lw)) - lb)), k2 = step(0.28, abs(sqrt(dot((float3)c2, lw)) - lb)), k3 = step(0.28, abs(sqrt(dot((float3)c3, lw)) - lb));
        float3 inkS = lerp(lerp(bw, (float3)c1, k1), (float3)c2, k2);
        float3 ink = lerp(lerp(inkS, lerp(inkS, (float3)c3, k3), step(3.5, role)), bw, isNum);
        base = (half3)lerp((float3)base, ink, a);
        coatK = (half)lerp((float)coatK, max((float)coatK, 0.9), a); gloss0 = (half)lerp((float)gloss0, max((float)gloss0, 0.93), a);
    }
    // Colour-preserving clear coat. A plain white-ish add of the sky over a saturated paint turned the deep red of
    // "Scarlet Dart" pink wherever the coat reflects a lot (the sidepod and nose tops seen from the cockpit, at a
    // grazing angle, mirror the bright sky overhead). Real deep paint keeps its hue: the coat's dim, diffuse sky goes
    // back out through the pigment. So the reflection's luminance is kept but, for saturated paint, the dim part of it
    // takes the paint's hue; bright reflections (clouds, the horizon glare) and the true grazing silhouette stay a
    // neutral mirror. White, grey, black and carbon (no chroma) are unchanged. graze = (1 - N.V)^4.
    half3 KeepHue(half3 refl, half3 base, half graze)
    {
        float mx = max(base.r, max(base.g, base.b)), mn = min(base.r, min(base.g, base.b));
        float sat = saturate((mx - mn) / max(mx, 0.02));
        half lr = dot(refl, half3(0.2126, 0.7152, 0.0722));
        half3 hue = base / max(mx, 0.02);
        // near-neutral surfaces (carbon 0.022/0.024/0.028, greys: sat < 0.25) stay exactly neutral: no blue/violet cast
        float k = 0.5 * sat * sat * saturate(sat * 4.0 - 1.0) * (1.0 - graze) * saturate(1.5 - lr * 1.6); // (was 0.8: the sidepods seen from the cockpit lost every trace of the sky and read as flat red)
        return lerp(refl, hue * lr, (half)k);
    }
    #if defined(_MERGED)
        UNITY_INSTANCING_BUFFER_START(CarProps)
            // float4 only: half / fixed members in an instanced constant buffer are laid out or read wrongly by some
            // mobile drivers. The livery primary is _Color itself (Unity's own instancing pattern), so any path that
            // ends up without the instanced data (a fallback shader, a stripped variant) still shows the team colour
            // and never the material's default red.
            UNITY_DEFINE_INSTANCED_PROP(float4, _Color)    // livery primary
            UNITY_DEFINE_INSTANCED_PROP(float4, _LivB)     // livery secondary (wings, split areas)
            UNITY_DEFINE_INSTANCED_PROP(float4, _LivC)     // livery accent; a = 1 split on
            UNITY_DEFINE_INSTANCED_PROP(float4, _GlowF)    // brake-disc glow, front axle
            UNITY_DEFINE_INSTANCED_PROP(float4, _GlowR)    // rear axle
            UNITY_DEFINE_INSTANCED_PROP(float4, _LightCol) // rear / rain light emission (brake, wet, harvest blink)
            UNITY_DEFINE_INSTANCED_PROP(float4, _StripeCol)// tyre compound stripe; a: tread 1 slick, 0.5 inter, 0 wet
            UNITY_DEFINE_INSTANCED_PROP(float4, _Axle)     // brake dust front, rear; tyre print smear front, rear (zw)
            UNITY_DEFINE_INSTANCED_PROP(float4, _TyreWD)   // tyre wear front, dirt front, wear rear, dirt rear
            UNITY_DEFINE_INSTANCED_PROP(float4, _HelmA)    // driver's helmet: shell colour
            UNITY_DEFINE_INSTANCED_PROP(float4, _HelmB)    // driver's helmet: design colour (brow band, centre stripe)
            UNITY_DEFINE_INSTANCED_PROP(float4, _GhostV)   // x = ghost fade for an instanced rival (CarModel.SetGhost); 0 by default
            UNITY_DEFINE_INSTANCED_PROP(float4, _DecoA)    // stickers: the car's 4 sponsor cells (x < 0: none; CarDecals.cs)
            UNITY_DEFINE_INSTANCED_PROP(float4, _DecoB)    // stickers: team name cell, badge, race number, matte paint 0..1
        UNITY_INSTANCING_BUFFER_END(CarProps)
        #define MP(n) UNITY_ACCESS_INSTANCED_PROP(CarProps, n)
        // the ghost fade: the plain _Ghost (the player's driver, any MPB) or a rival's instanced one
        #define GHOST_G max(_Ghost, MP(_GhostV).x)
        float4 _TyreRad; float _Far;
        float MIs(float id, float k) { return step(abs(id - k), 0.5); }
        float MId(float a) { return floor(a * 255.0 + 0.5); }
        // the livery split of the body paint (the same areas as the per-part passes below)
        half3 MLivery(float3 p, float style, float fwm, half3 c1, half3 c2, half3 c3)
        {
            float2 w = LiverySplit(p, style, fwm);
            return lerp(lerp(c1, c2, w.x), c3, w.y);
        }
        // part IDs (CarModel.Id*): 0 body paint, 1 wings (secondary), 2 carbon, 3 metal, 4/5 tyre front/rear,
        // 6/7 rim + brake front/rear, 8 rear lights, 9 tyre stripe, 11 steering wheel; the driver (DriverModel): 12 suit
        // (livery primary), 13 suit trim (secondary), 14 / 15 helmet shell / design, 16 visor, 17 dark fabric, 18 glove
        // (dark grey), 19 glove panel (livery primary).
        // base colour and (clear coat, gloss, metal): the values the per-part materials had (CarModel.CreateFromAsset)
        void MMat(float id, out half3 base, out half3 cgm)
        {
            // (linear values: CarModel gives the per-part materials the same ones via Lin(); livery colours come in
            // through CarModel.LinV: converted from sRGB once, sent as a vector on the merged path)
            base = CARBON_BASE; cgm = half3(0.35, 0.88, 0.05);                                               // 2 carbon
            float k = MIs(id, 0); base = lerp(base, MP(_Color).rgb, k); cgm = lerp(cgm, half3(1.0, 0.95, 0.06), k);
            k = MIs(id, 1); base = lerp(base, MP(_LivB).rgb, k); cgm = lerp(cgm, half3(1.0, 0.93, 0.03), k);
            k = MIs(id, 3); base = lerp(base, half3(0.45, 0.46, 0.5), k); cgm = lerp(cgm, half3(0.3, 0.85, 0.95), k);
            k = step(3.5, id) * step(id, 5.5); base = lerp(base, half3(0.015, 0.015, 0.016), k); cgm = lerp(cgm, half3(0.1, 0.35, 0.0), k);
            k = step(5.5, id) * step(id, 7.5); base = lerp(base, half3(0.02, 0.02, 0.023), k); cgm = lerp(cgm, half3(0.3, 0.55, 0.6), k); // rims and discs: satin black (CarModel mats[5])
            k = MIs(id, 11); base = lerp(base, half3(0.03, 0.03, 0.033), k); cgm = lerp(cgm, half3(0.5, 0.7, 0.1), k);
            k = MIs(id, 8); base = lerp(base, half3(1.0, 0.15, 0.12), k); cgm = lerp(cgm, half3(0.5, 0.8, 0.0), k);
            k = MIs(id, 9); base = lerp(base, PRINT_COL((half3)MP(_StripeCol).rgb), k); cgm = lerp(cgm, half3(0.12, 0.38, 0.0), k);
            // the driver: fabric is matte (a faint broad sheen), the helmet a glossy clear coat, the visor dark smoked glass
            k = step(11.5, id) * step(id, 13.5); base = lerp(base, lerp(MP(_Color).rgb, MP(_LivB).rgb, MIs(id, 13)) * 0.8, k); cgm = lerp(cgm, half3(0.06, 0.3, 0.0), k);
            k = step(13.5, id) * step(id, 15.5); base = lerp(base, lerp(MP(_HelmA).rgb, MP(_HelmB).rgb, MIs(id, 15)), k); cgm = lerp(cgm, half3(1.0, 0.95, 0.08), k);
            k = MIs(id, 16); base = lerp(base, half3(0.012, 0.013, 0.017), k); cgm = lerp(cgm, half3(1.0, 0.97, 0.3), k);
            k = MIs(id, 17); base = lerp(base, half3(0.025, 0.025, 0.028), k); cgm = lerp(cgm, half3(0.08, 0.3, 0.0), k);
            // gloves: dark grey suede-like fabric (palms, fingers) with team-colour panels (back of the hand, cuff band)
            k = MIs(id, 18); base = lerp(base, half3(0.034, 0.035, 0.038), k); cgm = lerp(cgm, half3(0.05, 0.32, 0.0), k);
            k = MIs(id, 19); base = lerp(base, MP(_Color).rgb * 0.75, k); cgm = lerp(cgm, half3(0.06, 0.3, 0.0), k);
        }
    #else
        #define GHOST_G _Ghost
    #endif
    // 2026 active aero: the rear wing's two flaps open on the straights (CarModelFlap.cs). The top flap's vertices
    // carry uv.x = 1, the middle flap's 2; each turns about its own trailing edge (model units, along x: the top flap's
    // z -1.955 y 0.905, the middle flap's z -1.917 y 0.845) so its leading edge lifts: fully open, the top flap turns
    // 0.62 rad (~36 deg) and the middle one 0.38 rad (~22 deg), both then almost flat. The pylons between them (3)
    // stretch across the opening slot: their feet (y 0.818) move with the middle flap, their heads (y 0.870) with the top
    // flap. float maths only (no compare: the tags are exact 0 / 1 / 2 / 3); ~26 ALU per vertex, nothing per pixel.
    float _Flap;
    float4 _F2FlapOpen; // fully open: x = the top flap's turn, y = the middle flap's (radians), z = the top flap's lift, w = the middle flap's (CarModelFlap.cs)
    void FlapOpen(inout float4 vtx, inout float3 nrm, float tag)
    {
        #if defined(_MERGED)
        float k = MP(_GhostV).y;
        #else
        float k = _Flap;
        #endif
        float top = saturate(tag) * saturate(2.0 - tag);       // 1 on the top flap only
        float mid = saturate(tag - 1.0) * saturate(3.0 - tag); // 1 on the middle flap only
        float pyl = saturate(tag - 2.0);                       // 1 on the pylons between them only
        float up = pyl * saturate((vtx.y - 0.818) * 19.2);     // a pylon: 0 at its foot, 1 at its head
        float wT = top + up, wM = mid + pyl - up;              // how much of each flap's turn this vertex takes
        float aT = k * _F2FlapOpen.x, aM = k * _F2FlapOpen.y;
        float sT = sin(aT), cT = cos(aT), sM = sin(aM), cM = cos(aM);
        float2 dT = vtx.zy - float2(-1.955, 0.905), dM = vtx.zy - float2(-1.917, 0.845);
        float2 qT = float2(-1.955, 0.905) + float2(cT * dT.x - sT * dT.y, sT * dT.x + cT * dT.y);
        float2 qM = float2(-1.917, 0.845) + float2(cM * dM.x - sM * dM.y, sM * dM.x + cM * dM.y);
        qT.y += k * _F2FlapOpen.z; qM.y += k * _F2FlapOpen.w;
        vtx.zy += wT * (qT - vtx.zy) + wM * (qM - vtx.zy);
        float2 nT = float2(cT * nrm.z - sT * nrm.y, sT * nrm.z + cT * nrm.y), nM = float2(cM * nrm.z - sM * nrm.y, sM * nrm.z + cM * nrm.y);
        nrm.zy += wT * (nT - nrm.zy) + wM * (nM - nrm.zy);
    }
    ENDCG
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            // thin single-skin parts (wings, floor, suspension, tub, mirrors, tyres) and the merged rivals: both sides
            // from ONE set of triangles (Cull Off + the facing below) instead of a mirrored twin of every triangle
            // (CarModel.Twin): the same picture with half their vertices and triangles
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #pragma multi_compile_local __ _CARBON _TYRE _WHEEL _HELMET _MERGED
            #pragma multi_compile_local __ F2_GHOST // ghost twin materials only (CarGhost.cs): the normal variant has no clip()
            #pragma multi_compile_instancing
            #pragma multi_compile __ F2_ULTRA_SHADOWS // Ultra level only: the cars' real sun shadow (UltraShadow.cs)
            #include "UnityCG.cginc"
            #include "Grade.cginc"
            // the air between the camera and the car: a thin veil of the scene's haze colour (vertex only, one min), so the
            // car sits in the same air as the track instead of looking cut out (Adi, Dec 19). Scales with the haze, 0 at night.
            float _F2CarAir;
            #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
            #define CAR_AIR(o, w) o.fogCoord.a = min(o.fogCoord.a, 1.0 - _F2HazeP.z * _F2CarAir * (w))
            #else
            #define CAR_AIR(o, w)
            #endif
            #include "Lighting.cginc"
            #include "UltraShadow.cginc"

            #if !defined(_MERGED)
            fixed4 _Color, _LivP;
            float4 _DecoA, _DecoB; // stickers (CarDecals.cs; the merged rivals have them instanced)
            #endif
            fixed4 _Color2, _Color3;
            float _Livery, _Mirror, _Under; // (compared / used in step(): full float, see the note at the top)
            float _Rim, _Cockpit;           // (masks: float)
            half _AO, _Wear, _Dirt, _TyreR, _Dust;
            float _PrintBlur;               // the tyre print's smear 0..1 (compared: float)
            half4 _Glow;
            half _Coat, _Gloss, _Metal;
            half _CarLit;
            half _Wet;
            half4 _GroundRefl;
            float _F2EnvOn, _F2EnvMix; // (CarEnv.cs; compared: float)
            UNITY_DECLARE_TEXCUBE(_F2EnvCube);
            UNITY_DECLARE_TEXCUBE_NOSAMPLER(_F2EnvCube2);

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wp : TEXCOORD0;
                half3 n : TEXCOORD1;
                half3 amb : TEXCOORD2;
                UNITY_FOG_COORDS(3)
                float3 op : TEXCOORD4; // object-space position and normal at rest (the flap's own stickers and weave
                float4 on : TEXCOORD5; // open with it), for the livery split; on.w = sticker slot (UV0.y, CarDecals.cs)
                float4 col : COLOR;      // baked AO (r), disc mask (g), part ID (a, merged); float: the ID and masks feed step()
                half3 envSH : TEXCOORD6; // sky light along the reflection: stands in when there is no reflection probe
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f vert (appdata_full v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.op = v.vertex.xyz; o.on = float4(v.normal, v.texcoord.y); // (before the flap turns: see v2f)
                FlapOpen(v.vertex, v.normal, v.texcoord.x); // rear wing open on the straights
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.n = UnityObjectToWorldNormal(v.normal);
                o.amb = ShadeSH9(half4(o.n, 1));
                o.col = v.color;
                o.envSH = ShadeSH9(half4(reflect(-normalize(_WorldSpaceCameraPos.xyz - o.wp), o.n), 1));
                UNITY_TRANSFER_FOG(o, o.pos);
                CAR_AIR(o, CarAirW(o.n.y, v.color.a));
                return o;
            }

            fixed4 frag (v2f i, float facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                // the back of a thin part (Cull Off): the normal turned round, and the back face's baked AO (vertex B),
                // as the mirrored twin had them. fs is +1 on every front face (one-sided parts never see -1)
                float fs = facing > 0.0 ? 1.0 : -1.0;
                float3 onF = normalize(i.on.xyz) * fs;
                // pixel footprint in object units, and the sticker atlas gradients (derivatives: outside any branch)
                float3 dpx = ddx(i.op), dpy = ddy(i.op);
                float3 fwo = abs(dpx) + abs(dpy); float fwm = max(fwo.x, max(fwo.y, fwo.z));
                half3 N = normalize(i.n) * (half)fs;
                half3 amb = i.amb, envSH = i.envSH;
                float aoCh = fs > 0.0 ? i.col.r : i.col.b;
                if (fs < 0.0)
                {
                    half3 Vb = normalize(_WorldSpaceCameraPos.xyz - i.wp);
                    amb = ShadeSH9(half4(N, 1));
                    envSH = ShadeSH9(half4(reflect(-Vb, N), 1));
                }
                half3 V = normalize(_WorldSpaceCameraPos.xyz - i.wp);
                half3 L = normalize(_WorldSpaceLightPos0.xyz);
                half nl = dot(N, L), ndl = saturate(nl);
                float ush = F2UltraShadow(i.wp, (float3)N, (float)nl); // Ultra: the sun shadow of this car / a car beside it (1 below Ultra)
                #if defined(_MERGED)
                half3 base = MP(_Color).rgb;
                #else
                half3 base = _Color.rgb;
                #endif
                if (_Livery > 0.5)
                {
                    float2 lw = LiverySplit(i.op, _Livery - 1.0, fwm);
                    base = lerp(lerp(base, _Color2.rgb, lw.x), _Color3.rgb, lw.y); // (float weights: never cast a mask to half)
                }
                half ao = lerp(1.0, (half)aoCh, _AO);
                half coatK = _Coat, metal = _Metal, specK = 1.0, glossAdd = 0.0, gloss0 = _Gloss;
                float3 emis = 0; half3 envTint = 1; // (emis: built from part masks, float)
                float visorK = 0.0; // (a part mask: float)
                float fabric = 0.0, rimK = 0.0, inShade = 1.0, tyLow = 0.0; // fabric sheen (driver), halo edge sheen, cockpit-tub shade (float masks)
                #if defined(_MERGED)
                {
                    // one mesh, many parts: the part ID picks the material (see MMat)
                    float id = MId(i.col.a); half3 cgm; MMat(id, base, cgm);
                    coatK = cgm.x; gloss0 = cgm.y; metal = cgm.z; ao = (half)aoCh;
                    float3 on = onF;
                    float body = MIs(id, 0) * step(0.5, MP(_LivC).a);
                    base = lerp(base, MLivery(i.op, MP(_LivC).a - 1.0, fwm, MP(_Color).rgb, MP(_LivB).rgb, MP(_LivC).rgb), body);
                    // carbon weave (carbon parts, the wings' undersides) while it is big enough on screen
                    float near = (1.0 - _Far) * saturate(2.0 - 1200.0 * fwm); // (WeaveFade from the footprint above)
                    // the body paint's skirt, seams and matte; the wings matte too
                    float4 dB = MP(_DecoB);
                    if (MIs(id, 0) > 0.5) BodyDetail(i.op, on, fwm, near, saturate(dB.w), base, coatK, gloss0, specK);
                    else { float mw = MIs(id, 1) * saturate(dB.w); coatK *= (half)(1.0 - 0.7 * mw); gloss0 = (half)lerp((float)gloss0, 0.62, mw); }
                    float cw = saturate(MIs(id, 2) + MIs(id, 1) * smoothstep(-0.25, -0.6, on.y));
                    if (cw > 0.0)
                    {
                        float2 wv = Weave(i.op, on, near);
                        float3 cb = lerp(base, CARBON_BASE, MIs(id, 1)) * wv.x;
                        base = lerp(base, cb, cw);
                        coatK = lerp(coatK, 0.35, cw);
                        specK = lerp(1.0, wv.y, cw);
                    }
                    // tyres (LOD wheels are their own objects, so object space is the wheel frame; the far car skips it)
                    float front = step(id, 4.5) + MIs(id, 6);
                    float ty = step(3.5, id) * step(id, 5.5) * (1.0 - _Far);
                    tyLow = (step(3.5, id) * step(id, 5.5) + MIs(id, 9)) * TyreLow(i.wp, lerp(_TyreRad.y, _TyreRad.x, front));
                    if (ty > 0.0)
                    {
                        half4 wd = MP(_TyreWD); half wear = lerp(wd.z, wd.x, front), dirt = lerp(wd.w, wd.y, front);
                        float r = length(i.op.yz) / lerp(_TyreRad.y, _TyreRad.x, front);
                        half tread = 1.0 - smoothstep(0.35, 0.8, abs(on.x));
                        half band = (smoothstep(0.655, 0.665, r) - smoothstep(0.69, 0.70, r)) + (smoothstep(0.925, 0.935, r) - smoothstep(0.95, 0.96, r));
                        band *= 1.0 - tread;
                        base = lerp(base, half3(0.032, 0.032, 0.034), 0.7 * band); // (as _TYRE below)
                        base = lerp(base, half3(0.07, 0.064, 0.056), tread * saturate(0.35 * wear + 0.6 * dirt));
                        coatK *= lerp(1.0 + 0.3 * band, 1.15 * (1.0 - 0.75 * wear) * (1.0 - 0.85 * dirt), tread);
                        glossAdd = -0.15 * tread * wear;
                        // fresh rubber in the sun: a brighter, tighter sheen on the rounded shoulders (as _TYRE below)
                        half shoulder = (1.0 - band) * (half)saturate(1.0 - abs(abs(on.x) - 0.6) * 3.3); // (peaks where the tread rounds into the sidewall)
                        half fresh = (1.0 - 0.8 * wear) * (1.0 - 0.9 * dirt);
                        glossAdd += 0.12 * fresh * (tread + shoulder);
                        specK = 1.0 + 0.7 * fresh * (tread * 0.6 + shoulder);
                        TyreMicro(i.op, onF, fwm, base, coatK, glossAdd); // tread grain and scuffs (the far car skips the whole tyre block)
                        float kd = MP(_StripeCol).a; // (wet / inter tread: TreadGroove; slicks skip it)
                        if (kd < 0.75)
                        {
                            float g = TreadGroove(i.op, lerp(_TyreRad.y, _TyreRad.x, front), kd, fwm, lerp(MP(_Axle).w, MP(_Axle).z, front)) * (float)tread;
                            base = lerp(base, half3(0.004, 0.004, 0.005), (half)(0.95 * g));
                            coatK *= (half)(1.0 - 0.92 * g); glossAdd -= (half)(0.2 * g); specK = lerp(specK, (half)1.0, (half)g);
                        }
                    }
                    // the compound print on the stripe ring's faces (part 9; MMat painted the whole ring in the compound colour; G = how
                    // far across the print area, CarModel.MergeBuf): black rubber where the print has none
                    float pr = MIs(id, 9) * (1.0 - _Far) * step(0.5, _F2PrintK);
                    if (pr > 0.0)
                    {
                        half cov = (half)TyrePrintB(i.op, i.col.g, fwm, lerp(MP(_Axle).w, MP(_Axle).z, front)); // (_Axle zw: the print smear, front / rear)
                        base = lerp(half3(0.015, 0.015, 0.016), base, cov);
                        coatK = lerp((half)0.1, coatK, cov); gloss0 = lerp((half)0.35, gloss0, cov);
                    }
                    // rims and brakes: dust and disc glow, per axle
                    float hub = step(5.5, id) * step(id, 7.5);
                    float dust = lerp(MP(_Axle).y, MP(_Axle).x, front) * hub, disc = i.col.g * hub;
                    base = lerp(base * (1.0 - 0.55 * dust) + half3(0.012, 0.009, 0.006) * dust, half3(0.06, 0.06, 0.065), disc);
                    coatK *= 1.0 - 0.6 * dust; metal *= 1.0 - 0.5 * dust; glossAdd += -0.25 * dust;
                    emis = lerp(MP(_GlowR).rgb, MP(_GlowF).rgb, front) * disc + MP(_LightCol).rgb * MIs(id, 8);
                    // the driver's visor: smoked glass shows a little more of the sky than a clear coat would
                    visorK = MIs(id, 16);
                    // the driver's fabric (suit, trim, dark fabric, gloves): matte, with a soft sheen at grazing angles
                    fabric = step(11.5, id) * step(id, 13.5) + step(16.5, id) * step(id, 19.5);
                    // stickers (painted body, wings, carbon: only their triangles carry a slot)
                    Sticker(i.on.w, i.op, onF, dpx, dpy, MP(_Color).rgb, MP(_LivB).rgb, MP(_LivC).rgb, MP(_DecoA), dB, base, coatK, gloss0);
                }
                #elif defined(_CARBON)
                {
                    // 2x2 twill: tows ~3 mm wide, alternating direction on a diagonal staircase (Weave above); none on
                    // the halo (painted satin, as the real ones)
                    float3 on = onF;
                    float hr = step(0.5, _Rim);
                    float2 wv = Weave(i.op, on, WeaveFade(i.op) * (1.0 - hr));
                    float under = step(0.5, _Under);
                    float mask = lerp(1.0, smoothstep(-0.25, -0.6, on.y), under);
                    float3 cb = lerp(base, CARBON_BASE, under) * wv.x;
                    base = lerp(base, cb, mask);
                    coatK = lerp(coatK, 0.35, mask);
                    specK = lerp(1.0, wv.y, mask);
                    // halo (its own material, _Rim 1): satin dark paint over titanium. The inside face (down / towards
                    // the driver) is darker and duller; the top and edges a little more lacquer, a faint neutral sky
                    // sheen along the rims (rimK, added below) and a soft, broad sun highlight
                    float up = saturate(on.y * 0.7 + 0.5);
                    base *= lerp(1.0, lerp(0.55, 1.2, up), hr);
                    coatK = lerp(coatK, lerp(0.25, 0.5, up), hr);
                    gloss0 = lerp(gloss0, 0.62, hr);
                    rimK = hr * (0.2 + 0.25 * up);
                    // cockpit surround (the player's carbon, _Cockpit 1; body space: x across, y up, z forward, the
                    // tub opening |x| < ~0.33 from behind the headrest to the dashboard): shade deepens below the
                    // rim and under the dashboard; the headrest pads (beside and behind the helmet) are matte foam
                    float ck = step(0.5, _Cockpit);
                    float3 p = i.op; float ax = abs(p.x);
                    float tub = ck * (1.0 - smoothstep(0.30, 0.38, ax)) * smoothstep(-0.55, -0.4, p.z) * (1.0 - smoothstep(1.05, 1.2, p.z)) * step(0.25, p.y);
                    float depth = saturate((0.70 - p.y) * 4.0);
                    float dash = smoothstep(0.45, 0.8, p.z) * saturate((0.66 - p.y) * 6.0); // under the dashboard / steering column
                    inShade = 1.0 - tub * saturate(0.55 * depth + 0.35 * dash);
                    float pad = ck * smoothstep(0.10, 0.16, ax) * (1.0 - smoothstep(0.34, 0.40, ax)) * step(p.z, 0.15) * step(-0.35, p.z) * step(0.45, p.y) * step(p.y, 0.92);
                    // foam: a soft quilted bulge (no texture), very matte, a touch lighter than bare carbon
                    float q = sin(p.z * 70.0) * sin(p.y * 70.0);
                    base = lerp(base, half3(0.028, 0.028, 0.03) * (0.92 + 0.08 * q), pad);
                    coatK = lerp(coatK, 0.06, pad); gloss0 = lerp(gloss0, 0.3, pad); specK = lerp(specK, 0.4, pad);
                    fabric = pad;
                }
                #elif defined(_TYRE)
                {
                    float r = length(i.op.yz) / _TyreR;
                    tyLow = TyreLow(i.wp, _TyreR);
                    half tread = 1.0 - smoothstep(0.35, 0.8, abs(onF.x));
                    // moulded bands on the sidewall (no lettering): two thin rings, a touch lighter and satin
                    half band = (smoothstep(0.655, 0.665, r) - smoothstep(0.69, 0.70, r)) + (smoothstep(0.925, 0.935, r) - smoothstep(0.95, 0.96, r));
                    band *= 1.0 - tread;
                    // dark matte rubber: the rings are a faint grey (no lettering), the tread only a soft sheen; no
                    // extra highlight gain (specK 2 made the shoulders read as light patches in the sun)
                    base = lerp(base, half3(0.032, 0.032, 0.034), 0.7 * band);
                    // worn tread dulls and greys, dirt (grass, gravel dust) browns it and kills the sheen
                    base = lerp(base, half3(0.07, 0.064, 0.056), tread * saturate(0.35 * _Wear + 0.6 * _Dirt));
                    coatK *= lerp(1.0 + 0.3 * band, 1.15 * (1.0 - 0.75 * _Wear) * (1.0 - 0.85 * _Dirt), tread);
                    glossAdd = -0.15 * tread * _Wear;
                    // fresh rubber in the sun: the rounded shoulder and the tread catch a brighter, tighter sheen (the
                    // sun side of a new tyre glows softly); wear and dirt take it away. Kept below the old specK 2.
                    half shoulder = (1.0 - band) * (half)saturate(1.0 - abs(abs(onF.x) - 0.6) * 3.3); // (peaks where the tread rounds into the sidewall)
                    half fresh = (1.0 - 0.8 * _Wear) * (1.0 - 0.9 * _Dirt);
                    glossAdd += 0.12 * fresh * (tread + shoulder);
                    specK = 1.0 + 0.7 * fresh * (tread * 0.6 + shoulder);
                    TyreMicro(i.op, onF, fwm, base, coatK, glossAdd); // tread grain and scuffs
                    float kd = (float)_Color2.a; // wet / inter tread (TreadGroove; the stripe's alpha, CarModel.SetStripe): slicks skip it
                    if (kd < 0.75)
                    {
                        float g = TreadGroove(i.op, _TyreR, kd, fwm, _PrintBlur) * (float)tread;
                        base = lerp(base, half3(0.004, 0.004, 0.005), (half)(0.95 * g));
                        coatK *= (half)(1.0 - 0.92 * g); glossAdd -= (half)(0.2 * g); specK = lerp(specK, (half)1.0, (half)g);
                    }
                    // the compound stripe: its own ring of faces on both sidewalls (CarModel.LatheTyre, vertex G = 1), satin
                    // (as the old separate stripe's material); rivals get the same through part ID 9 (MMat)
                    float sb = i.col.g;
                    if (sb > 0.5 && _F2PrintK > 0.5) sb = TyrePrintB(i.op, saturate((r - 0.765) / 0.135), fwm, _PrintBlur); // the print inside the ring (CarModel.PrintR0 / PrintR1)
                    base = lerp(base, PRINT_COL(_Color2.rgb), sb);
                    coatK = lerp(coatK, 0.12, sb); gloss0 = lerp(gloss0, 0.38, sb); glossAdd = lerp(glossAdd, 0.0, sb); specK = lerp(specK, 1.0, sb);
                }
                #elif defined(_WHEEL)
                {
                    half disc = i.col.g;
                    base = lerp(base * (1.0 - 0.55 * _Dust) + half3(0.012, 0.009, 0.006) * _Dust, half3(0.06, 0.06, 0.065), disc);
                    coatK *= 1.0 - 0.6 * _Dust; metal *= 1.0 - 0.5 * _Dust; glossAdd = -0.25 * _Dust;
                    emis = _Glow.rgb * disc;
                }
                #elif defined(_HELMET)
                {
                    // Unity sphere, radius 0.5, +z forward: visor band at the front, accent stripe over the top
                    float3 p = i.op;
                    float visor = saturate((p.z - 0.12) * 25.0) * saturate((p.y + 0.06) * 40.0) * saturate((0.16 - p.y) * 40.0);
                    float stripe = (1.0 - visor) * step(abs(p.x), 0.045) * step(0.0, p.y);
                    base = lerp(lerp(base, _Color3.rgb, stripe), half3(0.015, 0.015, 0.02), visor);
                    coatK = lerp(coatK, 1.0, visor); metal = lerp(metal, 0.9, visor); specK = 1.0 + visor;
                    envTint = lerp(half3(1, 1, 1), half3(1.0, 0.72, 0.38), visor); // gold-tinted mirror visor
                }
                #endif
                #if !defined(_MERGED) && !defined(_TYRE) && !defined(_WHEEL) && !defined(_HELMET)
                {
                    // the player's car: the body paint's skirt, seams and matte (the material with the livery split),
                    // then the stickers on the body, wings and carbon (_LivP: the livery primary; _Color is the part's own)
                    #if !defined(_CARBON)
                    if (_Livery > 0.5) BodyDetail(i.op, onF, fwm, saturate(2.0 - 1200.0 * fwm), saturate(_DecoB.w), base, coatK, gloss0, specK);
                    #endif
                    Sticker(i.on.w, i.op, onF, dpx, dpy, _LivP.rgb, _Color2.rgb, _Color3.rgb, _DecoA, _DecoB, base, coatK, gloss0);
                }
                #endif
                // mirror glass (the metal part's faces out at the mirrors, |x| > 0.45; all other metal is near the
                // centre line): plain dark grey glass with a fixed share of sky reflection, no chrome, no render texture
                #if defined(_MERGED)
                float mir = MIs(MId(i.col.a), 3);
                #else
                float mir = _Mirror;
                #endif
                mir *= step(0.45, abs(i.op.x));
                float coatMin = 0.1 * visorK;
                if (mir > 0.5)
                {
                    // a mirror shows the world behind at a near-constant ~40 % (tinted glass), not a Fresnel rise
                    // towards white at grazing views (the halo cam saw a flat white panel)
                    base = half3(0.05, 0.052, 0.056); metal = 0.0; coatK = 0.42; gloss0 = 0.92; glossAdd = 0.0; specK = 0.35;
                    coatMin = 0.36; envTint = half3(0.8, 0.8, 0.82);
                }
                half gloss = saturate(gloss0 + 0.08 * _Wet + glossAdd);
                // sun with a little wrap (a softer terminator: flanks turned from the sun stay readable) + sky light.
                // Sun side vs shade side: the wrap is narrower and the sky fill a little lower than before (the car read
                // flat: both sides nearly one tone), and the sun itself a touch stronger, so a panel facing the sun is
                // clearly lit and the far flank clearly in shade (PaintRoll below still keeps the lit side from clipping)
                half wrapL = saturate((nl + 0.1) * (1.0 / 1.1)) * 1.08;
                half gOcc = GroundOcc(tyLow, (float)N.y);
                amb *= gOcc;
                half3 diff = base * (wrapL * (half)ush * _LightColor0.rgb + amb * 0.82) * (1.0 - metal * 0.85) * (1.0 - 0.12 * _Wet) * ao; // metal: mostly mirror
                // keep the light and shade in the sun: a saturated paint's strongest channel (red) and every channel
                // of white / light grey paint went into the grade's shoulder and clipped, so sunlit and turned-away
                // panels came out one flat colour. PaintRoll (hue kept) brings the shading back.
                diff = (half3)PaintRoll((float3)diff, fabric);
                diff *= inShade;
                // clear-coat orange peel (body paint only, within ~2 m of the camera: a 1.3 mm texel is bigger than a pixel
                // beyond that and the read is skipped): the normal wobbles by ~1 degree, which breaks up the tight sun
                // glint and the sky mirror the way real lacquer does. The sun term above kept the smooth normal.
                #if !defined(_CARBON) && !defined(_TYRE) && !defined(_WHEEL) && !defined(_HELMET)
                {
                    #if defined(_MERGED)
                    float pk = (MIs(MId(i.col.a), 0) + MIs(MId(i.col.a), 1)) * (1.0 - _Far);
                    #else
                    float pk = step(0.8, (float)_Coat) * step((float)_Metal, 0.5); // the body paint only (not the metal part with the mirror glass)
                    #endif
                    float pf = _F2MicroK * pk * saturate(2.5 - MicroLod(fwm, 12.0));
                    if (pf > 0.002)
                    {
                        float4 pg = Micro(i.op, onF, 12.0, MicroLod(fwm, 12.0));
                        N = normalize(N + (half3)((pg.rgb - 0.5) * 0.024 * pf));
                    }
                }
                #endif
                half3 R = reflect(-V, N);
                // mirror glass (4 cm tall, object y 0.702 .. 0.745): its picture has the horizon across the middle (sky
                // above, the road behind below), whatever the view; a flat glass would show one flat tone. mir: float mask
                R = lerp(R, normalize(half3(R.x, (half)((i.op.y - 0.7235) * 5.0) + R.y * 0.2, R.z) + half3(0.0, 0.0, 0.001)), (half)mir);
                half3 env;
                float envLod = (1.0 - gloss) * 5.0; // (mip of the 128 px sky probe)
                if (_F2EnvOn > 0.5)
                {
                    // trackside cube (CarEnv.cs: the world round the player's stretch of the lap, sky and clouds in it,
                    // baked once at load): ONE read, in place of the sky probe's. 48 px faces: 1.4 mips below the
                    // probe's for the same blur. The road, verges and walls below the horizon are in it too, so no
                    // flat ground colour; High cross-fades to the next cube while between two (_F2EnvMix > 0 only then)
                    float cl = max(envLod - 1.4, 0.5); // (not below mip 0.5: the 48 px faces' texels read as a staircase in a mirror coat)
                    env = UNITY_SAMPLE_TEXCUBE_LOD(_F2EnvCube, R, cl).rgb;
                    if (_F2EnvMix > 0.002)
                        env = lerp(env, UNITY_SAMPLE_TEXCUBE_SAMPLER_LOD(_F2EnvCube2, _F2EnvCube, R, cl).rgb, (half)_F2EnvMix);
                }
                else
                {
                    // glossy paint reads the probe almost unblurred (mip ~0.25): the sky and clouds show as a mirror image
                    half4 envRaw = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, R, envLod);
                    env = DecodeHDR(envRaw, unity_SpecCube0_HDR);
                    // the sky reflection probe when there is one; without it (black cube) the sky light along R
                    env = max(env, envSH * 0.9);
                    // the road below the horizon: a crisp horizon line on glossy paint, a soft one on rubber. _GroundRefl
                    // arrives through SetGlobalColor (sRGB -> linear: 0.15 becomes 0.02, a black road); the grey sky light
                    // from below (SH along R) is the floor, about what sunlit asphalt sends back
                    half grL = dot(envSH, half3(0.2126, 0.7152, 0.0722)) * 0.9;
                    half3 gr = max(_GroundRefl.rgb, half3(grL, grL, grL));
                    env = lerp(env, gr, 1.0 - smoothstep(lerp(-0.35, -0.05, gloss), 0.015, R.y));
                }
                env *= lerp(0.35, 1.0, _CarLit) * (0.3 + 0.7 * ao) * envTint;
                env *= inShade * gOcc;
                env *= 1.0 - 0.2 * saturate((coatK - 0.9) * 20.0); // paint's mirror coat adds a little less white: deep colours stay deep (no step() on a half: see the top)
                half x = 1.0 - saturate(dot(N, V)), x2 = x * x;
                // Fresnel by viewing angle: F0 0.04 (lacquer), the x^4 rise (sky on the flanks), a touch steeper at grazing
                half f = 0.04 + 0.96 * x2 * x2 * (0.75 + 0.25 * x);
                half coat = max(saturate(f * coatK * (1.0 + 0.35 * _Wet) + 0.03 * _Wet), coatMin);
                half3 H = normalize(L + V);
                float nh = saturate(dot((float3)N, (float3)H));
                // highlight size from the gloss: 0.35 -> exponent 34 (rubber sheen), 0.82 -> 240 (metal), 0.95 -> 416 (paint)
                half sp = exp2(3.0 + 6.0 * gloss);
                // every sun highlight as exp2(k (nh - 1)): the Blinn lobe nh^k (a spherical Gaussian) to within 1 % of its
                // peak from k = 34 (gloss 0.35) up, 3.5 % at the broadest (k = 8, where the highlight is faint anyway);
                // one exp2 each instead of pow's log2 + exp2 (float: GLES rule)
                float nhe = (nh - 1.0) * 1.442695;
                half spec = (half)exp2((float)sp * nhe) * ndl * min(sp * 0.015, 6.0);
                // a second, much tighter sun glint on glossy paint (the crisp hot spot of a polished clear coat)
                spec += (half)exp2(2048.0 * nhe) * ndl * 14.0 * saturate((gloss - 0.8) * 6.0);
                // a broad soft sun sheen on the clear coat (the wide glow round the hot spot a real lacquer shows,
                // so a panel turned towards the sun brightens over a large area, not only in a pin-point)
                spec += (half)exp2(48.0 * nhe) * ndl * 0.6 * saturate((gloss - 0.7) * 5.0);
                spec *= specK * ao * inShade * (half)ush;
                // the halo's satin coat mirrors the sky mostly neutral (rimK > 0 only on the halo; a float mask)
                half envL = dot(env, half3(0.2126, 0.7152, 0.0722));
                env = lerp(env, half3(envL, envL, envL), (half)(0.6 * saturate(rimK * 10.0)));
                half3 col = diff * (1.0 - coat) + KeepHue(env * coat, base, x2 * x2) + env * (metal * base) + spec * _LightColor0.rgb * (coatK + metal) + emis;
                // fabric: a soft grazing sheen (fibres catching the light at the silhouette) and a lifted terminator,
                // so the suit, gloves and pads read as cloth and not plastic
                col += (half3)(fabric * x2 * x * (base * 2.0 + 0.012) * (amb + _LightColor0.rgb * saturate(nl + 0.5) * ush));
                // halo: a faint sky sheen along its rims and top edge, kept neutral (the blue sky through the grade's
                // warm-magenta tint drew a violet line along the halo); its coat reflection is mostly neutral too
                col += (half3)(rimK * x2 * envL * 0.4);
                // ghost (penalty): screen-door fade + cool tint, after every derivative; only in the ghost variant
                #if defined(F2_GHOST)
                { float ghost = GHOST_G; F2GhostClip(i.pos.xy, ghost); col = (half3)F2GhostTint((float3)col, ghost, (float)x2); }
                #endif
                fixed4 c = fixed4(col, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.rgb = F2Grade(c.rgb); // colour grade + tone curve (Grade.cginc)
                return c;
            }
            ENDCG
        }
        // shadow maps (only when the bake is off; LightBake.Active turns them off): the thin parts cast from either side
        // (Cull [_Cull], as above; the fallback's caster culled their back faces, which the mirrored twins used to cover)
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vertSh
            #pragma fragment fragSh
            #pragma target 3.0
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"
            struct v2fSh { V2F_SHADOW_CASTER; };
            v2fSh vertSh (appdata_base v)
            {
                v2fSh o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 fragSh (v2fSh i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
    // Low graphics level (GameManagerPerf.cs sets this shader's maximumLOD to 100): sun, sky, clear coat and the sun
    // highlight are worked out per vertex (no reflection-probe read, no per-pixel pow); per pixel only the livery
    // split, the baked AO, the helmet visor (fallback helmet), the brake dust / disc glow and the highlight shoulder
    // (PaintRoll, ~12 ALU). Carbon weave and tyre sheen are left out.
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 100
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            // thin parts from both sides, as the full pass (one set of triangles; the back face drawn as the side in shade)
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #pragma multi_compile __ F2_GRADE_LOW
            #pragma multi_compile_local __ _CARBON _TYRE _WHEEL _HELMET _MERGED
            #pragma multi_compile_local __ F2_GHOST // ghost twin materials only (CarGhost.cs): the normal variant has no clip()
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Grade.cginc"
            // the air between the camera and the car: a thin veil of the scene's haze colour (vertex only, one min), so the
            // car sits in the same air as the track instead of looking cut out (Adi, Dec 19). Scales with the haze, 0 at night.
            float _F2CarAir;
            #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
            #define CAR_AIR(o, w) o.fogCoord.a = min(o.fogCoord.a, 1.0 - _F2HazeP.z * _F2CarAir * (w))
            #else
            #define CAR_AIR(o, w)
            #endif
            #include "Lighting.cginc"

            #if !defined(_MERGED)
            fixed4 _Color, _LivP;
            float4 _DecoA, _DecoB; // stickers (CarDecals.cs; the merged rivals have them instanced)
            #endif
            fixed4 _Color2, _Color3; half _TyreR;
            float _Mirror, _Livery; // (compared / used in step(): full float, see the note at the top)
            half _AO, _Dust, _Coat, _Gloss, _Metal, _CarLit, _Wet;
            half4 _Glow, _GroundRefl;

            struct v2f
            {
                float4 pos : SV_POSITION;
                half3 diff : TEXCOORD0;   // light on the base colour (sun + sky, less what the coat reflects)
                half3 add : TEXCOORD1;    // coat reflection (KeepHue per pixel)
                half4 envM : TEXCOORD2;   // metallic reflection (tinted by the base colour per pixel); w = (1 - N.V)^4
                half spec : TEXCOORD7;    // sun highlight x (coat + metal), times the light colour per pixel
                float3 op : TEXCOORD3;    // object position at rest (as the full pass), for the livery split, stickers, visor
                float4 on : TEXCOORD4;    // object normal at rest; w = sticker slot
                float4 col : COLOR;       // baked AO (r), disc mask (g), part ID (a, merged); float: feeds step()
                UNITY_FOG_COORDS(5)
                #if defined(_MERGED)
                half3 mbase : TEXCOORD6;  // merged rival: the part's base colour (MMat)
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f vert (appdata_full v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.op = v.vertex.xyz; o.on = float4(v.normal, v.texcoord.y);
                FlapOpen(v.vertex, v.normal, v.texcoord.x); // rear wing open on the straights
                half coat0 = _Coat, gloss0 = _Gloss, metal0 = _Metal;
                #if defined(_MERGED)
                    half3 cgm; MMat(MId(v.color.a), o.mbase, cgm); coat0 = cgm.x; gloss0 = cgm.y; metal0 = cgm.z;
                    float mir = MIs(MId(v.color.a), 3);
                    float mt = saturate(MP(_DecoB).w) * step(MId(v.color.a), 1.5); // matte paint (body, wings)
                #else
                    float mir = _Mirror;
                    #if defined(_CARBON) || defined(_TYRE) || defined(_WHEEL) || defined(_HELMET)
                    float mt = 0.0;
                    #else
                    float mt = saturate(_DecoB.w);
                    #endif
                #endif
                coat0 *= (half)(1.0 - 0.7 * mt); gloss0 = (half)lerp((float)gloss0, 0.62, mt);
                mir *= step(0.45, abs(v.vertex.x)); // mirror glass (as the full pass)
                coat0 = lerp(coat0, 0.6, mir); gloss0 = lerp(gloss0, 0.92, mir); metal0 = lerp(metal0, 0.0, mir);
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                half3 N = UnityObjectToWorldNormal(v.normal);
                half3 V = normalize(_WorldSpaceCameraPos.xyz - wp);
                half3 L = normalize(_WorldSpaceLightPos0.xyz);
                half ndl = saturate(dot(N, L));
                half3 R = reflect(-V, N);
                half gloss = saturate(gloss0 + 0.08 * _Wet);
                half3 env = ShadeSH9(half4(R, 1)) * 0.9;
                half grL = dot(env, half3(0.2126, 0.7152, 0.0722));
                half3 gr = max(_GroundRefl.rgb, half3(grL, grL, grL)); // (as the full pass)
                env = lerp(env, gr, 1.0 - smoothstep(lerp(-0.35, -0.05, gloss), 0.015, R.y));
                env *= lerp(0.35, 1.0, _CarLit);
                env *= 1.0 - 0.2 * saturate((coat0 - 0.9) * 20.0); // (as the full pass)
                half x = 1.0 - saturate(dot(N, V)), x2 = x * x;
                float coat = max(saturate((0.04 + 0.96 * x2 * x2 * (0.75 + 0.25 * x)) * coat0 * (1.0 + 0.35 * _Wet) + 0.03 * _Wet), 0.22 * mir);
                half nh = saturate(dot(N, normalize(L + V)));
                half sp = min(exp2(3.0 + 6.0 * gloss), 128.0); // (per vertex: no tighter than the mesh can show)
                half spec = (half)exp2((float)sp * 1.442695 * ((float)nh - 1.0)) * ndl * min(sp * 0.02, 3.0); // (= nh^sp, one exp2: see the full pass)
                half wrapL = saturate((dot(N, L) + 0.1) * (1.0 / 1.1)) * 1.08; // (as the full pass: more sun / shade contrast)
                float tl = 0.0;
                #if defined(_TYRE)
                tl = TyreLow(wp, _TyreR);
                #elif defined(_MERGED)
                { float vid = MId(v.color.a); float fr = step(vid, 4.5); tl = (step(3.5, vid) * step(vid, 5.5) + MIs(vid, 9)) * TyreLow(wp, lerp(_TyreRad.y, _TyreRad.x, fr)); }
                #endif
                half gOcc = GroundOcc(tl, (float)N.y);
                env *= gOcc;
                o.diff = (wrapL * _LightColor0.rgb + ShadeSH9(half4(N, 1)) * 0.82 * gOcc) * (1.0 - metal0 * 0.85) * (1.0 - 0.12 * _Wet) * (1.0 - coat);
                o.add = env * coat;
                o.spec = spec * (coat0 + metal0);
                o.envM = half4(env * metal0, x2 * x2);
                o.col = v.color;
                UNITY_TRANSFER_FOG(o, o.pos);
                CAR_AIR(o, CarAirW(N.y, v.color.a));
                return o;
            }

            fixed4 frag (v2f i, float facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                // the back of a thin part (Cull Off): the light here was worked out per vertex for the front, so the
                // back is drawn as the side in shade (undersides of wings and floor, the inside of the tub): its own
                // AO (vertex B), sky light only, a dimmer coat; bf is 0 on every front face
                float bf = facing > 0.0 ? 0.0 : 1.0;
                float3 dpx = ddx(i.op), dpy = ddy(i.op); // (derivatives: outside any branch)
                float3 fwo = abs(dpx) + abs(dpy); float fwm = max(fwo.x, max(fwo.y, fwo.z));
                float3 onF = normalize(i.on.xyz) * (1.0 - 2.0 * bf);
                half cDummy = 1.0, gDummy = 1.0; // (Sticker's coat / gloss: per vertex here)
                #if defined(_MERGED)
                half3 base = MP(_Color).rgb;
                #else
                half3 base = _Color.rgb;
                #endif
                if (_Livery > 0.5)
                {
                    float2 lw = LiverySplit(i.op, _Livery - 1.0, fwm);
                    base = lerp(lerp(base, _Color2.rgb, lw.x), _Color3.rgb, lw.y); // (float weights: never cast a mask to half)
                }
                float3 emis = 0; // (built from part masks: float)
                float aoCh = lerp(i.col.r, i.col.b, bf);
                half ao = lerp(1.0, (half)aoCh, _AO);
                #if defined(_MERGED)
                    float id = MId(i.col.a); base = i.mbase; ao = (half)aoCh;
                    base = lerp(base, MLivery(i.op, MP(_LivC).a - 1.0, fwm, MP(_Color).rgb, MP(_LivB).rgb, MP(_LivC).rgb), MIs(id, 0) * step(0.5, MP(_LivC).a));
                    base = lerp(base, CARBON_BASE, Skirt(i.op, fwm) * MIs(id, 0)); // bare carbon skirt (as the full pass, no weave)
                    Sticker(i.on.w, i.op, onF, dpx, dpy, MP(_Color).rgb, MP(_LivB).rgb, MP(_LivC).rgb, MP(_DecoA), MP(_DecoB), base, cDummy, gDummy);
                    float front = step(id, 4.5) + MIs(id, 6), hub = step(5.5, id) * step(id, 7.5);
                    float dust = lerp(MP(_Axle).y, MP(_Axle).x, front) * hub, disc = i.col.g * hub;
                    base = lerp(base * (1.0 - 0.55 * dust), half3(0.06, 0.06, 0.065), disc);
                    emis = lerp(MP(_GlowR).rgb, MP(_GlowF).rgb, front) * disc + MP(_LightCol).rgb * MIs(id, 8);
                    // the stripe ring: Low keeps the old thin one (G = how far across the print area: 0.19 .. 0.71 is 79-86 % of the radius)
                    base = lerp(base, half3(0.015, 0.015, 0.016), MIs(id, 9) * (1.0 - step(0.185, i.col.g) * step(i.col.g, 0.715)));
                #elif defined(_CARBON)
                    Sticker(i.on.w, i.op, onF, dpx, dpy, _LivP.rgb, _Color2.rgb, _Color3.rgb, _DecoA, _DecoB, base, cDummy, gDummy);
                #elif defined(_TYRE)
                    float rr = length(i.op.yz) / _TyreR; // Low keeps the old thin solid ring (79-86 % of the radius) inside the print area
                    base = lerp(base, PRINT_COL(_Color2.rgb), i.col.g * (step(0.79, rr) * step(rr, 0.86)));
                #elif defined(_WHEEL)
                    half disc = i.col.g;
                    base = lerp(base * (1.0 - 0.55 * _Dust), half3(0.06, 0.06, 0.065), disc);
                    emis = _Glow.rgb * disc;
                #elif defined(_HELMET)
                    float3 hp = i.op;
                    float visor = saturate((hp.z - 0.12) * 25.0) * saturate((hp.y + 0.06) * 40.0) * saturate((0.16 - hp.y) * 40.0);
                    float stripe = (1.0 - visor) * step(abs(hp.x), 0.045) * step(0.0, hp.y);
                    base = lerp(lerp(base, _Color3.rgb, stripe), half3(0.3, 0.22, 0.12), visor);
                #else
                    base = lerp(base, CARBON_BASE, Skirt(i.op, fwm) * step(0.5, _Livery)); // the body paint: bare carbon skirt
                    Sticker(i.on.w, i.op, onF, dpx, dpy, _LivP.rgb, _Color2.rgb, _Color3.rgb, _DecoA, _DecoB, base, cDummy, gDummy);
                #endif
                #if defined(_MERGED)
                float mirP = MIs(MId(i.col.a), 3);
                #else
                float mirP = _Mirror;
                #endif
                base = lerp(base, half3(0.05, 0.052, 0.056), mirP * step(0.45, abs(i.op.x))); // mirror glass
                half shadeK = (half)(1.0 - 0.5 * bf), coatK = (half)(1.0 - 0.6 * bf), specK = (half)(1.0 - bf);
                half3 c3 = (half3)PaintRoll((float3)(base * i.diff * ao * shadeK), 0.0) + (KeepHue(i.add * coatK, base, i.envM.w) + i.spec * specK * _LightColor0.rgb + i.envM.rgb * base * coatK) * (0.3 + 0.7 * ao) + emis;
                #if defined(F2_GHOST)
                { float ghost = GHOST_G; F2GhostClip(i.pos.xy, ghost); c3 = (half3)F2GhostTint((float3)c3, ghost, sqrt((float)i.envM.w)); } // (as the full pass; graze = sqrt((1 - N.V)^4))
                #endif
                fixed4 c = fixed4(c3, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.rgb = F2Grade(c.rgb);
                return c;
            }
            ENDCG
        }
    }
    Fallback "Legacy Shaders/VertexLit"
}
