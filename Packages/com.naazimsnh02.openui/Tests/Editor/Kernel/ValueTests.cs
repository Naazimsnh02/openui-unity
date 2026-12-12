using System.Collections.Generic;
using NUnit.Framework;
using OpenUI.Lang;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Kernel.K;

namespace OpenUI.UIToolkit.Tests.Kernel
{
    public enum TestSize
    {
        Small,
        Medium,
        LargeHeavy,
    }

    public class PropsTests
    {
        private static Props P(params (string, object)[] props) => new Props(Obj(props));

        [Test]
        public void DefaultPropsDoesNotThrow()
        {
            var p = default(Props);
            Assert.That(p.String("x"), Is.Null);
            Assert.That(p.Number("x"), Is.Null);
            Assert.That(p.Bool("x", true), Is.True);
            Assert.That(p.List("x"), Is.Empty);
            Assert.That(p.Elements("x"), Is.Empty);
            Assert.That(p.Action("x"), Is.Null);
            Assert.That(p.Has("x"), Is.False);
        }

        [Test]
        public void StringConversions()
        {
            var p = P(("s", "hi"), ("n", 3.0), ("f", 2.5), ("b", true), ("nul", null), ("o", Obj()));
            Assert.That(p.String("s"), Is.EqualTo("hi"));
            Assert.That(p.String("n"), Is.EqualTo("3"));
            Assert.That(p.String("f"), Is.EqualTo("2.5"));
            Assert.That(p.String("b"), Is.EqualTo("true"));
            Assert.That(p.String("nul", "fb"), Is.EqualTo("fb"));
            Assert.That(p.String("missing", "fb"), Is.EqualTo("fb"));
            Assert.That(p.String("o", "fb"), Is.EqualTo("fb"));
            Assert.That(Props.FormatNumber(-0.0), Is.EqualTo("0"));
            Assert.That(Props.FormatNumber(1e-7), Is.EqualTo("1e-7"));
        }

        [Test]
        public void NumberConversions()
        {
            var p = P(("d", 1.5), ("i", 7), ("s", " 2.25 "), ("bad", "abc"), ("b", true));
            Assert.That(p.Number("d"), Is.EqualTo(1.5));
            Assert.That(p.Number("i"), Is.EqualTo(7.0));
            Assert.That(p.Number("s"), Is.EqualTo(2.25));
            Assert.That(p.Number("bad"), Is.Null);
            Assert.That(p.Number("b"), Is.EqualTo(1.0));
            Assert.That(p.Number("missing"), Is.Null);
            Assert.That(p.Number("missing", 9), Is.EqualTo(9.0));
        }

        [Test]
        public void BoolConversions()
        {
            var p = P(("t", true), ("f", false), ("st", "true"), ("sf", "FALSE"), ("n", 1.0));
            Assert.That(p.Bool("t"), Is.True);
            Assert.That(p.Bool("f", true), Is.False);
            Assert.That(p.Bool("st"), Is.True);
            Assert.That(p.Bool("sf", true), Is.False);
            Assert.That(p.Bool("n"), Is.False);
            Assert.That(p.Bool("missing", true), Is.True);
        }

        [Test]
        public void EnumMapsKebabCase()
        {
            var p = P(("a", "large-heavy"), ("b", "small"), ("c", "nope"), ("d", "Medium"), ("e", 3.0));
            Assert.That(p.Enum("a", TestSize.Small), Is.EqualTo(TestSize.LargeHeavy));
            Assert.That(p.Enum("b", TestSize.Medium), Is.EqualTo(TestSize.Small));
            Assert.That(p.Enum("c", TestSize.Medium), Is.EqualTo(TestSize.Medium));
            Assert.That(p.Enum("d", TestSize.Small), Is.EqualTo(TestSize.Medium));
            Assert.That(p.Enum("e", TestSize.Small), Is.EqualTo(TestSize.Small), "numbers are not enum names");
            Assert.That(Props.KebabToPascal("x-y_z"), Is.EqualTo("XYZ"));
        }

