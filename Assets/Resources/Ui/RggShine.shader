// RggShine.shader — the game-start logo's one shine (RggLogo.Intro, Adi Dec 19): a soft slanted band of white light,
// added over the logo's own shapes (the texture's alpha) as it sweeps across RGG and then REAL GRID GP. UI only: drawn
// with Graphics.DrawTexture during the intro, twice a frame for about a second. Floats throughout (no half compares).
Shader "Hidden/RggShine"
{
    Properties { _MainTex ("Logo", 2D) = "white" {} _Band ("Band", Vector) = (0, 1, 0.25, 0) _Rect ("Rect", Vector) = (0, 0, 1, 1) }
    SubShader
    {
        Tags { "Queue" = "Overlay" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        ZTest Always ZWrite Off Cull Off Lighting Off
        Blend SrcAlpha One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Band;   // x: the band's centre (GUI px along x - y * z), y: its half width (px), z: its slant, w: strength
            float4 _Rect;   // where this texture is drawn (GUI px: x, y, width, height): the band is the same across both
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float a = tex2D(_MainTex, i.uv).a;
                float gx = _Rect.x + i.uv.x * _Rect.z, gy = _Rect.y + (1.0 - i.uv.y) * _Rect.w;
                float d = abs(gx - gy * _Band.z - _Band.x) / max(_Band.y, 1.0);
                float m = saturate(1.0 - d);
                m = m * m * (3.0 - 2.0 * m);
                return float4(1.0, 1.0, 1.0, a * m * _Band.w);
            }
            ENDCG
        }
    }
}
