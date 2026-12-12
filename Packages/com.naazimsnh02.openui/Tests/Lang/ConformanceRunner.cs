// Port of the Level 1 parts of lang-core/src/__tests__/conformance.test.ts @ d347e54:
// the canonical summarizer, the comparison rules of spec/fixtures/1.0/README.md, and the
// program / streaming / editing / roundtrip / validation runners.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenUI.Lang.Tests
{
    /// <summary>The canonical result of a program at stream end.</summary>
    public sealed class CanonicalResult
    {
        public ElementNode Tree;
        public OuiObject Actual = new OuiObject();
    }

    public sealed class ConformanceRunner
    {
        private readonly Library _library;
        private readonly Dictionary<string, List<string>> _actionParams = new Dictionary<string, List<string>>();

        public ConformanceRunner(Library library)
        {
            _library = library;
            if (library.Actions != null)
            {
                foreach (var kv in library.Actions)
                {
                    var keys = new List<string>();
                    if ((kv.Value as OuiObject)?["params"] is OuiObject p && p["properties"] is OuiObject props)
                        foreach (var pk in props) keys.Add(pk.Key);
                    _actionParams[kv.Key] = keys;
                }
            }
        }

        /// <summary>The fixture library with the client-supplied <c>@Upper</c> implementation.</summary>
        public static Library FixtureLibrary()
        {
            var library = Library.FromSpecJson(Fixtures.LibraryJson);
            library.RegisterFunction("Upper", args => (args["text"] == null ? "" : Ecma.ToJsString(args["text"])).ToUpperInvariant());
            return library;
        }

        public Library Library => _library;

        public ParseResult Parse(string text) => _library.Parse(text);

        // ─── Summary (README, "How the tree is summarized") ───

        private object SummarizeAction(ActionStep s, Func<AstNode, object> ev)
        {
            var result = new OuiObject();
            switch (s.Type)
            {
                case ActionStepTypes.ContinueConversation:
                    result["action"] = "ToAssistant";
                    result["args"] = s.Context == null ? new OuiList { s.Message } : new OuiList { s.Message, s.Context };
                    return result;
                case ActionStepTypes.OpenUrl:
                    result["action"] = "OpenUrl";
                    result["args"] = new OuiList { s.Url };
                    return result;
                case ActionStepTypes.Set:
                    result["action"] = "Set";
                    result["args"] = new OuiList { s.Target, s.ValueAst != null ? ev(s.ValueAst) : null };
                    return result;
                case ActionStepTypes.Reset:
                    result["action"] = "Reset";
                    result["args"] = new OuiList(s.Targets?.Cast<object>() ?? Enumerable.Empty<object>());
                    return result;
                case ActionStepTypes.Run:
                    result["action"] = "Run";
                    result["args"] = new OuiList { s.StatementId };
                    return result;
                default:
                {
                    var parameters = s.Params ?? new OuiObject();
                    List<string> keys;
                    if (s.Name == null || !_actionParams.TryGetValue(s.Name, out keys)) keys = new List<string>(parameters.Keys);
                    result["action"] = s.Name;
                    result["args"] = new OuiList(keys.Select(k => Summarize(parameters[k], ev)));
                    return result;
                }
            }
        }

        public object Summarize(object v, Func<AstNode, object> ev)
        {
            switch (v)
            {
                case null: return null;
                case string _:
                case bool _: return v;
                case OuiList list: return new OuiList(list.Select(x => Summarize(x, ev)));
                case ElementNode el:
                {
                    var props = new OuiObject();
                    foreach (var kv in el.Props)
                    {
                        var s = Summarize(kv.Value, ev);
                        if (s != null) props[kv.Key] = s;
                    }
                    return new OuiObject { ["type"] = el.TypeName, ["props"] = props };
                }
                case ActionPlan plan:
                    return new OuiObject { ["actions"] = new OuiList(plan.Steps.Select(s => SummarizeAction(s, ev))) };
                case StateBinding b:
                    return new OuiObject { ["$binding"] = b.Name };
                case ReactiveAssign ra:
                    return new OuiObject { ["$binding"] = ra.Target };
                case OuiObject o:
                {
                    if (o["steps"] is OuiList steps)
                        return new OuiObject { ["actions"] = new OuiList(steps.Select(s => SummarizeAction(Evaluator.StepFromData(s), ev))) };
                    var result = new OuiObject();
                    foreach (var kv in o) result[kv.Key] = Summarize(kv.Value, ev);
                    return result;
                }
                case AstNode ast:
                    return AstToData(ast);
                default:
                    return Ecma.IsNumber(v) ? (object)Ecma.AsDouble(v) : null;
            }
        }

        /// <summary>An AST node as upstream's plain object (<c>{ k: "BinOp", op, left, right }</c>).</summary>
        public static OuiObject AstToData(AstNode node)
        {
            var o = new OuiObject { ["k"] = node.K.ToString() };
            switch (node)
            {
                case StrNode s: o["v"] = s.V; break;
                case NumNode n: o["v"] = n.V; break;
                case BoolNode b: o["v"] = b.V; break;
                case ArrNode a: o["els"] = new OuiList(a.Els.Select(e => (object)AstToData(e))); break;
                case ObjNode ob:
                    o["entries"] = new OuiList(ob.Entries.Select(kv => (object)new OuiList { kv.Key, AstToData(kv.Value) }));
                    break;
                case RefNode r: o["n"] = r.N; break;
                case PhNode ph: o["n"] = ph.N; break;
                case StateRefNode sr: o["n"] = sr.N; break;
                case RuntimeRefNode rr:
                    o["n"] = rr.N;
                    o["refType"] = rr.RefType == RuntimeRefType.Mutation ? "mutation" : "query";
                    break;
                case BinOpNode bin:
                    o["op"] = bin.Op;
                    o["left"] = AstToData(bin.Left);
                    o["right"] = AstToData(bin.Right);
                    break;
                case UnaryOpNode u:
                    o["op"] = u.Op;
                    o["operand"] = AstToData(u.Operand);
                    break;
                case TernaryNode t:
                    o["cond"] = AstToData(t.Cond);
                    o["then"] = AstToData(t.Then);
                    o["else"] = AstToData(t.Else);
                    break;
                case MemberNode m:
                    o["obj"] = AstToData(m.Obj);
                    o["field"] = m.Field;
                    break;
                case IndexNode ix:
                    o["obj"] = AstToData(ix.Obj);
                    o["index"] = AstToData(ix.Index);
                    break;
                case AssignNode asg:
                    o["target"] = asg.Target;
                    o["value"] = AstToData(asg.Value);
                    break;
                case CompNode c:
                    o["name"] = c.Name;
                    o["args"] = new OuiList(c.Args.Select(e => (object)AstToData(e)));
                    if (c.MappedProps != null)
                    {
                        var mp = new OuiObject();
                        foreach (var kv in c.MappedProps) mp[kv.Key] = AstToData(kv.Value);
                        o["mappedProps"] = mp;
                    }
                    if (c.Fn) o["fn"] = true;
                    if (c.ComponentId != null) o["componentId"] = c.ComponentId;
                    break;
            }
            return o;
        }

        /// <summary>The canonical result at stream end, plus the evaluated tree for the roundtrip check.</summary>
        public CanonicalResult EvaluateResult(ParseResult result)
        {
            var store = new StateStore();
            store.Initialize(result.StateDeclarations ?? new OuiObject(), new OuiObject());
            EvaluationContext ctx = null;
            ctx = _library.CreateEvaluationContext(
                name => store.Get(name),
                name =>
                {
                    var q = result.QueryStatements.FirstOrDefault(s => s.StatementId == name);
                    if (q != null) return q.DefaultsAst != null ? Evaluator.Evaluate(q.DefaultsAst, ctx) : null;
                    if (result.MutationStatements.Any(s => s.StatementId == name))
                        return new OuiObject { ["status"] = "idle", ["data"] = null, ["error"] = null };
                    return null;
                });
            var runtimeErrors = new List<OpenUIError>();
            var tree = EvaluateTree.EvaluateRoot(result, new EvalContext { Ctx = ctx, Library = _library, Store = store, Errors = runtimeErrors });

            var errorObjects = new OuiList();
            foreach (var e in result.Errors)
            {
                var o = new OuiObject { ["source"] = "parser", ["code"] = e.Code, ["component"] = e.Component };
                if (!string.IsNullOrEmpty(e.Path)) o["path"] = e.Path;
                o["message"] = e.Message;
                if (e.StatementId != null) o["statementId"] = e.StatementId;
                if (e.IsWarning) o["severity"] = "warning";
                errorObjects.Add(o);
            }
            foreach (var e in runtimeErrors)
            {
                var o = new OuiObject { ["source"] = e.Source, ["code"] = e.Code, ["message"] = e.Message };
                if (e.StatementId != null) o["statementId"] = e.StatementId;
                if (e.Component != null) o["component"] = e.Component;
                if (e.Path != null) o["path"] = e.Path;
                if (e.Hint != null) o["hint"] = e.Hint;
                errorObjects.Add(o);
            }
            var errors = new OuiList();
            foreach (OuiObject eo in errorObjects)
            {
                var o = new OuiObject { ["code"] = eo["code"] };
                if (eo["statementId"] != null) o["statementId"] = eo["statementId"];
                errors.Add(o);
            }

            var canonical = new CanonicalResult { Tree = tree };
            canonical.Actual["root"] = Summarize(tree, ast => Evaluator.Evaluate(ast, ctx));
            canonical.Actual["errors"] = errors;
            canonical.Actual["errorObjects"] = errorObjects;
            canonical.Actual["unresolved"] = new OuiList(result.Unresolved.Cast<object>());
            canonical.Actual["orphans"] = new OuiList(result.Orphaned.Cast<object>());
            canonical.Actual["incomplete"] = result.Incomplete;
            canonical.Actual["state"] = Summarize(result.StateDeclarations ?? new OuiObject(), ast => null);
            return canonical;
        }

        // ─── Comparison (README, "Comparison") ───

        public static bool Same(object a, object b) => Json.DeepEquals(a, b);

        /// <summary>Each expected entry claims its own actual entry that agrees on the keys it lists.</summary>
        private static bool Claims(OuiList expected, OuiList actual)
        {
            var pool = actual.Cast<OuiObject>().ToList();
            foreach (var e in expected.Cast<OuiObject>().OrderByDescending(x => x.Count))
            {
                int i = pool.FindIndex(a => e.All(kv => Same(kv.Value, a[kv.Key])));
                if (i < 0) return false;
                pool.RemoveAt(i);
            }
            return true;
        }

        private static object AsSet(object xs)
        {
            if (!(xs is OuiList list)) return xs;
            var set = list.Select(x => x as string ?? Ecma.ToJsString(x)).Distinct().ToList();
            set.Sort(string.CompareOrdinal);
            return new OuiList(set.Cast<object>());
        }

        private static readonly string[] Optional = { "state", "statements", "errorObjects" };

        private static bool Compare(string key, object want, object got)
        {
            switch (key)
            {
                case "errors":
                    return want is OuiList w && got is OuiList g && w.Count == g.Count && Claims(w, g);
                case "unresolved":
                case "orphans":
                    return Same(AsSet(want), AsSet(got));
                case "errorObjects":
                    return want is OuiList w2 && got is OuiList g2 && Claims(w2, g2);
                default:
                    return Same(want, got);
            }
        }

        private static readonly string[] CompareKeys = { "root", "errors", "unresolved", "orphans", "incomplete", "state", "statements", "errorObjects" };

        public static string Pretty(object v) => Json.Stringify(v, 2);

        public List<string> Check(string id, OuiObject expected, ParseResult result, OuiList statements = null)
        {
            var canonical = EvaluateResult(result);
            var actual = canonical.Actual;
            actual["statements"] = statements;
            var diffs = new List<string>();
            foreach (var key in CompareKeys)
            {
                if (!expected.ContainsKey(key) && Optional.Contains(key)) continue;
                if (!Compare(key, expected[key], actual[key]))
                    diffs.Add(key + ":\n  expected " + Indent(Pretty(expected[key])) + "\n  got      " + Indent(Pretty(actual[key])));
            }

            if (id.Contains("-roundtrip-") && canonical.Tree != null)
            {
                var text = Serialize.JsonToOpenUI(canonical.Tree, _library);
                var again = EvaluateResult(Parse(text)).Actual["root"];
                if (!Same(again, expected["root"]))
                    diffs.Add("roundtrip: " + Json.Quote(text) + " parses to " + Indent(Pretty(again)));
            }
            return diffs;
        }

        private static string Indent(string s) => s.Replace("\n", "\n  ");

        // ─── Running a case ───

        private static readonly Regex StatementName = new Regex(@"^(\$?[A-Za-z0-9_]+)\s*=(?!=)", RegexOptions.CultureInvariant);

        public static Dictionary<string, string> ReadFiles(string caseDir)
        {
            var files = new Dictionary<string, string>();
            foreach (var f in Directory.GetFiles(caseDir))
                files[Path.GetFileName(f)] = File.ReadAllText(f, Encoding.UTF8).Replace("\r\n", "\n");
            return files;
        }

        /// <summary>The program a case parses: input.oui, the joined chunks, or the merged edit.</summary>
        public static string ProgramText(Dictionary<string, string> files)
        {
            if (files.TryGetValue("chunks.json", out var chunks))
                return string.Concat(((OuiList)Json.Parse(chunks)).Cast<string>());
            if (files.TryGetValue("patch.oui", out var patch)) return Merge.MergeStatements(files["input.oui"], patch);
            return files.TryGetValue("input.oui", out var input) ? input : null;
        }

        public List<string> RunProgram(string id, Dictionary<string, string> files)
        {
            var expected = (OuiObject)Json.Parse(files["expected.json"]);

            if (files.TryGetValue("chunks.json", out var chunksJson))
            {
                var chunks = ((OuiList)Json.Parse(chunksJson)).Cast<string>().ToList();
                var parser = _library.CreateStreamParser();
                for (int i = 0; i < chunks.Count; i++) parser.Push(chunks[i], i == chunks.Count - 1);
                var diffs = Check(id, expected, parser.GetResult(true)).Select(d => "streamed " + d).ToList();
                diffs.AddRange(Check(id, expected, Parse(string.Concat(chunks))).Select(d => "batch " + d));
                return diffs;
            }

            if (!files.TryGetValue("patch.oui", out var patch)) return Check(id, expected, Parse(files["input.oui"]));
            var merged = Merge.MergeStatements(files["input.oui"], patch);
            var statements = new OuiList();
            foreach (var line in merged.Split('\n'))
            {
                var m = StatementName.Match(line);
                if (m.Success) statements.Add(m.Groups[1].Value);
            }
            return Check(id, expected, Parse(merged), statements);
        }

        public static List<string> RunValidation(Dictionary<string, string> files)
        {
            var cases = (OuiList)((OuiObject)Json.Parse(files["validation.json"]))["cases"];
            var diffs = new List<string>();
            for (int i = 0; i < cases.Count; i++)
            {
                var c = (OuiObject)cases[i];
                var error = RuleValidation.Validate(c["value"], RuleValidation.ParseStructuredRules(c["rules"]));
                bool valid = (bool)c["valid"];
                if ((error == null) == valid) continue;
                diffs.Add("case " + i + " " + Json.Stringify(c["rules"]) + " " + Json.Stringify(c["value"]) + ": got " + (error == null ? "valid" : Json.Quote(error)));
            }
            return diffs;
        }

        public List<string> Run(string caseDir)
        {
            var files = ReadFiles(caseDir);
            return files.ContainsKey("validation.json") ? RunValidation(files) : RunProgram(Fixtures.Name(caseDir), files);
        }
    }
}
