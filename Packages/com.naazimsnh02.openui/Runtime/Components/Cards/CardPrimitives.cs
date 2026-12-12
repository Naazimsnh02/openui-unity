using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    internal static class CardStyles
    {
        public const string Path = "OpenUI/cards";

        public static T Use<T>(T root) where T : VisualElement
        {
            ComponentKit.UseStyleSheet(root, Path);
            return root;
        }

        public static void SwapClass(VisualElement el, ref string current, string prefix, string value)
        {
            if (current == value) return;
            if (current != null) el.RemoveFromClassList(prefix + current);
            current = value;
            if (value != null) el.AddToClassList(prefix + value);
        }
    }

    /// <summary>
    /// react-ui's TextBlockView: a primary line and an optional secondary line. Type sizes follow
    /// react-ui (xs 14, sm/md 16, lg 18 px primary; 14/16 px secondary) and map onto the
    /// <c>--oui-font-size-*</c> tokens through the <c>oui-t-*</c> classes.
    /// </summary>
    public sealed class TextBlockElement : VisualElement
    {
        public const string UssClassName = "oui-tb";

        public readonly Label Primary = ComponentKit.Label("oui-tb__primary");
        public readonly Label Secondary = ComponentKit.Label("oui-tb__secondary");
        private string _primarySize, _secondarySize, _tone;

        public TextBlockElement()
        {
            AddToClassList(UssClassName);
            Add(Primary);
            Add(Secondary);
        }

        /// <param name="size">xs | sm | md | lg.</param>
        /// <param name="tone">null, "positive" or "negative" (metric subtext coloring).</param>
        public void Set(string primary, string secondary, bool bold, string size, bool number, string tone = null,
            string primarySizeOverride = null)
        {
            Primary.text = ComponentKit.PlainText(primary ?? "");
            ComponentKit.SetText(Secondary, ComponentKit.PlainText(secondary ?? ""));
            string p = primarySizeOverride ?? (size == "xs" ? "14" : size == "lg" ? "18" : "16");
            string s = size == "md" || size == "lg" ? "16" : "14";
            CardStyles.SwapClass(Primary, ref _primarySize, "oui-t-", p);
            CardStyles.SwapClass(Secondary, ref _secondarySize, "oui-t-", s);
            Primary.EnableInClassList("oui-t-bold", bold);
            EnableInClassList("oui-tb--number", number);
            CardStyles.SwapClass(Secondary, ref _tone, "oui-tb__secondary--", tone);
        }

        /// <summary>react-ui's metric tone: subtext starting with + is positive, - is negative.</summary>
        public static string MetricTone(string subtextVariant, string subtext)
        {
            if (subtextVariant != "metric" || string.IsNullOrEmpty(subtext)) return null;
            if (subtext.StartsWith("+")) return "positive";
            if (subtext.StartsWith("-") || subtext.StartsWith("−")) return "negative";
            return null;
        }
    }

    /// <summary><c>Text(...)</c> and <c>BoldText(...)</c>: one line with optional subtext.</summary>
    public sealed class TextComponent : OpenUIComponent
    {
        private readonly bool _bold;
        private TextBlockElement _block;

        public TextComponent(bool bold)
        {
            _bold = bold;
        }

        public TextBlockElement Block => _block;

        protected override VisualElement Create(RenderContext ctx)
        {
            _block = CardStyles.Use(new TextBlockElement());
            _block.AddToClassList(_bold ? "oui-bold-text" : "oui-text-line");
            return _block;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            var subtext = props.String("subtext");
            var size = props.String("size", "sm");
            if (size != "xs" && size != "sm" && size != "md" && size != "lg") size = "sm";
            _block.Set(props.String("value", ""), subtext, _bold, size, props.String("variant") == "number",
                TextBlockElement.MetricTone(props.String("subtextVariant", "text"), subtext));
        }
    }

    /// <summary>An icon badge: sizes xs/s/m/l/xl, variants neutral/info/success/warning/danger/inverted/filled/soft.</summary>
    public sealed class IconTagElement : VisualElement
    {
        public readonly IconElement Icon = new IconElement();
        private string _size, _variant;

        public IconTagElement()
        {
            AddToClassList("oui-icon-tag");
            Add(Icon);
        }

        public void Set(string name, string category, string size, string variant)
        {
            Icon.Set(name, category);
            switch (size)
            {
                case "sm": size = "s"; break;
                case "md": size = "m"; break;
                case "lg": size = "l"; break;
                case "xs": case "s": case "m": case "l": case "xl": break;
                default: size = "l"; break;
            }
            switch (variant)
            {
                case "neutral": case "info": case "success": case "warning": case "danger":
                case "inverted": case "filled": case "soft": break;
                default: variant = "neutral"; break;
            }
            CardStyles.SwapClass(this, ref _size, "oui-icon-tag--", size);
            CardStyles.SwapClass(this, ref _variant, "oui-icon-tag--v-", variant);
        }
    }

    /// <summary><c>IconText(icon, iconVariant?, iconSize?, title, subtitle?, bold?, layout?)</c>.</summary>
    public sealed class IconTextComponent : OpenUIComponent
    {
        private VisualElement _root;
        private IconTagElement _tag;
        private TextBlockElement _text;

        public IconTagElement IconTag => _tag;

        protected override VisualElement Create(RenderContext ctx)
        {
            _root = CardStyles.Use(ComponentKit.Box("oui-icon-text"));
            _tag = new IconTagElement();
            _root.Add(_tag);
            _text = new TextBlockElement();
            _text.AddToClassList("oui-icon-text__content");
            _root.Add(_text);
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            var icon = props.Raw("icon") as ElementNode;
            var name = ComponentKit.StringProp(icon, "name");
            _tag.Set(name, ComponentKit.StringProp(icon, "category"), props.String("iconSize", "l"), props.String("iconVariant", "neutral"));
            ComponentKit.Show(_tag, !string.IsNullOrEmpty(name));
            bool vertical = props.String("layout", "horizontal") == "vertical";
            _root.EnableInClassList("oui-icon-text--vertical", vertical);
            bool bold = props.Bool("bold");
            _text.Set(props.String("title", ""), props.String("subtitle"), bold || !vertical, vertical ? "sm" : "xs", false,
                null, vertical ? null : "14");
        }
    }

    /// <summary><c>ImageText(src, alt?, title, subtitle?, bold?, layout?, imageSize?)</c>.</summary>
    public sealed class ImageTextComponent : OpenUIComponent
    {
        private VisualElement _root, _frame;
        private Image _image;
        private TextBlockElement _text;
        private string _src;

        protected override VisualElement Create(RenderContext ctx)
        {
            _root = CardStyles.Use(ComponentKit.Box("oui-image-text"));
            _frame = ComponentKit.Box("oui-image-text__frame", _root);
            _image = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            _image.AddToClassList("oui-image-text__image");
            _frame.Add(_image);
            _text = new TextBlockElement();
            _text.AddToClassList("oui-image-text__content");
            _root.Add(_text);
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            bool vertical = props.String("layout", "horizontal") == "vertical";
            _root.EnableInClassList("oui-image-text--vertical", vertical);
            var size = props.Number("imageSize");
            float px = size.HasValue && size.Value > 0 ? Mathf.Clamp((float)size.Value, 16f, 256f) : 40f;
            _frame.style.width = px;
            _frame.style.height = px;
            _image.tooltip = props.String("alt", props.String("title", ""));
            CardImage.Bind(_image, ref _src, props.String("src"), ctx.IsStreaming);
            _text.Set(props.String("title", ""), props.String("subtitle"), props.Bool("bold") || !vertical, vertical ? "sm" : "xs", false,
                null, vertical ? null : "14");
        }

        protected override void OnUnmount() => CardImage.Release(_image, ref _src);
    }

    /// <summary><c>ImageTextLarge(src, alt?, title, subtitle?, bold?)</c>: banner image over a bold title.</summary>
    public sealed class ImageTextLargeComponent : OpenUIComponent
    {
        private VisualElement _root;
        private Image _image;
        private TextBlockElement _text;
        private string _src;

        protected override VisualElement Create(RenderContext ctx)
        {
            _root = CardStyles.Use(ComponentKit.Box("oui-image-text-large"));
            var frame = ComponentKit.Box("oui-image-text-large__frame", _root);
            _image = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            _image.AddToClassList("oui-image-text-large__image");
            frame.Add(_image);
            _text = new TextBlockElement();
            _root.Add(_text);
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _image.tooltip = props.String("alt", props.String("title", ""));
            CardImage.Bind(_image, ref _src, props.String("src"), ctx.IsStreaming);
            _text.Set(props.String("title", ""), props.String("subtitle"), props.Bool("bold", true), "sm", false);
        }

        protected override void OnUnmount() => CardImage.Release(_image, ref _src);
    }

    internal static class CardImage
    {
        /// <summary>Binds through <see cref="ImageLoader"/> only when the URL changed (streaming re-runs Update).</summary>
        /// <param name="streaming">While the answer streams the URL may still be growing: show the
        /// placeholder and bind once the stream completes, instead of downloading every prefix.</param>
        public static void Bind(Image image, ref string current, string url, bool streaming = false)
        {
            url = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
            if (url == current) return;
            if (url == null || streaming)
            {
                // Cancels a load in flight for the previous URL; current stays null so the
                // post-stream update binds the final URL.
                Release(image, ref current);
                if (url != null) image.AddToClassList(ImageLoader.LoadingClassName);
                return;
            }
            current = url;
            ImageLoader.Shared.Bind(image, url);
        }

        /// <summary>Unbinds the element from the loader (a late response is then ignored) and drops the texture.</summary>
        public static void Release(Image image, ref string current)
        {
            if (image == null) return;
            ImageLoader.Shared.Release(image);
            current = null;
        }
    }

    /// <summary>
    /// <c>MetricIndicatorInline(value, subtext?, trend?)</c> and
    /// <c>MetricIndicatorWithStrikethrough(value, subtext?, previousValue?, trend?)</c>.
    /// </summary>
    public sealed class MetricIndicatorComponent : OpenUIComponent
    {
        private readonly bool _inline;
        private VisualElement _root, _previous;
        private Label _value, _previousLabel, _trend, _inlineSubtext, _subtext;

        public MetricIndicatorComponent(bool inline)
        {
            _inline = inline;
        }

        public Label Value => _value;
        public Label Trend => _trend;
        public Label PreviousValue => _previousLabel;

        protected override VisualElement Create(RenderContext ctx)
        {
            _root = CardStyles.Use(ComponentKit.Box("oui-metric"));
            _root.AddToClassList(_inline ? "oui-metric--inline" : "oui-metric--strikethrough");
            var row = ComponentKit.Box("oui-metric__row", _root);
            _value = ComponentKit.Label("oui-metric__value", row);
            _previous = ComponentKit.Box("oui-metric__previous", row);
            _previousLabel = ComponentKit.Label("oui-metric__previous-text", _previous);
            ComponentKit.Box("oui-metric__strike", _previous).pickingMode = PickingMode.Ignore;
            _trend = ComponentKit.Label("oui-metric__trend", row);
            _inlineSubtext = ComponentKit.Label("oui-metric__subtext", row);
            _subtext = ComponentKit.Label("oui-metric__subtext", _root);
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _value.text = props.String("value", "");
            var previous = _inline ? null : props.String("previousValue");
            ComponentKit.SetText(_previousLabel, previous);
            ComponentKit.Show(_previous, !string.IsNullOrEmpty(previous));

            var trend = props.Object("trend");
            string trendText = null;
            bool up = false;
            if (trend != null)
            {
                var t = new Props(trend);
                var v = t.String("value");
                if (!string.IsNullOrEmpty(v))
                {
                    up = t.String("direction") == "up";
                    trendText = (up ? "+" : "-") + v.TrimStart('-', '+') + "%";
                }
            }
            ComponentKit.SetText(_trend, trendText);
            _trend.EnableInClassList("oui-metric__trend--up", up);
            _trend.EnableInClassList("oui-metric__trend--down", !up);

            var subtext = props.String("subtext");
            ComponentKit.SetText(_inlineSubtext, _inline ? subtext : null);
            ComponentKit.SetText(_subtext, _inline ? null : subtext);
        }
    }
}
