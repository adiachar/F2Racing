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

// The crews moving (PitGarage.CrewAnim; Adi, Dec 20: the crews in every garage moving, at zero or low cost): the baked
// person comes unposed, with his two strongest bones (a.xy: the u of each bone's first texel in _CrewAnimTex; colour A:
// the first bone's weight) and his place in the bay (a.zw: x, z). _CrewAnimTex holds every person's bones over a loop,
// a 3x4 matrix a bone in three texels side by side, a frame a row (its last row = its first); the bay's clock (its
// place in the loop: the instanced _PalRow.y) picks the frame, and the texture's filtering mixes the two frames around
// it. Six reads a vertex, nothing on the CPU. Float maths and a float sampler (half-float data: rotations and
// translations of a few metres), no comparisons.
#if defined(F2_CREW_ANIM)
sampler2D_float _CrewAnimTex;
float4 _CrewAnim; // x: loops a second, y: frames in the loop, z: 1 / rows (frames + 1), w: 1 / width (texels)

void CrewSkin(inout float4 vertex, inout float3 normal, float4 a, float w0)
{
    float ph = UNITY_ACCESS_INSTANCED_PROP(CrewProps, _PalRow).y;
    float y = (frac(_Time.y * _CrewAnim.x + ph) * _CrewAnim.y + 0.5) * _CrewAnim.z;
    float w1 = 1.0 - w0, du = _CrewAnim.w;
    float4 r0 = tex2Dlod(_CrewAnimTex, float4(a.x, y, 0.0, 0.0)) * w0 + tex2Dlod(_CrewAnimTex, float4(a.y, y, 0.0, 0.0)) * w1;
    float4 r1 = tex2Dlod(_CrewAnimTex, float4(a.x + du, y, 0.0, 0.0)) * w0 + tex2Dlod(_CrewAnimTex, float4(a.y + du, y, 0.0, 0.0)) * w1;
    float4 r2 = tex2Dlod(_CrewAnimTex, float4(a.x + 2.0 * du, y, 0.0, 0.0)) * w0 + tex2Dlod(_CrewAnimTex, float4(a.y + 2.0 * du, y, 0.0, 0.0)) * w1;
    float4 p = float4(vertex.xyz, 1.0);
    vertex = float4(dot(r0, p) + a.z, dot(r1, p), dot(r2, p) + a.w, 1.0);
    normal = float3(dot(r0.xyz, normal), dot(r1.xyz, normal), dot(r2.xyz, normal));
}
#endif
