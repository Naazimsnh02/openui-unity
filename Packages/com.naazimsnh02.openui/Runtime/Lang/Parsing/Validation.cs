// Port of lang-core/src/parser/validation.ts @ d347e54
using System.Collections.Generic;
using System.Text;

namespace OpenUI.Lang
{
    /// <summary>Scalar type/enum info extracted from a JSON Schema leaf.</summary>
    public sealed class ScalarTypeInfo
    {
        /// <summary>"string", "number" or "boolean"; null when the leaf is not a plain scalar.</summary>
        public string ExpectedType;
        /// <summary>Allowed literal values from <c>enum</c>/<c>const</c>; null when none.</summary>
        public List<object> EnumValues;
    }

    /// <summary>A structured validation issue; the message template lives in ValidationMessage.</summary>
    public sealed class ValidationIssue
    {
        public string Code;
        public string Expected;
        public string Actual;
        public string Signature;
        public List<string> Available;
        public int Declared;
        public int Got;
        public List<string> Cycle;
        /// <summary>no-root: "missing", "not-component" or "fallback".</summary>
        public string Reason;
    }

    public static class Validation
    {
        private static readonly OuiObject NoProps = new OuiObject();
        private static readonly OuiList NoRequired = new OuiList();

        /// <summary>The INVALID sentinel: a value that failed validation (its error was already reported).</summary>
        public static readonly object INVALID = new InvalidMarker();

        private sealed class InvalidMarker
        {
            public override string ToString() => "INVALID";
        }

        private static string JsType(object value) => value is OuiList ? "array" : Ecma.TypeOf(value);

        /// <summary><c>{ $ref: "#/$defs/Name" }</c> -> "Name".</summary>
        private static string RefName(OuiObject s)
        {
            if (!(s["$ref"] is string r)) return null;
            int i = r.LastIndexOf('/');
            return i < 0 ? r : r.Substring(i + 1);
        }

        /// <summary>Composite shapes cannot be reliably matched to a single plain value.</summary>
        private static bool IsCompositeSchema(OuiObject s) =>
            s.ContainsKey("$ref") || s.ContainsKey("anyOf") || s.ContainsKey("oneOf") || s.ContainsKey("allOf");

        /// <summary>Extract the scalar leaf type/enum from a JSON Schema object.</summary>
        public static ScalarTypeInfo GetScalarTypeInfo(OuiObject s)
        {
            if (s["enum"] is OuiList e) return new ScalarTypeInfo { EnumValues = new List<object>(e) };
            if (s.ContainsKey("const")) return new ScalarTypeInfo { EnumValues = new List<object> { s["const"] } };
            switch (s["type"] as string)
            {
                case "string": return new ScalarTypeInfo { ExpectedType = "string" };
                case "number":
                case "integer": return new ScalarTypeInfo { ExpectedType = "number" };
                case "boolean": return new ScalarTypeInfo { ExpectedType = "boolean" };
                default: return new ScalarTypeInfo();
            }
        }

        /// <summary>True when a JSON Schema fragment carries a <c>default</c>; the value is returned in <paramref name="value"/>.</summary>
        public static bool TryGetSchemaDefaultValue(object property, out object value)
        {
            value = null;
            if (!(property is OuiObject o)) return false;
            return o.TryGetValue("default", out value);
        }

        /// <summary>Read a fragment's <c>default</c>, or <see cref="Undefined.Value"/> when it has none.</summary>
        public static object GetSchemaDefaultValue(object property) =>
            TryGetSchemaDefaultValue(property, out var v) ? v : Undefined.Value;

        /// <summary>Returns the expected type for a param from its schema, or null.</summary>
        public static string GetTypeFromSchema(object property)
        {
            if (!(property is OuiObject p)) return null;
            var r = RefName(p);
            if (r != null) return r;
            var leaf = GetScalarTypeInfo(p);
            if (leaf.EnumValues != null)
            {
                var parts = new List<string>();
                foreach (var v in leaf.EnumValues) parts.Add(Json.Stringify(v));
                return string.Join("|", parts);
            }
            if (leaf.ExpectedType != null) return leaf.ExpectedType;
            return p["type"] as string;
        }

