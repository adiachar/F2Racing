// UltraCaster (UltraShadow.cs): depth only, for the Ultra level's car / driver shadow map. One material for every
// caster (car parts, rivals, the skinned drivers), drawn with CommandBuffer.DrawRenderer, so no material or keyword
// switches. Both faces (thin wing elements and the two-sided car parts cast from either side); the slope bias here
// plus the receiver's normal offset (UltraShadow.cginc) keep lit faces free of acne.
Shader "Hidden/F2/UltraCaster"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            ZWrite On ZTest LEqual Cull Off ColorMask 0
            Offset 1.5, 1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
            fixed4 frag () : SV_Target { return 0; }
            ENDCG
        }
    }
}
