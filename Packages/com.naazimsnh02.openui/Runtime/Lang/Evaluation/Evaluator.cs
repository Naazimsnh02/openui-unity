// Port of lang-core/src/runtime/evaluator.ts @ d347e54
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace OpenUI.Lang
{
    /// <summary>A library function as the evaluator runs it: its JSON schema entry plus the implementation.</summary>
    public sealed class RuntimeFunction
    {
        public string Description;
        /// <summary>JSON Schema object of the params; property order is the positional order.</summary>
        public OuiObject Params;
        /// <summary>JSON Schema of the return value, or null.</summary>
        public object Returns;
        /// <summary>Receives the args keyed by param name. Null when the client registered none (a call then reports an error).</summary>
        public Func<OuiObject, object> Fn;
    }

    /// <summary>Schema context for reactive-aware evaluation: which props are bindable.</summary>
    public sealed class SchemaContext
    {
        public Library Library;

        public SchemaContext(Library library)
        {
            Library = library;
        }

        /// <summary>True when the prop's schema is marked reactive (its signature prints <c>$binding&lt;T&gt;</c>).</summary>
        public bool IsReactiveProp(string typeName, string prop) => Library != null && Library.IsBindable(typeName, prop);
    }

    public sealed class EvaluationContext
    {
        /// <summary>Read a $variable from the store.</summary>
        public Func<string, object> GetState;
        /// <summary>Resolve a reference to another declaration's evaluated value.</summary>
        public Func<string, object> ResolveRef;
        /// <summary>Extra scope for $value injection during reactive prop evaluation.</summary>
        public OuiObject ExtraScope;
        /// <summary>Library functions with their implementations.</summary>
        public IReadOnlyDictionary<string, RuntimeFunction> Functions;
        /// <summary>Custom actions: the library schema's <c>actions</c> entries (each with <c>params</c>).</summary>
        public OuiObject Actions;
        /// <summary>Reports a runtime error, such as a library function call that evaluated to null.</summary>
        public Action<string> ReportError;

        public EvaluationContext Copy()
        {
            return new EvaluationContext
            {
                GetState = GetState,
                ResolveRef = ResolveRef,
                ExtraScope = ExtraScope,
                Functions = Functions,
                Actions = Actions,
                ReportError = ReportError,
            };
        }
    }

    /// <summary>
    /// The value of an <c>Assign</c> expression (<c>$count = $count + 1</c>): a deferred assignment.
    /// A bindable prop's <c>$var</c> evaluates to a <see cref="StateBinding"/> instead (upstream's
    /// ReactiveAssign with expr <c>$value</c>); both are "reactive assign" markers.
    /// </summary>
    public sealed class ReactiveAssign
    {
        public string Target;
        public AstNode Expr;
    }

    public static class Evaluator
    {
        public static bool IsReactiveAssign(object value) => value is StateBinding || value is ReactiveAssign;

        /// <summary>The target variable of a reactive assign marker.</summary>
        public static string ReactiveTarget(object value) =>
            value is StateBinding b ? b.Name : value is ReactiveAssign a ? a.Target : null;

        /// <summary>JavaScript property access <c>obj[key]</c> on the value model; absent reads null.</summary>
        public static object GetProperty(object obj, string key)
        {
            switch (obj)
            {
                case null: return null;
                case OuiObject o: return o[key];
                case OuiList list:
                {
                    if (key == "length") return (double)list.Count;
                    int idx = CanonicalIndex(key);
                    return idx >= 0 && idx < list.Count ? list[idx] : null;
                }
                case string s:
                {
                    if (key == "length") return (double)s.Length;
                    int idx = CanonicalIndex(key);
                    return idx >= 0 && idx < s.Length ? s[idx].ToString() : null;
                }
                case ElementNode el:
                    switch (key)
                    {
                        case "type": return "element";
                        case "typeName": return el.TypeName;
                        case "props": return el.Props;
                        case "statementId": return el.StatementId;
                        case "componentId": return el.ComponentId;
                        case "partial": return el.Partial;
                        default: return null;
                    }
                case ActionPlan plan:
                    return key == "steps" ? (object)StepsToData(plan) : null;
                case StateBinding b:
                    return key == "__reactive" ? "assign" : key == "target" ? b.Name : null;
                case ReactiveAssign ra:
                    return key == "__reactive" ? "assign" : key == "target" ? ra.Target : key == "expr" ? ra.Expr : null;
                default:
                    return null;
            }
        }

        /// <summary>A canonical array index ("0", "12"), or -1.</summary>
        private static int CanonicalIndex(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length > 9) return -1;
            if (key.Length > 1 && key[0] == '0') return -1;
            int n = 0;
            foreach (var c in key)
            {
                if (c < '0' || c > '9') return -1;
                n = n * 10 + (c - '0');
            }
            return n;
        }

        // ─── Evaluate ────────────────────────────────────────────────────────

        /// <summary>Evaluate an AST node to a runtime value.</summary>
        public static object Evaluate(AstNode node, EvaluationContext context, SchemaContext schemaCtx = null)
        {
            switch (node)
            {
                case StrNode s: return s.V;
                case NumNode n: return n.V;
                case BoolNode b: return b.V;
                case NullNode _: return null;
                case PhNode _: return null;
                case StateRefNode sr:
                {
                    if (context.ExtraScope != null)
                    {
                        var v = context.ExtraScope[sr.N];
                        if (v != null) return v;
                    }
                    return context.GetState?.Invoke(sr.N);
                }
                case RefNode r: return context.ResolveRef?.Invoke(r.N);
                case RuntimeRefNode rr: return context.ResolveRef?.Invoke(rr.N);
                case ArrNode a:
                {
                    var list = new OuiList();
                    foreach (var el in a.Els) list.Add(Evaluate(el, context));
                    return list;
                }
                case ObjNode o:
                {
                    var obj = new OuiObject();
                    foreach (var kv in o.Entries) obj[kv.Key] = Evaluate(kv.Value, context);
                    return obj;
                }
                case CompNode c: return EvaluateComp(c, context, schemaCtx);
                case BinOpNode bin: return EvaluateBinOp(bin, context);
                case UnaryOpNode u:
                    if (u.Op == "!") return !Ecma.ToBoolean(Evaluate(u.Operand, context));
                    if (u.Op == "-") return -Builtins.ToNumber(Evaluate(u.Operand, context));
                    return null;
                case TernaryNode t:
                    return Ecma.ToBoolean(Evaluate(t.Cond, context)) ? Evaluate(t.Then, context) : Evaluate(t.Else, context);
                case MemberNode m:
                {
                    var obj = Evaluate(m.Obj, context);
                    if (obj == null) return null;
                    // Array pluck: extract the field from every element
                    if (obj is OuiList list)
                    {
                        if (m.Field == "length") return (double)list.Count;
                        var plucked = new OuiList();
                        foreach (var item in list) plucked.Add(GetProperty(item, m.Field));
                        return plucked;
                    }
                    return GetProperty(obj, m.Field);
                }
                case IndexNode ix:
                {
                    var obj = Evaluate(ix.Obj, context);
                    var idx = Evaluate(ix.Index, context);
                    if (obj == null || idx == null) return null;
                    if (obj is OuiList list)
                    {
                        double d = Builtins.ToNumber(idx);
                        if (d >= 0 && d < list.Count && Math.Floor(d) == d) return list[(int)d];
                        return null;
                    }
                    return GetProperty(obj, Ecma.ToJsString(idx));
                }
                case AssignNode asg:
                    return new ReactiveAssign { Target = asg.Target, Expr = asg.Value };
                default:
                    return null;
            }
        }

        private static object EvaluateBinOp(BinOpNode node, EvaluationContext context)
        {
            // Short-circuit operators evaluate lazily
            if (node.Op == "&&")
            {
                var l = Evaluate(node.Left, context);
                return Ecma.ToBoolean(l) ? Evaluate(node.Right, context) : l;
            }
            if (node.Op == "||")
            {
                var l = Evaluate(node.Left, context);
                return Ecma.ToBoolean(l) ? l : Evaluate(node.Right, context);
            }

            var left = Evaluate(node.Left, context);
            var right = Evaluate(node.Right, context);
            switch (node.Op)
            {
                case "+":
                    if (left is string || right is string)
                    {
                        // Treat null as "" for string concat to avoid "textnull"
                        return (left == null ? "" : Ecma.ToJsString(left)) + (right == null ? "" : Ecma.ToJsString(right));
                    }
                    return Builtins.ToNumber(left) + Builtins.ToNumber(right);
                case "-": return Builtins.ToNumber(left) - Builtins.ToNumber(right);
                case "*": return Builtins.ToNumber(left) * Builtins.ToNumber(right);
                case "/":
                    // DSL design choice: division by zero returns 0
                    return Builtins.ToNumber(right) == 0 ? 0.0 : Builtins.ToNumber(left) / Builtins.ToNumber(right);
                case "%":
                    return Builtins.ToNumber(right) == 0 ? 0.0 : Ecma.Remainder(Builtins.ToNumber(left), Builtins.ToNumber(right));
                case "==": return Ecma.LooseEquals(left, right);
                case "!=": return !Ecma.LooseEquals(left, right);
                case ">": return Builtins.ToNumber(left) > Builtins.ToNumber(right);
                case "<": return Builtins.ToNumber(left) < Builtins.ToNumber(right);
                case ">=": return Builtins.ToNumber(left) >= Builtins.ToNumber(right);
                case "<=": return Builtins.ToNumber(left) <= Builtins.ToNumber(right);
                default: return null;
            }
        }

        private static object EvaluateComp(CompNode node, EvaluationContext context, SchemaContext schemaCtx)
        {
            // Built-ins coerce their args, so they skip validation. Lazy ones get them unevaluated.
            if (Builtins.BUILTINS.TryGetValue(node.Name, out var builtin))
            {
                if (builtin.Lazy) return EvaluateLazyBuiltin(node.Name, node.Args, context, schemaCtx);
                return builtin.Fn(EvaluateArgs(node, context));
            }
            // Built-in steps and Action([...]) -> an ActionPlan
            if (Builtins.IsStep(node.Name)) return EvaluateActionCall(node, context);
            if (context.Functions != null && context.Functions.TryGetValue(node.Name, out var fn))
                return CallFunction(node.Name, fn, node, context);
            // Custom actions: a one-step plan; any invalid arg gives an empty plan, a no-op
            if (context.Actions != null && context.Actions.ContainsKey(node.Name))
            {
                var def = context.Actions[node.Name] as OuiObject;
                var paramsSchema = def?["params"] as OuiObject ?? new OuiObject();
                var args = CallArgs(node, context, paramsSchema);
                if (MissesRequired(args, paramsSchema)) return new ActionPlan();
                var checkedParams = CheckValue(args, paramsSchema, node.Name, "", context, true);
                if (ReferenceEquals(checkedParams, Validation.INVALID)) return new ActionPlan();
                var step = new ActionStep
                {
                    Type = ActionStepTypes.CustomAction,
                    Name = node.Name,
                    Params = checkedParams as OuiObject ?? args,
                };
                lock (CustomSteps) CustomSteps.Add(step, null);
                var plan = new ActionPlan();
                plan.Steps.Add(step);
                return plan;
            }
            // Parser-mapped args -> named props. With schema context: a StateRef on a reactive prop
            // becomes a binding. Without: the StateRef stays AST for evaluate-tree.
            if (node.MappedProps != null)
            {
                var props = new OuiObject();
                foreach (var kv in node.MappedProps)
                {
                    var key = kv.Key;
                    var val = kv.Value;
                    bool reactive = schemaCtx != null && schemaCtx.IsReactiveProp(node.Name, key);
                    if (val is StateRefNode sr && reactive) props[key] = new StateBinding(sr.N);
                    else if (val is StateRefNode sr2) props[key] = schemaCtx != null ? context.GetState?.Invoke(sr2.N) : (object)val;
                    else props[key] = Evaluate(val, context, schemaCtx);
                }
                var result = new ElementNode
                {
                    TypeName = node.Name,
                    Props = props,
                    Partial = false,
                    HasDynamicProps = true,
                    ComponentId = node.ComponentId,
                };
                if (schemaCtx != null)
                {
                    foreach (var key in new List<string>(props.Keys))
                    {
                        var val = props[key];
                        if (val is ElementNode el) props[key] = EvaluateElementInline(el, context, schemaCtx);
                        else if (val is OuiList list)
                        {
                            var mapped = new OuiList();
                            foreach (var item in list)
                                mapped.Add(item is ElementNode ie ? EvaluateElementInline(ie, context, schemaCtx) : item);
                            props[key] = mapped;
                        }
                    }
                }
                return result;
            }
            // Only built-ins and mapped calls reach here; an unmapped call is null.
            return null;
        }

        /// <summary>Strip a reactive assign to its current value in a non-reactive context.</summary>
        public static object StripReactiveAssign(object value, EvaluationContext context)
        {
            if (!IsReactiveAssign(value)) return value;
            return context.GetState?.Invoke(ReactiveTarget(value));
        }

        /// <summary>Evaluate an element's props with schema awareness.</summary>
        private static ElementNode EvaluateElementInline(ElementNode el, EvaluationContext context, SchemaContext schemaCtx)
        {
            if (el.HasDynamicProps == false) return el;
            var evaluated = new OuiObject();
            foreach (var kv in el.Props)
            {
                bool reactive = schemaCtx.IsReactiveProp(el.TypeName, kv.Key);
                evaluated[kv.Key] = EvaluatePropInline(kv.Value, context, schemaCtx, reactive);
            }
            var copy = Materialize.CopyElement(el);
            copy.Props = evaluated;
            return copy;
        }

        private static object EvaluatePropInline(object value, EvaluationContext context, SchemaContext schemaCtx, bool reactive)
        {
            return EvaluateProp.EvaluatePropCore(value, context, schemaCtx, reactive,
                el => EvaluateElementInline(el, context, schemaCtx),
                (v, rs) => EvaluatePropInline(v, context, schemaCtx, rs));
        }

        /// <summary><c>@Percent(done, 10)</c> with done = 3 -> {part: 3, total: 10}.</summary>
        private static OuiObject EvaluateArgs(CompNode node, EvaluationContext context, List<ParamDef> parameters = null)
        {
            if (parameters == null)
                parameters = Builtins.BUILTIN_CALLS.TryGetValue(node.Name, out var def) ? def.Params : new List<ParamDef>();
            // The parser names args in MappedProps; an AST from ParseExpression alone is named here
            var named = node.MappedProps ?? Materialize.NameArgs(node.Args, parameters);
            var args = new OuiObject();
            foreach (var kv in named) args[kv.Key] = Evaluate(kv.Value, context);
            return args;
        }

        private static bool IsRequired(OuiObject paramsSchema, string key)
        {
            if (!(paramsSchema["required"] is OuiList req)) return false;
            foreach (var r in req)
                if (r is string s && s == key) return true;
            return false;
        }

        /// <summary>A library function's or action's args; an explicit null for an optional param is omitted, so its default applies.</summary>
        private static OuiObject CallArgs(CompNode node, EvaluationContext context, OuiObject paramsSchema)
        {
            var names = new List<ParamDef>();
            if (paramsSchema["properties"] is OuiObject props)
                foreach (var kv in props) names.Add(new ParamDef { Name = kv.Key, Required = false });
            var args = EvaluateArgs(node, context, names);
            foreach (var key in new List<string>(args.Keys))
                if (args[key] == null && !IsRequired(paramsSchema, key)) args.Remove(key);
            return args;
        }

        /// <summary>Validate against a schema, reporting each error; strict: any error gives INVALID.</summary>
        private static object CheckValue(object value, object schema, string name, string path, EvaluationContext context, bool strict = false)
        {
            var ctx = new MaterializeCtx { Partial = false };
            var checkedValue = Validation.ValidateSchemaValue(value, schema, name, path, ctx);
            foreach (var e in ctx.Errors) context.ReportError?.Invoke("@" + name + ": " + e.Message);
            return strict && ctx.Errors.Count > 0 ? Validation.INVALID : checkedValue;
        }

        /// <summary><c>@Percent($p)</c> with $p unset -> null, no error.</summary>
        private static bool MissesRequired(OuiObject args, OuiObject paramsSchema)
        {
            if (!(paramsSchema["required"] is OuiList req)) return false;
            var props = paramsSchema["properties"] as OuiObject;
            foreach (var r in req)
            {
                if (!(r is string key)) continue;
                if (args[key] == null && !Validation.TryGetSchemaDefaultValue(props?[key], out _)) return true;
            }
            return false;
        }

        /// <summary><c>@Percent(1, 0)</c> where the function throws -> null, reports "@Percent threw: ...".</summary>
        private static object CallFunction(string name, RuntimeFunction def, CompNode node, EvaluationContext context)
        {
            var paramsSchema = def.Params ?? new OuiObject();
            var raw = CallArgs(node, context, paramsSchema);
            if (MissesRequired(raw, paramsSchema)) return null;
            var args = CheckValue(raw, paramsSchema, name, "", context);
            if (ReferenceEquals(args, Validation.INVALID)) return null;
            object result;
            try
            {
                if (def.Fn == null) throw new InvalidOperationException("fn is not a function");
                result = def.Fn(args as OuiObject ?? raw);
            }
            catch (Exception e)
            {
                context.ReportError?.Invoke("@" + name + " threw: " + e.Message);
                return null;
            }
            if (def.Returns == null) return result;
            var checkedResult = CheckValue(result, def.Returns, name, "/returns", context);
            return ReferenceEquals(checkedResult, Validation.INVALID) || checkedResult is Undefined ? null : checkedResult;
        }

        // ─── Action plans ────────────────────────────────────────────────────

        /// <summary>True for an evaluated action plan: an <see cref="ActionPlan"/>, or data shaped <c>{ steps: [...] }</c>.</summary>
        public static bool IsActionPlan(object value) =>
            value is ActionPlan || (value is OuiObject o && o["steps"] is OuiList);

        /// <summary>An action step read from data (<c>{ type: "open_url", url }</c>).</summary>
        public static ActionStep StepFromData(object v)
        {
            if (v is ElementNode) return new ActionStep { Type = "element" };
            if (!(v is OuiObject o)) return new ActionStep();
            var step = new ActionStep
            {
                Type = o["type"] is string t ? t : (o.ContainsKey("type") && o["type"] != null ? Ecma.ToJsString(o["type"]) : null),
                StatementId = o["statementId"] as string,
                RefType = (o["refType"] as string) == "mutation" ? RuntimeRefType.Mutation : RuntimeRefType.Query,
                Message = o["message"] as string,
                Context = o["context"],
                HasContext = o["context"] != null,
                Url = o["url"] as string,
                Target = o["target"] as string,
                ValueAst = o["valueAST"] as AstNode,
                Name = o["name"] as string,
                Params = o["params"] as OuiObject,
            };
            if (o["targets"] is OuiList targets)
            {
                step.Targets = new List<string>();
                foreach (var x in targets)
                    if (x is string s) step.Targets.Add(s);
            }
            return step;
        }

        /// <summary>A plan's steps as data (the JSON shape of upstream's ActionStep).</summary>
        public static OuiList StepsToData(ActionPlan plan)
        {
            var list = new OuiList();
            foreach (var s in plan.Steps)
            {
                var o = new OuiObject { ["type"] = s.Type };
                switch (s.Type)
                {
                    case ActionStepTypes.Run:
                        o["statementId"] = s.StatementId;
                        o["refType"] = s.RefType == RuntimeRefType.Mutation ? "mutation" : "query";
                        break;
                    case ActionStepTypes.ContinueConversation:
                        o["message"] = s.Message;
                        if (s.HasContext) o["context"] = s.Context;
                        break;
                    case ActionStepTypes.OpenUrl:
                        o["url"] = s.Url;
                        break;
                    case ActionStepTypes.Set:
                        o["target"] = s.Target;
                        o["valueAST"] = s.ValueAst;
                        break;
                    case ActionStepTypes.Reset:
                        o["targets"] = s.Targets != null ? new OuiList(s.Targets.ConvertAll(x => (object)x)) : new OuiList();
                        break;
                    case ActionStepTypes.CustomAction:
                        o["name"] = s.Name;
                        o["params"] = s.Params;
                        break;
                }
                list.Add(o);
            }
            return list;
        }

        /// <summary>Flatten plans (and stray step objects) into one plan; other values are dropped.</summary>
        private static ActionPlan FlattenPlans(OuiList values)
        {
            var plan = new ActionPlan();
            foreach (var v in values)
            {
                if (v is ActionPlan p) plan.Steps.AddRange(p.Steps);
                else if (v is OuiObject o && o["steps"] is OuiList steps)
                    foreach (var s in steps) plan.Steps.Add(StepFromData(s));
                else if (v is ElementNode || (v is OuiObject od && od.ContainsKey("type"))) plan.Steps.Add(StepFromData(v));
            }
            return OwnSteps(plan);
        }

        /// <summary>The custom steps made by real calls; a custom step read from data is not among them.</summary>
        private static readonly ConditionalWeakTable<ActionStep, object> CustomSteps = new ConditionalWeakTable<ActionStep, object>();

        private static bool Own(ActionStep s)
        {
            if (s == null || s.Type != ActionStepTypes.CustomAction) return true;
            lock (CustomSteps) return CustomSteps.TryGetValue(s, out _);
        }

        /// <summary>Drops the custom steps no real call made, so data cannot pose as a custom action.</summary>
        public static ActionPlan OwnSteps(ActionPlan plan)
        {
            bool all = true;
            foreach (var s in plan.Steps)
                if (!Own(s)) { all = false; break; }
            if (all) return plan;
            var copy = new ActionPlan();
            foreach (var s in plan.Steps)
                if (Own(s)) copy.Steps.Add(s);
            return copy;
        }

        /// <summary>A plan read from data (<c>{ steps: [...] }</c>) as an ActionPlan, its custom steps dropped.</summary>
        public static ActionPlan OwnSteps(object planLike)
        {
            if (planLike is ActionPlan p) return OwnSteps(p);
            var plan = new ActionPlan();
            if (planLike is OuiObject o && o["steps"] is OuiList steps)
                foreach (var s in steps) plan.Steps.Add(StepFromData(s));
            return OwnSteps(plan);
        }

        /// <summary>A step call is a one-step plan, an invalid step an empty plan; Action([...]) flattens.</summary>
        private static ActionPlan EvaluateActionCall(CompNode node, EvaluationContext context)
        {
            if (node.Name == "Action")
            {
                var list = node.Args.Count > 0 ? Evaluate(node.Args[0], context) : new OuiList();
                return FlattenPlans(list as OuiList ?? new OuiList());
            }
            var def = Builtins.BUILTIN_STEPS[node.Name];
            var step = def.Step != null ? def.Step(EvaluateArgs(node, context)) : EvaluateLazyStep(node.Name, node.Args);
            var plan = new ActionPlan();
            if (step != null) plan.Steps.Add(step);
            return plan;
        }

        /// <summary>The steps whose args are refs, read as AST.</summary>
        private static ActionStep EvaluateLazyStep(string name, List<AstNode> args)
        {
            switch (name)
            {
                case "Run":
                {
                    // Run(runtimeRef); an unresolved Ref is invalid
                    if (args.Count == 0 || !(args[0] is RuntimeRefNode r)) return null;
                    return new ActionStep { Type = ActionStepTypes.Run, StatementId = r.N, RefType = r.RefType };
                }
                case "Set":
                {
                    // Set($varName, value). The value is evaluated at click time.
                    if (args.Count < 2 || !(args[0] is StateRefNode sr)) return null;
                    return new ActionStep { Type = ActionStepTypes.Set, Target = sr.N, ValueAst = args[1] };
                }
                case "Reset":
                {
                    var targets = new List<string>();
                    foreach (var a in args)
                        if (a is StateRefNode s) targets.Add(s.N);
                    if (targets.Count == 0) return null;
                    return new ActionStep { Type = ActionStepTypes.Reset, Targets = targets };
                }
                default:
                    return null;
            }
        }

        /// <summary>
        /// Substitute every Ref(varName) in an AST with a literal value, so deferred expressions
        /// (Action steps) keep the loop item when evaluated later at click time.
        /// </summary>
        private static AstNode SubstituteRef(AstNode node, string varName, object value)
        {
            switch (node)
            {
                case RefNode r:
                    return r.N == varName ? Ast.ToLiteralAst(value) : node;
                case MemberNode m:
                {
                    var subObj = SubstituteRef(m.Obj, varName, value);
                    if (subObj is ObjNode o)
                    {
                        foreach (var kv in o.Entries)
                            if (kv.Key == m.Field) return kv.Value;
                    }
                    return new MemberNode { Obj = subObj, Field = m.Field };
                }
                case IndexNode ix:
                    return new IndexNode { Obj = SubstituteRef(ix.Obj, varName, value), Index = SubstituteRef(ix.Index, varName, value) };
                case BinOpNode b:
                    return new BinOpNode { Op = b.Op, Left = SubstituteRef(b.Left, varName, value), Right = SubstituteRef(b.Right, varName, value) };
                case UnaryOpNode u:
                    return new UnaryOpNode { Op = u.Op, Operand = SubstituteRef(u.Operand, varName, value) };
                case TernaryNode t:
                    return new TernaryNode
                    {
                        Cond = SubstituteRef(t.Cond, varName, value),
                        Then = SubstituteRef(t.Then, varName, value),
                        Else = SubstituteRef(t.Else, varName, value),
                    };
                case ArrNode a:
                {
                    var copy = new ArrNode();
                    foreach (var e in a.Els) copy.Els.Add(SubstituteRef(e, varName, value));
                    return copy;
                }
                case ObjNode o:
                {
                    var copy = new ObjNode();
                    foreach (var kv in o.Entries)
                        copy.Entries.Add(new KeyValuePair<string, AstNode>(kv.Key, SubstituteRef(kv.Value, varName, value)));
                    return copy;
                }
                case CompNode c:
                {
                    var args = new List<AstNode>();
                    foreach (var a in c.Args) args.Add(SubstituteRef(a, varName, value));
                    var result = Materialize.CopyComp(c, args);
                    if (c.MappedProps != null)
                    {
                        var mp = new OrderedMap<AstNode>();
                        foreach (var kv in c.MappedProps) mp[kv.Key] = SubstituteRef(kv.Value, varName, value);
                        result.MappedProps = mp;
                    }
                    return result;
                }
                case AssignNode asg:
                    return new AssignNode { Target = asg.Target, Value = SubstituteRef(asg.Value, varName, value) };
                default:
                    return node;
            }
        }

        /// <summary>Each(array, varName, template): evaluate the template once per item.</summary>
        private static object EvaluateLazyBuiltin(string name, List<AstNode> args, EvaluationContext context, SchemaContext schemaCtx)
        {
            if (name != "Each") return null;
            if (args.Count < 3) return new OuiList();
            if (!(Evaluate(args[0], context) is OuiList arr)) return new OuiList();
            string varName = args[1] is RefNode r ? r.N : args[1] is StrNode s ? s.V : null;
            if (string.IsNullOrEmpty(varName)) return new OuiList();
            var template = args[2];

            var output = new OuiList();
            foreach (var item in arr)
            {
                var substituted = SubstituteRef(template, varName, item);
                var childCtx = context.Copy();
                var parentResolve = context.ResolveRef;
                var captured = item;
                childCtx.ResolveRef = refName => refName == varName ? captured : parentResolve?.Invoke(refName);
                var result = Evaluate(substituted, childCtx, schemaCtx);
                if (schemaCtx != null && result is ElementNode el) output.Add(EvaluateElementInline(el, childCtx, schemaCtx));
                else output.Add(result);
            }
            return output;
        }
    }
}
