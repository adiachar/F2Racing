// People2Helm.cginc — the player's helmet DESIGN for People2.shader / People2Hero.shader (Adi, Dec 6: team helmets and free
// designs, picked in the Driver menu). A design is a small mask painted over the helmet's rectangle of the drivers' atlas
// (u 0..0.25, v 0..0.5), 16 cells in one 2048^2 texture (Resources/People2/people2_helm.png, Tools/People2/helmets.py;
// linear data): R, G, B = how much of the 1st, 2nd, 3rd accent colour, A = a pin-line (0.5 none, 0 black, 1 white). The
// colours are the driver's palette: base _Pal[14], accents _Pal[15], _Pal[21], _Pal[22]; _Pal[23].w = 2 + the cell (a
// palette with no design never sets it: every other fill leaves a gloss below 1, so the test is false and nothing
// here runs). Only helmet vertices (regions 14 / 15) ask. Needs float4 _Pal[24] declared before the include. Precision:
// float maths, no step().
sampler2D _F2HelmTex;

float3 F2HelmAlbedo(float2 uv, float code)
{
    float cell = floor(code - 1.5);                           // (code - 2, rounded)
    float cy = floor(cell * 0.25), cx = cell - cy * 4.0;
    float2 g = float2(saturate(uv.x * 4.0), saturate(uv.y * 2.0));
    float2 huv = float2((cx + g.x) * 0.25, 1.0 - (cy + 1.0 - g.y) * 0.25);
    float4 m = tex2Dbias(_F2HelmTex, float4(huv, 0.0, -0.4));
    float3 c = lerp(_Pal[14].rgb, _Pal[15].rgb, m.r);
    c = lerp(c, _Pal[21].rgb, m.g);
    c = lerp(c, _Pal[22].rgb, m.b);
    float ln = (m.a - 0.5) * 2.0;                             // -1 black .. +1 white pin-line (0 = none)
    float k = saturate(abs(ln) - 0.02) * 1.02;
    float3 lc = ln > 0.0 ? float3(0.85, 0.85, 0.86) : float3(0.02, 0.02, 0.025);
    return lerp(c, lc, k);
}
