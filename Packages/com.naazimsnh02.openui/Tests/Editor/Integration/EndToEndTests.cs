using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Components.Forms;
using OpenUI.Lang;
using OpenUI.Net;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Integration
{
    /// <summary>
    /// The whole pipeline, as a host runs it: recorded model answers replayed through
    /// <see cref="OpenUIView.Play(IChunkSource)"/>, the real <see cref="OpenUISession"/>, the standard
    /// library and registry, and user input through the actual UI elements.
    /// </summary>
    public class EndToEndTests
    {
        private EditorWindow _window;
        private SynchronizationContext _previousContext;
        private ManualSynchronizationContext _sync;

        [SetUp]
        public void SetUp()
        {
            ErrorBoundary.LogExceptions = false;
            // Every continuation (tool results, awaited mutations) runs when the test says so.
            _previousContext = SynchronizationContext.Current;
            _sync = new ManualSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(_sync);
        }

        [TearDown]
        public void TearDown()
        {
            SynchronizationContext.SetSynchronizationContext(_previousContext);
            ErrorBoundary.LogExceptions = true;
            if (_window != null) _window.Close();
            _window = null;
        }

        /// <summary>Puts the view in an editor panel: typing raises change events only there.</summary>
        private void Attach(OpenUIView view)
        {
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.Show();
            _window.rootVisualElement.Add(view);
        }

        /// <summary>Runs posted continuations and redraws until nothing is left to do.</summary>
        private void Pump(OpenUIView view)
        {
            for (int i = 0; i < 10; i++)
            {
                int ran = _sync.RunAll();
                Programs.Settle(view);
                if (ran == 0 && _sync.Pending == 0) return;
            }
        }

        // ─── Recordings ─────────────────────────────────────────────────────────────────────────

        public static IEnumerable<string> Recordings() =>
            new[] { "signup-form", "laptop-compare", "revenue-dashboard", "tokyo-trip" };

        private static string RecordingPath(string name) => Path.Combine(Programs.TestsData(), "recordings", name + ".sse.jsonl");

        /// <summary>
        /// Hands the view one recorded chunk at a time and flushes before the next, like one network
        /// event per frame, checking for render errors on the way.
        /// </summary>
        private sealed class FramePacedSource : IChunkSource, IDisposable
        {
            private readonly IChunkSource _inner;
            private readonly OpenUIView _view;
            public int Chunks;
            public readonly List<string> RenderErrors = new List<string>();
            public int MaxMounts;

            public FramePacedSource(IChunkSource inner, OpenUIView view)
            {
                _inner = inner;
                _view = view;
            }

            public async Task<string> NextAsync(CancellationToken ct)
            {
                if (Chunks > 0)
                {
                    _view.Flush();
                    foreach (var e in _view.Tree.RenderErrors) RenderErrors.Add("chunk " + Chunks + ": " + e.Component + " " + e.Message);
                    MaxMounts = Math.Max(MaxMounts, _view.Tree.MountCount);
                }
                var chunk = await _inner.NextAsync(ct);
                if (chunk != null) Chunks++;
                return chunk;
            }

            public void Dispose() => (_inner as IDisposable)?.Dispose();
        }

        /// <summary>Plays a recording at full speed (no delays) through <see cref="OpenUIView.Play(IChunkSource)"/>.</summary>
        private FramePacedSource PlayRecording(OpenUIView view, string name)
        {
            var source = new FramePacedSource(new SseRecordingStream(File.ReadAllText(RecordingPath(name), Encoding.UTF8), float.PositiveInfinity), view);
            var task = view.Play(source);
            Assert.That(task.IsCompleted, Is.True, "a zero-delay replay completes synchronously");
            task.GetAwaiter().GetResult();
            Pump(view);
            return source;
        }

        [TestCaseSource(nameof(Recordings))]
        public void RecordingStreamsToTheSameUiAsTheWholeAnswer(string name)
        {
            var streamed = Programs.View(sync: _sync);
            var source = PlayRecording(streamed, name);

            Assert.That(source.Chunks, Is.GreaterThan(3), "the recording arrived in several chunks");
            Assert.That(source.RenderErrors, Is.Empty, string.Join("\n", source.RenderErrors));
            Programs.AssertNoErrors(streamed, name + " streamed");
            Assert.That(streamed.IsStreaming, Is.False);
            Assert.That(streamed.Session.IsStreaming, Is.False);

            // Every component the answer declares reached the tree and the screen.
            var text = new SseRecordingStream(File.ReadAllText(RecordingPath(name), Encoding.UTF8)).FullText;
            var root = streamed.Session.Root;
            Assert.That(root, Is.Not.Null);
            var declared = Regex.Matches(text, @"^\w+ = ([A-Z]\w*)\(", RegexOptions.Multiline).Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
            Assert.That(declared, Is.Not.Empty);
            foreach (var type in declared)
                Assert.That(Programs.Count(root, type), Is.GreaterThan(0), type + " is in the evaluated tree");
            int statements = Regex.Matches(text, @"^\w+ = [A-Z]", RegexOptions.Multiline).Count;
            // Tabs and Accordion mount only the open panel.
            Assert.That(streamed.Tree.MountCount, Is.GreaterThanOrEqualTo(FollowsStream(text) ? 8 : statements / 2), "mounted elements");
            Assert.That(streamed.Tree.MountCount, Is.LessThan(statements * 20), "no runaway mounts");

            // The same answer set at once gives the same tree and, where no panel follows the
            // streaming section (Tabs, Accordion), the same visual tree.
            var batch = Programs.View(sync: _sync);
            Programs.Batch(batch, text);
            Programs.AssertNoErrors(batch, name + " batch");
            Assert.That(Signature(streamed.Session.Root), Is.EqualTo(Signature(batch.Session.Root)), "streamed tree equals batch tree");
            if (!FollowsStream(text))
            {
                Assert.That(streamed.Tree.MountCount, Is.EqualTo(batch.Tree.MountCount), "same number of mounts");
                Assert.That(Programs.Shape(streamed.Content), Is.EqualTo(Programs.Shape(batch.Content)), "same visual tree shape");
            }
        }

        /// <summary>Tabs and Accordion open the section that is streaming, so the open panel can differ from a one-shot render.</summary>
        private static bool FollowsStream(string program) => program.Contains("Tabs(") || program.Contains("Accordion(");

        /// <summary>A canonical form of an evaluated tree: types, statement ids and prop values.</summary>
        private static string Signature(object value)
        {
            var sb = new StringBuilder();
            Sign(value, sb, 0);
            return sb.ToString();
        }

        private static void Sign(object value, StringBuilder sb, int depth)
        {
            if (depth > 64) return;
            switch (value)
            {
                case ElementNode e:
                    sb.Append(e.TypeName).Append('#').Append(e.StatementId).Append('{');
                    if (e.Props != null)
                        foreach (var kv in e.Props)
                        {
                            sb.Append(kv.Key).Append(':');
                            Sign(kv.Value, sb, depth + 1);
                            sb.Append(',');
                        }
                    sb.Append('}');
                    break;
                case OuiList list:
                    sb.Append('[');
                    foreach (var item in list)
                    {
                        Sign(item, sb, depth + 1);
                        sb.Append(',');
                    }
                    sb.Append(']');
                    break;
                case OuiObject obj:
                    sb.Append('(');
                    foreach (var kv in obj)
                    {
                        sb.Append(kv.Key).Append(':');
                        Sign(kv.Value, sb, depth + 1);
                        sb.Append(',');
                    }
                    sb.Append(')');
                    break;
                case ActionPlan plan:
                    sb.Append("plan(").Append(string.Join("|", plan.Steps.Select(s => s.Type + ":" + s.Message + s.Url + s.Target + s.StatementId))).Append(')');
                    break;
                case null:
                    sb.Append("null");
                    break;
                default:
                    sb.Append(Json.Stringify(value is string || value is bool || Ecma.IsNumber(value) ? value : value.ToString()));
                    break;
            }
        }

        // ─── Signup form through the actual UI ──────────────────────────────────────────────────

        [Test]
        public void SignupFormFilledThroughTheUiSubmitsItsFormState()
        {
            var view = Programs.View(sync: _sync);
            Attach(view);
            var events = new List<ActionEvent>();
            view.ActionTriggered += events.Add;
            var source = new FramePacedSource(new SseRecordingStream(File.ReadAllText(RecordingPath("signup-form"), Encoding.UTF8), float.PositiveInfinity), view);

            // While streaming every input is disabled and clicks do nothing.
            bool sawDisabledField = false;
            var task = view.Play(new ProbeSource(source, () =>
            {
                var field = view.Query<FieldElement>().ToList().FirstOrDefault();
                if (field != null && !field.enabledSelf) sawDisabledField = true;
            }));
            Assert.That(task.IsCompleted, Is.True);
            Assert.That(sawDisabledField, Is.True, "fields are disabled while the answer streams");

            // The stream is over; defaults are applied as the completed tree draws. The host's state
            // callback does not hear about them (react-ui hydrates with shouldTriggerSaveCallback=false).
            var stateChanges = new List<OuiObject>();
            view.Session.StateChanged += stateChanges.Add;
            Pump(view);
            Programs.AssertNoErrors(view, "signup");
            Assert.That(stateChanges, Is.Empty, "defaults are not user changes");
            var plan = (OuiObject)((OuiObject)view.Session.Store.Get("signup"))["plan"];
            Assert.That(plan["value"], Is.EqualTo("free"), "OptionCards persists its default");
            Assert.That(plan["componentType"], Is.EqualTo("optioncards"));
            Assert.That(view.Session.GetFieldValue("signup", "terms"), Is.Null, "CheckBoxGroup stores nothing until toggled");

            var form = view.Q<FormElement>();
            Assert.That(form.FormName, Is.EqualTo("signup"));
            var fields = form.Fields().ToDictionary(f => f.FieldName, f => f.Component);
            Assert.That(fields.Keys, Is.EquivalentTo(new[] { "name", "email", "password", "plan", "terms" }));
            var submit = (ButtonComponent)view.Tree.Find("submitBtn");
            var cancel = (ButtonComponent)view.Tree.Find("cancelBtn");

            // Empty required fields: blocked, with a visible error under each.
            submit.Click();
            Pump(view);
            Assert.That(events, Is.Empty, "required fields are empty");
            var errors = view.Session.GetFormValidator("signup").Errors;
            Assert.That(errors.Keys, Is.EquivalentTo(new[] { "name", "email", "password", "terms" }));
            var nameControl = ControlOf(fields["name"]);
            Assert.That(nameControl.Error, Is.EqualTo("This field is required"));
            Assert.That(nameControl.MessageText, Is.EqualTo("This field is required"));
            var message = nameControl.Q(className: "oui-form-control__message");
            Assert.That(message.style.display.value, Is.EqualTo(DisplayStyle.Flex), "the error is visible");
            Assert.That(ControlOf(fields["terms"]).Error, Is.EqualTo("At least one option is required").Or.EqualTo("This field is required"));
            Assert.That(ControlOf(fields["password"]).MessageText, Is.Not.EqualTo("Use 8+ characters with a mix of letters and numbers"), "the error replaces the hint");

            // A secondary button does not validate.
            cancel.Click();
            Assert.That(events, Has.Count.EqualTo(1));
            Assert.That(events[0].HumanFriendlyMessage, Is.EqualTo("Cancel signup"));
            events.Clear();

            // Fill the form as a user does: type into the text fields, tick the box, pick a plan.
            Type(((InputComponent)fields["name"]).TextField, "Jane Doe");
            Type(((InputComponent)fields["email"]).TextField, "jane@example");
            Type(((InputComponent)fields["password"]).TextField, "hunter2hunter2");
            ((CheckBoxGroupComponent)fields["terms"]).Rows[0].Click();
            ((OptionCardsComponent)fields["plan"]).Items[1].Activate();
            Pump(view);
            Assert.That(nameControl.Error, Is.Null, "typing clears the error");
            Assert.That(stateChanges, Is.Not.Empty, "user changes reach the host");

            // One invalid value still blocks.
            submit.Click();
            Pump(view);
            Assert.That(events, Is.Empty);
            Assert.That(ControlOf(fields["email"]).Error, Is.EqualTo("Please enter a valid email"));

            Type(((InputComponent)fields["email"]).TextField, "jane@example.com");
            Pump(view);
            submit.Click();
            Pump(view);
            Assert.That(events, Has.Count.EqualTo(1));
            var e0 = events[0];
            Assert.That(e0.Type, Is.EqualTo(BuiltinActionType.ContinueConversation));
            Assert.That(e0.HumanFriendlyMessage, Is.EqualTo("Submit signup"));
            Assert.That(e0.FormName, Is.EqualTo("signup"));
            var expected = (OuiObject)Json.Parse(@"{ ""signup"": {
                ""plan"": { ""value"": ""pro"", ""componentType"": ""optioncards"" },
                ""name"": { ""value"": ""Jane Doe"", ""componentType"": ""input"" },
                ""email"": { ""value"": ""jane@example.com"", ""componentType"": ""input"" },
                ""password"": { ""value"": ""hunter2hunter2"", ""componentType"": ""input"" },
                ""terms"": { ""value"": { ""acceptTerms"": true }, ""componentType"": ""checkboxgroup"" } } }");
            Assert.That(Json.DeepEquals(e0.FormState, expected), Is.True, Json.Stringify(e0.FormState));
            Assert.That(form.Errors(), Is.Empty);
            Assert.That(nameControl.MessageText, Is.Empty);
        }

        private static FormControlElement ControlOf(FieldComponent field) => field.Root.GetFirstAncestorOfType<FormControlElement>();

        /// <summary>Sets a text field's value with change events, as typing does.</summary>
        private static void Type(TextField field, string text)
        {
            field.value = text;
        }


        /// <summary>Runs <paramref name="probe"/> before each chunk.</summary>
        private sealed class ProbeSource : IChunkSource, IDisposable
        {
            private readonly IChunkSource _inner;
            private readonly Action _probe;

            public ProbeSource(IChunkSource inner, Action probe)
            {
                _inner = inner;
                _probe = probe;
            }

            public Task<string> NextAsync(CancellationToken ct)
            {
                _probe();
                return _inner.NextAsync(ct);
            }

            public void Dispose() => (_inner as IDisposable)?.Dispose();
        }

        // ─── State, @Set and a Query with a fake tool ───────────────────────────────────────────

        private const string TicketsProgram = @"$filter = ""open""
root = Stack([title, buttons, count])
title = TextContent(""Showing "" + $filter)
buttons = Buttons([openBtn, closedBtn])
openBtn = Button(""Open"", @Set($filter, ""open""), ""secondary"")
closedBtn = Button(""Closed"", @Set($filter, ""closed""), ""secondary"")
tickets = Query(""listTickets"", {status: $filter}, {rows: []})
count = TextContent(""Count: "" + @Count(tickets.rows))
";

        private static string TextOf(OpenUIView view, string statementId)
        {
            var c = view.Tree.Find(statementId);
            Assert.That(c, Is.Not.Null, "no component for " + statementId);
            return string.Concat(c.Root.Query<TextElement>().ToList().Select(t => t.text));
        }

        /// <summary>
        /// Completes a tool call the way a network callback does: off the session's context. (With a
        /// custom context installed, .NET does not inline the awaiting continuation; it would hop
        /// to the thread pool and race the test.) The session posts the result back to its context.
        /// </summary>
        private static void Resolve(TaskCompletionSource<object> call, object result)
        {
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try { call.SetResult(result); }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }

        [Test]
        public void SetButtonsAndAQueryUpdateTheUi()
        {
            var calls = new List<OuiObject>();
            var pending = new List<TaskCompletionSource<object>>();
            var view = Programs.View(sync: _sync);
            view.RegisterTool("listTickets", args =>
            {
                calls.Add(args);
                var tcs = new TaskCompletionSource<object>();
                pending.Add(tcs);
                return tcs.Task;
            });

            Programs.Stream(view, Programs.Chunks(TicketsProgram, 13));
            Pump(view);
            Programs.AssertNoErrors(view, "tickets");
            Assert.That(TextOf(view, "title"), Does.Contain("Showing open"));
            Assert.That(TextOf(view, "count"), Does.Contain("Count: 0"), "the query's defaults show until it resolves");
            Assert.That(calls, Has.Count.EqualTo(1), "queries run once, at stream end");
            Assert.That(calls[0]["status"], Is.EqualTo("open"));
            Assert.That(view.Session.IsQueryLoading, Is.True);

            var titleLabel = view.Tree.Find("title");
            Resolve(pending[0], new OuiObject { ["rows"] = new OuiList(new object[] { 1.0, 2.0, 3.0 }) });
            Pump(view);
            Assert.That(TextOf(view, "count"), Does.Contain("Count: 3"), "the tool result reaches the UI");
            Assert.That(view.Session.IsQueryLoading, Is.False);

            // A click runs @Set: the state change re-evaluates the tree and re-runs the query.
            ((ButtonComponent)view.Tree.Find("closedBtn")).Click();
            Pump(view);
            Assert.That(TextOf(view, "title"), Does.Contain("Showing closed"));
            Assert.That(view.Tree.Find("title"), Is.SameAs(titleLabel), "updated in place");
            Assert.That(calls, Has.Count.EqualTo(2));
            Assert.That(calls[1]["status"], Is.EqualTo("closed"));
            Assert.That(TextOf(view, "count"), Does.Contain("Count: 3"), "the previous result stays visible while refetching");

            Resolve(pending[1], new OuiObject { ["rows"] = new OuiList(new object[] { 9.0 }) });
            Pump(view);
            Assert.That(TextOf(view, "count"), Does.Contain("Count: 1"));
            Programs.AssertNoErrors(view, "after refetch");
        }

        [Test]
        public void AMissingToolIsReportedLikeTheSessionDoes()
        {
            var view = Programs.View(sync: _sync);
            view.RegisterTool("other", _ => Task.FromResult<object>(null));
            Programs.Batch(view, TicketsProgram);
            Pump(view);
            var error = view.Errors.FirstOrDefault(e => e.Code == "tool-not-found");
            Assert.That(error, Is.Not.Null, string.Join("; ", view.Errors.Select(e => e.Code + " " + e.Message)));
            Assert.That(error.Message, Does.Contain("listTickets"));
            Assert.That(error.Hint, Does.Contain("other"), "lists the tools that exist");
            Assert.That(TextOf(view, "count"), Does.Contain("Count: 0"), "the UI keeps the declared defaults");
        }

        [Test]
        public void ClicksWhileStreamingAreIgnored()
        {
            var view = Programs.View(sync: _sync);
            var events = new List<ActionEvent>();
            view.ActionTriggered += events.Add;
            const string program = "root = Stack([b])\nb = Button(\"Ask\", @ToAssistant(\"Tell me more\"))\n";
            view.AppendChunk(program);
            view.Flush();
            var button = (ButtonComponent)view.Tree.Find("b");
            Assert.That(button.Button.enabledSelf, Is.False);
            button.Click();
            Assert.That(events, Is.Empty);
            view.Complete();
            Pump(view);
            Assert.That(button.Button.enabledSelf, Is.True);
            button.Click();
            Assert.That(events.Select(e => e.HumanFriendlyMessage), Is.EqualTo(new[] { "Tell me more" }));
        }

        // ─── Conformance interaction fixtures through the real components ───────────────────────

        private static string FixturesDir => FindFixtures();

        /// <summary>
        /// The conformance fixtures: the copy shipped in the package (Tests/Lang/Fixtures~/1.0, so the
        /// test also runs in an installed package), else the repository's spec/fixtures/1.0.
        /// </summary>
        private static string FindFixtures([CallerFilePath] string here = "")
        {
            var file = Path.GetFullPath(here); // .../Tests/Editor/Integration/EndToEndTests.cs
            var tests = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(file)));
            if (!string.IsNullOrEmpty(tests))
            {
                var packaged = Path.Combine(tests, "Lang", "Fixtures~", "1.0");
                if (File.Exists(Path.Combine(packaged, "library.json"))) return packaged;
            }
            for (var dir = Path.GetDirectoryName(file); !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
            {
                var spec = Path.Combine(dir, "spec", "fixtures", "1.0");
                if (File.Exists(Path.Combine(spec, "library.json"))) return spec;
            }
            return null;
        }

        public static IEnumerable<TestCaseData> InteractionCases()
        {
            var dir = FixturesDir;
            if (dir == null)
            {
                yield return new TestCaseData("").SetName("Fixture (data not found)")
                    .Ignore("Conformance fixtures not found (Tests/Lang/Fixtures~/1.0 or spec/fixtures/1.0).");
                yield break;
            }
            foreach (var group in new[] { "actions", "state" })
            {
                var groupDir = Path.Combine(dir, group);
                if (!Directory.Exists(groupDir)) continue;
                foreach (var caseDir in Directory.GetDirectories(groupDir).OrderBy(d => d))
                    if (File.Exists(Path.Combine(caseDir, "interactions.json")))
                        yield return new TestCaseData(group + "/" + Path.GetFileName(caseDir)).SetName("Fixture " + group + "/" + Path.GetFileName(caseDir));
            }
        }

        /// <summary>
        /// The fixtures' test library, with Form's <c>children</c> renamed to the standard Form's
        /// <c>buttons</c> slot (both render a list under the form name), so the real Form draws it.
        /// </summary>
        private static Library FixtureLibrary()
        {
            var spec = (OuiObject)Json.Parse(File.ReadAllText(Path.Combine(FixturesDir, "library.json")));
            var defs = (OuiObject)((OuiObject)spec["schema"])["$defs"];
            var form = (OuiObject)defs["Form"];
            var props = (OuiObject)form["properties"];
            form["properties"] = new OuiObject { ["name"] = props["name"], ["buttons"] = props["children"] };
            form["required"] = new OuiList(new object[] { "name", "buttons" });
            return Library.FromSpecJson(Json.Stringify(spec));
        }

        [TestCaseSource(nameof(InteractionCases))]
        public void InteractionFixturePassesThroughTheRealComponents(string caseName)
        {
            var caseDir = Path.Combine(FixturesDir, caseName);
            var program = File.ReadAllText(Path.Combine(caseDir, "input.oui")).Replace("\r\n", "\n");
            var spec = (OuiObject)Json.Parse(File.ReadAllText(Path.Combine(caseDir, "interactions.json")));
            var library = FixtureLibrary();
            var registry = StandardLibrary.CreateRegistry();
            foreach (Match m in Regex.Matches(program, @"\b([A-Z]\w*)\("))
                if (library.HasComponent(m.Groups[1].Value) && !registry.Contains(m.Groups[1].Value))
                    Assert.Ignore(m.Groups[1].Value + " is a fixture-only component with no standard renderer");

            var view = new OpenUIView
            {
                Library = library,
                Components = registry,
                ShowDiagnostics = false,
                AnimateEntries = false,
                SessionOptions = new SessionOptions { SynchronizationContext = _sync },
            };
            Attach(view);
            var events = new List<ActionEvent>();
            view.ActionTriggered += events.Add;

            // Tools: a "tool" interaction sets what the tool returns from then on.
            var results = new Dictionary<string, object>();
            var toolCalls = new List<OuiObject>();
            var interactions = (OuiList)spec["interactions"];
            foreach (OuiObject step in interactions)
            {
                if (!(step["tool"] is string tool)) continue;
                if (results.ContainsKey(tool)) continue;
                results[tool] = null;
                view.RegisterTool(tool, args =>
                {
                    var call = new OuiObject { ["tool"] = tool, ["args"] = args };
                    if (toolCalls.Count == 0 || !Json.DeepEquals(toolCalls[toolCalls.Count - 1], call)) toolCalls.Add(call);
                    return Task.FromResult(results[tool]);
                });
            }
            int first = 0;
            for (; first < interactions.Count && ((OuiObject)interactions[first])["tool"] is string t; first++)
                results[t] = ((OuiObject)interactions[first])["result"];

            Programs.Batch(view, program);
            Pump(view);

            for (int i = first; i < interactions.Count; i++)
            {
                var step = (OuiObject)interactions[i];
                if (step["tool"] is string tool)
                {
                    results[tool] = step["result"];
                    continue;
                }
                if (step["click"] is string clickId)
                {
                    var button = view.Tree.Find(clickId) as ButtonComponent;
                    Assert.That(button, Is.Not.Null, "no Button for " + clickId);
                    button.Click();
                }
                else if (step["type"] is OuiList typing)
                {
                    var input = view.Tree.Find((string)typing[0]) as InputComponent;
                    Assert.That(input, Is.Not.Null, "no Input for " + typing[0]);
                    Type(input.TextField, (string)typing[1]);
                }
                Pump(view);
            }

            var expected = (OuiObject)spec["expected"];
            var expectedEvents = expected["events"] as OuiList ?? new OuiList();
            Assert.That(events, Has.Count.EqualTo(expectedEvents.Count), string.Join("\n", events.Select(e => Json.Stringify(EventData(e)))));
            for (int i = 0; i < expectedEvents.Count; i++)
            {
                var want = (OuiObject)expectedEvents[i];
                var got = EventData(events[i]);
                foreach (var kv in want)
                {
                    got.TryGetValue(kv.Key, out var actual);
                    Assert.That(Json.DeepEquals(actual, kv.Value), Is.True,
                        $"event {i} {kv.Key}: expected {Json.Stringify(kv.Value)}, got {Json.Stringify(actual)}");
                }
            }
            if (expected["state"] is OuiObject state)
                foreach (var kv in state)
                    Assert.That(Json.DeepEquals(view.Session.Store.Get(kv.Key), kv.Value), Is.True,
                        $"state {kv.Key}: expected {Json.Stringify(kv.Value)}, got {Json.Stringify(view.Session.Store.Get(kv.Key))}");
            if (expected["toolCalls"] is OuiList calls)
                Assert.That(Json.DeepEquals(new OuiList(toolCalls), calls), Is.True, Json.Stringify(new OuiList(toolCalls)));
        }

        private static OuiObject EventData(ActionEvent e)
        {
            var o = new OuiObject
            {
                ["type"] = e.Type,
                ["params"] = e.Params,
                ["humanFriendlyMessage"] = e.HumanFriendlyMessage,
            };
            if (e.FormState != null) o["formState"] = e.FormState;
            if (e.FormName != null) o["formName"] = e.FormName;
            return o;
        }
    }
}
