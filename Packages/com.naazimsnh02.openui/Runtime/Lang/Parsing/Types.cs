// Port of lang-core/src/parser/types.ts @ d347e54
//
// Value model (shared by every file in OpenUI.Lang):
//   JS null and undefined -> C# null. "Absent" is expressed by key absence in an OuiObject
//   (Remove vs set null), and ParamDef.HasDefault marks a schema default.
//   number -> double, string -> string, boolean -> bool, array -> OuiList, object -> OuiObject,
//   element -> ElementNode, action -> ActionPlan, $binding -> StateBinding.
//   Parsed JSON (library schemas, fixtures) uses the same model. Before evaluation, prop values
//   may also be AstNode; after evaluation they never are.
//
//   Where upstream gives undefined and null DIFFERENT meanings in an internal return value
//   (e.g. validateSchemaValue/resolveInvalidValue: undefined = delete the key, null = keep null;
//   mapCallArgs: {v: undefined} = missing-required vs null = null-required), do NOT collapse them:
//   use the Undefined.Value sentinel below or a Try/out return at that port site. Undefined.Value
//   must never escape into props, state, or anything a component or host sees.
using System.Collections.Generic;

namespace OpenUI.Lang
{
    /// <summary>Internal marker for JS undefined where it differs from null. Never stored in props or state.</summary>
    public sealed class Undefined
    {
        public static readonly Undefined Value = new Undefined();
        private Undefined() { }
        public override string ToString() => "undefined";
    }

    /// <summary>A component parameter, in positional order.</summary>
    public sealed class ParamDef
    {
        public string Name;
        public bool Required;
        /// <summary>True when the JSON Schema has a <c>default</c>; then <see cref="DefaultValue"/> holds it.</summary>
        public bool HasDefault;
        public object DefaultValue;
        /// <summary>The raw JSON Schema fragment (OuiObject), or null.</summary>
        public object Schema;
    }

    public enum CallDefKind { Function, Action }

    /// <summary><c>@Percent(part, total)</c> -> params [part, total], kept as AST.</summary>
    public sealed class CallDef
    {
        public CallDefKind Kind;
        public List<ParamDef> Params = new List<ParamDef>();
        /// <summary>Built-ins coerce their args: the runtime maps them by name, unvalidated.</summary>
        public bool Builtin;
        /// <summary>Lazy built-ins (@Each, Action, @Run, @Set, @Reset) get their args unevaluated.</summary>
        public bool Lazy;
    }

    /// <summary>"Card" -> its params; CallDefs: "Sum" -> built-in, "Percent" -> library function.</summary>
    public sealed class ParamMap
    {
        public readonly Dictionary<string, List<ParamDef>> Components = new Dictionary<string, List<ParamDef>>();
        public readonly Dictionary<string, CallDef> CallDefs = new Dictionary<string, CallDef>();
    }

    /// <summary>A fully resolved component node: one component call with its props mapped by name.</summary>
    public sealed class ElementNode
    {
        /// <summary>Component name, e.g. "Card".</summary>
        public string TypeName;
        /// <summary>Source statement name; null for inline components.</summary>
        public string StatementId;
        /// <summary>The call's id: its statement's name, or <c>name.n</c> for the nth call inside it.</summary>
        public string ComponentId;
        /// <summary>Named props in schema order. Values may still hold AST until evaluated.</summary>
        public OuiObject Props = new OuiObject();
        /// <summary>True while the parser has not received all tokens for this node.</summary>
        public bool Partial;
        /// <summary>False when all props are static literals; null means dynamic.</summary>
        public bool? HasDynamicProps;
    }

    public static class ValidationErrorCodes
    {
        public const string MissingRequired = "missing-required";
        public const string NullRequired = "null-required";
        public const string UnknownComponent = "unknown-component";
        public const string InlineReserved = "inline-reserved";
        public const string ExcessArgs = "excess-args";
        public const string TypeMismatch = "type-mismatch";
        public const string UnknownFunction = "unknown-function";
        public const string QueryCycle = "query-cycle";
        public const string NoRoot = "no-root";
    }

    /// <summary>A prop validation error. Components with missing required props are dropped.</summary>
    public sealed class ValidationError
    {
        public string Code;
        public string Component;
        /// <summary>JSON Pointer within the props, e.g. "/title" or "".</summary>
        public string Path;
        public string Message;
        public string StatementId;
        /// <summary>True for "warning" severity (the program still renders).</summary>
        public bool IsWarning;
    }

