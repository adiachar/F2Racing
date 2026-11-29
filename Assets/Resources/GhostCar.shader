// The practice ghost car (PracticeGhost.cs): the player's best lap replayed as a see-through car. One draw of one merged
// mesh (CarModel.GhostMesh: position + normal only). All lighting is per vertex (a soft sky/ground term and a rim),
// the fragment only adds fog. ZWrite on (the nearest surface keeps the pixel, so the inside of the car barely
// shows through itself), blended, no texture, no clip. Float maths only (no half comparisons).
Shader "F2/GhostCar"
{
    Properties
    {
        _Color ("Tint", Color) = (0.62, 0.86, 1.0, 1)
        _Alpha ("Alpha", Range(0, 1)) = 0.42
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        LOD 100
        ZWrite On
        Cull Back
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _Color; float _Alpha;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 pos : SV_POSITION; float4 col : TEXCOORD0; UNITY_FOG_COORDS(1) };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 n = normalize(UnityObjectToWorldNormal(v.normal));
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 vd = normalize(_WorldSpaceCameraPos.xyz - wp);
                float ndv = saturate(dot(n, vd));
                float rim = 1.0 - ndv; rim = rim * rim;
                float sky = 0.55 + 0.45 * saturate(n.y * 0.5 + 0.5);
                float3 c = _Color.rgb * (0.45 + 0.4 * sky) + rim * 0.55;
                o.col = float4(c, _Alpha * (0.55 + 0.45 * rim));
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float4 c = i.col;
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