        [Test]
        public void ListElementsActionAndRaw()
        {
            var a = Text("a", "A");
            var b = Text("b", "B");
            var plan = new ActionPlan();
            var binding = new StateBinding("$v");
            var p = P(("list", List(1.0, "x", null)), ("one", "solo"), ("els", List(a, null, List(b, "text"))),
                ("el", a), ("act", plan), ("bind", binding), ("obj", Obj(("k", 1.0))));

            Assert.That(p.List("list"), Is.EqualTo(new object[] { 1.0, "x", null }));
            Assert.That(p.List("one"), Is.EqualTo(new object[] { "solo" }));
            Assert.That(p.List("missing"), Is.Empty);
            Assert.That(p.Elements("els"), Is.EqualTo(new[] { a, b }));
            Assert.That(p.Elements("el"), Is.EqualTo(new[] { a }));
            Assert.That(p.Elements("list"), Is.Empty);
            Assert.That(p.Action("act"), Is.SameAs(plan));
            Assert.That(p.Action("el"), Is.Null);
            Assert.That(p.Binding("bind"), Is.SameAs(binding));
            Assert.That(p.Object("obj")["k"], Is.EqualTo(1.0));
            Assert.That(p.Raw("el"), Is.SameAs(a));
        }
    }

    public class RendersSameTests
    {
        [Test]
        public void Primitives()
        {
            Assert.That(RendersSame.Check(null, null), Is.True);
            Assert.That(RendersSame.Check(1.0, 1.0), Is.True);
            Assert.That(RendersSame.Check(1.0, 1), Is.True);
            Assert.That(RendersSame.Check(double.NaN, double.NaN), Is.True);
            Assert.That(RendersSame.Check(0.0, -0.0), Is.False);
            Assert.That(RendersSame.Check("a", "a"), Is.True);
            Assert.That(RendersSame.Check("1", 1.0), Is.False);
            Assert.That(RendersSame.Check(true, true), Is.True);
            Assert.That(RendersSame.Check(null, false), Is.False);
        }

        [Test]
        public void ElementsCompareWhatRenderersRead()
        {
            var a = Stack("root", Text("t", "x"));
            var b = Stack("root", Text("t", "x"));
            b.Partial = true;
            Assert.That(RendersSame.Check(a, b), Is.True, "partial is ignored");

            var c = Stack("root", Text("t", "y"));
            Assert.That(RendersSame.Check(a, c), Is.False);

            var d = Stack("root", Text("t", "x"));
            d.ComponentId = "other";
            Assert.That(RendersSame.Check(a, d), Is.False);
        }

        [Test]
        public void ObjectKeyOrderMatters()
        {
            var x = Obj(("a", 1.0), ("b", 2.0));
            var y = Obj(("b", 2.0), ("a", 1.0));
            Assert.That(RendersSame.Check(x, y), Is.False);
            Assert.That(RendersSame.Check(x, Obj(("a", 1.0), ("b", 2.0))), Is.True);
            Assert.That(RendersSame.Check(List(1.0, List("a")), List(1.0, List("a"))), Is.True);
            Assert.That(RendersSame.Check(List(1.0), List(1.0, 2.0)), Is.False);
            Assert.That(RendersSame.Check(List(), Obj()), Is.False);
        }

        [Test]
        public void ActionPlansAndBindingsCompareStructurally()
        {
            ActionPlan Plan(string url)
            {
                var p = new ActionPlan();
                p.Steps.Add(new ActionStep { Type = ActionStepTypes.OpenUrl, Url = url });
                return p;
            }

            Assert.That(RendersSame.Check(Plan("https://a"), Plan("https://a")), Is.True);
            Assert.That(RendersSame.Check(Plan("https://a"), Plan("https://b")), Is.False);
            Assert.That(RendersSame.Check(new StateBinding("$x"), new StateBinding("$x")), Is.True);
            Assert.That(RendersSame.Check(new StateBinding("$x"), new StateBinding("$y")), Is.False);
            Assert.That(RendersSame.Check(new object(), new object()), Is.False, "other instances compare by identity");
        }

        [Test]
        public void DeepCyclesTerminate()
        {
            var a = new OuiList();
            a.Add(a);
            var b = new OuiList();
            b.Add(b);
            Assert.That(RendersSame.Check(a, b), Is.False);
        }
    }

    public class RevealPacerTests
    {
        [Test]
        public void OffReleasesEverything()
        {
            var p = new RevealPacer();
            p.Push("abc");
            p.Push("def");
            Assert.That(p.Take(), Is.EqualTo("abcdef"));
            Assert.That(p.HasPending, Is.False);
        }

