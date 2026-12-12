using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenUI.Lang;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Kernel.K;

namespace OpenUI.UIToolkit.Tests.Kernel
{
    /// <summary>Regression tests for the kernel review findings.</summary>
    public class ReviewFixTests
    {
        private Probe _probe;
        private OpenUIView _view;
        private EditorWindow _window;

        [SetUp]
        public void SetUp()
        {
            _probe = new Probe();
            _view = View(_probe);
            ErrorBoundary.LogExceptions = false;
        }

        [TearDown]
        public void TearDown()
        {
            ErrorBoundary.LogExceptions = true;
            if (_window != null) _window.Close();
            _window = null;
        }

        private void Attach()
        {
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.Show();
            _window.rootVisualElement.Add(_view);
        }

        // 1. End of stream reaches components whose props did not change.
        [Test]
        public void ControlDisabledWhileStreamingIsEnabledAfterComplete()
        {
            ElementNode Tree() => Stack("root", S("q", "TestInput", ("name", "q")));
            _view.RenderTree(Tree(), true);
            var field = ((TestInput)_view.Tree.Find("q")).Field;
            Assert.That(field.enabledSelf, Is.False);

            _view.RenderTree(Tree(), false);
            Assert.That(field.enabledSelf, Is.True);
        }

        [Test]
        public void SessionCompleteEnablesControls()
        {
            var session = new FakeViewSession((text, streaming) => Stack("root", S("q", "TestInput", ("name", "q"))));
            _view.UseSession(session);
            _view.AppendChunk("x");
            _view.Flush();
            var field = ((TestInput)_view.Tree.Find("q")).Field;
            Assert.That(field.enabledSelf, Is.False);
            _view.Complete();
            _view.Flush();
            Assert.That(field.enabledSelf, Is.True);
        }

        // 2. A slot hidden during a state change catches up when shown.
        [Test]
        public void HiddenSlotShowsCurrentBoundStateWhenReshown()
        {
            Attach();
            var q = new StateBinding("$q");
            _view.RenderTree(Stack("root",
                S("i1", "TestInput", ("name", "a"), ("value", q)),
                S("host", "TestToggleHost", ("children", List(S("i2", "TestInput", ("name", "b"), ("value", q)))))), false);
            var host = (TestToggleHost)_view.Tree.Find("host");
            var i2 = (TestInput)_view.Tree.Find("i2");

            host.SetShown(false);
            ((TestInput)_view.Tree.Find("i1")).Field.value = "abc";
            _view.Flush();
            Assert.That(i2.Field.value, Is.EqualTo(""), "hidden: not re-rendered");

            host.SetShown(true);
            Assert.That(_view.Tree.Find("i2"), Is.SameAs(i2));
            Assert.That(i2.Field.value, Is.EqualTo("abc"));
        }

        // 3. Renaming a form re-resolves its fields.
        [Test]
        public void FormRenameRebindsFields()
        {
            Attach();
            ElementNode Tree(string form) => Stack("root",
                S("f", "TestForm", ("name", form), ("children", List(S("e", "TestInput", ("name", "email"))))));
            _view.RenderTree(Tree("draft"), true);
            _view.RenderTree(Tree("signup"), false);

            var input = (TestInput)_view.Tree.Find("e");
            input.Field.value = "a@b.c";
            Assert.That(_view.Session.GetFieldValue("signup", "email"), Is.EqualTo("a@b.c"));
            Assert.That(_view.Session.GetFieldValue("draft", "email"), Is.Null);
        }

        // 5. Play: dispose, refusal, failure, truncation.
        private sealed class FakeSource : IChunkSource, IChunkSourceStatus, IDisposable
        {
            private readonly Queue<string> _chunks;
            public Exception FailWith;
            public bool IsRefusal { get; set; }
            public string StopReason { get; set; }
            public bool Disposed;

            public FakeSource(params string[] chunks)
            {
                _chunks = new Queue<string>(chunks);
            }

            public Task<string> NextAsync(CancellationToken ct)
            {
                if (_chunks.Count > 0) return Task.FromResult(_chunks.Dequeue());
                if (FailWith != null) return Task.FromException<string>(FailWith);
                return Task.FromResult<string>(null);
            }

            public void Dispose() => Disposed = true;
        }

        private FakeViewSession UseTextSession()
        {
            var session = new FakeViewSession((text, streaming) => Stack("root", Text("t", text)));
            _view.UseSession(session);
            return session;
        }

        [Test]
        public void PlayDisposesTheStream()
        {
            var session = UseTextSession();
            var source = new FakeSource("Hel", "lo");
            var task = _view.Play(source);
            Assert.That(task.IsCompleted && !task.IsFaulted, Is.True);
            _view.Flush();
            Assert.That(source.Disposed, Is.True);
            Assert.That(session.Text, Is.EqualTo("Hello"));
            Assert.That(_view.IsStreaming, Is.False);
            Assert.That(_view.Errors, Is.Empty);
        }

