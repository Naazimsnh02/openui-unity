// Port of lang-core/src/message.ts @ d347e54
// The OpenUI message protocol (spec section 7): marker lines around a stored response,
// e.g. `]]>openui:content?library=x`, `]]>openui:context`, `]]>openui:end`.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenUI.Lang
{
    /// <summary>A stored message split into its parts.</summary>
    public sealed class ParsedMessage
    {
        /// <summary>Body of the last <c>content</c> section, or the whole text when there is none.</summary>
        public string Content = "";
        /// <summary>Body of the <c>context</c> section: parsed JSON, else raw text. Null when absent.</summary>
        public object Context;
        /// <summary>String attributes of the winning <c>content</c> marker, in order.</summary>
        public OuiObject Attributes = new OuiObject();
        /// <summary>An <c>end</c> line follows the winning <c>content</c> section.</summary>
        public bool End;
    }

    public static class MessageProtocol
    {
        public const string Prefix = "]]>openui:";

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
        private static readonly Regex Marker = new Regex(@"^\]\]>openui:([a-z]+)(?:\?([^\r\n  ]*))?\z", RegexOptions.CultureInvariant, Timeout);
        // A regenerated response writes its content line right after the cut-off text, with no
        // newline before it. Start it on its own line so the last content wins.
        private static readonly Regex Retry = new Regex(@"([^\n])(?=\]\]>openui:content(?:\?|\r?\n|\z))", RegexOptions.CultureInvariant, Timeout);
        // While streaming, hold back a mid-line `]]>openui:con` that may become a content line.
        private static readonly Regex RetryCut = new Regex(@"[^\n](\]\]>[a-z:]*)\z", RegexOptions.CultureInvariant, Timeout);

        private sealed class Section
        {
            public string Kind;
            public OuiObject Attributes = new OuiObject();
            public List<string> Lines = new List<string>();
        }

        /// <summary>Splits a stored message into its content, context, attributes and end flag.</summary>
        /// <param name="streaming">Hold back a last line that may be a marker cut mid-stream.</param>
        public static ParsedMessage Parse(string raw, bool streaming = false)
        {
            raw = raw ?? "";
            // No marker: all content, except a streaming last line that may still become one
            if (raw.IndexOf("]]>", StringComparison.Ordinal) < 0)
            {
                int nl = raw.LastIndexOf('\n');
                var lastLine = raw.Substring(nl + 1);
                bool held0 = streaming && lastLine.Length > 0 && Prefix.StartsWith(lastLine, StringComparison.Ordinal);
                var content = held0 ? TrimCr(raw.Substring(0, Math.Max(nl, 0))) : raw;
                return new ParsedMessage { Content = content };
            }

            var text = Retry.Replace(raw, "$1\n");
            if (streaming)
            {
                var cut = RetryCut.Match(text);
                if (cut.Success && (Prefix + "content").StartsWith(cut.Groups[1].Value, StringComparison.Ordinal))
                    text = text.Substring(0, cut.Index + 1);
            }
            var lines = new List<string>(text.Split('\n'));
            var last = lines[lines.Count - 1];
            bool held = streaming && last.Length > 0 &&
                        (last.StartsWith(Prefix, StringComparison.Ordinal) || Prefix.StartsWith(last, StringComparison.Ordinal));
            if (held) lines.RemoveAt(lines.Count - 1);

            var sections = new List<Section> { new Section() };
            // The newline (and its \r) before a marker is not part of the body.
            void Close()
            {
                var body = sections[sections.Count - 1].Lines;
                if (body.Count > 0) body[body.Count - 1] = TrimCr(body[body.Count - 1]);
            }
            int endAt = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var match = Marker.Match(TrimCr(line));
                if (!match.Success)
                {
                    sections[sections.Count - 1].Lines.Add(line);
                    continue;
                }
                Close();
                if (match.Groups[1].Value == "end")
                {
                    endAt = sections.Count - 1;
                    if (i == lines.Count - 2 && lines[i + 1].Length == 0) break;
                    continue;
                }
                sections.Add(new Section
                {
                    Kind = match.Groups[1].Value,
                    Attributes = ReadAttributes(match.Groups[2].Success ? match.Groups[2].Value : ""),
                });
            }
            if (held) Close();

            // Last content wins; text before the first marker is content only when there is none.
            int win = 0, ctx = -1;
            for (int i = 0; i < sections.Count; i++)
            {
                if (sections[i].Kind == "content") win = i;
                if (sections[i].Kind == "context") ctx = i;
            }
            object context = null;
            if (ctx > win)
            {
                var rawContext = string.Join("\n", sections[ctx].Lines);
                // Not JSON (yet): keep the raw text.
                context = Json.TryParse(rawContext, out var parsed) ? parsed : rawContext;
            }
            var winner = sections[win];
            return new ParsedMessage
            {
                Content = string.Join("\n", winner.Lines),
                Context = context,
                Attributes = winner.Attributes,
                // Like context, an end before the winning content belongs to an earlier attempt.
                End = endAt >= win,
            };
        }

        /// <summary>Writes a stored message with its marker lines.</summary>
        /// <param name="context">Written as is when a string, else as JSON. Omitted when null.</param>
        public static string Build(string content, object context = null, OuiObject attributes = null, bool end = false)
        {
            var query = new StringBuilder();
            if (attributes != null)
            {
                foreach (var kv in attributes)
                {
                    if (query.Length > 0) query.Append('&');
                    query.Append(Encode(kv.Key)).Append('=').Append(Encode(kv.Value as string ?? Ecma.ToJsString(kv.Value)));
                }
            }
            var sb = new StringBuilder();
            sb.Append(Prefix).Append("content");
            if (query.Length > 0) sb.Append('?').Append(query);
            sb.Append('\n').Append(content ?? "");
            if (context != null)
                sb.Append('\n').Append(Prefix).Append("context\n").Append(context as string ?? Json.Stringify(context));
            if (end) sb.Append('\n').Append(Prefix).Append("end");
            return sb.ToString();
        }

        public static string Build(ParsedMessage message) =>
            Build(message.Content, message.Context, message.Attributes, message.End);

        private static string TrimCr(string s) => s.Length > 0 && s[s.Length - 1] == '\r' ? s.Substring(0, s.Length - 1) : s;

        private static OuiObject ReadAttributes(string query)
        {
            var output = new OuiObject();
            foreach (var pair in query.Split('&'))
            {
                int eq = pair.IndexOf('=');
                var key = Decode(eq == -1 ? pair : pair.Substring(0, eq));
                if (key.Length > 0) output[key] = eq == -1 ? "" : Decode(pair.Substring(eq + 1));
            }
            return output;
        }

        /// <summary>The bytes URLSearchParams writes: unreserved <c>A-Z a-z 0-9 * - . _</c>, space as +.</summary>
        private static string Encode(string s)
        {
            var sb = new StringBuilder();
            foreach (var b in Encoding.UTF8.GetBytes(s ?? ""))
            {
                char c = (char)b;
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ||
                    c == '*' || c == '-' || c == '.' || c == '_')
                    sb.Append(c);
                else if (c == ' ') sb.Append('+');
                else sb.Append('%').Append(((int)b).ToString("X2"));
            }
            return sb.ToString();
        }

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        /// <summary><c>decodeURIComponent</c> after + to space; malformed input comes back unchanged.</summary>
        private static string Decode(string s)
        {
            var text = s.Replace('+', ' ');
            if (text.IndexOf('%') < 0) return text;
            try
            {
                var sb = new StringBuilder();
                var bytes = new List<byte>();
                for (int i = 0; i < text.Length; i++)
                {
                    if (text[i] == '%')
                    {
                        if (i + 2 >= text.Length || !IsHex(text[i + 1]) || !IsHex(text[i + 2])) return s;
                        bytes.Add(Convert.ToByte(text.Substring(i + 1, 2), 16));
                        i += 2;
                        continue;
                    }
                    if (bytes.Count > 0)
                    {
                        sb.Append(StrictUtf8.GetString(bytes.ToArray()));
                        bytes.Clear();
                    }
                    sb.Append(text[i]);
                }
                if (bytes.Count > 0) sb.Append(StrictUtf8.GetString(bytes.ToArray()));
                return sb.ToString();
            }
            catch (ArgumentException)
            {
                return s;
            }
        }

        private static bool IsHex(char c) => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
    }
}
