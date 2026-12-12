// Port of lang-core/src/parser/statements.ts @ d347e54
using System.Collections.Generic;
using System.Text;

namespace OpenUI.Lang
{
    public sealed class RawStmt
    {
        public string Id;
        /// <summary>Token type of the LHS identifier: used to classify the statement kind.</summary>
        public T IdTokenType;
        public List<Token> Tokens;
        /// <summary>Source offsets: Start at the identifier, End at the newline (or end of input) closing the statement; -1 when unknown.</summary>
        public int Start = -1;
        public int End = -1;
    }

    public static class Statements
    {
        /// <summary>
        /// Auto-close unclosed strings and brackets so that partial/streaming input can be parsed
        /// without syntax errors.
        /// </summary>
        public static string AutoClose(string input, out bool wasIncomplete)
        {
            var stack = new List<char>();
            char inStr = '\0';
            bool esc = false;

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (esc)
                {
                    esc = false;
                    continue;
                }
                if (c == '\\' && inStr != '\0')
                {
                    esc = true;
                    continue;
                }
                if (inStr != '\0')
                {
                    if (c == inStr) inStr = '\0';
                    continue;
                }
                if (c == '"' || c == '\'')
                {
                    inStr = c;
                    continue;
                }
                if (c == '(' || c == '[' || c == '{') stack.Add(c);
                else if (c == ')' && stack.Count > 0 && stack[stack.Count - 1] == '(') stack.RemoveAt(stack.Count - 1);
                else if (c == ']' && stack.Count > 0 && stack[stack.Count - 1] == '[') stack.RemoveAt(stack.Count - 1);
                else if (c == '}' && stack.Count > 0 && stack[stack.Count - 1] == '{') stack.RemoveAt(stack.Count - 1);
            }

            wasIncomplete = inStr != '\0' || stack.Count > 0;
            if (!wasIncomplete) return input;

            var output = new StringBuilder(input, input.Length + stack.Count + 2);
            if (inStr != '\0')
            {
                if (esc) output.Append('\\');
                output.Append(inStr);
            }
            for (int j = stack.Count - 1; j >= 0; j--)
                output.Append(stack[j] == '(' ? ')' : stack[j] == '[' ? ']' : '}');
            return output.ToString();
        }

        /// <summary>
        /// Splits the flat token stream into statements of the form <c>identifier = expression</c>,
        /// separated by newlines at depth 0. Invalid lines are silently skipped.
        /// </summary>
        public static List<RawStmt> Split(List<Token> tokens)
        {
            var stmts = new List<RawStmt>();
            int pos = 0;
            int count = tokens.Count;

            while (pos < count)
            {
                while (pos < count && tokens[pos].T == T.Newline) pos++;
                if (pos >= count || tokens[pos].T == T.EOF) break;

                var tok = tokens[pos];
                if (tok.T != T.Ident && tok.T != T.Type && tok.T != T.StateVar)
                {
                    while (pos < count && tokens[pos].T != T.Newline && tokens[pos].T != T.EOF) pos++;
                    continue;
                }
                var id = (string)tok.V;
                var idTokenType = tok.T;
                pos++;

                if (pos >= count || tokens[pos].T != T.Equals)
                {
                    while (pos < count && tokens[pos].T != T.Newline && tokens[pos].T != T.EOF) pos++;
                    continue;
                }
                pos++;

                // Collect expression tokens until a depth-0 newline or EOF, tracking bracket and
                // ternary depth so multiline ternaries are not split.
                var expr = new List<Token>();
                int depth = 0;
                int ternaryDepth = 0;
                while (pos < count && tokens[pos].T != T.EOF)
                {
                    var tt = tokens[pos].T;
                    if (tt == T.Newline && depth <= 0 && ternaryDepth <= 0)
                    {
                        int peek = pos + 1;
                        while (peek < count && tokens[peek].T == T.Newline) peek++;
                        var nextT = peek < count ? tokens[peek].T : T.EOF;
                        if (nextT == T.Question || (nextT == T.Colon && ternaryDepth > 0))
                        {
                            pos++;
                            continue;
                        }
                        break;
                    }
                    if (tt == T.Newline)
                    {
                        pos++;
                        continue;
                    }
                    if (tt == T.LParen || tt == T.LBrack || tt == T.LBrace) depth++;
                    else if ((tt == T.RParen || tt == T.RBrack || tt == T.RBrace) && depth > 0) depth--;
                    else if (tt == T.Question && depth == 0) ternaryDepth++;
                    else if (tt == T.Colon && depth == 0 && ternaryDepth > 0) ternaryDepth--;
                    expr.Add(tokens[pos++]);
                }

                if (expr.Count > 0)
                {
                    stmts.Add(new RawStmt
                    {
                        Id = id,
                        IdTokenType = idTokenType,
                        Tokens = expr,
                        Start = tok.Start,
                        End = pos < count ? tokens[pos].Start : -1,
                    });
                }
            }

            return stmts;
        }
    }
}
