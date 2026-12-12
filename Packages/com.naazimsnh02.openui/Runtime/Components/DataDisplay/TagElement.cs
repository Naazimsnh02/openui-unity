using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>A pill with optional icon and text; sizes sm/md/lg, variants neutral/info/success/warning/danger.</summary>
    public sealed class TagElement : VisualElement
    {
        public const string UssClassName = "oui-tag";

        private static readonly string[] Sizes = { "sm", "md", "lg" };
        private static readonly string[] Variants = { "neutral", "info", "success", "warning", "danger" };

        private readonly IconElement _icon = new IconElement();
        private readonly Label _text = ComponentKit.Label("oui-tag__text");
        private string _size;
        private string _variant;

        public TagElement()
        {
            AddToClassList(UssClassName);
            // Tags are also drawn by other groups (card titles), whose views may not load this sheet.
            ComponentKit.UseStyleSheet(this, "OpenUI/datadisplay");
            _icon.AddToClassList("oui-tag__icon");
            Add(_icon);
            Add(_text);
            Set("", null, null, "md", "neutral");
        }

        public string Text => _text.text;
        public string Size => _size;
        public string Variant => _variant;
        public IconElement Icon => _icon;

        public void Set(string text, string iconName, string iconCategory, string size, string variant)
        {
            if (_text.text != (text ?? "")) _text.text = text ?? "";
            _icon.Set(iconName, iconCategory);
            ComponentKit.Show(_icon, !string.IsNullOrEmpty(iconName));
            size = System.Array.IndexOf(Sizes, size) >= 0 ? size : "md";
            variant = System.Array.IndexOf(Variants, variant) >= 0 ? variant : "neutral";
            if (_size != size)
            {
                if (_size != null) RemoveFromClassList(UssClassName + "--" + _size);
                _size = size;
                AddToClassList(UssClassName + "--" + size);
            }
            if (_variant != variant)
            {
                if (_variant != null) RemoveFromClassList(UssClassName + "--" + _variant);
                _variant = variant;
                AddToClassList(UssClassName + "--" + variant);
            }
        }

        /// <summary>Draws a <c>Tag(text, icon?, size?, variant?)</c> element node, optionally forcing a size.</summary>
        public void Set(ElementNode tag, string forceSize = null)
        {
            if (tag == null)
            {
                Set("", null, null, forceSize ?? "md", "neutral");
                return;
            }
            var p = new UIToolkit.Props(tag.Props);
            var icon = p.Raw("icon") as ElementNode;
            Set(p.String("text", ""), ComponentKit.StringProp(icon, "name"), ComponentKit.StringProp(icon, "category"),
                forceSize ?? p.String("size", "md"), p.String("variant", "neutral"));
        }
    }
}