        /// <summary>Builds a typed signature like <c>Header(title*: string, variant: "a"|"b")</c>; * marks required.</summary>
        public static string BuildParamsSignature(string component, List<ParamDef> parameters)
        {
            var parts = new List<string>();
            foreach (var p in parameters)
            {
                var type = GetTypeFromSchema(p.Schema);
                var marked = p.Required ? p.Name + "*" : p.Name;
                parts.Add(type != null ? marked + ": " + type : marked);
            }
            return component + "(" + string.Join(", ", parts) + ")";
        }

        private static bool CheckTypeMismatch(object value, ScalarTypeInfo info, out string expected, out string actual)
        {
            expected = actual = null;
            var t = Ecma.TypeOf(value);
            if (info.EnumValues != null)
            {
                if (value == null || (t != "string" && t != "number" && t != "boolean")) return false;
                foreach (var e in info.EnumValues)
                    if (Ecma.SameValueZero(e, value)) return false;
                var parts = new List<string>();
                foreach (var v in info.EnumValues) parts.Add(Json.Stringify(v));
                expected = "one of [" + string.Join(", ", parts) + "]";
                actual = Json.Stringify(value);
                return true;
            }
            if (info.ExpectedType != null && info.ExpectedType != t)
            {
                expected = info.ExpectedType;
                actual = JsType(value);
                return true;
            }
            return false;
        }

        // ─── Errors ──────────────────────────────────────────────────────────

        private static string ValidationMessage(string component, string path, ValidationIssue issue)
        {
            switch (issue.Code)
            {
                case "type-mismatch":
                    return "field \"" + path + "\" expects " + issue.Expected + " but got " + issue.Actual;
                case "missing-required":
                    return "missing required field \"" + path + "\"" + (issue.Signature != null ? " — signature: " + issue.Signature : "");
                case "null-required":
                    return "required field \"" + path + "\" cannot be null" + (issue.Signature != null ? " — signature: " + issue.Signature : "");
                case "unknown-component":
                    return "Unknown component \"" + component + "\" — not found in catalog or builtins" +
                           (issue.Available != null && issue.Available.Count > 0 ? ". Available components: " + string.Join(", ", issue.Available) : "");
                case "inline-reserved":
                    return component + "() must be declared as a top-level statement, not used inline as a value";
                case "excess-args":
                    return component + " takes " + issue.Declared + " arg(s), got " + issue.Got + " (" + (issue.Got - issue.Declared) + " excess dropped)";
                case "unknown-function":
                    return "Unknown function \"@" + component + "\": not a built-in or action step. The call evaluates to null";
                case "query-cycle":
                    return "Queries " + string.Join(", ", issue.Cycle) + " read each other's results, so none of them can run first. They do not run";
                case "no-root":
                    if (issue.Reason == "not-component") return "root does not evaluate to a component";
                    if (issue.Reason == "fallback")
                        return "No root statement. Rendering the first statement that calls the root component " + component;
                    return !string.IsNullOrEmpty(component)
                        ? "No root statement, and no statement calls the root component " + component
                        : "No root statement";
                default:
                    return issue.Code;
            }
        }

        /// <summary>Append a validation error, deriving its message from the structured issue.</summary>
        public static void PushValidationIssue(MaterializeCtx ctx, string component, string path, ValidationIssue issue)
        {
            ctx.Errors.Add(new ValidationError
            {
                Code = issue.Code,
                Component = component,
                Path = path,
                Message = ValidationMessage(component, path, issue),
                StatementId = ctx.CurrentStatementId,
                IsWarning = issue.Code == "no-root" && issue.Reason == "fallback",
            });
        }

        // ─── Invalid-value resolution: the edge rule ─────────────────────────

