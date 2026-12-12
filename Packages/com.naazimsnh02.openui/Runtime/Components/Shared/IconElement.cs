using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// A Lucide icon by kebab-case name (e.g. "circle-dollar-sign"), drawn from the bundled icon font
    /// (<see cref="LucideIcons"/>). Shared by every component that shows an icon. The glyph inherits
    /// the parent's color and font size, so set <c>font-size</c> on <c>.oui-icon</c> (or an ancestor)
    /// to size it. Unknown names show the <see cref="Category"/> fallback, else "circle-dot".
    /// </summary>
    public class IconElement : VisualElement
    {
        public const string UssClassName = "oui-icon";
        public const string GlyphUssClassName = "oui-icon__glyph";
        public const string FallbackUssClassName = "oui-icon--fallback";

        private readonly Label _glyph = new Label();
        private string _iconName;
        private string _category;

        public IconElement(string name = null)
        {
            AddToClassList(UssClassName);
            pickingMode = PickingMode.Ignore;
            style.flexShrink = 0;
            style.alignItems = Align.Center;
            style.justifyContent = Justify.Center;

            _glyph.pickingMode = PickingMode.Ignore;
            _glyph.enableRichText = false;
            _glyph.RemoveFromClassList(Label.ussClassName); // inherit the parent's color
            _glyph.AddToClassList(GlyphUssClassName);
            _glyph.style.marginLeft = 0;
            _glyph.style.marginRight = 0;
            _glyph.style.marginTop = 0;
            _glyph.style.marginBottom = 0;
            _glyph.style.paddingLeft = 0;
            _glyph.style.paddingRight = 0;
            _glyph.style.paddingTop = 0;
            _glyph.style.paddingBottom = 0;
            _glyph.style.unityTextAlign = UnityEngine.TextAnchor.MiddleCenter;
            _glyph.style.unityFontStyleAndWeight = UnityEngine.FontStyle.Normal;
            LucideIcons.ApplyFont(_glyph);
            Add(_glyph);
            IconName = name;
        }

        /// <summary>Lucide icon name; unknown names show a fallback glyph.</summary>
        public string IconName
        {
            get => _iconName;
            set
            {
                if (_iconName == value) return;
                _iconName = value;
                Refresh();
            }
        }

        /// <summary>Optional icon category (e.g. "finance") picking a topical fallback for unknown names.</summary>
        public string Category
        {
            get => _category;
            set
            {
                if (_category == value) return;
                _category = value;
                Refresh();
            }
        }

        /// <summary>True when the name did not resolve and a fallback glyph is shown.</summary>
        public bool IsFallback { get; private set; }

        /// <summary>The text drawn with the icon font (one codepoint), empty for no icon.</summary>
        public string Glyph => _glyph.text;

        /// <summary>Sets name and category in one step.</summary>
        public void Set(string name, string category)
        {
            if (_iconName == name && _category == category) return;
            _iconName = name;
            _category = category;
            Refresh();
        }

        private void Refresh()
        {
            _glyph.text = ResolveGlyph(_iconName) ?? "";
            IsFallback = !string.IsNullOrEmpty(_iconName) && LucideIcons.GlyphFor(_iconName) == null;
            EnableInClassList(FallbackUssClassName, IsFallback);
        }

        /// <summary>Maps a Lucide name to its glyph; unknown names map to the category fallback.</summary>
        protected virtual string ResolveGlyph(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            return LucideIcons.GlyphFor(name) ?? LucideIcons.FallbackGlyph(_category);
        }
    }
}
