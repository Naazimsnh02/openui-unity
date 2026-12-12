// Port of lang-core/src/parser/merge.ts @ d347e54
using System.Collections.Generic;

namespace OpenUI.Lang
{
    public static class Merge
    {
        private sealed class ParsedStatement
        {
            public string Id;
            public AstNode Ast;
            public string Raw;
        }

        /// <summary>Split with the parser's own Split() and keep each statement's source text.</summary>
        private static List<ParsedStatement> ParseStatements(string input)
        {
            var result = new List<ParsedStatement>();
            foreach (var stmt in Statements.Split(Lexer.Tokenize(input)))
            {
                int start = stmt.Start < 0 ? 0 : stmt.Start;
                int end = stmt.End < 0 ? input.Length : stmt.End;
                result.Add(new ParsedStatement
                {
                    Id = stmt.Id,
                    Ast = Expressions.ParseExpression(stmt.Tokens),
                    Raw = TrimEnd(input.Substring(start, end - start)),
                });
            }
            return result;
        }

        private static string TrimEnd(string s)
        {
            int b = s.Length;
            while (b > 0 && Ecma.IsJsWhitespace(s[b - 1])) b--;
            return s.Substring(0, b);
        }

        private static void CollectRefs(AstNode node, HashSet<string> output)
        {
            Ast.Walk(node, current =>
            {
                if (current is RefNode r) output.Add(r.N);
                if (current is RuntimeRefNode rr) output.Add(rr.N);
            });
        }

        /// <summary>Remove statements unreachable from root. $state variables are always kept.</summary>
        private static void GcUnreachable(List<string> order, Dictionary<string, string> merged, Dictionary<string, AstNode> asts, string rootId)
        {
            if (!asts.ContainsKey(rootId)) return; // no root: cannot GC

            var reachable = new HashSet<string> { rootId };
            var queue = new List<string> { rootId };
            while (queue.Count > 0)
            {
                var id = queue[queue.Count - 1];
                queue.RemoveAt(queue.Count - 1);
                if (!asts.TryGetValue(id, out var ast)) continue;
                var refs = new HashSet<string>();
                CollectRefs(ast, refs);
                foreach (var r in refs)
                {
                    if (!reachable.Contains(r) && asts.ContainsKey(r))
                    {
                        reachable.Add(r);
                        queue.Add(r);
                    }
                }
            }

            foreach (var id in order)
                if (id.StartsWith("$", System.StringComparison.Ordinal)) reachable.Add(id);

            for (int i = order.Count - 1; i >= 0; i--)
            {
                if (!reachable.Contains(order[i]))
                {
                    merged.Remove(order[i]);
                    order.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Merge an existing program with a patch. Patch statements override existing ones by name,
        /// <c>name = null</c> deletes, and statements unreachable from root are garbage-collected.
        /// </summary>
        public static string MergeStatements(string existing, string patch, string rootId = "root")
        {
            var existingStmts = ParseStatements(existing);
            var patchStmts = ParseStatements(Parser.StripFences(patch));

            if (existingStmts.Count == 0)
            {
                var raws = new List<string>();
                foreach (var s in patchStmts) raws.Add(s.Raw);
                return string.Join("\n", raws);
            }
            if (patchStmts.Count == 0) return existing;

            var merged = new Dictionary<string, string>();
            var asts = new Dictionary<string, AstNode>();
            var order = new List<string>();

            foreach (var stmt in existingStmts)
            {
                if (!merged.ContainsKey(stmt.Id)) order.Add(stmt.Id);
                merged[stmt.Id] = stmt.Raw;
                asts[stmt.Id] = stmt.Ast;
            }

            foreach (var stmt in patchStmts)
            {
                if (stmt.Ast is NullNode)
                {
                    merged.Remove(stmt.Id);
                    asts.Remove(stmt.Id);
                    order.Remove(stmt.Id);
                    continue;
                }
                if (!merged.ContainsKey(stmt.Id)) order.Add(stmt.Id);
                merged[stmt.Id] = stmt.Raw;
                asts[stmt.Id] = stmt.Ast;
            }

            GcUnreachable(order, merged, asts, rootId);

            var lines = new List<string>();
            foreach (var id in order)
                if (merged.TryGetValue(id, out var raw)) lines.Add(raw);
            return string.Join("\n", lines);
        }
    }
}
