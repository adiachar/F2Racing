// PeopleCrew.cginc — the palette of the pit lane's baked crews (PitGarage.cs) for PeopleCrew.shader / People2Crew.shader:
// one GPU-instanced draw for every garage's crew (Adi, Dec 19: every team's garage open with its crew, no frame cost).
// The palettes of all the bays are rows of _PalTex (24 regions across, rgb = linear colour, a = gloss: the same values
// People.CrewPalette / People.Palette put in _Pal); each bay's renderer says its row with the instanced _PalRow.x (the
// row's v at the texel centre), its only per-renderer property, so the bays batch. Precision: float, no step().
sampler2D _PalTex; float4 _PalTex_TexelSize;

UNITY_INSTANCING_BUFFER_START(CrewProps)
    UNITY_DEFINE_INSTANCED_PROP(float4, _PalRow) // float4 only (half members in an instanced buffer break on some mobile drivers)
UNITY_INSTANCING_BUFFER_END(CrewProps)

// region = the vertex colour channel (the region index / 255), as _Pal[(int)(c * 255 + 0.5)]
float4 CrewPal(float c)
{
    float r = floor(c * 255.0 + 0.5);
    float v = UNITY_ACCESS_INSTANCED_PROP(CrewProps, _PalRow).x;
    return tex2Dlod(_PalTex, float4((r + 0.5) * _PalTex_TexelSize.x, v, 0.0, 0.0));
}
