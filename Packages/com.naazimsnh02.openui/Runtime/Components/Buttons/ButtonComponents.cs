using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>Variant, type and size classes shared by Button and IconButton.</summary>
    internal static class ButtonStyle
    {
        public const string UssClassName = "oui-btn";
        public static readonly string[] Variants = { "primary", "secondary", "tertiary" };
        public static readonly string[] Sizes = { "extra-small", "small", "medium", "large" };

        public static void Apply(VisualElement el, Props props, string defaultVariant)
        {
            var variant = props.String("variant");
            if (variant == "ghost") variant = "tertiary";
            LayoutUtil.SetChoice(el, UssClassName + "--", Variants, variant, defaultVariant);
            LayoutUtil.SetChoice(el, UssClassName + "--size-", Sizes, props.String("size"), "medium");
            el.EnableInClassList(UssClassName + "--destructive", props.String("type") == "destructive");
        }
    }

    /// <summary>
    /// <c>Button(label, action?, variant?, type?, size?)</c>. A click runs the action with the
    /// label (no action: the label goes to the assistant). Disabled while the answer streams.
    /// </summary>
    [OpenUIComponent("Button")]
    public sealed class ButtonComponent : OpenUIComponent
    {
        private Button _button;
        private RenderContext _ctx;
        private Props _props;

        public Button Button => _button;

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            _button = new Button(Click) { enableRichText = false };
            _button.AddToClassList(ButtonStyle.UssClassName);
            OpenUITheme.AddStyleSheet(_button, "OpenUI/buttons");
            return _button;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            _props = props;
            var label = props.String("label") ?? "";
            if (_button.text != label) _button.text = label;
            ButtonStyle.Apply(_button, props, "primary");
            _button.SetEnabled(!ctx.IsStreaming);
        }

        /// <summary>
        /// Runs the button's action, as a click does. Inside a Form, a primary button that sends
        /// something validates the form first and stays put while a field is invalid.
        /// </summary>
        public void Click()
        {
            if (_ctx == null || _ctx.IsStreaming) return;
            var action = _props.Action("action");
            // react-ui validates for the literal "primary" (or no variant) only; an unknown variant
            // draws as primary but does not gate on the form. The session owns the rule.
            var variant = _props.String("variant");
            if (string.IsNullOrEmpty(variant)) variant = "primary";
            if (!_ctx.ValidateBeforeAction(action, variant)) return;
            _ctx.Trigger(_props.String("label") ?? "", action);
        }
    }

    /// <summary><c>Buttons(buttons: Button[], direction?)</c>: a wrapping row (or a column) of buttons.</summary>
    [OpenUIComponent("Buttons")]
    public sealed class ButtonsComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-buttons";

        private VisualElement _content;

        public VisualElement Content => _content;

        protected override VisualElement Create(RenderContext ctx)
        {
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/layout");
            OpenUITheme.AddStyleSheet(root, "OpenUI/buttons");
            _content = new VisualElement();
            _content.AddToClassList(LayoutUtil.FlexClass);
            _content.AddToClassList("oui-gap-m");
            root.Add(_content);
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            bool column = props.String("direction") == "column";
            _content.EnableInClassList(LayoutUtil.FlexClass + "--row", !column);
            _content.EnableInClassList(LayoutUtil.FlexClass + "--wrap", !column);
            _content.EnableInClassList(LayoutUtil.FlexClass + "--column", column);
            _content.EnableInClassList(LayoutUtil.FlexClass + "--align-start", column);
            Root.EnableInClassList(UssClassName + "--column", column);
            ctx.RenderChildren(_content, props.Raw("buttons"));
        }
    }

    /// <summary>
    /// <c>IconButton(name, icon: Icon, action?, variant?, size?, shape?)</c>: an icon-only button.
    /// The icon is rendered through the Icon component; <c>name</c> is the tooltip and action label.
    /// </summary>
    [OpenUIComponent("IconButton")]
    public sealed class IconButtonComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-icon-btn";
        private static readonly string[] Shapes = { "square", "circle" };

        private Button _button;
        private VisualElement _iconHost;
        private IconElement _fallback;
        private string _fallbackName;
        private RenderContext _ctx;
        private Props _props;

        public Button Button => _button;
        public VisualElement IconHost => _iconHost;

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            _button = new Button(Click);
            _button.AddToClassList(ButtonStyle.UssClassName);
            _button.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(_button, "OpenUI/buttons");
            _iconHost = new VisualElement { pickingMode = PickingMode.Ignore };
            _iconHost.AddToClassList(UssClassName + "__icon");
            _button.Add(_iconHost);
            return _button;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            _props = props;
            _button.tooltip = props.String("name") ?? "";
            ButtonStyle.Apply(_button, props, "secondary");
            LayoutUtil.SetChoice(_button, UssClassName + "--", Shapes, props.String("shape"), "square");
            _button.SetEnabled(!ctx.IsStreaming);

            var icon = props.Raw("icon");
            if (icon is string iconName)
            {
                // A bare icon name instead of Icon(...): draw it directly.
                ctx.ClearChildren(_iconHost);
                if (_fallback == null || _fallbackName != iconName)
                {
                    _fallback?.RemoveFromHierarchy();
                    _fallback = new IconElement(iconName);
                    _fallbackName = iconName;
                    _button.Add(_fallback);
                }
                LayoutUtil.Show(_iconHost, false);
            }
            else
            {
                _fallback?.RemoveFromHierarchy();
                _fallback = null;
                _fallbackName = null;
                LayoutUtil.Show(_iconHost, true);
                ctx.RenderChildren(_iconHost, icon);
            }
        }

        /// <summary>Runs the action with the button's name, as a click does.</summary>
        public void Click() => _ctx?.Trigger(_props.String("name") ?? "", _props.Action("action"));
    }
}
