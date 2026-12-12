// Port of lang-core/src/parser/materialize.ts @ d347e54 (and MaterializeCtx from parser/types.ts)
using System;
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>Materialization state for one parse pass (types.ts MaterializeCtx).</summary>
    public sealed class MaterializeCtx
    {
        public Dictionary<string, AstNode> Syms = new Dictionary<string, AstNode>();
        public ParamMap Cat;
        public List<ValidationError> Errors = new List<ValidationError>();
        public List<string> Unres = new List<string>();
        public HashSet<string> Visited = new HashSet<string>();
        public bool Partial;
        /// <summary>The statement currently being materialized (for error attribution).</summary>
        public string CurrentStatementId;
        /// <summary>Statement ids not yet reached: removed as they are touched. Remaining = orphaned.</summary>
        public HashSet<string> Unreached;
        /// <summary>Per-pass cache of resolved refs, keyed by "mode:name".</summary>
        public Dictionary<string, object> Memo;
    }

    public static class Materialize
    {
        /// <summary>True when a prop value contains AST nodes that need runtime evaluation.</summary>
        public static bool ContainsDynamicValue(object v)
        {
            switch (v)
            {
                case null: return false;
                case AstNode _: return true;
                case OuiList list:
                    foreach (var x in list)
                        if (ContainsDynamicValue(x)) return true;
                    return false;
                case ElementNode el:
                    if (el.HasDynamicProps.HasValue) return el.HasDynamicProps.Value;
                    foreach (var kv in el.Props)
                        if (ContainsDynamicValue(kv.Value)) return true;
                    return false;
                case OuiObject obj:
                    // A {steps: [...]} literal is evaluated too, so data cannot pose as custom action steps
                    if (obj["steps"] is OuiList) return true;
                    foreach (var kv in obj)
                        if (ContainsDynamicValue(kv.Value)) return true;
                    return false;
                default:
                    return false;
            }
        }

        /// <summary>Shallow copy of an element (<c>{ ...el }</c>).</summary>
        public static ElementNode CopyElement(ElementNode el)
        {
            return new ElementNode
            {
                TypeName = el.TypeName,
                StatementId = el.StatementId,
                ComponentId = el.ComponentId,
                Props = el.Props,
                Partial = el.Partial,
                HasDynamicProps = el.HasDynamicProps,
            };
        }

        /// <summary>
        /// Tag an element with the statement it came from. An element already tagged with another
        /// statement is a shared memoized node reached through an alias (<c>b = a</c>): copy it.
        /// </summary>
        public static ElementNode WithStatementId(ElementNode el, string id)
        {
            if (el.StatementId == null || el.StatementId == id)
            {
                el.StatementId = id;
                return el;
            }
            var copy = CopyElement(el);
            copy.StatementId = id;
            return copy;
        }

        private static object ResolveRef(string name, MaterializeCtx ctx, bool valueMode)
        {
            if (ctx.Visited.Contains(name) || !ctx.Syms.ContainsKey(name))
            {
                ctx.Unres.Add(name);
                return valueMode ? null : (object)new PhNode(name);
            }
            var target = ctx.Syms[name];
            ctx.Unreached?.Remove(name);
            // Query/Mutation declarations -> RuntimeRef (resolved at runtime by the evaluator)
            if (target is CompNode tc && Builtins.IsReservedCall(tc.Name))
            {
                var refType = tc.Name == Builtins.RESERVED_CALLS.Mutation ? RuntimeRefType.Mutation : RuntimeRefType.Query;
                return new RuntimeRefNode(name, refType);
            }
            var key = (valueMode ? "value:" : "expr:") + name;
            if (ctx.Memo == null) ctx.Memo = new Dictionary<string, object>();
            if (ctx.Memo.TryGetValue(key, out var memoized)) return memoized;
            ctx.Visited.Add(name);
            try
            {
                return WithStatement(ctx, name, () =>
                {
                    int unresBefore = ctx.Unres.Count;
                    object value = valueMode ? MaterializeValue(target, ctx) : MaterializeExpr(target, ctx);
                    if (valueMode && value is ElementNode el) value = WithStatementId(el, name);
                    if (ctx.Unres.Count == unresBefore) ctx.Memo[key] = value;
                    return value;
                });
            }
            finally
            {
                ctx.Visited.Remove(name);
            }
        }

        /// <summary>Run fn with ctx.CurrentStatementId set to id, so the issues it reports name that statement.</summary>
        public static TR WithStatement<TR>(MaterializeCtx ctx, string id, Func<TR> fn)
        {
            var prev = ctx.CurrentStatementId;
            ctx.CurrentStatementId = id;
            try
            {
                return fn();
            }
            finally
            {
                ctx.CurrentStatementId = prev;
            }
        }

        public static void WithStatement(MaterializeCtx ctx, string id, Action fn)
        {
            WithStatement<object>(ctx, id, () =>
            {
                fn();
                return null;
            });
        }

        /// <summary>Registry calls (functions and steps) and reserved calls stay AST for the runtime.</summary>
        private static bool IsRuntimeCall(string name, MaterializeCtx ctx) =>
            Builtins.GetCallDefs(ctx.Cat).ContainsKey(name) || Builtins.IsReservedCall(name);

        /// <summary>[Num 1, Ref x] with params [a, b] -> {a: Num 1, b: Ref x}; extra args dropped.</summary>
        public static OrderedMap<AstNode> NameArgs(List<AstNode> args, List<ParamDef> parameters)
        {
            var named = new OrderedMap<AstNode>();
            for (int i = 0; i < parameters.Count && i < args.Count; i++) named[parameters[i].Name] = args[i];
            return named;
        }

        /// <summary><c>@Percent("x", 4)</c> -> type-mismatch at parse time; the call becomes null (returns null).</summary>
        public static OrderedMap<AstNode> MapCallArgs(string name, List<AstNode> args, CallDef def, MaterializeCtx ctx)
        {
            var parameters = def.Params;
            if (args.Count > parameters.Count)
            {
                Validation.PushValidationIssue(ctx, name, "", new ValidationIssue
                {
                    Code = "excess-args",
                    Declared = parameters.Count,
                    Got = args.Count,
                });
            }
            var mapped = NameArgs(args, parameters);
            bool invalid = false;
            int errorsBefore = ctx.Errors.Count;
            foreach (var p in parameters)
            {
                bool hasArg = mapped.TryGetValue(p.Name, out var arg) && arg != null;
                object litV;
                if (hasArg)
                {
                    if (!Ast.TryLiteralValue(arg, out litV)) continue;
                }
                else litV = Undefined.Value;
                if (litV == null || litV is Undefined)
                {
                    if (!p.Required || p.HasDefault) continue;
                    Validation.PushValidationIssue(ctx, name, "/" + p.Name, new ValidationIssue
                    {
                        Code = hasArg ? "null-required" : "missing-required",
                        Signature = Validation.BuildParamsSignature(name, parameters),
                    });
                    invalid = true;
                    continue;
                }
                var next = Validation.ValidateSchemaValue(litV, p.Schema, name, "/" + p.Name, ctx);
                if (ReferenceEquals(next, Validation.INVALID)) next = Validation.ResolveInvalidValue(p.Required, p.HasDefault, p.DefaultValue);
                if (ReferenceEquals(next, Validation.INVALID)) invalid = true;
                else if (next is Undefined) mapped.Remove(p.Name);
                else if (!ReferenceEquals(next, litV) && !Ecma.StrictEquals(next, litV)) mapped[p.Name] = Ast.ToLiteralAst(next);
            }
            // An action never runs with a value the model did not write
            if (def.Kind == CallDefKind.Action && ctx.Errors.Count > errorsBefore) invalid = true;
            return invalid ? null : mapped;
        }

        /// <summary>Shallow copy of a call (<c>{ ...node, args }</c>).</summary>
        public static CompNode CopyComp(CompNode node, List<AstNode> args)
        {
            return new CompNode
            {
                Name = node.Name,
                Args = args,
                MappedProps = node.MappedProps,
                Fn = node.Fn,
                ComponentId = node.ComponentId,
            };
        }

        private static AstNode MaterializeCall(CompNode node, MaterializeCtx ctx, Func<AstNode, AstNode> materializeArg)
        {
            var args = new List<AstNode>(node.Args.Count);
            foreach (var a in node.Args) args.Add(materializeArg(a));
            Builtins.GetCallDefs(ctx.Cat).TryGetValue(node.Name, out var def);
            if (def == null || def.Lazy) return CopyComp(node, args);
            // Built-ins coerce their args, so only library calls are checked
            var mappedProps = def.Builtin ? NameArgs(args, def.Params) : MapCallArgs(node.Name, args, def, ctx);
            if (mappedProps != null)
            {
                var copy = CopyComp(node, args);
                copy.MappedProps = mappedProps;
                return copy;
            }
            // An invalid action step is an empty plan, a no-op
            if (def.Kind == CallDefKind.Action)
            {
                var empty = new CompNode { Name = "Action" };
                empty.Args.Add(new ArrNode());
                return empty;
            }
            return NullNode.Instance;
        }

        /// <summary>
        /// A lazy built-in like Each(arr, varName, template): scope the iterator variable during
        /// materialization so template refs resolve. Null when the node is not one.
        /// </summary>
        private static AstNode MaterializeLazyBuiltin(CompNode node, MaterializeCtx ctx, HashSet<string> scopedRefs)
        {
            Builtins.GetCallDefs(ctx.Cat).TryGetValue(node.Name, out var def);
            if (def == null || def.Kind != CallDefKind.Function || !def.Lazy || node.Args.Count < 3) return null;
            var varArg = node.Args[1];
            string varName = varArg is RefNode r ? r.N : varArg is StrNode s ? s.V : null;
            if (string.IsNullOrEmpty(varName)) return null;

            var nextScopedRefs = new HashSet<string>(scopedRefs) { varName };
            var recursedArgs = new List<AstNode>(node.Args.Count);
            for (int i = 0; i < node.Args.Count; i++)
                recursedArgs.Add(i == 1 ? node.Args[i] : MaterializeExprInternal(node.Args[i], ctx, nextScopedRefs));
            return CopyComp(node, recursedArgs);
        }

        private static List<AstNode> MapList(List<AstNode> list, Func<AstNode, AstNode> fn)
        {
            var output = new List<AstNode>(list.Count);
            foreach (var x in list) output.Add(fn(x));
            return output;
        }

        private static AstNode MaterializeExprInternal(AstNode node, MaterializeCtx ctx, HashSet<string> scopedRefs)
        {
            switch (node)
            {
                case RefNode r:
                    return scopedRefs.Contains(r.N) ? node : (AstNode)ResolveRef(r.N, ctx, false);
                case PhNode _:
                    return node;
                case CompNode c:
                {
                    if (c.Fn && !IsRuntimeCall(c.Name, ctx))
                    {
                        Validation.PushValidationIssue(ctx, c.Name, "", new ValidationIssue { Code = "unknown-function" });
                        return NullNode.Instance;
                    }
                    var lazy = MaterializeLazyBuiltin(c, ctx, scopedRefs);
                    if (lazy != null) return lazy;
                    // Built-ins, library functions, action steps, reserved calls: keep as AST
                    if (IsRuntimeCall(c.Name, ctx))
                        return MaterializeCall(c, ctx, a => MaterializeExprInternal(a, ctx, scopedRefs));
                    var recursedArgs = MapList(c.Args, a => MaterializeExprInternal(a, ctx, scopedRefs));
                    // Catalog component: add mappedProps for the evaluator
                    if (ctx.Cat != null && ctx.Cat.Components.TryGetValue(c.Name, out var parameters))
                    {
                        var mappedProps = new OrderedMap<AstNode>();
                        for (int i = 0; i < parameters.Count && i < recursedArgs.Count; i++)
                            mappedProps[parameters[i].Name] = recursedArgs[i];
                        var copy = CopyComp(c, recursedArgs);
                        copy.MappedProps = mappedProps;
                        return copy;
                    }
                    // Unknown component in expression: push error (same as value path)
                    Validation.PushValidationIssue(ctx, c.Name, "", new ValidationIssue
                    {
                        Code = "unknown-component",
                        Available = ctx.Cat != null ? new List<string>(ctx.Cat.Components.Keys) : null,
                    });
                    return CopyComp(c, recursedArgs);
                }
                case ArrNode a:
                    return new ArrNode { Els = MapList(a.Els, e => MaterializeExprInternal(e, ctx, scopedRefs)) };
                case ObjNode o:
                {
                    var copy = new ObjNode();
                    foreach (var kv in o.Entries)
                        copy.Entries.Add(new KeyValuePair<string, AstNode>(kv.Key, MaterializeExprInternal(kv.Value, ctx, scopedRefs)));
                    return copy;
                }
                case BinOpNode b:
                    return new BinOpNode
                    {
                        Op = b.Op,
                        Left = MaterializeExprInternal(b.Left, ctx, scopedRefs),
                        Right = MaterializeExprInternal(b.Right, ctx, scopedRefs),
                    };
                case UnaryOpNode u:
                    return new UnaryOpNode { Op = u.Op, Operand = MaterializeExprInternal(u.Operand, ctx, scopedRefs) };
                case TernaryNode t:
                    return new TernaryNode
                    {
                        Cond = MaterializeExprInternal(t.Cond, ctx, scopedRefs),
                        Then = MaterializeExprInternal(t.Then, ctx, scopedRefs),
                        Else = MaterializeExprInternal(t.Else, ctx, scopedRefs),
                    };
                case MemberNode m:
                    return new MemberNode { Obj = MaterializeExprInternal(m.Obj, ctx, scopedRefs), Field = m.Field };
                case IndexNode ix:
                    return new IndexNode
                    {
                        Obj = MaterializeExprInternal(ix.Obj, ctx, scopedRefs),
                        Index = MaterializeExprInternal(ix.Index, ctx, scopedRefs),
                    };
                case AssignNode asg:
                    return new AssignNode { Target = asg.Target, Value = MaterializeExprInternal(asg.Value, ctx, scopedRefs) };
                default:
                    // Literals, StateRef, RuntimeRef: pass through unchanged
                    return node;
            }
        }

        /// <summary>Normalize an AST node for use inside runtime expressions: resolves Refs, maps catalog calls.</summary>
        public static AstNode MaterializeExpr(AstNode node, MaterializeCtx ctx) =>
            MaterializeExprInternal(node, ctx, new HashSet<string>());

        /// <summary>
        /// Schema-aware materialization: resolves refs, maps positional args to named props, validates
        /// required props, applies defaults, converts literals to plain values and keeps runtime
        /// expressions as AST. Returns an ElementNode, an AstNode, a plain value, or null.
        /// </summary>
        public static object MaterializeValue(AstNode node, MaterializeCtx ctx)
        {
            switch (node)
            {
                case RefNode r:
                    return ResolveRef(r.N, ctx, true);
                case StrNode s:
                    return s.V;
                case NumNode n:
                    return n.V;
                case BoolNode b:
                    return b.V;
                case NullNode _:
                    return null;
                case PhNode _:
                    return null;
                case ArrNode a:
                {
                    var items = new OuiList();
                    foreach (var e in a.Els)
                    {
                        // Drop unresolved placeholders from arrays
                        if (e is PhNode) continue;
                        var value = MaterializeValue(e, ctx);
                        // Drop null entries from component/ref resolution
                        if (value == null && (e is CompNode || e is RefNode)) continue;
                        items.Add(value);
                    }
                    return items;
                }
                case ObjNode o:
                {
                    var obj = new OuiObject();
                    foreach (var kv in o.Entries) obj[kv.Key] = MaterializeValue(kv.Value, ctx);
                    return obj;
                }
                case CompNode c:
                    return MaterializeComp(c, ctx);
                default:
                    if (Ast.IsRuntimeExpr(node)) return MaterializeExpr(node, ctx);
                    return node;
            }
        }

        private static object MaterializeComp(CompNode node, MaterializeCtx ctx)
        {
            var name = node.Name;
            var args = node.Args;

            if (node.Fn && !IsRuntimeCall(name, ctx))
            {
                Validation.PushValidationIssue(ctx, name, "", new ValidationIssue { Code = "unknown-function" });
                return null;
            }

            // Inline Query/Mutation (not from a statement-level declaration) -> validation error
            if (Builtins.IsReservedCall(name))
            {
                Validation.PushValidationIssue(ctx, name, "", new ValidationIssue { Code = "inline-reserved" });
                return null;
            }

            // Built-ins, library functions and action steps -> preserve as AST for runtime
            if (IsRuntimeCall(name, ctx))
            {
                var lazy = MaterializeLazyBuiltin(node, ctx, new HashSet<string>());
                if (lazy != null) return lazy;
                return MaterializeCall(node, ctx, a => MaterializeExpr(a, ctx));
            }

            List<ParamDef> parameters = null;
            if (ctx.Cat == null || !ctx.Cat.Components.TryGetValue(name, out parameters))
            {
                // Unknown component: error and drop from tree
                Validation.PushValidationIssue(ctx, name, "", new ValidationIssue
                {
                    Code = "unknown-component",
                    Available = ctx.Cat != null ? new List<string>(ctx.Cat.Components.Keys) : null,
                });
                return null;
            }

            var props = new OuiObject();
            // Set when a REQUIRED prop holds invalid data with no default to fall back on
            bool dropComponent = false;
            for (int i = 0; i < parameters.Count && i < args.Count; i++)
            {
                var param = parameters[i];
                var value = MaterializeValue(args[i], ctx);
                props[param.Name] = value;
                if (param.Schema == null) continue;
                var next = Validation.ValidateSchemaValue(value, param.Schema, name, "/" + param.Name, ctx);
                if (ReferenceEquals(next, Validation.INVALID))
                {
                    next = Validation.ResolveInvalidValue(param.Required, param.HasDefault, param.DefaultValue);
                    if (ReferenceEquals(next, Validation.INVALID)) dropComponent = true;
                    else if (next is Undefined) props.Remove(param.Name);
                }
                if (!ReferenceEquals(next, Validation.INVALID) && !(next is Undefined)) props[param.Name] = next;
            }

            // Report excess positional args (extra args are silently dropped)
            if (args.Count > parameters.Count)
            {
                Validation.PushValidationIssue(ctx, name, "", new ValidationIssue
                {
                    Code = "excess-args",
                    Declared = parameters.Count,
                    Got = args.Count,
                });
            }

            // Validate required props: try the default first before dropping
            var stillInvalid = new List<ParamDef>();
            foreach (var p in parameters)
            {
                if (!p.Required || (props.ContainsKey(p.Name) && props[p.Name] != null)) continue;
                if (p.HasDefault)
                {
                    props[p.Name] = p.DefaultValue;
                    continue;
                }
                stillInvalid.Add(p);
            }
            if (stillInvalid.Count > 0)
            {
                foreach (var p in stillInvalid)
                {
                    Validation.PushValidationIssue(ctx, name, "/" + p.Name, new ValidationIssue
                    {
                        Code = props.ContainsKey(p.Name) ? "null-required" : "missing-required",
                        Signature = Validation.BuildParamsSignature(name, parameters),
                    });
                }
                return null;
            }

            // A required prop with unsalvageable data (no default) drops the component
            if (dropComponent) return null;

            bool hasDynamicProps = false;
            foreach (var kv in props)
            {
                if (ContainsDynamicValue(kv.Value))
                {
                    hasDynamicProps = true;
                    break;
                }
            }
            return new ElementNode
            {
                TypeName = name,
                Props = props,
                Partial = ctx.Partial,
                HasDynamicProps = hasDynamicProps,
                ComponentId = node.ComponentId,
            };
        }
    }
}
