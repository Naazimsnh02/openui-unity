// Additive hologram: fresnel rim, moving scanlines, optional hex grid and a rising ripple.
// Used for the quartermaster hologram, the drone's shield bubble and the outpost's shield dome.
Shader "NeonOutpost/Holo"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.3, 1.6, 2.2, 1)
        _Alpha ("Alpha", Range(0, 2)) = 1
        _Base ("Base opacity", Range(0, 1)) = 0.08
        _FresnelPower ("Fresnel power", Range(0.1, 8)) = 2.5
        _ScanDensity ("Scanline density (per metre)", Float) = 18
        _ScanSpeed ("Scanline speed", Float) = 0.6
        _ScanStrength ("Scanline strength", Range(0, 1)) = 0.35
        _HexScale ("Hex scale (0 = off)", Float) = 0
        _HexStrength ("Hex strength", Range(0, 2)) = 0
        _Ripple ("Ripple", Range(0, 2)) = 0
        _Flicker ("Flicker", Range(0, 1)) = 0.06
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

            float4 _Color;
            float _Alpha, _Base, _FresnelPower, _ScanDensity, _ScanSpeed, _ScanStrength;
            float _HexScale, _HexStrength, _Ripple, _Flicker;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wpos : TEXCOORD0;
                float3 wnormal : TEXCOORD1;
                float3 lpos : TEXCOORD2;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wnormal = UnityObjectToWorldNormal(v.normal);
                o.lpos = v.vertex.xyz;
                return o;
            }

            float HexEdge(float2 uv)
            {
                const float2 r = float2(1.0, 1.7320508);
                float2 a = (frac(uv / r) - 0.5) * r;
                float2 b = (frac((uv - r * 0.5) / r) - 0.5) * r;
                float2 g = dot(a, a) < dot(b, b) ? a : b;
                g = abs(g);
                float d = max(dot(g, normalize(r)), g.x);
                return smoothstep(0.40, 0.49, d);
            }

            float4 frag(v2f i, float facing : VFACE) : SV_Target
            {
                float3 n = normalize(i.wnormal) * (facing > 0 ? 1.0 : -1.0);
                float3 v = normalize(_WorldSpaceCameraPos - i.wpos);
                float fres = pow(1.0 - saturate(abs(dot(n, v))), _FresnelPower);
                float scan = 1.0 - _ScanStrength + _ScanStrength * (0.5 + 0.5 * sin(i.wpos.y * _ScanDensity - _Time.y * _ScanSpeed * 6.2831));
                float a = (_Base + fres) * scan;

                if (_HexScale > 0)
                {
                    float3 l = normalize(i.lpos + 1e-5);
                    float2 uv = float2(atan2(l.z, l.x) * 3.0, asin(clamp(l.y, -1, 1)) * 3.0) * _HexScale;
                    a += HexEdge(uv) * _HexStrength * (0.35 + fres);
                }
                if (_Ripple > 0)
                {
                    float h = saturate(i.lpos.y / max(length(i.lpos), 1e-4));
                    float wave = frac(_Time.y * 0.35);
                    a += exp(-pow((h - wave) * 14.0, 2)) * _Ripple * 0.6;
                }
                float flick = 1.0 - _Flicker * (0.5 + 0.5 * sin(_Time.y * 37.0) * sin(_Time.y * 23.0));
                return float4(_Color.rgb, saturate(a * _Alpha * flick));
            }
            ENDCG
        }
    }
}