        [Test]
        public void PlayRefusalClearsThePartialAnswerAndRethrows()
        {
            var session = UseTextSession();
            var source = new FakeSource("Hel") { FailWith = new InvalidOperationException("refused"), IsRefusal = true };
            var task = _view.Play(source);
            Assert.That(task.IsFaulted, Is.True);
            Assert.That(task.Exception.InnerException.Message, Is.EqualTo("refused"));
            _view.Flush();
            Assert.That(session.Text, Is.EqualTo(""));
            Assert.That(_view.Content.childCount, Is.EqualTo(0));
            Assert.That(source.Disposed, Is.True);
        }

        /// <summary>Sends its chunks, then waits until cancelled.</summary>
        private sealed class StallingSource : IChunkSource, IDisposable
        {
            private readonly Queue<string> _chunks;
            public bool Disposed;

            public StallingSource(params string[] chunks)
            {
                _chunks = new Queue<string>(chunks);
            }

            public async Task<string> NextAsync(CancellationToken ct)
            {
                if (_chunks.Count > 0) return _chunks.Dequeue();
                await Task.Delay(Timeout.Infinite, ct);
                return null;
            }

            public void Dispose() => Disposed = true;
        }

        private static void Settle(ManualSynchronizationContext context, Task task)
        {
            for (int i = 0; i < 200 && !task.IsCompleted; i++)
            {
                if (context.RunAll() == 0) Thread.Sleep(5);
            }
        }

