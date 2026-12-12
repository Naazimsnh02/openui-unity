using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenUI.Components
{
    public enum MdBlockKind
    {
        Paragraph,
        Heading,
        Code,
        List,
        Quote,
        Table,
        Rule,
        Image,
    }

    public enum MdAlign
    {
        Left,
        Center,
        Right,
    }

    /// <summary>One block of parsed markdown. Inline text stays raw; <see cref="MarkdownInline"/> formats it.</summary>
    public sealed class MdBlock
    {
        public MdBlockKind Kind;

        /// <summary>Paragraph and heading text, code body.</summary>
        public string Text = "";

        /// <summary>Heading level 1..6.</summary>
        public int Level;

        /// <summary>Fenced code language.</summary>
        public string Language;

        /// <summary>Image source (<see cref="MdBlockKind.Image"/>: a paragraph that is only <c>![alt](url)</c>; Text is the alt).</summary>
        public string Url;

        /// <summary>False while a fence has not been closed yet (still streaming).</summary>
        public bool Closed = true;

        public bool Ordered;
        public int Start = 1;

        /// <summary>List items (each a block list) or quote contents (one entry).</summary>
        public List<List<MdBlock>> Items;

        public List<string> Header;
        public List<MdAlign> Align;
        public List<List<string>> Rows;
    }

    /// <summary>
    /// A small, forgiving block parser for the markdown models write: ATX headings, paragraphs,
    /// fenced code, ordered and unordered (nested) lists, blockquotes, pipe tables and rules.
    /// Half-received input parses to the closest finished shape: an open fence is a code block,
    /// a lone table header line at the end is already a table.
    /// </summary>
    public static class MarkdownParser
    {
        private const int MaxDepth = 8;

        /// <summary>A paragraph that is a single complete image: <c>![alt](url)</c> or <c>![alt](url "title")</c>.</summary>
        private static readonly Regex LoneImage = new Regex(@"^!\[([^\]\n]*)\]\(\s*<?([^)\s>]+)>?(?:\s+""[^""]*"")?\s*\)$", RegexOptions.CultureInvariant);

        public static List<MdBlock> Parse(string markdown)
        {
            if (string.IsNullOrEmpty(markdown)) return new List<MdBlock>();
            var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            return ParseLines(new List<string>(lines), 0);
        }

        private static List<MdBlock> ParseLines(List<string> lines, int depth)
        {
            var blocks = new List<MdBlock>();
            int i = 0;
            var para = new StringBuilder();

            void FlushParagraph()
            {
                if (para.Length == 0) return;
                var text = para.ToString();
                var image = LoneImage.Match(text);
                blocks.Add(image.Success
                    ? new MdBlock { Kind = MdBlockKind.Image, Text = image.Groups[1].Value, Url = image.Groups[2].Value }
                    : new MdBlock { Kind = MdBlockKind.Paragraph, Text = text });
                para.Clear();
            }

            while (i < lines.Count)
            {
                var line = lines[i];
                var trimmed = line.Trim();

                if (trimmed.Length == 0)
                {
                    FlushParagraph();
                    i++;
                    continue;
                }

                // Fenced code (``` or ~~~), possibly still open.
                if (IsFence(trimmed, out var fence, out var lang))
                {
                    FlushParagraph();
                    int indent = LeadingSpaces(line);
                    var code = new StringBuilder();
                    bool closed = false;
                    i++;
                    while (i < lines.Count)
                    {
                        var l = lines[i];
                        var t = l.Trim();
                        if (t.StartsWith(fence, StringComparison.Ordinal) && t.TrimEnd(fence[0]).Length == 0)
                        {
                            closed = true;
                            i++;
                            break;
                        }
                        if (code.Length > 0) code.Append('\n');
                        code.Append(StripIndent(l, indent));
                        i++;
                    }
                    blocks.Add(new MdBlock { Kind = MdBlockKind.Code, Text = code.ToString(), Language = lang, Closed = closed });
                    continue;
                }

                // ATX heading.
                if (IsHeading(trimmed, out var level, out var headingText))
                {
                    FlushParagraph();
                    blocks.Add(new MdBlock { Kind = MdBlockKind.Heading, Level = level, Text = headingText });
                    i++;
                    continue;
                }

                // Horizontal rule.
                if (IsRule(trimmed))
                {
                    // "text\n---" is a setext heading in CommonMark; models mean a heading too.
                    if (para.Length > 0 && trimmed[0] == '-' || para.Length > 0 && trimmed[0] == '=')
                    {
                        blocks.Add(new MdBlock { Kind = MdBlockKind.Heading, Level = trimmed[0] == '=' ? 1 : 2, Text = para.ToString() });
                        para.Clear();
                    }
                    else
                    {
                        FlushParagraph();
                        blocks.Add(new MdBlock { Kind = MdBlockKind.Rule });
                    }
                    i++;
                    continue;
                }

                // Blockquote.
                if (trimmed.StartsWith(">", StringComparison.Ordinal))
                {
                    FlushParagraph();
                    var inner = new List<string>();
                    while (i < lines.Count)
                    {
                        var t = lines[i].TrimStart();
                        if (t.StartsWith(">", StringComparison.Ordinal))
                        {
                            t = t.Substring(1);
                            if (t.StartsWith(" ", StringComparison.Ordinal)) t = t.Substring(1);
                            inner.Add(t);
                            i++;
                        }
                        else if (t.Length > 0 && inner.Count > 0 && inner[inner.Count - 1].Trim().Length > 0 && !StartsBlock(t))
                        {
                            inner.Add(t); // lazy continuation
                            i++;
                        }
                        else break;
                    }
                    var quote = new MdBlock { Kind = MdBlockKind.Quote, Items = new List<List<MdBlock>>() };
                    quote.Items.Add(depth < MaxDepth ? ParseLines(inner, depth + 1) : Plain(inner));
                    blocks.Add(quote);
                    continue;
                }

                // List.
                if (IsListItem(line, out _, out _, out _, out _))
                {
                    FlushParagraph();
                    blocks.Add(ParseList(lines, ref i, depth));
                    continue;
                }

                // Table: header row, then a delimiter row (or the header alone at the end while streaming).
                if (trimmed.IndexOf('|') >= 0)
                {
                    bool last = i == lines.Count - 1;
                    bool hasDelimiter = i + 1 < lines.Count && IsTableDelimiter(lines[i + 1].Trim(), i + 1 == lines.Count - 1);
                    if (hasDelimiter || (last && para.Length == 0 && trimmed.StartsWith("|", StringComparison.Ordinal)))
                    {
                        FlushParagraph();
                        blocks.Add(ParseTable(lines, ref i));
                        continue;
                    }
                }

                if (para.Length > 0) para.Append('\n');
                para.Append(trimmed);
                i++;
            }
            FlushParagraph();
            return blocks;
        }

        private static List<MdBlock> Plain(List<string> lines) =>
            new List<MdBlock> { new MdBlock { Kind = MdBlockKind.Paragraph, Text = string.Join("\n", lines) } };

        private static bool StartsBlock(string t) =>
            IsFence(t, out _, out _) || IsHeading(t, out _, out _) || IsRule(t) || IsListItem(t, out _, out _, out _, out _);

        private static MdBlock ParseList(List<string> lines, ref int i, int depth)
        {
            IsListItem(lines[i], out bool ordered, out int start, out _, out _);
            int baseIndent = LeadingSpaces(lines[i]);
            var list = new MdBlock { Kind = MdBlockKind.List, Ordered = ordered, Start = start, Items = new List<List<MdBlock>>() };

            while (i < lines.Count)
            {
                var line = lines[i];
                if (!IsListItem(line, out bool o, out _, out int contentIndent, out string first)) break;
                int indent = LeadingSpaces(line);
                if (indent < baseIndent || indent > baseIndent + 1 && indent >= contentIndent) break;
                if (o != ordered) break;
                i++;

                var itemLines = new List<string> { first };
                bool sawBlank = false;
                while (i < lines.Count)
                {
                    var l = lines[i];
                    if (l.Trim().Length == 0)
                    {
                        sawBlank = true;
                        itemLines.Add("");
                        i++;
                        continue;
                    }
                    int ind = LeadingSpaces(l);
                    if (ind >= contentIndent || ind > baseIndent && IsListItem(l, out _, out _, out _, out _))
                    {
                        itemLines.Add(StripIndent(l, Math.Min(ind, contentIndent)));
                        sawBlank = false;
                        i++;
                        continue;
                    }
                    // Lazy paragraph continuation.
                    if (!sawBlank && ind > baseIndent - 1 && !StartsBlock(l.TrimStart()) && !l.TrimStart().StartsWith(">", StringComparison.Ordinal) && ind > 0)
                    {
                        itemLines.Add(l.Trim());
                        i++;
                        continue;
                    }
                    break;
                }
                // Trailing blank lines end the item; a blank followed by another item keeps the list.
                while (itemLines.Count > 0 && itemLines[itemLines.Count - 1].Length == 0) itemLines.RemoveAt(itemLines.Count - 1);
                list.Items.Add(depth < MaxDepth ? ParseLines(itemLines, depth + 1) : Plain(itemLines));

                // Skip blank lines between items of the same list.
                int j = i;
                while (j < lines.Count && lines[j].Trim().Length == 0) j++;
                if (j < lines.Count && j != i && IsListItem(lines[j], out bool o2, out _, out _, out _) && o2 == ordered && LeadingSpaces(lines[j]) == baseIndent)
                    i = j;
            }
            return list;
        }

        private static MdBlock ParseTable(List<string> lines, ref int i)
        {
            var table = new MdBlock
            {
                Kind = MdBlockKind.Table,
                Header = SplitRow(lines[i]),
                Align = new List<MdAlign>(),
                Rows = new List<List<string>>(),
            };
            i++;
            if (i < lines.Count && IsTableDelimiter(lines[i].Trim(), i == lines.Count - 1))
            {
                foreach (var cell in SplitRow(lines[i]))
                {
                    var c = cell.Trim();
                    bool left = c.StartsWith(":", StringComparison.Ordinal);
                    bool right = c.EndsWith(":", StringComparison.Ordinal) && c.Length > 1;
                    table.Align.Add(left && right ? MdAlign.Center : right ? MdAlign.Right : MdAlign.Left);
                }
                i++;
            }
            while (i < lines.Count)
            {
                var t = lines[i].Trim();
                if (t.Length == 0 || t.IndexOf('|') < 0) break;
                table.Rows.Add(SplitRow(t));
                i++;
            }
            while (table.Align.Count < table.Header.Count) table.Align.Add(MdAlign.Left);
            return table;
        }

        internal static List<string> SplitRow(string line)
        {
            var t = line.Trim();
            if (t.StartsWith("|", StringComparison.Ordinal)) t = t.Substring(1);
            if (t.EndsWith("|", StringComparison.Ordinal) && !t.EndsWith("\\|", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 1);
            var cells = new List<string>();
            var sb = new StringBuilder();
            bool inCode = false;
            for (int k = 0; k < t.Length; k++)
            {
                char c = t[k];
                if (c == '\\' && k + 1 < t.Length && t[k + 1] == '|')
                {
                    sb.Append('|');
                    k++;
                    continue;
                }
                if (c == '`') inCode = !inCode;
                if (c == '|' && !inCode)
                {
                    cells.Add(sb.ToString().Trim());
                    sb.Clear();
                    continue;
                }
                sb.Append(c);
            }
            cells.Add(sb.ToString().Trim());
            return cells;
        }

        private static bool IsTableDelimiter(string t, bool isLastLine)
        {
            if (t.Length == 0) return false;
            bool sawDash = false;
            foreach (var c in t)
            {
                if (c == '-') sawDash = true;
                else if (c != '|' && c != ':' && c != ' ') return false;
            }
            if (!sawDash) return false;
            // A streamed "|--" is a delimiter in progress; a finished one needs a pipe.
            return t.IndexOf('|') >= 0 || isLastLine;
        }

        internal static bool IsFence(string t, out string fence, out string lang)
        {
            fence = null;
            lang = null;
            if (t.Length < 3) return false;
            char c = t[0];
            if (c != '`' && c != '~') return false;
            int n = 0;
            while (n < t.Length && t[n] == c) n++;
            if (n < 3) return false;
            fence = new string(c, n);
            var info = t.Substring(n).Trim();
            if (c == '`' && info.IndexOf('`') >= 0) return false;
            int space = info.IndexOf(' ');
            lang = space >= 0 ? info.Substring(0, space) : info;
            if (lang.Length == 0) lang = null;
            return true;
        }

        private static bool IsHeading(string t, out int level, out string text)
        {
            level = 0;
            text = null;
            while (level < t.Length && t[level] == '#') level++;
            if (level == 0 || level > 6) return false;
            if (level < t.Length && t[level] != ' ' && t[level] != '\t') return false;
            text = t.Substring(level).Trim();
            // Closing hashes: "## Title ##".
            int end = text.Length;
            while (end > 0 && text[end - 1] == '#') end--;
            if (end < text.Length && (end == 0 || text[end - 1] == ' ')) text = text.Substring(0, end).TrimEnd();
            return true;
        }

        private static bool IsRule(string t)
        {
            if (t.Length < 3) return false;
            char c = t[0];
            if (c != '-' && c != '*' && c != '_' && c != '=') return false;
            int count = 0;
            foreach (var ch in t)
            {
                if (ch == c) count++;
                else if (ch != ' ') return false;
            }
            return count >= 3 && (c != '=' || t.IndexOf(' ') < 0);
        }

        /// <summary>"- x", "* x", "+ x", "1. x", "1) x". An empty bullet ("-") counts while streaming.</summary>
        internal static bool IsListItem(string line, out bool ordered, out int start, out int contentIndent, out string content)
        {
            ordered = false;
            start = 1;
            contentIndent = 0;
            content = null;
            int indent = LeadingSpaces(line);
            // LeadingSpaces counts columns (a tab is up to 4); skip the whitespace characters themselves.
            int chars = 0;
            while (chars < line.Length && (line[chars] == ' ' || line[chars] == '\t')) chars++;
            var t = line.Substring(chars);
            if (t.Length == 0) return false;
            char c = t[0];
            if (c == '-' || c == '*' || c == '+')
            {
                if (t.Length == 1)
                {
                    contentIndent = indent + 2;
                    content = "";
                    return c == '-';
                }
                if (t[1] != ' ' && t[1] != '\t') return false;
                if (IsRule(t.Trim())) return false;
                content = t.Substring(2).TrimStart();
                contentIndent = indent + 2 + (t.Length - 2 - t.Substring(2).TrimStart().Length);
                if (contentIndent > indent + 5) contentIndent = indent + 2;
                return true;
            }
            int d = 0;
            while (d < t.Length && d < 9 && char.IsDigit(t[d])) d++;
            if (d == 0 || d >= t.Length) return false;
            if (t[d] != '.' && t[d] != ')') return false;
            if (d + 1 < t.Length && t[d + 1] != ' ' && t[d + 1] != '\t') return false;
            ordered = true;
            int.TryParse(t.Substring(0, d), out start);
            content = d + 1 < t.Length ? t.Substring(d + 2 > t.Length ? t.Length : d + 2).TrimStart() : "";
            contentIndent = indent + d + 2;
            return true;
        }

        internal static int LeadingSpaces(string line)
        {
            int n = 0;
            foreach (var c in line)
            {
                if (c == ' ') n++;
                else if (c == '\t') n += 4 - n % 4;
                else break;
            }
            return n;
        }

        private static string StripIndent(string line, int count)
        {
            int removed = 0, k = 0;
            while (k < line.Length && removed < count)
            {
                if (line[k] == ' ') removed++;
                else if (line[k] == '\t') removed += 4 - removed % 4;
                else break;
                k++;
            }
            return line.Substring(k);
        }
    }
}
