// Additive sprite/particle/glow shader. Optional fresnel and lengthwise fades turn a cone mesh
// (uv.y 0 at the lamp, 1 at the far end) into a soft volumetric light shaft.
Shader "NeonOutpost/Additive"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HDR] _Color ("Tint", Color) = (1, 1, 1, 1)
        _Fresnel ("Fresnel fade", Range(0, 1)) = 0
        _LengthFade ("Length fade", Range(0, 4)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _Color;
            float _Fresnel, _LengthFade;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 wpos : TEXCOORD1;
                float3 wnormal : TEXCOORD2;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wnormal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv) * i.color * _Color;
                if (_Fresnel > 0)
                {
                    float3 v = normalize(_WorldSpaceCameraPos - i.wpos);
                    float facing = abs(dot(normalize(i.wnormal), v));
                    c.a *= lerp(1.0, facing * facing, _Fresnel);
                }
                if (_LengthFade > 0) c.a *= pow(saturate(1.0 - i.uv.y), _LengthFade);
                return c;
            }
            ENDCG
        }
    }
}
