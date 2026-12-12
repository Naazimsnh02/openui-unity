// The holo-terminal's display: the UI Toolkit RenderTexture, pushed into HDR so bloom gives it a glow,
// with a soft edge vignette and an optional glitch used during the red alert.
Shader "NeonOutpost/Screen"
{
    Properties
    {
        _MainTex ("Panel", 2D) = "black" {}
        _Intensity ("Intensity", Range(0, 4)) = 1.25
        _Vignette ("Vignette", Range(0, 1)) = 0.3
        _Glitch ("Glitch", Range(0, 1)) = 0
        [HDR] _Tint ("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Intensity, _Vignette, _Glitch;
            float4 _Tint;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                return o;
            }

            float Hash(float n) { return frac(sin(n) * 43758.5453); }

            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;
                if (_Glitch > 0)
                {
                    float band = floor(uv.y * 36.0 + floor(_Time.y * 24.0) * 7.0);
                    float on = step(0.93, Hash(band + floor(_Time.y * 12.0)));
                    uv.x += (Hash(band) - 0.5) * 0.03 * _Glitch * on;
                }
                float3 c = tex2Dbias(_MainTex, float4(uv, 0, -0.6)).rgb;
                float2 d = uv - 0.5;
                float vig = 1.0 - _Vignette * pow(saturate(length(d * float2(1.0, 1.25)) * 1.35), 3.0);
                return float4(c * _Intensity * vig * _Tint.rgb, 1);
            }
            ENDCG
        }
    }
}
