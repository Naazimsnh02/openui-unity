// Port of lang-core/src/parser/parser.ts @ d347e54 (telemetry and dataSources bookkeeping omitted)
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenUI.Lang
{
    public static class Parser
    {
        // ─── Result building ─────────────────────────────────────────────────

        public static ParseResult EmptyResult(bool incomplete = true)
        {
            return new ParseResult { Incomplete = incomplete };
        }

        /// <summary>All StateRef ($variable) names referenced within a node, in first-seen order.</summary>
        public static List<string> CollectQueryDeps(AstNode node)
        {
            var refs = new List<string>();
            if (node == null) return refs;
            var seen = new HashSet<string>();
            Ast.Walk(node, current =>
            {
                if (current is StateRefNode s && seen.Add(s.N)) refs.Add(s.N);
            });
            return refs;
        }

        /// <summary>Names of the queries whose results the given expressions read (RuntimeRef to a Query).</summary>
        private static List<string> CollectQueryReads(params AstNode[] nodes)
        {
            var reads = new List<string>();
            var seen = new HashSet<string>();
            foreach (var node in nodes)
            {
                if (node == null) continue;
                Ast.Walk(node, current =>
                {
                    if (current is RuntimeRefNode r && r.RefType == RuntimeRefType.Query && seen.Add(r.N)) reads.Add(r.N);
                });
            }
            return reads;
        }

        /// <summary>Each loop of queries that read each other's results (members in statement order).</summary>
        private static List<List<string>> FindQueryCycles(List<QueryStatementInfo> queries)
        {
            var order = new Dictionary<string, int>();
            var reads = new Dictionary<string, List<string>>();
            for (int i = 0; i < queries.Count; i++)
            {
                order[queries[i].StatementId] = i;
                reads[queries[i].StatementId] = queries[i].WaitFor ?? new List<string>();
            }
            var done = new HashSet<string>();
            var path = new List<string>();
            var cycles = new List<List<string>>();

            void Visit(string id)
            {
                path.Add(id);
                foreach (var dep in reads[id])
                {
                    int at = path.IndexOf(dep);
                    if (at >= 0)
                    {
                        var cycle = path.GetRange(at, path.Count - at);
                        cycle.Sort((a, b) => order[a] - order[b]);
                        cycles.Add(cycle);
                    }
                    else if (reads.ContainsKey(dep) && !done.Contains(dep)) Visit(dep);
                }
                path.RemoveAt(path.Count - 1);
                done.Add(id);
            }

            foreach (var q in queries)
                if (!done.Contains(q.StatementId)) Visit(q.StatementId);
            return cycles;
        }

        /// <summary>
        /// A state default is evaluated once, with the defaults declared above it; query results read
        /// as null. Library functions and actions only exist in the client, so a default calling one is null.
        /// </summary>
        private static object StateDefault(object value, OuiObject declared)
        {
            if (value is AstNode ast)
            {
                if (!OnlyBuiltinFunctions(ast)) return null;
                var ctx = new EvaluationContext
                {
                    GetState = name => declared[name],
                    ResolveRef = _ => null,
                };
                return Evaluator.Evaluate(ast, ctx);
            }
            if (value is OuiList list)
            {
                var output = new OuiList();
                foreach (var item in list) output.Add(StateDefault(item, declared));
                return output;
            }
            if (value is OuiObject obj)
            {
                var output = new OuiObject();
                foreach (var kv in obj) output[kv.Key] = StateDefault(kv.Value, declared);
                return output;
            }
            return value;
        }

        /// <summary>True when every call in the expression is a built-in function such as @Count or @Round.</summary>
        private static bool OnlyBuiltinFunctions(AstNode node)
        {
            bool ok = true;
            Ast.Walk(node, current =>
            {
                if (current is CompNode c &&
                    !(Builtins.BUILTIN_CALLS.TryGetValue(c.Name, out var def) && def.Kind == CallDefKind.Function))
                    ok = false;
            });
            return ok;
        }

        /// <summary>Classify a raw statement and its parsed expression into a typed Statement.</summary>
        public static Statement ClassifyStatement(RawStmt raw, AstNode expr)
        {
            // Query(...) -> query declaration: checked BEFORE $var to handle `$foo = Query(...)`
            if (expr is CompNode c && c.Name == Builtins.RESERVED_CALLS.Query)
            {
                return new Statement
                {
                    Kind = StatementKind.Query,
                    Id = raw.Id,
                    Call = new CallNode { Callee = Builtins.RESERVED_CALLS.Query, Args = c.Args },
                    Expr = expr,
                };
            }
            if (expr is CompNode m && m.Name == Builtins.RESERVED_CALLS.Mutation)
            {
                return new Statement
                {
                    Kind = StatementKind.Mutation,
                    Id = raw.Id,
                    Call = new CallNode { Callee = Builtins.RESERVED_CALLS.Mutation, Args = m.Args },
                    Expr = expr,
                };
            }
            if (raw.IdTokenType == T.StateVar) return new Statement { Kind = StatementKind.State, Id = raw.Id, Expr = expr };
            return new Statement { Kind = StatementKind.Value, Id = raw.Id, Expr = expr };
        }

        /// <summary>A <c>$name</c> at the very end of streamed text, which may still be growing.</summary>
        private sealed class PartialRef
        {
            public string Name;
            public HashSet<Statement> Stmts;
        }

        private static void ExtractStatements(
            List<Statement> stmts, MaterializeCtx ctx, PartialRef partialRef, ParseResult result)
        {
            var stateDeclarations = result.StateDeclarations;
            var queryStatements = result.QueryStatements;
            var mutationStatements = result.MutationStatements;

            foreach (var stmt in stmts)
            {
                switch (stmt.Kind)
                {
                    case StatementKind.State:
                        stateDeclarations[stmt.Id] = StateDefault(Materialize.MaterializeValue(stmt.Expr, ctx), stateDeclarations);
                        break;
                    case StatementKind.Query:
                    {
                        var args = Materialize.WithStatement(ctx, stmt.Id, () =>
                        {
                            var list = new List<AstNode>();
                            foreach (var a in stmt.Call.Args) list.Add(Materialize.MaterializeExpr(a, ctx));
                            return list;
                        });
                        AstNode Arg(int i) => i < args.Count ? args[i] : null;
                        // Aliases can hide state reads that the raw statement did not expose.
                        var deps = CollectQueryDeps(Arg(1));
                        var waitFor = CollectQueryReads(Arg(0), Arg(1));
                        queryStatements.Add(new QueryStatementInfo
                        {
                            StatementId = stmt.Id,
                            ToolAst = Arg(0),
                            ArgsAst = Arg(1),
                            DefaultsAst = Arg(2),
                            RefreshAst = Arg(3),
                            Deps = deps.Count > 0 ? deps : null,
                            WaitFor = waitFor.Count > 0 ? waitFor : null,
                            Complete = true,
                        });
                        break;
                    }
                    case StatementKind.Mutation:
                    {
                        var args = Materialize.WithStatement(ctx, stmt.Id, () =>
                        {
                            var list = new List<AstNode>();
                            foreach (var a in stmt.Call.Args) list.Add(Materialize.MaterializeExpr(a, ctx));
                            return list;
                        });
                        mutationStatements.Add(new MutationStatementInfo
                        {
                            StatementId = stmt.Id,
                            ToolAst = args.Count > 0 ? args[0] : null,
                            ArgsAst = args.Count > 1 ? args[1] : null,
                        });
                        break;
                    }
                }
            }

            // A query waits for the queries it reads; a group that reads each other can never start.
            foreach (var cycle in FindQueryCycles(queryStatements))
            {
                Materialize.WithStatement(ctx, cycle[0], () =>
                    Validation.PushValidationIssue(ctx, "Query", "", new ValidationIssue { Code = "query-cycle", Cycle = cycle }));
            }

            // Auto-declare: any $var referenced in code but not explicitly declared -> null default.
            foreach (var stmt in stmts)
            {
                IEnumerable<AstNode> nodes = stmt.Kind == StatementKind.Query || stmt.Kind == StatementKind.Mutation
                    ? (IEnumerable<AstNode>)stmt.Call.Args
                    : new[] { stmt.Expr };
                foreach (var node in nodes)
                {
                    foreach (var dep in CollectQueryDeps(node))
                    {
                        if (partialRef != null && dep == partialRef.Name && partialRef.Stmts.Contains(stmt)) continue;
                        if (!stateDeclarations.ContainsKey(dep)) stateDeclarations[dep] = null;
                    }
                }
            }
        }

        private const string DefaultRootStatementId = "root";

        /// <summary>A call to a library component: not an @ function, built-in, Query or Mutation.</summary>
        private static bool IsComponentCall(AstNode node) =>
            node is CompNode c && !c.Fn && !Builtins.IsBuiltin(c.Name) && !Builtins.IsReservedCall(c.Name);

        /// <summary>Entry: <c>root</c>, else the first statement that calls the root component.</summary>
        private static bool PickEntry(OrderedMap<Statement> stmtMap, string rootName, out string id, out bool fallback)
        {
            id = null;
            fallback = false;
            if (stmtMap.ContainsKey(DefaultRootStatementId))
            {
                id = DefaultRootStatementId;
                return true;
            }
            foreach (var kv in stmtMap)
            {
                var stmt = kv.Value;
                if (stmt.Kind == StatementKind.Value && IsComponentCall(stmt.Expr) && ((CompNode)stmt.Expr).Name == rootName)
                {
                    id = stmt.Id;
                    fallback = true;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Follow refs to the entry's value; a component call that did not render was dropped by validation.</summary>
        private static bool ResolvesToComponentCall(AstNode node, Dictionary<string, AstNode> syms)
        {
            var seen = new HashSet<string>();
            while (node is RefNode r && !seen.Contains(r.N))
            {
                seen.Add(r.N);
                syms.TryGetValue(r.N, out node);
            }
            return IsComponentCall(node);
        }

        /// <summary>True when a runtime expression can produce a component, e.g. <c>$t ? A : B</c>.</summary>
        private static bool ContainsComponent(AstNode node)
        {
            bool found = false;
            Ast.Walk(node, current =>
            {
                if (IsComponentCall(current)) found = true;
            });
            return found;
        }

        /// <summary>Statement expressions whose component calls have their ComponentId.</summary>
        private static readonly ConditionalWeakTable<AstNode, object> StampedStatements = new ConditionalWeakTable<AstNode, object>();

        private static ParseResult BuildResult(
            OrderedMap<Statement> stmtMap,
            List<Statement> typedStmts,
            bool wasIncomplete,
            int stmtCount,
            ParamMap cat,
            string rootName,
            PartialRef partialRef = null)
        {
            bool hasEntry = PickEntry(stmtMap, rootName, out var entryId, out var entryFallback);

            var syms = new Dictionary<string, AstNode>();
            foreach (var kv in stmtMap)
            {
                var id = kv.Key;
                var expr = kv.Value.Expr;
                syms[id] = expr;
                // Component calls get ids: the statement's own call its name, an inline one its position.
                lock (StampedStatements)
                {
                    if (!StampedStatements.TryGetValue(expr, out _))
                    {
                        StampedStatements.Add(expr, null);
                        int n = 0;
                        Ast.Walk(expr, node =>
                        {
                            if (IsComponentCall(node))
                                ((CompNode)node).ComponentId = ReferenceEquals(node, expr) ? id : id + "." + (n++).ToString(System.Globalization.CultureInfo.InvariantCulture);
                        });
                    }
                }
            }
            var unres = new List<string>();
            var errors = new List<ValidationError>();
            // Orphan tracking: value statements, removed as they are reached. Excludes the entry,
            // state, query and mutation declarations.
            var unreached = new HashSet<string>();
            foreach (var kv in stmtMap)
            {
                if (hasEntry && kv.Key == entryId) continue;
                var k = kv.Value.Kind;
                if (k == StatementKind.State || k == StatementKind.Query || k == StatementKind.Mutation) continue;
                unreached.Add(kv.Key);
            }
            var ctx = new MaterializeCtx
            {
                Syms = syms,
                Cat = cat,
                Errors = errors,
                Unres = unres,
                Partial = wasIncomplete,
                CurrentStatementId = hasEntry ? entryId : null,
                Unreached = unreached,
            };

            ElementNode root = null;
            AstNode rootExpression = null;
            if (hasEntry)
            {
                var materialized = Materialize.MaterializeValue(syms[entryId], ctx);
                if (materialized is ElementNode el) root = Materialize.WithStatementId(el, entryId);
                else if (materialized is AstNode ast && ContainsComponent(ast)) rootExpression = ast;
            }

            var result = new ParseResult
            {
                Root = root,
                RootExpression = rootExpression,
                Incomplete = wasIncomplete,
                Unresolved = unres,
                StatementCount = stmtCount,
                Errors = errors,
            };
            ExtractStatements(typedStmts, ctx, partialRef, result);

            // Streaming consumers drop parser errors until the stream ends, so this reads as a stream-end check.
            ctx.CurrentStatementId = hasEntry ? entryId : null;
            var component = rootName ?? "";
            if (!hasEntry)
            {
                Validation.PushValidationIssue(ctx, component, "", new ValidationIssue { Code = "no-root", Reason = "missing" });
            }
            else if (root == null && rootExpression == null && !ResolvesToComponentCall(syms[entryId], syms))
            {
                Validation.PushValidationIssue(ctx, component, "", new ValidationIssue { Code = "no-root", Reason = "not-component" });
            }
            else if (entryFallback)
            {
                Validation.PushValidationIssue(ctx, component, "", new ValidationIssue
                {
                    Code = "no-root",
                    Reason = root != null ? "fallback" : "missing",
                });
            }

            // With no entry nothing is reachable; `no-root` alone describes the problem.
            var orphaned = new List<string>();
            if (hasEntry)
            {
                foreach (var kv in stmtMap)
                    if (unreached.Contains(kv.Key)) orphaned.Add(kv.Key);
            }
            result.Orphaned = orphaned;
            return result;
        }

        // ─── Preprocessing ───────────────────────────────────────────────────

        /// <summary>Text that starts an OpenUI Lang statement (<c>name =</c> or <c>$name =</c>).</summary>
        private static readonly Regex StatementStart = new Regex(@"^\s*\$?[A-Za-z_][A-Za-z0-9_]*\s*=(?!=)", RegexOptions.CultureInvariant);

        /// <summary>A line that starts with ```, then an optional tag and the rest of the line.</summary>
        private static readonly Regex FenceLine = new Regex(
            "^[ \\t]*```[ \\t]*([A-Za-z0-9_.+-]*)[ \\t]*([^\\r\\n\\u2028\\u2029]*?)[ \\t]*\\r?\\z", RegexOptions.CultureInvariant);

        private static readonly Regex EqualsNotEq = new Regex("^=(?!=)", RegexOptions.CultureInvariant);

        private static readonly Regex LeadingCommentLines = new Regex(@"^(\s*(//|#)[^\n]*\n)+", RegexOptions.CultureInvariant);

        /// <summary>Code on a fence opener's line (```openui root = ... or ```root = ...), or null.</summary>
        private static string OpenerCode(string tag, string rest)
        {
            if (StatementStart.IsMatch(rest)) return rest;
            if (tag.Length > 0 && EqualsNotEq.IsMatch(rest)) return tag + " " + rest;
            return null;
        }

        private sealed class ScanState
        {
            public bool Open;
            public int Depth;
        }

        /// <summary>String and bracket state after a line of code: an open "..." string, and the bracket depth.</summary>
        private static void ScanCode(string line, ScanState state)
        {
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (state.Open)
                {
                    if (c == '\\') i++;
                    else if (c == '"') state.Open = false;
                }
                else if (c == '"') state.Open = true;
                else if (c == '(' || c == '[' || c == '{') state.Depth++;
                else if ((c == ')' || c == ']' || c == '}') && state.Depth > 0) state.Depth--;
            }
        }

        /// <summary>Whether a block's first code line (after blank and comment lines) starts a statement.</summary>
        private static bool StartsProgram(string block) =>
            StatementStart.IsMatch(LeadingCommentLines.Replace(block, "", 1));

        /// <summary>Extract the program from markdown code fences, or return the input when no fence holds one.</summary>
        public static string StripFences(string input)
        {
            if (input.IndexOf("```", StringComparison.Ordinal) < 0) return input;
            var blocks = new List<string>();
            var outside = new List<string>();
            List<string> body = null;
            bool script = false;
            var scan = new ScanState();
            foreach (var line in input.Split('\n'))
            {
                var fence = scan.Open ? null : FenceLine.Match(line);
                if (fence == null || !fence.Success)
                {
                    if (script) continue;
                    (body ?? outside).Add(line);
                    // Code lines are scanned for strings: every line inside a fence, and outside one a
                    // statement and its continuation lines, so a quote in prose like `5"` is harmless.
                    if (scan.Open || scan.Depth > 0 || body != null || StatementStart.IsMatch(line)) ScanCode(line, scan);
                    continue;
                }
                scan.Depth = 0; // a fence line ends any statement
                var tag = fence.Groups[1].Value;
                var rest = fence.Groups[2].Value;
                if (body != null)
                {
                    // Any fence line closes an open fence; what follows it on that line is ignored.
                    if (!script) blocks.Add(string.Join("\n", body));
                    body = null;
                    script = false;
                    continue;
                }
                if (rest.IndexOf("```", StringComparison.Ordinal) >= 0) continue; // inline code in prose
                var code = OpenerCode(tag, rest);
                script = tag.ToLowerInvariant() == "openui-js";
                body = code == null ? new List<string>() : new List<string> { code };
            }
            if (body != null && !script) blocks.Add(string.Join("\n", body)); // unterminated (streaming)
            foreach (var b in blocks)
                if (StartsProgram(b)) return string.Join("\n", blocks);
            // No fence starts a program: use an unfenced program (a stray closing ```, or ```js helpers).
            bool unfenced = false;
            foreach (var l in outside)
                if (StatementStart.IsMatch(l)) { unfenced = true; break; }
            bool allBlank = true;
            foreach (var b in blocks)
                if (TrimJs(b).Length != 0) { allBlank = false; break; }
            return unfenced || allBlank ? string.Join("\n", outside) : string.Join("\n", blocks);
        }

        /// <summary>Strip // and # line comments outside of strings (both " and ' delimiters).</summary>
        private static string StripComments(string input)
        {
            char inStr = '\0';
            var lines = input.Split('\n');
            for (int li = 0; li < lines.Length; li++)
            {
                var line = lines[li];
                for (int i = 0; i < line.Length; i++)
                {
                    char c = line[i];
                    if (inStr != '\0')
                    {
                        if (c == '\\' && i + 1 < line.Length)
                        {
                            i++;
                            continue;
                        }
                        if (c == inStr) inStr = '\0';
                        continue;
                    }
                    if (c == '"' || c == '\'')
                    {
                        inStr = c;
                        continue;
                    }
                    if ((c == '/' && i + 1 < line.Length && line[i + 1] == '/') || c == '#')
                    {
                        lines[li] = TrimJsEnd(line.Substring(0, i));
                        break;
                    }
                }
            }
            return string.Join("\n", lines);
        }

        internal static string TrimJs(string s)
        {
            int a = 0, b = s.Length;
            while (a < b && Ecma.IsJsWhitespace(s[a])) a++;
            while (b > a && Ecma.IsJsWhitespace(s[b - 1])) b--;
            return s.Substring(a, b - a);
        }

        private static string TrimJsEnd(string s)
        {
            int b = s.Length;
            while (b > 0 && Ecma.IsJsWhitespace(s[b - 1])) b--;
            return s.Substring(0, b);
        }

        /// <summary>Clean an LLM response: strip fences, comments, whitespace.</summary>
        public static string Preprocess(string input) => TrimJs(StripComments(StripFences(TrimJs(input))));

        // ─── Public API ──────────────────────────────────────────────────────

        /// <summary>Parse a complete openui-lang string in one pass.</summary>
        public static ParseResult Parse(string input, ParamMap cat, string rootName = null)
        {
            var trimmed = Preprocess(input ?? "");
            if (trimmed.Length == 0) return EmptyResult();

            var text = Statements.AutoClose(trimmed, out var wasIncomplete);
            var stmts = Statements.Split(Lexer.Tokenize(text));
            if (stmts.Count == 0) return EmptyResult(wasIncomplete);

            var stmtMap = new OrderedMap<Statement>();
            foreach (var s in stmts)
            {
                var expr = Expressions.ParseExpression(s.Tokens);
                stmtMap[s.Id] = ClassifyStatement(s, expr);
            }
            var typedStmts = new List<Statement>();
            foreach (var kv in stmtMap) typedStmts.Add(kv.Value);

            return BuildResult(stmtMap, typedStmts, wasIncomplete, stmtMap.Count, cat, rootName);
        }

        /// <summary>The incremental parser of language.md section 4 (createStreamParser).</summary>
        private sealed class StreamParser : IStreamParser
        {
            private readonly ParamMap _cat;
            private readonly string _rootName;
            private readonly StringBuilder _buf = new StringBuilder(); // raw accumulated input
            private string _bufText = "";
            // Preprocessed view of the buffer. The completed-statement scan runs over this.
            private string _cleaned = "";
            private int _completedEnd; // watermark: how far into _cleaned is already completed
            private readonly OrderedMap<Statement> _completedStmtMap = new OrderedMap<Statement>();
            private int _completedCount;

            public StreamParser(ParamMap cat, string rootName)
            {
                _cat = cat;
                _rootName = rootName;
            }

            private void AddStmt(string text)
            {
                var t = TrimJs(text);
                if (t.Length == 0) return;
                foreach (var s in Statements.Split(Lexer.Tokenize(t)))
                {
                    var expr = Expressions.ParseExpression(s.Tokens);
                    _completedStmtMap[s.Id] = ClassifyStatement(s, expr);
                    _completedCount++;
                }
            }

            // Recompute _cleaned. If the completed prefix is no longer a prefix of the new cleaned
            // text (a fence just appeared), the watermark and cache are stale: reset and re-scan.
            private void RefreshCleaned()
            {
                var next = Preprocess(_bufText);
                if (!next.StartsWith(_cleaned.Substring(0, _completedEnd), StringComparison.Ordinal))
                {
                    _completedEnd = 0;
                    _completedStmtMap.Clear();
                    _completedCount = 0;
                }
                _cleaned = next;
            }

            private int ScanNewCompleted()
            {
                int depth = 0, ternaryDepth = 0;
                char inStr = '\0';
                bool esc = false;
                int stmtStart = _completedEnd;
                var cleaned = _cleaned;

                for (int i = _completedEnd; i < cleaned.Length; i++)
                {
                    char c = cleaned[i];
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

                    if (c == '(' || c == '[' || c == '{') depth++;
                    else if (c == ')' || c == ']' || c == '}') depth = Math.Max(0, depth - 1);
                    else if (c == '?' && depth == 0) ternaryDepth++;
                    else if (c == ':' && depth == 0 && ternaryDepth > 0) ternaryDepth--;
                    else if (c == '\n' && depth <= 0 && ternaryDepth <= 0)
                    {
                        // Ternary continuation: the next meaningful character is ? or :
                        int peek = i + 1;
                        while (peek < cleaned.Length &&
                               (cleaned[peek] == ' ' || cleaned[peek] == '\t' || cleaned[peek] == '\r' || cleaned[peek] == '\n'))
                            peek++;
                        if (peek < cleaned.Length && (cleaned[peek] == '?' || (cleaned[peek] == ':' && ternaryDepth > 0)))
                            continue;
                        // Depth-0 newline = end of a statement
                        var t = TrimJs(cleaned.Substring(stmtStart, i - stmtStart));
                        if (t.Length > 0) AddStmt(t);
                        stmtStart = i + 1;
                        _completedEnd = i + 1;
                    }
                }

                return stmtStart;
            }

            private List<Statement> CompletedValues()
            {
                var list = new List<Statement>();
                foreach (var kv in _completedStmtMap) list.Add(kv.Value);
                return list;
            }

            private static readonly Regex TailRef = new Regex(@"\$[A-Za-z0-9_]+\z", RegexOptions.CultureInvariant);

            private ParseResult CurrentResult(bool complete)
            {
                RefreshCleaned();
                int pendingStart = ScanNewCompleted();
                var pendingText = TrimJs(_cleaned.Substring(pendingStart));

                // No pending text: all statements are complete
                if (pendingText.Length == 0)
                {
                    if (_completedCount == 0) return EmptyResult();
                    return BuildResult(_completedStmtMap, CompletedValues(), false, _completedCount, _cat, _rootName);
                }

                // _cleaned is already preprocessed: just auto-close the incomplete trailing statement.
                var closed = Statements.AutoClose(pendingText, out var wasIncomplete);
                var stmts = Statements.Split(Lexer.Tokenize(closed));

                if (stmts.Count == 0)
                {
                    if (_completedCount == 0) return EmptyResult(wasIncomplete);
                    return BuildResult(_completedStmtMap, CompletedValues(), wasIncomplete, _completedCount, _cat, _rootName);
                }

                // New ids can render progressively; existing ids are replaced only when the pending
                // expression no longer needs automatic closing.
                var allStmtMap = new OrderedMap<Statement>();
                foreach (var kv in _completedStmtMap) allStmtMap[kv.Key] = kv.Value;
                var pendingStmts = new HashSet<Statement>();
                foreach (var s in stmts)
                {
                    if (_completedStmtMap.ContainsKey(s.Id) && wasIncomplete) continue;
                    var expr = Expressions.ParseExpression(s.Tokens);
                    var stmt = ClassifyStatement(s, expr);
                    allStmtMap[s.Id] = stmt;
                    pendingStmts.Add(stmt);
                }
                // A $name ending the raw text may still be growing ($d of $dishes): skip it unless the
                // stream is complete or the same name already appears in full in the pending text.
                string tailName = null;
                if (!complete)
                {
                    var m = TailRef.Match(_bufText);
                    if (m.Success)
                    {
                        var tail = m.Value;
                        if (pendingText.EndsWith(tail, StringComparison.Ordinal))
                        {
                            var before = pendingText.Substring(0, pendingText.Length - tail.Length);
                            if (!Regex.IsMatch(before, Regex.Escape(tail) + "(?![A-Za-z0-9_])", RegexOptions.CultureInvariant))
                                tailName = tail;
                        }
                    }
                }
                var allTypedStmts = new List<Statement>();
                foreach (var kv in allStmtMap) allTypedStmts.Add(kv.Value);

                return BuildResult(
                    allStmtMap,
                    allTypedStmts,
                    wasIncomplete,
                    _completedCount + stmts.Count,
                    _cat,
                    _rootName,
                    tailName != null ? new PartialRef { Name = tailName, Stmts = pendingStmts } : null);
            }

            private void Reset()
            {
                _buf.Clear();
                _bufText = "";
                _cleaned = "";
                _completedEnd = 0;
                _completedStmtMap.Clear();
                _completedCount = 0;
            }

            public ParseResult Push(string chunk, bool complete = false)
            {
                if (!string.IsNullOrEmpty(chunk))
                {
                    _buf.Append(chunk);
                    _bufText = _buf.ToString();
                }
                return CurrentResult(complete);
            }

            public ParseResult Set(string fullText, bool complete = false)
            {
                fullText = fullText ?? "";
                if (fullText.Length < _bufText.Length || !fullText.StartsWith(_bufText, StringComparison.Ordinal)) Reset();
                var delta = fullText.Substring(_bufText.Length);
                if (delta.Length > 0)
                {
                    _buf.Append(delta);
                    _bufText = _buf.ToString();
                }
                return CurrentResult(complete);
            }

            public ParseResult GetResult(bool complete = false) => CurrentResult(complete);
        }

        /// <summary>Create an incremental parser (createStreamParser).</summary>
        public static IStreamParser CreateStreamParser(ParamMap cat, string rootName = null) => new StreamParser(cat, rootName);

        // ─── Schema compilation ──────────────────────────────────────────────

        // {$ref: "#/$defs/ActionExpression"} -> its body plus the keys beside the $ref, so action
        // slots and named prop types validate as inline schemas. A named type that refers to itself
        // stays a $ref inside its own body, so inlining ends.
        private static object InlineDataRefs(object node, Dictionary<string, object> defs, HashSet<string> inlining)
        {
            if (node is OuiObject obj)
            {
                if (obj["$ref"] is string r)
                {
                    if (!defs.ContainsKey(r) || (inlining != null && inlining.Contains(r))) return node;
                    var nextInlining = inlining != null ? new HashSet<string>(inlining) : new HashSet<string>();
                    nextInlining.Add(r);
                    var body = InlineDataRefs(defs[r], defs, nextInlining);
                    var merged = new OuiObject();
                    if (body is OuiObject bo)
                        foreach (var kv in bo) merged[kv.Key] = kv.Value;
                    foreach (var kv in obj)
                        if (kv.Key != "$ref") merged[kv.Key] = kv.Value;
                    return merged;
                }
                OuiObject copy = null;
                foreach (var kv in obj)
                {
                    var v = InlineDataRefs(kv.Value, defs, inlining);
                    if (!ReferenceEquals(v, kv.Value))
                    {
                        if (copy == null) copy = Validation.CopyObject(obj);
                        copy[kv.Key] = v;
                    }
                }
                return copy ?? node;
            }
            if (node is OuiList list)
            {
                OuiList copy = null;
                for (int i = 0; i < list.Count; i++)
                {
                    var v = InlineDataRefs(list[i], defs, inlining);
                    if (!ReferenceEquals(v, list[i]))
                    {
                        if (copy == null) copy = new OuiList(list);
                        copy[i] = v;
                    }
                }
                return copy ?? node;
            }
            return node;
        }

        private static bool Includes(OuiList list, string key)
        {
            if (list == null) return false;
            foreach (var x in list)
                if (x is string s && s == key) return true;
            return false;
        }

        private static List<ParamDef> CompileParams(OuiObject def, Dictionary<string, object> defs)
        {
            var result = new List<ParamDef>();
            var properties = def?["properties"] as OuiObject;
            if (properties == null) return result;
            var required = def["required"] as OuiList;
            foreach (var kv in properties)
            {
                var schema = defs.Count > 0 ? InlineDataRefs(kv.Value, defs, null) : kv.Value;
                bool hasDefault = Validation.TryGetSchemaDefaultValue(schema, out var defaultValue);
                result.Add(new ParamDef
                {
                    Name = kv.Key,
                    Required = Includes(required, kv.Key),
                    HasDefault = hasDefault,
                    DefaultValue = defaultValue,
                    Schema = schema,
                });
            }
            return result;
        }

        private static readonly Regex ZodHoisted = new Regex(@"^__schema\d+\z", RegexOptions.CultureInvariant);

        /// <summary>Compile a library JSON Schema document (LibraryJSONSchema) to a ParamMap.</summary>
        public static ParamMap CompileSchema(OuiObject schema)
        {
            var map = new ParamMap();
            HashSet<string> components = null;
            if (schema["properties"] is OuiObject props)
            {
                components = new HashSet<string>();
                foreach (var kv in props) components.Add(kv.Key);
            }
            // Action $defs and named prop types are data shapes, never components
            var defs = new Dictionary<string, object>();
            var actionNames = new HashSet<string>(Builtins.ACTION_DEFS);
            var actions = schema["actions"] as OuiObject;
            if (actions != null)
                foreach (var kv in actions) actionNames.Add(kv.Key);
            var allDefs = schema["$defs"] as OuiObject ?? new OuiObject();
            foreach (var kv in allDefs)
            {
                if (ZodHoisted.IsMatch(kv.Key)) continue;
                bool isData = components != null ? !components.Contains(kv.Key) : actionNames.Contains(kv.Key);
                if (isData) defs["#/$defs/" + kv.Key] = kv.Value;
            }
            foreach (var kv in allDefs)
            {
                if (components != null ? !components.Contains(kv.Key) : defs.ContainsKey("#/$defs/" + kv.Key)) continue;
                map.Components[kv.Key] = CompileParams(kv.Value as OuiObject, defs);
            }
            // The call registry: the built-ins plus the library's functions and actions
            foreach (var kv in Builtins.BUILTIN_CALLS) map.CallDefs[kv.Key] = kv.Value;
            if (schema["functions"] is OuiObject functions)
            {
                foreach (var kv in functions)
                {
                    var p = (kv.Value as OuiObject)?["params"] as OuiObject;
                    map.CallDefs[kv.Key] = new CallDef { Kind = CallDefKind.Function, Params = CompileParams(p, defs) };
                }
            }
            if (actions != null)
            {
                foreach (var kv in actions)
                {
                    var p = (kv.Value as OuiObject)?["params"] as OuiObject;
                    map.CallDefs[kv.Key] = new CallDef { Kind = CallDefKind.Action, Params = CompileParams(p, defs) };
                }
            }
            return map;
        }

        /// <summary>A parser from a library JSON Schema document (createParser).</summary>
        public sealed class CompiledParser
        {
            public readonly ParamMap ParamMap;
            public readonly string RootName;

            public CompiledParser(ParamMap paramMap, string rootName)
            {
                ParamMap = paramMap;
                RootName = rootName;
            }

            public ParseResult Parse(string input) => Parser.Parse(input, ParamMap, RootName);
        }

        public static CompiledParser CreateParser(OuiObject schema, string rootName = null) =>
            new CompiledParser(CompileSchema(schema), rootName);

        public static IStreamParser CreateStreamingParser(OuiObject schema, string rootName = null) =>
            CreateStreamParser(CompileSchema(schema), rootName);
    }
}
