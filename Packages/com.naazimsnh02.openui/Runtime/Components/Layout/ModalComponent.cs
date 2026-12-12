using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// <c>Modal(title, open?: $binding&lt;boolean&gt;, children, size?)</c>: a dialog on an overlay
    /// above the whole view. Open while <c>open</c> is true; the close button, Escape and a backdrop
    /// click write <c>false</c> back to the binding. Children mount only while it is open.
    /// In the answer's flow the component itself takes no space.
    /// </summary>
    [OpenUIComponent("Modal")]
    public sealed class ModalComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-modal";
        public const string HeaderUssClassName = UssClassName + "__header";
        public const string TitleUssClassName = UssClassName + "__title";
        public const string CloseUssClassName = UssClassName + "__close";
        public const string BodyUssClassName = UssClassName + "__body";

        private static readonly string[] Sizes = { "sm", "md", "lg" };

        private Overlay _overlay;
        private Label _title;
        private ScrollView _scroll;
        private VisualElement _body;
        private RenderContext _ctx;
        private Props _props;
        private bool _locallyClosed;
        private object _lastOpenValue;

        public bool IsOpen => _overlay != null && _overlay.IsOpen;

        /// <summary>The overlay root (backdrop) and the dialog panel.</summary>
        public VisualElement OverlayElement => _overlay?.Root;
        public VisualElement Body => _body;
        public Label Title => _title;

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            var anchor = new VisualElement { pickingMode = PickingMode.Ignore };
            anchor.AddToClassList(UssClassName + "-anchor");
            OpenUITheme.AddStyleSheet(anchor, "OpenUI/layout");

            _overlay = new Overlay(anchor, "OpenUI/layout");
            _overlay.Root.AddToClassList(UssClassName + "__overlay");
            var panel = _overlay.Panel;
            panel.AddToClassList(UssClassName);

            var header = new VisualElement();
            header.AddToClassList(HeaderUssClassName);
            _title = LayoutUtil.PlainLabel(TitleUssClassName);
            var close = new Button(Close) { text = "×", tooltip = "Close" };
            close.AddToClassList(CloseUssClassName);
            header.Add(_title);
            header.Add(close);
            panel.Add(header);

            _scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _scroll.AddToClassList(BodyUssClassName);
            _body = new VisualElement();
            _body.AddToClassList(LayoutUtil.FlexClass);
            _body.AddToClassList(LayoutUtil.FlexClass + "--column");
            _body.AddToClassList("oui-gap-m");
            _scroll.Add(_body);
            panel.Add(_scroll);

            _overlay.Dismissed += Close;
            return anchor;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            _props = props;
            _title.text = props.String("title") ?? "";
            var size = props.String("size");
            if (System.Array.IndexOf(Sizes, size) < 0) size = "md";
            foreach (var s in Sizes) _overlay.Panel.EnableInClassList(UssClassName + "--" + s, s == size);

            bool open = ReadOpen(props, ctx);
            _overlay.SetOpen(open);
            if (open) ctx.RenderChildren(_body, props.Raw("children"));
            else ctx.ClearChildren(_body);
        }

        private bool ReadOpen(Props props, RenderContext ctx)
        {
            var raw = props.Raw("open");
            if (raw is StateBinding)
            {
                var value = ctx.Field("open", raw, "Modal").Value;
                return value is bool b ? b : value is string s && s == "true";
            }
            // A literal value (as react-ui: absent means closed): open unless the user dismissed it.
            if (!RendersSame.Check(raw, _lastOpenValue)) _locallyClosed = false;
            _lastOpenValue = raw;
            bool literal = props.Bool("open", false);
            return literal && !_locallyClosed;
        }

        /// <summary>Closes the dialog: writes false to the open binding, or hides a literal-open modal.</summary>
        public void Close()
        {
            if (_ctx == null) return;
            var raw = _props.Raw("open");
            if (raw is StateBinding)
            {
                _ctx.Field("open", raw, "Modal").SetValue(false);
            }
            else
            {
                _locallyClosed = true;
            }
            // Close right away; the state change re-renders with the same result.
            _overlay.SetOpen(false);
            _ctx.ClearChildren(_body);
        }

        protected override void OnUnmount() => _overlay?.Destroy();
    }
}
