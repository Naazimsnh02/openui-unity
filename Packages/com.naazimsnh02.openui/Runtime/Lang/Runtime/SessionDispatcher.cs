using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;

namespace OpenUI.Lang
{
    /// <summary>
    /// Where a session's async continuations run (tool results, mutation results, refresh ticks).
    /// With a <see cref="SynchronizationContext"/> (Unity's main thread) every continuation is posted
    /// to it. Without one (dotnet test) the dispatcher belongs to the thread that created it (the
    /// owner): continuations queue while a session call is running and run when the outermost call
    /// returns, like JavaScript microtasks; posted on the owner thread outside a call they run inline.
    /// A continuation posted from any other thread (a tool that completed on the thread pool) always
    /// queues, and runs on the owner thread at the next session call or <see cref="Pump"/>, so session
    /// state is only ever touched by the owner thread. Either way a continuation never re-enters the
    /// code that started the work.
    /// </summary>
    public sealed class SessionDispatcher
    {
        private readonly SynchronizationContext _context;
        private readonly Queue<Action> _queue = new Queue<Action>();
        private readonly object _lock = new object();
        private readonly int _ownerThread;
        private int _depth;
        private bool _draining;
        private static int s_warned;

        public SessionDispatcher(SynchronizationContext context)
        {
            _context = context;
            _ownerThread = Thread.CurrentThread.ManagedThreadId;
            if (context == null) WarnIfUnity();
        }

        /// <summary>True on the thread that created the dispatcher (where queued continuations run when there is no context).</summary>
        public bool IsOwnerThread => Thread.CurrentThread.ManagedThreadId == _ownerThread;

        /// <summary>
        /// Receives exceptions thrown by queued continuations (see <see cref="Drain"/>) and by session
        /// work whose task nobody awaits (<see cref="ReportException"/>). The session turns them into
        /// runtime errors. Without a handler they are logged.
        /// </summary>
        public event Action<Exception> UnhandledException;

        /// <summary>Hands <paramref name="error"/> to <see cref="UnhandledException"/>, or logs it when there is no handler (or the handler throws).</summary>
        public void ReportException(Exception error)
        {
            if (error == null) return;
            var handler = UnhandledException;
            if (handler != null)
            {
                try
                {
                    handler(error);
                    return;
                }
                catch (Exception inner)
                {
                    error = new AggregateException(error, inner);
                }
            }
            LogException(error);
        }

        /// <summary>Continuations waiting for the owner thread (always 0 with a context).</summary>
        public int Pending
        {
            get { lock (_lock) return _queue.Count; }
        }

        /// <summary>The captured context, or null when continuations run on the session's own queue.</summary>
        public SynchronizationContext Context => _context;

        /// <summary>Runs <paramref name="action"/> later: on the captured context, or after the current session call.</summary>
        public void Post(Action action)
        {
            if (action == null) return;
            if (_context != null)
            {
                _context.Post(state => ((Action)state)(), action);
                return;
            }
            bool runNow;
            lock (_lock)
            {
                _queue.Enqueue(action);
                runNow = _depth == 0 && !_draining && IsOwnerThread;
            }
            if (runNow) Drain();
        }

        /// <summary>
        /// Marks a session call: queued continuations wait until the outermost call returns. On the
        /// owner thread, continuations queued from other threads run first.
        /// </summary>
        public Scope Enter()
        {
            bool drain;
            lock (_lock) drain = _depth == 0 && !_draining && _queue.Count > 0;
            if (drain && IsOwnerThread) Drain();
            lock (_lock) _depth++;
            return new Scope(this);
        }

        private void Exit()
        {
            bool drain;
            lock (_lock)
            {
                _depth--;
                drain = _depth == 0 && !_draining && _queue.Count > 0;
            }
            if (drain && IsOwnerThread) Drain();
        }

        /// <summary>
        /// Without a context: runs continuations that other threads queued (tool results), on the owner
        /// thread. A host that awaits tools off the owner thread calls this once per frame or tick.
        /// Does nothing on other threads or inside a session call.
        /// </summary>
        public void Pump()
        {
            bool drain;
            lock (_lock) drain = _depth == 0;
            if (drain) Drain();
        }

