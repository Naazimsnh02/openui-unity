using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>Small builders shared by the form components. All glyphs are plain elements styled in forms.uss.</summary>
    internal static class FormUi
    {
        public const string StyleSheet = "OpenUI/forms";

        /// <summary>A Label for model text: rich text off, so "&lt;b&gt;" in an answer shows as typed.</summary>
        public static Label Text(string className, string text = "")
        {
            var label = new Label(text) { enableRichText = false };
            label.AddToClassList(className);
            return label;
        }

        /// <summary>Sets text only when it changed (no layout churn while streaming).</summary>
        public static void SetText(Label label, string text)
        {
            text ??= "";
            if (label.text != text) label.text = text;
        }

        public static void Show(VisualElement el, bool visible)
        {
            var d = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (el.style.display != d) el.style.display = d;
        }

        /// <summary>A chevron made of two rotated borders; <c>direction</c> is down, up, left or right.</summary>
        public static VisualElement Chevron(string direction = "down")
        {
            var c = new VisualElement { pickingMode = PickingMode.Ignore };
            c.AddToClassList("oui-chevron");
            c.AddToClassList("oui-chevron--" + direction);
            return c;
        }

        /// <summary>A check mark (a rotated L), colored by the parent's USS.</summary>
        public static VisualElement CheckMark()
        {
            var c = new VisualElement { pickingMode = PickingMode.Ignore };
            c.AddToClassList("oui-checkmark");
            return c;
        }

        /// <summary>A round "!" badge for error messages.</summary>
        public static VisualElement AlertGlyph()
        {
            var badge = new VisualElement { pickingMode = PickingMode.Ignore };
            badge.AddToClassList("oui-alert-glyph");
            var mark = new Label("!") { enableRichText = false, pickingMode = PickingMode.Ignore };
            mark.AddToClassList("oui-alert-glyph__mark");
            badge.Add(mark);
            return badge;
        }

        /// <summary>A small calendar icon built from boxes.</summary>
        public static VisualElement CalendarGlyph()
        {
            var cal = new VisualElement { pickingMode = PickingMode.Ignore };
            cal.AddToClassList("oui-calendar-glyph");
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("oui-calendar-glyph__bar");
            cal.Add(bar);
            return cal;
        }

        /// <summary>The elements of an items prop with a given component type (other entries are skipped).</summary>
        public static List<ElementNode> Items(Props props, string name, string typeName)
        {
            var result = new List<ElementNode>();
            foreach (var e in props.Elements(name))
                if (e != null && (typeName == null || e.TypeName == typeName)) result.Add(e);
            return result;
        }

        /// <summary>Selection values from a stored value or default: a string, or a list of strings.</summary>
        public static List<string> Strings(object value, bool single)
        {
            var result = new List<string>();
            switch (value)
            {
                case string s:
                    if (s.Length > 0) result.Add(s);
                    break;
                case OuiList list:
                    foreach (var v in list)
                    {
                        if (!(v is string s2)) continue;
                        if (single)
                        {
                            if (s2.Length > 0) result.Add(s2);
                            break;
                        }
                        result.Add(s2);
                    }
                    break;
            }
            return result;
        }

        /// <summary>Numbers from a list (or a single number).</summary>
        public static List<double> Numbers(object value)
        {
            var result = new List<double>();
            if (value is OuiList list)
            {
                foreach (var v in list)
                    if (TryNumber(v, out var d)) result.Add(d);
            }
            else if (TryNumber(value, out var single)) result.Add(single);
            return result;
        }

        public static bool TryNumber(object v, out double d)
        {
            switch (v)
            {
                case double x: d = x; return !double.IsNaN(x);
                case float f: d = f; return !float.IsNaN(f);
                case int i: d = i; return true;
                case long l: d = l; return true;
                default: d = 0; return false;
            }
        }
    }
}
