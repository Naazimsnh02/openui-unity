// Port of lang-core/src/parser/builtins.ts and lang-core/src/functions.ts @ d347e54
// (zod schemas are not ported: built-ins only need their param names, which is all the
// parser and evaluator read from them; prompt signatures belong to the prompt port.)
using System;
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>A built-in function. A lazy one (@Each) has no Fn: the evaluator runs it on raw args.</summary>
    public sealed class BuiltinFunction
    {
        public string Name;
        public string Description;
        /// <summary>Param names in positional order.</summary>
        public string[] Params;
        public Func<OuiObject, object> Fn;
        public bool Lazy;
    }

    /// <summary>A built-in step: Step builds it from coerced args; a lazy one reads raw args in the evaluator.</summary>
    public sealed class BuiltinStep
    {
        public string Name;
        public string Description;
        public string[] Params;
        public Func<OuiObject, ActionStep> Step;
        public bool Lazy;
    }

    public static class Builtins
    {
        /// <summary>Resolve a field path on an object. Supports dot paths: "state.name".</summary>
        public static object ResolveField(object obj, string path)
        {
            if (string.IsNullOrEmpty(path) || obj == null) return null;
            if (path.IndexOf('.') < 0) return Evaluator.GetProperty(obj, path);
            var cur = obj;
            foreach (var p in path.Split('.'))
            {
                if (cur == null) return null;
                cur = Evaluator.GetProperty(cur, p);
            }
            return cur;
        }

        /// <summary>The DSL's number coercion (builtins.ts toNumber).</summary>
        public static double ToNumber(object val) => Ecma.DslToNumber(val);

        private static double SumOf(OuiList arr)
        {
            double a = 0;
            foreach (var b in arr) a += ToNumber(b);
            return a;
        }

        /// <summary>Applies a numeric function to a number, or to each element of a list (nested lists too).</summary>
        private static object Elementwise(object value, Func<double, double> fn)
        {
            if (value is OuiList list)
            {
                var out1 = new OuiList();
                foreach (var item in list) out1.Add(Elementwise(item, fn));
                return out1;
            }
            return fn(ToNumber(value));
        }

        private static bool IsNumericForSort(object v)
        {
            if (Ecma.IsNumber(v)) return true;
            return v is string s && !double.IsNaN(Ecma.StringToNumber(s)) && s != "";
        }

        private static object Sort(OuiObject a)
        {
            var array = a["array"];
            if (!(array is OuiList list)) return array;
            string f = a["field"] == null ? "" : Ecma.ToJsString(a["field"]);
            bool desc = (a["direction"] == null ? "asc" : Ecma.ToJsString(a["direction"])) == "desc";
            var sorted = Ecma.Sort(list, (x, y) =>
            {
                var av = f.Length > 0 ? ResolveField(x, f) : x;
                var bv = f.Length > 0 ? ResolveField(y, f) : y;
                if (IsNumericForSort(av) && IsNumericForSort(bv))
                {
                    var diff = ToNumber(av) - ToNumber(bv);
                    return desc ? -diff : diff;
                }
                double cmp = Ecma.LocaleCompare(av == null ? "" : Ecma.ToJsString(av), bv == null ? "" : Ecma.ToJsString(bv));
                return desc ? -cmp : cmp;
            });
            return new OuiList(sorted);
        }

        private static object Filter(OuiObject a)
        {
            if (!(a["array"] is OuiList list)) return new OuiList();
            string f = a["field"] == null ? "" : Ecma.ToJsString(a["field"]);
            string o = a["operator"] == null ? "==" : Ecma.ToJsString(a["operator"]);
            var value = a["value"];
            var result = new OuiList();
            foreach (var item in list)
            {
                var v = f.Length > 0 ? ResolveField(item, f) : item;
                bool keep;
                switch (o)
                {
                    case "==": keep = Ecma.LooseEquals(v, value); break;
                    case "!=": keep = !Ecma.LooseEquals(v, value); break;
                    case ">": keep = ToNumber(v) > ToNumber(value); break;
                    case "<": keep = ToNumber(v) < ToNumber(value); break;
                    case ">=": keep = ToNumber(v) >= ToNumber(value); break;
                    case "<=": keep = ToNumber(v) <= ToNumber(value); break;
                    case "contains":
                        keep = Ecma.Includes(v == null ? "" : Ecma.ToJsString(v), value == null ? "" : Ecma.ToJsString(value));
                        break;
                    default: keep = false; break;
                }
                if (keep) result.Add(item);
            }
            return result;
        }

        private static double MinMax(OuiList numbers, bool max)
        {
            double acc = ToNumber(numbers[0]);
            foreach (var b in numbers)
            {
                double x = ToNumber(b);
                if (double.IsNaN(acc) || double.IsNaN(x)) acc = double.NaN;
                else acc = max ? Math.Max(acc, x) : Math.Min(acc, x);
            }
            return acc;
        }

        private static readonly BuiltinFunction[] BuiltinList =
        {
            new BuiltinFunction
            {
                Name = "Count", Description = "Returns array length", Params = new[] { "array" },
                Fn = a => a["array"] is OuiList l ? (object)(double)l.Count : 0.0,
            },
            new BuiltinFunction
            {
                Name = "First", Description = "Returns first element of array", Params = new[] { "array" },
                Fn = a => a["array"] is OuiList l && l.Count > 0 ? l[0] : null,
            },
            new BuiltinFunction
            {
                Name = "Last", Description = "Returns last element of array", Params = new[] { "array" },
                Fn = a => a["array"] is OuiList l && l.Count > 0 ? l[l.Count - 1] : null,
            },
            new BuiltinFunction
            {
                Name = "Sum", Description = "Sum of numeric array", Params = new[] { "numbers" },
                Fn = a => a["numbers"] is OuiList l ? SumOf(l) : 0.0,
            },
            new BuiltinFunction
            {
                Name = "Avg", Description = "Average of numeric array", Params = new[] { "numbers" },
                Fn = a => a["numbers"] is OuiList l && l.Count > 0 ? SumOf(l) / l.Count : 0.0,
            },
            new BuiltinFunction
            {
                Name = "Min", Description = "Minimum value in array", Params = new[] { "numbers" },
                Fn = a => a["numbers"] is OuiList l && l.Count > 0 ? MinMax(l, false) : 0.0,
            },
            new BuiltinFunction
            {
                Name = "Max", Description = "Maximum value in array", Params = new[] { "numbers" },
                Fn = a => a["numbers"] is OuiList l && l.Count > 0 ? MinMax(l, true) : 0.0,
            },
            new BuiltinFunction
            {
                Name = "Sort", Description = "Sort array by field. Direction: \"asc\" (default) or \"desc\"",
                Params = new[] { "array", "field", "direction" }, Fn = Sort,
            },
            new BuiltinFunction
            {
                Name = "Filter", Description = "Filter array by field value",
                Params = new[] { "array", "field", "operator", "value" }, Fn = Filter,
            },
            new BuiltinFunction
            {
                Name = "Round", Description = "Round to N decimal places (default 0)", Params = new[] { "number", "decimals" },
                Fn = a =>
                {
                    double d = a["decimals"] != null ? ToNumber(a["decimals"]) : 0;
                    double factor = Math.Pow(10, d);
                    return Elementwise(a["number"], n => Ecma.MathRound(n * factor) / factor);
                },
            },
            new BuiltinFunction
            {
                Name = "Abs", Description = "Absolute value", Params = new[] { "number" },
                Fn = a => Elementwise(a["number"], Math.Abs),
            },
            new BuiltinFunction
            {
                Name = "Floor", Description = "Round down to nearest integer", Params = new[] { "number" },
                Fn = a => Elementwise(a["number"], Math.Floor),
            },
            new BuiltinFunction
            {
                Name = "Ceil", Description = "Round up to nearest integer", Params = new[] { "number" },
                Fn = a => Elementwise(a["number"], Math.Ceiling),
            },
            new BuiltinFunction
            {
                Name = "Each",
                Description = "Evaluate template for each element. varName is the loop variable — use it ONLY inside the template expression (inline). Do NOT create a separate statement for the template.",
                Params = new[] { "array", "varName", "template" }, Lazy = true,
            },
        };

        /// <summary>All built-in functions by name, in prompt order.</summary>
        public static readonly OrderedMap<BuiltinFunction> BUILTINS = BuildFunctions();

        private static OrderedMap<BuiltinFunction> BuildFunctions()
        {
            var map = new OrderedMap<BuiltinFunction>();
            foreach (var b in BuiltinList) map[b.Name] = b;
            return map;
        }

        /// <summary>Parser-level action step names to runtime step type values.</summary>
        public static class ACTION_STEPS
        {
            public const string Run = "run";
            public const string ToAssistant = "continue_conversation";
            public const string OpenUrl = "open_url";
            public const string Set = "set";
            public const string Reset = "reset";
        }

        /// <summary>The action <c>$defs</c> names of every library.</summary>
        public static readonly string[] ACTION_DEFS = { "ActionExpression", "OpenUrl", "ToAssistant" };

        private static readonly BuiltinStep[] StepList =
        {
            new BuiltinStep
            {
                Name = "Run", Description = "Execute a Mutation or re-fetch a Query (ref must be a declared Query/Mutation)",
                Params = new[] { "ref" }, Lazy = true,
            },
            new BuiltinStep
            {
                Name = "ToAssistant",
                Description = "Send a message to the assistant (for conversational buttons like \"Tell me more\", \"Explain this\"). The optional context is any value (object, array, string, number) passed to the assistant as hidden data, e.g. @ToAssistant(\"Show details\", {orderId: 42})",
                Params = new[] { "message", "context" },
                // The context may be any value and is passed through unchanged; null means none
                Step = a => new ActionStep
                {
                    Type = ACTION_STEPS.ToAssistant,
                    Message = a["message"] == null ? "" : Ecma.ToJsString(a["message"]),
                    Context = a["context"],
                    HasContext = a["context"] != null,
                },
            },
            new BuiltinStep
            {
                Name = "OpenUrl", Description = "Navigate to a URL", Params = new[] { "url" },
                Step = a => new ActionStep
                {
                    Type = ACTION_STEPS.OpenUrl,
                    Url = a["url"] == null ? "" : Ecma.ToJsString(a["url"]),
                },
            },
            new BuiltinStep
            {
                Name = "Set", Description = "Set a $variable to a specific value", Params = new[] { "variable", "value" }, Lazy = true,
            },
            new BuiltinStep
            {
                Name = "Reset",
                Description = "Reset $variables to their declared defaults; pass several to reset each (e.g. @Reset($title, $priority) restores $title=\"\" and $priority=\"medium\")",
                Params = new[] { "variable" }, Lazy = true,
            },
        };

        /// <summary>All built-in steps by name, in prompt order.</summary>
        public static readonly OrderedMap<BuiltinStep> BUILTIN_STEPS = BuildSteps();

        private static OrderedMap<BuiltinStep> BuildSteps()
        {
            var map = new OrderedMap<BuiltinStep>();
            foreach (var s in StepList) map[s.Name] = s;
            return map;
        }

        private static CallDef MakeCallDef(CallDefKind kind, string[] names, bool lazy)
        {
            var def = new CallDef { Kind = kind, Builtin = true, Lazy = lazy };
            foreach (var n in names) def.Params.Add(new ParamDef { Name = n, Required = false });
            return def;
        }

        /// <summary>The built-in functions, steps and Action: the base of every library's call registry.</summary>
        public static readonly IReadOnlyDictionary<string, CallDef> BUILTIN_CALLS = BuildCalls();

        private static Dictionary<string, CallDef> BuildCalls()
        {
            var map = new Dictionary<string, CallDef>();
            foreach (var b in BuiltinList) map[b.Name] = MakeCallDef(CallDefKind.Function, b.Params, b.Lazy);
            foreach (var s in StepList) map[s.Name] = MakeCallDef(CallDefKind.Action, s.Params, s.Lazy);
            var action = new CallDef { Kind = CallDefKind.Action, Builtin = true, Lazy = true };
            action.Params.Add(new ParamDef { Name = "steps", Required = true });
            map["Action"] = action;
            return map;
        }

        /// <summary>GetCallDefs(cat)["Percent"] is the library's @Percent; no cat gives the built-ins only.</summary>
        public static IReadOnlyDictionary<string, CallDef> GetCallDefs(ParamMap cat)
        {
            if (cat != null && cat.CallDefs.Count > 0) return cat.CallDefs;
            return BUILTIN_CALLS;
        }

        /// <summary>True for a built-in function, step, or Action (not a component).</summary>
        public static bool IsBuiltin(string name) => BUILTIN_CALLS.ContainsKey(name);

        /// <summary>True for a step call: a built-in step, Action, or one of <paramref name="actions"/>.</summary>
        public static bool IsStep(string name, ICollection<string> actions = null)
        {
            return (BUILTIN_CALLS.TryGetValue(name, out var def) && def.Kind == CallDefKind.Action) ||
                   (actions != null && actions.Contains(name));
        }

        /// <summary>Reserved statement-level call names: not built-ins, not components.</summary>
        public static class RESERVED_CALLS
        {
            public const string Query = "Query";
            public const string Mutation = "Mutation";
        }

        /// <summary>Check if a name is a reserved statement call (Query, Mutation).</summary>
        public static bool IsReservedCall(string name) => name == RESERVED_CALLS.Query || name == RESERVED_CALLS.Mutation;
    }
}
