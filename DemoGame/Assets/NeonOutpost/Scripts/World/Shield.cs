using UnityEngine;

namespace NeonOutpost
{
    /// <summary>The outpost's hex shield dome. <see cref="Raise"/> grows it out of the ground.</summary>
    public sealed class Shield : MonoBehaviour
    {
        private Material _material;
        private float _radius;
        private float _level;
        private float _target;
        private Light _glow;

        public bool IsUp => _target > 0.5f;
        public float Level => _level;

        public static Shield Create(Transform parent, Vector3 center, float radius)
        {
            var go = new GameObject("Shield dome");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var s = go.AddComponent<Shield>();
            s._radius = radius;
            s._material = Mat.Holo(Palette.Hdr(Palette.Cyan, 2.2f), 3.2f, 0.015f);
            s._material.SetFloat("_HexScale", 2.6f);
            s._material.SetFloat("_HexStrength", 0.55f);
            s._material.SetFloat("_ScanDensity", 1.2f);
            s._material.SetFloat("_ScanStrength", 0.25f);
            s._material.SetFloat("_Ripple", 1f);
            s._material.SetFloat("_Flicker", 0.02f);
            var mesh = new GameObject("Dome mesh");
            mesh.transform.SetParent(go.transform, false);
            mesh.AddComponent<MeshFilter>().sharedMesh = MeshFactory.Dome();
            var r = mesh.AddComponent<MeshRenderer>();
            r.sharedMaterial = s._material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s._glow = new GameObject("Dome light").AddComponent<Light>();
            s._glow.transform.SetParent(go.transform, false);
            s._glow.transform.localPosition = Vector3.up * radius * 0.6f;
            s._glow.type = LightType.Point;
            s._glow.color = Palette.Cyan;
            s._glow.range = radius * 1.6f;
            s._glow.intensity = 0f;
            s.Apply();
            return s;
        }

        public void Raise() => _target = 1f;
        public void Lower() => _target = 0f;

        private void Update()
        {
            if (Mathf.Approximately(_level, _target)) return;
            _level = Mathf.MoveTowards(_level, _target, Time.deltaTime / 2.4f);
            Apply();
        }

        private void Apply()
        {
            float e = 1f - Mathf.Pow(1f - _level, 3f);
            transform.localScale = new Vector3(_radius, Mathf.Max(0.001f, _radius * e), _radius);
            gameObject.SetActive(true);
            transform.GetChild(0).gameObject.SetActive(_level > 0.001f);
            // A bright flash while it rises, settling to a faint shimmer.
            float flash = Mathf.Sin(_level * Mathf.PI);
            _material.SetFloat("_Alpha", 0.55f + flash * 1.2f);
            _glow.intensity = (0.6f + flash * 5f) * (_level > 0.001f ? 1f : 0f) * 8f;
        }
    }

    /// <summary>
    /// The AI quartermaster's hologram above the terminal's projector: a stylised head and shoulders
    /// with orbiting rings. It brightens and its rings spin up while an answer streams.
    /// </summary>
    public sealed class QuartermasterHologram : MonoBehaviour
    {
        private Material _body;
        private Transform _ring1, _ring2;
        private float _activity;
        private Vector3 _base;

        /// <summary>0 idle, 1 streaming.</summary>
        public float TargetActivity { get; set; }

        public static QuartermasterHologram Create(Transform parent, Vector3 position)
        {
            var go = new GameObject("Quartermaster hologram");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            var q = go.AddComponent<QuartermasterHologram>();
            q._base = position;
            q._body = Mat.Holo(Palette.Hdr(Palette.Cyan, 2.4f), 1.8f, 0.12f);
            q._body.SetFloat("_ScanDensity", 26f);
            q._body.SetFloat("_ScanStrength", 0.5f);
            Part(go.transform, PrimitiveType.Sphere, new Vector3(0f, 0.55f, 0f), new Vector3(0.62f, 0.74f, 0.66f), q._body);
            Part(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0f), new Vector3(0.24f, 0.16f, 0.24f), q._body);
            Part(go.transform, PrimitiveType.Capsule, new Vector3(0f, -0.32f, 0f), new Vector3(1.25f, 0.42f, 0.55f), q._body, Quaternion.Euler(0f, 0f, 90f));
            // A visor band.
            var visor = Mat.Holo(Palette.Hdr(Palette.Magenta, 4f), 0.6f, 0.6f);
            Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 0.6f, 0.27f), new Vector3(0.48f, 0.08f, 0.16f), visor);
            var ringMat = Mat.Holo(Palette.Hdr(Palette.Cyan, 3f), 0.8f, 0.5f);
            q._ring1 = Ring(go.transform, 0.9f, ringMat);
            q._ring2 = Ring(go.transform, 1.15f, ringMat);
            return q;
        }

        private static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
        {
            var p = GameObject.CreatePrimitive(type);
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(parent, false);
            p.transform.localPosition = pos;
            p.transform.localScale = scale;
            p.transform.localRotation = rot ?? Quaternion.identity;
            var r = p.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static Transform Ring(Transform parent, float radius, Material m)
        {
            var go = new GameObject("Ring");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.1f, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = MeshFactory.Ring(radius, radius + 0.035f, 0.02f, 64);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        private void Update()
        {
            float t = Time.time;
            _activity = Mathf.MoveTowards(_activity, TargetActivity, Time.deltaTime * 2f);
            transform.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * 0.6f) * 20f, 0f);
            transform.localPosition = _base + Vector3.up * (Mathf.Sin(t * 1.4f) * 0.05f);
            float spin = 30f + _activity * 160f;
            _ring1.localRotation = Quaternion.Euler(14f, t * spin, 8f);
            _ring2.localRotation = Quaternion.Euler(-18f, -t * spin * 0.7f, -6f);
            _body.SetFloat("_Alpha", 0.8f + _activity * 0.6f + Mathf.Sin(t * 9f) * 0.08f * _activity);
        }
    }
}
