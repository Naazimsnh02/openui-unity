using System;
using OpenUI.Components;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonOutpost
{
    /// <summary>
    /// The pilot's screen-space HUD: the quartermaster panel that renders streamed answers (<see cref="View"/>),
    /// the comms box, status chips, alert banner and toasts, plus the presentation layers used by the
    /// director (lower-third captions, title and end cards, a pointer, and the component montage).
    /// </summary>
    public sealed class QuartermasterHud : VisualElement
    {
        private readonly VisualElement _chrome;
        private readonly VisualElement _panel;
        private readonly ScrollView _scroll;
        private readonly Label _request;
        private readonly VisualElement _requestRow;
        private readonly VisualElement _pill;
        private readonly Label _pillText;
        private readonly Label _footer;
        private readonly Label _empty;
        private readonly Label _droneChip;
        private readonly VisualElement _droneDot;
        private readonly Label _clock;
        private readonly Label _commsText;
        private readonly VisualElement _commsCaret;
        private readonly VisualElement _hints;
        private readonly VisualElement _caption;
        private readonly Label _captionBadge;
        private readonly Label _captionTitle;
        private readonly Label _captionSub;
        private readonly VisualElement _alert;
        private readonly Label _alertText;
        private readonly VisualElement _toast;
        private readonly Label _toastCode;
        private readonly Label _toastText;
        private readonly VisualElement _titleCard;
        private readonly VisualElement _endCard;
        private readonly VisualElement _fade;
        private readonly Pointer _pointer;
        private bool _follow;
        private float _scrollTarget;
        private float _toastUntil;
        private bool _commsPlaceholder = true;

        public OpenUIView View { get; }

        /// <summary>The interactive comms input (hidden in scripted runs, which type into a label instead).</summary>
        public TextField CommsField { get; }

        public GalleryMontage Montage { get; }

        public QuartermasterHud(ComponentRegistry components, bool interactive)
        {
            AddToClassList("hud");
            UiKit.AddStyle(this, "NeonOutpost/UI/Hud");
            OpenUITheme.AddStyleSheets(this);
            pickingMode = PickingMode.Ignore;

            _chrome = UiKit.Box("hud-chrome", this);
            UiKit.Fill(_chrome);
            _chrome.pickingMode = PickingMode.Ignore;

            // Brand and status chips.
            var brand = UiKit.Box("brand", _chrome);
            var row = UiKit.Box("brand-row", brand);
            UiKit.Icon("hexagon", "brand-logo", row);
            UiKit.Text("NEON OUTPOST", "brand-title", row);
            _clock = UiKit.Text("KEPLER-9c  ·  SECTOR 7  ·  NIGHT SHIFT", "brand-sub", brand);
            var chips = UiKit.Box("chip-row", brand);
            var droneChip = UiKit.Box("chip", chips);
            _droneDot = UiKit.Box("chip-dot", droneChip);
            _droneChip = UiKit.Text("RAVEN-1 · DOCKED", "chip-text", droneChip);
            var weatherChip = UiKit.Box("chip", chips);
            UiKit.Box("chip-dot", weatherChip).style.backgroundColor = Palette.Cyan;
            UiKit.Text("RAIN · −41 °C · VIS 2.1 KM", "chip-text", weatherChip);

            // Quartermaster panel.
            _panel = UiKit.Box("qm", _chrome);
            var header = UiKit.Box("qm-header", _panel);
            UiKit.Icon("hexagon", "qm-logo", header);
            var titles = new VisualElement();
            header.Add(titles);
            UiKit.Text("QUARTERMASTER", "qm-title", titles);
            UiKit.Text("AI logistics officer  ·  answers in OpenUI Lang", "qm-sub", titles);
            header.Add(new VisualElement { style = { flexGrow = 1 } });
            _pill = UiKit.Box("pill", header);
            UiKit.Box("pill-dot", _pill);
            _pillText = UiKit.Text("REPLAY", "pill-text", _pill);

            _requestRow = UiKit.Box("qm-request", _panel);
            UiKit.Text("›", "qm-request-chevron", _requestRow);
            _request = UiKit.Text("Ask the quartermaster anything about tonight's run.", "qm-request-text", _requestRow);

            _scroll = new ScrollView(ScrollViewMode.Vertical);
            _scroll.AddToClassList("qm-scroll");
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _scroll.verticalScrollerVisibility = interactive ? ScrollerVisibility.Auto : ScrollerVisibility.Hidden;
            var cs = _scroll.contentContainer.style;
            cs.paddingLeft = cs.paddingRight = 14;
            cs.paddingTop = 12;
            cs.paddingBottom = 24;
            _panel.Add(_scroll);
            _empty = UiKit.Text("No answer yet. The quartermaster's reply streams in here and on the holo-terminal.", "qm-empty", _scroll);
            View = new OpenUIView { Components = components, AnimateEntries = true, ThemeMode = ThemeMode.Dark };
            View.AddToClassList("qm-view");
            _scroll.Add(View);
            View.Content.RegisterCallback<GeometryChangedEvent>(_ => { if (_follow) _scrollTarget = MaxScroll(); });

            var footer = UiKit.Box("qm-footer", _panel);
            _footer = UiKit.Text("", "qm-footer-text", footer);

            // Comms box.
            var comms = UiKit.Box("comms", _chrome);
            _hints = UiKit.Box("comms-hints", comms);
            foreach (var (key, text) in new[] { ("1", "Briefing"), ("2", "Loadout"), ("3", "Telemetry"), ("4", "Alert"), ("T", "Theme"), ("G", "Gallery"), ("Enter", "Ask"), ("RMB", "Look") })
            {
                var h = UiKit.Box("hint", _hints);
                UiKit.Text(key, "hint-key", h);
                UiKit.Text(text, "hint-text", h);
            }
            _hints.style.display = interactive ? DisplayStyle.Flex : DisplayStyle.None;
            var box = UiKit.Box("comms-box", comms);
            UiKit.Text("›", "comms-chevron", box);
            _commsText = UiKit.Text("Ask the quartermaster…", "comms-text", box);
            _commsText.AddToClassList("comms-placeholder");
            _commsCaret = UiKit.Box("comms-caret", box);
            CommsField = new TextField { maxLength = 300 };
            CommsField.AddToClassList("comms-field");
            CommsField.textEdition.placeholder = "Ask the quartermaster… (Enter)";
            box.Add(CommsField);
            _commsText.style.display = interactive ? DisplayStyle.None : DisplayStyle.Flex;
            _commsCaret.style.display = interactive ? DisplayStyle.None : DisplayStyle.Flex;
            CommsField.style.display = interactive ? DisplayStyle.Flex : DisplayStyle.None;

            // Lower-third caption.
            _caption = UiKit.Box("caption", this);
            _caption.pickingMode = PickingMode.Ignore;
            UiKit.Box("caption-bar", _caption);
            var captionBody = UiKit.Box("caption-body", _caption);
            var captionTop = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            captionBody.Add(captionTop);
            _captionBadge = UiKit.Text("", "caption-badge", captionTop);
            _captionTitle = UiKit.Text("", "caption-title", captionTop);
            _captionSub = UiKit.Text("", "caption-sub", captionBody);

            // Alert banner and toast.
            _alert = UiKit.Box("alert-banner", _chrome);
            var alertBox = UiKit.Box("alert-box", _alert);
            UiKit.Icon("triangle-alert", "alert-icon", alertBox);
            _alertText = UiKit.Text("PROXIMITY ALERT  ·  UNIDENTIFIED CRAFT INBOUND", "alert-text", alertBox);
            _toast = UiKit.Box("toast", _chrome);
            var toastBox = UiKit.Box("toast-box", _toast);
            _toastCode = UiKit.Text("", "toast-code", toastBox);
            _toastText = UiKit.Text("", "toast-text", toastBox);

            Montage = new GalleryMontage(components);
            Add(Montage);

            // Title and end cards: a vignette over the whole frame plus a dark scrim panel behind the text, so every
            // line stays readable over the bright 3D scene.
            _titleCard = UiKit.Box("card", this);
            CardBackdrop(_titleCard);
            var title = UiKit.Box("card-panel", _titleCard);
            UiKit.Text("A GENERATIVE-UI GAME DEMO", "card-kicker", title);
            UiKit.Text("NEON OUTPOST", "card-title", title);
            UiKit.Box("card-rule", title);
            UiKit.Text("An AI quartermaster answers in OpenUI Lang. Unity renders every token as native UI Toolkit, on your HUD and on screens in the world.", "card-sub", title);
            UiKit.Text("Real claude-opus-5-5 answers, recorded once and replayed chunk by chunk on the game clock (" + OutpostGame.DirectorReplaySpeed.ToString("0.0#") + "× speed)", "card-small", title);

            _endCard = UiKit.Box("card", this);
            CardBackdrop(_endCard);
            var end = UiKit.Box("card-panel", _endCard);
            UiKit.Text("OpenUI for Unity", "card-end-title", end);
            UiKit.Box("card-rule", end);
            UiKit.Text("Native UI Toolkit renderer  ·  82 / 82 components  ·  streaming, forms, charts, tools", "card-end-line", end);
            UiKit.Text("github.com/Naazimsnh02/openui-unity", "card-end-url", end);
            UiKit.Text("Open source (MIT)  ·  install with the Unity Package Manager from the git URL", "card-small", end);

            _pointer = new Pointer();
            Add(_pointer);
            _fade = UiKit.Box("fade", this);
            _fade.pickingMode = PickingMode.Ignore;
            foreach (var layer in new[] { _titleCard, _endCard }) layer.pickingMode = PickingMode.Ignore;

            int blink = 0;
            schedule.Execute(() =>
            {
                blink++;
                _commsCaret.style.opacity = blink % 2 == 0 ? 1f : 0f;
            }).Every(450);
        }

        private static Texture2D _vignette;

        /// <summary>Full-frame shade with a radial vignette (darkest at the center, where the text sits).</summary>
        private static void CardBackdrop(VisualElement card)
        {
            UiKit.Box("card-shade", card);
            if (_vignette == null)
            {
                const int w = 128, h = 72;
                _vignette = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Card vignette" };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = (x + 0.5f) / w * 2f - 1f, dy = (y + 0.5f) / h * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 1.4f);
                    float a = Mathf.Lerp(0.72f, 0.25f, Mathf.SmoothStep(0f, 1f, d / 1.25f));
                    px[y * w + x] = new Color32(1, 3, 10, (byte)(a * 255f));
                }
                _vignette.SetPixels32(px);
                _vignette.Apply(false, true);
            }
            var v = UiKit.Box("card-vignette", card);
            v.style.backgroundImage = _vignette;
        }

        // ── Chrome ─────────────────────────────────────────────────────────────────────

        public void SetChromeVisible(bool visible) => EnableInClassList("hud--hidden", !visible);

        public void SetPanelVisible(bool visible) => _panel.EnableInClassList("qm--hidden", !visible);

        public void SetMode(string label, bool live) 
        {
            _pillText.text = label;
            _pill.EnableInClassList("pill--live", live);
        }

        public void SetStreaming(bool streaming)
        {
            _pill.EnableInClassList("pill--streaming", streaming);
            FollowStream = streaming;
            if (streaming) _empty.style.display = DisplayStyle.None;
        }

        public void SetRequest(string text, bool systemEvent)
        {
            _request.text = text;
            _requestRow.EnableInClassList("qm-request--event", systemEvent);
        }

        public void SetFooter(string text) => _footer.text = text;

        public void SetDroneStatus(string text, Color dot)
        {
            _droneChip.text = text;
            _droneDot.style.backgroundColor = dot;
        }

        public void SetTheme(ThemeMode mode)
        {
            View.ThemeMode = mode;
            _panel.EnableInClassList("qm--light", mode == ThemeMode.Light);
        }

        /// <summary>Shows typed text in the comms box (scripted runs).</summary>
        public void SetCommsText(string text)
        {
            bool empty = string.IsNullOrEmpty(text);
            _commsText.text = empty ? "Ask the quartermaster…" : text;
            if (empty != _commsPlaceholder)
            {
                _commsPlaceholder = empty;
                _commsText.EnableInClassList("comms-placeholder", empty);
            }
        }

        public void ShowCaption(string badge, string title, string subtitle)
        {
            _captionBadge.text = badge;
            _captionBadge.style.display = string.IsNullOrEmpty(badge) ? DisplayStyle.None : DisplayStyle.Flex;
            _captionTitle.text = title;
            _captionSub.text = subtitle;
            _caption.AddToClassList("caption--on");
        }

        public void HideCaption() => _caption.RemoveFromClassList("caption--on");

        public void SetAlert(bool on, string text = null)
        {
            if (text != null) _alertText.text = text;
            _alert.EnableInClassList("alert-banner--on", on);
        }

        public void Toast(string code, string text, float now, float seconds = 3f)
        {
            _toastCode.text = code;
            _toastText.text = text;
            _toast.AddToClassList("toast--on");
            _toastUntil = now + seconds;
        }

        public void ShowTitleCard(bool on) => _titleCard.EnableInClassList("card--on", on);

        public void ShowEndCard(bool on) => _endCard.EnableInClassList("card--on", on);

        public void SetFade(float alpha) => _fade.style.opacity = Mathf.Clamp01(alpha);

        public void SetPointer(Vector2? position, float press = 0f) => _pointer.Set(position, press);

        // ── Answer scrolling ───────────────────────────────────────────────────────────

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

        /// <summary>Scrolls so <paramref name="element"/> sits near the top of the panel.</summary>
        public void ScrollToElement(VisualElement element, float margin = 16f)
        {
            _follow = false;
            float y = element.worldBound.y - View.worldBound.y;
            _scrollTarget = Mathf.Clamp(y - margin, 0f, MaxScroll());
        }

        public void ResetScroll()
        {
            _follow = false;
            _scrollTarget = 0f;
            _scroll.scrollOffset = Vector2.zero;
        }

        private float MaxScroll() => Mathf.Max(0f, View.layout.height + 36f - _scroll.contentViewport.layout.height);

        /// <summary>Per-frame animation (scroll easing, toast timeout); <paramref name="now"/> is game time.</summary>
        public void Tick(float now, float dt)
        {
            var y = _scroll.scrollOffset.y;
            if (Mathf.Abs(y - _scrollTarget) > 0.5f)
                _scroll.scrollOffset = new Vector2(0f, Mathf.Lerp(y, _scrollTarget, 1f - Mathf.Exp(-dt * 6f)));
            if (_toastUntil > 0f && now > _toastUntil)
            {
                _toastUntil = 0f;
                _toast.RemoveFromClassList("toast--on");
            }
        }

        /// <summary>A mouse pointer drawn in the HUD, for scripted runs (with a click ripple).</summary>
        private sealed class Pointer : VisualElement
        {
            private readonly VisualElement _ring;

            public Pointer()
            {
                AddToClassList("cursor");
                pickingMode = PickingMode.Ignore;
                style.display = DisplayStyle.None;
                _ring = UiKit.Box("cursor-ring", this);
                generateVisualContent += Draw;
            }

            public void Set(Vector2? position, float press)
            {
                style.display = position.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
                if (!position.HasValue) return;
                style.left = position.Value.x;
                style.top = position.Value.y;
                _ring.style.opacity = press * 0.9f;
                float s = 0.6f + (1f - press) * 0.9f;
                _ring.style.scale = new Scale(new Vector3(s, s, 1f));
                style.scale = new Scale(Vector3.one * (1f - press * 0.12f));
            }

            private static void Draw(MeshGenerationContext ctx)
            {
                var p = ctx.painter2D;
                p.lineJoin = LineJoin.Round;
                p.BeginPath();
                p.MoveTo(new Vector2(0, 0));
                p.LineTo(new Vector2(0, 21));
                p.LineTo(new Vector2(5.5f, 16f));
                p.LineTo(new Vector2(9.5f, 25f));
                p.LineTo(new Vector2(13f, 23.5f));
                p.LineTo(new Vector2(9.2f, 14.8f));
                p.LineTo(new Vector2(16f, 14.5f));
                p.ClosePath();
                p.fillColor = Color.white;
                p.Fill();
                p.strokeColor = new Color(0.02f, 0.05f, 0.1f);
                p.lineWidth = 1.6f;
                p.Stroke();
            }
        }
    }
}
