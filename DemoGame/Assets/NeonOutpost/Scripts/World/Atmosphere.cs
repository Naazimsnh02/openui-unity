using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NeonOutpost
{
    /// <summary>
    /// Sky, fog, ambient light and the post-processing stack (bloom, ACES tonemapping, split-tone grade,
    /// vignette, grain), plus the red-alert blend: every registered neon, the fog, sky and grade shift red.
    /// </summary>
    public sealed class Atmosphere : MonoBehaviour
    {
        private Outpost _outpost;
        private Material _sky;
        private Volume _volume;
        private ColorAdjustments _color;
        private Bloom _bloom;
        private Vignette _vignette;
        private float _alert;
        private float _alertTarget;
        private float _probeTimer;
        private Color _moonColor;
        private Color[] _lightColors;

        public static readonly Color FogColor = new Color(0.075f, 0.055f, 0.13f);
        public static readonly Color AlertFog = new Color(0.16f, 0.025f, 0.04f);

        public float Alert => _alert;

        /// <summary>0 normal, 1 red alert. The change eases in over about half a second.</summary>
        public float AlertTarget
        {
            get => _alertTarget;
            set => _alertTarget = Mathf.Clamp01(value);
        }

        public static Atmosphere Create(Transform parent, Outpost outpost)
        {
            var go = new GameObject("Atmosphere");
            go.transform.SetParent(parent, false);
            var a = go.AddComponent<Atmosphere>();
            a._outpost = outpost;
            a.Setup();
            return a;
        }

        private void Setup()
        {
            _sky = new Material(Mat.Shader("Sky"));
            _sky.SetVector("_MoonDir", OutpostBuilder.MoonDirection);
            RenderSettings.skybox = _sky;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0115f;
            RenderSettings.fogColor = FogColor;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.12f, 0.12f, 0.26f);
            RenderSettings.ambientEquatorColor = new Color(0.1f, 0.07f, 0.17f);
            RenderSettings.ambientGroundColor = new Color(0.03f, 0.03f, 0.05f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.sun = _outpost.MoonLight;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _bloom = profile.Add<Bloom>(true);
            _bloom.threshold.Override(0.95f);
            _bloom.intensity.Override(1.15f);
            _bloom.scatter.Override(0.72f);
            _bloom.highQualityFiltering.Override(true);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            _color = profile.Add<ColorAdjustments>(true);
            _color.postExposure.Override(0.55f);
            _color.contrast.Override(14f);
            _color.saturation.Override(18f);
            _color.colorFilter.Override(Color.white);
            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(0.92f, 0.95f, 1.12f, 0f));
            smh.highlights.Override(new Vector4(1.06f, 1f, 0.96f, 0f));
            _vignette = profile.Add<Vignette>(true);
            _vignette.intensity.Override(0.3f);
            _vignette.smoothness.Override(0.45f);
            _vignette.color.Override(Color.black);
            var ca = profile.Add<ChromaticAberration>(true);
            ca.intensity.Override(0.06f);

            _volume = gameObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.sharedProfile = profile;

            _moonColor = _outpost.MoonLight.color;
            _lightColors = new Color[_outpost.AccentLights.Count];
            for (int i = 0; i < _lightColors.Length; i++) _lightColors[i] = _outpost.AccentLights[i].color;
            RefreshReflections();
        }

        /// <summary>Re-renders the reflection probe (the wet ground mirrors the neon).</summary>
        public void RefreshReflections()
        {
            if (_outpost.Probe != null) _outpost.Probe.RenderProbe();
        }

        private void Update()
        {
            float t = Time.time;
            float prev = _alert;
            _alert = Mathf.MoveTowards(_alert, _alertTarget, Time.deltaTime / 0.6f);
            // During an alert everything red pulses slowly, like a siren.
            float pulse = _alert > 0f ? 0.75f + 0.25f * Mathf.Sin(t * 5.2f) : 1f;
            if (!Mathf.Approximately(prev, _alert) || _alert > 0f) ApplyAlert(pulse);

            foreach (var b in _outpost.Blinkers)
            {
                float phase = Mathf.Repeat(t / b.Period + b.Phase, 1f);
                bool on = phase < b.Duty;
                b.Material.SetColor("_EmissionColor", on ? b.On : b.On * 0.06f);
                if (b.Light != null) b.Light.intensity = on ? b.LightIntensity : 0f;
            }

            for (int i = 0; i < _outpost.Beacons.Count; i++)
                _outpost.Beacons[i].localRotation = Quaternion.Euler(0f, t * 220f + i * 90f, 0f);

            // The reflection probe follows lighting changes a few times per second.
            _probeTimer -= Time.deltaTime;
            if (_probeTimer <= 0f)
            {
                _probeTimer = _alert > 0f && _alert < 1f ? 0.25f : 1f;
                RefreshReflections();
            }
        }

        private void ApplyAlert(float pulse)
        {
            float a = _alert;
            var red = Palette.Alert;
            foreach (var n in _outpost.Neons)
            {
                float intensity = Mathf.Max(n.Base.r, Mathf.Max(n.Base.g, n.Base.b));
                n.Material.SetColor("_EmissionColor", Color.Lerp(n.Base, Palette.Hdr(red, intensity * 0.9f * pulse), a));
            }
            for (int i = 0; i < _lightColors.Length; i++)
                _outpost.AccentLights[i].color = Color.Lerp(_lightColors[i], red, a * 0.85f);
            _outpost.MoonLight.color = Color.Lerp(_moonColor, new Color(0.9f, 0.3f, 0.35f), a * 0.6f);
            foreach (var l in _outpost.BeaconLights) l.intensity = a * 80f;
            RenderSettings.fogColor = Color.Lerp(FogColor, AlertFog * (0.8f + 0.2f * pulse), a);
            _sky.SetFloat("_Alert", a * (0.85f + 0.15f * pulse));
            _color.colorFilter.Override(Color.Lerp(Color.white, new Color(1f, 0.78f, 0.78f), a));
            _vignette.color.Override(Color.Lerp(Color.black, new Color(0.35f, 0f, 0.02f), a * pulse));
            _vignette.intensity.Override(0.3f + 0.12f * a);
        }
    }
}
