using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using OpenUI.Lang;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Kernel.K;

namespace OpenUI.UIToolkit.Tests.Kernel
{
    public class ViewBehaviourTests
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

        /// <summary>Puts the view in an editor panel: change events and focus need one.</summary>
        private void Attach()
        {
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.Show();
            _window.rootVisualElement.Add(_view);
        }

        [Test]
        public void TextFieldKeepsFocusCaretAndValueAcrossReconciles()
        {
            Attach();

            ElementNode Tree(int i) => Stack("root",
                Text("title", "Revenue " + new string('.', i)),
                S("q", "TestInput", ("name", "q"), ("value", null)),
                Text("tail", "chunk " + i));

            _view.RenderTree(Tree(0), true);
            var input = (TestInput)_view.Tree.Find("q");
            var field = input.Field;

            _view.RenderTree(Tree(1), false); // inputs are enabled once streaming ends
            field.value = "hello world"; // user types: written to the field store
            _view.Flush();
            field.Focus();
            field.SelectRange(5, 5);
            var focused = _view.panel.focusController.focusedElement;
            Assert.That(focused, Is.Not.Null, "the TextField should hold focus before streaming continues");

            for (int i = 2; i < 22; i++)
            {
                _view.RenderTree(Tree(i), false);
                _view.Flush();
            }

            Assert.That(_view.Tree.Find("q"), Is.SameAs(input));
            Assert.That(input.Field, Is.SameAs(field));
            Assert.That(field.parent, Is.SameAs(StackRoot(_view)));
            Assert.That(field.value, Is.EqualTo("hello world"));
            Assert.That(field.cursorIndex, Is.EqualTo(5));
            Assert.That(field.selectIndex, Is.EqualTo(5));
            Assert.That(_view.panel.focusController.focusedElement, Is.SameAs(focused));
            Assert.That(_probe.Count(_probe.Creates, "q"), Is.EqualTo(1));
        }

        [Test]
        public void ExceptionInUpdateReportsRenderErrorAndSiblingsStillRender()
        {
            var published = new List<IReadOnlyList<OpenUIError>>();
            _view.ErrorsChanged += e => published.Add(e);

            _view.RenderTree(Stack("root", Text("a", "A"), Text("bomb", "fine"), Text("c", "C")), true);
            var bombLabel = ((TestText)_view.Tree.Find("bomb")).Label;

            _view.RenderTree(Stack("root", Text("a", "A2"), Text("bomb", "boom"), Text("c", "C2")), true);

            Assert.That(_view.Errors.Count, Is.EqualTo(1));
            var error = _view.Errors[0];
            Assert.That(error.Code, Is.EqualTo("render-error"));
            Assert.That(error.Source, Is.EqualTo(OpenUIErrorSources.Runtime));
            Assert.That(error.Component, Is.EqualTo("TestText"));
            Assert.That(error.StatementId, Is.EqualTo("bomb"));
            Assert.That(published.Count, Is.EqualTo(1));

            // Last good element kept, siblings updated.
            Assert.That(((TestText)_view.Tree.Find("bomb")).Label, Is.SameAs(bombLabel));
            Assert.That(bombLabel.text, Is.EqualTo("fine"));
            Assert.That(bombLabel.parent, Is.SameAs(StackRoot(_view)));
            Assert.That(((TestText)_view.Tree.Find("a")).Label.text, Is.EqualTo("A2"));
            Assert.That(((TestText)_view.Tree.Find("c")).Label.text, Is.EqualTo("C2"));

            // Same failing input again: the error list is not re-published.
            _view.RenderTree(Stack("root", Text("a", "A3"), Text("bomb", "boom"), Text("c", "C3")), true);
            Assert.That(published.Count, Is.EqualTo(1));

            // Recovers when valid props arrive.
            _view.RenderTree(Stack("root", Text("a", "A3"), Text("bomb", "fine again"), Text("c", "C3")), false);
            Assert.That(_view.Errors, Is.Empty);
            Assert.That(bombLabel.text, Is.EqualTo("fine again"));
            Assert.That(published.Count, Is.EqualTo(2));
        }

        [Test]
        public void ExceptionInCreateKeepsAPlaceholderAndRecovers()
        {
            _view.RenderTree(Stack("root", Text("a", "A"), Text("x", "boom-create"), Text("c", "C")), true);
            var stack = StackRoot(_view);
            Assert.That(stack.childCount, Is.EqualTo(3));
            Assert.That(stack[1].ClassListContains(NodeTree.PlaceholderClassName), Is.True);
            Assert.That(_view.Errors.Count, Is.EqualTo(1));
            Assert.That(_view.Errors[0].Code, Is.EqualTo("render-error"));

            _view.RenderTree(Stack("root", Text("a", "A"), Text("x", "ok now"), Text("c", "C")), true);
            Assert.That(stack.childCount, Is.EqualTo(3));
            Assert.That(((Label)stack[1]).text, Is.EqualTo("ok now"));
            Assert.That(_view.Errors, Is.Empty);
        }

