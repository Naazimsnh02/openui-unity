using UnityEngine;

namespace OpenUI.Samples.WorldSpaceTerminal
{
    /// <summary>
    /// Builds the showcase set from built-in primitives and the default material only (no assets):
    /// a dark hangar bay, a desk with a terminal whose screen is the world-space UI panel, glowing
    /// trim, and a pedestal with a hologram that OpenUI state recolors.
    /// </summary>
    public sealed class TerminalEnvironment
    {
        /// <summary>Panel size in pixels and its width in world units.</summary>
        public static readonly Vector2 ScreenPixels = new Vector2(1280f, 800f);
        public const float ScreenWidth = 3.2f;

        public Transform Root { get; private set; }
        public Camera Camera { get; private set; }

        /// <summary>Where the world-space panel goes: centered on the monitor face, facing the camera.</summary>
        public Transform ScreenAnchor { get; private set; }

        public Transform Hologram { get; private set; }
        public Renderer HologramRenderer { get; private set; }
        public Light HologramLight { get; private set; }

        /// <summary>The point the camera orbits around and looks at.</summary>
        public Vector3 Focus { get; private set; }

        private Material _base;
        private readonly System.Collections.Generic.List<Material> _materials = new System.Collections.Generic.List<Material>();

        public static TerminalEnvironment Build(Transform parent)
        {
            var env = new TerminalEnvironment();
            env.BuildInternal(parent);
            return env;
        }

        private void BuildInternal(Transform parent)
        {
            Root = new GameObject("Terminal Set").transform;
            Root.SetParent(parent, false);

            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _base = probe.GetComponent<Renderer>().sharedMaterial;
            Release(probe);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.10f, 0.12f, 0.17f);
            // No sky: the default skybox reflection would wash every smooth surface out to grey.
            RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0.12f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.035f;
            RenderSettings.fogColor = new Color(0.015f, 0.025f, 0.04f);

            var floorMat = Mat(new Color(0.07f, 0.08f, 0.10f), smoothness: 0.75f, metallic: 0.2f);
            var wallMat = Mat(new Color(0.06f, 0.07f, 0.09f), smoothness: 0.3f);
            var metalMat = Mat(new Color(0.16f, 0.18f, 0.22f), smoothness: 0.65f, metallic: 0.7f);
            var darkMat = Mat(new Color(0.03f, 0.035f, 0.045f), smoothness: 0.8f, metallic: 0.3f);
            var cyan = new Color(0.13f, 0.83f, 0.93f);
            var magenta = new Color(0.93f, 0.28f, 0.6f);
            var trimCyan = Mat(Color.black, emission: cyan * 2.2f);
            var trimMagenta = Mat(Color.black, emission: magenta * 1.6f);

            // Room
            Box("Floor", new Vector3(0f, -0.05f, 1f), new Vector3(30f, 0.1f, 24f), floorMat);
            Box("Back wall", new Vector3(0f, 4f, 4.2f), new Vector3(30f, 8.2f, 0.3f), wallMat);
            for (int i = -3; i <= 3; i++)
            {
                Box("Wall rib", new Vector3(i * 2.6f, 4f, 4.0f), new Vector3(0.18f, 8.2f, 0.25f), metalMat);
                Box("Floor light", new Vector3(i * 2.6f, 0.01f, 3.6f), new Vector3(0.9f, 0.02f, 0.08f), i % 2 == 0 ? trimCyan : trimMagenta);
            }
            Box("Wall band", new Vector3(0f, 6.2f, 4.02f), new Vector3(30f, 0.06f, 0.2f), trimCyan);
            Box("Wall band low", new Vector3(0f, 0.55f, 4.02f), new Vector3(30f, 0.04f, 0.2f), trimMagenta);

            // Desk
            var deskTop = new Vector3(0f, 1.0f, 0.9f);
            Box("Desk", deskTop, new Vector3(4.2f, 0.1f, 1.5f), metalMat);
            Box("Desk edge", deskTop + new Vector3(0f, 0.01f, -0.76f), new Vector3(4.2f, 0.03f, 0.03f), trimCyan);
            Box("Desk leg L", new Vector3(-1.9f, 0.5f, 0.9f), new Vector3(0.12f, 1f, 1.3f), darkMat);
            Box("Desk leg R", new Vector3(1.9f, 0.5f, 0.9f), new Vector3(0.12f, 1f, 1.3f), darkMat);
            Box("Keyboard", deskTop + new Vector3(0f, 0.07f, -0.35f), new Vector3(1.3f, 0.04f, 0.38f), darkMat);
            Box("Keyboard glow", deskTop + new Vector3(0f, 0.095f, -0.35f), new Vector3(1.22f, 0.005f, 0.3f), Mat(Color.black, emission: cyan * 0.35f));

