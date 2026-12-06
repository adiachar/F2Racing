// People2Helm.cginc — the player's helmet DESIGN for People2.shader / People2Hero.shader (Adi, Dec 6: team helmets and free
// designs in the Driver menu; "like Formula One helmets: brand, stickers"). A design is a cell painted over the helmet's
// rectangle of the drivers' atlas (u 0..0.25, v 0..0.5), 15 cells in one 3072^2 texture (Resources/People2/people2_helm.png,
// Tools/People2/helmets.py + helm_designs.py; linear data): R, G, B = the weight of the 1st, 2nd, 3rd accent colour (the rest
// is the base shell colour: weights, so mips and bilinear blend like real paint), A = ink: 0.5 none, 1 white, 0 black, any
// opacity in between (tone-on-tone pin-lines, sponsor print). The colours are the driver's palette: base _Pal[14], accents
// _Pal[15], _Pal[21], _Pal[22]; _Pal[23].w = 2 + the cell (a palette with no design never sets it: every other fill leaves
// a gloss below 1, so the test is false and nothing here runs), _Pal[23].rgb = the visor's lower tint. Only helmet vertices
// (regions 14 / 15) ask. Cells 12..15 are the free designs: their ink flips to stay readable on any colour the player picks.
// Needs float4 _Pal[24] declared before the include. Precision: float maths, no step().
sampler2D _F2HelmTex;

float3 F2HelmAlbedo(float2 uv, float code)
{
    float cell = floor(code - 1.5);                           // (code - 2, rounded)
    float cy = floor(cell * 0.25), cx = cell - cy * 4.0;
    float2 g = float2(saturate(uv.x * 4.0), saturate(uv.y * 2.0));
    float2 huv = float2((cx + g.x) * 0.25, 1.0 - (cy + 1.0 - g.y) * 0.25);
    float4 m = tex2Dbias(_F2HelmTex, float4(huv, 0.0, -0.4));
    float3 b = _Pal[14].rgb;
    float3 c = b + m.r * (_Pal[15].rgb - b) + m.g * (_Pal[21].rgb - b) + m.b * (_Pal[22].rgb - b);
    float ln = (m.a - 0.5) * 2.0;                             // -1 black .. +1 white ink (0 = none)
    float k = saturate(abs(ln) - 0.02) * 1.02;
    float3 wh = float3(0.86, 0.86, 0.88), bk = float3(0.006, 0.006, 0.007);   // (the palette is linear, as P() in People.cs)
    float lm = dot(c, float3(0.299, 0.587, 0.114));
    if (cell > 11.5)                                          // a free design: light ink on a light colour turns dark, dark ink on a dark one turns light
    {
        wh = lm > 0.45 ? bk * 1.6 : wh;
        bk = lm < 0.012 ? wh * 0.9 : bk;
    }
    return lerp(c, ln > 0.0 ? wh : bk, k);
}

// the mirror visor (Adi: "a professional game"): a dichroic coat over smoked glass. t1 = _Pal[16] (the upper, brighter tint),
// t2 = _Pal[23].rgb (the lower tint); vv = 0 at the visor's lower edge .. 1 at the top (vertex colour G, People.cs / DriverArms.cs);
// the sun strip along the top takes the helmet's first accent. e = the studio / sky as the visor sees it, diff = key light.
float3 F2VisorColour(float3 t1, float3 t2, float vv, float3 R, float nv, float diff, float3 e, float3 specCol)
{
    float up = saturate(R.y * 0.5 + 0.5);
    float gm = smoothstep(0.0, 0.85, vv * 0.8 + up * 0.35);
    float3 tint = lerp(t2, t1, gm);
    float fres = 0.05 + 0.95 * pow(1.0 - nv, 5.0);
    float3 v = tint * (0.14 + 0.85 * e) * (0.55 + 0.45 * vv) + tint * 0.12 * diff + specCol * 1.1 + e * (0.04 + 0.30 * fres) * (0.4 + 0.6 * tint);
    float sm = smoothstep(0.80, 0.84, vv) * saturate((dot(t1, float3(0.299, 0.587, 0.114)) - 0.04) * 8.0);   // (the sun strip is a mirror coat: not on the black visor)
    float3 sc = _Pal[15].rgb * (diff * 0.9 + 0.35) + e * 0.04;
    return lerp(v, sc, sm);
}
