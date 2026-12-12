using NUnit.Framework;
using OpenUI.Lang;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Kernel.K;

namespace OpenUI.UIToolkit.Tests.Kernel
{
    public class ReconcileTests
    {
        private Probe _probe;
        private OpenUIView _view;

        [SetUp]
        public void SetUp()
        {
            _probe = new Probe();
            _view = View(_probe);
        }

        private TestText TextOf(string statementId) => (TestText)_view.Tree.Find(statementId);

        [Test]
        public void GrowingTitleIsTheSameLabel()
        {
            _view.RenderTree(Stack("root", Text("title", "Mon")), true);
            var label = TextOf("title").Label;
            Assert.That(label.text, Is.EqualTo("Mon"));

            _view.RenderTree(Stack("root", Text("title", "Monthly")), true);
            _view.RenderTree(Stack("root", Text("title", "Monthly Revenue")), false);

            Assert.That(TextOf("title").Label, Is.SameAs(label));
            Assert.That(label.text, Is.EqualTo("Monthly Revenue"));
            Assert.That(_probe.Count(_probe.Creates, "title"), Is.EqualTo(1));
            Assert.That(_probe.Count(_probe.Updates, "title"), Is.EqualTo(3));
        }

        [Test]
        public void SiblingInsertedMidStreamLeavesOthersUntouched()
        {
            _view.RenderTree(Stack("root", Text("a", "A"), Text("c", "C")), true);
            var stack = StackRoot(_view);
            var a = stack[0];
            var c = stack[1];
            int updatesBefore = _probe.Count(_probe.Updates, "a") + _probe.Count(_probe.Updates, "c");

            _view.RenderTree(Stack("root", Text("a", "A"), Text("b", "B"), Text("c", "C")), true);

            Assert.That(stack.childCount, Is.EqualTo(3));
            Assert.That(stack[0], Is.SameAs(a));
            Assert.That(stack[2], Is.SameAs(c));
            Assert.That(((Label)stack[1]).text, Is.EqualTo("B"));
            Assert.That(_probe.Count(_probe.Creates, "b"), Is.EqualTo(1));
            Assert.That(_probe.Count(_probe.Updates, "a") + _probe.Count(_probe.Updates, "c"), Is.EqualTo(updatesBefore),
                "a and c render the same, so their Update must be skipped");
            Assert.That(_probe.TotalDisposes, Is.EqualTo(0));
        }

        [Test]
        public void UnkeyedSiblingsMatchByTypeAndPosition()
        {
            var t1 = I("TestText", ("text", "one"));
            _view.RenderTree(Stack("root", t1, I("TestInput", ("name", "x"))), true);
            var stack = StackRoot(_view);
            var label = stack[0];
            var input = stack[1];

            _view.RenderTree(Stack("root", I("TestText", ("text", "one!")), I("TestInput", ("name", "x")), I("TestText", ("text", "two"))), true);

            Assert.That(stack.childCount, Is.EqualTo(3));
            Assert.That(stack[0], Is.SameAs(label));
            Assert.That(((Label)label).text, Is.EqualTo("one!"));
            Assert.That(stack[1], Is.SameAs(input));
            Assert.That(((Label)stack[2]).text, Is.EqualTo("two"));
        }

        [Test]
        public void ComponentIdKeysInlineCalls()
        {
            ElementNode Card(string cid, string text) =>
                new ElementNode { TypeName = "TestText", ComponentId = cid, Props = Obj(("text", text)) };

            _view.RenderTree(Stack("root", Card("row.1", "x"), Card("row.2", "y")), true);
            var stack = StackRoot(_view);
            var second = stack[1];

            // row.1 disappears (e.g. a conditional): row.2 keeps its element even though its index changed.
            _view.RenderTree(Stack("root", Card("row.2", "y")), true);
            Assert.That(stack.childCount, Is.EqualTo(1));
            Assert.That(stack[0], Is.SameAs(second));
        }

        [Test]
        public void RemovingAStatementDisposesExactlyThatMount()
        {
            _view.RenderTree(Stack("root", Text("a", "A"), Text("b", "B"), Text("c", "C")), false);
            var stack = StackRoot(_view);
            var a = stack[0];
            var c = stack[2];

            _view.RenderTree(Stack("root", Text("a", "A"), Text("c", "C")), false);

            Assert.That(_probe.TotalDisposes, Is.EqualTo(1));
            Assert.That(_probe.Count(_probe.Disposes, "b"), Is.EqualTo(1));
            Assert.That(stack.childCount, Is.EqualTo(2));
            Assert.That(stack[0], Is.SameAs(a));
            Assert.That(stack[1], Is.SameAs(c));
        }

        [Test]
        public void DisposingAParentDisposesItsChildren()
        {
            _view.RenderTree(Stack("root", Stack("inner", Text("x", "X"), Text("y", "Y")), Text("z", "Z")), false);
            _view.RenderTree(Stack("root", Text("z", "Z")), false);
            Assert.That(_probe.Count(_probe.Disposes, "inner"), Is.EqualTo(1));
            Assert.That(_probe.Count(_probe.Disposes, "x"), Is.EqualTo(1));
            Assert.That(_probe.Count(_probe.Disposes, "y"), Is.EqualTo(1));
            Assert.That(_probe.Count(_probe.Disposes, "z"), Is.EqualTo(0));
            Assert.That(_view.Tree.MountCount, Is.EqualTo(2));
        }

