using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Kernel
{
    /// <summary>OpenUIView.Dispose, panel-driven refresh timers and tool provider precedence.</summary>
    public class ViewLifetimeTests
    {
        private const string RefreshProgram = "root = Stack([TextContent(\"n = \" + r.n)])\nr = Query(\"tick\", {}, {n: 0}, 1)\n";

        private EditorWindow _window;

        [TearDown]
        public void TearDown()
        {
            if (_window != null) _window.Close();
            _window = null;
        }

        private sealed class ManualScheduler : ISessionScheduler
        {
            public readonly List<(Action tick, bool stopped)> Timers = new List<(Action, bool)>();

            public IDisposable Every(TimeSpan interval, Action tick)
            {
                int index = Timers.Count;
                Timers.Add((tick, false));
                return new Stop(() => Timers[index] = (tick, true));
            }

            public void TickAll()
            {
                foreach (var t in Timers.ToArray())
                    if (!t.stopped) t.tick();
            }

            private sealed class Stop : IDisposable
            {
                private readonly Action _a;
                public Stop(Action a) { _a = a; }
                public void Dispose() => _a();
            }
        }

        [Test]
        public void DisposeStopsRefreshTimersAndCancelsRunningTools()
        {
            var sync = new ManualSynchronizationContext();
            var scheduler = new ManualScheduler();
            var view = Programs.View(sync: sync);
            view.SessionOptions.Scheduler = scheduler;
            int calls = 0;
            var tokens = new List<CancellationToken>();
            view.RegisterTool("tick", (args, ct) =>
            {
                calls++;
                tokens.Add(ct);
                return new TaskCompletionSource<object>().Task; // never answers
            });

            Programs.Batch(view, RefreshProgram);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(scheduler.Timers.Count, Is.EqualTo(1));

            var session = view.Session;
            view.Dispose();
            sync.RunAll();
            Assert.That(scheduler.Timers[0].stopped, Is.True, "the refresh timer stops");
            Assert.That(tokens[0].IsCancellationRequested, Is.True, "the running tool is cancelled");
            Assert.That(view.Session, Is.Null);
            Assert.That(session.Queries.IsDisposed, Is.True);

            scheduler.TickAll();
            sync.RunAll();
            Assert.That(calls, Is.EqualTo(1), "a refresh-interval query no longer fires after Dispose");
        }

        [Test]
        public void DisposeStopsAPlayingStream()
        {
            var context = new ManualSynchronizationContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                var view = Programs.View(sync: context);
                var source = new NeverEndingSource();
                var play = view.Play(source);
                Assert.That(play.IsCompleted, Is.False);
                view.Dispose();
                for (int i = 0; i < 10 && !play.IsCompleted; i++) context.RunAll();
                Assert.That(play.Status, Is.EqualTo(TaskStatus.RanToCompletion));
                Assert.That(source.Disposed, Is.True);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        private sealed class NeverEndingSource : IChunkSource, IDisposable
        {
            public bool Disposed;

            public Task<string> NextAsync(CancellationToken ct)
            {
                var tcs = new TaskCompletionSource<string>();
                ct.Register(() => tcs.TrySetCanceled(ct));
                return tcs.Task;
            }

            public void Dispose() => Disposed = true;
        }

        [Test]
        public void TheDefaultRefreshSchedulerIsThePanel()
        {
            var view = Programs.View();
            Programs.Batch(view, "root = TextContent(\"x\")\n");
            Assert.That(view.Session.Options.Scheduler, Is.InstanceOf<PanelScheduler>());
            view.Dispose();
        }

        /// <summary>A Query refresh timer ticks while the view is in a panel and stops when it leaves it.</summary>
        [UnityTest]
        public IEnumerator RefreshRunsInThePanelAndStopsWhenDetached()
        {
            var view = new OpenUIView
            {
                Library = StandardLibrary.Create(),
                Components = StandardLibrary.CreateRegistry(),
                ShowDiagnostics = false,
                AnimateEntries = false,
            };
            int calls = 0;
            view.RegisterTool("tick", _ => Task.FromResult<object>(new OuiObject { ["n"] = (double)++calls }));
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.Show();
            _window.rootVisualElement.Add(view);
            Programs.Batch(view, RefreshProgram);
            Assert.That(calls, Is.EqualTo(1));

            var until = EditorApplication.timeSinceStartup + 6;
            while (calls < 3 && EditorApplication.timeSinceStartup < until)
            {
                _window.Repaint();
                yield return null;
            }
            Assert.That(calls, Is.GreaterThanOrEqualTo(3), "the 1 s refresh ran while attached");

            view.RemoveFromHierarchy();
            int detached = calls;
            until = EditorApplication.timeSinceStartup + 2.5;
            while (EditorApplication.timeSinceStartup < until)
            {
                _window.Repaint();
                yield return null;
            }
            Assert.That(calls, Is.EqualTo(detached), "no refresh while the view is out of the panel");
            view.Dispose();
        }

        [Test]
        public void SessionOptionsToolsDoNotReplaceAnExplicitToolProvider()
        {
            var explicitTools = new FunctionToolProvider().Register("t", _ => Task.FromResult<object>(new OuiObject { ["v"] = "explicit" }));
            var optionTools = new FunctionToolProvider().Register("t", _ => Task.FromResult<object>(new OuiObject { ["v"] = "options" }));
            var sync = new ManualSynchronizationContext();
            var view = Programs.View(sync: sync);
            view.ToolProvider = explicitTools;
            view.SessionOptions.Tools = optionTools;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("ToolProvider"));
            Programs.Batch(view, "root = TextContent(q.v)\nq = Query(\"t\", {}, {v: \"none\"})\n");
            for (int i = 0; i < 5; i++)
            {
                sync.RunAll();
                Programs.Settle(view);
            }
            Assert.That(view.ToolProvider, Is.SameAs(explicitTools));
            Assert.That(string.Concat(view.Content.Query<TextElement>().ToList().ConvertAll(t => t.text)), Does.Contain("explicit"));
            view.Dispose();
        }

        [Test]
        public void ToolProviderConflictWarnsOncePerView()
        {
            var view = Programs.View(sync: new ManualSynchronizationContext());
            view.ToolProvider = new FunctionToolProvider();
            view.SessionOptions.Tools = new FunctionToolProvider();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("ToolProvider"));
            Programs.Batch(view, "root = TextContent(\"a\")\n");
            // Each Dispose drops the session; the next answer builds a new one from the same options.
            for (int i = 0; i < 3; i++)
            {
                view.Dispose();
                Programs.Batch(view, "root = TextContent(\"b\")\n");
            }
            LogAssert.NoUnexpectedReceived();
            view.Dispose();
        }
    }
}
