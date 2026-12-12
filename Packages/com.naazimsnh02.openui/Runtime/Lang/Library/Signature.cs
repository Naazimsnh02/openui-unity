// Port of lang-core/src/signature.ts @ d347e54 (schemaSignature, buildSignature, resolveBaseType).
// Upstream walks zod schemas; this port walks their JSON Schema (prompt.md 2.3), which is all a
// LibrarySpec carries. It reproduces the signature of every component of the standard library.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace OpenUI.Lang
{
    /// <summary>
    /// Prompt signatures (prompt.md section 5.1) derived from JSON Schema:
    /// <c>Button(label: string, action?: ActionExpression, variant?: "primary" | "secondary")</c>.
    /// </summary>
    public static class Signature
    {
        private const string RefPrefix = "#/$defs/";

        /// <summary>
        /// <c>Name(a: T, b?: U)</c> for a component's props schema, in property order. Props in
        /// <paramref name="bindable"/> print as <c>$binding&lt;T&gt;</c>. A <c>$ref</c> to a name in
        /// <paramref name="actionNames"/> prints as <c>@Name</c> (a restricted action slot).
        /// </summary>
        public static string ForComponent(string name, OuiObject propsSchema, ICollection<string> bindable = null,
            ICollection<string> actionNames = null)
        {
            return Build(name, propsSchema, bindable, actionNames);
        }

        /// <summary><c>Name(a: T) → R</c> for a function or action: its params schema and optional return schema.</summary>
        public static string ForCall(string name, OuiObject paramsSchema, object returns = null,
            ICollection<string> actionNames = null)
        {
            var signature = Build(name, paramsSchema, null, actionNames);
            return returns is OuiObject r ? signature + " → " + TypeOf(r, actionNames) : signature;
        }

        private static string Build(string name, OuiObject schema, ICollection<string> bindable, ICollection<string> actionNames)
        {
            var sb = new StringBuilder(name).Append('(');
            var props = schema?["properties"] as OuiObject;
            if (props != null)
            {
                var required = schema["required"] as OuiList;
                bool first = true;
                foreach (var kv in props)
                {
                    if (!first) sb.Append(", ");
                    first = false;
                    var type = TypeOf(kv.Value, actionNames);
                    if (bindable != null && bindable.Contains(kv.Key)) type = "$binding<" + type + ">";
                    sb.Append(kv.Key).Append(IsOptional(kv.Key, kv.Value, required) ? "?: " : ": ").Append(type);
                }
            }
            return sb.Append(')').ToString();
        }

        /// <summary>
        /// A prop is optional when it is not in <c>required</c>, or has a <c>default</c>
        /// (zod writes defaulted props as required; the signature prints them with <c>?</c>).
        /// </summary>
        public static bool IsOptional(string prop, object propSchema, OuiList required)
        {
            if (required == null || !required.Contains(prop)) return true;
            return propSchema is OuiObject o && o.ContainsKey("default");
        }

        /// <summary>The type of a JSON Schema in signature form, e.g. <c>(Text | Image)[]</c>, <c>"a" | "b"</c>, <c>{x?: number}</c>.</summary>
        public static string TypeOf(object schema, ICollection<string> actionNames = null)
        {
            if (!(schema is OuiObject node)) return "any";
            node = UnwrapNullable(node);

            if (node["$ref"] is string reference)
            {
                var refName = reference.StartsWith(RefPrefix, System.StringComparison.Ordinal) ? reference.Substring(RefPrefix.Length) : reference;
                return actionNames != null && actionNames.Contains(refName) ? "@" + refName : refName;
            }

            var options = UnionOptions(node);
            if (options != null) return string.Join(" | ", options.Select(o => TypeOf(o, actionNames)));

            if (node["type"] is OuiList types)
            {
                var kept = types.OfType<string>().Where(t => t != "null").ToList();
                if (kept.Count == 1) return TypeOf(WithType(node, kept[0]), actionNames);
                if (kept.Count > 1) return string.Join(" | ", kept.Select(t => TypeOf(WithType(node, t), actionNames)));
            }

            var type = node["type"] as string;
            if (type == "array")
            {
                if (!(node["items"] is OuiObject items)) return "any[]";
                var inner = TypeOf(items, actionNames);
                return IsUnion(items) ? "(" + inner + ")[]" : inner + "[]";
            }

            if (node["enum"] is OuiList values) return string.Join(" | ", values.Select(Literal));
            if (node.TryGetValue("const", out var constant)) return Literal(constant);

            switch (type)
            {
                case "string": return "string";
                case "number":
                case "integer": return "number";
                case "boolean": return "boolean";
                case "object":
                    if (node["properties"] is OuiObject props)
                    {
                        var required = node["required"] as OuiList;
                        var fields = props.Select(kv =>
                            kv.Key + (IsOptional(kv.Key, kv.Value, required) ? "?: " : ": ") + TypeOf(kv.Value, actionNames));
                        return "{" + string.Join(", ", fields) + "}";
                    }
                    if (node["additionalProperties"] is OuiObject values2)
                    {
                        var key = node["propertyNames"] is OuiObject k ? TypeOf(k, actionNames) : "string";
                        return "Record<" + key + ", " + TypeOf(values2, actionNames) + ">";
                    }
                    return "any";
            }
            return "any";
        }

        /// <summary>True for a union node (<c>anyOf</c>/<c>oneOf</c>, or a multi-type <c>type</c>), not counting a nullable wrapper.</summary>
        public static bool IsUnion(OuiObject node)
        {
            node = UnwrapNullable(node);
            if (UnionOptions(node) != null) return true;
            return node["type"] is OuiList types && types.OfType<string>().Count(t => t != "null") > 1;
        }

        /// <summary>The options of an <c>anyOf</c>/<c>oneOf</c> union, or null.</summary>
        public static OuiList UnionOptions(OuiObject node) => (node["anyOf"] ?? node["oneOf"]) as OuiList;

        /// <summary>zod's <c>nullable(x)</c> is <c>{anyOf: [x, {type: "null"}]}</c>: returns <c>x</c>.</summary>
        public static OuiObject UnwrapNullable(OuiObject node)
        {
            while (UnionOptions(node) is OuiList opts && opts.Count == 2)
            {
                int nulls = opts.Count(IsNullType);
                if (nulls != 1) break;
                node = opts.First(o => !IsNullType(o)) as OuiObject ?? new OuiObject();
            }
            return node;
        }

        private static bool IsNullType(object o) => o is OuiObject n && n.Count == 1 && n["type"] as string == "null";

        private static OuiObject WithType(OuiObject node, string type)
        {
            var copy = new OuiObject();
            foreach (var kv in node) copy[kv.Key] = kv.Key == "type" ? type : kv.Value;
            return copy;
        }

        private static string Literal(object v)
        {
            switch (v)
            {
                case string s: return "\"" + s + "\"";
                case bool b: return b ? "true" : "false";
                case null: return "null";
                default:
                    return Ecma.IsNumber(v) ? Ecma.NumberToString(Ecma.AsDouble(v)) : System.Convert.ToString(v, CultureInfo.InvariantCulture);
            }
        }
    }
}
