using System.Collections.Generic;
using System.Text;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>Small helpers shared by the Cards, DataDisplay and Tables components.</summary>
    public static class ComponentKit
    {
        /// <summary>
        /// Makes a group stylesheet (e.g. "OpenUI/cards") apply to <paramref name="element"/>: once
        /// attached, the sheet is added to the enclosing <see cref="OpenUIView"/> (once per view), or to
        /// the element itself when it lives outside a view.
        /// </summary>
        public static void UseStyleSheet(VisualElement element, string resourcesPath)
        {
            element.RegisterCallback<AttachToPanelEvent, string>(OnAttach, resourcesPath);
        }

        private static void OnAttach(AttachToPanelEvent e, string path)
        {
            var element = (VisualElement)e.target;
            var host = element.GetFirstAncestorOfType<OpenUIView>() ?? element;
            OpenUITheme.AddStyleSheet(host, path);
        }

        public static Label Label(string className, VisualElement parent = null)
        {
            var label = new Label { enableRichText = false };
            // Without unity-label, base.uss's ".oui-view .unity-label { color }" does not apply, so the
            // label inherits its parent's color (tags, badges) unless our own class sets one.
            label.RemoveFromClassList(UnityEngine.UIElements.Label.ussClassName);
            label.AddToClassList(className);
            parent?.Add(label);
            return label;
        }

        public static VisualElement Box(string className, VisualElement parent = null)
        {
            var el = new VisualElement();
            el.AddToClassList(className);
            parent?.Add(el);
            return el;
        }

        public static void Show(VisualElement element, bool visible) =>
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>Sets text and hides the label when it is empty.</summary>
        public static void SetText(Label label, string text)
        {
            text ??= "";
            if (label.text != text) label.text = text;
            Show(label, text.Length > 0);
        }

        /// <summary>
        /// Inline markdown to plain text: drops <c>**</c>, <c>__</c>, <c>`</c> and single <c>*</c>/<c>_</c>
        /// emphasis markers and <c>[text](url)</c> link targets. Labels never parse rich text.
        /// </summary>
        public static string PlainText(string markdown)
        {
            if (string.IsNullOrEmpty(markdown)) return markdown ?? "";
            if (markdown.IndexOfAny(new[] { '*', '_', '`', '[' }) < 0) return markdown;
            var sb = new StringBuilder(markdown.Length);
            for (int i = 0; i < markdown.Length; i++)
            {
                char c = markdown[i];
                if (c == '`') continue;
                if (c == '*')
                {
                    // A free-standing or arithmetic asterisk ("5 * 3", "5*3") is text, not emphasis.
                    bool prevSpace = i == 0 || char.IsWhiteSpace(markdown[i - 1]);
                    bool nextSpace = i == markdown.Length - 1 || char.IsWhiteSpace(markdown[i + 1]);
                    bool between = i > 0 && i < markdown.Length - 1 && char.IsDigit(markdown[i - 1]) && char.IsDigit(markdown[i + 1]);
                    if (prevSpace && nextSpace || between) sb.Append(c);
                    continue;
                }
                if (c == '_')
                {
                    // Keep underscores inside words (snake_case).
                    bool inWord = i > 0 && i + 1 < markdown.Length && char.IsLetterOrDigit(markdown[i - 1]) && char.IsLetterOrDigit(markdown[i + 1]);
                    if (inWord) sb.Append(c);
                    continue;
                }
                if (c == '[')
                {
                    int close = markdown.IndexOf("](", i + 1, System.StringComparison.Ordinal);
                    int end = close < 0 ? -1 : markdown.IndexOf(')', close + 2);
                    if (close > i && end > close)
                    {
                        sb.Append(markdown, i + 1, close - i - 1);
                        i = end;
                        continue;
                    }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Named gap ("xs".."2xl") or pixels; null for the default.</summary>
        public static float? Gap(object value)
        {
            switch (value)
            {
                case double d when d >= 0: return (float)d;
                case string s:
                    s = s.Trim();
                    switch (s)
                    {
                        case "none": return 0;
                        case "xs": return 4;
                        case "s": return 8;
                        case "m": return 12;
                        case "l": return 18;
                        case "xl": return 24;
                        case "2xl": return 36;
                    }
                    if (s.EndsWith("px")) s = s.Substring(0, s.Length - 2);
                    return float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) && f >= 0
                        ? f
                        : (float?)null;
                default: return null;
            }
        }

        /// <summary>A string prop of an element node (e.g. an Icon's name), or null.</summary>
        public static string StringProp(ElementNode node, string name) =>
            node == null ? null : new Props(node.Props).String(name);

        /// <summary>A copy of <paramref name="node"/> with some props replaced (a parent's styling override).</summary>
        public static ElementNode WithProps(ElementNode node, params (string key, object value)[] overrides)
        {
            var props = new OuiObject();
            foreach (var kv in node.Props) props[kv.Key] = kv.Value;
            foreach (var (k, v) in overrides)
            {
                if (v == null) props.Remove(k);
                else props[k] = v;
            }
            return new ElementNode
            {
                TypeName = node.TypeName,
                StatementId = node.StatementId,
                ComponentId = node.ComponentId,
                Props = props,
                Partial = node.Partial,
                HasDynamicProps = node.HasDynamicProps,
            };
        }
    }

    /// <summary>
    /// A vertical (or horizontal) list of owned wrappers, one per value, each holding a slot container
    /// the reconciler owns. Wrappers get <see cref="GapClassName"/> after the first, so USS can space
    /// them (UI Toolkit has no <c>gap</c>). Values keep their wrapper by index, so appending while an
    /// answer streams never moves earlier children.
    /// </summary>
    public sealed class SlotList
    {
        public const string WrapperClassName = "oui-slot";
        public const string GapClassName = "oui-slot--gap";

        private readonly VisualElement _host;
        private readonly List<VisualElement> _slots = new List<VisualElement>();

        public SlotList(VisualElement host)
        {
            _host = host;
        }

        public int Count => _slots.Count;

        public VisualElement Wrapper(int index) => _slots[index].parent;

        /// <summary>Renders each value into its own slot; extra slots are cleared and removed.</summary>
        public void Render(RenderContext ctx, IReadOnlyList<object> values)
        {
            int n = values?.Count ?? 0;
            while (_slots.Count < n)
            {
                var wrapper = new VisualElement();
                wrapper.AddToClassList(WrapperClassName);
                wrapper.EnableInClassList(GapClassName, _slots.Count > 0);
                var slot = new VisualElement();
                wrapper.Add(slot);
                _host.Add(wrapper);
                _slots.Add(slot);
            }
            while (_slots.Count > n)
            {
                var last = _slots[_slots.Count - 1];
                ctx.ClearChildren(last);
                last.parent?.RemoveFromHierarchy();
                _slots.RemoveAt(_slots.Count - 1);
            }
            for (int i = 0; i < n; i++) ctx.RenderChildren(_slots[i], values[i]);
        }

        public void Clear(RenderContext ctx) => Render(ctx, null);
    }
}