        [Test]
        public void PacesAndSpeedsUpWithBacklog()
        {
            var p = new RevealPacer { CharsPerFrame = 2, MaxLagFrames = 10 };
            p.Push("abcdef");
            Assert.That(p.Take(), Is.EqualTo("ab"));
            p.Push(new string('x', 200));
            Assert.That(p.Take().Length, Is.EqualTo(21), "backlog of 204 drains within 10 frames");
        }

        [Test]
        public void NeverSplitsSurrogatePairs()
        {
            var p = new RevealPacer { CharsPerFrame = 1 };
            p.Push("😀a");
            Assert.That(p.Take(), Is.EqualTo("😀"));
            Assert.That(p.Take(), Is.EqualTo("a"));
        }
    }

    public class TypedComponentTests
    {
        [OpenUIComponent("Gauge", "Shows a value")]
        public sealed class Gauge : TypedComponent<Gauge.Args>
        {
            public sealed class Args
            {
                [Prop(0, Required = true, Description = "Label")] public string label;
                [Prop(1)] public double? value;
                [Prop(2)] public int steps;
                [Prop(3)] public TestSize size;
                [Prop(4)] public bool compact;
                [Prop(5)] public ActionPlan onClick;
                [Prop(6)] public IReadOnlyList<ElementNode> children;
                [Prop(7, Name = "tags")] public List<string> Tags { get; set; }
                [Prop(8)] public StateBinding bound;
            }

            public static Args Last;
            private Label _label;

            protected override VisualElement Create(RenderContext ctx) => _label = new Label();

            protected override void Update(Args a, RenderContext ctx)
            {
                Last = a;
                _label.text = a.label;
            }
        }

        [Test]
        public void MembersAreDescribedInPositionalOrder()
        {
            var members = PropMapper<Gauge.Args>.Members;
            Assert.That(members.Count, Is.EqualTo(9));
            Assert.That(members[0].Name, Is.EqualTo("label"));
            Assert.That(members[0].Required, Is.True);
            Assert.That(members[0].Description, Is.EqualTo("Label"));
            Assert.That(members[7].Name, Is.EqualTo("tags"));
        }

        [Test]
        public void PropsMapToArgs()
        {
            var plan = new ActionPlan();
            var child = Text("c", "C");
            var binding = new StateBinding("$g");
            var props = new Props(Obj(("label", "Speed"), ("value", 4.5), ("steps", 3.0), ("size", "large-heavy"),
                ("compact", true), ("onClick", plan), ("children", List(child, null)), ("tags", List("a", 1.0)), ("bound", binding)));

            var a = PropMapper<Gauge.Args>.Map(props);
            Assert.That(a.label, Is.EqualTo("Speed"));
            Assert.That(a.value, Is.EqualTo(4.5));
            Assert.That(a.steps, Is.EqualTo(3));
            Assert.That(a.size, Is.EqualTo(TestSize.LargeHeavy));
            Assert.That(a.compact, Is.True);
            Assert.That(a.onClick, Is.SameAs(plan));
            Assert.That(a.children, Is.EqualTo(new[] { child }));
            Assert.That(a.Tags, Is.EqualTo(new[] { "a", "1" }));
            Assert.That(a.bound, Is.SameAs(binding));
        }

        [Test]
        public void MissingOrWrongTypedPropsLeaveDefaults()
        {
            var a = PropMapper<Gauge.Args>.Map(new Props(Obj(("label", null), ("value", "n/a"), ("size", "huge"))));
            Assert.That(a.label, Is.Null);
            Assert.That(a.value, Is.Null);
            Assert.That(a.size, Is.EqualTo(TestSize.Small));
            Assert.That(a.children, Is.Null);
        }

        [Test]
        public void RegistersByAttributeAndRendersInAView()
        {
            var registry = new ComponentRegistry().Register<Gauge>();
            Assert.That(registry.Contains("Gauge"), Is.True);
            var view = new OpenUIView { Components = registry };
            view.RenderTree(S("g", "Gauge", ("label", "Fuel"), ("value", 0.5)), false);
            Assert.That(((Label)view.Content[0]).text, Is.EqualTo("Fuel"));
            Assert.That(Gauge.Last.value, Is.EqualTo(0.5));
        }
    }
}
