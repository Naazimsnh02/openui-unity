// Port of lang-core/src/utils/validation.ts @ d347e54
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace OpenUI.Lang
{
    public sealed class ParsedRule
    {
        public string Type;
        /// <summary>A double or a string, or null when the rule has no argument.</summary>
        public object Arg;
    }

    /// <summary>A validator returns an error message, or null when the value passes.</summary>
    public delegate string ValidatorFn(object value, object arg);

    public static class RuleValidation
    {
        private static readonly HashSet<string> NumericRules = new HashSet<string> { "min", "max", "minLength", "maxLength" };
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

        /// <summary>"min:8" -> { type: "min", arg: 8 }; "pattern:^[a-z]" -> { type: "pattern", arg: "^[a-z]" }.</summary>
        public static ParsedRule ParseRule(string rule)
        {
            int colon = rule.IndexOf(':');
            if (colon < 0) return new ParsedRule { Type = rule };
            var type = rule.Substring(0, colon);
            var rawArg = rule.Substring(colon + 1);
            var n = Ecma.StringToNumber(rawArg);
            return new ParsedRule { Type = type, Arg = NumericRules.Contains(type) && !double.IsNaN(n) ? (object)n : rawArg };
        }

        public static List<ParsedRule> ParseRules(object rules)
        {
            var result = new List<ParsedRule>();
            if (!(rules is OuiList list)) return result;
            foreach (var r in list)
                if (r is string s) result.Add(ParseRule(s));
            return result;
        }

        private static bool IsEmpty(object value)
        {
            if (value == null || (value is string s && s.Length == 0)) return true;
            if (value is OuiList l && l.Count == 0) return true;
            // Form state stores { value, componentType }: validate the actual value
            if (value is OuiObject o)
            {
                if (o.ContainsKey("value")) return IsEmpty(o["value"]);
                if (o.Count == 0) return true;
            }
            return false;
        }

        private static readonly Regex Email = new Regex(@"^[^\s@]+@[^\s@]+\.[^\s@]+\z", RegexOptions.CultureInvariant);
        private static readonly Regex UrlScheme = new Regex(@"^([A-Za-z][A-Za-z0-9+.\-]*):(.*)\z", RegexOptions.CultureInvariant | RegexOptions.Singleline);

        /// <summary>Approximates <c>new URL(value)</c> succeeding: an absolute URL with a scheme, and a host for special schemes.</summary>
        private static bool IsValidUrl(string value)
        {
            var s = value.Trim();
            var m = UrlScheme.Match(s);
            if (!m.Success) return false;
            var scheme = m.Groups[1].Value.ToLowerInvariant();
            var rest = m.Groups[2].Value;
            switch (scheme)
            {
                case "http":
                case "https":
                case "ws":
                case "wss":
                case "ftp":
                {
                    var r = rest.TrimStart('/', '\\');
                    int end = r.IndexOfAny(new[] { '/', '\\', '?', '#' });
                    var authority = end < 0 ? r : r.Substring(0, end);
                    int at = authority.LastIndexOf('@');
                    var host = at < 0 ? authority : authority.Substring(at + 1);
                    if (host.StartsWith("[", StringComparison.Ordinal)) return host.EndsWith("]", StringComparison.Ordinal) || host.Contains("]:");
                    int colon = host.LastIndexOf(':');
                    if (colon >= 0)
                    {
                        var port = host.Substring(colon + 1);
                        foreach (var c in port)
                            if (c < '0' || c > '9') return false;
                        host = host.Substring(0, colon);
                    }
                    if (host.Length == 0) return false;
                    foreach (var c in host)
                        if (c == ' ' || c == '<' || c == '>' || c == '^' || c == '|') return false;
                    return true;
                }
                default:
                    return true;
            }
        }

        private static double NumberArg(object arg) => Ecma.ToNumber(arg);

        public static readonly Dictionary<string, ValidatorFn> BuiltInValidators = new Dictionary<string, ValidatorFn>
        {
            {
                "required", (value, arg) =>
                {
                    if (IsEmpty(value)) return "This field is required";
                    if (value is OuiObject o && o.Count > 0)
                    {
                        bool allBool = true, any = false;
                        foreach (var kv in o)
                        {
                            if (!(kv.Value is bool b)) { allBool = false; break; }
                            if (b) any = true;
                        }
                        if (allBool && !any) return "At least one option is required";
                    }
                    return null;
                }
            },
            {
                "email", (value, arg) =>
                {
                    if (IsEmpty(value)) return null;
                    if (!(value is string s)) return "Please enter a valid email";
                    return Email.IsMatch(s) ? null : "Please enter a valid email";
                }
            },
            {
                "url", (value, arg) =>
                {
                    if (IsEmpty(value)) return null;
                    if (!(value is string s)) return "Please enter a valid URL";
                    return IsValidUrl(s) ? null : "Please enter a valid URL";
                }
            },
            {
                "numeric", (value, arg) =>
                {
                    if (IsEmpty(value)) return null;
                    if (Ecma.IsNumber(value) && !double.IsNaN(Ecma.AsDouble(value))) return null;
                    if (value is string s && !double.IsNaN(Ecma.ParseFloat(s)) && s.Trim().Length > 0) return null;
                    return "Must be a number";
                }
            },
            {
                "min", (value, arg) =>
                {
                    if (IsEmpty(value)) return null;
                    double n = Ecma.IsNumber(value) ? Ecma.AsDouble(value) : Ecma.ParseFloat(Ecma.ToJsString(value));
                    if (double.IsNaN(n)) return null;
                    double min = NumberArg(arg);
                    return n >= min ? null : "Must be at least " + Ecma.NumberToString(min);
                }
            },
            {
                "max", (value, arg) =>
                {
                    if (IsEmpty(value)) return null;
                    double n = Ecma.IsNumber(value) ? Ecma.AsDouble(value) : Ecma.ParseFloat(Ecma.ToJsString(value));
                    if (double.IsNaN(n)) return null;
                    double max = NumberArg(arg);
                    return n <= max ? null : "Must be no more than " + Ecma.NumberToString(max);
                }
            },
            {
                "minLength", (value, arg) =>
                {
                    if (IsEmpty(value)) return null;
                    if (!(value is string s)) return null;
                    double min = NumberArg(arg);
                    return s.Length >= min ? null : "Must be at least " + Ecma.NumberToString(min) + " characters";
                }
            },
            {
                "maxLength", (value, arg) =>
                {
                    if (IsEmpty(value)) return null;
                    if (!(value is string s)) return null;
                    double max = NumberArg(arg);
                    return s.Length <= max ? null : "Must be no more than " + Ecma.NumberToString(max) + " characters";
                }
            },
            {
                "pattern", (value, arg) =>
                {
                    if (IsEmpty(value)) return null;
                    if (!(value is string s) || !(arg is string pattern)) return null;
                    try
                    {
                        return EcmaRegexTest(pattern, s) ? null : "Invalid format";
                    }
                    catch (ArgumentException)
                    {
                        return null;
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        return null;
                    }
                }
            },
        };

        /// <summary>
        /// <c>new RegExp(pattern).test(value)</c> with RegexOptions.ECMAScript and a match timeout.
        /// An unescaped <c>$</c> outside a class is rewritten to <c>\z</c>-like end-of-input
        /// (JS <c>$</c> does not match before a trailing newline).
        /// </summary>
        public static bool EcmaRegexTest(string pattern, string value)
        {
            var regex = new Regex(JsEndAnchors(pattern), RegexOptions.ECMAScript | RegexOptions.CultureInvariant, RegexTimeout);
            return regex.IsMatch(value);
        }

        private static string JsEndAnchors(string pattern)
        {
            var sb = new System.Text.StringBuilder(pattern.Length + 4);
            bool inClass = false;
            for (int i = 0; i < pattern.Length; i++)
            {
                char c = pattern[i];
                if (c == '\\' && i + 1 < pattern.Length)
                {
                    sb.Append(c).Append(pattern[++i]);
                    continue;
                }
                if (inClass)
                {
                    if (c == ']') inClass = false;
                    sb.Append(c);
                    continue;
                }
                if (c == '[') inClass = true;
                if (c == '$') sb.Append("(?!(?:.|\\n))");
                else sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Run all rules against a value; stop on the first error. Custom validators win.</summary>
        public static string Validate(object value, List<ParsedRule> rules, IDictionary<string, ValidatorFn> customValidators = null)
        {
            foreach (var rule in rules)
            {
                ValidatorFn validator = null;
                if (customValidators == null || !customValidators.TryGetValue(rule.Type, out validator))
                    BuiltInValidators.TryGetValue(rule.Type, out validator);
                if (validator == null) continue; // unknown rule type
                var error = validator(value, rule.Arg);
                if (!string.IsNullOrEmpty(error)) return error;
            }
            return null;
        }

        /// <summary>{ required: true, minLength: 5 } -> rules. Skips false and null values.</summary>
        public static List<ParsedRule> ParseStructuredRules(object rules)
        {
            var result = new List<ParsedRule>();
            if (!(rules is OuiObject obj)) return result;
            foreach (var kv in obj)
            {
                if (kv.Value == null || (kv.Value is bool b && !b)) continue;
                if (kv.Value is bool) result.Add(new ParsedRule { Type = kv.Key });
                else result.Add(new ParsedRule { Type = kv.Key, Arg = kv.Value });
            }
            return result;
        }
    }
}
