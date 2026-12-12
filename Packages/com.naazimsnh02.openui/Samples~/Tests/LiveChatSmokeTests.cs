using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Components.Forms;
using OpenUI.Lang;
using OpenUI.Net;
using OpenUI.Samples.ChatDemo;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace OpenUI.Samples.Tests
{
    /// <summary>
    /// End-to-end smoke test of the ChatDemo path against the real Anthropic API: the sample's
    /// <see cref="ChatController"/>, <see cref="AnthropicBackend"/> and <see cref="ChatDemoView"/> in a
    /// panel, as the ChatDemo scene wires them. Four requests at most (a ledger in Logs/live-smoke
    /// refuses a fifth): a signup form, a follow-up from its submit button, New Chat mid-stream, and
    /// Stop mid-stream. Explicit and skipped unless <c>ANTHROPIC_API_KEY</c> is set in the environment.
    /// Needs a graphics device for the screenshot (run without -nographics):
    /// <c>-runTests -testPlatform EditMode -testFilter OpenUI.Samples.Tests.LiveChatSmokeTests.LiveChatDemo</c>.
    /// Writes Logs/live-smoke/{results.txt, *.oui, live-signup.png}; the key is never written.
    /// <see cref="ReplayDryRun"/> runs the same script on offline replay, to check the harness for free.
    /// </summary>
    [Explicit, Category("Live")]
    public class LiveChatSmokeTests
    {
        private const string KeyVariable = AnthropicBackend.KeyVariable;
        private const int RequestBudget = 4;
        private const double StepTimeoutSeconds = 240;

        private const string SignupPrompt = "Show a signup form with name, email and a submit button";
        private const string LongPrompt = "Compare three laptops for a game developer in a table with a recommendation";

        private readonly EditorAssetGuard _assets = new EditorAssetGuard();

        [OneTimeSetUp]
        public void GuardAssets() => _assets.Begin();

        [OneTimeTearDown]
        public void RestoreAssets() => _assets.End();

        private static string LogDir(string name) => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", name));

        [UnityTest]
        public IEnumerator LiveChatDemo()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(KeyVariable)))
                Assert.Ignore(KeyVariable + " is not set in the environment.");
            var dir = LogDir("live-smoke");
            return Run(new AnthropicBackend(), dir, new RequestLedger(Path.Combine(dir, "request-ledger.txt"), RequestBudget));
        }

        [UnityTest]
        public IEnumerator ReplayDryRun() => Run(new ReplayBackend(speed: 1f), LogDir("live-smoke-dry"), null);

        // ---------------------------------------------------------------- harness

        /// <summary>Refuses requests beyond the budget, across runs (one line per request, no secrets).</summary>
        private sealed class RequestLedger
        {
            private readonly string _path;
            private readonly int _budget;

            public RequestLedger(string path, int budget)
            {
                _path = path;
                _budget = budget;
            }

            public int Count => File.Exists(_path) ? File.ReadAllLines(_path).Count(l => l.Trim().Length > 0) : 0;

            public void Take(string label)
            {
                if (Count >= _budget) throw new InvalidOperationException("Live request budget of " + _budget + " is spent (" + _path + ").");
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                File.AppendAllText(_path, DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + " " + label + "\n");
            }
        }

        /// <summary>Times one answer's chunks and keeps the client for its diagnostics. Forwards status.</summary>
        private sealed class ProbeSource : IChunkSource, IChunkSourceStatus, IDisposable
        {
            private readonly IChunkSource _inner;
            private readonly Stopwatch _clock = Stopwatch.StartNew();

            public ProbeSource(IChunkSource inner) => _inner = inner;

            public IChunkSource Inner => _inner;
            public double FirstChunkMs = -1, EndMs = -1;
            public int Chunks;
            public bool Disposed, Ended;
            public readonly StringBuilder Text = new StringBuilder();
            public double ElapsedMs => _clock.Elapsed.TotalMilliseconds;

            public bool IsRefusal => (_inner as IChunkSourceStatus)?.IsRefusal ?? false;
            public string StopReason => (_inner as IChunkSourceStatus)?.StopReason;

            public async Task<string> NextAsync(CancellationToken ct)
            {
                var chunk = await _inner.NextAsync(ct);
                if (chunk != null)
                {
                    if (Chunks == 0) FirstChunkMs = _clock.Elapsed.TotalMilliseconds;
                    Chunks++;
                    Text.Append(chunk);
                }
                else
                {
                    Ended = true;
                    EndMs = _clock.Elapsed.TotalMilliseconds;
                }
                return chunk;
            }

            public void Dispose()
            {
                if (EndMs < 0) EndMs = _clock.Elapsed.TotalMilliseconds;
                Disposed = true;
                (_inner as IDisposable)?.Dispose();
            }
        }

        /// <summary>The backend under test, with every request's history and stream recorded.</summary>
        private sealed class ProbeBackend : IChatBackend
        {
            private readonly IChatBackend _inner;
            private readonly RequestLedger _ledger;

            public ProbeBackend(IChatBackend inner, RequestLedger ledger)
            {
                _inner = inner;
                _ledger = ledger;
            }

            public readonly List<List<ChatMessage>> Histories = new List<List<ChatMessage>>();
            public readonly List<ProbeSource> Streams = new List<ProbeSource>();

            public string Label => _inner.Label;
            public string Detail => _inner.Detail;
            public bool IsLive => _inner.IsLive;

            public BackendStream CreateStream(IReadOnlyList<ChatMessage> history)
            {
                _ledger?.Take("request " + (Histories.Count + 1));
                Histories.Add(history.ToList());
                var plan = _inner.CreateStream(history);
                var probe = new ProbeSource(plan.Source);
                Streams.Add(probe);
                return new BackendStream(probe, plan.Note);
            }
        }

        private sealed class Rig : IDisposable
        {
            public readonly RenderTexture Texture;
            private readonly PanelSettings _settings;
            private readonly GameObject _go;
            public readonly UIDocument Document;

            public Rig(int width = 1920, int height = 1080, float scale = 1.2f)
            {
                Texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                _settings = ScriptableObject.CreateInstance<PanelSettings>();
                _settings.targetTexture = Texture;
                _settings.scaleMode = PanelScaleMode.ConstantPixelSize;
                _settings.scale = scale;
                _settings.clearColor = true;
                _settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ChatDemoApp.ThemeResource);
                _go = new GameObject("live-smoke");
                Document = _go.AddComponent<UIDocument>();
                Document.panelSettings = _settings;
            }

            public void Add(VisualElement element)
            {
                element.style.position = Position.Absolute;
                element.style.left = element.style.top = element.style.right = element.style.bottom = 0;
                Document.rootVisualElement.Add(element);
            }

            public void SavePng(string path)
            {
                var prev = RenderTexture.active;
                RenderTexture.active = Texture;
                var tex = new Texture2D(Texture.width, Texture.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, Texture.width, Texture.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }

            public void Dispose()
            {
                Object.DestroyImmediate(_go);
                Object.DestroyImmediate(_settings);
                Texture.Release();
                Object.DestroyImmediate(Texture);
            }
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
            {
                EditorApplication.QueuePlayerLoopUpdate();
                yield return null;
            }
        }

        /// <summary>Pumps editor frames until <paramref name="done"/> or the timeout.</summary>
        private static IEnumerator Until(Func<bool> done, double seconds = StepTimeoutSeconds)
        {
            var clock = Stopwatch.StartNew();
            // Plain editor ticks: queuing a player loop update on every one of them for minutes
            // starves the next UnityTest's synchronization context (its yields race ahead).
            while (!done() && clock.Elapsed.TotalSeconds < seconds) yield return null;
        }

        private sealed class Report
        {
            private readonly StringBuilder _sb = new StringBuilder();
            private readonly List<string> _failures = new List<string>();

            public void Line(string text) => _sb.AppendLine(text);

            public bool Check(string step, bool ok, string what)
            {
                _sb.AppendLine((ok ? "  PASS  " : "  FAIL  ") + what);
                if (!ok) _failures.Add(step + ": " + what);
                return ok;
            }

            public IReadOnlyList<string> Failures => _failures;
            public override string ToString() => _sb.ToString();
        }

        private static string Ms(double ms) => ms < 0 ? "n/a" : (ms / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " s";

        private static void Describe(Report r, ProbeSource probe)
        {
            r.Line("  timing: first chunk " + Ms(probe.FirstChunkMs) + ", end " + Ms(probe.EndMs) + ", chunks " + probe.Chunks + ", chars " + probe.Text.Length);
            if (probe.Inner is ChatStreamClient c)
            {
                var u = c.Usage;
                r.Line("  client: http " + c.StatusCode + ", served model " + (c.ServedModel ?? "?") + ", stop_reason " + (c.StopReason ?? "(none)")
                       + ", fallbacks " + c.FallbackCount + ", refusal " + c.IsRefusal
                       + (u != null ? ", usage in " + u.InputTokens + " / out " + u.OutputTokens : string.Empty));
            }
        }

        private static void DescribeAnswer(Report r, AssistantMessageView message)
        {
            var view = message.Answer;
            var result = view.Session?.Result;
            r.Line("  status: " + message.StatusText);
            r.Line("  parse: root " + (result?.Root?.TypeName ?? "(none)") + ", statements " + (result?.StatementCount ?? 0)
                   + ", incomplete " + (result?.Incomplete ?? false));
            r.Line("  unresolved: [" + string.Join(", ", result?.Unresolved ?? new List<string>()) + "]");
            r.Line("  parse errors: [" + string.Join("; ", (result?.Errors ?? new List<ValidationError>()).Select(e => e.Code + " " + e.Path + ": " + e.Message)) + "]");
            r.Line("  view errors: [" + string.Join("; ", view.Errors.Select(e => (e.IsWarning ? "warn " : "") + e.Code + ": " + e.Message)) + "]");
            r.Line("  elements: forms " + view.Content.Query(className: FormElement.UssClassName).ToList().Count
                   + ", text fields " + view.Content.Query<TextField>().ToList().Count
                   + ", buttons [" + string.Join(", ", view.Content.Query<Button>().ToList().Select(b => b.text)) + "]");
        }

        private static void FillForm(VisualElement root, Report r)
        {
            foreach (var f in root.Query<TextField>().ToList())
            {
                // The FormControl label sits a few levels above the TextField.
                var labels = new StringBuilder((f.label ?? "") + " " + (f.textEdition.placeholder ?? ""));
                var up = f.parent;
                for (int i = 0; i < 4 && up != null; i++, up = up.parent)
                    foreach (var l in up.Query<Label>().ToList())
                        if (l.parent != f && !f.Contains(l)) labels.Append(' ').Append(l.text);
                var hint = labels.ToString().ToLowerInvariant();
                string value = hint.Contains("mail") ? "jane.doe@example.com"
                    : hint.Contains("password") ? "Sup3r-Secret-Passw0rd"
                    : hint.Contains("name") ? "Jane Doe"
                    : "jane.doe@example.com";
                f.value = value;
            }
            foreach (var t in root.Query<Toggle>().ToList()) t.value = true;
            r.Line("  filled " + root.Query<TextField>().ToList().Count + " text field(s), " + root.Query<Toggle>().ToList().Count + " toggle(s)");
        }

        private static object FindAction(ElementNode node, Func<ElementNode, bool> match)
        {
            if (node == null) return null;
            if (node.TypeName == "Button" && match(node) && node.Props.TryGetValue("action", out var action)) return action;
            foreach (var kv in node.Props)
            {
                if (kv.Value is ElementNode child && FindAction(child, match) is object a1) return a1;
                if (kv.Value is OuiList list)
                    foreach (var item in list)
                        if (item is ElementNode c && FindAction(c, match) is object a2) return a2;
            }
            return null;
        }

        private static void Save(string dir, string name, string text)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, name), text ?? string.Empty);
        }

        // ---------------------------------------------------------------- script

        private IEnumerator Run(IChatBackend inner, string dir, RequestLedger ledger)
        {
            Directory.CreateDirectory(dir);
            var report = new Report();
            report.Line("Live ChatDemo smoke test  ·  " + DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture) + "  ·  backend " + inner.Detail);
            if (ledger != null) report.Line("requests in ledger before the run: " + ledger.Count + " / " + RequestBudget);

            var logged = new List<string>();
            Application.LogCallback onLog = (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) logged.Add(type + ": " + msg);
            };
            var unobserved = new List<string>();
            EventHandler<UnobservedTaskExceptionEventArgs> onUnobserved = (_, e) => unobserved.Add(e.Exception?.GetBaseException().Message);
            Application.logMessageReceived += onLog;
            TaskScheduler.UnobservedTaskException += onUnobserved;

            var rig = new Rig();
            var view = new ChatDemoView { AnimateAnswers = false };
            rig.Add(view);
            var backend = new ProbeBackend(inner, ledger);
            var controller = new ChatController(view, backend) { OpenUrl = _ => { } };
            var finished = new List<AssistantMessageView>();
            controller.AnswerFinished += m => finished.Add(m);
            try
            {
                yield return Frames(4);

                // ---- Step 1: signup form, streamed to completion.
                report.Line("");
                report.Line("STEP 1  send: " + SignupPrompt);
                const string s1 = "step 1";
                var send1 = controller.Send(SignupPrompt);
                yield return Until(() => send1.IsCompleted);
                yield return Frames(6);
                bool ok1 = report.Check(s1, send1.IsCompleted && !send1.IsFaulted, "send settled without an exception");
                ok1 &= report.Check(s1, backend.Streams.Count == 1, "one request");
                if (backend.Streams.Count >= 1) Describe(report, backend.Streams[0]);
                var m1 = view.Answers.Count > 0 ? view.Answers[0] : null;
                ok1 &= report.Check(s1, m1 != null, "an answer view was added");
                if (m1 != null)
                {
                    DescribeAnswer(report, m1);
                    var a1 = m1.Answer;
                    var result = a1.Session?.Result;
                    ok1 &= report.Check(s1, (m1.StatusText ?? "").StartsWith("Rendered in"), "status reports a rendered answer (no stream error)");
                    ok1 &= report.Check(s1, controller.Turns.Count == 2 && controller.Turns[1].Role == ChatRole.Assistant, "history is [user, assistant]");
                    ok1 &= report.Check(s1, result?.Root != null, "parse result has a root");
                    ok1 &= report.Check(s1, result != null && !result.Incomplete, "parse result is complete");
                    report.Check(s1, result != null && result.Unresolved.Count == 0 && result.Errors.Count == 0, "no unresolved references or parse errors");
                    report.Check(s1, a1.Errors.All(e => e.IsWarning), "no render errors");
                    ok1 &= report.Check(s1, a1.Content.Query(className: FormElement.UssClassName).ToList().Count >= 1, "rendered a Form");
                    ok1 &= report.Check(s1, a1.Content.Query<TextField>().ToList().Count >= 2, "rendered at least two text inputs");
                    ok1 &= report.Check(s1, a1.Content.Query<Button>().ToList().Count >= 1, "rendered a button");
                    Save(dir, "signup-form.oui", controller.Turns.Count > 1 ? controller.Turns[1].ModelText : backend.Streams[0].Text.ToString());
                    m1.ShowSource(false);
                    view.ScrollToBottom();
                    yield return Frames(8);
                    rig.SavePng(Path.Combine(dir, "live-signup.png"));
                }
                report.Line("STEP 1 " + (ok1 ? "PASS" : "FAIL"));

                // ---- Step 2: the submit button becomes the next user turn, which streams and renders.
                report.Line("");
                report.Line("STEP 2  follow-up from the rendered submit button");
                const string s2 = "step 2";
                bool ok2 = false;
                if (ok1 && m1 != null)
                {
                    var a1 = m1.Answer;
                    FillForm(a1.Content, report);
                    yield return Frames(4);
                    var buttons = a1.Content.Query<Button>().ToList();
                    var submit = buttons.FirstOrDefault(b => b.ClassListContains("oui-btn--primary"))
                                 ?? buttons.FirstOrDefault(b => !Regex(b.text, "cancel|reset|clear"))
                                 ?? buttons.FirstOrDefault();
                    int turnsBefore = controller.Turns.Count;
                    string path = "none";
                    if (submit != null)
                    {
                        bool clicked = false;
                        Action onClicked = () => clicked = true;
                        submit.clicked += onClicked;
                        report.Line("  clicking \"" + submit.text + "\" (NavigationSubmitEvent through the panel)");
                        using (var e = NavigationSubmitEvent.GetPooled())
                        {
                            e.target = submit;
                            submit.SendEvent(e);
                        }
                        yield return Until(() => clicked || controller.Turns.Count > turnsBefore, 2);
                        if (!clicked)
                        {
                            // Synthetic navigation events are not dispatched here: run the Clickable's own
                            // invoke, which is what a pointer click ends with.
                            report.Line("  NavigationSubmitEvent did not reach the button; invoking its Clickable");
                            var invoke = typeof(Clickable).GetMethod("Invoke", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
                                null, new[] { typeof(EventBase) }, null);
                            using (var e = ClickEvent.GetPooled())
                            {
                                e.target = submit;
                                invoke?.Invoke(submit.clickable, new object[] { e });
                            }
                        }
                        submit.clicked -= onClicked;
                        report.Line("  click handler ran: " + clicked);
                        yield return Until(() => controller.Turns.Count > turnsBefore, 3);
                        if (controller.Turns.Count > turnsBefore) path = "button click";
                    }
                    if (controller.Turns.Count == turnsBefore && a1.Session?.Root != null)
                    {
                        // The click was gated (for example by form validation): use the action path the click runs.
                        yield return Frames(4);
                        var label = submit?.text;
                        var action = FindAction(a1.Session.Root, n => label == null || Equals(n.Props.TryGetValue("label", out var v) ? v : null, label));
                        report.Line("  click produced no turn; falling back to Session.TriggerAction (field errors: ["
                                    + string.Join(", ", a1.Content.Query<Label>(className: "oui-field__error-text").ToList().Where(l => !string.IsNullOrEmpty(l.text)).Select(l => l.text)) + "])");
                        _ = a1.Session.TriggerAction(label ?? "Submit", null, action);
                        yield return Until(() => controller.Turns.Count > turnsBefore, 3);
                        if (controller.Turns.Count > turnsBefore) path = "Session.TriggerAction";
                    }
                    report.Line("  follow-up path: " + path);
                    ok2 = report.Check(s2, controller.Turns.Count > turnsBefore && controller.Turns[turnsBefore].FromAction, "the action became a user turn");
                    if (ok2)
                    {
                        var follow = controller.Turns[turnsBefore];
                        report.Line("  follow-up model text: " + follow.ModelText.Replace("\n", "\\n"));
                        yield return Until(() => !controller.IsBusy && finished.Count >= 2);
                        yield return Frames(6);
                        ok2 &= report.Check(s2, backend.Histories.Count == 2, "a second request");
                        if (backend.Histories.Count >= 2)
                        {
                            var h = backend.Histories[1];
                            ok2 &= report.Check(s2, h.Select(m => m.Role).SequenceEqual(new[] { "user", "assistant", "user" }), "second request history is [user, assistant, user]");
                            ok2 &= report.Check(s2, h.Last().Content.Contains("\ncontext and form values = "), "the follow-up carries context and form values");
                            Describe(report, backend.Streams[1]);
                        }
                        var m2 = view.Answers.Count > 1 ? view.Answers[1] : null;
                        ok2 &= report.Check(s2, m2 != null, "a second answer view");
                        if (m2 != null)
                        {
                            DescribeAnswer(report, m2);
                            ok2 &= report.Check(s2, (m2.StatusText ?? "").StartsWith("Rendered in"), "second answer rendered without a stream error");
                            ok2 &= report.Check(s2, m2.Answer.Session?.Result?.Root != null, "second parse result has a root");
                            report.Check(s2, m2.Answer.Errors.All(e => e.IsWarning), "no render errors");
                            ok2 &= report.Check(s2, controller.Turns.Count == 4, "history has four turns");
                            if (controller.Turns.Count == 4) Save(dir, "signup-followup.oui", controller.Turns[3].ModelText);
                        }
                    }
                }
                else report.Line("  skipped: step 1 failed");
                report.Line("STEP 2 " + (ok2 ? "PASS" : "FAIL"));

                // ---- Step 3: New Chat while the third answer streams.
                report.Line("");
                report.Line("STEP 3  New Chat mid-stream: " + LongPrompt);
                const string s3 = "step 3";
                bool ok3 = true;
                {
                    int streamIndex = backend.Streams.Count;
                    int finishedBefore = finished.Count;
                    var send3 = controller.Send(LongPrompt);
                    yield return Until(() => backend.Streams.Count > streamIndex && backend.Streams[streamIndex].Chunks >= 1 || send3.IsCompleted);
                    var probe = backend.Streams.Count > streamIndex ? backend.Streams[streamIndex] : null;
                    ok3 &= report.Check(s3, probe != null && probe.Chunks >= 1 && !send3.IsCompleted, "the answer was streaming when New Chat ran");
                    var clock = Stopwatch.StartNew();
                    controller.NewChat();
                    yield return Until(() => send3.IsCompleted, 30);
                    report.Line("  cancel settled in " + Ms(clock.Elapsed.TotalMilliseconds));
                    ok3 &= report.Check(s3, send3.IsCompleted && send3.Status == TaskStatus.RanToCompletion, "the old send settled without an exception");
                    ok3 &= report.Check(s3, !controller.IsBusy, "the controller is idle");
                    ok3 &= report.Check(s3, controller.Turns.Count == 0, "the history is empty (no old answer leaked)");
                    ok3 &= report.Check(s3, view.Answers.Count == 0, "the message list is empty");
                    ok3 &= report.Check(s3, probe != null && probe.Disposed, "the stream (and its request) was disposed");
                    int chars = probe?.Text.Length ?? 0;
                    yield return Until(() => false, 2);
                    ok3 &= report.Check(s3, probe == null || probe.Text.Length == chars, "no chunks arrived after the cancel");
                    ok3 &= report.Check(s3, controller.Turns.Count == 0 && view.Answers.Count == 0, "still empty two seconds later");
                    report.Line("  AnswerFinished raised " + (finished.Count - finishedBefore) + " time(s) for the cancelled answer");
                    if (probe != null) Describe(report, probe);
                    if (probe != null) Save(dir, "newchat-partial.oui", probe.Text.ToString());
                }
                report.Line("STEP 3 " + (ok3 ? "PASS" : "FAIL"));

                // ---- Step 4: Stop mid-stream in the new conversation.
                report.Line("");
                report.Line("STEP 4  Stop mid-stream: " + SignupPrompt);
                const string s4 = "step 4";
                bool ok4 = true;
                if (ledger != null && ledger.Count >= RequestBudget) { report.Line("  skipped: budget spent"); ok4 = false; }
                else
                {
                    int streamIndex = backend.Streams.Count;
                    var send4 = controller.Send(SignupPrompt);
                    yield return Until(() => backend.Streams.Count > streamIndex && backend.Streams[streamIndex].Chunks >= 2 || send4.IsCompleted);
                    var probe = backend.Streams.Count > streamIndex ? backend.Streams[streamIndex] : null;
                    ok4 &= report.Check(s4, probe != null && probe.Chunks >= 1 && !send4.IsCompleted, "the answer was streaming when Stop ran");
                    if (backend.Histories.Count > streamIndex)
                        ok4 &= report.Check(s4, backend.Histories[streamIndex].Select(m => m.Content).SequenceEqual(new[] { SignupPrompt }),
                            "the request after New Chat sent only its own question (nothing from step 3 leaked)");
                    controller.Stop();
                    yield return Until(() => send4.IsCompleted, 30);
                    yield return Frames(6);
                    var m4 = view.Answers.Count > 0 ? view.Answers[0] : null;
                    ok4 &= report.Check(s4, send4.IsCompleted && send4.Status == TaskStatus.RanToCompletion, "the send settled without an exception");
                    ok4 &= report.Check(s4, !controller.IsBusy, "the controller is idle");
                    ok4 &= report.Check(s4, view.Answers.Count == 1, "one answer view");
                    if (m4 != null)
                    {
                        DescribeAnswer(report, m4);
                        ok4 &= report.Check(s4, (m4.StatusText ?? "").StartsWith("Stopped after"), "status says Stopped");
                        ok4 &= report.Check(s4, !m4.Answer.IsStreaming, "the view is no longer streaming");
                    }
                    var partial = probe?.Text.ToString() ?? string.Empty;
                    ok4 &= report.Check(s4, controller.Turns.Count == 2 && controller.Turns[0].Role == ChatRole.User
                                             && controller.Turns[1].Role == ChatRole.Assistant && controller.Turns[1].ModelText == partial,
                        "history is [user, partial assistant] and matches the streamed text");
                    int chars = partial.Length;
                    yield return Until(() => false, 2);
                    ok4 &= report.Check(s4, probe == null || probe.Text.Length == chars, "no chunks arrived after Stop");
                    ok4 &= report.Check(s4, probe != null && probe.Disposed, "the stream was disposed");
                    if (probe != null) Describe(report, probe);
                    if (probe != null) Save(dir, "stop-partial.oui", partial);
                }
                report.Line("STEP 4 " + (ok4 ? "PASS" : "FAIL"));

                report.Line("");
                report.Line("requests made in this run: " + backend.Histories.Count + (ledger != null ? "  ·  ledger total " + ledger.Count + " / " + RequestBudget : ""));
                report.Line("errors logged: " + logged.Count + (logged.Count > 0 ? "\n  " + string.Join("\n  ", logged) : ""));
                report.Line("unobserved task exceptions: " + unobserved.Count + (unobserved.Count > 0 ? "\n  " + string.Join("\n  ", unobserved) : ""));
            }
            finally
            {
                controller.Dispose();
                rig.Dispose();
                Application.logMessageReceived -= onLog;
                TaskScheduler.UnobservedTaskException -= onUnobserved;
                Save(dir, "results.txt", report.ToString());
                Debug.Log("[live-smoke] results written to " + Path.Combine(dir, "results.txt"));
            }

            Assert.That(report.Failures, Is.Empty, report.ToString());
            Assert.That(logged, Is.Empty, "errors were logged");
            Assert.That(unobserved, Is.Empty, "unobserved task exceptions");
        }

        private static bool Regex(string text, string pattern) =>
            System.Text.RegularExpressions.Regex.IsMatch(text ?? string.Empty, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
}
