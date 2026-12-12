using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenUI.Lang;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Typed read access to a component's evaluated props. Every accessor is forgiving: while an
    /// answer streams a prop may be missing, null or still the wrong type, so accessors return a
    /// fallback instead of throwing.
    /// </summary>
    public readonly struct Props
    {
        private static readonly IReadOnlyList<object> EmptyList = System.Array.Empty<object>();
        private static readonly IReadOnlyList<ElementNode> EmptyElements = System.Array.Empty<ElementNode>();

        private readonly OuiObject _values;

        public Props(OuiObject values)
        {
            _values = values ?? new OuiObject();
        }

        /// <summary>The underlying ordered prop map.</summary>
        public OuiObject Values => _values ?? new OuiObject();


        public bool Has(string name) => _values != null && _values.ContainsKey(name);

        /// <summary>The value as evaluated: null, bool, double, string, OuiList, OuiObject, ElementNode, ActionPlan or StateBinding.</summary>
        public object Raw(string name) => _values?[name];

        /// <summary>A string prop. Numbers and booleans are formatted the way JavaScript prints them.</summary>
        public string String(string name, string fallback = null)
        {
            var v = Raw(name);
            switch (v)
            {
                case null: return fallback;
                case string s: return s;
                case bool b: return b ? "true" : "false";
                case double d: return FormatNumber(d);
                case float f: return FormatNumber(f);
                case int i: return i.ToString(CultureInfo.InvariantCulture);
                case long l: return l.ToString(CultureInfo.InvariantCulture);
                default: return fallback;
            }
        }

        /// <summary>A number prop; numeric strings are parsed with the invariant culture.</summary>
        public double? Number(string name)
        {
            var v = Raw(name);
            switch (v)
            {
                case double d: return d;
                case float f: return f;
                case int i: return i;
                case long l: return l;
                case decimal m: return (double)m;
                case bool b: return b ? 1 : 0;
                case string s:
                    return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                        ? parsed
                        : (double?)null;
                default: return null;
            }
        }

        public double Number(string name, double fallback) => Number(name) ?? fallback;

        /// <summary>A boolean prop. The strings "true" and "false" are accepted.</summary>
        public bool Bool(string name, bool fallback = false)
        {
            var v = Raw(name);
            switch (v)
            {
                case bool b: return b;
                case string s when string.Equals(s, "true", System.StringComparison.OrdinalIgnoreCase): return true;
                case string s when string.Equals(s, "false", System.StringComparison.OrdinalIgnoreCase): return false;
                default: return fallback;
            }
        }

        /// <summary>Maps kebab-case values to enum members, e.g. "large-heavy" to LargeHeavy.</summary>
        public T Enum<T>(string name, T fallback) where T : struct, System.Enum
        {
            var s = String(name);
            if (string.IsNullOrEmpty(s)) return fallback;
            if (System.Enum.TryParse<T>(KebabToPascal(s), true, out var value) && System.Enum.IsDefined(typeof(T), value))
                return value;
            return fallback;
        }

        /// <summary>A list prop; a single non-null value is returned as a one-item list.</summary>
        public IReadOnlyList<object> List(string name)
        {
            var v = Raw(name);
            if (v == null) return EmptyList;
            if (v is OuiList list) return list;
            return new object[] { v };
        }

        /// <summary>The elements in a slot prop: an element or a (nested) list of elements. Nulls and data are skipped.</summary>
        public IReadOnlyList<ElementNode> Elements(string name)
        {
            var v = Raw(name);
            if (v == null) return EmptyElements;
            if (v is ElementNode single) return new[] { single };
            var result = new List<ElementNode>();
            CollectElements(v, result, 0);
            return result;
        }

        /// <summary>An action prop, or null when absent or not an action.</summary>
        public ActionPlan Action(string name) => Raw(name) as ActionPlan;

        /// <summary>An object prop, or null.</summary>
        public OuiObject Object(string name) => Raw(name) as OuiObject;

        /// <summary>A <c>$binding</c> passed to the prop, or null.</summary>
        public StateBinding Binding(string name) => Raw(name) as StateBinding;

        internal static void CollectElements(object value, List<ElementNode> into, int depth)
        {
            if (depth > 32 || value == null) return;
            if (value is ElementNode e) into.Add(e);
            else if (value is OuiList list)
                foreach (var item in list) CollectElements(item, into, depth + 1);
        }

        /// <summary>"large-heavy" to "LargeHeavy"; "snake_case" and "camelCase" work too.</summary>
        public static string KebabToPascal(string value)
        {
            if (string.IsNullOrEmpty(value)) return value;
            var sb = new StringBuilder(value.Length);
            bool upper = true;
            foreach (var c in value)
            {
                if (c == '-' || c == '_' || c == ' ')
                {
                    upper = true;
                    continue;
                }
                sb.Append(upper ? char.ToUpperInvariant(c) : c);
                upper = false;
            }
            return sb.ToString();
        }

        /// <summary>JavaScript-style number text for display: integers without ".0", invariant culture.</summary>
        public static string FormatNumber(double d)
        {
            if (double.IsNaN(d)) return "NaN";
            if (double.IsPositiveInfinity(d)) return "Infinity";
            if (double.IsNegativeInfinity(d)) return "-Infinity";
            if (d == 0) return "0";
            if (System.Math.Abs(d) < 1e21 && d == System.Math.Floor(d)) return d.ToString("0", CultureInfo.InvariantCulture);
            var text = d.ToString("R", CultureInfo.InvariantCulture);
            int e = text.IndexOf('E');
            if (e < 0) return text;
            // "1E-07" -> "1e-7", "1E+21" -> "1e+21", as JavaScript prints exponents.
            int exponent = int.Parse(text.Substring(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            return text.Substring(0, e) + "e" + (exponent > 0 ? "+" : "") + exponent.ToString(CultureInfo.InvariantCulture);
        }
    }
}
