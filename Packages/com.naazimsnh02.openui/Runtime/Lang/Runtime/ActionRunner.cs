// Port of lang-core/src/runtime/renderer/actions.ts @ d347e54
using System;
using System.Threading.Tasks;

namespace OpenUI.Lang
{
    /// <summary>
    /// Runs what a button triggers. Accepts an <see cref="ActionPlan"/> (steps run in order: @Set,
    /// @Reset, @Run, @ToAssistant, @OpenUrl, custom actions), plan data (<c>{ steps: [...] }</c>), a
    /// legacy config (<c>{ type?, params? }</c>), or nothing (continue_conversation with the label).
    /// A failed mutation stops the plan; a query refetch never does. Form state is read when each
    /// step runs, so an earlier @Set in the same plan is visible.
    /// </summary>
    public sealed class ActionRunner
    {
        private readonly Func<QueryManager> _queries;
        private readonly Func<EvaluationContext> _context;
        private readonly StateStore _store;
        private readonly Func<OuiObject> _actions;
        private readonly Func<string, OuiObject> _formPayload;
        private readonly Action<ActionEvent> _emit;
        private readonly Func<ParseResult> _parseResult;

        public ActionRunner(
            Func<QueryManager> queries,
            Func<EvaluationContext> context,
            StateStore store,
            Func<OuiObject> actions,
            Func<string, OuiObject> formPayload,
            Action<ActionEvent> emit,
            Func<ParseResult> parseResult)
        {
            _queries = queries;
            _context = context;
            _store = store;
            _actions = actions;
            _formPayload = formPayload;
            _emit = emit;
            _parseResult = parseResult;
        }

        public async Task Run(string userMessage, string formName, object action)
        {
            // Legacy action config (v0.1): { type?, params? }
            if (action is OuiObject config && !config.ContainsKey("steps"))
            {
                var formPayload = _formPayload(formName);
                var actionType = config["type"] as string;
                if (string.IsNullOrEmpty(actionType)) actionType = BuiltinActionType.ContinueConversation;
                // Only a real call delivers a custom action; a legacy object cannot pose as one
                if (_actions()?.ContainsKey(actionType) == true) return;
                var parameters = new OuiObject();
                if (config["params"] is OuiObject p)
                    foreach (var kv in p) parameters[kv.Key] = kv.Value;
                // v0.1 compat: url and context were top-level, not in params
                if (Ecma.ToBoolean(config["url"])) parameters["url"] = config["url"];
                if (Ecma.ToBoolean(config["context"])) parameters["context"] = config["context"];
                _emit(new ActionEvent
                {
                    Type = actionType,
                    Params = parameters,
                    HumanFriendlyMessage = userMessage,
                    FormState = formPayload,
                    FormName = formName,
                });
                return;
            }

            // Plan (v0.5): sequential steps, halting on a failed mutation
            var plan = action as ActionPlan ?? (action is OuiObject data ? Evaluator.OwnSteps(data) : null);
            if (plan?.Steps != null && action != null)
            {
                foreach (var step in plan.Steps)
                {
                    if (step == null) continue;
                    switch (step.Type)
                    {
                        case ActionStepTypes.Run:
                            if (step.RefType == RuntimeRefType.Mutation)
                            {
                                var queries = _queries();
                                if (queries == null) return;
                                var mn = _parseResult()?.MutationStatements?.Find(m => m.StatementId == step.StatementId);
                                var evaluatedArgs = mn?.ArgsAst != null ? Evaluator.Evaluate(mn.ArgsAst, _context()) as OuiObject : null;
                                var ok = await queries.FireMutation(step.StatementId, evaluatedArgs ?? new OuiObject());
                                if (!ok) return; // halt on failure
                            }
                            else
                            {
                                _queries()?.Invalidate(new[] { step.StatementId });
                            }
                            break;
                        case ActionStepTypes.ContinueConversation:
                        {
                            var parameters = new OuiObject();
                            if (step.HasContext) parameters["context"] = step.Context;
                            _emit(new ActionEvent
                            {
                                Type = BuiltinActionType.ContinueConversation,
                                Params = parameters,
                                HumanFriendlyMessage = step.Message,
                                FormState = _formPayload(formName),
                                FormName = formName,
                            });
                            break;
                        }
                        case ActionStepTypes.OpenUrl:
                            _emit(new ActionEvent
                            {
                                Type = BuiltinActionType.OpenUrl,
                                Params = new OuiObject { ["url"] = step.Url },
                                HumanFriendlyMessage = "",
                                FormState = _formPayload(formName),
                                FormName = formName,
                            });
                            break;
                        case ActionStepTypes.CustomAction:
                            _emit(new ActionEvent
                            {
                                Type = step.Name,
                                Params = step.Params ?? new OuiObject(),
                                HumanFriendlyMessage = "",
                                FormState = _formPayload(formName),
                                FormName = formName,
                            });
                            break;
                        case ActionStepTypes.Set:
                        {
                            if (step.ValueAst == null || step.Target == null) break;
                            var value = Evaluator.Evaluate(step.ValueAst, _context());
                            _store.Set(step.Target, Evaluator.StripReactiveAssign(value, _context()));
                            break;
                        }
                        case ActionStepTypes.Reset:
                        {
                            var decls = _parseResult()?.StateDeclarations ?? new OuiObject();
                            if (step.Targets == null) break;
                            foreach (var target in step.Targets) _store.Set(target, decls[target], true);
                            break;
                        }
                    }
                }
                return;
            }

            // Default: continue_conversation with the label
            _emit(new ActionEvent
            {
                Type = BuiltinActionType.ContinueConversation,
                Params = new OuiObject(),
                HumanFriendlyMessage = userMessage,
                FormState = _formPayload(formName),
                FormName = formName,
            });
        }
    }
}
