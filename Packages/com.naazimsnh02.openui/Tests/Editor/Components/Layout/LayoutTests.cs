using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Components.D1;

namespace OpenUI.UIToolkit.Tests.Components
{
    public class LayoutTests
    {
        [SetUp]
        public void SetUp() => ErrorBoundary.LogExceptions = false;

        [TearDown]
        public void TearDown() => ErrorBoundary.LogExceptions = true;

        // Stack ----------------------------------------------------------------------------------

        [Test]
        public void StackMountsChildrenAndMapsFlexProps()
        {
            var view = View();
            view.RenderTree(S("s", "Stack", ("children", L(Text("a", "A"), Text("b", "B"))), ("direction", "row"), ("gap", "l"), ("align", "center"), ("justify", "between"), ("wrap", true)), false);
            AssertNoErrors(view);
            var stack = Find<StackComponent>(view, "s");
            Assert.That(stack.Content.childCount, Is.EqualTo(2));
            Assert.That(stack.Content.ClassListContains("oui-flex--row"), Is.True);
            Assert.That(stack.Content.ClassListContains("oui-gap-l"), Is.True);
            Assert.That(stack.Content.ClassListContains("oui-flex--align-center"), Is.True);
            Assert.That(stack.Content.ClassListContains("oui-flex--justify-start"), Is.True, "wrap + between is start, as react-ui");
            Assert.That(stack.Content.ClassListContains("oui-flex--wrap"), Is.True);
        }

        [Test]
        public void StackUpdatesInPlace()
        {
            var view = View();
            view.RenderTree(S("s", "Stack", ("children", L(Text("a", "A")))), true);
            var stack = Find<StackComponent>(view, "s");
            var root = stack.Root;
            var first = stack.Content[0];
            view.RenderTree(S("s", "Stack", ("children", L(Text("a", "A"), Text("b", "B"))), ("gap", "xs")), false);
            Assert.That(Find<StackComponent>(view, "s"), Is.SameAs(stack));
            Assert.That(stack.Root, Is.SameAs(root));
            Assert.That(stack.Content[0], Is.SameAs(first));
            Assert.That(stack.Content.childCount, Is.EqualTo(2));
            Assert.That(stack.Content.ClassListContains("oui-gap-xs"), Is.True);
            Assert.That(stack.Content.ClassListContains("oui-gap-m"), Is.False);
        }

        [Test]
        public void StackAndSeparatorTolerateMissingProps()
        {
            var view = View();
            view.RenderTree(S("s", "Stack", ("children", L(null, S("sep", "Separator", ("orientation", null))))), true);
            AssertNoErrors(view);
            var sep = Find<SeparatorComponent>(view, "sep");
            Assert.That(sep.Root.ClassListContains("oui-layout-separator--horizontal"), Is.True);
            view.RenderTree(S("s", "Stack", ("children", L(S("sep", "Separator", ("orientation", "vertical"))))), false);
            Assert.That(Find<SeparatorComponent>(view, "sep"), Is.SameAs(sep));
            Assert.That(sep.Root.ClassListContains("oui-layout-separator--vertical"), Is.True);
            Assert.That(Find<StackComponent>(view, "s").Content.ClassListContains("oui-gap-m"), Is.True, "default gap");
        }

        // Tabs -----------------------------------------------------------------------------------

        private static ElementNode Tab(string id, string value, string trigger, params object[] content) =>
            S(id, "TabItem", ("value", value), ("trigger", trigger), ("content", L(content)));

        [Test]
        public void TabsShowFirstTabAndSwitchOnClick()
        {
            var view = View();
            view.RenderTree(S("t", "Tabs", ("items", L(Tab("t1", "a", "Alpha", Text("x", "one")), Tab("t2", "b", "Beta", Text("y", "two"))))), false);
            AssertNoErrors(view);
            var tabs = Find<TabsComponent>(view, "t");
            Assert.That(tabs.Triggers.Count, Is.EqualTo(2));
            Assert.That(tabs.Triggers[1].text, Is.EqualTo("Beta"));
            Assert.That(tabs.SelectedIndex, Is.EqualTo(0));
            Assert.That(view.Tree.Find("x"), Is.Not.Null);
            Assert.That(view.Tree.Find("y"), Is.Null, "inactive tab content is not mounted");

            tabs.Select(1, true);
            Assert.That(tabs.SelectedIndex, Is.EqualTo(1));
            Assert.That(view.Tree.Find("y"), Is.Not.Null);
            Assert.That(view.Tree.Find("x"), Is.Null);
            Assert.That(tabs.Triggers[1].ClassListContains(TabsComponent.ActiveTriggerUssClassName), Is.True);
        }

