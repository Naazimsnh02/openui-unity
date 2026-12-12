using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// A VisualElement that renders an OpenUI Lang answer while it streams.
    /// Works in runtime panels, world-space panels and Editor windows.
    /// <para>
    /// Pipeline: <see cref="AppendChunk"/> buffers, one flush per frame hands the text to the
    /// session (<see cref="IViewSession"/>), and the session's tree is reconciled in place by a
    /// <see cref="NodeTree"/>. Ten chunks in one frame cost one parse and one reconcile.
    /// </para>
    /// </summary>
    /// <remarks>
    /// Refresh timers of <c>Query(..., refresh)</c> run on the view's panel scheduler, so they pause
    /// while the view is not in a panel. Call <see cref="Dispose"/> when the view is discarded: it
    /// stops the stream being played, cancels running tools and disposes the session it created.
    /// </remarks>
    [UxmlElement]
    public partial class OpenUIView : VisualElement, IDisposable
    {
        public const string UssClassName = "oui-view";
        public const string ContentUssClassName = "oui-view__content";

        private static readonly IReadOnlyList<OpenUIError> NoErrors = Array.Empty<OpenUIError>();

        private readonly VisualElement _content;
        private readonly NodeTree _tree;
        private readonly RevealPacer _pacer = new RevealPacer();
        private readonly FunctionToolProvider _tools = new FunctionToolProvider();
        private readonly List<OpenUIError> _viewErrors = new List<OpenUIError>();
        private readonly List<OpenUIError> _streamWarnings = new List<OpenUIError>();

        private IViewSession _session;
        private bool _ownsSession;
        private Library _library;
        private ComponentRegistry _components;
        private ThemeMode _themeMode;

        private bool _flushScheduled;
        private bool _completePending;
        private bool _renderPending;
        private bool _forceUpdate;
        private bool _manualTree;
        private ElementNode _root;
        private bool _isStreaming;
        private IReadOnlyList<OpenUIError> _errors = NoErrors;
        private CancellationTokenSource _playCts;
        private PanelScheduler _panelScheduler;
        private bool _fallbackFromOptions;
        private bool _warnedToolConflict;

        public OpenUIView()
        {
            AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheets(this);
            OpenUITheme.Apply(this, _themeMode);

            _content = new VisualElement { name = "oui-content" };
            _content.AddToClassList(ContentUssClassName);
            Add(_content);

            _tree = new NodeTree(_content);
            _tree.RenderErrorsChanged += _ => PublishErrors();
        }

        /// <summary>The library the answer is parsed against. Setting it drops a session built for another library.</summary>
        public Library Library
        {
            get => _library;
            set
            {
                if (ReferenceEquals(_library, value)) return;
                _library = value;
                if (_ownsSession && _session is OpenUISessionAdapter) DetachSession();
            }
        }

        /// <summary>Renderers for component names (e.g. <c>StandardLibrary.CreateRegistry()</c>).</summary>
        public ComponentRegistry Components
        {
            get => _components;
            set
            {
                _components = value;
                _tree.Registry = value ?? new ComponentRegistry();
            }
        }

        [UxmlAttribute]
        public ThemeMode ThemeMode
        {
            get => _themeMode;
            set
            {
                _themeMode = value;
                OpenUITheme.Apply(this, value);
            }
        }

        /// <summary>Characters revealed per frame to smooth bursty streams; 0 (default) shows text as it arrives.</summary>
        [UxmlAttribute]
        public int RevealCharsPerFrame
        {
            get => _pacer.CharsPerFrame;
            set => _pacer.CharsPerFrame = value;
        }

        /// <summary>New elements fade and slide in (USS class <c>oui-enter</c> for one frame).</summary>
        [UxmlAttribute]
        public bool AnimateEntries
        {
            get => _tree.AnimateEntries;
            set => _tree.AnimateEntries = value;
        }

        /// <summary>
        /// Options for the session the view creates on first use (synchronization context, refresh
        /// scheduler, persisted state, a fallback tool provider). Without a scheduler, refresh timers run
        /// on the view's panel (<see cref="PanelScheduler"/>). Tools registered with
        /// <see cref="RegisterTool(string, Func{OuiObject, Task{object}})"/> are always offered first.
        /// </summary>
        public SessionOptions SessionOptions { get; set; }

        /// <summary>Show chips for unknown components and failed renders. Defaults to development builds.</summary>
        public bool ShowDiagnostics
        {
            get => _tree.ShowDiagnostics;
            set => _tree.ShowDiagnostics = value;
        }

        /// <summary>Called for unregistered component names; return a fallback renderer or null.</summary>
        public Func<ElementNode, OpenUIComponent> OnUnknownComponent
        {
            get => _tree.OnUnknownComponent;
            set => _tree.OnUnknownComponent = value;
        }

        /// <summary>The element the answer is drawn into. It is owned by the reconciler: do not add to it.</summary>
        public VisualElement Content => _content;

        /// <summary>The language runtime, when the view streams through <see cref="OpenUISession"/>.</summary>
        public OpenUISession Session => (_session as OpenUISessionAdapter)?.Session;

        /// <summary>The active session seam (see <see cref="UseSession"/>), or null before the first answer.</summary>
        public IViewSession ViewSession => _session;

        /// <summary>The reconciler; exposes <see cref="NodeTree.Find"/> and mount counts.</summary>
        public NodeTree Tree => _tree;

        public bool IsStreaming => _isStreaming;

        /// <summary>Session errors plus render errors, as last published through <see cref="ErrorsChanged"/>.</summary>
        public IReadOnlyList<OpenUIError> Errors => _errors;

        public event Action<ActionEvent> ActionTriggered;

        /// <summary>Raised when the error list changes; never re-raised for an unchanged list.</summary>
        public event Action<IReadOnlyList<OpenUIError>> ErrorsChanged;

        /// <summary>
        /// Plugs in the runtime that turns text into trees. By default the view creates an
        /// <see cref="OpenUISessionAdapter"/> over <c>new OpenUISession(Library)</c> on first use.
        /// </summary>
        /// <param name="owned">Dispose the session when the view replaces it.</param>
        public void UseSession(IViewSession session, bool owned = false)
        {
            if (ReferenceEquals(session, _session)) return;
            DetachSession();
            _session = session;
            _ownsSession = owned && session != null;
            _manualTree = false;
            _tree.Host = session ?? (IRenderHost)OpenUISessionAdapter.Detached();
            if (session == null) return;
            session.Changed += OnSessionChanged;
            session.ActionTriggered += OnSessionAction;
            session.ErrorsChanged += OnSessionErrors;
        }

        /// <summary>Buffers a streamed chunk; the view flushes once per frame.</summary>
        public void AppendChunk(string delta)
        {
            if (string.IsNullOrEmpty(delta)) return;
            EnsureSession();
            LeaveManualTree();
            _pacer.Push(delta);
            ScheduleFlush();
        }

        /// <summary>Ends the stream once the buffered text has been flushed.</summary>
        public void Complete()
        {
            EnsureSession();
            LeaveManualTree();
            _completePending = true;
            ScheduleFlush();
        }

        /// <summary>Replaces the whole answer at once (e.g. a stored message), streaming or final.</summary>
        public void SetResponse(string text, bool isStreaming)
        {
            EnsureSession();
            LeaveManualTree();
            _pacer.Clear();
            _completePending = false;
            Guard(() => _session.SetResponse(text ?? string.Empty, isStreaming));
            Flush();
        }

        /// <summary>Removes the current answer and resets state. (Named to avoid hiding VisualElement.Clear.)</summary>
        public void ClearAnswer()
        {
            _playCts?.Cancel();
            _playCts = null;
            _pacer.Clear();
            _completePending = false;
            _renderPending = false;
            _forceUpdate = false;
            if (_session != null) Guard(_session.Reset);
            _manualTree = false;
            _root = null;
            _isStreaming = false;
            _tree.Clear();
            _viewErrors.Clear();
            _streamWarnings.Clear();
            PublishErrors();
        }

        /// <summary>
        /// Draws a hand-built tree directly, bypassing the parser: the seam for previews, tests and
        /// hosts that evaluate elsewhere. Reconciles in place like a streamed chunk. State, form
        /// fields, validation and actions still go through the view's <see cref="OpenUISession"/>
        /// (one with no program when no <see cref="Library"/> is set), until the next streamed answer.
        /// </summary>
        public void RenderTree(ElementNode root, bool isStreaming, bool forceUpdate = false)
        {
            if (_session == null)
            {
                if (_library != null) EnsureSession();
                else UseSession(OpenUISessionAdapter.Detached(CreateSessionOptions()), true);
            }
            _manualTree = true;
            _root = root;
            _isStreaming = isStreaming;
            Render(forceUpdate);
        }

        /// <summary>Plays a live, replayed or mock stream into the view.</summary>
        public Task Play(IChunkSource stream) => Play(stream, CancellationToken.None);

        /// <summary>
        /// Plays a stream; <see cref="ClearAnswer"/> or <paramref name="ct"/> stops it. Stopped by
        /// <paramref name="ct"/>, what arrived is completed as the final answer (no longer streaming);
        /// <see cref="ClearAnswer"/> discards it. The stream is
        /// disposed at the end when it is <see cref="IDisposable"/>. If it fails, a refusal clears the
        /// partial answer, any other error completes it (what arrived stays visible), and the
        /// exception is rethrown. A truncated answer (stop reason <c>max_tokens</c>) is reported as a
        /// warning through <see cref="ErrorsChanged"/>.
        /// </summary>
        public async Task Play(IChunkSource stream, CancellationToken ct)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            ClearAnswer();
            EnsureSession();
            var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _playCts = cts;
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    var chunk = await stream.NextAsync(cts.Token);
                    if (chunk == null || cts.IsCancellationRequested) break;
                    AppendChunk(chunk);
                }
                if (!cts.IsCancellationRequested)
                {
                    Complete();
                    ReportStopReason(stream as IChunkSourceStatus);
                }
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                // Stopped by ClearAnswer or the caller.
            }
            catch (Exception)
            {
                if (_playCts == cts)
                {
                    if (stream is IChunkSourceStatus status && status.IsRefusal) ClearAnswer();
                    else Complete();
                }
                throw;
            }
            finally
            {
                if (_playCts == cts)
                {
                    // Stopped by the caller (not by ClearAnswer, a newer Play or Dispose, which release
                    // _playCts first): keep what arrived as the final answer, as a failure does, so the
                    // partial answer leaves the streaming state (buttons enabled, queries run).
                    if (cts.IsCancellationRequested) Complete();
                    _playCts = null;
                }
                cts.Dispose();
                (stream as IDisposable)?.Dispose();
            }
        }

        /// <summary>Error code of the warning raised when a streamed answer was cut off by the token limit.</summary>
        public const string TruncatedWarningCode = "max-tokens";

        private void ReportStopReason(IChunkSourceStatus status)
        {
            if (status?.StopReason != "max_tokens" && status?.StopReason != "length") return;
            _streamWarnings.Clear();
            _streamWarnings.Add(new OpenUIError
            {
                Source = OpenUIErrorSources.Runtime,
                Code = TruncatedWarningCode,
                IsWarning = true,
                Message = "The answer reached the model's output token limit and may be incomplete.",
                Hint = "Raise max_tokens or ask for a shorter answer.",
            });
            PublishErrors();
        }

        /// <summary>Registers a tool that <c>Query()</c> and <c>Mutation()</c> statements can call.</summary>
        public void RegisterTool(string name, Func<OuiObject, CancellationToken, Task<object>> tool) =>
            _tools.Register(name, tool);

        public void RegisterTool(string name, Func<OuiObject, Task<object>> tool)
        {
            if (tool == null) throw new ArgumentNullException(nameof(tool));
            _tools.Register(name, (args, _) => tool(args));
        }

        /// <summary>
        /// Fallback for tools not registered with <see cref="RegisterTool(string, Func{OuiObject, Task{object}})"/>.
        /// A tool found in neither fails with <see cref="ToolNotFoundException"/>, which the session
        /// reports as <c>tool-not-found</c> (the same as a session's own tool map).
        /// </summary>
        public IToolProvider ToolProvider
        {
            get => _tools.Fallback;
            set
            {
                _tools.Fallback = value;
                _fallbackFromOptions = false;
            }
        }

        /// <summary>
        /// Hands buffered text to the session and redraws, now. Runs automatically once per frame;
        /// call it directly in tests or when the view is not attached to a panel.
        /// </summary>
        public void Flush()
        {
            _flushScheduled = false;
            if (_session != null)
            {
                var text = _pacer.Take();
                if (text.Length > 0) Guard(() => _session.Append(text));
                if (_completePending && !_pacer.HasPending)
                {
                    _completePending = false;
                    Guard(_session.Complete);
                }
            }
            if (_renderPending) Render(_forceUpdate);
            if (_pacer.HasPending || _completePending) ScheduleFlush();
        }

        private void EnsureSession()
        {
            if (_session != null) return;
            if (_library == null)
                throw new InvalidOperationException("Set OpenUIView.Library (or call UseSession) before streaming an answer.");
            var session = new OpenUISession(_library, CreateSessionOptions());
            UseSession(new OpenUISessionAdapter(session), true);
        }

        /// <summary><see cref="SessionOptions"/> with the view's tools in front of the fallback provider.</summary>
        private SessionOptions CreateSessionOptions()
        {
            var o = SessionOptions;
            if (o?.Tools != null && !ReferenceEquals(o.Tools, _tools.Fallback))
            {
                // An explicitly set ToolProvider wins over SessionOptions.Tools.
                if (_tools.Fallback == null || _fallbackFromOptions)
                {
                    _tools.Fallback = o.Tools;
                    _fallbackFromOptions = true;
                }
                else if (!_warnedToolConflict)
                {
                    _warnedToolConflict = true;
                    UnityEngine.Debug.LogWarning("[OpenUI] OpenUIView: both ToolProvider and SessionOptions.Tools are set; using ToolProvider.");
                }
            }
            return new SessionOptions
            {
                Tools = _tools,
                PersistedState = o?.PersistedState,
                SynchronizationContext = o?.SynchronizationContext,
                Scheduler = o?.Scheduler ?? (_panelScheduler ??= new PanelScheduler(this)),
            };
        }

        /// <summary>
        /// Stops the stream being played, cancels running tools and refresh timers, and disposes the
        /// session the view created (a session passed to <see cref="UseSession"/> without ownership is
        /// only detached). The drawn answer stays; the view can stream again afterwards.
        /// </summary>
        public void Dispose()
        {
            _playCts?.Cancel();
            _playCts = null;
            _pacer.Clear();
            _completePending = false;
            DetachSession();
        }

        /// <summary>A streamed or set answer replaces a hand-built tree: draw the session's tree again.</summary>
        private void LeaveManualTree()
        {
            if (!_manualTree) return;
            _manualTree = false;
            _root = _session?.Root;
            _isStreaming = _session?.IsStreaming ?? false;
        }

        private void DetachSession()
        {
            if (_session == null) return;
            _session.Changed -= OnSessionChanged;
            _session.ActionTriggered -= OnSessionAction;
            _session.ErrorsChanged -= OnSessionErrors;
            if (_ownsSession) _session.Dispose();
            _session = null;
            _ownsSession = false;
            _manualTree = false;
            _tree.Host = OpenUISessionAdapter.Detached();
        }

        private void ScheduleFlush()
        {
            if (_flushScheduled) return;
            _flushScheduled = true;
            schedule.Execute(Flush);
        }

        private void OnSessionChanged(SessionChange change)
        {
            // Every change re-evaluates the session's tree (state and query values are read during
            // evaluation), so the root is re-read on all of them. A hand-built tree stays as drawn.
            if (!_manualTree)
            {
                _root = _session.Root;
                _isStreaming = _session.IsStreaming;
            }
            if (change != SessionChange.Tree)
            {
                // Values outside the props changed: every mount updates, also in hidden slots.
                _tree.InvalidateState();
                _forceUpdate = true;
            }
            _renderPending = true;
            ScheduleFlush();
        }

        private void OnSessionAction(ActionEvent e) => ActionTriggered?.Invoke(e);

        private void OnSessionErrors(IReadOnlyList<OpenUIError> errors) => PublishErrors();

        private void Render(bool forceUpdate)
        {
            _renderPending = false;
            _forceUpdate = false;
            _tree.Render(_root, _isStreaming, forceUpdate);
            PublishErrors();
        }

        /// <summary>Runs a session call; a throw becomes a <c>parse-exception</c> error instead of reaching the host.</summary>
        private void Guard(Action body)
        {
            try
            {
                body();
                if (_viewErrors.Count > 0)
                {
                    _viewErrors.Clear();
                    PublishErrors();
                }
            }
            catch (Exception e)
            {
                _viewErrors.Clear();
                _viewErrors.Add(new OpenUIError
                {
                    Source = OpenUIErrorSources.Parser,
                    Code = "parse-exception",
                    Message = e.Message,
                });
                if (ErrorBoundary.LogExceptions) UnityEngine.Debug.LogWarning("[OpenUI] Session call failed: " + e);
                PublishErrors();
            }
        }

        private void PublishErrors()
        {
            var sessionErrors = _session?.Errors ?? NoErrors;
            var renderErrors = _tree.RenderErrors;
            IReadOnlyList<OpenUIError> next;
            int count = sessionErrors.Count + renderErrors.Count + _viewErrors.Count + _streamWarnings.Count;
            if (count == 0) next = NoErrors;
            else
            {
                var all = new List<OpenUIError>(count);
                all.AddRange(sessionErrors);
                all.AddRange(_viewErrors);
                all.AddRange(_streamWarnings);
                all.AddRange(renderErrors);
                next = all;
            }
            if (NodeTree.SameErrors(_errors, next)) return;
            _errors = next;
            ErrorsChanged?.Invoke(next);
        }
    }
}
