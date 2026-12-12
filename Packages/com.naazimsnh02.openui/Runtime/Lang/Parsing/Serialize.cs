// Port of lang-core/src/parser/serialize.ts @ d347e54
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenUI.Lang
{
    public static class Serialize
    {
        private static readonly Dictionary<string, int> Precedence = new Dictionary<string, int>
        {
            { "||", 2 }, { "&&", 3 }, { "==", 4 }, { "!=", 4 }, { ">", 5 }, { "<", 5 }, { ">=", 5 }, { "<=", 5 },
            { "+", 6 }, { "-", 6 }, { "*", 7 }, { "/", 7 }, { "%", 7 },
        };

        private static readonly Regex PlainKey = new Regex(@"^[A-Za-z_$][A-Za-z0-9_$]*\z", RegexOptions.CultureInvariant);

        private sealed class StatementCollector
        {
            private readonly List<KeyValuePair<string, string>> _statements = new List<KeyValuePair<string, string>>();
            private readonly HashSet<string> _registered = new HashSet<string>();

            public void Register(string id, string text)
            {
                if (!_registered.Add(id)) return;
                _statements.Add(new KeyValuePair<string, string>(id, text));
            }

            public bool Has(string id) => _registered.Contains(id);

            public List<KeyValuePair<string, string>> GetStatements() => _statements;
        }

        private static int Prec(string op) => Precedence.TryGetValue(op, out var p) ? p : 0;

        /// <summary>Serialize an AST node. <paramref name="calls"/> are the call names written with @.</summary>
        public static string SerializeAstNode(AstNode node, IReadOnlyDictionary<string, CallDef> calls)
        {
            switch (node)
            {
                case StrNode s: return Json.Quote(s.V);
                case NumNode n: return Ecma.NumberToString(n.V);
                case BoolNode b: return b.V ? "true" : "false";
                case NullNode _: return "null";
                case PhNode ph: return ph.N;
                case StateRefNode sr: return sr.N;
                case RuntimeRefNode rr: return rr.N;
                case ArrNode a:
                {
                    var parts = new List<string>();
                    foreach (var e in a.Els) parts.Add(SerializeAstNode(e, calls));
                    return "[" + string.Join(", ", parts) + "]";
                }
                case ObjNode o:
                {
                    var parts = new List<string>();
                    foreach (var kv in o.Entries)
                        parts.Add((PlainKey.IsMatch(kv.Key) ? kv.Key : Json.Quote(kv.Key)) + ": " + SerializeAstNode(kv.Value, calls));
                    return "{" + string.Join(", ", parts) + "}";
                }
                case BinOpNode bin:
                {
                    int prec = Prec(bin.Op);
                    return Operand(bin.Left, prec, calls) + " " + bin.Op + " " + Operand(bin.Right, prec + 1, calls);
                }
                case UnaryOpNode u: return u.Op + Operand(u.Operand, 8, calls);
                case TernaryNode t:
                    return Operand(t.Cond, 2, calls) + " ? " + Operand(t.Then, 2, calls) + " : " + Operand(t.Else, 2, calls);
                case MemberNode m: return Operand(m.Obj, 9, calls) + "." + m.Field;
                case IndexNode ix: return Operand(ix.Obj, 9, calls) + "[" + SerializeAstNode(ix.Index, calls) + "]";
                case AssignNode asg: return asg.Target + " = " + SerializeAstNode(asg.Value, calls);
                case CompNode c:
                {
                    var parts = new List<string>();
                    foreach (var a in c.Args) parts.Add(SerializeAstNode(a, calls));
                    var args = string.Join(", ", parts);
                    if (calls.ContainsKey(c.Name) && c.Name != "Action") return "@" + c.Name + "(" + args + ")";
                    return c.Name + "(" + args + ")";
                }
                case RefNode r: return r.N;
                default: return "null";
            }
        }

        private static string Operand(AstNode node, int min, IReadOnlyDictionary<string, CallDef> calls)
        {
            var inner = SerializeAstNode(node, calls);
            int prec = node is TernaryNode ? 1 : node is BinOpNode b ? Prec(b.Op) : node is UnaryOpNode ? 8 : 10;
            return prec < min ? "(" + inner + ")" : inner;
        }

        private static string SerializeValue(object value, ParamMap paramMap, StatementCollector collector)
        {
            switch (value)
            {
                case null: return "null";
                case string s: return Json.Quote(s);
                case bool b: return b ? "true" : "false";
                case ElementNode el: return SerializeElementValue(el, paramMap, collector);
                case AstNode ast: return SerializeAstNode(ast, Builtins.GetCallDefs(paramMap));
                case OuiList list:
                {
                    var items = new List<string>();
                    foreach (var el in list) items.Add(SerializeValue(el, paramMap, collector));
                    return "[" + string.Join(", ", items) + "]";
                }
                case OuiObject obj:
                {
                    var entries = new List<string>();
                    foreach (var kv in obj) entries.Add(kv.Key + ": " + SerializeValue(kv.Value, paramMap, collector));
                    return "{" + string.Join(", ", entries) + "}";
                }
                // A binding serializes as the variable it binds (upstream writes the marker object).
                case StateBinding sb: return sb.Name;
                case ReactiveAssign ra: return ra.Target;
                case ActionPlan plan:
                    return SerializeValue(new OuiObject { ["steps"] = Evaluator.StepsToData(plan) }, paramMap, collector);
                default:
                    if (Ecma.IsNumber(value)) return Ecma.NumberToString(Ecma.AsDouble(value));
                    return "null";
            }
        }

        private static string SerializeElementValue(ElementNode node, ParamMap paramMap, StatementCollector collector)
        {
            if (!string.IsNullOrEmpty(node.StatementId))
            {
                if (!collector.Has(node.StatementId))
                {
                    // Serialize the expression first (depth-first: children registered before parent)
                    var expr = SerializeElementExpr(node, paramMap, collector);
                    collector.Register(node.StatementId, node.StatementId + " = " + expr);
                }
                return node.StatementId;
            }
            return SerializeElementExpr(node, paramMap, collector);
        }

        private static string SerializeElementExpr(ElementNode node, ParamMap paramMap, StatementCollector collector)
        {
            if (paramMap.Components.TryGetValue(node.TypeName, out var parameters))
            {
                var args = new List<string>();
                foreach (var param in parameters) args.Add(SerializeValue(node.Props[param.Name], paramMap, collector));
                // Trim trailing null args of optional params
                while (args.Count > 0)
                {
                    if (args[args.Count - 1] != "null") break;
                    var param = parameters[args.Count - 1];
                    if (param.Required) break;
                    args.RemoveAt(args.Count - 1);
                }
                return node.TypeName + "(" + string.Join(", ", args) + ")";
            }
            var fallback = new List<string>();
            foreach (var kv in node.Props) fallback.Add(SerializeValue(kv.Value, paramMap, collector));
            return node.TypeName + "(" + string.Join(", ", fallback) + ")";
        }

        private static List<string> SerializeStateDeclarations(OuiObject stateDeclarations, ParamMap paramMap, StatementCollector collector)
        {
            var lines = new List<string>();
            foreach (var kv in stateDeclarations)
            {
                // Auto-declared null defaults can be omitted for cleaner output
                if (kv.Value == null) continue;
                lines.Add(kv.Key + " = " + SerializeValue(kv.Value, paramMap, collector));
            }
            return lines;
        }

        /// <summary>Convert an element tree back to openui-lang source text (jsonToOpenUI).</summary>
        public static string JsonToOpenUI(ElementNode json, ParamMap paramMap, OuiObject stateDeclarations = null)
        {
            var collector = new StatementCollector();
            var rootExpr = SerializeElementExpr(json, paramMap, collector);
            var rootId = string.IsNullOrEmpty(json.StatementId) ? "root" : json.StatementId;

            var lines = new List<string> { rootId + " = " + rootExpr };
            foreach (var stmt in collector.GetStatements())
            {
                if (stmt.Key == rootId) continue;
                lines.Add(stmt.Value);
            }
            if (stateDeclarations != null) lines.AddRange(SerializeStateDeclarations(stateDeclarations, paramMap, collector));
            return string.Join("\n", lines);
        }

        public static string JsonToOpenUI(ElementNode json, Library library, OuiObject stateDeclarations = null) =>
            JsonToOpenUI(json, Parser.CompileSchema(library.Schema), stateDeclarations);
    }
}