            // Monitor: a frame tilted back a little, the panel sits just in front of its face.
            var monitor = new GameObject("Monitor").transform;
            monitor.SetParent(Root, false);
            monitor.localPosition = new Vector3(0f, 2.45f, 1.25f);
            monitor.localRotation = Quaternion.Euler(-6f, 0f, 0f);
            float h = ScreenWidth * ScreenPixels.y / ScreenPixels.x;
            Box("Bezel", Vector3.zero, new Vector3(ScreenWidth + 0.22f, h + 0.22f, 0.12f), darkMat, monitor);
            Box("Trim top", new Vector3(0f, h / 2f + 0.12f, -0.03f), new Vector3(ScreenWidth + 0.22f, 0.025f, 0.08f), trimCyan, monitor);
            Box("Trim bottom", new Vector3(0f, -h / 2f - 0.12f, -0.03f), new Vector3(ScreenWidth * 0.5f, 0.02f, 0.08f), trimCyan, monitor);
            Box("Stand", new Vector3(0f, -h / 2f - 0.45f, 0.15f), new Vector3(0.22f, 0.7f, 0.12f), metalMat, monitor);
            Box("Foot", new Vector3(0f, -h / 2f - 0.8f, 0.05f), new Vector3(1.1f, 0.05f, 0.5f), metalMat, monitor);
            ScreenAnchor = new GameObject("Screen anchor").transform;
            ScreenAnchor.SetParent(monitor, false);
            ScreenAnchor.localPosition = new Vector3(0f, 0f, -0.065f);
            Focus = monitor.position + new Vector3(0f, -0.15f, 0f);

            // Pedestal with a hologram that the answer's $hue state recolors.
            var pedestal = new Vector3(3.6f, 0f, 1.6f);
            var pedestalMat = Mat(new Color(0.12f, 0.13f, 0.16f), smoothness: 0.7f, metallic: 0.6f);
            Prim(PrimitiveType.Cylinder, "Pedestal", pedestal + new Vector3(0f, 0.55f, 0f), new Vector3(0.9f, 0.55f, 0.9f), pedestalMat);
            Prim(PrimitiveType.Cylinder, "Pedestal ring", pedestal + new Vector3(0f, 1.11f, 0f), new Vector3(0.95f, 0.012f, 0.95f), trimCyan);
            var holo = Prim(PrimitiveType.Cube, "Hologram", pedestal + new Vector3(0f, 1.75f, 0f), Vector3.one * 0.55f,
                Mat(new Color(0.1f, 0.6f, 0.7f), emission: cyan * 1.2f, smoothness: 0.9f));
            holo.localRotation = Quaternion.Euler(35f, 45f, 0f);
            Hologram = holo;
            HologramRenderer = holo.GetComponent<Renderer>();
            HologramLight = PointLight("Hologram light", pedestal + new Vector3(0f, 1.8f, -0.4f), cyan, 2.2f, 4f);

            // Lights: a soft key, the screen's glow on the desk, a magenta rim from the back.
            var key = new GameObject("Key light").AddComponent<Light>();
            key.transform.SetParent(Root, false);
            key.type = LightType.Directional;
            key.transform.rotation = Quaternion.Euler(42f, -28f, 0f);
            key.color = new Color(0.72f, 0.78f, 0.95f);
            key.intensity = 0.35f;
            key.shadows = LightShadows.Soft;
            PointLight("Screen glow", monitor.position + new Vector3(0f, -0.6f, -1.0f), cyan, 1.6f, 4.5f);
            PointLight("Rim", new Vector3(-4.5f, 3.5f, 3.2f), magenta, 2.0f, 9f);
            PointLight("Fill", new Vector3(3f, 3f, -3f), new Color(0.5f, 0.6f, 0.9f), 0.6f, 12f);

            // Camera
            Camera = Camera.main;
            if (Camera == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                go.transform.SetParent(Root, false);
                Camera = go.AddComponent<Camera>();
            }
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = RenderSettings.fogColor;
            Camera.fieldOfView = 38f;
            Camera.nearClipPlane = 0.05f;
            Camera.farClipPlane = 80f;
            Camera.allowMSAA = true;
            Camera.transform.position = Focus + new Vector3(0f, 0.2f, -5.4f);
            Camera.transform.LookAt(Focus);
        }

        /// <summary>Sets the hologram color from a hue in degrees.</summary>
        public void SetHologramHue(float hueDegrees)
        {
            var color = Color.HSVToRGB(Mathf.Repeat(hueDegrees, 360f) / 360f, 0.75f, 1f);
            var m = HologramRenderer.sharedMaterial;
            m.SetColor("_Color", color * 0.55f);
            m.SetColor("_EmissionColor", color * 1.3f);
            HologramLight.color = color;
        }

        public void Destroy()
        {
            if (Root != null) Release(Root.gameObject);
            foreach (var m in _materials) Release(m);
            _materials.Clear();
        }

        private Transform Box(string name, Vector3 position, Vector3 size, Material material, Transform parent = null) =>
            Prim(PrimitiveType.Cube, name, position, size, material, parent);

        private Transform Prim(PrimitiveType type, string name, Vector3 position, Vector3 scale, Material material, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Release(go.GetComponent<Collider>());
            go.transform.SetParent(parent != null ? parent : Root, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go.transform;
        }

        private Light PointLight(string name, Vector3 position, Color color, float intensity, float range)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(Root, false);
            light.transform.position = position;
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            return light;
        }

        private Material Mat(Color color, Color? emission = null, float smoothness = 0.4f, float metallic = 0f)
        {
            var m = new Material(_base) { name = "Terminal " + color };
            _materials.Add(m);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                m.SetColor("_EmissionColor", emission.Value);
            }
            return m;
        }

        internal static void Release(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
