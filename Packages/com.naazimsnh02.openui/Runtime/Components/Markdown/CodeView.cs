using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// A code surface: monospace-styled text with light token coloring, horizontal scrolling,
    /// a language chip and a copy button. Used by <c>CodeBlock</c> and by fenced code in
    /// <see cref="MarkdownView"/>. Setting <see cref="Code"/> while it streams only changes text.
    /// </summary>
    public class CodeView : VisualElement
    {
        public const string UssClassName = "oui-code";
        public const string HeaderUssClassName = UssClassName + "__header";
        public const string LanguageUssClassName = UssClassName + "__language";
        public const string CopyUssClassName = UssClassName + "__copy";
        public const string CopiedUssClassName = UssClassName + "__copy--done";
        public const string ScrollUssClassName = UssClassName + "__scroll";
        public const string TextUssClassName = UssClassName + "__text";

        private readonly Label _language;
        private readonly Button _copy;
        private readonly Label _text;
        private string _code;
        private string _lang;
        private IVisualElementScheduledItem _resetCopy;

        // Incremental highlighting while code streams: rich text of whole lines already colored.
        private string _doneCode = "";
        private string _doneRich = "";
        private bool _canFreeze = true;

        public CodeView()
        {
            AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(this, "OpenUI/markdown");

            var header = new VisualElement();
            header.AddToClassList(HeaderUssClassName);
            _language = new Label { enableRichText = false }; // the language comes from the model
            _language.AddToClassList(LanguageUssClassName);
            _copy = new Button(CopyToClipboard) { text = "Copy", tooltip = "Copy code" };
            _copy.AddToClassList(CopyUssClassName);
            header.Add(_language);
            header.Add(_copy);
            Add(header);

            var scroll = new ScrollView(ScrollViewMode.Horizontal);
            scroll.AddToClassList(ScrollUssClassName);
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Auto;
            _text = new Label { enableRichText = true };
            _text.AddToClassList(TextUssClassName);
            _text.selection.isSelectable = true;
            scroll.Add(_text);
            Add(scroll);
        }

        /// <summary>The code label (rich text with token colors).</summary>
        public Label TextElement => _text;

        public Button CopyButton => _copy;

        public string Language
        {
            get => _lang;
            set
            {
                if (_lang == value) return;
                _lang = value;
                _language.text = string.IsNullOrEmpty(value) ? "code" : value.ToLowerInvariant();
                ResetHighlight();
                _text.text = Highlight(_code);
            }
        }

        public string Code
        {
            get => _code;
            set
            {
                value ??= "";
                if (_code == value) return;
                _code = value;
                _text.text = Highlight(_code);
            }
        }

        private void ResetHighlight()
        {
            _doneCode = "";
            _doneRich = "";
            _canFreeze = true;
        }

        /// <summary>
        /// Highlights <paramref name="code"/>, re-coloring only the lines added since the last call
        /// when the new code extends the old. Whole lines are frozen only while no multi-line token
        /// (block comment, template string) has appeared, so the result equals a full highlight.
        /// </summary>
        private string Highlight(string code)
        {
            code ??= "";
            if (code.Length > CodeHighlighter.MaxHighlightLength
                || _doneCode.Length > 0 && (code.Length < _doneCode.Length || string.CompareOrdinal(code, 0, _doneCode, 0, _doneCode.Length) != 0))
                ResetHighlight();
            if (code.Length > CodeHighlighter.MaxHighlightLength) return CodeHighlighter.Highlight(code, _lang);

            int lastLine = code.LastIndexOf('\n');
            if (_canFreeze && lastLine >= _doneCode.Length)
            {
                var lines = code.Substring(_doneCode.Length, lastLine + 1 - _doneCode.Length);
                if (lines.IndexOf("/*", StringComparison.Ordinal) >= 0 || lines.IndexOf('`') >= 0) _canFreeze = false;
                else
                {
                    _doneRich += CodeHighlighter.Highlight(lines, _lang);
                    _doneCode = code.Substring(0, lastLine + 1);
                }
            }
            return _doneRich + CodeHighlighter.Highlight(code.Substring(_doneCode.Length), _lang);
        }

        /// <summary>Copies the code; the button shows "Copied" for a second.</summary>
        public void CopyToClipboard()
        {
            GUIUtility.systemCopyBuffer = _code ?? "";
            _copy.text = "Copied";
            _copy.AddToClassList(CopiedUssClassName);
            _resetCopy?.Pause();
            _resetCopy = schedule.Execute(() =>
            {
                _copy.text = "Copy";
                _copy.RemoveFromClassList(CopiedUssClassName);
            }).StartingIn(1200);
        }
    }

    /// <summary>
    /// A tiny language-agnostic tokenizer for code coloring: comments, strings, numbers,
    /// keywords, types and calls. Colors follow VS Code Dark+, since code surfaces are dark in both themes.
    /// </summary>
    public static class CodeHighlighter
    {
        private const string Keyword = "#569CD6";
        private const string Control = "#C586C0";
        private const string Str = "#CE9178";
        private const string Comment = "#6A9955";
        private const string Number = "#B5CEA8";
        private const string Function = "#DCDCAA";
        private const string Type = "#4EC9B0";

        /// <summary>Longest code that gets colored; longer code is shown plain to keep streaming cheap.</summary>
        public const int MaxHighlightLength = 20000;

        private static readonly HashSet<string> Keywords = new HashSet<string>
        {
            "abstract", "as", "async", "await", "base", "bool", "boolean", "byte", "char", "class", "const", "constructor",
            "def", "default", "delegate", "double", "enum", "event", "export", "extends", "false", "final", "float", "fn",
            "func", "function", "get", "impl", "implements", "import", "in", "int", "interface", "internal", "is", "let",
            "long", "mut", "namespace", "new", "nil", "None", "null", "object", "out", "override", "package", "private",
            "protected", "pub", "public", "readonly", "ref", "self", "set", "short", "static", "string", "struct", "super",
            "this", "true", "True", "False", "type", "typeof", "uint", "undefined", "using", "val", "var", "virtual", "void",
            "volatile", "lambda", "and", "or", "not", "from", "with", "select", "where", "SELECT", "FROM", "WHERE", "AND",
            "OR", "NOT", "INSERT", "INTO", "VALUES", "UPDATE", "DELETE", "JOIN", "ON", "GROUP", "BY", "ORDER", "AS",
            "CREATE", "TABLE", "LIMIT", "echo", "local", "export", "declare", "readonly", "unsafe", "trait", "mod", "crate",
        };

        private static readonly HashSet<string> ControlWords = new HashSet<string>
        {
            "break", "case", "catch", "continue", "do", "elif", "else", "except", "finally", "for", "foreach", "if",
            "loop", "match", "raise", "return", "switch", "throw", "try", "while", "yield", "pass", "then", "fi", "done",
            "esac", "goto", "when",
        };

        public static string Highlight(string code, string language)
        {
            if (string.IsNullOrEmpty(code)) return "";
            if (code.Length > MaxHighlightLength) return MarkdownInline.Escape(code);
            var lang = (language ?? "").ToLowerInvariant();
            bool hashComments = lang == "python" || lang == "py" || lang == "bash" || lang == "sh" || lang == "shell"
                || lang == "ruby" || lang == "rb" || lang == "yaml" || lang == "yml" || lang == "toml" || lang == "r"
                || lang == "zsh" || lang == "powershell" || lang == "ps1" || lang == "dockerfile";
            bool dashComments = lang == "sql" || lang == "lua" || lang == "haskell";
            bool plain = lang == "text" || lang == "txt" || lang == "plaintext" || lang == "markdown" || lang == "md";
            if (plain) return MarkdownInline.Escape(code);

            var sb = new StringBuilder(code.Length * 2);
            int i = 0;
            int n = code.Length;
            while (i < n)
            {
                char c = code[i];

                // Comments.
                if (c == '/' && i + 1 < n && code[i + 1] == '/' && !hashComments
                    || c == '#' && hashComments
                    || c == '-' && dashComments && i + 1 < n && code[i + 1] == '-')
                {
                    int e = code.IndexOf('\n', i);
                    if (e < 0) e = n;
                    Span(sb, code, i, e, Comment);
                    i = e;
                    continue;
                }
                if (c == '/' && i + 1 < n && code[i + 1] == '*')
                {
                    int e = code.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
                    e = e < 0 ? n : e + 2;
                    Span(sb, code, i, e, Comment);
                    i = e;
                    continue;
                }

                // Strings (unclosed strings run to the end of the line while streaming).
                if (c == '"' || c == '\'' || c == '`')
                {
                    int e = i + 1;
                    while (e < n && code[e] != c && (code[e] != '\n' || c == '`'))
                    {
                        if (code[e] == '\\') e++;
                        e++;
                    }
                    e = System.Math.Min(n, e + 1);
                    Span(sb, code, i, e, Str);
                    i = e;
                    continue;
                }

                // Numbers.
                if (char.IsDigit(c) && (i == 0 || !IsIdent(code[i - 1])))
                {
                    int e = i;
                    while (e < n && (char.IsLetterOrDigit(code[e]) || code[e] == '.' || code[e] == '_')) e++;
                    Span(sb, code, i, e, Number);
                    i = e;
                    continue;
                }

                // Words.
                if (char.IsLetter(c) || c == '_' || c == '$' || c == '@')
                {
                    int e = i + 1;
                    while (e < n && IsIdent(code[e])) e++;
                    var word = code.Substring(i, e - i);
                    int next = e;
                    while (next < n && code[next] == ' ') next++;
                    string color = null;
                    if (ControlWords.Contains(word)) color = Control;
                    else if (Keywords.Contains(word)) color = Keyword;
                    else if (next < n && code[next] == '(') color = Function;
                    else if (char.IsUpper(word[0]) && word.Length > 1 && HasLower(word)) color = Type;
                    if (color != null) Span(sb, code, i, e, color);
                    else MarkdownInline.AppendEscaped(sb, code, i, e - i);
                    i = e;
                    continue;
                }

                MarkdownInline.AppendEscaped(sb, code, i, 1);
                i++;
            }
            return sb.ToString();
        }

        private static bool IsIdent(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '$';

        private static bool HasLower(string w)
        {
            foreach (var ch in w)
                if (char.IsLower(ch)) return true;
            return false;
        }

        private static void Span(StringBuilder sb, string code, int start, int end, string color)
        {
            sb.Append("<color=").Append(color).Append('>');
            MarkdownInline.AppendEscaped(sb, code, start, end - start);
            sb.Append("</color>");
        }
    }
}
