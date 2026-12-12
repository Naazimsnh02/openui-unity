using System;
using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// One card inside a card block (or a standalone *Item). <see cref="Cell"/> is the layout cell the
    /// block sizes and spaces; <see cref="Card"/> is the visible card. Slots are containers the
    /// reconciler fills through <see cref="RenderContext.RenderChildren"/>; each holds only children.
    /// </summary>
    public abstract class CardShell
    {
        public readonly VisualElement Cell;
        public readonly VisualElement Card;
        private readonly IconElement _chevron;
        private Action _onClick;

        protected CardShell(string cardClass)
        {
            Cell = ComponentKit.Box("oui-card-cell");
            Card = ComponentKit.Box(cardClass, Cell);
            Card.AddToClassList("oui-item-card");
            Card.AddManipulator(new Clickable(() => _onClick?.Invoke()));
            Card.RegisterCallback<KeyDownEvent>(e =>
            {
                if (_onClick != null && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Space))
                {
                    _onClick();
                    e.StopPropagation();
                }
            });
            _chevron = new IconElement("chevron-right");
            _chevron.AddToClassList("oui-item-card__chevron");
        }

        /// <summary>Component name this shell draws (e.g. "OverviewCardItem").</summary>
        public abstract string ItemType { get; }

        public bool IsClickable => _onClick != null;

        /// <summary>Activates the card as a click would.</summary>
        public void Click() => _onClick?.Invoke();

        /// <summary>Adds the chevron that shows on clickable cards to <paramref name="parent"/>.</summary>
        protected IconElement Chevron(VisualElement parent)
        {
            parent.Add(_chevron);
            return _chevron;
        }

        public void Bind(ElementNode item, RenderContext ctx, Action onClick)
        {
            // react-ui: clickable only when there is an action and the answer is not streaming.
            if (ctx != null && ctx.IsStreaming) onClick = null;
            _onClick = onClick;
            Card.focusable = onClick != null;
            Card.EnableInClassList("oui-item-card--clickable", onClick != null);
            Apply(new Props(item?.Props), ctx);
            ComponentKit.Show(_chevron, onClick != null && ShowChevron);
        }

        protected virtual bool ShowChevron => true;

        protected abstract void Apply(Props props, RenderContext ctx);

        /// <summary>Disposes slot children and releases images.</summary>
        public abstract void Release(RenderContext ctx);

        /// <summary>A short label for the item (its title), used as the action's message.</summary>
        public static string TitleOf(ElementNode item)
        {
            if (item == null) return null;
            var p = new Props(item.Props);
            foreach (var key in new[] { "top", "header", "lhs", "body", "title" })
            {
                var v = p.Raw(key);
                if (v is string s && s.Length > 0) return ComponentKit.PlainText(s);
                if (v is ElementNode e)
                {
                    var ep = new Props(e.Props);
                    var t = ep.String("title") ?? ep.String("value") ?? ep.String("text") ?? ep.String("alt");
                    if (!string.IsNullOrEmpty(t)) return t;
                }
            }
            return null;
        }
    }

    internal sealed class OverviewShell : CardShell
    {
        private readonly VisualElement _top, _bottom;

        public OverviewShell() : base("oui-overview-card")
        {
            var row = ComponentKit.Box("oui-overview-card__top-row", Card);
            _top = ComponentKit.Box("oui-overview-card__top", row);
            Chevron(row);
            _bottom = ComponentKit.Box("oui-overview-card__bottom", Card);
        }

        public override string ItemType => "OverviewCardItem";

        protected override void Apply(Props props, RenderContext ctx)
        {
            ctx.RenderChildren(_top, props.Raw("top"));
            var bottom = props.Raw("bottom");
            ctx.RenderChildren(_bottom, bottom);
            ComponentKit.Show(_bottom, bottom != null);
        }

        public override void Release(RenderContext ctx)
        {
            ctx.ClearChildren(_top);
            ctx.ClearChildren(_bottom);
        }
    }

    internal sealed class SnippetShell : CardShell
    {
        private readonly VisualElement _lhs, _rhs;

        public SnippetShell() : base("oui-snippet-card")
        {
            _lhs = ComponentKit.Box("oui-snippet-card__lhs", Card);
            _rhs = ComponentKit.Box("oui-snippet-card__rhs", Card);
            Chevron(Card);
            _lhs.RegisterCallback<GeometryChangedEvent>(_ => FitLabelWords());
            Card.RegisterCallback<GeometryChangedEvent>(_ => FitLabelWords());
        }

        public override string ItemType => "SnippetCardItem";

        private bool _hasRhs;
        protected override bool ShowChevron => !_hasRhs;

        protected override void Apply(Props props, RenderContext ctx)
        {
            ctx.RenderChildren(_lhs, props.Raw("lhs"));
            var rhs = props.Raw("rhs");
            _hasRhs = rhs != null;
            ctx.RenderChildren(_rhs, rhs);
            ComponentKit.Show(_rhs, rhs != null);
            _lhs.schedule.Execute(FitLabelWords); // after styles resolve; streamed text can grow a longer word
        }

        internal const string ClipClass = "oui-snippet-card__label--clip";

        /// <summary>
        /// UI Toolkit breaks a word that is wider than its label ("transpond/er"), where CSS would not. Like react-ui,
        /// the value comes first: it keeps its natural width (up to 60% of the card). The label then wraps at word
        /// boundaries when its longest word fits beside the value (the label side gets that as its min-width);
        /// when it does not, the label falls back to react-ui's single line with an ellipsis instead of a broken word.
        /// </summary>
        internal void FitLabelWords()
        {
            if (_lhs.panel == null) return;
            var origin = _lhs.worldBound;
            float card = Card.contentRect.width;
            if (float.IsNaN(origin.x) || float.IsNaN(card) || card <= 0f) return;

            float value = 0f;
            if (_hasRhs)
            {
                foreach (var label in _rhs.Query<Label>().Build())
                {
                    if (string.IsNullOrEmpty(label.text) || label.resolvedStyle.display == DisplayStyle.None) continue;
                    var size = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    if (!float.IsNaN(size.x)) value = Mathf.Max(value, size.x + label.resolvedStyle.paddingLeft + label.resolvedStyle.paddingRight);
                }
                value = Mathf.Ceil(Mathf.Min(value + 1f + _rhs.resolvedStyle.paddingLeft + _rhs.resolvedStyle.paddingRight, card * 0.6f));
                value += _rhs.resolvedStyle.marginLeft;
            }
            float room = Mathf.Floor(card - value);

            float need = 0f;
            foreach (var label in _lhs.Query<Label>().Build())
            {
                if (string.IsNullOrEmpty(label.text) || label.resolvedStyle.display == DisplayStyle.None) continue;
                float word = LongestWordWidth(label);
                float left = label.worldBound.xMin - origin.xMin;
                if (word <= 0f || float.IsNaN(left)) continue;
                float labelNeed = Mathf.Ceil(left + word + label.resolvedStyle.paddingRight + 1f +
                                             _lhs.resolvedStyle.paddingRight + _lhs.resolvedStyle.borderRightWidth);
                bool clip = labelNeed > room;
                if (label.ClassListContains(ClipClass) != clip) label.EnableInClassList(ClipClass, clip);
                if (!clip) need = Mathf.Max(need, labelNeed);
            }
            SetPixels(_lhs.style.minWidth, v => _lhs.style.minWidth = v, need);
            if (_hasRhs) SetPixels(_rhs.style.maxWidth, v => _rhs.style.maxWidth = v, Mathf.Max(0f, Mathf.Floor(Mathf.Min(card * 0.6f, card - need - _rhs.resolvedStyle.marginLeft))));
        }

        private static void SetPixels(StyleLength current, Action<StyleLength> set, float px)
        {
            if (current.keyword == StyleKeyword.Undefined && current.value.unit == LengthUnit.Pixel &&
                Mathf.Abs(current.value.value - px) < 0.5f) return;
            set(px);
        }

        private static float LongestWordWidth(Label label)
        {
            float max = 0f;
            foreach (var word in label.text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                var size = label.MeasureTextSize(word, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                if (!float.IsNaN(size.x)) max = Mathf.Max(max, size.x);
            }
            return max;
        }

        public override void Release(RenderContext ctx)
        {
            ctx.ClearChildren(_lhs);
            ctx.ClearChildren(_rhs);
        }
    }

    internal sealed class CompositeShell : CardShell
    {
        private readonly VisualElement _header, _bodyHost, _footer, _price, _button;
        private readonly SlotList _body;
        private readonly List<object> _bodyValues = new List<object>();

        public CompositeShell() : base("oui-composite-card")
        {
            _header = ComponentKit.Box("oui-composite-card__header", Card);
            _bodyHost = ComponentKit.Box("oui-composite-card__body", Card);
            _body = new SlotList(_bodyHost);
            _footer = ComponentKit.Box("oui-composite-card__footer", Card);
            _price = ComponentKit.Box("oui-composite-card__price", _footer);
            _button = ComponentKit.Box("oui-composite-card__button", _footer);
        }

        public override string ItemType => "CompositeCardItem";
        protected override bool ShowChevron => false;

        /// <summary>Composite cards keep body text, lists, tags and buttons compact (as react-ui does).</summary>
        internal static object Compact(object value, bool body)
        {
            if (!(value is ElementNode node)) return value;
            switch (node.TypeName)
            {
                case "Text":
                case "BoldText":
                    return body ? ComponentKit.WithProps(node, ("size", "xs")) : node;
                case "ListBlock": return ComponentKit.WithProps(node, ("size", "small"));
                case "EntityList": return ComponentKit.WithProps(node, ("size", "small"), ("header", null), ("footer", null));
                case "TagBlock": return ComponentKit.WithProps(node, ("size", "sm"));
                case "Button": return ComponentKit.WithProps(node, ("size", "small"));
                default: return node;
            }
        }

        protected override void Apply(Props props, RenderContext ctx)
        {
            var header = props.Raw("header");
            ctx.RenderChildren(_header, header);
            ComponentKit.Show(_header, header != null);

            _bodyValues.Clear();
            foreach (var v in props.List("body"))
                if (v != null) _bodyValues.Add(Compact(v, true));
            _body.Render(ctx, _bodyValues);
            ComponentKit.Show(_bodyHost, _bodyValues.Count > 0);

            var footer = props.Object("footer");
            var price = footer != null ? Compact(footer["price"], false) : null;
            var button = footer != null ? Compact(footer["button"], false) : null;
            ctx.RenderChildren(_price, price);
            ctx.RenderChildren(_button, button);
            ComponentKit.Show(_price, price != null);
            ComponentKit.Show(_button, button != null);
            _button.EnableInClassList("oui-composite-card__button--gap", price != null);
            ComponentKit.Show(_footer, price != null || button != null);
        }

        public override void Release(RenderContext ctx)
        {
            ctx.ClearChildren(_header);
            _body.Clear(ctx);
            ctx.ClearChildren(_price);
            ctx.ClearChildren(_button);
        }
    }

    /// <summary>Background photo with a darkening overlay, shared by context and visual cards.</summary>
    internal sealed class CardBackground
    {
        public readonly Image Image;
        public readonly VisualElement Overlay;
        private string _src;

        public CardBackground(VisualElement card)
        {
            Image = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            Image.AddToClassList("oui-card-bg");
            Overlay = ComponentKit.Box("oui-card-bg__overlay");
            Overlay.pickingMode = PickingMode.Ignore;
            card.Insert(0, Overlay);
            card.Insert(0, Image);
        }

        public bool HasImage => _src != null;

        public void Set(string src, string alt, bool streaming = false)
        {
            CardImage.Bind(Image, ref _src, ImageLoader.IsAllowedUrl(src, ImageLoader.Shared.AllowInsecureHttp) ? src : null, streaming);
            Image.tooltip = alt ?? "";
            ComponentKit.Show(Image, _src != null);
            ComponentKit.Show(Overlay, _src != null);
        }

        public void Release() => CardImage.Release(Image, ref _src);
    }

    internal sealed class ContextShell : CardShell
    {
        private readonly CardBackground _bg;
        private readonly Label _title;
        private readonly MarkdownView _body;
        private readonly TagElement _tag;

        public ContextShell() : base("oui-context-card")
        {
            _bg = new CardBackground(Card);
            var vertical = ComponentKit.Box("oui-context-card__vertical", Card);
            var top = ComponentKit.Box("oui-context-card__top", vertical);
            _title = ComponentKit.Label("oui-context-card__title", top);
            _tag = new TagElement();
            _tag.AddToClassList("oui-context-card__tag");
            top.Add(_tag);
            Chevron(top);
            // react-ui renders the body as inline markdown.
            _body = new MarkdownView { AnimateNewBlocks = false };
            _body.AddToClassList("oui-context-card__body");
            vertical.Add(_body);
        }

        public override string ItemType => "ContextCardItem";

        public TagElement Tag => _tag;
        public MarkdownView Body => _body;

        protected override void Apply(Props props, RenderContext ctx)
        {
            var title = props.Raw("title");
            var tagNode = title as ElementNode;
            ComponentKit.SetText(_title, tagNode == null ? ComponentKit.PlainText(props.String("title", "")) : null);
            ComponentKit.Show(_tag, tagNode != null);
            if (tagNode != null) _tag.Set(tagNode, "sm");
            var body = props.String("body");
            _body.Streaming = ctx.IsStreaming;
            _body.Markdown = body ?? "";
            ComponentKit.Show(_body, !string.IsNullOrEmpty(body));

            _bg.Set(props.String("bgImageSrc"), props.String("bgImageAlt"), ctx.IsStreaming);
            Card.EnableInClassList("oui-context-card--image", _bg.HasImage);
            Card.EnableInClassList("oui-context-card--gray", !_bg.HasImage && props.String("bgColor") == "gray");
        }

        public override void Release(RenderContext ctx) => _bg.Release();
    }

    internal sealed class VisualShell : CardShell
    {
        private readonly CardBackground _bg;
        private readonly TagElement _tag;
        private readonly VisualElement _bottom, _body;

        public VisualShell() : base("oui-visual-card")
        {
            _bg = new CardBackground(Card);
            var top = ComponentKit.Box("oui-visual-card__top", Card);
            _tag = new TagElement();
            _tag.AddToClassList("oui-visual-card__tag");
            top.Add(_tag);
            ComponentKit.Box("oui-visual-card__spacer", top);
            Chevron(top).AddToClassList("oui-visual-card__chevron");
            _bottom = ComponentKit.Box("oui-visual-card__bottom", Card);
            _body = ComponentKit.Box("oui-visual-card__body", _bottom);
        }

        public override string ItemType => "VisualCardItem";

        protected override void Apply(Props props, RenderContext ctx)
        {
            var tag = props.Raw("tag") as ElementNode;
            ComponentKit.Show(_tag, tag != null);
            if (tag != null) _tag.Set(tag, "sm");
            var body = props.Raw("body");
            ctx.RenderChildren(_body, body);
            ComponentKit.Show(_bottom, body != null);
            _bg.Set(props.String("bgImageSrc"), props.String("bgImageAlt"), ctx.IsStreaming);
        }

        public override void Release(RenderContext ctx)
        {
            ctx.ClearChildren(_body);
            _bg.Release();
        }
    }

    /// <summary>Draws an item of an unexpected type as-is, so a block degrades instead of dropping it.</summary>
    internal sealed class GenericShell : CardShell
    {
        private readonly VisualElement _slot;
        private readonly string _type;

        public GenericShell(string type) : base("oui-generic-card")
        {
            _type = type;
            _slot = ComponentKit.Box("oui-generic-card__slot", Card);
        }

        public override string ItemType => _type;
        protected override bool ShowChevron => false;

        private ElementNode _node;
        public void SetNode(ElementNode node) => _node = node;

        protected override void Apply(Props props, RenderContext ctx) => ctx.RenderChildren(_slot, _node);

        public override void Release(RenderContext ctx) => ctx.ClearChildren(_slot);
    }
}