        /// <summary>Runs every queued continuation, including the ones they queue. Only on the owner thread.</summary>
        public void Drain()
        {
            if (!IsOwnerThread) return;
            lock (_lock)
            {
                if (_draining) return;
                _draining = true;
            }
            try
            {
                while (true)
                {
                    Action next;
                    lock (_lock)
                    {
                        if (_queue.Count == 0) break;
                        next = _queue.Dequeue();
                    }
                    // Each continuation runs as its own session call, so what it posts waits for it.
                    lock (_lock) _depth++;
                    try
                    {
                        next();
                    }
                    catch (Exception e)
                    {
                        // One failing continuation must not strand the ones queued behind it.
                        ReportException(e);
                    }
                    finally
                    {
                        lock (_lock) _depth--;
                    }
                }
            }
            finally
            {
                lock (_lock) _draining = false;
            }
        }

        /// <summary>
        /// Inside Unity a session without a context runs tool results only at the next session call or
        /// <see cref="Pump"/>: say so once. (OpenUI.Lang has no engine reference, hence reflection.)
        /// </summary>
        private static void WarnIfUnity()
        {
            if (Interlocked.Exchange(ref s_warned, 1) != 0) return;
            try
            {
                var debug = Type.GetType("UnityEngine.Debug, UnityEngine.CoreModule", false);
                var log = debug?.GetMethod("LogWarning", new[] { typeof(object) });
                log?.Invoke(null, new object[]
                {
                    "OpenUI: an OpenUISession was created without a SynchronizationContext (not on Unity's main thread?). " +
                    "Tool and query results that complete on other threads will wait for the next session call or Session.Pump(). " +
                    "Create sessions on the main thread or set SessionOptions.SynchronizationContext.",
                });
            }
            catch (Exception)
            {
                // Logging is best effort.
            }
        }

        private static void LogException(Exception error)
        {
            try
            {
                var debug = Type.GetType("UnityEngine.Debug, UnityEngine.CoreModule", false);
                var log = debug?.GetMethod("LogException", new[] { typeof(Exception) });
                if (log != null)
                {
                    log.Invoke(null, new object[] { error });
                    return;
                }
                Console.Error.WriteLine("OpenUI: " + error);
            }
            catch (Exception)
            {
                // Logging is best effort.
            }
        }

        /// <summary><c>await dispatcher.Yield()</c>: continue through <see cref="Post"/>.</summary>
        public YieldAwaitable Yield() => new YieldAwaitable(this);

        public readonly struct Scope : IDisposable
        {
            private readonly SessionDispatcher _owner;

            internal Scope(SessionDispatcher owner)
            {
                _owner = owner;
            }

            public void Dispose() => _owner?.Exit();
        }

        public readonly struct YieldAwaitable : INotifyCompletion
        {
            private readonly SessionDispatcher _owner;

            internal YieldAwaitable(SessionDispatcher owner)
            {
                _owner = owner;
            }

            public YieldAwaitable GetAwaiter() => this;
            public bool IsCompleted => false;
            public void OnCompleted(Action continuation) => _owner.Post(continuation);
            public void GetResult() { }
        }
    }

    /// <summary>Runs repeating work for <c>Query(..., refresh)</c>. Inject a manual one in tests.</summary>
    public interface ISessionScheduler
    {
        /// <summary>Calls <paramref name="tick"/> every <paramref name="interval"/>; dispose to stop.</summary>
        IDisposable Every(TimeSpan interval, Action tick);
    }

    /// <summary>A <see cref="Timer"/>-based scheduler; ticks are posted through the session's dispatcher.</summary>
    public sealed class TimerScheduler : ISessionScheduler
    {
        public static readonly TimerScheduler Instance = new TimerScheduler();

        public IDisposable Every(TimeSpan interval, Action tick)
        {
            if (interval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval));
            return new Timer(_ => tick(), null, interval, interval);
        }
    }
}