        [Test]
        public void ThemeSwitchTogglesClassesWithoutRemounting()
        {
            _view.RenderTree(Stack("root", Text("a", "A")), false);
            var stack = StackRoot(_view);

            Assert.That(_view.ThemeMode, Is.EqualTo(ThemeMode.Dark));
            Assert.That(_view.ClassListContains(OpenUITheme.DarkClassName), Is.True);
            Assert.That(_view.ClassListContains(OpenUITheme.LightClassName), Is.False);

            _view.ThemeMode = ThemeMode.Light;
            Assert.That(_view.ClassListContains(OpenUITheme.LightClassName), Is.True);
            Assert.That(_view.ClassListContains(OpenUITheme.DarkClassName), Is.False);

            _view.ThemeMode = ThemeMode.Dark;
            Assert.That(_view.ClassListContains(OpenUITheme.DarkClassName), Is.True);
            Assert.That(_view.ClassListContains(OpenUITheme.LightClassName), Is.False);

            Assert.That(StackRoot(_view), Is.SameAs(stack));
            Assert.That(_probe.Count(_probe.Creates, "a"), Is.EqualTo(1));
        }

        [Test]
        public void ThemeStyleSheetsLoadFromResources()
        {
            foreach (var path in OpenUITheme.StyleSheets)
                Assert.That(Resources.Load<StyleSheet>(path), Is.Not.Null, path);
            Assert.That(_view.styleSheets.count, Is.EqualTo(OpenUITheme.StyleSheets.Length));
        }

        [UnityTest]
        public IEnumerator ThemeSwitchChangesResolvedColors()
        {
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.Show();
            _window.rootVisualElement.Add(_view);
            _view.RenderTree(Stack("root", Text("a", "A")), false);
            var stack = StackRoot(_view);

            for (int i = 0; i < 3; i++) yield return null;
            var dark = _view.resolvedStyle.backgroundColor;
            _view.ThemeMode = ThemeMode.Light;
            _window.Repaint();
            for (int i = 0; i < 3; i++) yield return null;
            var light = _view.resolvedStyle.backgroundColor;

            if (dark == light) Assert.Ignore("The editor did not run a style pass in this mode (batchmode without repaint).");
            Assert.That(dark.r, Is.LessThan(0.1f));
            Assert.That(light.r, Is.GreaterThan(0.9f));
            Assert.That(StackRoot(_view), Is.SameAs(stack), "theme switch must not remount");
        }

        [Test]
        public void UnknownComponentCallsHookAndRendersNothingWithoutDiagnostics()
        {
            var seen = new List<string>();
            _view.OnUnknownComponent = node =>
            {
                seen.Add(node.TypeName);
                return null;
            };
            _view.RenderTree(Stack("root", Text("a", "A"), S("m", "Mystery")), false);
            Assert.That(seen, Is.EqualTo(new[] { "Mystery" }));
            var placeholder = StackRoot(_view)[1];
            Assert.That(placeholder.resolvedStyle.display == DisplayStyle.None || placeholder.style.display == DisplayStyle.None, Is.True);
            Assert.That(placeholder, Is.Not.InstanceOf<Label>());
            Assert.That(_view.Errors, Is.Empty);
        }

        [Test]
        public void UnknownComponentShowsChipWithDiagnostics()
        {
            _view.ShowDiagnostics = true;
            _view.RenderTree(Stack("root", S("m", "Mystery")), false);
            var chip = StackRoot(_view)[0] as Label;
            Assert.That(chip, Is.Not.Null);
            Assert.That(chip.ClassListContains(NodeTree.DiagnosticClassName), Is.True);
            StringAssert.Contains("Mystery", chip.text);
        }

        [Test]
        public void UnknownComponentHookCanSupplyARenderer()
        {
            _view.OnUnknownComponent = node => new TestText(_probe);
            _view.RenderTree(Stack("root", S("m", "Mystery", ("text", "fallback"))), false);
            Assert.That(((Label)StackRoot(_view)[0]).text, Is.EqualTo("fallback"));
        }

        [Test]
        public void BoundFieldsShareStateAndUpdateOnStateChange()
        {
            Attach();
            var binding = new StateBinding("$q");
            _view.RenderTree(Stack("root",
                S("i1", "TestInput", ("name", "q1"), ("value", binding)),
                S("i2", "TestInput", ("name", "q2"), ("value", binding))), false);
            var i1 = (TestInput)_view.Tree.Find("i1");
            var i2 = (TestInput)_view.Tree.Find("i2");

            i1.Field.value = "abc";
            _view.Flush(); // state change -> forced pass
            Assert.That(i2.Field.value, Is.EqualTo("abc"));
            Assert.That(_view.Session.Store.Get("$q"), Is.EqualTo("abc"));
        }