        /// <summary>Invalid value: default 5 -> 5; no default -> INVALID if required, else <see cref="Undefined.Value"/> (omit).</summary>
        public static object ResolveInvalidValue(bool required, bool hasDefault, object defaultValue)
        {
            if (hasDefault) return defaultValue;
            return required ? INVALID : Undefined.Value;
        }

        private static object ResolveInvalidValue(bool required, object defaultOrUndefined)
        {
            if (!(defaultOrUndefined is Undefined)) return defaultOrUndefined;
            return required ? INVALID : Undefined.Value;
        }

        // ─── Validators ──────────────────────────────────────────────────────

        private static bool ValidateElementPosition(ElementNode element, OuiObject s, string component, string path, MaterializeCtx ctx)
        {
            if (IsCompositeSchema(s)) return false;
            if (s["type"] is string || s["enum"] is OuiList || s.ContainsKey("const"))
            {
                PushValidationIssue(ctx, component, path, new ValidationIssue
                {
                    Code = "type-mismatch",
                    Expected = s["type"] is string t ? t : "a literal value",
                    Actual = "component \"" + element.TypeName + "\"",
                });
                return true;
            }
            return false;
        }

        /// <summary>The <c>$ref</c> names a slot allows: one for $ref, several for anyOf/oneOf (null for non-refs).</summary>
        private static List<string> SlotRefNames(OuiObject s)
        {
            var names = new List<string>();
            var options = s["anyOf"] ?? s["oneOf"];
            if (options is OuiList list)
            {
                foreach (var o in list) names.Add(o is OuiObject oo ? RefName(oo) : null);
            }
            else if (options != null)
            {
                // JS would map over a non-array and throw; treat as no options.
            }
            else names.Add(RefName(s));
            return names;
        }

        private static bool IsOnlyComponentSlot(OuiObject s, MaterializeCtx ctx)
        {
            var names = SlotRefNames(s);
            if (names.Count == 0) return false;
            foreach (var n in names)
                if (n == null || ctx.Cat == null || !ctx.Cat.Components.ContainsKey(n)) return false;
            return true;
        }

        private static bool ListContains(OuiList list, string key)
        {
            foreach (var x in list)
                if (x is string s && s == key) return true;
            return false;
        }

        private static object ValidateObjectValue(object value, OuiObject s, string component, string path, MaterializeCtx ctx)
        {
            if (!(value is OuiObject obj))
            {
                if (value is OuiList || Ecma.TypeOf(value) != "object")
                {
                    PushValidationIssue(ctx, component, path, new ValidationIssue
                    {
                        Code = "type-mismatch",
                        Expected = "object",
                        Actual = JsType(value),
                    });
                    return INVALID;
                }
                return value; // a runtime object (plan, binding): its keys are not data
            }
            OuiObject output = null;
            var props = s["properties"] as OuiObject ?? NoProps;
            var required = s["required"] as OuiList ?? NoRequired;
            bool invalid = false;
            // Structural checks are streaming-sensitive: only run on complete input.
            if (!ctx.Partial)
            {
                foreach (var keyObj in required)
                {
                    if (!(keyObj is string key)) continue;
                    bool present = obj.ContainsKey(key);
                    if (!present || obj[key] == null)
                    {
                        if (TryGetSchemaDefaultValue(props[key], out var fallback))
                        {
                            if (output == null) output = CopyObject(obj);
                            output[key] = fallback;
                            continue;
                        }
                        PushValidationIssue(ctx, component, path + "/" + key, new ValidationIssue
                        {
                            Code = present ? "null-required" : "missing-required",
                        });
                        invalid = true;
                    }
                }
            }
            foreach (var kv in props)
            {
                var key = kv.Key;
                if (!obj.ContainsKey(key)) continue;
                var sub = kv.Value;
                var orig = obj[key];
                var next = ValidateSchemaValue(orig, sub, component, path + "/" + key, ctx);
                if (ReferenceEquals(next, INVALID))
                {
                    next = ResolveInvalidValue(ListContains(required, key), GetSchemaDefaultValue(sub));
                    if (ReferenceEquals(next, INVALID))
                    {
                        invalid = true;
                        continue;
                    }
                }
                if (Ecma.StrictEquals(next, orig) && !(next is Undefined)) continue;
                if (output == null) output = CopyObject(obj);
                if (next is Undefined) output.Remove(key);
                else output[key] = next;
            }
            return invalid ? INVALID : (output ?? obj);
        }