        [Test]
        public void TabsUpdateInPlaceAndFollowTheStreamingTab()
        {
            var view = View();
            view.RenderTree(S("t", "Tabs", ("items", L(Tab("t1", "a", "Al", Text("x", "one"))))), true);
            var tabs = Find<TabsComponent>(view, "t");
            var trigger = tabs.Triggers[0];
            view.RenderTree(S("t", "Tabs", ("items", L(Tab("t1", "a", "Alpha", Text("x", "one")), Tab("t2", "b", "Beta", Text("y", "tw"))))), true);
            Assert.That(Find<TabsComponent>(view, "t"), Is.SameAs(tabs));
            Assert.That(tabs.Triggers[0], Is.SameAs(trigger));
            Assert.That(trigger.text, Is.EqualTo("Alpha"));
            Assert.That(tabs.SelectedIndex, Is.EqualTo(1), "follows the tab that is streaming");
            tabs.Select(0, true);
            view.RenderTree(S("t", "Tabs", ("items", L(Tab("t1", "a", "Alpha", Text("x", "one")), Tab("t2", "b", "Beta", Text("y", "two!"))))), true);
            Assert.That(tabs.SelectedIndex, Is.EqualTo(0), "user choice wins");
        }

        [Test]
        public void TabsTolerateMissingItems()
        {
            var view = View();
            view.RenderTree(S("t", "Tabs", ("items", null)), true);
            AssertNoErrors(view);
            view.RenderTree(S("t", "Tabs", ("items", L(S("t1", "TabItem", ("value", "a"))))), true);
            AssertNoErrors(view);
            Assert.That(Find<TabsComponent>(view, "t").Triggers[0].text, Is.EqualTo("a"));
        }

        // Accordion ------------------------------------------------------------------------------

        private static ElementNode Section(string id, string trigger, params object[] content) =>
            S(id, "AccordionItem", ("value", id), ("trigger", trigger), ("content", L(content)));

        [Test]
        public void AccordionOpensFirstAndToggles()
        {
            var view = View();
            view.RenderTree(S("acc", "Accordion", ("items", L(Section("s1", "One", Text("x", "1")), Section("s2", "Two", Text("y", "2"))))), false);
            AssertNoErrors(view);
            var acc = Find<AccordionComponent>(view, "acc");
            Assert.That(acc.SectionCount, Is.EqualTo(2));
            Assert.That(acc.OpenIndex, Is.EqualTo(0));
            Assert.That(view.Tree.Find("x"), Is.Not.Null);
            Assert.That(view.Tree.Find("y"), Is.Null);
            acc.Toggle(1);
            Assert.That(acc.OpenIndex, Is.EqualTo(1));
            Assert.That(view.Tree.Find("x"), Is.Null);
            Assert.That(view.Tree.Find("y"), Is.Not.Null);
            acc.Toggle(1);
            Assert.That(acc.OpenIndex, Is.EqualTo(-1), "collapsible");
        }

        [Test]
        public void AccordionUpdatesInPlaceAndOpensNewestWhileStreaming()
        {
            var view = View();
            view.RenderTree(S("acc", "Accordion", ("items", L(Section("s1", "On", Text("x", "1"))))), true);
            var acc = Find<AccordionComponent>(view, "acc");
            var trigger = acc.TriggerAt(0);
            view.RenderTree(S("acc", "Accordion", ("items", L(Section("s1", "One", Text("x", "1")), Section("s2", "Two")))), true);
            Assert.That(acc.TriggerAt(0), Is.SameAs(trigger));
            Assert.That(acc.OpenIndex, Is.EqualTo(1));
            view.RenderTree(S("acc", "Accordion", ("items", null)), false);
            AssertNoErrors(view);
            Assert.That(acc.SectionCount, Is.EqualTo(0));
        }

        // Steps ----------------------------------------------------------------------------------