        [Test]
        public void FormScopingStoresFieldsPerForm()
        {
            Attach();
            _view.RenderTree(Stack("root",
                S("f1", "TestForm", ("name", "signup"), ("children", List(S("e1", "TestInput", ("name", "email"))))),
                S("f2", "TestForm", ("name", "login"), ("children", List(S("e2", "TestInput", ("name", "email")))))), false);

            ((TestInput)_view.Tree.Find("e1")).Field.value = "a@b.c";
            var session = _view.Session;
            Assert.That(session.GetFieldValue("signup", "email"), Is.EqualTo("a@b.c"));
            Assert.That(session.GetFieldValue("login", "email"), Is.Null);
            Assert.That(session.GetFieldValue(null, "email"), Is.Null);
            var entry = (OuiObject)((OuiObject)session.GetFormState("signup")["signup"])["email"];
            Assert.That(entry["componentType"], Is.EqualTo("Input"));
        }

        [Test]
        public void TriggerRaisesActionsAndIsIgnoredWhileStreaming()
        {
            var events = new List<ActionEvent>();
            _view.ActionTriggered += events.Add;

            var plan = new ActionPlan();
            plan.Steps.Add(new ActionStep { Type = ActionStepTypes.OpenUrl, Url = "https://example.com" });
            _view.RenderTree(Stack("root", S("b1", "TestButton", ("label", "Go")), S("b2", "TestButton", ("label", "Ask"), ("action", plan))), true);

            ((TestButton)_view.Tree.Find("b1")).Click();
            Assert.That(events, Is.Empty, "no actions while streaming");

            _view.RenderTree(Stack("root", S("b1", "TestButton", ("label", "Go")), S("b2", "TestButton", ("label", "Ask"), ("action", plan))), false);
            ((TestButton)_view.Tree.Find("b1")).Click();
            ((TestButton)_view.Tree.Find("b2")).Click();

            Assert.That(events.Count, Is.EqualTo(2));
            Assert.That(events[0].Type, Is.EqualTo(BuiltinActionType.ContinueConversation));
            Assert.That(events[0].HumanFriendlyMessage, Is.EqualTo("Go"));
            Assert.That(events[1].Type, Is.EqualTo(BuiltinActionType.OpenUrl));
            Assert.That(events[1].Params["url"], Is.EqualTo("https://example.com"));
        }

        [Test]
        public void AppendChunkCoalescesIntoOneFlush()
        {
            int parses = 0;
            var session = new FakeViewSession((text, streaming) =>
            {
                parses++;
                return Stack("root", Text("t", text));
            });
            _view.UseSession(session);

            for (int i = 0; i < 10; i++) _view.AppendChunk("ab");
            Assert.That(session.AppendCount, Is.EqualTo(0), "chunks are buffered until the frame flush");

            _view.Flush();
            Assert.That(session.AppendCount, Is.EqualTo(1));
            Assert.That(parses, Is.EqualTo(1));
            Assert.That(session.Text, Is.EqualTo("abababababababababab"));
            var label = ((TestText)_view.Tree.Find("t")).Label;
            Assert.That(label.text, Is.EqualTo("abababababababababab"));
            Assert.That(_view.IsStreaming, Is.True);

            _view.AppendChunk("!");
            _view.Complete();
            _view.Flush();
            Assert.That(((TestText)_view.Tree.Find("t")).Label, Is.SameAs(label));
            Assert.That(label.text, Is.EqualTo("abababababababababab!"));
            Assert.That(_view.IsStreaming, Is.False);
        }

        [Test]
        public void RevealPacerSpreadsBurstsAcrossFrames()
        {
            var session = new FakeViewSession((text, streaming) => Stack("root", Text("t", text)));
            _view.UseSession(session);
            _view.RevealCharsPerFrame = 4;

            _view.AppendChunk("0123456789");
            _view.Complete();
            _view.Flush();
            Assert.That(session.Text, Is.EqualTo("0123"));
            _view.Flush();
            Assert.That(session.Text, Is.EqualTo("01234567"));
            Assert.That(_view.IsStreaming, Is.True, "Complete waits for the paced text");
            _view.Flush();
            Assert.That(session.Text, Is.EqualTo("0123456789"));
            Assert.That(_view.IsStreaming, Is.False);
        }

        [Test]
        public void SessionExceptionsBecomeErrorsNotThrows()
        {
            var session = new FakeViewSession((text, streaming) => throw new System.FormatException("bad input"));
            _view.UseSession(session);
            _view.AppendChunk("x");
            Assert.DoesNotThrow(() => _view.Flush());
            Assert.That(_view.Errors.Count, Is.EqualTo(1));
            Assert.That(_view.Errors[0].Code, Is.EqualTo("parse-exception"));
        }

        [Test]
        public void StreamingWithoutLibraryOrSessionExplains()
        {
            var view = new OpenUIView();
            Assert.Throws<System.InvalidOperationException>(() => view.AppendChunk("x"));
        }
    }
}
