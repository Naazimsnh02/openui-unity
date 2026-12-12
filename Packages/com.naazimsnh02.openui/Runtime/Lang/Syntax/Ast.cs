// Port of lang-core/src/parser/ast.ts @ d347e54
using System;
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>The <c>k</c> discriminant of an AST node.</summary>
    public enum AstKind
    {
        Comp, Str, Num, Bool, Null, Arr, Obj, Ref, Ph,
        StateRef, RuntimeRef, BinOp, UnaryOp, Ternary, Member, Index, Assign,
    }

    /// <summary>
    /// Every value that can appear in an OpenUI Lang expression. Nodes are immutable after parsing
    /// by convention (fields are public for a 1:1 port; do not mutate shared nodes).
    /// </summary>
    public abstract class AstNode
    {
        public abstract AstKind K { get; }
    }

    /// <summary>A component or function call: <c>Header("Hello")</c>, <c>@Count(x)</c>.</summary>
    public sealed class CompNode : AstNode
    {
        public override AstKind K => AstKind.Comp;
        public string Name;
        public List<AstNode> Args = new List<AstNode>();
        /// <summary>Named props after positional mapping; null when not mapped.</summary>
        public OrderedMap<AstNode> MappedProps;
        /// <summary>Set on an <c>@Name(...)</c> call whose name is not a built-in or action step.</summary>
        public bool Fn;
        /// <summary>The call's id: its statement's name, or <c>name.n</c> for the nth call inside it.</summary>
        public string ComponentId;
    }

    public sealed class StrNode : AstNode
    {
        public override AstKind K => AstKind.Str;
        public string V;
        public StrNode(string v) { V = v; }
    }

    public sealed class NumNode : AstNode
    {
        public override AstKind K => AstKind.Num;
        public double V;
        public NumNode(double v) { V = v; }
    }

    public sealed class BoolNode : AstNode
    {
        public override AstKind K => AstKind.Bool;
        public bool V;
        public BoolNode(bool v) { V = v; }
    }

    public sealed class NullNode : AstNode
    {
        public static readonly NullNode Instance = new NullNode();
        private NullNode() { }
        public override AstKind K => AstKind.Null;
    }

    public sealed class ArrNode : AstNode
    {
        public override AstKind K => AstKind.Arr;
        public List<AstNode> Els = new List<AstNode>();
    }

    public sealed class ObjNode : AstNode
    {
        public override AstKind K => AstKind.Obj;
        /// <summary>Entries in source order. Duplicate keys are kept as written.</summary>
        public List<KeyValuePair<string, AstNode>> Entries = new List<KeyValuePair<string, AstNode>>();
    }

    /// <summary>A reference to another statement: <c>myTable</c>.</summary>
    public sealed class RefNode : AstNode
    {
        public override AstKind K => AstKind.Ref;
        public string N;
        public RefNode(string n) { N = n; }
    }

    /// <summary>A placeholder for an unresolvable reference.</summary>
    public sealed class PhNode : AstNode
    {
        public override AstKind K => AstKind.Ph;
        public string N;
        public PhNode(string n) { N = n; }
    }

    /// <summary>A reactive state variable: <c>$count</c>. N includes the $.</summary>
    public sealed class StateRefNode : AstNode
    {
        public override AstKind K => AstKind.StateRef;
        public string N;
        public StateRefNode(string n) { N = n; }
    }

    public enum RuntimeRefType { Query, Mutation }

    /// <summary>A reference resolved at runtime, e.g. a Query result.</summary>
    public sealed class RuntimeRefNode : AstNode
    {
        public override AstKind K => AstKind.RuntimeRef;
        public string N;
        public RuntimeRefType RefType;
        public RuntimeRefNode(string n, RuntimeRefType refType) { N = n; RefType = refType; }
    }

    public sealed class BinOpNode : AstNode
    {
        public override AstKind K => AstKind.BinOp;
        public string Op;
        public AstNode Left;
        public AstNode Right;
    }

    public sealed class UnaryOpNode : AstNode
    {
        public override AstKind K => AstKind.UnaryOp;
        public string Op;
        public AstNode Operand;
    }

    public sealed class TernaryNode : AstNode
    {
        public override AstKind K => AstKind.Ternary;
        public AstNode Cond;
        public AstNode Then;
        public AstNode Else;
    }

    public sealed class MemberNode : AstNode
    {
        public override AstKind K => AstKind.Member;
        public AstNode Obj;
        public string Field;
    }

    public sealed class IndexNode : AstNode
    {
        public override AstKind K => AstKind.Index;
        public AstNode Obj;
        public AstNode Index;
    }

    /// <summary>State assignment: <c>$count = $count + 1</c>. Target includes the $.</summary>
    public sealed class AssignNode : AstNode
    {
        public override AstKind K => AstKind.Assign;
        public string Target;
        public AstNode Value;
    }

    /// <summary>Tool/Query call shape extracted from a Comp node.</summary>
    public sealed class CallNode
    {
        public string Callee;
        public List<AstNode> Args = new List<AstNode>();
    }

    public enum StatementKind { Value, State, Query, Mutation }

    /// <summary>A typed statement; its kind is known at parse time.</summary>
    public sealed class Statement
    {
        public StatementKind Kind;
        public string Id;
        /// <summary>The expression (value, query, mutation) or the initializer (state).</summary>
        public AstNode Expr;
        /// <summary>Set for query and mutation statements.</summary>
        public CallNode Call;
    }

    public static class Ast
    {
        public static bool IsRuntimeExpr(AstNode node)
        {
            switch (node.K)
            {
                case AstKind.StateRef:
                case AstKind.RuntimeRef:
                case AstKind.BinOp:
                case AstKind.UnaryOp:
                case AstKind.Ternary:
                case AstKind.Member:
                case AstKind.Index:
                case AstKind.Assign:
                    return true;
                default:
                    return false;
            }
        }

        public static void Walk(AstNode node, Action<AstNode> visit)
        {
            visit(node);
            switch (node)
            {
                case CompNode c:
                    foreach (var a in c.Args) Walk(a, visit);
                    if (c.MappedProps != null) foreach (var kv in c.MappedProps) Walk(kv.Value, visit);
                    break;
                case ArrNode a:
                    foreach (var e in a.Els) Walk(e, visit);
                    break;
                case ObjNode o:
                    foreach (var kv in o.Entries) Walk(kv.Value, visit);
                    break;
                case BinOpNode b:
                    Walk(b.Left, visit);
                    Walk(b.Right, visit);
                    break;
                case UnaryOpNode u:
                    Walk(u.Operand, visit);
                    break;
                case TernaryNode t:
                    Walk(t.Cond, visit);
                    Walk(t.Then, visit);
                    Walk(t.Else, visit);
                    break;
                case MemberNode m:
                    Walk(m.Obj, visit);
                    break;
                case IndexNode i:
                    Walk(i.Obj, visit);
                    Walk(i.Index, visit);
                    break;
                case AssignNode s:
                    Walk(s.Value, visit);
                    break;
            }
        }

        /// <summary>A runtime value (null, bool, double, string, OuiList, OuiObject) to literal AST.</summary>
        public static AstNode ToLiteralAst(object value)
        {
            switch (value)
            {
                case null: return NullNode.Instance;
                case string s: return new StrNode(s);
                case double d: return new NumNode(d);
                case int i: return new NumNode(i);
                case long l: return new NumNode(l);
                case float f: return new NumNode(f);
                case bool b: return new BoolNode(b);
                case OuiList list:
                {
                    var arr = new ArrNode();
                    foreach (var e in list) arr.Els.Add(ToLiteralAst(e));
                    return arr;
                }
                case OuiObject obj:
                {
                    var o = new ObjNode();
                    foreach (var kv in obj) o.Entries.Add(new KeyValuePair<string, AstNode>(kv.Key, ToLiteralAst(kv.Value)));
                    return o;
                }
                default: return NullNode.Instance;
            }
        }

        /// <summary>Literal AST to a runtime value; false for a Ref, call or expression.</summary>
        public static bool TryLiteralValue(AstNode node, out object value)
        {
            value = null;
            switch (node)
            {
                case StrNode s: value = s.V; return true;
                case NumNode n: value = n.V; return true;
                case BoolNode b: value = b.V; return true;
                case NullNode _: return true;
                case ArrNode a:
                {
                    var list = new OuiList();
                    foreach (var e in a.Els)
                    {
                        if (!TryLiteralValue(e, out var v)) return false;
                        list.Add(v);
                    }
                    value = list;
                    return true;
                }
                case ObjNode o:
                {
                    var obj = new OuiObject();
                    foreach (var kv in o.Entries)
                    {
                        if (!TryLiteralValue(kv.Value, out var v)) return false;
                        obj[kv.Key] = v;
                    }
                    value = obj;
                    return true;
                }
                default: return false;
            }
        }
    }
}
