using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// <c>Callout(variant, title, description, visible?: $binding&lt;boolean&gt;)</c>: a banner with
    /// an accent bar. With a <c>visible</c> binding it shows only while the value is true and
    /// dismisses itself 3 s after it appears (fading out, then writing false to the binding).
    /// </summary>
    [OpenUIComponent("Callout")]
    public sealed class CalloutComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-callout";
        public const int AutoDismissMs = 3000;
        private const int FadeMs = 400;
        private static readonly string[] Variants = { "info", "warning", "error", "success", "neutral" };

        private Label _title;
        private MarkdownView _description;
        private RenderContext _ctx;
        private Props _props;
        private IVisualElementScheduledItem _fade;
        private IVisualElementScheduledItem _dismiss;
        private bool _armed;

        public Label Title => _title;
        public MarkdownView Description => _description;
        public bool IsShown => Root.style.display != DisplayStyle.None;

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/content");
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList(UssClassName + "__bar");
            var body = new VisualElement();
            body.AddToClassList(UssClassName + "__body");
            _title = LayoutUtil.PlainLabel(UssClassName + "__title");
            _description = new MarkdownView();
            _description.AddToClassList(UssClassName + "__description");
            LayoutUtil.WireLinks(_description, () => _ctx);
            body.Add(_title);
            body.Add(_description);
            root.Add(bar);
            root.Add(body);
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            _props = props;
            LayoutUtil.SetChoice(Root, UssClassName + "--", Variants, props.String("variant"), "info");
            LayoutUtil.SetText(_title, props.String("title"));
            _description.Streaming = ctx.IsStreaming;
            _description.Markdown = props.String("description") ?? "";
            LayoutUtil.Show(_description, !string.IsNullOrEmpty(_description.Markdown));

            var raw = props.Raw("visible");
            if (!(raw is StateBinding))
            {
                Disarm();
                Root.RemoveFromClassList(UssClassName + "--leaving");
                LayoutUtil.Show(Root, true);
                return;
            }
            var value = ctx.Field("visible", raw, "Callout").Value;
            bool visible = value is bool b ? b : value is string s && s == "true";
            LayoutUtil.Show(Root, visible);
            if (!visible)
            {
                Disarm();
                Root.RemoveFromClassList(UssClassName + "--leaving");
            }
            else if (!_armed && !ctx.IsStreaming)
            {
                Arm();
            }
        }

        private void Arm()
        {
            _armed = true;
            _fade = Root.schedule.Execute(() => Root.AddToClassList(UssClassName + "--leaving")).StartingIn(AutoDismissMs - FadeMs);
            _dismiss = Root.schedule.Execute(Dismiss).StartingIn(AutoDismissMs);
        }

        private void Disarm()
        {
            _armed = false;
            _fade?.Pause();
            _dismiss?.Pause();
            _fade = _dismiss = null;
        }

        /// <summary>Hides the callout now and writes false to its <c>visible</c> binding.</summary>
        public void Dismiss()
        {
            Disarm();
            var raw = _props.Raw("visible");
            if (raw is StateBinding && _ctx != null) _ctx.Field("visible", raw, "Callout").SetValue(false);
            LayoutUtil.Show(Root, false);
        }

        protected override void OnUnmount() => Disarm();
    }

    /// <summary><c>TextCallout(variant?, title?, description?)</c>: a quieter callout with plain text.</summary>
    [OpenUIComponent("TextCallout")]
    public sealed class TextCalloutComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-text-callout";
        private static readonly string[] Variants = { "neutral", "info", "warning", "success", "danger" };

        private Label _title;
        private Label _description;

        public Label Title => _title;
        public Label Description => _description;

        protected override VisualElement Create(RenderContext ctx)
        {
            var root = new VisualElement();
            root.AddToClassList(CalloutComponent.UssClassName);
            root.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/content");
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList(CalloutComponent.UssClassName + "__bar");
            var body = new VisualElement();
            body.AddToClassList(CalloutComponent.UssClassName + "__body");
            _title = LayoutUtil.PlainLabel(CalloutComponent.UssClassName + "__title");
            _description = LayoutUtil.PlainLabel(UssClassName + "__description");
            body.Add(_title);
            body.Add(_description);
            root.Add(bar);
            root.Add(body);
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            var variant = props.String("variant");
            if (System.Array.IndexOf(Variants, variant) < 0) variant = "neutral";
            // Shares the Callout palette; "danger" is Callout's "error".
            foreach (var v in new[] { "neutral", "info", "warning", "success", "error" })
                Root.EnableInClassList(CalloutComponent.UssClassName + "--" + v, v == (variant == "danger" ? "error" : variant));
            LayoutUtil.SetText(_title, props.String("title"));
            LayoutUtil.SetText(_description, props.String("description"));
        }
    }
}
