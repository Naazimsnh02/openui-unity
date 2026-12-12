// Port of lang-core/src/runtime/renderer/runtime.ts @ d347e54 (react-lang's Renderer plus useOpenUIState),
// without the memo slots: the session evaluates eagerly and the view's RendersSame cuts the UI work.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OpenUI.Lang
{
    public sealed class SessionOptions
    {
        /// <summary>Runs <c>Query()</c> and <c>Mutation()</c> tools not registered with <see cref="OpenUISession.RegisterTool(string, Func{OuiObject, Task{object}})"/>.</summary>
        public IToolProvider Tools;

        /// <summary>
        /// State to restore over the declared defaults: <c>$</c>-keys are variables, other keys are
        /// form state (as <see cref="OpenUISession.GetFormState"/> or <see cref="OpenUISession.StateChanged"/> gave them).
        /// Applied once, at the first parse.
        /// </summary>
        public OuiObject PersistedState;

        /// <summary>
        /// Where async continuations run. Null captures <see cref="System.Threading.SynchronizationContext.Current"/>
        /// at construction (Unity's main thread); with none, they run on the session's own queue.
        /// </summary>
        public SynchronizationContext SynchronizationContext;

        /// <summary>Timers for <c>Query(..., refresh)</c>; null uses <see cref="TimerScheduler"/>.</summary>
        public ISessionScheduler Scheduler;
    }

    /// <summary>What changed in the session.</summary>
    [Flags]
    public enum SessionChangeKind
    {
        None = 0,
        /// <summary>A new parse result: the tree (and possibly everything else) changed.</summary>
        Tree = 1,
        /// <summary>State, form fields or validation errors changed; <see cref="OpenUISession.Root"/> was re-evaluated.</summary>
        State = 2,
        /// <summary>Query or mutation results or loading status changed; <see cref="OpenUISession.Root"/> was re-evaluated.</summary>
        Query = 4,
    }

    /// <summary>
    /// Headless renderer runtime: parser, state store, form state, queries and actions, with no UI
    /// dependency. The equivalent of react-lang's Renderer plus useOpenUIState.
    /// </summary>
    /// <remarks>
    /// Rules kept from upstream: state defaults apply only when unset and never overwrite a user
    /// value or delete a key on re-parse; persisted state applies over defaults; queries and
    /// mutations run only after <see cref="Complete"/>; actions are ignored while streaming; the
    /// error list is reported only when it changes; nothing a tool does throws into the host.
    /// </remarks>
    public sealed class OpenUISession : IDisposable
    {
        private static readonly IReadOnlyList<QueryStatementInfo> NoQueries = new List<QueryStatementInfo>();

        private readonly SessionDispatcher _dispatcher;
        private readonly ISessionScheduler _scheduler;
        private readonly FunctionToolProvider _tools = new FunctionToolProvider();
        private readonly ErrorReporter _reporter = new ErrorReporter();
        private readonly Dictionary<string, FieldValidator> _validators = new Dictionary<string, FieldValidator>(StringComparer.Ordinal);
        private readonly StringBuilder _text = new StringBuilder();
        private readonly ActionRunner _runner;

        private IStreamParser _parser;
        private QueryManager _queries;
        private IDisposable _queriesSubscription;
        private EvaluationContext _context;
        private ParseResult _result;
        private string _program = "";
        private List<OpenUIError> _runtimeErrors = new List<OpenUIError>();
        private readonly List<OpenUIError> _actionErrors = new List<OpenUIError>();
        private string _editBase;

        private string _initKey;
        private bool _persistedApplied;
        private bool _initializing;

        private SessionChangeKind _pending;
        private bool _updating;
        private bool _disposed;
        private readonly HashSet<string> _resolvingDefaults = new HashSet<string>(StringComparer.Ordinal);

        public OpenUISession(Library library, SessionOptions options = null)
        {
            Library = library ?? throw new ArgumentNullException(nameof(library));
            Options = options ?? new SessionOptions();
            _dispatcher = new SessionDispatcher(Options.SynchronizationContext ?? SynchronizationContext.Current);
            _dispatcher.UnhandledException += OnUnhandledException;
            _scheduler = Options.Scheduler ?? TimerScheduler.Instance;
            _tools.Fallback = Options.Tools;
            _parser = library.CreateStreamParser();
            Store.Changed += OnStoreChanged;
            CreateQueryManager();
            _runner = new ActionRunner(
                () => _queries,
                () => _context,
                Store,
                LibraryActions,
                formName => FormState.GetFormPayload(Store, formName),
                RaiseAction,
                () => _result);
        }

        public Library Library { get; }
        public SessionOptions Options { get; }

        /// <summary><c>$vars</c> and form fields (<see cref="FormState"/>).</summary>
        public StateStore Store { get; } = new StateStore();

        /// <summary>True while the answer streams: components disable interactions, actions are ignored.</summary>
        public bool IsStreaming { get; private set; }

        /// <summary>Evaluated tree to draw; null when nothing renders.</summary>
        public ElementNode Root { get; private set; }

        /// <summary>Parser, runtime, query and mutation errors. Empty while streaming.</summary>
        public IReadOnlyList<OpenUIError> Errors => _reporter.Current;

        /// <summary>The raw (unevaluated) parse result, or null before the first chunk.</summary>
        public ParseResult Result => _result;

        /// <summary>The whole response so far, protocol markers included.</summary>
        public string Text => _text.ToString();

        /// <summary>The program: the response without protocol markers (see <see cref="MessageProtocol"/>).</summary>
        public string Program => _program;

        /// <summary>The <c>context</c> section of a framed response, or null.</summary>
        public object MessageContext { get; private set; }

        public QueryManager Queries => _queries;

        /// <summary>A query is fetching, or waiting on one that is.</summary>
        public bool IsQueryLoading => _queries.GetSnapshot().Loading.Count > 0;

        /// <summary>Failed queries: their fallback values must not be shown as current data.</summary>
        public IReadOnlyList<OpenUIError> QueryErrors
        {
            get
            {
                var list = new List<OpenUIError>();
                foreach (var e in _queries.GetSnapshot().Errors)
                    if (e.Source == OpenUIErrorSources.Query) list.Add(e);
                return list;
            }
        }

        /// <summary>The context the tree, queries and actions evaluate with (reads state and results live).</summary>
        public EvaluationContext EvaluationContext => _context;

        public SessionDispatcher Dispatcher => _dispatcher;

        /// <summary>
        /// Without a <see cref="System.Threading.SynchronizationContext"/>: applies tool and query results
        /// that completed on other threads, on this (the creating) thread. Any session call does it too.
        /// </summary>
        public void Pump()
        {
            if (!_disposed) _dispatcher.Pump();
        }

        /// <summary>Raised after a parse, state, form or query update, with what changed.</summary>
        public event Action<SessionChangeKind> Changed;

        public event Action<ActionEvent> ActionTriggered;

        /// <summary>Raised when the error list changes; never re-emits an unchanged list.</summary>
        public event Action<IReadOnlyList<OpenUIError>> ErrorsChanged;

        /// <summary>Raised with the store snapshot after a user change (not for declared defaults or restored state).</summary>
        public event Action<OuiObject> StateChanged;

        // ─── Response ────────────────────────────────────────────────────────

        /// <summary>Appends a streamed chunk (the session is streaming until <see cref="Complete"/>).</summary>
        public void Append(string chunk)
        {
            if (_disposed) return;
            using (_dispatcher.Enter())
            {
                IsStreaming = true;
                if (!string.IsNullOrEmpty(chunk)) _text.Append(chunk);
                Parse();
            }
        }

        /// <summary>Replaces the whole response (a stored message, or the text so far).</summary>
        public void SetResponse(string fullText, bool isStreaming)
        {
            if (_disposed) return;
            using (_dispatcher.Enter())
            {
                _text.Clear().Append(fullText ?? "");
                IsStreaming = isStreaming;
                Parse();
            }
        }

        /// <summary>The host ends the stream: finalize the tail, then run queries.</summary>
        public void Complete()
        {
            if (_disposed) return;
            using (_dispatcher.Enter())
            {
                IsStreaming = false;
                Parse();
            }
        }

        /// <summary>
        /// Merges an edit (language.md section 7) into the program: statements with the same name are
        /// replaced, new ones added, <c>name = null</c> deletes. While <paramref name="isStreaming"/>,
        /// call again with the whole patch so far; each call merges into the program as it was
        /// before the first call. State the user set survives.
        /// </summary>
        public void ApplyEditPatch(string patch, bool isStreaming = false)
        {
            if (_disposed) return;
            if (_editBase == null) _editBase = _program ?? "";
            var merged = Merge.MergeStatements(_editBase, patch ?? "");
            if (!isStreaming) _editBase = null;
            SetResponse(merged, isStreaming);
        }

        /// <summary>Forget the answer and its state.</summary>
        public void Reset()
        {
            if (_disposed) return;
            using (_dispatcher.Enter())
            {
                _text.Clear();
                _program = "";
                _result = null;
                MessageContext = null;
                _editBase = null;
                IsStreaming = false;
                _parser = Library.CreateStreamParser();
                CreateQueryManager();
                _initKey = null;
                _persistedApplied = false;
                _runtimeErrors = new List<OpenUIError>();
                _actionErrors.Clear();
                foreach (var v in _validators.Values) v.Changed -= OnValidationChanged;
                _validators.Clear();
                _initializing = true;
                try { Store.Clear(); }
                finally { _initializing = false; }
                Root = null;
                if (_reporter.Current.Count > 0)
                {
                    _reporter.Clear();
                    ErrorsChanged?.Invoke(_reporter.Current);
                }
                _pending = SessionChangeKind.None;
                Changed?.Invoke(SessionChangeKind.Tree | SessionChangeKind.State | SessionChangeKind.Query);
            }
        }

        private void Parse()
        {
            var text = _text.ToString();
            var message = MessageProtocol.Parse(text, IsStreaming);
            _program = message.Content;
            MessageContext = message.Context;
            _result = _parser.Set(_program, !IsStreaming);
            _actionErrors.Clear();
            Invalidate(SessionChangeKind.Tree);
        }

        // ─── Tools ───────────────────────────────────────────────────────────

        /// <summary>Registers a tool that <c>Query()</c> and <c>Mutation()</c> statements can call.</summary>
        public void RegisterTool(string name, Func<OuiObject, Task<object>> tool) => _tools.Register(name, tool);

        public void RegisterTool(string name, Func<OuiObject, CancellationToken, Task<object>> tool) => _tools.Register(name, tool);

        /// <summary>Refetch the failed queries.</summary>
        public void Retry()
        {
            if (_disposed || IsStreaming) return;
            using (_dispatcher.Enter())
            {
                var ids = new List<string>();
                foreach (var e in QueryErrors)
                    if (e.StatementId != null) ids.Add(e.StatementId);
                if (ids.Count > 0) _queries.Invalidate(ids);
            }
        }

        private void CreateQueryManager()
        {
            _queriesSubscription?.Dispose();
            _queries?.Dispose();
            _queries = new QueryManager(_tools, _dispatcher, _scheduler);
            _queriesSubscription = _queries.Subscribe(() => Invalidate(SessionChangeKind.Query));
            _context = new EvaluationContext
            {
                GetState = name => FormState.UnwrapFieldValue(Store.Get(name)),
                ResolveRef = ResolveRef,
                Functions = Library.Functions,
                Actions = LibraryActions(),
            };
        }

        /// <summary>The schema's custom actions (null for a library without a schema).</summary>
        private OuiObject LibraryActions() => Library.Schema?["actions"] as OuiObject;

        private object ResolveRef(string name)
        {
            var mutation = _queries.GetMutationResult(name);
            if (mutation != null) return mutation.Value;
            if (_queries.HasQuery(name)) return _queries.GetResult(name);
            // Before the stream ends nothing is registered: show the declared defaults.
            if (_result == null || name == null) return null;
            foreach (var q in _result.QueryStatements)
            {
                if (q.StatementId != name) continue;
                if (q.DefaultsAst == null || !_resolvingDefaults.Add(name)) return null;
                try { return Evaluator.Evaluate(q.DefaultsAst, _context); }
                finally { _resolvingDefaults.Remove(name); }
            }
            foreach (var m in _result.MutationStatements)
                if (m.StatementId == name) return MutationResult.IdleResult.Value;
            return null;
        }

        // ─── Actions ─────────────────────────────────────────────────────────

        /// <summary>
        /// Runs what a button triggers: an <see cref="ActionPlan"/>, plan data, a legacy
        /// <c>{ type, params }</c> config, or null (continue_conversation with <paramref name="label"/>).
        /// Ignored while streaming. The task completes when the plan has run; it never faults.
        /// </summary>
        public Task TriggerAction(string label, string formName, object action)
        {
            if (_disposed || IsStreaming) return Task.CompletedTask;
            using (_dispatcher.Enter())
            {
                return RunAction(label, formName, action);
            }
        }

        private async Task RunAction(string label, string formName, object action)
        {
            try
            {
                await _runner.Run(label, string.IsNullOrEmpty(formName) ? null : formName, action);
            }
            catch (Exception e)
            {
                if (_disposed) return;
                _actionErrors.Add(new OpenUIError
                {
                    Source = OpenUIErrorSources.Runtime,
                    Code = "runtime-error",
                    Message = "Action \"" + label + "\" failed: " + e.Message,
                });
                Invalidate(SessionChangeKind.State);
            }
        }

        /// <summary>A continuation or a background fetch threw: report it as a runtime error (cleared by the next parse).</summary>
        private void OnUnhandledException(Exception e)
        {
            if (_disposed) return;
            _actionErrors.Add(new OpenUIError
            {
                Source = OpenUIErrorSources.Runtime,
                Code = "runtime-error",
                Message = e.Message,
            });
            Invalidate(SessionChangeKind.State);
        }

        private void RaiseAction(ActionEvent e)
        {
            if (_disposed) return;
            ActionTriggered?.Invoke(e);
        }

        // ─── Form state ──────────────────────────────────────────────────────

        /// <summary>A field's value (unwrapped from <c>{ value, componentType }</c>); page level when <paramref name="formName"/> is null.</summary>
        public object GetFieldValue(string formName, string name) => FormState.GetFieldValue(Store, formName, name);

        public bool HasFieldValue(string formName, string name) => FormState.HasFieldValue(Store, formName, name);

        /// <summary>Stores <c>{ value, componentType }</c> for a field of <paramref name="formName"/> (null: page level).</summary>
        public void SetFieldValue(string formName, string componentType, string name, object value)
        {
            if (_disposed) return;
            using (_dispatcher.Enter()) FormState.SetFieldValue(Store, formName, componentType, name, value);
        }

        /// <summary>The form state an action event carries: <c>{ formName: fields }</c>, or the whole store.</summary>
        public OuiObject GetFormState(string formName) => FormState.GetFormPayload(Store, formName);

        /// <summary>
        /// A component's readable, writable value: a bound <c>$var</c> (<see cref="StateBinding"/> or
        /// <c>$var = expr</c>), else a field of <paramref name="formName"/> whose stored value wins over the prop.
        /// </summary>
        public StateField Field(string name, object valueProp, string componentType, string formName)
        {
            var inner = FormState.Resolve(Store, _context, name, valueProp, componentType, string.IsNullOrEmpty(formName) ? null : formName);
            return new StateField(inner.Name, inner.IsBound, () => inner.Value, v =>
            {
                if (_disposed) return;
                using (_dispatcher.Enter()) inner.SetValue(v);
            });
        }

        /// <summary>Persists a component's default once streaming finishes, unless the field has a value.</summary>
        public void ApplyDefault(DefaultValueRequest request)
        {
            if (_disposed || request == null || IsStreaming) return;
            if (request.HasExistingValue || !request.HasDefaultValue || request.DefaultValue == null) return;
            if (HasFieldValue(request.FormName, request.Name)) return;
            using (_dispatcher.Enter())
            {
                // A default is not a user change: no StateChanged.
                _initializing = true;
                try { FormState.SetFieldValue(Store, request.FormName, request.ComponentType, request.Name, request.DefaultValue); }
                finally { _initializing = false; }
                Invalidate(SessionChangeKind.State);
            }
        }

        /// <summary>The validator of a form (null or "": page level), created on first use.</summary>
        public FieldValidator GetFormValidator(string formName)
        {
            var key = formName ?? "";
            if (!_validators.TryGetValue(key, out var v))
            {
                v = new FieldValidator(string.IsNullOrEmpty(formName) ? null : formName);
                v.Changed += OnValidationChanged;
                _validators[key] = v;
            }
            return v;
        }

        /// <summary>
        /// react-ui's Button rule: a primary button inside a form validates it first when its plan has
        /// a @ToAssistant, a custom action or a mutation (or has no plan). False when it must not fire.
        /// </summary>
        public bool ValidateBeforeAction(string formName, object action, string variant = "primary")
        {
            if (string.IsNullOrEmpty(formName) || !_validators.TryGetValue(formName, out var validator)) return true;
            if (!string.IsNullOrEmpty(variant) && variant != "primary") return true;
            bool needs = true;
            if (action is ActionPlan plan)
            {
                needs = false;
                foreach (var s in plan.Steps)
                {
                    if (s.Type == ActionStepTypes.ContinueConversation || s.Type == ActionStepTypes.CustomAction ||
                        (s.Type == ActionStepTypes.Run && s.RefType == RuntimeRefType.Mutation))
                    {
                        needs = true;
                        break;
                    }
                }
            }
            return !needs || validator.ValidateForm();
        }

        private void OnValidationChanged() => Invalidate(SessionChangeKind.State);

        // ─── Updates ─────────────────────────────────────────────────────────

        private void OnStoreChanged(string name)
        {
            if (_initializing || _disposed) return;
            StateChanged?.Invoke(Store.GetSnapshot());
            Invalidate(SessionChangeKind.State);
        }

        /// <summary>Runs one update per change; changes made during an update run after it.</summary>
        private void Invalidate(SessionChangeKind kind)
        {
            if (_disposed) return;
            _pending |= kind;
            if (_updating) return;
            _updating = true;
            using (_dispatcher.Enter())
            {
                try
                {
                    while (_pending != SessionChangeKind.None && !_disposed)
                    {
                        var kinds = _pending;
                        _pending = SessionChangeKind.None;
                        Commit(kinds);
                    }
                }
                finally
                {
                    _updating = false;
                }
            }
        }

        private void Commit(SessionChangeKind kinds)
        {
            if ((kinds & SessionChangeKind.Tree) != 0 && InitState()) kinds |= SessionChangeKind.State;
            if (!IsStreaming)
            {
                if ((kinds & (SessionChangeKind.Tree | SessionChangeKind.State)) != 0) SyncQueries();
                if ((kinds & SessionChangeKind.Tree) != 0) SyncMutations();
            }
            Evaluate();
            ReportErrors();
            // Work queued by the sync above shows up in the next pass.
            kinds |= _pending & SessionChangeKind.Query;
            _pending &= ~SessionChangeKind.Query;
            Changed?.Invoke(kinds);
        }

        /// <summary>Adopt declared defaults (and, once, persisted state). True when the store changed.</summary>
        private bool InitState()
        {
            var decls = _result?.StateDeclarations;
            var persisted = _persistedApplied ? null : Options.PersistedState;
            if ((decls == null || decls.Count == 0) && persisted == null) return false;
            var key = QueryManager.StableStringify(decls ?? new OuiObject());
            if (persisted == null && key == _initKey) return false;
            _initKey = key;

            var before = Store.GetSnapshot();
            _initializing = true;
            try
            {
                // $-keys are bindings; everything else is form state, restored as is.
                var bindingDefaults = new OuiObject();
                if (persisted != null)
                {
                    _persistedApplied = true;
                    foreach (var kv in persisted)
                    {
                        if (kv.Key.StartsWith("$", StringComparison.Ordinal)) bindingDefaults[kv.Key] = kv.Value;
                        else Store.Set(kv.Key, kv.Value);
                    }
                }
                Store.Initialize(decls ?? new OuiObject(), bindingDefaults);
            }
            finally
            {
                _initializing = false;
            }
            return !ReferenceEquals(before, Store.GetSnapshot());
        }

        private void SyncQueries()
        {
            // An empty list clears removed queries and their errors.
            _queries.EvaluateStatements(_result?.QueryStatements ?? NoQueries, _context);
        }

        private void SyncMutations()
        {
            var nodes = new List<MutationNode>();
            if (_result != null)
            {
                foreach (var mn in _result.MutationStatements)
                {
                    string tool;
                    try { tool = mn.ToolAst != null ? Evaluator.Evaluate(mn.ToolAst, _context) as string ?? "" : ""; }
                    catch (Exception) { tool = ""; }
                    nodes.Add(new MutationNode { StatementId = mn.StatementId, ToolName = tool });
                }
            }
            _queries.RegisterMutations(nodes);
        }

        private void Evaluate()
        {
            if (_result == null || (_result.Root == null && _result.RootExpression == null))
            {
                Root = null;
                _runtimeErrors = new List<OpenUIError>();
                return;
            }
            var errors = new List<OpenUIError>();
            try
            {
                Root = EvaluateTree.EvaluateRoot(_result, new EvalContext { Ctx = _context, Library = Library, Store = Store, Errors = errors });
            }
            catch (Exception e)
            {
                // Safety net: evaluateElementProps catches per prop. The last good tree stays.
                errors.Add(new OpenUIError
                {
                    Source = OpenUIErrorSources.Runtime,
                    Code = "runtime-error",
                    Message = "Prop evaluation failed: " + e.Message,
                });
            }
            _runtimeErrors = errors;
        }

        private void ReportErrors()
        {
            IReadOnlyList<OpenUIError> runtime = _runtimeErrors;
            if (_actionErrors.Count > 0)
            {
                var all = new List<OpenUIError>(_runtimeErrors);
                all.AddRange(_actionErrors);
                runtime = all;
            }
            if (_reporter.Report(IsStreaming, _program, _result, Library, null, runtime, _queries.GetSnapshot().Errors))
                ErrorsChanged?.Invoke(_reporter.Current);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _dispatcher.UnhandledException -= OnUnhandledException;
            Store.Changed -= OnStoreChanged;
            _queriesSubscription?.Dispose();
            _queries.Dispose();
            foreach (var v in _validators.Values) v.Changed -= OnValidationChanged;
            Changed = null;
            ActionTriggered = null;
            ErrorsChanged = null;
            StateChanged = null;
        }
    }
}
