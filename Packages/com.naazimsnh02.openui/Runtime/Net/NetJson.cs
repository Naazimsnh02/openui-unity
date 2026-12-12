using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenUI.Net
{
    /// <summary>
    /// Minimal JSON reader and writer for the transport layer. Objects parse to
    /// <c>Dictionary&lt;string, object&gt;</c>, arrays to <c>List&lt;object&gt;</c>, numbers to
    /// <c>long</c> when integral and <c>double</c> otherwise.
    /// Internal on purpose: to be consolidated with <c>OpenUI.Lang.Json</c> later.
    /// </summary>
    internal static class NetJson
    {
        // ---------- Reading ----------

        public static object Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            var reader = new Reader(text);
            reader.SkipWs();
            var value = reader.ReadValue();
            reader.SkipWs();
            if (!reader.AtEnd) throw new FormatException("Unexpected trailing characters in JSON at " + reader.Pos);
            return value;
        }

        public static bool TryParse(string text, out object value)
        {
            try { value = Parse(text); return true; }
            catch (FormatException) { value = null; return false; }
        }

        public static object Get(object node, string key)
        {
            return node is Dictionary<string, object> d && d.TryGetValue(key, out var v) ? v : null;
        }

        public static object Path(object node, params string[] keys)
        {
            foreach (var k in keys)
            {
                if (node == null) return null;
                node = Get(node, k);
            }
            return node;
        }

        public static string GetString(object node, params string[] keys) => Path(node, keys) as string;

        public static long? GetLong(object node, params string[] keys)
        {
            switch (Path(node, keys))
            {
                case long l: return l;
                case double d: return (long)d;
                default: return null;
            }
        }

        private sealed class Reader
        {
            private readonly string _s;
            public int Pos;
            public Reader(string s) { _s = s; }
            public bool AtEnd => Pos >= _s.Length;

            public void SkipWs()
            {
                while (Pos < _s.Length && (_s[Pos] == ' ' || _s[Pos] == '\t' || _s[Pos] == '\n' || _s[Pos] == '\r')) Pos++;
            }

            private char Peek() => Pos < _s.Length ? _s[Pos] : '\0';

            private FormatException Error(string what) => new FormatException(what + " in JSON at " + Pos);

            public object ReadValue()
            {
                if (AtEnd) throw Error("Unexpected end");
                char c = _s[Pos];
                switch (c)
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadString();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                        throw Error("Unexpected character '" + c + "'");
                }
            }

            private void Expect(string word)
            {
                if (string.CompareOrdinal(_s, Pos, word, 0, word.Length) != 0) throw Error("Expected " + word);
                Pos += word.Length;
            }

            private Dictionary<string, object> ReadObject()
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                Pos++;
                SkipWs();
                if (Peek() == '}') { Pos++; return result; }
                while (true)
                {
                    SkipWs();
                    if (Peek() != '"') throw Error("Expected property name");
                    var key = ReadString();
                    SkipWs();
                    if (Peek() != ':') throw Error("Expected ':'");
                    Pos++;
                    SkipWs();
                    result[key] = ReadValue();
                    SkipWs();
                    var c = Peek();
                    Pos++;
                    if (c == ',') continue;
                    if (c == '}') return result;
                    throw Error("Expected ',' or '}'");
                }
            }

            private List<object> ReadArray()
            {
                var result = new List<object>();
                Pos++;
                SkipWs();
                if (Peek() == ']') { Pos++; return result; }
                while (true)
                {
                    SkipWs();
                    result.Add(ReadValue());
                    SkipWs();
                    var c = Peek();
                    Pos++;
                    if (c == ',') continue;
                    if (c == ']') return result;
                    throw Error("Expected ',' or ']'");
                }
            }

            private string ReadString()
            {
                Pos++; // opening quote
                StringBuilder sb = null;
                int start = Pos;
                while (true)
                {
                    if (AtEnd) throw Error("Unterminated string");
                    char c = _s[Pos];
                    if (c == '"')
                    {
                        string tail = _s.Substring(start, Pos - start);
                        Pos++;
                        return sb == null ? tail : sb.Append(tail).ToString();
                    }
                    if (c == '\\')
                    {
                        sb ??= new StringBuilder();
                        sb.Append(_s, start, Pos - start);
                        Pos++;
                        if (AtEnd) throw Error("Unterminated escape");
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
                                if (Pos + 4 > _s.Length) throw Error("Bad unicode escape");
                                sb.Append((char)int.Parse(_s.Substring(Pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                                Pos += 4;
                                break;
                            default: throw Error("Bad escape '\\" + e + "'");
                        }
                        start = Pos;
                        continue;
                    }
                    Pos++;
                }
            }

            private object ReadNumber()
            {
                int start = Pos;
                bool isFloat = false;
                if (Peek() == '-') Pos++;
                while (!AtEnd)
                {
                    char c = _s[Pos];
                    if (c >= '0' && c <= '9') { Pos++; continue; }
                    if (c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') { isFloat = true; Pos++; continue; }
                    break;
                }
                var token = _s.Substring(start, Pos - start);
                if (!isFloat && long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l)) return l;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
                throw Error("Bad number '" + token + "'");
            }
        }

        // ---------- Writing ----------

        public static string Quote(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            WriteString(sb, s);
            return sb.ToString();
        }

        public static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20 || c == (char)0x2028 || c == (char)0x2029)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        /// <summary>
        /// Serializes dictionaries (in insertion order), lists, strings, numbers, booleans and null.
        /// Use <see cref="JsonObject"/> when key order matters.
        /// </summary>
        public static string Serialize(object value)
        {
            var sb = new StringBuilder();
            Write(sb, value);
            return sb.ToString();
        }

        public static void Write(StringBuilder sb, object value)
        {
            switch (value)
            {
                case null: sb.Append("null"); break;
                case string s: WriteString(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); break;
                case float f: sb.Append(((double)f).ToString("R", CultureInfo.InvariantCulture)); break;
                case double d: sb.Append(d.ToString("R", CultureInfo.InvariantCulture)); break;
                case JsonObject o: o.WriteTo(sb); break;
                case IDictionary<string, object> dict:
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in dict)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        WriteString(sb, kv.Key);
                        sb.Append(':');
                        Write(sb, kv.Value);
                    }
                    sb.Append('}');
                    break;
                }
                case System.Collections.IEnumerable list:
                {
                    sb.Append('[');
                    bool first = true;
                    foreach (var item in list)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Write(sb, item);
                    }
                    sb.Append(']');
                    break;
                }
                default: throw new ArgumentException("Cannot serialize " + value.GetType().Name);
            }
        }
    }

    /// <summary>An ordered JSON object for building request bodies with a stable key order.</summary>
    internal sealed class JsonObject
    {
        private readonly List<KeyValuePair<string, object>> _items = new List<KeyValuePair<string, object>>();

        public JsonObject Add(string key, object value)
        {
            _items.Add(new KeyValuePair<string, object>(key, value));
            return this;
        }

        public void WriteTo(StringBuilder sb)
        {
            sb.Append('{');
            for (int i = 0; i < _items.Count; i++)
            {
                if (i > 0) sb.Append(',');
                NetJson.WriteString(sb, _items[i].Key);
                sb.Append(':');
                NetJson.Write(sb, _items[i].Value);
            }
            sb.Append('}');
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            WriteTo(sb);
            return sb.ToString();
        }
    }
}
