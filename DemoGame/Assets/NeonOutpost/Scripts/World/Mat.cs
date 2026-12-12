using System.Collections.Generic;
using UnityEngine;

namespace NeonOutpost
{
    /// <summary>
    /// Creates and caches the outpost's materials. Lit surfaces copy a URP Lit template from Resources
    /// (so the shader ships in builds); glows, holograms and particles use the project's own shaders.
    /// </summary>
    public static class Mat
    {
        public const string Root = "NeonOutpost/";

        private static Material _lit;
        private static readonly Dictionary<string, Shader> Shaders = new Dictionary<string, Shader>();
        private static Texture2D _softDot;
        private static Texture2D _streak;

        public static Shader Shader(string name)
        {
            if (Shaders.TryGetValue(name, out var s) && s != null) return s;
            s = Resources.Load<Shader>(Root + "Shaders/" + name);
            if (s == null) s = UnityEngine.Shader.Find("NeonOutpost/" + name);
            if (s == null) Debug.LogError("NeonOutpost: shader missing: " + name);
            Shaders[name] = s;
            return s;
        }

        /// <summary>URP Lit with the given albedo, smoothness and metallic.</summary>
        public static Material Lit(Color albedo, float smoothness = 0.35f, float metallic = 0f)
        {
            if (_lit == null) _lit = Resources.Load<Material>(Root + "Materials/Lit");
            var m = _lit != null ? new Material(_lit) : new Material(UnityEngine.Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", albedo);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            return m;
        }

        /// <summary>URP Lit that glows: <paramref name="emission"/> is HDR (use <see cref="Palette.Hdr"/>).</summary>
        public static Material Emissive(Color albedo, Color emission, float smoothness = 0.5f)
        {
            var m = Lit(albedo, smoothness);
            SetEmission(m, emission);
            return m;
        }

        public static void SetEmission(Material m, Color emission)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.SetColor("_EmissionColor", emission);
        }

        public static Material Holo(Color hdr, float fresnelPower = 2.5f, float baseOpacity = 0.08f)
        {
            var m = new Material(Shader("Holo"));
            m.SetColor("_Color", hdr);
            m.SetFloat("_FresnelPower", fresnelPower);
            m.SetFloat("_Base", baseOpacity);
            return m;
        }

        public static Material Additive(Color hdr, Texture texture = null)
        {
            var m = new Material(Shader("Additive"));
            m.SetColor("_Color", hdr);
            m.mainTexture = texture != null ? texture : SoftDot;
            return m;
        }

        /// <summary>A soft volumetric shaft for a cone mesh (see <see cref="MeshFactory.Cone"/>).</summary>
        public static Material LightShaft(Color hdr)
        {
            var m = Additive(hdr, Texture2D.whiteTexture);
            m.SetFloat("_Fresnel", 1f);
            m.SetFloat("_LengthFade", 1.6f);
            return m;
        }

        /// <summary>A round falloff, white with alpha: particles and light halos.</summary>
        public static Texture2D SoftDot => _softDot != null ? _softDot : (_softDot = MakeSoftDot(64));

        /// <summary>A vertical streak: rain.</summary>
        public static Texture2D Streak => _streak != null ? _streak : (_streak = MakeStreak(16, 64));

        private static Texture2D MakeSoftDot(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "SoftDot" };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                px[y * size + x] = new Color(1f, 1f, 1f, a * a * a);
            }
            t.SetPixels(px);
            t.Apply(true, true);
            return t;
        }

        private static Texture2D MakeStreak(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Streak" };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Abs((x + 0.5f) / w * 2f - 1f);
                float dy = (y + 0.5f) / h;
                float a = Mathf.Clamp01(1f - dx * 1.6f) * Mathf.Sin(dy * Mathf.PI);
                px[y * w + x] = new Color(1f, 1f, 1f, a * a);
            }
            t.SetPixels(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>
        /// Dark asphalt with plate seams and faint wear, tiled across the ground. Generated, not imported.
        /// </summary>
        public static Texture2D GroundTexture(int size = 512)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, name = "Ground", anisoLevel = 8 };
            var px = new Color[size * size];
            var rng = new System.Random(7);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                float n = Mathf.PerlinNoise(u * 18f, v * 18f) * 0.6f + Mathf.PerlinNoise(u * 64f + 3f, v * 64f) * 0.4f;
                float grain = (float)rng.NextDouble() * 0.06f;
                float seamX = Mathf.Min(Mathf.Repeat(u * 4f, 1f), 1f - Mathf.Repeat(u * 4f, 1f));
                float seamY = Mathf.Min(Mathf.Repeat(v * 4f, 1f), 1f - Mathf.Repeat(v * 4f, 1f));
                float seam = Mathf.Clamp01(Mathf.Min(seamX, seamY) * 220f);
                float b = 0.10f + n * 0.05f + grain;
                b *= Mathf.Lerp(0.45f, 1f, seam);
                px[y * size + x] = new Color(b * 0.92f, b * 0.95f, b * 1.12f, 1f);
            }
            t.SetPixels(px);
            t.Apply(true, false);
            return t;
        }
    }
}
