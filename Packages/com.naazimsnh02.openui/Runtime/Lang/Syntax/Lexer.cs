// Port of lang-core/src/parser/lexer.ts @ d347e54
using System.Collections.Generic;
using System.Text;

namespace OpenUI.Lang
{
    public static class Lexer
    {
        private static bool IsAlpha(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';
        private static bool IsWordChar(char c) => IsAlpha(c) || (c >= '0' && c <= '9');
        private static bool IsDigit(char c) => c >= '0' && c <= '9';

        /// <summary>Tokenize an openui-lang source string into a flat token list.</summary>
        public static List<Token> Tokenize(string src)
        {
            var tokens = new List<Token>();
            int i = 0;
            int n = src.Length;

            while (i < n)
            {
                // Skip horizontal whitespace (not newlines: they are significant)
                while (i < n && (src[i] == ' ' || src[i] == '\t' || src[i] == '\r')) i++;
                if (i >= n) break;

                char c = src[i];

                if (c == '\n')
                {
                    tokens.Add(new Token(T.Newline, null, i));
                    i++;
                    continue;
                }

                switch (c)
                {
                    case '(': tokens.Add(new Token(T.LParen)); i++; continue;
                    case ')': tokens.Add(new Token(T.RParen)); i++; continue;
                    case '[': tokens.Add(new Token(T.LBrack)); i++; continue;
                    case ']': tokens.Add(new Token(T.RBrack)); i++; continue;
                    case '{': tokens.Add(new Token(T.LBrace)); i++; continue;
                    case '}': tokens.Add(new Token(T.RBrace)); i++; continue;
                    case ',': tokens.Add(new Token(T.Comma)); i++; continue;
                    case ':': tokens.Add(new Token(T.Colon)); i++; continue;
                }

                if (c == '=')
                {
                    if (i + 1 < n && src[i + 1] == '=') { tokens.Add(new Token(T.EqEq)); i += 2; }
                    else { tokens.Add(new Token(T.Equals)); i++; }
                    continue;
                }
                if (c == '!')
                {
                    if (i + 1 < n && src[i + 1] == '=') { tokens.Add(new Token(T.NotEq)); i += 2; }
                    else { tokens.Add(new Token(T.Not)); i++; }
                    continue;
                }
                if (c == '>')
                {
                    if (i + 1 < n && src[i + 1] == '=') { tokens.Add(new Token(T.GreaterEq)); i += 2; }
                    else { tokens.Add(new Token(T.Greater)); i++; }
                    continue;
                }
                if (c == '<')
                {
                    if (i + 1 < n && src[i + 1] == '=') { tokens.Add(new Token(T.LessEq)); i += 2; }
                    else { tokens.Add(new Token(T.Less)); i++; }
                    continue;
                }
                if (c == '&')
                {
                    tokens.Add(new Token(T.And));
                    i += i + 1 < n && src[i + 1] == '&' ? 2 : 1;
                    continue;
                }
                if (c == '|')
                {
                    tokens.Add(new Token(T.Or));
                    i += i + 1 < n && src[i + 1] == '|' ? 2 : 1;
                    continue;
                }
                if (c == '.') { tokens.Add(new Token(T.Dot)); i++; continue; }
                if (c == '?') { tokens.Add(new Token(T.Question)); i++; continue; }
                if (c == '+') { tokens.Add(new Token(T.Plus)); i++; continue; }
                if (c == '*') { tokens.Add(new Token(T.Star)); i++; continue; }

                // Line comment: // or # to the end of the line
                if (c == '#' || (c == '/' && i + 1 < n && src[i + 1] == '/'))
                {
                    while (i < n && src[i] != '\n') i++;
                    continue;
                }

                if (c == '/') { tokens.Add(new Token(T.Slash)); i++; continue; }
                if (c == '%') { tokens.Add(new Token(T.Percent)); i++; continue; }

                // String literal: "..."
                if (c == '"')
                {
                    int start = i;
                    i++;
                    bool isClosed = false;
                    while (i < n)
                    {
                        if (src[i] == '\\') i += 2;
                        else if (src[i] == '"')
                        {
                            i++;
                            isClosed = true;
                            break;
                        }
                        else i++;
                    }
                    if (i > n) i = n;
                    string rawString = src.Substring(start, i - start);
                    // JSON.parse unescapes; an unterminated (streaming) string gets a closing quote.
                    string validJsonString = isClosed ? rawString : rawString + "\"";
                    if (Json.TryParseStringLiteral(validJsonString, out var value))
                    {
                        tokens.Add(new Token(T.Str, value));
                    }
                    else
                    {
                        // rawString.replace(/^"|"$/g, ""): strip the quotes and keep the raw text
                        string stripped = rawString;
                        if (stripped.Length > 0 && stripped[0] == '"') stripped = stripped.Substring(1);
                        if (rawString.Length > 1 && stripped.Length > 0 && stripped[stripped.Length - 1] == '"')
                            stripped = stripped.Substring(0, stripped.Length - 1);
                        tokens.Add(new Token(T.Str, stripped));
                    }
                    continue;
                }

                // String literal: '...' (single quotes)
                if (c == '\'')
                {
                    i++;
                    var result = new StringBuilder();
                    while (i < n)
                    {
                        if (src[i] == '\\')
                        {
                            i++;
                            if (i < n)
                            {
                                char esc = src[i];
                                if (esc == 'n') result.Append('\n');
                                else if (esc == 't') result.Append('\t');
                                else result.Append(esc); // \' \\ and any other escaped char
                                i++;
                            }
                        }
                        else if (src[i] == '\'')
                        {
                            i++;
                            break;
                        }
                        else
                        {
                            result.Append(src[i]);
                            i++;
                        }
                    }
                    tokens.Add(new Token(T.Str, result.ToString()));
                    continue;
                }

                // Minus: negative number literal or subtraction operator
                if (c == '-')
                {
                    var prev = tokens.Count > 0 ? tokens[tokens.Count - 1] : null;
                    bool afterValue = prev != null &&
                        (prev.T == T.Num || prev.T == T.Str || prev.T == T.Ident || prev.T == T.Type ||
                         prev.T == T.RParen || prev.T == T.RBrack || prev.T == T.True || prev.T == T.False ||
                         prev.T == T.Null || prev.T == T.StateVar || prev.T == T.BuiltinCall);
                    if (!afterValue && i + 1 < n && IsDigit(src[i + 1]))
                    {
                        // Negative number literal: fall through to number parsing below
                    }
                    else
                    {
                        tokens.Add(new Token(T.Minus));
                        i++;
                        continue;
                    }
                }

                // Number literal: 42, -3, 1.5, 1e10
                bool isDigit = IsDigit(c);
                bool isNegDigit = c == '-' && i + 1 < n && IsDigit(src[i + 1]);
                if (isDigit || isNegDigit)
                {
                    int start = i;
                    if (src[i] == '-') i++;
                    while (i < n && IsDigit(src[i])) i++;
                    if (i < n && src[i] == '.' && i + 1 < n && IsDigit(src[i + 1]))
                    {
                        i++;
                        while (i < n && IsDigit(src[i])) i++;
                    }
                    if (i < n && (src[i] == 'e' || src[i] == 'E'))
                    {
                        i++;
                        if (i < n && (src[i] == '+' || src[i] == '-')) i++;
                        while (i < n && IsDigit(src[i])) i++;
                    }
                    tokens.Add(new Token(T.Num, Ecma.StringToNumber(src.Substring(start, i - start))));
                    continue;
                }

                // State variable: $identifier
                if (c == '$' && i + 1 < n && IsAlpha(src[i + 1]))
                {
                    int start = i;
                    i++;
                    while (i < n && IsWordChar(src[i])) i++;
                    tokens.Add(new Token(T.StateVar, src.Substring(start, i - start), start));
                    continue;
                }

                // Keyword or identifier
                if (IsAlpha(c))
                {
                    int start = i;
                    while (i < n && IsWordChar(src[i])) i++;
                    string word = src.Substring(start, i - start);
                    if (word == "true") { tokens.Add(new Token(T.True)); continue; }
                    if (word == "false") { tokens.Add(new Token(T.False)); continue; }
                    if (word == "null") { tokens.Add(new Token(T.Null)); continue; }
                    // PascalCase -> component type name; lowercase -> variable reference
                    var kind = c >= 'A' && c <= 'Z' ? T.Type : T.Ident;
                    tokens.Add(new Token(kind, word, start));
                    continue;
                }

                // Builtin call: @identifier
                if (c == '@' && i + 1 < n && IsAlpha(src[i + 1]))
                {
                    i++;
                    int start = i;
                    while (i < n && IsWordChar(src[i])) i++;
                    tokens.Add(new Token(T.BuiltinCall, src.Substring(start, i - start)));
                    continue;
                }

                i++; // skip any other character (e.g. emojis)
            }

            tokens.Add(new Token(T.EOF, null, n));
            return tokens;
        }
    }
}
