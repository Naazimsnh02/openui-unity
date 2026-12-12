using System.Collections.Generic;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Samples.CustomComponent
{
    /// <summary>
    /// A custom component that only a game engine can draw: a lit, spinning 3D model rendered into a
    /// RenderTexture and shown inside the generated UI. The model picks the shape, color and speed.
    /// </summary>
    [OpenUIComponent("ModelViewer", "A spinning 3D model rendered live by the game engine. model: \"cube\" | \"sphere\" | \"capsule\" | \"cylinder\". color: hex like \"#818CF8\".")]
    public sealed class ModelViewer : TypedComponent<ModelViewer.Args>
    {
        public enum Shape { Cube, Sphere, Capsule, Cylinder }

        public sealed class Args
        {
            [Prop(0, Required = true, Description = "Which model to show")] public Shape? model;
            [Prop(1, Description = "Hex color of the model")] public string color;
            [Prop(2, Description = "Spin speed in degrees per second, default 45")] public double? spin;
            [Prop(3, Description = "Caption under the model")] public string caption;
        }

        private static readonly List<ModelViewer> Live = new List<ModelViewer>();
        private static int _nextSlot;

        private VisualElement _viewport;
        private Label _caption;
        private GameObject _rig;
        private GameObject _model;
        private Camera _camera;
        private RenderTexture _texture;
        private Material _material;
        private Shape _shape = (Shape)(-1);
        private float _spin = 45f;
        private IVisualElementScheduledItem _tick;

        protected override VisualElement Create(RenderContext ctx)
        {
            var root = new VisualElement();
            root.AddToClassList("model-viewer");
            _viewport = new VisualElement();
            _viewport.AddToClassList("model-viewer__viewport");
            _caption = new Label();
            _caption.AddToClassList("model-viewer__caption");
            root.Add(_viewport);
            root.Add(_caption);

            BuildRig();
            _viewport.style.backgroundImage = Background.FromRenderTexture(_texture);
            _tick = root.schedule.Execute(Spin).Every(16);
            Live.Add(this);
            return root;
        }

        protected override void Update(Args a, RenderContext ctx)
        {
            var shape = a.model ?? Shape.Cube;
            if (shape != _shape) SetShape(shape);
            if (ColorUtility.TryParseHtmlString(a.color ?? "#818CF8", out var color)) SetColor(color);
            _spin = (float)(a.spin ?? 45.0);
            _caption.text = a.caption ?? string.Empty;
            _caption.style.display = string.IsNullOrEmpty(a.caption) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        protected override void OnUnmount()
        {
            _tick?.Pause();
            Live.Remove(this);
            if (_rig != null) Release(_rig);
            if (_material != null) Release(_material);
            if (_texture != null)
            {
                _texture.Release();
                Release(_texture);
            }
        }

        /// <summary>Renders every live viewer now (edit-mode captures; in Play mode cameras render each frame).</summary>
        public static void RenderAll()
        {
            foreach (var v in Live)
                if (v._camera != null) v._camera.Render();
        }

        private static void Release(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        private void Spin()
        {
            if (_model != null) _model.transform.Rotate(0f, _spin * 0.016f, 0f, Space.World);
        }

        private void BuildRig()
        {
            // Each viewer gets a private little stage far below the scene, out of every other camera's reach.
            var origin = new Vector3(0f, -5000f, 40f * (_nextSlot++ % 64));
            _texture = new RenderTexture(480, 360, 24, RenderTextureFormat.ARGB32) { name = "ModelViewer", antiAliasing = 4 };
            _rig = new GameObject("OpenUI ModelViewer rig") { hideFlags = HideFlags.DontSave };
            _rig.transform.position = origin;

            var cameraGo = new GameObject("Camera");
            cameraGo.transform.SetParent(_rig.transform, false);
            cameraGo.transform.localPosition = new Vector3(0f, 1.1f, -3.3f);
            cameraGo.transform.LookAt(origin + new Vector3(0f, 0.05f, 0f));
            _camera = cameraGo.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _camera.fieldOfView = 32f;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 12f;
            _camera.targetTexture = _texture;

            AddLight(new Vector3(-2.5f, 3f, -2.5f), new Color(1f, 0.97f, 0.92f), 2.2f);
            AddLight(new Vector3(2.8f, 1.2f, 1.5f), new Color(0.55f, 0.65f, 1f), 1.4f);
        }

        private void AddLight(Vector3 local, Color color, float intensity)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(_rig.transform, false);
            go.transform.localPosition = local;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 9f;
            light.color = color;
            light.intensity = intensity;
        }

        private void SetShape(Shape shape)
        {
            _shape = shape;
            Quaternion rotation = Quaternion.Euler(-18f, 30f, 12f);
            if (_model != null)
            {
                rotation = _model.transform.rotation;
                Release(_model);
            }
            var type = shape == Shape.Sphere ? PrimitiveType.Sphere
                : shape == Shape.Capsule ? PrimitiveType.Capsule
                : shape == Shape.Cylinder ? PrimitiveType.Cylinder
                : PrimitiveType.Cube;
            _model = GameObject.CreatePrimitive(type);
            _model.name = shape.ToString();
            Release(_model.GetComponent<Collider>());
            if (_material == null) _material = new Material(_model.GetComponent<Renderer>().sharedMaterial) { name = "ModelViewer" };
            _model.GetComponent<Renderer>().sharedMaterial = _material;
            _model.transform.SetParent(_rig.transform, false);
            _model.transform.rotation = rotation;
            float scale = shape == Shape.Capsule || shape == Shape.Cylinder ? 0.75f : 1.15f;
            _model.transform.localScale = Vector3.one * scale;
        }

        private void SetColor(Color color)
        {
            if (_material == null) return;
            var material = _material;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.72f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.72f);
        }
    }
}
