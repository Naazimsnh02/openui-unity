// Port of lang-core/src/runtime/evaluate-prop.ts @ d347e54
using System;
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>Shared prop value evaluation for the evaluator (inline path) and evaluate-tree.</summary>
    public static class EvaluateProp
    {
        /// <summary>
        /// Evaluate a single prop value with schema awareness: AST nodes, bindings, nested elements,
        /// lists and action plans. <paramref name="reactive"/> is true for a bindable prop.
        /// </summary>
        public static object EvaluatePropCore(
            object value,
            EvaluationContext context,
            SchemaContext schemaCtx,
            bool reactive,
            Func<ElementNode, ElementNode> recurseElement,
            Func<object, bool, object> recurse)
        {
            var result = EvaluatePropValue(value, context, schemaCtx, reactive, recurseElement, recurse);
            // Only real calls make custom steps: a plan read from data loses them
            return Evaluator.IsActionPlan(result) ? Evaluator.OwnSteps(result) : result;
        }

        private static object EvaluatePropValue(
            object value,
            EvaluationContext context,
            SchemaContext schemaCtx,
            bool reactive,
            Func<ElementNode, ElementNode> recurseElement,
            Func<object, bool, object> recurse)
        {
            if (value == null) return null;
            if (Ecma.TypeOf(value) != "object") return value;

            // A dynamic root can revisit already-evaluated bindings: keep them deferred.
            if (Evaluator.IsReactiveAssign(value))
                return reactive ? value : context.GetState?.Invoke(Evaluator.ReactiveTarget(value));

            if (value is AstNode ast)
            {
                // StateRef on a reactive prop -> binding
                if (ast is StateRefNode sr && reactive) return new StateBinding(sr.N);
                var result = Evaluator.Evaluate(ast, context, schemaCtx);
                if (result is ElementNode el) return recurseElement(el);
                if (result is OuiList list)
                {
                    var mapped = new OuiList();
                    foreach (var item in list) mapped.Add(item is ElementNode ie ? recurseElement(ie) : item);
                    return mapped;
                }
                // Strip reactive assigns from non-reactive props
                if (Evaluator.IsReactiveAssign(result) && !reactive)
                    return context.GetState?.Invoke(Evaluator.ReactiveTarget(result));
                return result;
            }

            if (value is OuiList values)
            {
                var mapped = new OuiList();
                foreach (var v in values) mapped.Add(recurse(v, reactive));
                return mapped;
            }

            if (value is ElementNode element) return recurseElement(element);

            // ActionPlan: preserve as-is (deferred click-time evaluation)
            if (Evaluator.IsActionPlan(value)) return value;

            if (value is OuiObject obj)
            {
                // Plain data object: recurse if it contains nested objects
                bool needsEval = false;
                foreach (var kv in obj)
                {
                    if (kv.Value != null && Ecma.TypeOf(kv.Value) == "object")
                    {
                        needsEval = true;
                        break;
                    }
                }
                if (needsEval)
                {
                    var result = new OuiObject();
                    foreach (var kv in obj) result[kv.Key] = recurse(kv.Value, reactive);
                    return result;
                }
            }
            return value;
        }
    }
}
