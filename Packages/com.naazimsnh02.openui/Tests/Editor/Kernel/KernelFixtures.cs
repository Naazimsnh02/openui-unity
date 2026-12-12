using System;
using System.Collections.Generic;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Kernel
{
    /// <summary>Counts lifecycle calls per component id so tests can assert what the reconciler did.</summary>
    internal sealed class Probe
    {
        public readonly Dictionary<string, int> Creates = new Dictionary<string, int>();
        public readonly Dictionary<string, int> Updates = new Dictionary<string, int>();
        public readonly Dictionary<string, int> Disposes = new Dictionary<string, int>();

        public int TotalUpdates
        {
            get
            {
                int n = 0;
                foreach (var v in Updates.Values) n += v;
                return n;
            }
        }

        public int TotalDisposes
        {
            get
            {
                int n = 0;
                foreach (var v in Disposes.Values) n += v;
                return n;
            }
        }

        public static void Bump(Dictionary<string, int> d, string key)
        {
            key ??= "(none)";
            d.TryGetValue(key, out var n);
            d[key] = n + 1;
        }

        public int Count(Dictionary<string, int> d, string key) => d.TryGetValue(key, out var n) ? n : 0;
    }

    internal abstract class ProbedComponent : OpenUIComponent
    {
        protected readonly Probe Probe;

        protected ProbedComponent(Probe probe)
        {
            Probe = probe;
        }

        protected string Id => Node?.StatementId ?? Node?.ComponentId ?? Node?.TypeName;

        protected sealed override VisualElement Create(RenderContext ctx)
        {
            Probe.Bump(Probe.Creates, Id);
            return Build(ctx);
        }

        protected sealed override void Update(Props props, RenderContext ctx)
        {
            Probe.Bump(Probe.Updates, Id);
            Apply(props, ctx);
        }

        protected override void OnUnmount() => Probe.Bump(Probe.Disposes, Id);

        protected abstract VisualElement Build(RenderContext ctx);
        protected abstract void Apply(Props props, RenderContext ctx);
    }

    /// <summary>TestStack(children): a column that renders its children slot.</summary>
    internal sealed class TestStack : ProbedComponent
    {
        private VisualElement _root;

        public TestStack(Probe probe) : base(probe) { }

        protected override VisualElement Build(RenderContext ctx)
        {
            _root = new VisualElement();
            _root.AddToClassList("test-stack");
            return _root;
        }

        protected override void Apply(Props props, RenderContext ctx) => ctx.RenderChildren(_root, props.Raw("children"));
    }

    /// <summary>TestForm(name, children): renders its children with form scoping.</summary>
    internal sealed class TestForm : ProbedComponent
    {
        private VisualElement _root;

        public TestForm(Probe probe) : base(probe) { }

        protected override VisualElement Build(RenderContext ctx) => _root = new VisualElement();

        protected override void Apply(Props props, RenderContext ctx) =>
            ctx.ForForm(props.String("name")).RenderChildren(_root, props.Raw("children"));
    }

    /// <summary>TestToggleHost(children): like a closed tab or accordion, it stops rendering its slot while hidden.</summary>
    internal sealed class TestToggleHost : ProbedComponent
    {
        private VisualElement _root;
        private RenderContext _ctx;
        private object _children;
        public bool Shown = true;

        public TestToggleHost(Probe probe) : base(probe) { }

        protected override VisualElement Build(RenderContext ctx)
        {
            _ctx = ctx;
            return _root = new VisualElement();
        }

        protected override void Apply(Props props, RenderContext ctx)
        {
            _children = props.Raw("children");
            if (Shown) ctx.RenderChildren(_root, _children);
        }

        public void SetShown(bool shown)
        {
            Shown = shown;
            _root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (shown) _ctx.RenderChildren(_root, _children);
        }
    }

    /// <summary>TestText(text): one Label. Throws in Update when text is "boom", in Create when text is "boom-create".</summary>
    internal sealed class TestText : ProbedComponent
    {
        public Label Label;

        public TestText(Probe probe) : base(probe) { }

        protected override VisualElement Build(RenderContext ctx)
        {
            if (Node?.Props?["text"] as string == "boom-create") throw new InvalidOperationException("create failed");
            Label = new Label();
            return Label;
        }

        protected override void Apply(Props props, RenderContext ctx)
        {
            var text = props.String("text", "");
            if (text == "boom") throw new InvalidOperationException("update failed");
            Label.text = text;
        }
    }

    /// <summary>TestInput(name, value): a TextField bound through ctx.Field, updated without stealing the caret.</summary>
    internal sealed class TestInput : ProbedComponent
    {
        public TextField Field;
        private RenderContext _ctx;
        private StateField _state;

        public TestInput(Probe probe) : base(probe) { }

        protected override VisualElement Build(RenderContext ctx)
        {
            _ctx = ctx;
            Field = new TextField();
            Field.RegisterValueChangedCallback(e => _state?.SetValue(e.newValue));
            return Field;
        }

        protected override void Apply(Props props, RenderContext ctx)
        {
            _state = ctx.Field(props.String("name", "input"), props.Raw("value"), "Input");
            var value = _state.Value as string ?? "";
            if (Field.value != value) Field.SetValueWithoutNotify(value);
            Field.SetEnabled(!ctx.IsStreaming);
        }
    }

    /// <summary>TestButton(label, action).</summary>
    internal sealed class TestButton : ProbedComponent
    {
        public Button Button;
        private RenderContext _ctx;
        private Props _props;

        public TestButton(Probe probe) : base(probe) { }

        protected override VisualElement Build(RenderContext ctx)
        {
            _ctx = ctx;
            Button = new Button(() => _ctx.Trigger(_props.String("label"), _props.Action("action")));
            return Button;
        }

        protected override void Apply(Props props, RenderContext ctx)
        {
            _props = props;
            Button.text = props.String("label", "");
        }

        public void Click() => _ctx.Trigger(_props.String("label"), _props.Action("action"));
    }

    internal static class K
    {
        public static ComponentRegistry Registry(Probe probe) =>
            new ComponentRegistry()
                .Register("TestStack", () => new TestStack(probe))
                .Register("TestForm", () => new TestForm(probe))
                .Register("TestText", () => new TestText(probe))
                .Register("TestInput", () => new TestInput(probe))
                .Register("TestButton", () => new TestButton(probe))
                .Register("TestToggleHost", () => new TestToggleHost(probe));

        public static OpenUIView View(Probe probe)
        {
            var view = new OpenUIView
            {
                Components = Registry(probe),
                ShowDiagnostics = false,
            };
            return view;
        }

        /// <summary>An element from a named statement.</summary>
        public static ElementNode S(string statementId, string type, params (string, object)[] props) =>
            new ElementNode { TypeName = type, StatementId = statementId, ComponentId = statementId, Props = Obj(props) };

        /// <summary>An inline element (no statement, no component id).</summary>
        public static ElementNode I(string type, params (string, object)[] props) =>
            new ElementNode { TypeName = type, Props = Obj(props) };

        public static ElementNode Text(string id, string text) => S(id, "TestText", ("text", text));

        public static ElementNode Stack(string id, params object[] children) =>
            S(id, "TestStack", ("children", new OuiList(children)));

        public static OuiObject Obj(params (string, object)[] props)
        {
            var o = new OuiObject();
            foreach (var (k, v) in props) o[k] = v;
            return o;
        }

        public static OuiList List(params object[] items) => new OuiList(items);

        public static VisualElement StackRoot(OpenUIView view) => view.Content[0];
    }
}
