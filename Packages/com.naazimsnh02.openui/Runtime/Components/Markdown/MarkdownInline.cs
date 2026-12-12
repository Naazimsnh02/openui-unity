using System;
using System.Text;

namespace OpenUI.Components
{
    /// <summary>Theme colors baked into rich text (UI Toolkit rich text cannot read USS variables).</summary>
    public struct MdPalette
    {
        public string Link;
        public string CodeText;
        public string CodeBackground;

        public static MdPalette Default => new MdPalette { Link = "#818CF8", CodeText = "#E4E4E7", CodeBackground = "#FFFFFF1A" };
    }

    /// <summary>
    /// Converts inline markdown (bold, italic, strikethrough, inline code, links, autolinks) to
    /// UI Toolkit rich text. Streaming-tolerant: an opener with no closer yet ("**bol") formats to
    /// the end of the text, so text is bold while it streams instead of flashing asterisks.
    /// Source text is escaped, so a stray "&lt;b&gt;" in an answer is shown, not interpreted.
    /// </summary>
    public static class MarkdownInline
    {
        private const int MaxDepth = 6;

        /// <summary>Rich text for text that may still be streaming (unfinished spans are closed).</summary>
        public static string ToRichText(string text, MdPalette palette) => ToRichText(text, palette, true);

