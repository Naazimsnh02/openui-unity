// Procedural night sky: horizon glow, stars that twinkle, a faint nebula band and a moon.
// _Alert tints everything toward red during the red alert.
Shader "NeonOutpost/Sky"
{
    Properties
    {
        [HDR] _Zenith ("Zenith", Color) = (0.01, 0.012, 0.04, 1)
        [HDR] _Horizon ("Horizon", Color) = (0.09, 0.04, 0.16, 1)
        [HDR] _Glow ("Horizon glow", Color) = (0.55, 0.12, 0.45, 1)
        [HDR] _Glow2 ("Second glow", Color) = (0.05, 0.35, 0.5, 1)
        _GlowAzimuth ("Glow azimuth (radians)", Float) = 1.6
        [HDR] _Ground ("Below horizon", Color) = (0.01, 0.008, 0.02, 1)
        _StarDensity ("Star density", Range(0, 1)) = 0.12
        _StarBrightness ("Star brightness", Float) = 2.5
        [HDR] _Nebula ("Nebula", Color) = (0.25, 0.08, 0.4, 1)
        _MoonDir ("Moon direction", Vector) = (-0.35, 0.32, 0.88, 0)
        [HDR] _MoonColor ("Moon", Color) = (2.2, 2.3, 2.8, 1)
        _Alert ("Alert", Range(0, 1)) = 0
        [HDR] _AlertColor ("Alert color", Color) = (0.6, 0.02, 0.04, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Zenith, _Horizon, _Glow, _Glow2, _Ground, _Nebula, _MoonColor, _AlertColor;
            float4 _MoonDir;
            float _GlowAzimuth, _StarDensity, _StarBrightness, _Alert;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float s = 0, a = 0.5;
                for (int k = 0; k < 5; k++) { s += a * Noise(p); p *= 2.03; a *= 0.5; }
                return s;
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = d.y;
                float az = atan2(d.z, d.x);
                float up = saturate(h);

                float3 col = lerp(_Horizon.rgb, _Zenith.rgb, pow(up, 0.42));
                float band = exp(-abs(h) * 9.0);
                float side = 0.5 + 0.5 * cos(az - _GlowAzimuth);
                col += _Glow.rgb * band * (0.25 + 0.75 * side * side);
                col += _Glow2.rgb * band * (0.5 + 0.5 * cos(az - _GlowAzimuth + 2.6)) * 0.6;

                // Nebula: a tilted band of soft noise.
                float2 nuv = float2(az * 2.0, h * 5.0 + sin(az * 1.3) * 0.6);
                float neb = Fbm(nuv * 1.7) * exp(-pow(h * 2.2 - 0.9 - sin(az) * 0.35, 2) * 2.0);
                col += _Nebula.rgb * smoothstep(0.35, 0.85, neb) * up;

                // Stars on a spherical grid, faded near the horizon.
                float2 grid = float2(az * 95.0, asin(clamp(h, -1, 1)) * 95.0);
                float2 id = floor(grid);
                float2 f = frac(grid) - 0.5;
                float rnd = Hash(id);
                float2 offs = float2(Hash(id + 17.3), Hash(id + 41.7)) - 0.5;
                float dist = length(f - offs * 0.7);
                float star = step(1.0 - _StarDensity, rnd) * smoothstep(0.09, 0.0, dist);
                float twinkle = 0.65 + 0.35 * sin(_Time.y * (2.0 + rnd * 5.0) + rnd * 60.0);
                col += star * twinkle * _StarBrightness * smoothstep(0.02, 0.25, h) * (0.4 + rnd);

                // Moon with a halo.
                float m = dot(d, normalize(_MoonDir.xyz));
                col += _MoonColor.rgb * smoothstep(0.99965, 0.99985, m);
                col += _MoonColor.rgb * 0.05 * pow(saturate(m), 400.0);
                col += _MoonColor.rgb * 0.012 * pow(saturate(m), 18.0);

                col = h < 0 ? lerp(col, _Ground.rgb, saturate(-h * 12.0)) : col;
                col = lerp(col, col * 0.35 + _AlertColor.rgb * (band * 1.2 + 0.15), _Alert);
                return float4(col, 1);
            }
            ENDCG
        }
    }
}
