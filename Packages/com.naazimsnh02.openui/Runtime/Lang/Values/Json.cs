// Ordered JSON reader and writer for the OpenUI value model (see Parsing/Types.cs).
// Objects keep key order (OuiObject); numbers are doubles printed as JavaScript prints them.
// Second reference: swift-lang/Sources/OpenUILang/OrderedJSON.swift @ d347e54.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenUI.Lang
{
    public sealed class JsonException : Exception
    {
        public JsonException(string message) : base(message) { }
    }

    public static class Json
    {
        private const int MaxDepth = 512;

        // ─── Reader ──────────────────────────────────────────────────────────

        /// <summary><c>JSON.parse</c>: null, bool, double, string, OuiList, OuiObject. Throws <see cref="JsonException"/>.</summary>
        public static object Parse(string text)
        {
            if (text == null) throw new JsonException("null input");
            var r = new Reader(text);
            r.SkipWs();
            var v = r.ReadValue(0);
            r.SkipWs();
            if (r.Pos != text.Length) throw new JsonException("Unexpected token at " + r.Pos);
            return v;
        }

        public static bool TryParse(string text, out object value)
        {
            try
            {
                value = Parse(text);
                return true;
            }
            catch (JsonException)
            {
                value = null;
                return false;
            }
        }

        /// <summary><c>JSON.parse</c> of a quoted string literal: false when it is not valid JSON.</summary>
        public static bool TryParseStringLiteral(string literal, out string value)
        {
            value = null;
            if (literal == null || literal.Length < 2 || literal[0] != '"') return false;
            var r = new Reader(literal);
            try
            {
                var s = r.ReadString();
                r.SkipWs();
                if (r.Pos != literal.Length) return false;
                value = s;
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private sealed class Reader
        {
            private readonly string _s;
            public int Pos;

            public Reader(string s)
            {
                _s = s;
            }

            public void SkipWs()
            {
                while (Pos < _s.Length)
                {
                    char c = _s[Pos];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r') Pos++;
                    else break;
                }
            }

            private JsonException Error(string what) => new JsonException(what + " at position " + Pos);

            public object ReadValue(int depth)
            {
                if (depth > MaxDepth) throw Error("Too deep");
                if (Pos >= _s.Length) throw Error("Unexpected end of JSON input");
                char c = _s[Pos];
                switch (c)
                {
                    case '{': return ReadObject(depth);
                    case '[': return ReadArray(depth);
                    case '"': return ReadString();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                        throw Error("Unexpected token " + c);
                }
            }

            private void Expect(string word)
            {
                if (string.CompareOrdinal(_s, Pos, word, 0, word.Length) != 0) throw Error("Unexpected token");
                Pos += word.Length;
            }

            private OuiObject ReadObject(int depth)
            {
                var o = new OuiObject();
                Pos++;
                SkipWs();
                if (Pos < _s.Length && _s[Pos] == '}')
                {
                    Pos++;
                    return o;
                }
                while (true)
                {
                    SkipWs();
                    if (Pos >= _s.Length || _s[Pos] != '"') throw Error("Expected string key");
                    var key = ReadString();
                    SkipWs();
                    if (Pos >= _s.Length || _s[Pos] != ':') throw Error("Expected ':'");
                    Pos++;
                    SkipWs();
                    o[key] = ReadValue(depth + 1);
                    SkipWs();
                    if (Pos >= _s.Length) throw Error("Unexpected end of JSON input");
                    if (_s[Pos] == ',') { Pos++; continue; }
                    if (_s[Pos] == '}') { Pos++; return o; }
                    throw Error("Expected ',' or '}'");
                }
            }

            private OuiList ReadArray(int depth)
            {
                var a = new OuiList();
                Pos++;
                SkipWs();
                if (Pos < _s.Length && _s[Pos] == ']')
                {
                    Pos++;
                    return a;
                }
                while (true)
                {
                    SkipWs();
                    a.Add(ReadValue(depth + 1));
                    SkipWs();
                    if (Pos >= _s.Length) throw Error("Unexpected end of JSON input");
                    if (_s[Pos] == ',') { Pos++; continue; }
                    if (_s[Pos] == ']') { Pos++; return a; }
                    throw Error("Expected ',' or ']'");
                }
            }

            public string ReadString()
            {
                if (_s[Pos] != '"') throw Error("Expected string");
                Pos++;
                StringBuilder sb = null;
                int runStart = Pos;
                while (true)
                {
                    if (Pos >= _s.Length) throw Error("Unterminated string");
                    char c = _s[Pos];
                    if (c == '"')
                    {
                        string result;
                        if (sb == null) result = _s.Substring(runStart, Pos - runStart);
                        else
                        {
                            sb.Append(_s, runStart, Pos - runStart);
                            result = sb.ToString();
                        }
                        Pos++;
                        return result;
                    }
                    if (c < 0x20) throw Error("Bad control character in string literal");
                    if (c != '\\')
                    {
                        Pos++;
                        continue;
                    }
                    if (sb == null) sb = new StringBuilder();
                    sb.Append(_s, runStart, Pos - runStart);
                    Pos++;
                    if (Pos >= _s.Length) throw Error("Unterminated string");
                    char e = _s[Pos++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                        {
                            if (Pos + 4 > _s.Length) throw Error("Bad Unicode escape");
                            int code = 0;
                            for (int i = 0; i < 4; i++)
                            {
                                char h = _s[Pos + i];
                                int d = h >= '0' && h <= '9' ? h - '0'
                                    : h >= 'a' && h <= 'f' ? h - 'a' + 10
                                    : h >= 'A' && h <= 'F' ? h - 'A' + 10 : -1;
                                if (d < 0) throw Error("Bad Unicode escape");
                                code = code * 16 + d;
                            }
                            Pos += 4;
                            sb.Append((char)code);
                            break;
                        }
                        default:
                            throw Error("Bad escaped character");
                    }
                    runStart = Pos;
                }
            }

            private double ReadNumber()
            {
                int start = Pos;
                if (_s[Pos] == '-') Pos++;
                if (Pos >= _s.Length) throw Error("No number after minus sign");
                if (_s[Pos] == '0') Pos++;
                else if (_s[Pos] >= '1' && _s[Pos] <= '9')
                {
                    while (Pos < _s.Length && _s[Pos] >= '0' && _s[Pos] <= '9') Pos++;
                }
                else throw Error("Bad number");
                if (Pos < _s.Length && _s[Pos] == '.')
                {
                    Pos++;
                    int f = Pos;
                    while (Pos < _s.Length && _s[Pos] >= '0' && _s[Pos] <= '9') Pos++;
                    if (Pos == f) throw Error("Unterminated fractional number");
                }
                if (Pos < _s.Length && (_s[Pos] == 'e' || _s[Pos] == 'E'))
                {
                    Pos++;
                    if (Pos < _s.Length && (_s[Pos] == '+' || _s[Pos] == '-')) Pos++;
                    int f = Pos;
                    while (Pos < _s.Length && _s[Pos] >= '0' && _s[Pos] <= '9') Pos++;
                    if (Pos == f) throw Error("Exponent part is missing a number");
                }
                return Ecma.StringToNumber(_s.Substring(start, Pos - start));
            }
        }

        // ─── Writer ──────────────────────────────────────────────────────────

        /// <summary>
        /// <c>JSON.stringify(value, null, indent)</c> for the value model. NaN and Infinity write
        /// null, as in JavaScript. Values outside the model (elements, plans) write via
        /// <paramref name="convert"/> when given, else null.
        /// </summary>
        public static string Stringify(object value, int indent = 0, Func<object, object> convert = null)
        {
            var sb = new StringBuilder();
            Write(sb, value, indent, 0, convert);
            return sb.ToString();
        }

        private static void Newline(StringBuilder sb, int indent, int level)
        {
            if (indent <= 0) return;
            sb.Append('\n');
            sb.Append(' ', indent * level);
        }

        private static void Write(StringBuilder sb, object value, int indent, int level, Func<object, object> convert)
        {
            if (level > MaxDepth) throw new JsonException("Too deep to stringify");
            switch (value)
            {
                case null:
                    sb.Append("null");
                    return;
                case string s:
                    Quote(sb, s);
                    return;
                case bool b:
                    sb.Append(b ? "true" : "false");
                    return;
                case OuiList list:
                {
                    if (list.Count == 0)
                    {
                        sb.Append("[]");
                        return;
                    }
                    sb.Append('[');
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        Newline(sb, indent, level + 1);
                        Write(sb, list[i], indent, level + 1, convert);
                    }
                    Newline(sb, indent, level);
                    sb.Append(']');
                    return;
                }
                case OuiObject obj:
                {
                    if (obj.Count == 0)
                    {
                        sb.Append("{}");
                        return;
                    }
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in obj)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Newline(sb, indent, level + 1);
                        Quote(sb, kv.Key);
                        sb.Append(indent > 0 ? ": " : ":");
                        Write(sb, kv.Value, indent, level + 1, convert);
                    }
                    Newline(sb, indent, level);
                    sb.Append('}');
                    return;
                }
                default:
                    if (Ecma.IsNumber(value))
                    {
                        var d = Ecma.AsDouble(value);
                        sb.Append(double.IsNaN(d) || double.IsInfinity(d) ? "null" : Ecma.NumberToString(d));
                        return;
                    }
                    if (convert != null)
                    {
                        var converted = convert(value);
                        if (!ReferenceEquals(converted, value))
                        {
                            Write(sb, converted, indent, level, convert);
                            return;
                        }
                    }
                    sb.Append("null");
                    return;
            }
        }

        /// <summary><c>JSON.stringify(string)</c>.</summary>
        public static string Quote(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            Quote(sb, s);
            return sb.ToString();
        }

        private static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            AppendU(sb, c);
                        }
                        else if (char.IsHighSurrogate(c))
                        {
                            if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                            {
                                sb.Append(c);
                                sb.Append(s[++i]);
                            }
                            else AppendU(sb, c);
                        }
                        else if (char.IsLowSurrogate(c)) AppendU(sb, c);
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        private static void AppendU(StringBuilder sb, char c)
        {
            sb.Append("\\u");
            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
        }

        // ─── Deep equality with JSON semantics ───────────────────────────────

        /// <summary>
        /// Deep equality of two JSON values as <c>isDeepStrictEqual(JSON.parse(JSON.stringify(a)), ...)</c>
        /// would see them: object key order is ignored, NaN and Infinity read as null.
        /// </summary>
        public static bool DeepEquals(object a, object b)
        {
            a = NormalizeNumber(a);
            b = NormalizeNumber(b);
            if (a == null || b == null) return a == null && b == null;
            if (Ecma.IsNumber(a) && Ecma.IsNumber(b)) return Ecma.AsDouble(a) == Ecma.AsDouble(b);
            if (a is string sa && b is string sb) return string.Equals(sa, sb, StringComparison.Ordinal);
            if (a is bool ba && b is bool bb) return ba == bb;
            if (a is OuiList la && b is OuiList lb)
            {
                if (la.Count != lb.Count) return false;
                for (int i = 0; i < la.Count; i++)
                    if (!DeepEquals(la[i], lb[i])) return false;
                return true;
            }
            if (a is OuiObject oa && b is OuiObject ob)
            {
                if (oa.Count != ob.Count) return false;
                foreach (var kv in oa)
                {
                    if (!ob.TryGetValue(kv.Key, out var other)) return false;
                    if (!DeepEquals(kv.Value, other)) return false;
                }
                return true;
            }
            return false;
        }

        private static object NormalizeNumber(object v)
        {
            if (!Ecma.IsNumber(v)) return v;
            var d = Ecma.AsDouble(v);
            return double.IsNaN(d) || double.IsInfinity(d) ? null : (object)d;
        }
    }
}