        // Live smoke test: a stopped answer kept IsStreaming true, so its buttons stayed disabled.
        [Test]
        public void PlayStoppedByTheCallerCompletesWhatArrived()
        {
            var previous = SynchronizationContext.Current;
            var context = new ManualSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                var session = new FakeViewSession((text, streaming) => Stack("root", S("q", "TestInput", ("name", "q"))));
                _view.UseSession(session);
                var source = new StallingSource("Hel", "lo");
                var cts = new CancellationTokenSource();
                var task = _view.Play(source, cts.Token);
                _view.Flush();
                Assert.That(_view.IsStreaming, Is.True);
                var field = ((TestInput)_view.Tree.Find("q")).Field;
                Assert.That(field.enabledSelf, Is.False, "disabled while streaming");

                cts.Cancel();
                Settle(context, task);
                Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion), "a stop is not an error");
                _view.Flush();
                Assert.That(session.Text, Is.EqualTo("Hello"), "what arrived stays");
                Assert.That(_view.IsStreaming, Is.False);
                Assert.That(session.IsStreaming, Is.False);
                Assert.That(field.enabledSelf, Is.True, "controls of a stopped answer are usable");
                Assert.That(source.Disposed, Is.True);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        [Test]
        public void ClearAnswerDuringPlayDiscardsTheAnswer()
        {
            var previous = SynchronizationContext.Current;
            var context = new ManualSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                var session = new FakeViewSession((text, streaming) => Stack("root", Text("t", text)));
                _view.UseSession(session);
                var source = new StallingSource("Hel");
                var task = _view.Play(source, CancellationToken.None);
                _view.Flush();
                _view.ClearAnswer();
                Settle(context, task);
                Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion));
                _view.Flush();
                Assert.That(session.Text, Is.EqualTo(""), "ClearAnswer discards, it does not complete");
                Assert.That(_view.IsStreaming, Is.False);
                Assert.That(_view.Content.childCount, Is.EqualTo(0));
                Assert.That(source.Disposed, Is.True);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        [Test]
        public void PlayFailureCompletesWhatArrivedAndRethrows()
        {
            var session = UseTextSession();
            var source = new FakeSource("Hel") { FailWith = new InvalidOperationException("network down") };
            var task = _view.Play(source);
            Assert.That(task.IsFaulted, Is.True);
            _view.Flush();
            Assert.That(session.Text, Is.EqualTo("Hel"));
            Assert.That(_view.IsStreaming, Is.False);
            Assert.That(((TestText)_view.Tree.Find("t")).Label.text, Is.EqualTo("Hel"));
            Assert.That(source.Disposed, Is.True);
        }

        [Test]
        public void PlayReportsTruncationAsAWarning()
        {
            UseTextSession();
            var seen = new List<IReadOnlyList<OpenUIError>>();
            _view.ErrorsChanged += seen.Add;
            _view.Play(new FakeSource("x") { StopReason = "max_tokens" });
            _view.Flush();
            Assert.That(_view.Errors.Count, Is.EqualTo(1));
            Assert.That(_view.Errors[0].Code, Is.EqualTo(OpenUIView.TruncatedWarningCode));
            Assert.That(_view.Errors[0].IsWarning, Is.True);
            Assert.That(seen.Count, Is.EqualTo(1));

            _view.ClearAnswer();
            Assert.That(_view.Errors, Is.Empty);
        }

        // 6. ImageLoader.
        [Test]
        public void ImageLoaderRejectsPlainHttpUnlessAllowed()
        {
            Assert.That(ImageLoader.IsAllowedUrl("https://a.b/c.png"), Is.True);
            Assert.That(ImageLoader.IsAllowedUrl("http://a.b/c.png"), Is.False);
            Assert.That(ImageLoader.IsAllowedUrl("http://a.b/c.png", true), Is.True);
            Assert.That(ImageLoader.IsAllowedUrl("file:///c.png", true), Is.False);

            var loader = new ImageLoader { RequestFactory = _ => throw new AssertionException("must not request") };
            string error = null;
            loader.Load("http://a.b/c.png", _ => { }, e => error = e);
            StringAssert.Contains("https", error);
        }

        [Test]
        public void ImageLoaderFailsCallbacksWhenTheRequestCannotStart()
        {
            int calls = 0;
            var loader = new ImageLoader
            {
                AllowInsecureHttp = true,
                RequestFactory = _ =>
                {
                    calls++;
                    throw new InvalidOperationException("no network");
                },
            };
            var errors = new List<string>();
            loader.Load("https://a.b/c.png", _ => { }, errors.Add);
            loader.Load("https://a.b/c.png", _ => { }, errors.Add);
            Assert.That(errors.Count, Is.EqualTo(2), "the first failure must not leave the URL in flight");
            Assert.That(calls, Is.EqualTo(2));
            StringAssert.Contains("no network", errors[0]);
        }

        [Test]
        public void ImageDownloadIsCappedByHeaderAndBytes()
        {
            using (var byHeader = new ImageLoader.CappedDownloadHandler(10))
            {
                Assert.That(byHeader.AcceptContentLength(11), Is.False);
                Assert.That(byHeader.Exceeded, Is.True);
                Assert.That(byHeader.Accept(new byte[1], 1), Is.False);
            }
            using (var byBytes = new ImageLoader.CappedDownloadHandler(10))
            {
                Assert.That(byBytes.AcceptContentLength(0), Is.True);
                Assert.That(byBytes.Accept(new byte[6], 6), Is.True);
                Assert.That(byBytes.Accept(new byte[5], 5), Is.False);
                Assert.That(byBytes.Exceeded, Is.True);
                Assert.That(byBytes.ReceivedBytes, Is.EqualTo(6));
            }
            using (var request = new ImageLoader().RequestFactory("https://a.b/c.png"))
                Assert.That(request.method, Is.EqualTo(UnityWebRequest.kHttpVerbGET));
        }

        // 8. Model text is never rich text.
        [Test]
        public void ModelTextIsPlain()
        {
            var label = OpenUIElements.PlainLabel("<size=400>big</size>", "x");
            Assert.That(label.enableRichText, Is.False);
            Assert.That(label.ClassListContains(OpenUIElements.TextClassName), Is.True);
            Assert.That(label.ClassListContains("x"), Is.True);
            Assert.That(OpenUIElements.PlainTextField().Q<TextElement>().enableRichText, Is.False);

            _view.RenderTree(S("root", "TestStack", ("children", List("<b>not bold</b>"))), false);
            var text = (Label)StackRoot(_view)[0];
            Assert.That(text.enableRichText, Is.False);
            Assert.That(text.text, Is.EqualTo("<b>not bold</b>"));
        }

        // Nits.
        [Test]
        public void ActionFormStateIsASnapshot()
        {
            Attach();
            var events = new List<ActionEvent>();
            _view.ActionTriggered += events.Add;
            _view.RenderTree(Stack("root", S("f", "TestForm", ("name", "signup"), ("children", List(
                S("e", "TestInput", ("name", "email")),
                S("b", "TestButton", ("label", "Send")))))), false);

            var input = (TestInput)_view.Tree.Find("e");
            input.Field.value = "a";
            ((TestButton)_view.Tree.Find("b")).Click();
            input.Field.value = "b";

            Assert.That(events.Count, Is.EqualTo(1));
            Assert.That(events[0].FormName, Is.EqualTo("signup"));
            Assert.That(((OuiObject)((OuiObject)events[0].FormState["signup"])["email"])["value"], Is.EqualTo("a"));
        }

        [Test]
        public void ChangingLibraryDoesNotLeaveTheTreeOnADisposedSession()
        {
            var lib1 = (Library)Activator.CreateInstance(typeof(Library), true);
            var lib2 = (Library)Activator.CreateInstance(typeof(Library), true);
            _view.Library = lib1;
            var adapter = new OpenUISessionAdapter(new OpenUISession(lib1));
            _view.UseSession(adapter, owned: true);
            Assert.That(_view.Tree.Host, Is.SameAs(adapter));

            _view.Library = lib2;
            Assert.That(_view.ViewSession, Is.Null);
            Assert.That(_view.Tree.Host, Is.Not.SameAs(adapter));
            Assert.That(_view.Tree.Host, Is.Not.Null);
        }
    }
}