        [Test]
        public void RendersSameSkipsUpdate()
        {
            ElementNode Tree(string bText) => Stack("root", Text("a", "A"), Text("b", bText), Stack("s", Text("c", "C")));

            _view.RenderTree(Tree("B"), true);
            Assert.That(_probe.TotalUpdates, Is.EqualTo(5));

            // Five passes with fresh but equal trees (what a re-parse produces) cost no Update at all.
            for (int i = 0; i < 5; i++)
            {
                var t = Tree("B");
                t.Partial = i % 2 == 0; // the partial flag is ignored
                _view.RenderTree(t, true);
            }
            Assert.That(_probe.TotalUpdates, Is.EqualTo(5));

            // One leaf changes: that leaf and its parent (whose children prop changed) update, nothing else.
            _view.RenderTree(Tree("B2"), true);
            Assert.That(_probe.Count(_probe.Updates, "b"), Is.EqualTo(2));
            Assert.That(_probe.Count(_probe.Updates, "root"), Is.EqualTo(2));
            Assert.That(_probe.Count(_probe.Updates, "a"), Is.EqualTo(1));
            Assert.That(_probe.Count(_probe.Updates, "s"), Is.EqualTo(1));
            Assert.That(_probe.Count(_probe.Updates, "c"), Is.EqualTo(1));
        }

        [Test]
        public void ForcedPassUpdatesEveryMount()
        {
            _view.RenderTree(Stack("root", Text("a", "A"), Text("b", "B")), false);
            _view.RenderTree(Stack("root", Text("a", "A"), Text("b", "B")), false, forceUpdate: true);
            Assert.That(_probe.TotalUpdates, Is.EqualTo(6));
        }

        [Test]
        public void SlotsFlattenNestedListsSkipNullsAndDrawPrimitives()
        {
            var tree = S("root", "TestStack", ("children", List(
                Text("a", "A"),
                null,
                List(Text("b", "B"), List(null, Text("c", "C"))),
                "plain text",
                42.0,
                Obj(("not", "an element")))));
            _view.RenderTree(tree, false);
            var stack = StackRoot(_view);
            Assert.That(stack.childCount, Is.EqualTo(5));
            Assert.That(((Label)stack[3]).text, Is.EqualTo("plain text"));
            Assert.That(((Label)stack[4]).text, Is.EqualTo("42"));
        }

        [Test]
        public void ReorderedKeyedChildrenMoveButKeepInstances()
        {
            _view.RenderTree(Stack("root", Text("a", "A"), Text("b", "B")), false);
            var stack = StackRoot(_view);
            var a = stack[0];
            var b = stack[1];
            _view.RenderTree(Stack("root", Text("b", "B"), Text("a", "A")), false);
            Assert.That(stack[0], Is.SameAs(b));
            Assert.That(stack[1], Is.SameAs(a));
            Assert.That(_probe.TotalDisposes, Is.EqualTo(0));
        }

        [Test]
        public void TypeChangeUnderTheSameKeyRemounts()
        {
            _view.RenderTree(Stack("root", S("x", "TestText", ("text", "hi"))), true);
            _view.RenderTree(Stack("root", S("x", "TestInput", ("name", "n"))), true);
            Assert.That(StackRoot(_view)[0], Is.InstanceOf<TextField>());
            Assert.That(_probe.TotalDisposes, Is.EqualTo(1));
        }

        [Test]
        public void NullRootWhileStreamingKeepsTheUi()
        {
            _view.RenderTree(Stack("root", Text("a", "A")), true);
            var stack = StackRoot(_view);
            _view.RenderTree(null, true);
            Assert.That(_view.Content[0], Is.SameAs(stack));
            _view.RenderTree(null, false);
            Assert.That(_view.Content.childCount, Is.EqualTo(0));
        }

        [Test]
        public void NewMountsGetTheEnterClassOnlyOnce()
        {
            _view.RenderTree(Stack("root", Text("a", "A")), true);
            var a = StackRoot(_view)[0];
            Assert.That(a.ClassListContains(NodeTree.EnterClassName), Is.True);
            Assert.That(a.ClassListContains(NodeTree.RevealClassName), Is.True);

            a.RemoveFromClassList(NodeTree.EnterClassName); // what the next frame does
            _view.RenderTree(Stack("root", Text("a", "AB"), Text("b", "B")), true);
            Assert.That(a.ClassListContains(NodeTree.EnterClassName), Is.False, "an updated element must not re-animate");
            Assert.That(StackRoot(_view)[1].ClassListContains(NodeTree.EnterClassName), Is.True);
        }

        [Test]
        public void ClearAnswerDisposesEverything()
        {
            _view.RenderTree(Stack("root", Text("a", "A"), Text("b", "B")), false);
            _view.ClearAnswer();
            Assert.That(_probe.TotalDisposes, Is.EqualTo(3));
            Assert.That(_view.Content.childCount, Is.EqualTo(0));
            Assert.That(_view.Tree.MountCount, Is.EqualTo(0));
        }
    }
}
