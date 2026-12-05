// TreeCore.shader — the solid middle of every tree card (TreeCores.cs), drawn in the opaque queue before the
// alpha-tested cards (Foliage.shader). An alpha-tested card can never hide what stands behind it before its own leaf
// shader has run (discard / alpha to coverage: no early depth write, and Mali's forward pixel kill cannot remove it),
// so in a wood every layer of trees was shaded. The core is a plain opaque polygon inside the leaves that are solid on
// every mip it is drawn with (Tools/Trees/cores.py): it writes depth (and the crowns' shade colour) first, the GPU then
// skips every tree, band and piece of ground behind it, and the card's own leaves are drawn over it exactly as before.
// So the picture is the alpha card's; only where a few pinholes in the middle of a crown let a sample through does the
// shade colour show there instead of the farther trees.
// card = (centre x, y, z of the card, sway phase), face = (the sway weight here, as the card's own at this height;
// the angle of the card's across axis in x-z; metres per atlas cell across, up): the core sways with its card. A card's core is drawn
// only while the GPU reads the atlas's mips 0 to 4 for that card (the levels the cores were made for: _Gate x =
// fewest, y = most texels per pixel, along the card's least and most squeezed axis); else all six corners go off
// screen. Every corner of a card has the same card / face values, so they all get the same answer.
// _Gate z: the core sits that fraction of its distance behind the card along the view ray (same place on screen), so
// the card's own leaves always pass the depth test despite the sway and the bilinear light; trees further behind fail.
Shader "F2/TreeCore"
{
    Properties
    {
        _Wind ("Wind: dir x, dir z, amplitude m, speed (the cards' own)", Vector) = (0.8, 0.6, 0.22, 1.3)
        _CoreCol ("Crowns' shade, graded", Color) = (0.05, 0.08, 0.04, 1)
        _CoreFog ("Fog colour, graded", Color) = (0.6, 0.65, 0.7, 1)
        _Gate ("Texels per pixel: least, most; push back; -", Vector) = (0.0, 11.0, 0.015, 0)
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    struct appdata
    {
        float4 vertex : POSITION;
        float4 card : TEXCOORD0;
        float4 face : TEXCOORD2;
    };
    struct v2f
    {
        float4 pos : SV_POSITION;
        UNITY_FOG_COORDS(0)
    };
    float4 _Wind, _Gate;
    fixed4 _CoreCol, _CoreFog;

    v2f vertC (appdata v, float sway)
    {
        v2f o;
        UNITY_INITIALIZE_OUTPUT(v2f, o);
        // which mip the GPU reads for this card: from its size on screen (per card: every corner gets the same answer)
        float3 toC = v.card.xyz - _WorldSpaceCameraPos.xyz;
        float d = max(length(toC), 0.5);
        float3 vd = toC / d;
        float f = abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y * 0.5 / d;            // pixels per metre there
        float up = sqrt(max(1.0 - vd.y * vd.y, 0.0));                              // the card's height, foreshortened
        float sa, ca; sincos(v.face.y, sa, ca);
        float along = ca * vd.x + sa * vd.z;                                        // view . the card's across axis
        float across = sqrt(max(1.0 - along * along, 0.0));
        float tv = 512.0 / max(v.face.w * f * up, 0.001);
        float th = 512.0 / max(v.face.z * f * across, 0.001);
        float least = min(tv, th), most = max(tv, th);
        // (the read level lies between log2(least) and log2(most), with or without anisotropic filtering)
        bool keep = least >= _Gate.x && most <= _Gate.y;
        // the card's own sway (Foliage.cginc FoliageVert)
        float4 wp = mul(unity_ObjectToWorld, v.vertex);
        float t = _Time.y * _Wind.w + v.card.w;
        float gust = 0.6 + 0.4 * sin(_Time.y * 0.35 + wp.x * 0.013 + wp.z * 0.009);
        float s = (sin(t) + 0.45 * sin(t * 2.31 + 1.7)) * gust * v.face.x * _Wind.z * sway;
        wp.xz += _Wind.xy * s;
        float4 vp = mul(UNITY_MATRIX_V, wp);
        vp.xyz *= 1.0 + _Gate.z; // behind the card along the view ray
        o.pos = keep ? mul(UNITY_MATRIX_P, vp) : float4(2.0, 2.0, 2.0, 1.0);
        UNITY_TRANSFER_FOG(o, o.pos);
        return o;
    }
    fixed4 fragC (v2f i) : SV_Target
    {
        fixed4 c = _CoreCol;
        UNITY_APPLY_FOG_COLOR(i.fogCoord, c, _CoreFog);
        return c;
    }
    ENDCG

    // Medium / High: the cards sway (EnvSurface: LOD 300)
    SubShader
    {
        Tags { "Queue"="Geometry-10" "RenderType"="F2Core" "IgnoreProjector"="True" }
        LOD 300
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragC
            #pragma multi_compile __ FOG_LINEAR // the game only uses linear fog (Sky.cs)
            v2f vert (appdata v) { return vertC(v, 1.0); }
            ENDCG
        }
    }
    // Low: no sway (LOD 150)
    SubShader
    {
        Tags { "Queue"="Geometry-10" "RenderType"="F2Core" "IgnoreProjector"="True" }
        LOD 150
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragC
            #pragma multi_compile __ FOG_LINEAR
            v2f vert (appdata v) { return vertC(v, 0.0); }
            ENDCG
        }
    }
    Fallback Off
}
