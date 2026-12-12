using OpenUI.Components;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonOutpost
{
    /// <summary>
    /// The quartermaster's in-world holo-terminal. A UI Toolkit panel renders into a RenderTexture that is
    /// mapped onto the monitor with an HDR screen shader, so the generated UI glows under bloom. Its
    /// <see cref="View"/> shares the HUD's OpenUI session: one stream, two renderings.
    /// </summary>
    public sealed class HoloTerminal : MonoBehaviour
    {
        public static readonly Vector2Int Pixels = new Vector2Int(1600, 1000);
        public const float PanelScale = 1.3f;

        private RenderTexture _texture;
        private PanelSettings _panel;
        private Material _screenMaterial;
        private ScrollView _scroll;
        private Label _status;
        private Label _prompt;
        private Label _footer;
        private VisualElement _dot;
        private VisualElement _root;
        private bool _follow;
        private float _scrollTarget;

        public OpenUIView View { get; private set; }

        public static HoloTerminal Create(Transform screenAnchor, Vector2 sizeMetres, ComponentRegistry components)
        {
            var go = new GameObject("Holo-terminal UI");
            go.transform.SetParent(screenAnchor, false);
            var t = go.AddComponent<HoloTerminal>();
            t.Build(screenAnchor, sizeMetres, components);
            return t;
        }

        private void Build(Transform anchor, Vector2 size, ComponentRegistry components)
        {
            _texture = new RenderTexture(Pixels.x, Pixels.y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "Terminal panel",
                useMipMap = true,
                autoGenerateMips = true,
                anisoLevel = 8,
                filterMode = FilterMode.Trilinear,
            };
            _texture.Create();
            _panel = UiKit.Panel("Terminal panel", _texture);
            _panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            _panel.scale = PanelScale;
            _panel.colorClearValue = new Color(0.01f, 0.03f, 0.05f, 1f);
            _panel.sortingOrder = -10;
            // Display only: the screen never takes mouse input meant for the HUD.
            _panel.SetScreenToPanelSpaceFunction(_ => new Vector2(float.NaN, float.NaN));

            var doc = gameObject.AddComponent<UIDocument>();
            doc.panelSettings = _panel;

            _root = new VisualElement();
            _root.AddToClassList("term");
            UiKit.AddStyle(_root, "NeonOutpost/UI/Terminal");
            UiKit.AddStyle(_root, "NeonOutpost/UI/Hud");
            OpenUITheme.AddStyleSheets(_root);
            doc.rootVisualElement.Add(_root);

            var bar = UiKit.Box("term-bar", _root);
            UiKit.Icon("hexagon", "term-logo", bar);
            UiKit.Text("NEON OUTPOST  //  QUARTERMASTER TERMINAL", "term-title", bar);
            bar.Add(new VisualElement { style = { flexGrow = 1 } });
            _dot = UiKit.Box("term-dot", bar);
            _status = UiKit.Text("STANDBY", "term-status", bar);

            var prompt = UiKit.Box("term-prompt", _root);
            UiKit.Text(">", "term-chevron", prompt);
            _prompt = UiKit.Text("Awaiting pilot request", "term-prompt-text", prompt);

            _scroll = new ScrollView(ScrollViewMode.Vertical);
            _scroll.AddToClassList("term-scroll");
            _scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            var c = _scroll.contentContainer.style;
            c.paddingLeft = c.paddingRight = 18;
            c.paddingTop = 14;
            c.paddingBottom = 30;
            _root.Add(_scroll);
            View = new OpenUIView { Components = components, AnimateEntries = true, ThemeMode = OpenUI.UIToolkit.ThemeMode.Dark };
            View.AddToClassList("term-view");
            _scroll.Add(View);
            View.Content.RegisterCallback<GeometryChangedEvent>(_ => { if (_follow) _scrollTarget = MaxScroll(); });

            var footer = UiKit.Box("term-footer", _root);
            UiKit.Text("OpenUI Lang  →  native UI Toolkit  →  RenderTexture  →  holo-terminal", "term-footer-text", footer);
            footer.Add(new VisualElement { style = { flexGrow = 1 } });
            _footer = UiKit.Text("", "term-footer-text", footer);

            // The monitor surface.
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(quad.GetComponent<Collider>());
            quad.name = "Terminal display";
            quad.transform.SetParent(anchor, false);
            quad.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // a Unity quad faces -Z; the screen faces +Z
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            _screenMaterial = new Material(Mat.Shader("Screen"));
            _screenMaterial.mainTexture = _texture;
            var r = quad.GetComponent<Renderer>();
            r.sharedMaterial = _screenMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void SetRequest(string text) => _prompt.text = text ?? string.Empty;

        public void SetStatus(string status, bool busy, string footer = null)
        {
            _status.text = status;
            _dot.EnableInClassList("term-dot--busy", busy);
            if (footer != null) _footer.text = footer;
            FollowStream = busy;
        }

        public void SetAlert(bool on, float glitch)
        {
            _root.EnableInClassList("term--alert", on);
            _screenMaterial.SetFloat("_Glitch", glitch);
        }

        public void SetTheme(OpenUI.UIToolkit.ThemeMode mode)
        {
            View.ThemeMode = mode;
            _panel.colorClearValue = mode == OpenUI.UIToolkit.ThemeMode.Light ? new Color(0.95f, 0.97f, 0.99f, 1f) : new Color(0.01f, 0.03f, 0.05f, 1f);
            _root.style.backgroundColor = mode == OpenUI.UIToolkit.ThemeMode.Light ? new Color(0.95f, 0.97f, 0.99f) : new StyleColor(StyleKeyword.Null);
        }

        public bool FollowStream
        {
            get => _follow;
            set
            {
                _follow = value;
                if (value) _scrollTarget = MaxScroll();
            }
        }

        public void ScrollTo(float normalized)
        {
            _follow = false;
            _scrollTarget = Mathf.Clamp01(normalized) * MaxScroll();
        }

        public void ResetScroll()
        {
            _scrollTarget = 0f;
            _scroll.scrollOffset = Vector2.zero;
        }

        private float MaxScroll() => Mathf.Max(0f, View.layout.height - _scroll.contentViewport.layout.height + 40f);

        private void Update()
        {
            var y = _scroll.scrollOffset.y;
            if (Mathf.Abs(y - _scrollTarget) > 0.5f)
                _scroll.scrollOffset = new Vector2(0f, Mathf.Lerp(y, _scrollTarget, 1f - Mathf.Exp(-Time.deltaTime * 5f)));
        }

        private void OnDestroy()
        {
            View?.Dispose();
            if (_texture != null) _texture.Release();
            Destroy(_panel);
        }
    }
}
