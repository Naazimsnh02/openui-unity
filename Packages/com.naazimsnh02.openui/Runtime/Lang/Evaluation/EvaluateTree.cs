// Port of lang-core/src/runtime/evaluate-tree.ts @ d347e54
using System;
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>Context passed through the evaluation chain.</summary>
    public sealed class EvalContext
    {
        /// <summary>AST evaluation context (GetState, ResolveRef).</summary>
        public EvaluationContext Ctx;
        /// <summary>Component library, for bindable prop lookup.</summary>
        public Library Library;
        /// <summary>Reactive binding store (may be null).</summary>
        public StateStore Store;
        /// <summary>Runtime errors collected during prop evaluation (optional).</summary>
        public List<OpenUIError> Errors;
    }

    public static class EvaluateTree
    {
        /// <summary>Evaluate every AST node in an element tree's props. Returns a new element.</summary>
        public static ElementNode EvaluateElementProps(ElementNode el, EvalContext evalCtx)
        {
            if (el.HasDynamicProps == false) return el;

            var schemaCtx = new SchemaContext(evalCtx.Library);
            var evaluated = new OuiObject();

            string key = "";
            void Report(string msg)
            {
                evalCtx.Errors?.Add(new OpenUIError
                {
                    Source = OpenUIErrorSources.Runtime,
                    Code = "runtime-error",
                    Component = el.TypeName,
                    StatementId = el.StatementId,
                    Message = "Evaluating prop \"" + key + "\" on " + el.TypeName + " failed: " + msg,
                    Hint = "Check the expression used for prop \"" + key + "\"",
                });
            }
            // Library function calls and actions that fail report why here
            var propCtx = evalCtx;
            if (evalCtx.Ctx.Functions != null || evalCtx.Ctx.Actions != null)
            {
                var ctx = evalCtx.Ctx.Copy();
                ctx.ReportError = Report;
                propCtx = new EvalContext { Ctx = ctx, Library = evalCtx.Library, Store = evalCtx.Store, Errors = evalCtx.Errors };
            }

            foreach (var kv in el.Props)
            {
                key = kv.Key;
                bool reactive = schemaCtx.IsReactiveProp(el.TypeName, key);
                try
                {
                    evaluated[key] = EvaluatePropValue(kv.Value, propCtx, schemaCtx, reactive);
                }
                catch (Exception e)
                {
                    // Use the raw value as fallback for this prop, collect a structured error
                    evaluated[key] = kv.Value;
                    Report(e.Message);
                }
            }

            var copy = Materialize.CopyElement(el);
            copy.Props = evaluated;
            return copy;
        }

        /// <summary>Evaluate <c>root</c>, or the component a runtime entry (RootExpression) picks; null if none.</summary>
        public static ElementNode EvaluateRoot(ParseResult result, EvalContext evalCtx)
        {
            if (result.Root != null) return EvaluateElementProps(result.Root, evalCtx);
            if (result.RootExpression == null) return null;
            var value = Evaluator.Evaluate(result.RootExpression, evalCtx.Ctx, new SchemaContext(evalCtx.Library));
            if (value is ElementNode el) return EvaluateElementProps(el, evalCtx);
            evalCtx.Errors?.Add(new OpenUIError
            {
                Source = OpenUIErrorSources.Runtime,
                Code = "no-root",
                StatementId = "root",
                Message = "root does not evaluate to a component",
            });
            return null;
        }

        private static object EvaluatePropValue(object value, EvalContext evalCtx, SchemaContext schemaCtx, bool reactive)
        {
            return EvaluateProp.EvaluatePropCore(value, evalCtx.Ctx, schemaCtx, reactive,
                el => EvaluateElementProps(el, evalCtx),
                (v, rs) => EvaluatePropValue(v, evalCtx, schemaCtx, rs));
        }
    }
}