        /// <summary>
        /// Rich text. With <paramref name="autoClose"/> (the tail of a streaming answer) an unclosed
        /// <c>**bold</c>, <c>`code</c> or <c>[link](ur</c> is formatted to the end and a bare trailing
        /// delimiter is hidden; without it (finished text) they stay literal, as in CommonMark.
        /// </summary>
        public static string ToRichText(string text, MdPalette palette, bool autoClose)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length + 16);
            Render(text, 0, text.Length, sb, palette, 0, autoClose);
            return sb.ToString();
        }

        /// <summary>
        /// Link targets that may become an <c>open_url</c> action: http, https and mailto only.
        /// Anything else (javascript:, file:, data:, custom schemes, relative paths) renders as text.
        /// </summary>
        public static bool IsSafeUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            url = url.Trim();
            return url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Strips formatting: plain text for measurement, accessibility and tests.</summary>
        public static string ToPlainText(string text)
        {
            var rich = ToRichText(text, MdPalette.Default);
            var sb = new StringBuilder(rich.Length);
            bool noparse = false;
            for (int i = 0; i < rich.Length; i++)
            {
                if (rich[i] == '<')
                {
                    int end = rich.IndexOf('>', i);
                    if (end > i)
                    {
                        var tag = rich.Substring(i + 1, end - i - 1);
                        if (tag == "noparse") { noparse = true; i = end; continue; }
                        if (tag == "/noparse") { noparse = false; i = end; continue; }
                        if (!noparse) { i = end; continue; }
                    }
                }
                sb.Append(rich[i]);
            }
            return sb.ToString();
        }

        private static void Render(string s, int start, int end, StringBuilder sb, MdPalette p, int depth, bool ac)
        {
            int i = start;
            int textStart = i;

            void FlushText(int upTo)
            {
                if (upTo > textStart) AppendEscaped(sb, s, textStart, upTo - textStart);
            }

            while (i < end)
            {
                char c = s[i];

                // Backslash escape.
                if (c == '\\' && i + 1 < end && IsPunct(s[i + 1]))
                {
                    FlushText(i);
                    AppendEscaped(sb, s, i + 1, 1);
                    i += 2;
                    textStart = i;
                    continue;
                }

                // Inline code: `x` or ``x``; unclosed runs to the end.
                if (c == '`')
                {
                    int n = Run(s, i, end, '`');
                    int close = FindRun(s, i + n, end, '`', n);
                    if (close < 0 && !ac)
                    {
                        i += n; // finished text: an unmatched backtick run is literal
                        continue;
                    }
                    FlushText(i);
                    int contentEnd = close >= 0 ? close : end;
                    var code = s.Substring(i + n, contentEnd - (i + n));
                    if (n > 1 && code.Length > 1 && code[0] == ' ' && code[code.Length - 1] == ' ') code = code.Substring(1, code.Length - 2);
                    AppendCode(sb, code, p);
                    i = close >= 0 ? close + n : end;
                    textStart = i;
                    continue;
                }

                if (depth < MaxDepth)
                {
                    // Images ![alt](url): drawn as a link with the alt text.
                    if (c == '!' && i + 1 < end && s[i + 1] == '[' && TryLink(s, i + 1, end, out int ltEnd, out int lbEnd, out string url0, out bool complete0) && (complete0 || ac))
                    {
                        FlushText(i);
                        AppendLink(sb, s, i + 2, lbEnd, url0, complete0, p, depth, ac);
                        i = ltEnd;
                        textStart = i;
                        continue;
                    }

                    // Links [text](url).
                    if (c == '[' && TryLink(s, i, end, out int linkEnd, out int labelEnd, out string url, out bool complete) && (complete || ac))
                    {
                        FlushText(i);
                        AppendLink(sb, s, i + 1, labelEnd, url, complete, p, depth, ac);
                        i = linkEnd;
                        textStart = i;
                        continue;
                    }

                    // Autolinks <https://...> and bare URLs.
                    if (c == '<' && i + 1 < end && StartsWithUrl(s, i + 1, end))
                    {
                        int close = s.IndexOf('>', i + 1, end - i - 1);
                        if (close > 0)
                        {
                            FlushText(i);
                            var u = s.Substring(i + 1, close - i - 1);
                            AppendUrl(sb, u, p);
                            i = close + 1;
                            textStart = i;
                            continue;
                        }
                    }
                    if ((c == 'h' || c == 'w') && (i == start || !char.IsLetterOrDigit(s[i - 1])) && StartsWithUrl(s, i, end))
                    {
                        int e = i;
                        while (e < end && !char.IsWhiteSpace(s[e]) && s[e] != '<' && s[e] != '>' && s[e] != '"') e++;
                        while (e > i && ".,;:!?)]*_'".IndexOf(s[e - 1]) >= 0) e--;
                        FlushText(i);
                        var u = s.Substring(i, e - i);
                        AppendUrl(sb, u.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + u : u, p, u);
                        i = e;
                        textStart = i;
                        continue;
                    }

                    // Emphasis: ** __ * _ ~~
                    if (c == '*' || c == '_' || c == '~')
                    {
                        int n = Run(s, i, end, c);
                        if (c == '~' && n < 2)
                        {
                            i++;
                            continue;
                        }
                        int use = c == '~' ? 2 : Math.Min(n, 3);
                        bool canOpen = i + use < end && !char.IsWhiteSpace(s[i + use]);
                        if (c == '_' && i > start && char.IsLetterOrDigit(s[i - 1])) canOpen = false;
                        bool afterWord = i > start && char.IsLetterOrDigit(s[i - 1]);
                        bool atTail = i + use >= end && !afterWord;
                        if (canOpen)
                        {
                            int close = FindCloser(s, i + use, end, c, use);
                            // Unclosed: format to the end (streaming), except intraword ("5*3") and "_".
                            if (close >= 0 || ac && c != '_' && !afterWord)
                            {
                                FlushText(i);
                                int innerEnd = close >= 0 ? close : end;
                                Open(sb, c, use);
                                Render(s, i + use, innerEnd, sb, p, depth + 1, ac);
                                Close(sb, c, use);
                                i = close >= 0 ? close + use : end;
                                textStart = i;
                                continue;
                            }
                        }
                        else if (ac && atTail && c != '_')
                        {
                            // A delimiter just arrived with nothing after it yet: hide it while streaming.
                            FlushText(i);
                            i = end;
                            textStart = i;
                            continue;
                        }
                        i += n;
                        continue;
                    }
                }

                i++;
            }
            FlushText(end);
        }

        private static void Open(StringBuilder sb, char c, int n)
        {
            if (c == '~') sb.Append("<s>");
            else if (n == 1) sb.Append("<i>");
            else if (n == 2) sb.Append("<b>");
            else sb.Append("<b><i>");
        }

        private static void Close(StringBuilder sb, char c, int n)
        {
            if (c == '~') sb.Append("</s>");
            else if (n == 1) sb.Append("</i>");
            else if (n == 2) sb.Append("</b>");
            else sb.Append("</i></b>");
        }

        /// <summary>Closer: same run length, preceded by non-space, not inside code.</summary>
        private static int FindCloser(string s, int from, int end, char c, int n)
        {
            int i = from;
            while (i < end)
            {
                char ch = s[i];
                if (ch == '\\') { i += 2; continue; }
                if (ch == '`')
                {
                    int r = Run(s, i, end, '`');
                    int close = FindRun(s, i + r, end, '`', r);
                    i = close >= 0 ? close + r : end;
                    continue;
                }
                if (ch == c)
                {
                    int r = Run(s, i, end, c);
                    bool precededBySpace = char.IsWhiteSpace(s[i - 1]);
                    if (!precededBySpace)
                    {
                        if (r == n)
                        {
                            if (c != '_' || i + r >= end || !char.IsLetterOrDigit(s[i + r])) return i;
                        }
                        else if (r > n && n == 1 && c != '~')
                        {
                            // "*a **b***": the last char of the run closes the italic.
                            return i + r - 1;
                        }
                        else if (r == 3 && n == 2)
                        {
                            return i + 1;
                        }
                    }
                    i += r;
                    continue;
                }
                i++;
            }
            return -1;
        }

        private static bool TryLink(string s, int open, int end, out int linkEnd, out int labelEnd, out string url, out bool complete)
        {
            linkEnd = labelEnd = -1;
            url = null;
            complete = false;
            int depth = 0;
            int i = open;
            for (; i < end; i++)
            {
                if (s[i] == '\\') { i++; continue; }
                if (s[i] == '[') depth++;
                else if (s[i] == ']' && --depth == 0) break;
            }
            if (i >= end) return false; // "[text" without "]" stays literal
            labelEnd = i;
            if (i + 1 >= end)
            {
                return false; // "[x]" with no url (yet): literal
            }
            if (s[i + 1] != '(') return false;
            int close = s.IndexOf(')', i + 2, end - i - 2);
            if (close < 0)
            {
                // "[text](https://exa" while streaming: show the label as a link-in-progress.
                url = s.Substring(i + 2, end - i - 2).Trim();
                linkEnd = end;
                complete = false;
                return true;
            }
            url = s.Substring(i + 2, close - i - 2).Trim();
            int space = url.IndexOf(' ');
            if (space > 0) url = url.Substring(0, space); // [x](url "title")
            if (url.StartsWith("<", StringComparison.Ordinal) && url.EndsWith(">", StringComparison.Ordinal)) url = url.Substring(1, url.Length - 2);
            linkEnd = close + 1;
            complete = true;
            return true;
        }

        private static void AppendLink(StringBuilder sb, string s, int labelStart, int labelEnd, string url, bool complete, MdPalette p, int depth, bool ac)
        {
            if (complete && IsSafeUrl(url))
            {
                sb.Append("<link=\"").Append(AttrSafe(url)).Append("\">");
                sb.Append("<color=").Append(p.Link).Append("><u>");
                Render(s, labelStart, labelEnd, sb, p, depth + 1, ac);
                sb.Append("</u></color></link>");
            }
            else if (complete)
            {
                // Unsafe or empty target: the label as plain text, never a clickable link.
                Render(s, labelStart, labelEnd, sb, p, depth + 1, ac);
            }
            else
            {
                sb.Append("<color=").Append(p.Link).Append('>');
                Render(s, labelStart, labelEnd, sb, p, depth + 1, ac);
                sb.Append("</color>");
            }
        }

        private static void AppendUrl(StringBuilder sb, string url, MdPalette p, string label = null)
        {
            sb.Append("<link=\"").Append(AttrSafe(url)).Append("\">");
            sb.Append("<color=").Append(p.Link).Append("><u>");
            AppendEscaped(sb, label ?? url, 0, (label ?? url).Length);
            sb.Append("</u></color></link>");
        }

        private static void AppendCode(StringBuilder sb, string code, MdPalette p)
        {
            if (code.Length == 0) return;
            // A chip at 92% size, like react-ui's inline code. Not JetBrains Mono: in Unity 6.6 UI Toolkit
            // a <font="..."> font asset is measured but its glyphs do not draw (blank chip).
            sb.Append("<mark=").Append(p.CodeBackground).Append("><color=").Append(p.CodeText).Append('>');
            sb.Append("<size=92%>");
            sb.Append('\u2009');
            AppendEscaped(sb, code, 0, code.Length);
            sb.Append('\u2009');
            sb.Append("</size></color></mark>");
        }

        private static string AttrSafe(string url) => url.Replace("\"", "%22").Replace("<", "%3C").Replace(">", "%3E");

        /// <summary>Appends literal text; '&lt;' is wrapped in noparse so it never starts a tag.</summary>
        internal static void AppendEscaped(StringBuilder sb, string s, int start, int length)
        {
            for (int k = start; k < start + length; k++)
            {
                char ch = s[k];
                if (ch == '<') sb.Append("<noparse><</noparse>");
                else sb.Append(ch);
            }
        }

        /// <summary>Escapes plain text for a rich-text label.</summary>
        public static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('<') < 0) return s ?? "";
            var sb = new StringBuilder(s.Length + 16);
            AppendEscaped(sb, s, 0, s.Length);
            return sb.ToString();
        }

        private static bool StartsWithUrl(string s, int i, int end)
        {
            return Has(s, i, end, "https://") || Has(s, i, end, "http://") || Has(s, i, end, "www.");
        }

        private static bool Has(string s, int i, int end, string prefix) =>
            end - i > prefix.Length && string.CompareOrdinal(s, i, prefix, 0, prefix.Length) == 0;

        private static int Run(string s, int i, int end, char c)
        {
            int n = 0;
            while (i + n < end && s[i + n] == c) n++;
            return n;
        }

        private static int FindRun(string s, int from, int end, char c, int n)
        {
            int i = from;
            while (i < end)
            {
                if (s[i] == c)
                {
                    int r = Run(s, i, end, c);
                    if (r == n) return i;
                    i += r;
                }
                else i++;
            }
            return -1;
        }

        private static bool IsPunct(char c) => "\\`*_{}[]()#+-.!|~<>\"'$".IndexOf(c) >= 0;
    }
}
