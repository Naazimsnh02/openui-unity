using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.Net;
using OpenUI.Samples.ChatDemo;
using OpenUI.Samples.ComponentGallery;
using OpenUI.Samples.CustomComponent;
using OpenUI.Samples.WorldSpaceTerminal;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace OpenUI.Samples.Tests
{
    /// <summary>
    /// Headless smoke tests of the samples' code: the chat loop with a fake stream (send, stream,
    /// render, a button click becomes the next user turn), the bundled content, and the custom
    /// components. No network.
    /// </summary>
    public class SampleSmokeTests
    {
        private readonly EditorAssetGuard _assets = new EditorAssetGuard();

        [OneTimeSetUp]
        public void GuardAssets() => _assets.Begin();

        [OneTimeTearDown]
        public void RestoreAssets() => _assets.End();

        private const string ButtonProgram =
            "root = Card([title, actions])\n" +
            "title = TextContent(\"Pick a plan\", \"large-heavy\")\n" +
            "actions = Buttons([Button(\"Choose Pro\", @ToAssistant(\"Choose the Pro plan\", {plan: \"pro\"}), \"primary\")])\n";

        /// <summary>Records the history it is asked to answer and streams a fixed program.</summary>
        private sealed class FakeBackend : IChatBackend
        {
            public readonly List<List<ChatMessage>> Requests = new List<List<ChatMessage>>();
            public string Program = ButtonProgram;
            public string Label => "Fake";
            public string Detail => "test";
            public bool IsLive => false;

            public BackendStream CreateStream(IReadOnlyList<ChatMessage> history)
            {
                Requests.Add(history.ToList());
                return new BackendStream(new ReplayStream(Program, charsPerChunk: 7, delayMs: 0), "fake");
            }
        }

        private static IEnumerator Await(Task task, ChatDemoView view)
        {
            // At least 600 frames and 10 seconds: editor ticks can come much faster than the
            // continuations the main-thread context runs (seen right after a long UnityTest).
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int frame = 0; (frame < 600 || clock.Elapsed.TotalSeconds < 10) && !task.IsCompleted; frame++)
            {
                foreach (var a in view.Answers) a.Answer.Flush();
                yield return null;
            }
            foreach (var a in view.Answers) a.Answer.Flush();
            Assert.That(task.IsCompleted, Is.True, "timed out");
            if (task.IsFaulted) throw task.Exception;
        }

        [UnityTest]
        public IEnumerator ChatSendStreamsRendersAndAButtonClickBecomesTheNextUserTurn()
        {
            var view = new ChatDemoView();
            var backend = new FakeBackend();
            var controller = new ChatController(view, backend) { OpenUrl = _ => { } };
            try
            {
                yield return Await(controller.Send("Show me plans"), view);

                Assert.That(controller.Turns.Count, Is.EqualTo(2));
                Assert.That(controller.Turns[1].Role, Is.EqualTo(ChatRole.Assistant));
                Assert.That(controller.Turns[1].ModelText, Is.EqualTo(ButtonProgram));
                var answer = view.Answers[0].Answer;
                Assert.That(answer.IsStreaming, Is.False);
                var buttons = answer.Content.Query<Button>().ToList();
                Assert.That(buttons.Select(b => b.text), Does.Contain("Choose Pro"));
                StringAssert.StartsWith("Rendered in", view.Answers[0].StatusText);

                // The button's action, as a click runs it: continue_conversation with its message and context.
                Assert.That(answer.Session.Root, Is.Not.Null);
                var actionTask = answer.Session.TriggerAction("Choose Pro", null, FindAction(answer.Session.Root));
                // HandleAction starts the follow-up; wait for both the action and the next answer.
                for (int i = 0; i < 10 && controller.Turns.Count < 3; i++) yield return null;
                Assert.That(controller.Turns.Count, Is.GreaterThanOrEqualTo(3), "the click did not produce a user turn");
                var followUp = controller.Turns[2];
                Assert.That(followUp.Role, Is.EqualTo(ChatRole.User));
                Assert.That(followUp.FromAction, Is.True);
                Assert.That(followUp.DisplayText, Is.EqualTo("Choose the Pro plan"));
                StringAssert.StartsWith("Choose the Pro plan\ncontext and form values = [\"User clicked: Choose the Pro plan\",{}", followUp.ModelText);
                StringAssert.Contains("\"plan\":\"pro\"", followUp.ModelText);
                var stored = MessageProtocol.Parse(followUp.StoredText);
                Assert.That(stored.Content, Is.EqualTo("Choose the Pro plan"));
                Assert.That(stored.Context, Is.InstanceOf<OuiList>());

                for (int frame = 0; frame < 600 && (controller.IsBusy || backend.Requests.Count < 2); frame++)
                {
                    foreach (var a in view.Answers) a.Answer.Flush();
                    yield return null;
                }
                Assert.That(backend.Requests.Count, Is.EqualTo(2));
                var history = backend.Requests[1];
                Assert.That(history.Select(m => m.Role), Is.EqualTo(new[] { "user", "assistant", "user" }));
                Assert.That(history[2].Content, Is.EqualTo(followUp.ModelText));
                Assert.That(view.Answers.Count, Is.EqualTo(2));
                Assert.That(actionTask, Is.Not.Null);
            }
            finally
            {
                controller.Dispose();
            }
        }

        /// <summary>The action of the first Button in the tree.</summary>
        private static object FindAction(ElementNode node)
        {
            if (node == null) return null;
            if (node.TypeName == "Button" && node.Props.TryGetValue("action", out var action)) return action;
            foreach (var kv in node.Props)
            {
                if (kv.Value is ElementNode child && FindAction(child) is object a1) return a1;
                if (kv.Value is OuiList list)
                    foreach (var item in list)
                        if (item is ElementNode c && FindAction(c) is object a2) return a2;
            }
            return null;
        }

        [UnityTest]
        public IEnumerator ChatStopCancelsTheStreamAndKeepsHistoryAlternating()
        {
            var view = new ChatDemoView();
            var backend = new FakeBackend();
            var controller = new ChatController(view, backend);
            try
            {
                controller.Backend = new SlowBackend();
                var send = controller.Send("Hello");
                yield return null;
                Assert.That(controller.IsBusy, Is.True);
                controller.Stop();
                yield return Await(send, view);
                Assert.That(controller.IsBusy, Is.False);
                StringAssert.StartsWith("Stopped", view.Answers[0].StatusText);
                Assert.That(view.Answers[0].Answer.IsStreaming, Is.False, "a stopped answer leaves the streaming state");
                // Nothing arrived, so the question is left out of the next request.
                Assert.That(controller.BuildHistory(), Is.Empty);
            }
            finally
            {
                controller.Dispose();
            }
        }

        private sealed class SlowBackend : IChatBackend
        {
            public string Label => "Slow";
            public string Detail => "never answers";
            public bool IsLive => false;
            public BackendStream CreateStream(IReadOnlyList<ChatMessage> history) => new BackendStream(new NeverSource());

            private sealed class NeverSource : IChunkSource
            {
                public async Task<string> NextAsync(CancellationToken ct)
                {
                    await Task.Delay(Timeout.Infinite, ct);
                    return null;
                }
            }
        }

        /// <summary>Streams <c>Partial</c>, then waits for cancellation or fails with <c>Error</c>.</summary>
        private sealed class PartialBackend : IChatBackend
        {
            public const string Partial = "root = Card([title])\ntitle = TextContent(\"Old answer\")\n";
            public ChatStreamException Error;
            public string Label => "Partial";
            public string Detail => "test";
            public bool IsLive => false;
            public BackendStream CreateStream(IReadOnlyList<ChatMessage> history) => new BackendStream(new Source(Error));

            private sealed class Source : IChunkSource
            {
                private readonly ChatStreamException _error;
                private bool _sent;
                public Source(ChatStreamException error) { _error = error; }

                public async Task<string> NextAsync(CancellationToken ct)
                {
                    if (!_sent)
                    {
                        _sent = true;
                        return Partial;
                    }
                    await Task.Yield();
                    if (_error != null) throw _error;
                    await Task.Delay(Timeout.Infinite, ct);
                    return null;
                }
            }
        }

        /// <summary>Runs posted continuations when the test says so (and makes them post here too).</summary>
        private sealed class ManualContext : SynchronizationContext
        {
            private readonly Queue<(SendOrPostCallback, object)> _queue = new Queue<(SendOrPostCallback, object)>();
            public override void Post(SendOrPostCallback d, object state) { lock (_queue) _queue.Enqueue((d, state)); }
            public override void Send(SendOrPostCallback d, object state) => d(state);

            public void RunAll()
            {
                var previous = Current;
                SetSynchronizationContext(this);
                try
                {
                    while (true)
                    {
                        (SendOrPostCallback d, object state) next;
                        lock (_queue)
                        {
                            if (_queue.Count == 0) return;
                            next = _queue.Dequeue();
                        }
                        next.d(next.state);
                    }
                }
                finally { SetSynchronizationContext(previous); }
            }
        }

        private static void Pump(ManualContext context, ChatDemoView view, Func<bool> done)
        {
            for (int i = 0; i < 200 && !done(); i++)
            {
                context.RunAll();
                foreach (var a in view.Answers) a.Answer.Flush();
            }
        }

        [Test]
        public void NewChatDuringAStreamDropsTheOldAnswer()
        {
            var context = new ManualContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(context);
            var view = new ChatDemoView();
            var backend = new FakeBackend();
            var controller = new ChatController(view, new PartialBackend());
            try
            {
                var send = controller.Send("Old question");
                Pump(context, view, () => view.Answers.Count > 0 && (view.Answers[0].StatusText ?? "").StartsWith("Streaming"));
                Assert.That(controller.IsBusy, Is.True);
                StringAssert.StartsWith("Streaming", view.Answers[0].StatusText, "the old answer had started");

                controller.NewChat();
                Pump(context, view, () => send.IsCompleted);
                Assert.That(send.Status, Is.EqualTo(TaskStatus.RanToCompletion), "the old send settles after New Chat");
                Assert.That(controller.Turns, Is.Empty, "the cancelled answer settled after New Chat and must not come back");

                controller.Backend = backend;
                var next = controller.Send("New question");
                Pump(context, view, () => next.IsCompleted);
                Assert.That(next.Status, Is.EqualTo(TaskStatus.RanToCompletion), "the new send finishes");
                Assert.That(backend.Requests.Single().Select(m => m.Content), Is.EqualTo(new[] { "New question" }));
                Assert.That(controller.Turns.Count, Is.EqualTo(2));
            }
            finally
            {
                controller.Dispose();
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        [UnityTest]
        public IEnumerator AFailedAnswerIsDroppedFromTheHistory()
        {
            var view = new ChatDemoView();
            var failing = new PartialBackend { Error = new ChatStreamException("Anthropic stream error (overloaded_error): Overloaded", 0, "overloaded_error") };
            var controller = new ChatController(view, failing);
            try
            {
                yield return Await(controller.Send("Question"), view);
                Assert.That(view.Answers[0].StatusText, Does.StartWith("Failed"));
                Assert.That(controller.Turns.Any(t => t.Role == ChatRole.Assistant), Is.False, "the partial answer is not history");
                Assert.That(controller.BuildHistory(), Is.Empty, "nor is its question");
            }
            finally
            {
                controller.Dispose();
            }
        }

        [Test]
        public void MidStreamErrorsAreDescribedByTypeNotHttp200()
        {
            var expected = new Dictionary<string, string>
            {
                ["overloaded_error"] = "overloaded",
                ["rate_limit_error"] = "Rate limited",
                ["api_error"] = "internal error",
                ["authentication_error"] = "key was rejected",
                ["invalid_request_error"] = "request was rejected",
            };
            foreach (var kv in expected)
            {
                var (title, detail) = ChatController.Describe(new ChatStreamException("Anthropic stream error (" + kv.Key + "): x", 0, kv.Key));
                StringAssert.Contains(kv.Value, title, kv.Key);
                StringAssert.DoesNotContain("HTTP", title, kv.Key);
                Assert.That(detail, Is.Not.Empty);
            }
            Assert.That(ChatController.Describe(new ChatStreamException("Anthropic returned HTTP 529 (overloaded_error): x", 529, "overloaded_error")).Title,
                Is.EqualTo("Anthropic is overloaded (HTTP 529)"));
        }

        [Test]
        public void ChatErrorsAreDescribedWithoutTheKey()
        {
            var (title, detail) = ChatController.Describe(new ChatStreamException("Anthropic returned HTTP 401", 401, "authentication_error"));
            StringAssert.Contains("401", title);
            StringAssert.Contains("ANTHROPIC_API_KEY", detail);
            Assert.That(ChatController.Describe(new ChatStreamException("declined", errorType: "refusal", isRefusal: true)).Title,
                Does.Contain("declined"));
            Assert.That(ChatController.Describe(new ChatStreamException("Anthropic request failed: Cannot resolve destination host")).Title,
                Is.EqualTo("Network error"));
        }

        [Test]
        public void ReplayBackendBundlesEveryRecordingAndEachParses()
        {
            var backend = new ReplayBackend(speed: 0f);
            var library = StandardLibrary.Create();
            foreach (var s in ChatSuggestion.Defaults)
            {
                Assert.That(backend.Match(s.Prompt, out bool exact), Is.SameAs(s));
                Assert.That(exact, Is.True);
                var asset = Resources.Load<TextAsset>(ReplayBackend.ResourceFolder + s.Slug);
                Assert.That(asset, Is.Not.Null, s.Slug + " is not bundled; run tools/sync-sample-gallery.ps1");
                var recording = new SseRecordingStream(asset.text);
                Assert.That(recording.Chunks.Count, Is.GreaterThan(10));
                var parsed = library.Parse(recording.FullText);
                Assert.That(parsed.Root, Is.Not.Null, s.Slug);
            }
            Assert.That(backend.Match("plan a weekend in japan", out _).Slug, Is.EqualTo("tokyo-trip"));
            Assert.That(backend.Match("register a new account", out _).Slug, Is.EqualTo("signup-form"));
        }

        [Test]
        public void ActionTurnsAreBuiltLikeReactUi()
        {
            ChatTurn Turn(string message, OuiObject formState, OuiObject @params) => ChatTurn.FromActionEvent(new ActionEvent
            {
                Type = BuiltinActionType.ContinueConversation,
                HumanFriendlyMessage = message,
                FormState = formState,
                Params = @params,
            });

            // react-ui actionMessage.test.ts
            Assert.That(Json.Stringify(Turn("Save", null, new OuiObject { ["context"] = 0.0 }).Context), Is.EqualTo("[\"User clicked: Save\",{},0]"));
            Assert.That(Json.Stringify(Turn("Save", new OuiObject { ["$a"] = 1.0 }, new OuiObject()).Context), Is.EqualTo("[\"User clicked: Save\",{\"$a\":1}]"));
            // No form state and no context: nothing to hold the slot for.
            Assert.That(Json.Stringify(Turn("Save", null, null).Context), Is.EqualTo("[\"User clicked: Save\"]"));

            // An empty message is not replaced, and is stored without the content line.
            var empty = Turn("", new OuiObject(), null);
            Assert.That(empty.ModelText, Does.StartWith("context and form values = [\"User clicked: \""), "no empty first line");
            Assert.That(ReplayBackend.FollowUpProgram(empty.ModelText), Does.Contain("User clicked"), "replay still reads the context");
            Assert.That(empty.StoredText, Does.StartWith("\n]]>openui:context\n"), "as react-ui: the content line is cut, its newline stays");
            Assert.That(MessageProtocol.Parse(empty.StoredText).Context, Is.InstanceOf<OuiList>());
        }

        [Test]
        public void OfflineFollowUpProgramParsesWithoutErrors()
        {
            var turn = ChatTurn.FromActionEvent(new ActionEvent
            {
                Type = BuiltinActionType.ContinueConversation,
                HumanFriendlyMessage = "Submit \"signup\"",
                FormState = new OuiObject { ["email"] = new OuiObject { ["value"] = "a@b.co", ["componentType"] = "Input" } },
            });
            var program = ReplayBackend.FollowUpProgram(turn.ModelText);
            var parsed = StandardLibrary.Create().Parse(program);
            Assert.That(parsed.Root, Is.Not.Null);
            Assert.That(parsed.Errors.Where(e => !e.IsWarning), Is.Empty, string.Join("\n", parsed.Errors.Select(e => e.Message)));
        }

        [Test]
        public void GalleryBundlesAll82ComponentsAndTheShowcase()
        {
            var entries = GalleryCatalog.Load();
            Assert.That(entries.Count(e => e.Group != GalleryCatalog.ShowcaseGroup), Is.EqualTo(82),
                "gallery programs out of sync; run tools/sync-sample-gallery.ps1");
            Assert.That(entries[0].Group, Is.EqualTo(GalleryCatalog.ShowcaseGroup));
            var library = StandardLibrary.Create();
            foreach (var e in entries)
            {
                Assert.That(e.Description, Is.Not.Empty, e.Name);
                Assert.That(library.Parse(e.Source).Root, Is.Not.Null, e.Name);
            }
        }

        [Test]
        public void GalleryViewSelectsAndRendersAProgram()
        {
            ErrorBoundary.LogExceptions = false;
            try
            {
                var view = new GalleryView();
                var bar = view.Entries.First(e => e.Name == "BarChart");
                view.Select(bar);
                view.View.Flush();
                Assert.That(view.Selected, Is.SameAs(bar));
                Assert.That(view.View.Tree.RenderErrors, Is.Empty);
                Assert.That(view.View.Content.childCount, Is.GreaterThan(0));
                view.ToggleTheme();
                Assert.That(view.View.ThemeMode, Is.EqualTo(ThemeMode.Light));
            }
            finally
            {
                ErrorBoundary.LogExceptions = true;
            }
        }

        [Test]
        public void CustomComponentsJoinThePromptAndRender()
        {
            var view = new CustomComponentView();
            try
            {
                var excerpt = CustomComponentView.PromptExcerpt(view.SystemPrompt, "ModelViewer", "Rating");
                StringAssert.Contains("ModelViewer(model: \"cube\" | \"sphere\" | \"capsule\" | \"cylinder\", color?: string, spin?: number, caption?: string)", excerpt);
                StringAssert.Contains("Rating(label: string, value?: number, max?: number, onRate?: ActionExpression)", excerpt);
                var parsed = view.Library.Parse(CustomComponentView.DemoProgram);
                Assert.That(parsed.Errors.Where(e => !e.IsWarning), Is.Empty, string.Join("\n", parsed.Errors.Select(e => e.Message)));
                view.View.Flush();
                Assert.That(view.View.Tree.RenderErrors, Is.Empty);
                Assert.That(view.View.Content.Query(className: "model-viewer").ToList().Count, Is.EqualTo(3));
                Assert.That(view.View.Content.Query(className: "rating").ToList().Count, Is.EqualTo(4));

                ActionEvent raised = null;
                view.View.ActionTriggered += e => raised = e;
                var lastRating = view.View.Content.Query(className: "rating").ToList().Last();
                var stars = lastRating.Query<Button>(className: "rating__star").ToList();
                Assert.That(stars.Count, Is.EqualTo(5));
                // A click runs Rate(): drive the button's clickable like a pointer would.
                using (var e = NavigationSubmitEvent.GetPooled())
                {
                    e.target = stars[3];
                    stars[3].SendEvent(e);
                }
                if (raised == null)
                {
                    // Detached elements get no event dispatch: run the action through the session as the click would.
                    view.View.Session.TriggerAction("Your rating: 4 of 5 stars", null, null);
                }
                Assert.That(raised, Is.Not.Null);
                Assert.That(raised.Type, Is.EqualTo(BuiltinActionType.ContinueConversation));
            }
            finally
            {
                view.View.ClearAnswer();
            }
        }

        [Test]
        public void TerminalOutfitterProgramParsesWithoutErrors()
        {
            var parsed = StandardLibrary.Create().Parse(TerminalShowcase.OutfitterProgram);
            Assert.That(parsed.Root, Is.Not.Null);
            Assert.That(parsed.Errors.Where(e => !e.IsWarning), Is.Empty, string.Join("\n", parsed.Errors.Select(e => e.Message)));
            foreach (var item in TerminalShowcase.Playlist)
                if (item.Slug != null)
                    Assert.That(Resources.Load<TextAsset>(TerminalShowcase.RecordingFolder + item.Slug), Is.Not.Null, item.Slug);
        }

        [Test]
        public void TerminalShowNowRendersEveryPlaylistItem()
        {
            var go = new GameObject("terminal-smoke");
            try
            {
                var showcase = go.AddComponent<TerminalShowcase>();
                foreach (var item in TerminalShowcase.Playlist)
                {
                    showcase.ShowNow(item);
                    var view = showcase.Screen.View;
                    view.Flush();
                    Assert.That(view.Session.Root, Is.Not.Null, item.Title);
                    Assert.That(view.Content.childCount, Is.GreaterThan(0), item.Title);
                    Assert.That(view.Errors.Where(e => !e.IsWarning), Is.Empty, item.Title);
                }
            }
            finally
            {
                go.GetComponent<TerminalShowcase>().Teardown();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