    public static class OpenUIErrorSources
    {
        public const string Parser = "parser";
        public const string Runtime = "runtime";
        public const string Query = "query";
        public const string Mutation = "mutation";
    }

    /// <summary>
    /// Structured, LLM-friendly error (language.md section 8.3). Code, StatementId, Component and Path
    /// are structural; Message and Hint are text for the model and never compared by tests.
    /// </summary>
    public sealed class OpenUIError
    {
        /// <summary>One of <see cref="OpenUIErrorSources"/>.</summary>
        public string Source;
        /// <summary>A validation code, or runtime-error, render-error, parse-exception, parse-failed,
        /// tool-not-found, tool-error, mcp-error.</summary>
        public string Code;
        public string Message;
        public string StatementId;
        public string Component;
        public string Path;
        public string ToolName;
        public string Hint;
        public bool IsWarning;
    }

    public static class BuiltinActionType
    {
        public const string ContinueConversation = "continue_conversation";
        public const string OpenUrl = "open_url";
    }

    public static class ActionStepTypes
    {
        public const string Run = "run";
        public const string ContinueConversation = "continue_conversation";
        public const string OpenUrl = "open_url";
        public const string Set = "set";
        public const string Reset = "reset";
        public const string CustomAction = "custom_action";
    }

    /// <summary>One step of an action plan. Which fields are set depends on <see cref="Type"/>.</summary>
    public sealed class ActionStep
    {
        /// <summary>One of <see cref="ActionStepTypes"/>.</summary>
        public string Type;
        /// <summary>run: the query or mutation statement.</summary>
        public string StatementId;
        public RuntimeRefType RefType;
        /// <summary>continue_conversation.</summary>
        public string Message;
        public object Context;
        public bool HasContext;
        /// <summary>open_url.</summary>
        public string Url;
        /// <summary>set: target variable (with $) and the unevaluated value.</summary>
        public string Target;
        public AstNode ValueAst;
        /// <summary>reset: target variables.</summary>
        public List<string> Targets;
        /// <summary>custom_action: action name and params keyed by param name.</summary>
        public string Name;
        public OuiObject Params;
    }

    /// <summary>An ordered sequence of steps to run when a button is clicked.</summary>
    public sealed class ActionPlan
    {
        public List<ActionStep> Steps = new List<ActionStep>();
    }

    /// <summary>An event the host receives when the user triggers an action.</summary>
    public sealed class ActionEvent
    {
        /// <summary><see cref="BuiltinActionType"/> value, or a custom action's name.</summary>
        public string Type;
        public OuiObject Params = new OuiObject();
        /// <summary>Human-readable label, shown as the user's message in chat.</summary>
        public string HumanFriendlyMessage;
        /// <summary>Raw form state when the action ran; null when none.</summary>
        public OuiObject FormState;
        public string FormName;
    }

    /// <summary>A Query() call from the parsed program, with its args as AST.</summary>
    public sealed class QueryStatementInfo
    {
        public string StatementId;
        public AstNode ToolAst;
        public AstNode ArgsAst;
        public AstNode DefaultsAst;
        public AstNode RefreshAst;
        /// <summary>$variable dependencies of the args.</summary>
        public List<string> Deps;
        /// <summary>Queries whose results this query reads; it runs only once each has a result.</summary>
        public List<string> WaitFor;
        /// <summary>False while the Query() call is still streaming.</summary>
        public bool Complete;
    }

    /// <summary>A Mutation() call from the parsed program.</summary>
    public sealed class MutationStatementInfo
    {
        public string StatementId;
        public AstNode ToolAst;
        public AstNode ArgsAst;
    }

    /// <summary>The output of one parse. While streaming, Root goes null -> partial tree -> complete tree.</summary>
    public sealed class ParseResult
    {
        public ElementNode Root;
        /// <summary>Set when the entry picks a component at runtime (<c>root = $t ? A : B</c>).</summary>
        public AstNode RootExpression;

        // meta
        public bool Incomplete;
        public List<string> Unresolved = new List<string>();
        public List<string> Orphaned = new List<string>();
        public int StatementCount;
        public List<ValidationError> Errors = new List<ValidationError>();

        /// <summary>"$name" -> materialized default value, in declaration order.</summary>
        public OuiObject StateDeclarations = new OuiObject();
        public List<QueryStatementInfo> QueryStatements = new List<QueryStatementInfo>();
        public List<MutationStatementInfo> MutationStatements = new List<MutationStatementInfo>();
    }
}