        internal static OuiObject CopyObject(OuiObject obj)
        {
            var copy = new OuiObject();
            foreach (var kv in obj) copy[kv.Key] = kv.Value;
            return copy;
        }

        private static object ValidateArrayValue(object value, OuiObject s, string component, string path, MaterializeCtx ctx)
        {
            if (!(value is OuiList list))
            {
                PushValidationIssue(ctx, component, path, new ValidationIssue
                {
                    Code = "type-mismatch",
                    Expected = "array",
                    Actual = JsType(value),
                });
                return INVALID;
            }
            if (!(s["items"] is OuiObject items)) return value;
            OuiList output = null;
            for (int i = 0; i < list.Count; i++)
            {
                var next = ValidateSchemaValue(list[i], items, component, path + "/" + i, ctx);
                bool same = Ecma.StrictEquals(next, list[i]);
                if (!same && output == null)
                {
                    output = new OuiList();
                    for (int j = 0; j < i; j++) output.Add(list[j]);
                }
                if (output != null && !ReferenceEquals(next, INVALID)) output.Add(next is Undefined ? null : next);
            }
            return output ?? value;
        }

        private static bool ValidateLeafValue(object value, OuiObject s, string component, string path, MaterializeCtx ctx)
        {
            var leaf = GetScalarTypeInfo(s);
            if (leaf.ExpectedType == null && leaf.EnumValues == null) return false;
            if (leaf.EnumValues != null && ctx.Partial) return false;
            if (CheckTypeMismatch(value, leaf, out var expected, out var actual))
            {
                PushValidationIssue(ctx, component, path, new ValidationIssue
                {
                    Code = "type-mismatch",
                    Expected = expected,
                    Actual = actual,
                });
                return true;
            }
            return false;
        }

        /// <summary>
        /// Recursively validate a materialized value against a JSON Schema fragment. Returns the
        /// value itself when nothing changes, a cleaned copy when something does, or INVALID.
        /// Never mutates.
        /// </summary>
        public static object ValidateSchemaValue(object value, object schema, string component, string path, MaterializeCtx ctx)
        {
            if (!(schema is OuiObject s)) return value;
            // Absence is handled by required checks on the parent; skip null.
            if (value == null || value is Undefined) return value;
            // Dynamic runtime expressions resolve later: do not flag.
            if (value is AstNode) return value;
            // Child components: only their position is checked here.
            if (value is ElementNode el)
                return ValidateElementPosition(el, s, component, path, ctx) ? INVALID : value;
            if (IsCompositeSchema(s))
            {
                // Data in a component-only slot is invalid.
                if (!IsOnlyComponentSlot(s, ctx)) return value;
                var names = SlotRefNames(s);
                var sb = new StringBuilder();
                for (int i = 0; i < names.Count; i++)
                {
                    if (i > 0) sb.Append(" | ");
                    sb.Append(names[i] ?? "");
                }
                PushValidationIssue(ctx, component, path, new ValidationIssue
                {
                    Code = "type-mismatch",
                    Expected = sb.ToString(),
                    Actual = value is OuiList ? "array" : Ecma.TypeOf(value) == "object" ? "plain object" : Ecma.TypeOf(value),
                });
                return INVALID;
            }

            var type = s["type"] as string;
            if (type == "object") return ValidateObjectValue(value, s, component, path, ctx);
            if (type == "array") return ValidateArrayValue(value, s, component, path, ctx);
            return ValidateLeafValue(value, s, component, path, ctx) ? INVALID : value;
        }
    }
}
