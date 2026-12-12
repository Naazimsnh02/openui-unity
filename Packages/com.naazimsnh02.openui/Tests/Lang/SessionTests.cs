using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    /// <summary>OpenUISession behavior beyond the conformance cases (plan Phase 2 accept list).</summary>
    [TestFixture]
    public class SessionTests
    {
        private SynchronizationContext _previous;

        [SetUp]
        public void SetUp()
        {
            // Continuations run on the session's own queue: deterministic, no threads.
            _previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
        }

        [TearDown]
        public void TearDown() => SynchronizationContext.SetSynchronizationContext(_previous);

        private static Library Lib() => ConformanceRunner.FixtureLibrary();

        /// <summary>A tool whose calls the test completes by hand.</summary>
        private sealed class ManualTool
        {
            public readonly List<(OuiObject args, TaskCompletionSource<object> tcs)> Calls = new List<(OuiObject, TaskCompletionSource<object>)>();

            public Task<object> Call(OuiObject args)
            {
                var tcs = new TaskCompletionSource<object>();
                Calls.Add((args, tcs));
                return tcs.Task;
            }
        }

        private sealed class ManualScheduler : ISessionScheduler
        {
            public readonly List<(TimeSpan interval, Action tick, bool stopped)> Timers = new List<(TimeSpan, Action, bool)>();

            public IDisposable Every(TimeSpan interval, Action tick)
            {
                int index = Timers.Count;
                Timers.Add((interval, tick, false));
                return new Stop(() => Timers[index] = (interval, tick, true));
            }

            public void TickAll()
            {
                foreach (var t in Timers.ToList())
                    if (!t.stopped) t.tick();
            }

            private sealed class Stop : IDisposable
            {
                private readonly Action _a;
                public Stop(Action a) { _a = a; }
                public void Dispose() => _a();
            }
        }

        private static ElementNode Find(ElementNode root, string statementId)
        {
            ElementNode found = null;
            void Visit(object v)
            {
                if (found != null) return;
                if (v is OuiList l) { foreach (var x in l) Visit(x); return; }
                if (!(v is ElementNode n)) return;
                if (n.StatementId == statementId) { found = n; return; }
                foreach (var kv in n.Props) Visit(kv.Value);
            }
            Visit(root);
            return found;
        }

        private static Task Click(OpenUISession s, string id)
        {
            var b = Find(s.Root, id);
            Assert.That(b, Is.Not.Null, "no button " + id);
            return s.TriggerAction(b.Props["label"] as string, null, b.Props["action"]);
        }

        // ─── Mutations ───

        private const string MutationProgram =
            "$title = \"Bug\"\n" +
            "root = Stack([create, Text(newTicket.status)])\n" +
            "newTicket = Mutation(\"createTicket\", {title: $title})\n" +
            "create = Button(\"Create\", Action([@Run(newTicket), @ToAssistant(\"Created\")]))\n";

        [Test]
        public void MutationRejectsSecondRunWhileLoading()
        {
            var tool = new ManualTool();
            var s = new OpenUISession(Lib());
            s.RegisterTool("createTicket", tool.Call);
            var events = new List<ActionEvent>();
            s.ActionTriggered += events.Add;
            s.SetResponse(MutationProgram, false);
            Assert.That(FirstText(s.Root), Is.EqualTo("idle"));

            var first = Click(s, "create");
            var second = Click(s, "create");
            Assert.That(tool.Calls.Count, Is.EqualTo(1), "second run rejected while loading");
            Assert.That(second.IsCompleted, Is.True, "the rejected run stops its plan at once");
            Assert.That(events, Is.Empty);
            Assert.That(FirstText(s.Root), Is.EqualTo("loading"));

            tool.Calls[0].tcs.SetResult(new OuiObject { ["id"] = 7.0 });
            Assert.That(first.IsCompleted, Is.True);
            Assert.That(events.Count, Is.EqualTo(1));
            Assert.That(FirstText(s.Root), Is.EqualTo("success"));
            Assert.That(s.Queries.GetMutationResult("newTicket").Data, Is.InstanceOf<OuiObject>());
        }

        [Test]
        public void MutationResultsHaveOnlyTheKeysUpstreamSets()
        {
            string Keys(OpenUISession session) => string.Join(",", session.Queries.GetMutationResult("newTicket").Value.Keys);
            var tool = new ManualTool();
            var s = new OpenUISession(Lib());
            s.RegisterTool("createTicket", tool.Call);
            s.SetResponse(MutationProgram, false);
            Assert.That(Keys(s), Is.EqualTo("status"), "{status: \"idle\"}");
            Click(s, "create");
            Assert.That(Keys(s), Is.EqualTo("status"), "{status: \"loading\"}");
            tool.Calls[0].tcs.SetResult(new OuiObject { ["id"] = 7.0 });
            Assert.That(Keys(s), Is.EqualTo("status,data"), "{status: \"success\", data}");

            var failing = new OpenUISession(Lib());
            failing.RegisterTool("createTicket", _ => Task.FromException<object>(new InvalidOperationException("db down")));
            failing.SetResponse(MutationProgram, false);
            Click(failing, "create");
            Assert.That(Keys(failing), Is.EqualTo("status,error"), "{status: \"error\", error}");

            // The tool changed on re-parse: upstream resets to all three keys.
            failing.SetResponse(MutationProgram.Replace("\"createTicket\"", "\"otherTool\""), false);
            Assert.That(Keys(failing), Is.EqualTo("status,data,error"));
        }

        private static string FirstText(ElementNode root)
        {
            string text = null;
            void Visit(object v)
            {
                if (text != null) return;
                if (v is OuiList l) { foreach (var x in l) Visit(x); return; }
                if (!(v is ElementNode n)) return;
                if (n.TypeName == "Text") { text = n.Props["text"] as string; return; }
                foreach (var kv in n.Props) Visit(kv.Value);
            }
            Visit(root);
            return text;
        }

        [Test]
        public void FailedMutationStopsThePlanAndReportsToolError()
        {
            var s = new OpenUISession(Lib());
            s.RegisterTool("createTicket", _ => Task.FromException<object>(new InvalidOperationException("db down")));
            var events = new List<ActionEvent>();
            s.ActionTriggered += events.Add;
            s.SetResponse(MutationProgram, false);
            var task = Click(s, "create");
            Assert.That(task.IsCompleted && !task.IsFaulted, Is.True, "never throws into the host");
            Assert.That(events, Is.Empty, "@ToAssistant after a failed @Run does not run");
            Assert.That(FirstText(s.Root), Is.EqualTo("error"));
            var error = s.Errors.Single(e => e.Source == OpenUIErrorSources.Mutation);
            Assert.That(error.Code, Is.EqualTo("tool-error"));
            Assert.That(error.StatementId, Is.EqualTo("newTicket"));
        }

        [Test]
        public void MissingToolIsToolNotFoundAndNeverThrows()
        {
            var s = new OpenUISession(Lib());
            s.SetResponse("root = Stack([Text(t.v)])\nt = Query(\"nope\", {}, {v: \"fallback\"})\n", false);
            Assert.That(FirstText(s.Root), Is.EqualTo("fallback"), "defaults stay visible");
            var error = s.Errors.Single(e => e.Source == OpenUIErrorSources.Query);
            Assert.That(error.Code, Is.EqualTo("tool-not-found"));
            Assert.That(error.ToolName, Is.EqualTo("nope"));
            Assert.That(s.QueryErrors.Count, Is.EqualTo(1));
        }

        [Test]
        public void QueryRefetchInAPlanNeverStopsIt()
        {
            var s = new OpenUISession(Lib());
            int calls = 0;
            s.RegisterTool("list", _ => { calls++; return Task.FromException<object>(new Exception("boom")); });
            var events = new List<ActionEvent>();
            s.ActionTriggered += events.Add;
            s.SetResponse("root = Stack([go])\nt = Query(\"list\", {}, {})\ngo = Button(\"Go\", Action([@Run(t), @ToAssistant(\"after\")]))\n", false);
            Assert.That(calls, Is.EqualTo(1));
            Click(s, "go");
            Assert.That(calls, Is.EqualTo(2));
            Assert.That(events.Select(e => e.HumanFriendlyMessage), Is.EqualTo(new[] { "after" }));
        }

        // ─── Queries ───

        private const string SearchProgram =
            "$q = \"a\"\n" +
            "root = Stack([box, Text(res.v)])\n" +
            "box = Input(\"q\", \"Search\", $q)\n" +
            "res = Query(\"search\", {q: $q}, {v: \"none\"})\n";

        [Test]
        public void QueriesWaitForCompleteThenRunAndRerunOnStateChange()
        {
            var tool = new ManualTool();
            var s = new OpenUISession(Lib());
            s.RegisterTool("search", tool.Call);
            foreach (var ch in SearchProgram) s.Append(ch.ToString());
            Assert.That(tool.Calls, Is.Empty, "no query while streaming");
            Assert.That(FirstText(s.Root), Is.EqualTo("none"), "defaults while streaming");
            s.Complete();
            Assert.That(tool.Calls.Count, Is.EqualTo(1));
            Assert.That(s.IsQueryLoading, Is.True);
            tool.Calls[0].tcs.SetResult(new OuiObject { ["v"] = "A" });
            Assert.That(s.IsQueryLoading, Is.False);
            Assert.That(FirstText(s.Root), Is.EqualTo("A"));

            s.Field("q", new StateBinding("$q"), "input", null).SetValue("b");
            Assert.That(tool.Calls.Count, Is.EqualTo(2));
            Assert.That(tool.Calls[1].args["q"], Is.EqualTo("b"));
            Assert.That(FirstText(s.Root), Is.EqualTo("A"), "previous result visible during refetch");
            Assert.That(s.Queries.GetSnapshot().Refetching, Does.Contain("res"));
        }

        [Test]
        public void StaleQueryResultIsDiscarded()
        {
            var tool = new ManualTool();
            var s = new OpenUISession(Lib());
            s.RegisterTool("search", tool.Call);
            s.SetResponse(SearchProgram, false);
            s.Store.Set("$q", "b");
            Assert.That(tool.Calls.Count, Is.EqualTo(2));
            // The newer call answers first, then the stale one.
            tool.Calls[1].tcs.SetResult(new OuiObject { ["v"] = "B" });
            Assert.That(FirstText(s.Root), Is.EqualTo("B"));
            tool.Calls[0].tcs.SetResult(new OuiObject { ["v"] = "A" });
            Assert.That(FirstText(s.Root), Is.EqualTo("B"), "stale result discarded");
            Assert.That(s.IsQueryLoading, Is.False);
        }

        [Test]
        public void DependentQueryWaitsForItsInput()
        {
            var one = new ManualTool();
            var two = new ManualTool();
            var s = new OpenUISession(Lib());
            s.RegisterTool("one", one.Call);
            s.RegisterTool("two", two.Call);
            s.SetResponse("root = Stack([Text(b.v)])\na = Query(\"one\", {}, {id: 0})\nb = Query(\"two\", {id: a.id}, {v: \"wait\"})\n", false);
            Assert.That(one.Calls.Count, Is.EqualTo(1));
            Assert.That(two.Calls, Is.Empty, "b waits for a");
            Assert.That(s.Queries.IsLoading("b"), Is.True, "waiting on a loading query counts as loading");
            one.Calls[0].tcs.SetResult(new OuiObject { ["id"] = 5.0 });
            Assert.That(two.Calls.Count, Is.EqualTo(1));
            Assert.That(two.Calls[0].args["id"], Is.EqualTo(5.0));
            two.Calls[0].tcs.SetResult(new OuiObject { ["v"] = "done" });
            Assert.That(FirstText(s.Root), Is.EqualTo("done"));
        }

        [Test]
        public void QueryCycleIsReportedAndNeverRuns()
        {
            int calls = 0;
            var s = new OpenUISession(Lib());
            s.RegisterTool("t", _ => { calls++; return Task.FromResult<object>(new OuiObject()); });
            s.SetResponse("root = Stack([Text(\"x\")])\na = Query(\"t\", {x: b.id}, {})\nb = Query(\"t\", {x: a.id}, {})\n", false);
            Assert.That(s.Errors.Any(e => e.Code == "query-cycle"), Is.True);
            Assert.That(calls, Is.EqualTo(0));
        }

        [Test]
        public void RefreshIntervalRefetchesOnTheScheduler()
        {
            var scheduler = new ManualScheduler();
            int calls = 0;
            var s = new OpenUISession(Lib(), new SessionOptions { Scheduler = scheduler });
            s.RegisterTool("tick", _ => Task.FromResult<object>(new OuiObject { ["n"] = (double)++calls }));
            s.SetResponse("root = Stack([Text(\"\" + r.n)])\nr = Query(\"tick\", {}, {n: 0}, 5)\n", false);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(scheduler.Timers.Single().interval, Is.EqualTo(TimeSpan.FromSeconds(5)));
            scheduler.TickAll();
            scheduler.TickAll();
            Assert.That(calls, Is.EqualTo(3));
            Assert.That(FirstText(s.Root), Is.EqualTo("3"));
            s.Dispose();
            Assert.That(scheduler.Timers.Single().stopped, Is.True, "dispose stops the timer");
        }

        [Test]
        public void AToolCompletedOnAWorkerThreadIsAppliedOnlyOnTheOwnerThread()
        {
            var tool = new ManualTool();
            var s = new OpenUISession(Lib());
            s.RegisterTool("search", tool.Call);
            int owner = Thread.CurrentThread.ManagedThreadId;
            var threads = new List<int>();
            s.Changed += _ => threads.Add(Thread.CurrentThread.ManagedThreadId);
            s.SetResponse(SearchProgram, false);
            threads.Clear();

            // The tool's task completes on a pool thread, as a network callback would.
            Task.Run(() => tool.Calls[0].tcs.SetResult(new OuiObject { ["v"] = "A" })).Wait();
            Assert.That(threads, Is.Empty, "nothing ran on the worker thread");
            Assert.That(FirstText(s.Root), Is.EqualTo("none"), "not applied until the owner thread pumps");
            Assert.That(s.Dispatcher.Pending, Is.GreaterThan(0));

            s.Pump();
            Assert.That(FirstText(s.Root), Is.EqualTo("A"));
            Assert.That(threads, Is.Not.Empty);
            Assert.That(threads.All(t => t == owner), Is.True, "state changed only on the owner thread");

            // A session call also applies results queued by other threads.
            s.Store.Set("$q", "b");
            Task.Run(() => tool.Calls[1].tcs.SetResult(new OuiObject { ["v"] = "B" })).Wait();
            Assert.That(FirstText(s.Root), Is.EqualTo("none").Or.EqualTo("A"));
            s.Complete();
            Assert.That(FirstText(s.Root), Is.EqualTo("B"));
            Assert.That(threads.All(t => t == owner), Is.True);
        }

        [Test]
        public void ContinuationsArePostedToTheCapturedContext()
        {
            var context = new QueueContext();
            var tool = new ManualTool();
            var s = new OpenUISession(Lib(), new SessionOptions { SynchronizationContext = context });
            s.RegisterTool("search", tool.Call);
            s.SetResponse(SearchProgram, false);
            tool.Calls[0].tcs.SetResult(new OuiObject { ["v"] = "A" });
            Assert.That(FirstText(s.Root), Is.EqualTo("none"), "not applied until the context runs it");
            context.RunAll();
            Assert.That(FirstText(s.Root), Is.EqualTo("A"));
        }

        private sealed class QueueContext : SynchronizationContext
        {
            private readonly Queue<(SendOrPostCallback, object)> _queue = new Queue<(SendOrPostCallback, object)>();
            public override void Post(SendOrPostCallback d, object state) => _queue.Enqueue((d, state));
            public void RunAll()
            {
                while (_queue.Count > 0)
                {
                    var (d, state) = _queue.Dequeue();
                    d(state);
                }
            }
        }

        // ─── State ───

        [Test]
        public void DefaultsNeverOverwriteUserValuesAcrossReparse()
        {
            var s = new OpenUISession(Lib());
            s.Append("$n = 1");
            Assert.That(s.Store.Get("$n"), Is.EqualTo(1.0));
            s.Append("2\nroot = Stack([Text(\"\" + $n)])\n");
            Assert.That(s.Store.Get("$n"), Is.EqualTo(12.0), "a default from a truncated statement is replaced");
            s.Complete();
            s.Store.Set("$n", 99.0);
            s.SetResponse("$n = 5\n$m = 2\nroot = Stack([Text(\"\" + $n)])\n", false);
            Assert.That(s.Store.Get("$n"), Is.EqualTo(99.0), "user value kept");
            Assert.That(s.Store.Get("$m"), Is.EqualTo(2.0), "new default applied");
            s.SetResponse("root = Stack([Text(\"x\")])\n", false);
            Assert.That(s.Store.Has("$m"), Is.True, "keys are never deleted");
        }

        [Test]
        public void DefaultsNeverOverwriteUserValuesAcrossEditPatch()
        {
            var s = new OpenUISession(Lib());
            s.SetResponse("$name = \"a\"\nroot = Stack([box])\nbox = Input(\"name\", \"Name\", $name)\n", false);
            s.Field("name", new StateBinding("$name"), "input", null).SetValue("typed");
            s.ApplyEditPatch("$name = \"b\"\nroot = Stack([box, Text($name)])\n");
            Assert.That(s.Store.Get("$name"), Is.EqualTo("typed"));
            Assert.That(FirstText(s.Root), Is.EqualTo("typed"));
            Assert.That(s.Program, Does.Contain("Text($name)"));
            Assert.That(s.Program, Does.Contain("box = Input"));
        }

        [Test]
        public void PersistedStateAppliesOverDefaults()
        {
            var persisted = new OuiObject
            {
                ["$n"] = 42.0,
                ["contact"] = new OuiObject { ["email"] = new OuiObject { ["value"] = "x@y.z", ["componentType"] = "input" } },
            };
            var s = new OpenUISession(Lib(), new SessionOptions { PersistedState = persisted });
            var changes = 0;
            s.StateChanged += _ => changes++;
            s.SetResponse("$n = 1\nroot = Stack([Form(\"contact\", [email])])\nemail = Input(\"email\", \"Email\")\n", false);
            Assert.That(s.Store.Get("$n"), Is.EqualTo(42.0));
            Assert.That(s.GetFieldValue("contact", "email"), Is.EqualTo("x@y.z"));
            Assert.That(changes, Is.EqualTo(0), "restored state and defaults are not user changes");
            s.SetFieldValue("contact", "input", "email", "new@y.z");
            Assert.That(changes, Is.EqualTo(1));
        }

        [Test]
        public void ActionsAreIgnoredWhileStreaming()
        {
            var s = new OpenUISession(Lib());
            var events = new List<ActionEvent>();
            s.ActionTriggered += events.Add;
            s.Append("root = Stack([b])\nb = Button(\"Hi\")\n");
            Assert.That(s.IsStreaming, Is.True);
            s.TriggerAction("Hi", null, null);
            Assert.That(events, Is.Empty);
            s.Complete();
            s.TriggerAction("Hi", null, null);
            Assert.That(events.Single().Type, Is.EqualTo(BuiltinActionType.ContinueConversation));
            Assert.That(events.Single().HumanFriendlyMessage, Is.EqualTo("Hi"), "a button without an action sends its label");
        }

        [Test]
        public void ChangeKindsTellTreeFromStateFromQuery()
        {
            var tool = new ManualTool();
            var s = new OpenUISession(Lib());
            s.RegisterTool("search", tool.Call);
            var kinds = new List<SessionChangeKind>();
            s.Changed += kinds.Add;
            s.SetResponse(SearchProgram, false);
            Assert.That(kinds.Any(k => (k & SessionChangeKind.Tree) != 0), Is.True);
            kinds.Clear();
            tool.Calls[0].tcs.SetResult(new OuiObject { ["v"] = "A" });
            Assert.That(kinds.All(k => k == SessionChangeKind.Query), Is.True, string.Join(",", kinds));
            Assert.That(kinds, Is.Not.Empty);
            kinds.Clear();
            s.Store.Set("$q", "z");
            Assert.That(kinds[0] & SessionChangeKind.State, Is.EqualTo(SessionChangeKind.State));
        }

        [Test]
        public void ErrorsAreNeverReEmittedUnchanged()
        {
            var s = new OpenUISession(Lib());
            var reports = new List<IReadOnlyList<OpenUIError>>();
            s.ErrorsChanged += reports.Add;
            s.SetResponse("root = Stack([Text(t.v), box])\nbox = Input(\"q\", \"Q\", $q)\nt = Query(\"missing\", {}, {v: \"x\"})\n", false);
            Assert.That(reports.Count, Is.EqualTo(1));
            s.Store.Set("$q", "a");
            s.Store.Set("$q", "b");
            s.SetResponse("root = Stack([Text(t.v), box])\nbox = Input(\"q\", \"Q\", $q)\nt = Query(\"missing\", {}, {v: \"x\"})\n", false);
            Assert.That(reports.Count, Is.EqualTo(1), "same list, no new report");
            s.Append("\n");
            Assert.That(reports.Count, Is.EqualTo(2), "streaming clears the list once");
            Assert.That(reports[1], Is.Empty);
            s.Append(" ");
            Assert.That(reports.Count, Is.EqualTo(2));
        }

        [Test]
        public void ParseFailureIsReported()
        {
            var s = new OpenUISession(Lib());
            s.SetResponse("this is not a program", false);
            Assert.That(s.Errors.Select(e => e.Code), Does.Contain("parse-failed"));
            s.Reset();
            Assert.That(s.Errors, Is.Empty);
            Assert.That(s.Root, Is.Null);
        }

        // ─── Forms ───

        [Test]
        public void FormFieldsAreStoredPerFormWithComponentType()
        {
            var s = new OpenUISession(Lib());
            s.SetResponse("root = Stack([Form(\"contact\", [email]), note])\nemail = Input(\"email\", \"Email\")\nnote = Input(\"note\", \"Note\")\n", false);
            s.Field("email", null, "input", "contact").SetValue("a@b.co");
            s.Field("note", null, "input", null).SetValue("rush");
            Assert.That(Json.Stringify(s.Store.Get("contact")), Is.EqualTo("{\"email\":{\"value\":\"a@b.co\",\"componentType\":\"input\"}}"));
            Assert.That(s.GetFieldValue(null, "note"), Is.EqualTo("rush"));
            Assert.That(s.GetFormState("contact").Keys, Is.EqualTo(new[] { "contact" }));
            Assert.That(s.GetFormState(null).ContainsKey("note"), Is.True, "no form: the whole store");
        }

        [Test]
        public void PrimaryButtonValidatesItsFormFirst()
        {
            var s = new OpenUISession(Lib());
            s.SetResponse("root = Stack([Form(\"f\", [email, send])])\nemail = Input(\"email\", \"Email\", null, {required: true, email: true})\nsend = Button(\"Send\", @ToAssistant(\"Send\"))\n", false);
            var v = s.GetFormValidator("f");
            var rules = RuleValidation.ParseStructuredRules(Find(s.Root, "email").Props["rules"]);
            v.RegisterField("email", rules, () => s.GetFieldValue("f", "email"));
            var plan = Find(s.Root, "send").Props["action"];
            Assert.That(s.ValidateBeforeAction("f", plan), Is.False);
            Assert.That(v.GetFieldError("email"), Is.Not.Null);
            s.SetFieldValue("f", "input", "email", "not-an-email");
            Assert.That(s.ValidateBeforeAction("f", plan), Is.False);
            s.SetFieldValue("f", "input", "email", "a@b.co");
            Assert.That(s.ValidateBeforeAction("f", plan), Is.True);
            Assert.That(v.GetFieldError("email"), Is.Null);
        }

        [Test]
        public void FormStateIsReadWhenTheStepRuns()
        {
            var s = new OpenUISession(Lib());
            var events = new List<ActionEvent>();
            s.ActionTriggered += events.Add;
            s.SetResponse("$note = \"old\"\nroot = Stack([send])\nsend = Button(\"Send\", Action([@ToAssistant(\"before\"), @Set($note, \"new\"), @ToAssistant(\"after\")]))\n", false);
            Click(s, "send");
            Assert.That(events[0].FormState["$note"], Is.EqualTo("old"));
            Assert.That(events[1].FormState["$note"], Is.EqualTo("new"));
        }

        [Test]
        public void FramedMessageRendersItsContent()
        {
            var s = new OpenUISession(Lib());
            var raw = MessageProtocol.Build("root = Stack([Text(\"hi\")])", new OuiObject { ["$x"] = 1.0 }, null, true);
            s.SetResponse(raw, false);
            Assert.That(FirstText(s.Root), Is.EqualTo("hi"));
            Assert.That(s.MessageContext, Is.InstanceOf<OuiObject>());
            Assert.That(s.Errors, Is.Empty);
        }

        // ─── Exceptions in async work ───

        [Test]
        public void AnExceptionAfterAFetchCompletesIsReportedAsARuntimeError()
        {
            var tool = new ManualTool();
            var s = new OpenUISession(Lib());
            s.RegisterTool("search", tool.Call);
            s.SetResponse(SearchProgram, false);
            Assert.That(s.Errors, Is.Empty);

            // A query listener that throws when the result is applied (after the fetch's Yield).
            bool armed = true;
            using (s.Queries.Subscribe(() =>
                   {
                       if (!armed) return;
                       armed = false;
                       throw new InvalidOperationException("listener boom");
                   }))
            {
                tool.Calls[0].tcs.SetResult(new OuiObject { ["v"] = "A" });
            }

            var runtime = s.Errors.Where(e => e.Source == OpenUIErrorSources.Runtime).ToList();
            Assert.That(runtime.Count, Is.EqualTo(1), "the exception is not lost with the discarded fetch task");
            Assert.That(runtime[0].Code, Is.EqualTo("runtime-error"));
            Assert.That(runtime[0].Message, Does.Contain("listener boom").And.Contain("res"));
            Assert.That(FirstText(s.Root), Is.EqualTo("A"), "the result was still applied");

            // The next answer starts clean.
            s.SetResponse("root = Stack([Text(\"x\")])\n", false);
            Assert.That(s.Errors.Where(e => e.Source == OpenUIErrorSources.Runtime), Is.Empty);
        }

        [Test]
        public void DrainKeepsGoingWhenAContinuationThrows()
        {
            var d = new SessionDispatcher(null);
            var errors = new List<Exception>();
            d.UnhandledException += errors.Add;
            var ran = new List<int>();
            using (d.Enter())
            {
                d.Post(() => ran.Add(1));
                d.Post(() => throw new InvalidOperationException("boom"));
                d.Post(() => ran.Add(3));
            }
            Assert.That(ran, Is.EqualTo(new[] { 1, 3 }), "the continuation after the failing one still ran");
            Assert.That(errors.Count, Is.EqualTo(1));
            Assert.That(errors[0].Message, Is.EqualTo("boom"));
            Assert.That(d.Pending, Is.EqualTo(0));
        }

        [Test]
        public void AThrowingContinuationIsReportedAsASessionRuntimeError()
        {
            var s = new OpenUISession(Lib());
            s.SetResponse(SearchProgram, false);
            bool after = false;
            using (s.Dispatcher.Enter())
            {
                s.Dispatcher.Post(() => throw new InvalidOperationException("continuation boom"));
                s.Dispatcher.Post(() => after = true);
            }
            Assert.That(after, Is.True);
            Assert.That(s.Errors.Any(e => e.Source == OpenUIErrorSources.Runtime && e.Message.Contains("continuation boom")), Is.True);
        }
    }
}