        [Test]
        public void StepsNumberItemsAndUpdateInPlace()
        {
            var view = View();
            view.RenderTree(S("st", "Steps", ("items", L(I("StepsItem", ("title", "Install"), ("details", "Run `npm i`"))))), true);
            var steps = Find<StepsComponent>(view, "st");
            var first = steps.StepAt(0);
            view.RenderTree(S("st", "Steps", ("items", L(I("StepsItem", ("title", "Install it"), ("details", "Run `npm i`")), I("StepsItem", ("title", "Run"), ("details", null))))), false);
            AssertNoErrors(view);
            Assert.That(steps.StepCount, Is.EqualTo(2));
            Assert.That(steps.StepAt(0), Is.SameAs(first));
            Assert.That(first.Title.text, Is.EqualTo("Install it"));
            Assert.That(steps.StepAt(1).Badge.text, Is.EqualTo("2"));
            Assert.That(steps.StepAt(1).Details.style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        // Carousel -------------------------------------------------------------------------------

        [Test]
        public void CarouselMountsSlidesInPlace()
        {
            var view = View();
            view.RenderTree(S("c", "Carousel", ("children", L(L(Text("a", "A")))), ("variant", "sunk")), true);
            var carousel = Find<CarouselComponent>(view, "c");
            var firstSlide = carousel.SlideAt(0);
            var a = view.Tree.Find("a");
            view.RenderTree(S("c", "Carousel", ("children", L(L(Text("a", "A")), L(Text("b", "B"), Text("b2", "B2")), null))), false);
            AssertNoErrors(view);
            Assert.That(carousel.SlideCount, Is.EqualTo(2));
            Assert.That(carousel.SlideAt(0), Is.SameAs(firstSlide));
            Assert.That(view.Tree.Find("a"), Is.SameAs(a));
            Assert.That(carousel.SlideAt(1).childCount, Is.EqualTo(2));
            Assert.That(carousel.Root.ClassListContains("oui-carousel--card"), Is.True);
            Assert.DoesNotThrow(() => carousel.Step(1));
            Assert.DoesNotThrow(() => carousel.Step(-1));
        }

        [Test]
        public void CarouselToleratesMissingChildren()
        {
            var view = View();
            view.RenderTree(S("c", "Carousel", ("children", null)), true);
            AssertNoErrors(view);
            Assert.That(Find<CarouselComponent>(view, "c").SlideCount, Is.EqualTo(0));
        }

        // Modal ----------------------------------------------------------------------------------

        [Test]
        public void ModalFollowsItsBindingAndWritesFalseOnClose()
        {
            var view = View();
            ElementNode Tree(string title) => S("root", "Stack", ("children", L(
                S("m", "Modal", ("title", title), ("open", new StateBinding("$open")), ("children", L(Text("body", "Hello"))), ("size", "lg")))));
            view.RenderTree(Tree("Edit"), false);
            AssertNoErrors(view);
            var modal = Find<ModalComponent>(view, "m");
            Assert.That(modal.IsOpen, Is.False);
            Assert.That(view.Tree.Find("body"), Is.Null);

            SetBinding(view, "$open", true);
            Assert.That(modal.IsOpen, Is.True);
            Assert.That(view.Tree.Find("body"), Is.Not.Null);
            Assert.That(modal.OverlayElement.Q(className: "oui-modal--lg"), Is.Not.Null);

            view.RenderTree(Tree("Edit contact"), false);
            Assert.That(Find<ModalComponent>(view, "m"), Is.SameAs(modal));
            Assert.That(modal.Title.text, Is.EqualTo("Edit contact"));

            modal.Close();
            view.Flush();
            Assert.That(Binding(view, "$open"), Is.EqualTo(false));
            Assert.That(modal.IsOpen, Is.False);
            Assert.That(view.Tree.Find("body"), Is.Null);
        }

        [Test]
        public void ModalToleratesMissingProps()
        {
            var view = View();
            view.RenderTree(S("m", "Modal", ("title", null)), true);
            AssertNoErrors(view);
            Assert.That(Find<ModalComponent>(view, "m").IsOpen, Is.False);
            view.RenderTree(S("m", "Modal", ("title", "T"), ("open", true), ("children", L(Text("x", "x")))), false);
            Assert.That(Find<ModalComponent>(view, "m").IsOpen, Is.True);
            Find<ModalComponent>(view, "m").Close();
            Assert.That(Find<ModalComponent>(view, "m").IsOpen, Is.False);
        }

        [Test]
        public void ItemsRenderStandalone()
        {
            var view = View();
            view.RenderTree(S("root", "Stack", ("children", L(
                S("ti", "TabItem", ("value", "a"), ("trigger", "A"), ("content", L(Text("x", "x")))),
                S("ai", "AccordionItem", ("value", "b"), ("trigger", "B"), ("content", null)),
                S("si", "StepsItem", ("title", "T"), ("details", "D"))))), false);
            AssertNoErrors(view);
            Assert.That(view.Tree.Find("x"), Is.Not.Null);
            Assert.That(view.Tree.Find("si"), Is.InstanceOf<StepsItemComponent>());
        }
    }
}
