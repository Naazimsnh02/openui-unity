using System.Threading;
using System.Threading.Tasks;
using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Samples.WorldSpaceTerminal
{
    /// <summary>
    /// What the in-world monitor shows: a terminal frame, the prompt being typed, and the answer
    /// rendered by an <see cref="OpenUIView"/> that scrolls to follow the stream. The view uses
    /// the dark theme with its tokens overridden in Terminal.uss (cyan accent, deep teal surfaces).
    /// </summary>
    public sealed class TerminalScreen : VisualElement
    {
        public const string StyleSheetResource = "OpenUISamples/WorldSpaceTerminal/Terminal";

        private readonly Label _status;
        private readonly VisualElement _statusDot;
        private readonly Label _prompt;
        private readonly Label _caret;
        private readonly ScrollView _scroll;
        private readonly Label _footerLeft;
        private readonly Label _footerRight;
        private bool _follow;
        private float _targetOffset;

        public TerminalScreen(Library library, ComponentRegistry components)
        {
            AddToClassList("terminal");
            OpenUITheme.AddStyleSheets(this);
            OpenUITheme.AddStyleSheet(this, StyleSheetResource);
            OpenUITheme.Apply(this, ThemeMode.Dark);

            var bar = new VisualElement();
            bar.AddToClassList("terminal-bar");
            var logo = new Label(LucideIcons.GlyphFor("hexagon"));
            LucideIcons.ApplyFont(logo);
            logo.AddToClassList("terminal-bar__logo");
            bar.Add(logo);
            bar.Add(Text("ARIA-7  //  SHIP TERMINAL", "terminal-bar__title"));
            bar.Add(new VisualElement { style = { flexGrow = 1 } });
            _statusDot = new VisualElement();
            _statusDot.AddToClassList("terminal-bar__dot");
            bar.Add(_statusDot);
            _status = Text("READY", "terminal-bar__status");
            bar.Add(_status);
            Add(bar);

            var promptRow = new VisualElement();
            promptRow.AddToClassList("terminal-prompt");
            promptRow.Add(Text(">", "terminal-prompt__chevron"));
            _prompt = Text("", "terminal-prompt__text");
            promptRow.Add(_prompt);
            _caret = Text("", "terminal-prompt__caret");
            promptRow.Add(_caret);
            Add(promptRow);

            _scroll = new ScrollView(ScrollViewMode.Vertical) { name = "terminal-scroll" };
            _scroll.AddToClassList("terminal-scroll");
            _scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            var content = _scroll.contentContainer.style;
            content.paddingTop = 6; content.paddingBottom = 24; content.paddingLeft = 6; content.paddingRight = 6;
            Add(_scroll);
            View = new OpenUIView { name = "terminal-answer", Library = library, Components = components, AnimateEntries = true };
            View.AddToClassList("terminal-view");
            _scroll.Add(View);

            var footer = new VisualElement();
            footer.AddToClassList("terminal-footer");
            _footerLeft = Text("OpenUI Lang  →  native UI Toolkit  →  world-space panel", "terminal-footer__text");
            _footerRight = Text("", "terminal-footer__text");
            footer.Add(_footerLeft);
            footer.Add(new VisualElement { style = { flexGrow = 1 } });
            footer.Add(_footerRight);
            Add(footer);

            Add(new Scanlines());

            int blink = 0;
            schedule.Execute(() =>
            {
                blink++;
                _caret.style.opacity = blink % 2 == 0 ? 1f : 0f;
                if (_status.text == "STREAMING") _statusDot.style.opacity = blink % 2 == 0 ? 1f : 0.3f;
                else _statusDot.style.opacity = 1f;
            }).Every(420);
            schedule.Execute(FollowStep).Every(16);
            View.Content.RegisterCallback<GeometryChangedEvent>(_ => { if (_follow) _targetOffset = MaxOffset(); });
        }

        public OpenUIView View { get; }

        public string Prompt => _prompt.text;

        /// <summary>Keep the newest content in view while the answer streams.</summary>
        public bool FollowStream
        {
            get => _follow;
            set
            {
                _follow = value;
                if (value) _targetOffset = MaxOffset();
            }
        }

        public void SetStatus(string status, string footer = null)
        {
            _status.text = status;
            _statusDot.EnableInClassList("terminal-bar__dot--busy", status == "STREAMING" || status == "QUERY");
            if (footer != null) _footerRight.text = footer;
        }

        public void ResetScroll()
        {
            _targetOffset = 0f;
            _scroll.scrollOffset = Vector2.zero;
        }

        /// <summary>Scrolls smoothly to <paramref name="normalized"/> (0 top, 1 bottom).</summary>
        public void ScrollTo(float normalized)
        {
            _follow = false;
            _targetOffset = Mathf.Clamp01(normalized) * MaxOffset();
        }

        /// <summary>Types <paramref name="text"/> into the prompt line.</summary>
        public async Task TypePrompt(string text, float charsPerSecond, CancellationToken ct)
        {
            _prompt.text = string.Empty;
            if (charsPerSecond <= 0f)
            {
                _prompt.text = text;
                return;
            }
            float shown = 0f;
            while (shown < text.Length)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Yield();
                shown += charsPerSecond * Mathf.Max(Time.unscaledDeltaTime, 0.01f);
                _prompt.text = text.Substring(0, Mathf.Min(text.Length, Mathf.FloorToInt(shown)));
            }
            _prompt.text = text;
        }

        public void SetPrompt(string text) => _prompt.text = text ?? string.Empty;

        private float MaxOffset() => Mathf.Max(0f, View.layout.height - _scroll.contentViewport.layout.height + 24f);

        private void FollowStep()
        {
            var current = _scroll.scrollOffset.y;
            if (Mathf.Abs(current - _targetOffset) < 0.5f) return;
            _scroll.scrollOffset = new Vector2(0f, Mathf.Lerp(current, _targetOffset, 0.08f));
        }

        private static Label Text(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        /// <summary>Faint CRT scanlines over the whole screen.</summary>
        private sealed class Scanlines : VisualElement
        {
            public Scanlines()
            {
                pickingMode = PickingMode.Ignore;
                AddToClassList("terminal-scanlines");
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext ctx)
            {
                var r = contentRect;
                if (r.height <= 0f) return;
                var p = ctx.painter2D;
                p.strokeColor = new Color(0.6f, 1f, 1f, 0.035f);
                p.lineWidth = 1f;
                p.BeginPath();
                for (float y = 0f; y < r.height; y += 4f)
                {
                    p.MoveTo(new Vector2(0f, y));
                    p.LineTo(new Vector2(r.width, y));
                }
                p.Stroke();
            }
        }
    }
}
