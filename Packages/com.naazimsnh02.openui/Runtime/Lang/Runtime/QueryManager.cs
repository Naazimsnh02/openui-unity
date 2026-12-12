// Port of lang-core/src/runtime/queryManager.ts @ d347e54
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OpenUI.Lang
{
    /// <summary>A query statement evaluated with the current state and results.</summary>
    public sealed class QueryNode
    {
        public string StatementId;
        public string ToolName;
        public object Args;
        public object Defaults;
        /// <summary>Part of the cache key: a change refetches. Null when none.</summary>
        public OuiObject Deps;
        /// <summary>Auto-refresh interval in seconds; 0 or less for none.</summary>
        public double RefreshInterval;
        public bool Complete;
        /// <summary>Queries this one reads; it waits until each has a result.</summary>
        public List<string> WaitFor;
    }

    public sealed class MutationNode
    {
        public string StatementId;
        public string ToolName;
    }

    public static class MutationStatus
    {
        public const string Idle = "idle";
        public const string Loading = "loading";
        public const string Success = "success";
        public const string Error = "error";
    }

    /// <summary>
    /// What a <c>Mutation()</c> reference reads: <c>{ status, data, error }</c>, with only the keys
    /// upstream's queryManager.ts sets for each state (<c>{status: "idle"}</c>, <c>{status: "loading"}</c>,
    /// <c>{status: "success", data}</c>, <c>{status: "error", error}</c>).
    /// </summary>
    public sealed class MutationResult
    {
        /// <summary>A mutation not run yet: <c>{status: "idle"}</c>.</summary>
        public static readonly MutationResult IdleResult = new MutationResult(MutationStatus.Idle, null, null, false, false);

        /// <summary>A mutation whose tool changed on re-parse: <c>{status: "idle", data: null, error: null}</c>.</summary>
        public static readonly MutationResult ResetResult = new MutationResult(MutationStatus.Idle, null, null);

        public static readonly MutationResult LoadingResult = new MutationResult(MutationStatus.Loading, null, null, false, false);

        public static MutationResult Succeeded(object data) => new MutationResult(MutationStatus.Success, data, null, true, false);

        public static MutationResult Failed(object error) => new MutationResult(MutationStatus.Error, null, error, false, true);

        /// <summary>A result with all three keys.</summary>
        public MutationResult(string status, object data, object error) : this(status, data, error, true, true) { }

        private MutationResult(string status, object data, object error, bool withData, bool withError)
        {
            Status = status;
            Data = data;
            Error = error;
            Value = new OuiObject { ["status"] = status };
            if (withData) Value["data"] = data;
            if (withError) Value["error"] = error;
        }

        public string Status { get; }
        public object Data { get; }
        public object Error { get; }

        /// <summary>The result as the evaluator sees it (one object per result, so identity marks a change).</summary>
        public OuiObject Value { get; }
    }

    /// <summary>The query manager's state: results by statement id, loading ids and errors.</summary>
    public sealed class QuerySnapshot
    {
        public static readonly QuerySnapshot Empty = new QuerySnapshot(new OuiObject(), new List<string>(), new List<string>(), new List<OpenUIError>());

        public QuerySnapshot(OuiObject results, List<string> loading, List<string> refetching, List<OpenUIError> errors)
        {
            Results = results;
            Loading = loading;
            Refetching = refetching;
            Errors = errors;
        }

        /// <summary>Query results (or defaults) and mutation results (<c>{ status, data, error }</c>).</summary>
        public OuiObject Results { get; }
        /// <summary>Queries loading, or waiting on a loading query.</summary>
        public IReadOnlyList<string> Loading { get; }
        /// <summary>Loading queries that already had a result.</summary>
        public IReadOnlyList<string> Refetching { get; }
        /// <summary>Query and mutation errors (source "query" or "mutation").</summary>
        public IReadOnlyList<OpenUIError> Errors { get; }
    }

    /// <summary>
    /// Reactive data fetching for <c>Query()</c> and <c>Mutation()</c>. Results are cached by tool,
    /// args and deps; a stale result is discarded; the previous result stays visible while a new key
    /// loads; a query that reads another's result waits for it. Never throws into the host: tool
    /// failures become <c>tool-not-found</c>, <c>tool-error</c> or <c>mcp-error</c>.
    /// </summary>
    public sealed class QueryManager : IDisposable
    {
        private sealed class QueryEntry
        {
            public string ToolName;
            public object Args;
            public object Defaults;
            public string CacheKey;
            public string PrevCacheKey;
            public bool Loading;
            public bool EverFetched;
            public double RefreshInterval;
            public IDisposable Timer;
            public bool NeedsRefetch;
            public bool Waiting;
            public List<string> WaitFor;
            public OpenUIError Error;
        }

        private sealed class MutationEntry
        {
            public string ToolName;
            public MutationResult Result;
            public OpenUIError Error;
        }

        private sealed class CacheEntry
        {
            public bool HasData;
            public object Data;
            public bool InFlight;
            public bool Failed;
        }

        /// <summary>A result read: absent (JS undefined) or a value (null included).</summary>
        private readonly struct DataRead
        {
            public readonly bool Has;
            public readonly object Data;

            public DataRead(bool has, object data)
            {
                Has = has;
                Data = data;
            }

            public bool Same(DataRead other) => Has == other.Has && (!Has || Ecma.StrictEquals(Data, other.Data));
        }

        private readonly IToolProvider _provider;
        private readonly SessionDispatcher _dispatcher;
        private readonly ISessionScheduler _scheduler;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        private readonly OrderedMap<QueryEntry> _queries = new OrderedMap<QueryEntry>();
        private readonly OrderedMap<MutationEntry> _mutations = new OrderedMap<MutationEntry>();
        private readonly Dictionary<string, CacheEntry> _cache = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
        private readonly List<Action> _listeners = new List<Action>();

        private QuerySnapshot _snapshot = QuerySnapshot.Empty;
        private string _snapshotKey;
        private bool _disposed;
        private int _generation;

        // From EvaluateStatements, to re-evaluate readers when a result changes.
        private List<QueryStatementInfo> _statements = new List<QueryStatementInfo>();
        private Func<QueryStatementInfo, QueryNode> _toNode;
        private readonly Dictionary<string, QueryNode> _nodes = new Dictionary<string, QueryNode>(StringComparer.Ordinal);
        /// <summary>Per reader: the results it read when its node was built.</summary>
        private readonly Dictionary<string, Dictionary<string, DataRead>> _seen = new Dictionary<string, Dictionary<string, DataRead>>(StringComparer.Ordinal);

        /// <param name="provider">Runs the tools; null means no tool exists (every call reports tool-not-found).</param>
        /// <param name="dispatcher">Where tool results are handled; null runs them inline.</param>
        /// <param name="scheduler">Refresh timers; null uses <see cref="TimerScheduler"/>.</param>
        public QueryManager(IToolProvider provider, SessionDispatcher dispatcher = null, ISessionScheduler scheduler = null)
        {
            _provider = provider ?? new FunctionToolProvider();
            _dispatcher = dispatcher ?? new SessionDispatcher(null);
            _scheduler = scheduler ?? TimerScheduler.Instance;
            _snapshotKey = SnapshotKey(_snapshot);
        }

        // ── Snapshot & notification ──────────────────────────────────────────

        private bool RebuildSnapshot()
        {
            var results = new OuiObject();
            var loading = new List<string>();
            var refetching = new List<string>();
            var errors = new List<OpenUIError>();
            foreach (var kv in _queries)
            {
                results[kv.Key] = GetResult(kv.Key);
                if (IsPending(kv.Key, null))
                {
                    loading.Add(kv.Key);
                    if (kv.Value.EverFetched) refetching.Add(kv.Key);
                }
                if (kv.Value.Error != null) errors.Add(kv.Value.Error);
            }
            foreach (var kv in _mutations)
            {
                results[kv.Key] = kv.Value.Result.Value;
                if (kv.Value.Error != null) errors.Add(kv.Value.Error);
            }
            var next = new QuerySnapshot(results, loading, refetching, errors);
            var key = SnapshotKey(next);
            if (key != null && key == _snapshotKey) return false;
            _snapshot = next;
            _snapshotKey = key;
            return true;
        }

        private static string SnapshotKey(QuerySnapshot s)
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append(Json.Stringify(s.Results));
                sb.Append('|').Append(string.Join(",", s.Loading));
                sb.Append('|').Append(string.Join(",", s.Refetching));
                foreach (var e in s.Errors) sb.Append('|').Append(ErrorReporter.Key(e));
                return sb.ToString();
            }
            catch (Exception)
            {
                // Not serializable: every rebuild counts as a change.
                return null;
            }
        }

        private void Notify()
        {
            foreach (var listener in _listeners.ToArray()) listener();
        }

        // ── Fetch execution ──────────────────────────────────────────────────

        private void StartFetch(string cacheKey, string statementId) => _ = ExecuteFetchGuarded(cacheKey, statementId);

        /// <summary>
        /// The fetch task is discarded, so an exception it throws (tool failures are caught inside; this
        /// is applying the result, notifying listeners or refetching) would be lost: report it through
        /// the dispatcher, which surfaces it as a session runtime error.
        /// </summary>
        private async Task ExecuteFetchGuarded(string cacheKey, string statementId)
        {
            try
            {
                await ExecuteFetch(cacheKey, statementId);
            }
            catch (Exception e)
            {
                if (_disposed) return;
                _dispatcher.ReportException(new InvalidOperationException(
                    "Query \"" + statementId + "\" could not apply its result: " + e.Message, e));
            }
        }

        private async Task ExecuteFetch(string cacheKey, string statementId)
        {
            if (!_queries.TryGetValue(statementId, out var q)) return;

            // If the query's key changes while in flight, this fetch is stale.
            var fetchKey = cacheKey;
            var toolName = q.ToolName;
            var args = q.Args;

            if (!_cache.TryGetValue(fetchKey, out var entry))
            {
                entry = new CacheEntry { InFlight = true };
                _cache[fetchKey] = entry;
            }
            else entry.InFlight = true;
            q.Loading = true;
            RebuildSnapshot();
            Notify();

            object data = null;
            Exception error = null;
            try
            {
                var task = _provider.CallAsync(toolName, args as OuiObject ?? new OuiObject(), _cts.Token);
                data = task == null ? null : await task.ConfigureAwait(false);
            }
            catch (Exception e)
            {
                error = e;
            }
            await _dispatcher.Yield();

            try
            {
                if (_disposed) return;
                // Stale: the query was removed or its key changed
                _queries.TryGetValue(statementId, out var current);
                if (current == null || current.CacheKey != fetchKey)
                {
                    entry.InFlight = false;
                }
                else if (error == null)
                {
                    entry.HasData = true;
                    entry.Data = ValueModel.FromHost(data);
                    entry.Failed = false;
                    current.EverFetched = true;
                    foreach (var kv in _queries)
                        if (kv.Value.CacheKey == fetchKey) kv.Value.Error = null;

                    // Clear PrevCacheKey first so cleanup does not see it as in use
                    if (current.PrevCacheKey != null && current.PrevCacheKey != fetchKey)
                    {
                        var prevKey = current.PrevCacheKey;
                        current.PrevCacheKey = null;
                        CleanupCacheEntry(prevKey);
                    }
                }
                if (error != null)
                {
                    // Every query on this key shares the failure
                    foreach (var kv in _queries)
                    {
                        if (kv.Value.CacheKey != fetchKey) continue;
                        kv.Value.Error = QueryError(kv.Key, toolName, error);
                        entry.Failed = true;
                    }
                }
            }
            finally
            {
                entry.InFlight = false;
                _queries.TryGetValue(statementId, out var current);
                if (current != null && current.CacheKey == fetchKey)
                {
                    current.Loading = false;
                    if (RebuildSnapshot()) Notify();
                    if (current.NeedsRefetch && !_disposed)
                    {
                        current.NeedsRefetch = false;
                        StartFetch(current.CacheKey, statementId);
                    }
                }
                else
                {
                    // Deviation: upstream leaves `loading` set when the new key was already cached.
                    if (current != null && !(_cache.TryGetValue(current.CacheKey, out var now) && now.InFlight))
                        current.Loading = false;
                    if (RebuildSnapshot()) Notify();
                }
                ReevaluateReaders();
            }
        }

        private static OpenUIError QueryError(string statementId, string toolName, Exception err)
        {
            var error = new OpenUIError
            {
                Source = OpenUIErrorSources.Query,
                StatementId = statementId,
                Component = "Query",
                ToolName = toolName,
            };
            if (IsToolNotFound(err, out var available))
            {
                error.Code = "tool-not-found";
                error.Message = "Query tool \"" + toolName + "\" not found";
                error.Hint = available.Count > 0 ? "Available tools: " + string.Join(", ", available) : null;
            }
            else if (err is ToolResultException tre)
            {
                error.Code = "mcp-error";
                error.Message = "Query \"" + toolName + "\" returned an error: " + tre.ToolErrorText;
            }
            else
            {
                error.Code = "tool-error";
                error.Message = "Query \"" + toolName + "\" failed: " + err.Message;
            }
            return error;
        }

        /// <summary>A <see cref="ToolNotFoundException"/>, or a <see cref="KeyNotFoundException"/> from a plain tool map.</summary>
        private static bool IsToolNotFound(Exception err, out IReadOnlyList<string> available)
        {
            switch (err)
            {
                case ToolNotFoundException tnf:
                    available = tnf.AvailableTools;
                    return true;
                case KeyNotFoundException _:
                    available = Array.Empty<string>();
                    return true;
                default:
                    available = Array.Empty<string>();
                    return false;
            }
        }

        /// <summary>Remove a cache entry if no query references it.</summary>
        private void CleanupCacheEntry(string cacheKey)
        {
            foreach (var kv in _queries)
                if (kv.Value.CacheKey == cacheKey || kv.Value.PrevCacheKey == cacheKey) return;
            _cache.Remove(cacheKey);
        }

        // ── Query evaluation ─────────────────────────────────────────────────

        /// <summary>Evaluate a query statement with the current state and results.</summary>
        public static QueryNode ToQueryNode(QueryStatementInfo statement, EvaluationContext context,
            Func<string, OuiObject> extraDeps = null)
        {
            var toolName = statement.ToolAst != null ? Evaluator.Evaluate(statement.ToolAst, context) as string ?? "" : "";
            var deps = new OuiObject();
            if (statement.Deps != null)
                foreach (var dep in statement.Deps) deps[dep] = context.GetState?.Invoke(dep);
            var extra = extraDeps?.Invoke(toolName);
            if (extra != null)
                foreach (var kv in extra) deps[kv.Key] = kv.Value;
            double refresh = 0;
            if (statement.RefreshAst != null)
            {
                var r = Evaluator.Evaluate(statement.RefreshAst, context);
                if (Ecma.IsNumber(r)) refresh = Ecma.AsDouble(r);
            }
            return new QueryNode
            {
                StatementId = statement.StatementId,
                ToolName = toolName,
                Args = statement.ArgsAst != null ? Evaluator.Evaluate(statement.ArgsAst, context) : null,
                Defaults = statement.DefaultsAst != null ? Evaluator.Evaluate(statement.DefaultsAst, context) : null,
                RefreshInterval = double.IsNaN(refresh) ? 0 : refresh,
                Deps = deps.Count > 0 ? deps : null,
                Complete = statement.Complete,
                WaitFor = statement.WaitFor,
            };
        }

        private QueryNode BuildNode(QueryStatementInfo statement)
        {
            var reads = new Dictionary<string, DataRead>(StringComparer.Ordinal);
            if (statement.WaitFor != null)
                foreach (var id in statement.WaitFor) reads[id] = GetData(id);
            var node = _toNode(statement);
            _seen[statement.StatementId] = reads;
            _nodes[statement.StatementId] = node;
            return node;
        }

        /// <summary>
        /// Run the parse result's query statements. A query that reads another's result waits for it
        /// and runs again when it changes. <paramref name="context"/> must read live values.
        /// </summary>
        public void EvaluateStatements(IReadOnlyList<QueryStatementInfo> statements, EvaluationContext context,
            Func<string, OuiObject> extraDeps = null)
        {
            if (_disposed) return;
            _statements = statements != null ? new List<QueryStatementInfo>(statements) : new List<QueryStatementInfo>();
            _toNode = s => ToQueryNode(s, context, extraDeps);
            _nodes.Clear();
            _seen.Clear();
            ApplyNodes(_statements.Select(BuildNode).ToList());
            ReevaluateReaders();
        }

        /// <summary>
        /// Re-evaluate the readers whose waited-on result changed. Never for a query's own result, so
        /// it cannot loop; each round follows one link, and the bound stops cycles.
        /// </summary>
        private void ReevaluateReaders()
        {
            for (int round = 0; round <= _statements.Count; round++)
            {
                if (_disposed || _toNode == null) return;
                var stale = new HashSet<QueryStatementInfo>();
                foreach (var s in _statements)
                {
                    if (s.WaitFor == null) continue;
                    _seen.TryGetValue(s.StatementId, out var reads);
                    foreach (var id in s.WaitFor)
                    {
                        var before = reads != null && reads.TryGetValue(id, out var r) ? r : default;
                        if (!GetData(id).Same(before))
                        {
                            stale.Add(s);
                            break;
                        }
                    }
                }
                if (stale.Count == 0) return;
                ApplyNodes(_statements.Select(s => stale.Contains(s) ? BuildNode(s) : _nodes[s.StatementId]).ToList());
            }
        }

        /// <summary>Run already evaluated queries. They do not wait for each other; see <see cref="EvaluateStatements"/>.</summary>
        public void EvaluateQueries(IReadOnlyList<QueryNode> queryNodes)
        {
            _statements = new List<QueryStatementInfo>();
            _toNode = null;
            _nodes.Clear();
            _seen.Clear();
            ApplyNodes(queryNodes);
        }

        private void ApplyNodes(IReadOnlyList<QueryNode> queryNodes)
        {
            if (_disposed) return;

            var activeIds = new HashSet<string>(queryNodes.Select(n => n.StatementId), StringComparer.Ordinal);
            foreach (var kv in _queries.ToList())
            {
                if (activeIds.Contains(kv.Key)) continue;
                kv.Value.Timer?.Dispose();
                kv.Value.Timer = null;
                _queries.Remove(kv.Key);
                CleanupCacheEntry(kv.Value.CacheKey);
                if (kv.Value.PrevCacheKey != null) CleanupCacheEntry(kv.Value.PrevCacheKey);
            }

            foreach (var node in queryNodes)
            {
                if (!node.Complete) continue;

                var cacheKey = BuildCacheKey(node.ToolName, node.Args, node.Deps);
                if (_queries.TryGetValue(node.StatementId, out var existing))
                {
                    // Shown while the new key loads
                    if (existing.CacheKey != cacheKey) existing.PrevCacheKey = existing.CacheKey;
                    existing.ToolName = node.ToolName;
                    existing.Args = node.Args;
                    existing.Defaults = node.Defaults;
                    existing.CacheKey = cacheKey;
                }
                else
                {
                    _queries[node.StatementId] = new QueryEntry
                    {
                        ToolName = node.ToolName,
                        Args = node.Args,
                        Defaults = node.Defaults,
                        CacheKey = cacheKey,
                    };
                }

                var q = _queries[node.StatementId];
                q.WaitFor = node.WaitFor;
                q.Waiting = node.WaitFor != null && node.WaitFor.Any(dep => !GetData(dep).Has);
                if (q.Waiting) continue;

                _cache.TryGetValue(cacheKey, out var entry);
                bool settled = entry != null && (entry.HasData || entry.Failed);
                if (!settled && (entry == null || !entry.InFlight)) StartFetch(cacheKey, node.StatementId);

                var newInterval = node.RefreshInterval > 0 ? node.RefreshInterval : 0;
                if (newInterval != q.RefreshInterval)
                {
                    q.Timer?.Dispose();
                    q.Timer = null;
                    if (newInterval > 0)
                    {
                        var sid = node.StatementId;
                        var query = q;
                        q.Timer = _scheduler.Every(TimeSpan.FromSeconds(newInterval), () => _dispatcher.Post(() =>
                        {
                            if (_disposed || query.Waiting) return;
                            if (!_queries.TryGetValue(sid, out var live) || !ReferenceEquals(live, query)) return;
                            if (!(_cache.TryGetValue(query.CacheKey, out var e) && e.InFlight)) StartFetch(query.CacheKey, sid);
                        }));
                    }
                    q.RefreshInterval = newInterval;
                }
            }

            if (RebuildSnapshot()) Notify();
        }

        // ── Query accessors ──────────────────────────────────────────────────

        /// <summary>Fetched result, or the previous one while refetching; absent before the first.</summary>
        private DataRead GetData(string statementId)
        {
            if (statementId == null || !_queries.TryGetValue(statementId, out var q)) return default;
            if (_cache.TryGetValue(q.CacheKey, out var entry) && entry.HasData) return new DataRead(true, entry.Data);
            if (q.PrevCacheKey == null) return default;
            return _cache.TryGetValue(q.PrevCacheKey, out var prev) && prev.HasData ? new DataRead(true, prev.Data) : default;
        }

        /// <summary>Loading, or waiting on a pending query.</summary>
        private bool IsPending(string statementId, HashSet<string> seen)
        {
            if (!_queries.TryGetValue(statementId, out var q)) return false;
            seen = seen ?? new HashSet<string>(StringComparer.Ordinal);
            if (!seen.Add(statementId)) return false;
            if (q.Loading) return true;
            if (!q.Waiting || q.WaitFor == null) return false;
            foreach (var dep in q.WaitFor)
                if (IsPending(dep, seen)) return true;
            return false;
        }

        /// <summary>The query's result, its defaults before the first result, or null for an unknown query.</summary>
        public object GetResult(string statementId)
        {
            if (statementId == null || !_queries.TryGetValue(statementId, out var q)) return null;
            var data = GetData(statementId);
            return data.Has ? data.Data : q.Defaults;
        }

        /// <summary>True when the query is known (registered at stream end).</summary>
        public bool HasQuery(string statementId) => statementId != null && _queries.ContainsKey(statementId);

        /// <summary>The tool and args a query was last evaluated with; false for an unknown query.</summary>
        public bool TryGetCall(string statementId, out string toolName, out object args)
        {
            if (statementId != null && _queries.TryGetValue(statementId, out var q))
            {
                toolName = q.ToolName;
                args = q.Args;
                return true;
            }
            toolName = null;
            args = null;
            return false;
        }

        public bool IsLoading(string statementId) => statementId != null && IsPending(statementId, null);

        public bool IsAnyLoading()
        {
            foreach (var kv in _queries)
                if (kv.Value.Loading) return true;
            return false;
        }

        /// <summary>Refetch the given queries (all when none given). A waiting query runs when its inputs arrive.</summary>
        public void Invalidate(IReadOnlyList<string> statementIds = null)
        {
            if (_disposed) return;
            var targets = statementIds != null && statementIds.Count > 0
                ? statementIds.Where(_queries.ContainsKey).ToList()
                : _queries.Keys.ToList();
            foreach (var sid in targets)
            {
                if (!_queries.TryGetValue(sid, out var q) || q.Waiting) continue;
                if (_cache.TryGetValue(q.CacheKey, out var entry) && entry.InFlight) q.NeedsRefetch = true;
                else StartFetch(q.CacheKey, sid);
            }
        }

        // ── Mutations ────────────────────────────────────────────────────────

        public void RegisterMutations(IReadOnlyList<MutationNode> nodes)
        {
            var activeIds = new HashSet<string>(nodes.Select(n => n.StatementId), StringComparer.Ordinal);
            foreach (var sid in _mutations.Keys.ToList())
                if (!activeIds.Contains(sid)) _mutations.Remove(sid);

            foreach (var node in nodes)
            {
                if (_mutations.TryGetValue(node.StatementId, out var existing))
                {
                    if (existing.ToolName != node.ToolName)
                    {
                        existing.ToolName = node.ToolName;
                        existing.Result = MutationResult.ResetResult;
                        existing.Error = null;
                    }
                }
                else
                {
                    _mutations[node.StatementId] = new MutationEntry { ToolName = node.ToolName, Result = MutationResult.IdleResult };
                }
            }
            if (RebuildSnapshot()) Notify();
        }

        /// <summary>
        /// Run a mutation's tool. False when it failed, is unknown, or is already running (a second
        /// run is rejected while the first is loading). On success, refetches <paramref name="refreshQueryIds"/>.
        /// </summary>
        public async Task<bool> FireMutation(string statementId, OuiObject evaluatedArgs, IReadOnlyList<string> refreshQueryIds = null)
        {
            if (_disposed || statementId == null) return false;
            if (!_mutations.TryGetValue(statementId, out var m)) return false;

            // No double submit
            if (m.Result.Status == MutationStatus.Loading) return false;

            var gen = _generation;
            m.Result = MutationResult.LoadingResult;
            RebuildSnapshot();
            Notify();

            object data = null;
            Exception error = null;
            try
            {
                var task = _provider.CallAsync(m.ToolName, evaluatedArgs ?? new OuiObject(), _cts.Token);
                data = task == null ? null : await task.ConfigureAwait(false);
            }
            catch (Exception e)
            {
                error = e;
            }
            await _dispatcher.Yield();

            if (_disposed || gen != _generation) return false;
            bool success = error == null;
            if (success)
            {
                m.Result = MutationResult.Succeeded(ValueModel.FromHost(data));
                m.Error = null;
            }
            else
            {
                m.Result = MutationResult.Failed(error.Message);
                m.Error = new OpenUIError
                {
                    Source = OpenUIErrorSources.Mutation,
                    StatementId = statementId,
                    Component = "Mutation",
                    ToolName = m.ToolName,
                };
                if (IsToolNotFound(error, out var available))
                {
                    m.Error.Code = "tool-not-found";
                    m.Error.Message = "Mutation tool \"" + m.ToolName + "\" not found";
                    m.Error.Hint = available.Count > 0 ? "Available tools: " + string.Join(", ", available) : null;
                }
                else if (error is ToolResultException tre)
                {
                    m.Error.Code = "mcp-error";
                    m.Error.Message = "Mutation \"" + m.ToolName + "\" returned an error: " + tre.ToolErrorText;
                }
                else
                {
                    m.Error.Code = "tool-error";
                    m.Error.Message = "Mutation \"" + m.ToolName + "\" failed: " + error.Message;
                }
            }

            RebuildSnapshot();
            Notify();

            if (success && refreshQueryIds != null && refreshQueryIds.Count > 0) Invalidate(refreshQueryIds);
            return success;
        }

        /// <summary>The mutation's <c>{ status, data, error }</c>, or null for an unknown mutation.</summary>
        public MutationResult GetMutationResult(string statementId) =>
            statementId != null && _mutations.TryGetValue(statementId, out var m) ? m.Result : null;

        // ── Pub/sub ──────────────────────────────────────────────────────────

        /// <summary>Adds a listener for snapshot changes; dispose the result to remove it.</summary>
        public IDisposable Subscribe(Action listener)
        {
            _listeners.Add(listener);
            return new Unsubscriber(() => _listeners.Remove(listener));
        }

        private sealed class Unsubscriber : IDisposable
        {
            private Action _dispose;
            public Unsubscriber(Action dispose) { _dispose = dispose; }
            public void Dispose()
            {
                _dispose?.Invoke();
                _dispose = null;
            }
        }

        /// <summary>The current state; the same object until something changes.</summary>
        public QuerySnapshot GetSnapshot() => _snapshot;

        public bool IsDisposed => _disposed;

        /// <summary>Stops every timer, cancels in-flight calls and ignores their results.</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _generation++;
            _listeners.Clear();
            foreach (var kv in _queries)
            {
                kv.Value.Timer?.Dispose();
                kv.Value.Timer = null;
                kv.Value.RefreshInterval = 0;
                kv.Value.Loading = false;
                kv.Value.NeedsRefetch = false;
            }
            _mutations.Clear();
            try { _cts.Cancel(); }
            catch (AggregateException) { /* a tool's cancellation callback threw; the results are ignored anyway */ }
        }

        // ── Cache keys ───────────────────────────────────────────────────────

        private static string BuildCacheKey(string toolName, object args, OuiObject deps)
        {
            var depsKey = deps != null ? "::" + StableStringify(deps) : "";
            return toolName + "::" + StableStringify(args) + depsKey;
        }

        /// <summary>JSON with sorted keys at every level; NaN, Infinity and non-JSON values marked so they differ from null.</summary>
        public static string StableStringify(object value)
        {
            var sb = new StringBuilder();
            WriteStable(sb, value, 0);
            return sb.ToString();
        }

        private static void WriteStable(StringBuilder sb, object value, int depth)
        {
            if (depth > 64)
            {
                sb.Append("\"__deep__\"");
                return;
            }
            switch (value)
            {
                case null:
                    sb.Append("null");
                    return;
                case string s:
                    sb.Append(Json.Quote(s));
                    return;
                case bool b:
                    sb.Append(b ? "true" : "false");
                    return;
                case OuiList list:
                    sb.Append('[');
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        WriteStable(sb, list[i], depth + 1);
                    }
                    sb.Append(']');
                    return;
                case OuiObject obj:
                {
                    var keys = obj.Keys.ToList();
                    keys.Sort(string.CompareOrdinal);
                    sb.Append('{');
                    for (int i = 0; i < keys.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append(Json.Quote(keys[i])).Append(':');
                        WriteStable(sb, obj[keys[i]], depth + 1);
                    }
                    sb.Append('}');
                    return;
                }
            }
            if (Ecma.IsNumber(value))
            {
                var d = Ecma.AsDouble(value);
                if (double.IsNaN(d)) sb.Append("\"__NaN__\"");
                else if (double.IsPositiveInfinity(d)) sb.Append("\"__Inf__\"");
                else if (double.IsNegativeInfinity(d)) sb.Append("\"__-Inf__\"");
                else sb.Append(Ecma.NumberToString(d));
                return;
            }
            sb.Append(Json.Quote("__" + value.GetType().Name + "@" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value).ToString(CultureInfo.InvariantCulture) + "__"));
        }
    }
}
