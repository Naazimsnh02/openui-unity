using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenUI.Lang;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Kernel
{
    /// <summary>OpenUIView streaming real programs through OpenUISession (via OpenUISessionAdapter).</summary>
    public class SessionViewTests
    {
        private const string SpecResource = "OpenUI/openui-library.spec";
        private const string Recording = "tests-data/recordings/signup-form.oui";

        /// <summary>Stand-in renderer: draws every element-valued prop as a child slot; Form scopes its fields.</summary>
        private sealed class StandIn : OpenUIComponent
        {
            private readonly Dictionary<string, VisualElement> _slots = new Dictionary<string, VisualElement>();
            private VisualElement _root;

            protected override VisualElement Create(RenderContext ctx) => _root = new VisualElement();

            protected override void Update(Props props, RenderContext ctx)
            {
                var childCtx = Node.TypeName == "Form" ? ctx.ForForm(props.String("name")) : ctx;
                foreach (var kv in props.Values)
                {
                    if (!HasElements(kv.Value)) continue;
                    if (!_slots.TryGetValue(kv.Key, out var slot))
                    {
                        slot = new VisualElement { name = kv.Key };
                        _slots[kv.Key] = slot;
                        _root.Add(slot);
                    }
                    childCtx.RenderChildren(slot, kv.Value);
                }
            }

            private static bool HasElements(object v)
            {
                if (v is ElementNode) return true;
                if (v is OuiList list)
                    foreach (var item in list)
                        if (HasElements(item)) return true;
                return false;
            }
        }

        /// <summary>Stand-in Input: a TextField bound through ctx.Field, recorded by field name for the test.</summary>
        private sealed class TestInput : OpenUIComponent
        {
            public static readonly Dictionary<string, (StateField field, TextField text, string form)> Fields =
                new Dictionary<string, (StateField, TextField, string)>();

            private TextField _text;
            private StateField _field;

            protected override VisualElement Create(RenderContext ctx)
            {
                _text = new TextField();
                _text.RegisterValueChangedCallback(e => _field?.SetValue(e.newValue));
                return _text;
            }

            protected override void Update(Props props, RenderContext ctx)
            {
                var name = props.String("name");
                _field = ctx.Field(name, props.Raw("value"), "input");
                _text.SetValueWithoutNotify(_field.Value as string ?? "");
                _text.SetEnabled(!ctx.IsStreaming);
                Fields[name] = (_field, _text, ctx.FormName);
            }
        }

        private static Library StandardLibrary()
        {
            var asset = Resources.Load<TextAsset>(SpecResource);
            if (asset == null) Assert.Ignore("Resources/" + SpecResource + " not found.");
            return Library.FromSpecJson(asset.text);
        }

        private static OpenUIView NewView(Library library)
        {
            var registry = new ComponentRegistry();
            foreach (var name in library.ComponentNames)
                registry.Register(name, () => new StandIn());
            registry.Register("Input", () => new TestInput());
            return new OpenUIView { Library = library, Components = registry };
        }

        [SetUp]
        public void SetUp() => TestInput.Fields.Clear();

        [Test]
        public void StreamsSignupFormAndTypingUpdatesTheStore()
        {
            var path = Path.Combine(Directory.GetCurrentDirectory(), Recording);
            if (!File.Exists(path)) Assert.Ignore(Recording + " not found.");
            var program = File.ReadAllText(path);
            var library = StandardLibrary();
            var view = NewView(library);
            var actions = new List<ActionEvent>();
            view.ActionTriggered += actions.Add;

            var roots = new HashSet<ElementNode>();
            for (int i = 0; i < program.Length; i += 17)
            {
                view.AppendChunk(program.Substring(i, System.Math.Min(17, program.Length - i)));
                view.Flush();
                Assert.That(view.IsStreaming, Is.True);
                if (view.Session.Root != null) roots.Add(view.Session.Root);
            }
            view.Complete();
            view.Flush();

            var session = view.Session;
            Assert.That(session, Is.Not.Null);
            Assert.That(session.IsStreaming, Is.False);
            Assert.That(view.IsStreaming, Is.False);
            Assert.That(roots.Count, Is.GreaterThan(5), "the root updates while streaming");
            Assert.That(session.Root, Is.Not.Null);
            Assert.That(session.Root.TypeName, Is.EqualTo("Stack"));
            foreach (var e in view.Errors)
                Assert.That(e.Code, Is.Not.EqualTo("render-error").And.Not.EqualTo("runtime-error").And.Not.EqualTo("parse-exception"), e.Message);

            Assert.That(TestInput.Fields.ContainsKey("name"), Is.True, "the Input inside the form rendered");
            var (field, text, form) = TestInput.Fields["name"];
            Assert.That(form, Is.EqualTo("signup"));
            Assert.That(text.enabledSelf, Is.True, "inputs are enabled after the stream");

            field.SetValue("Jane Doe");
            view.Flush();
            Assert.That(session.GetFieldValue("signup", "name"), Is.EqualTo("Jane Doe"));
            var stored = (session.Store.Get("signup") as OuiObject)?["name"] as OuiObject;
            Assert.That(stored?["value"], Is.EqualTo("Jane Doe"));
            Assert.That(stored?["componentType"], Is.EqualTo("input"));
            Assert.That(text.value, Is.EqualTo("Jane Doe"), "the view re-rendered the field from the store");

            // A primary submit carries the form state.
            var submit = FindStatement(session.Root, "submitBtn");
            Assert.That(submit, Is.Not.Null);
            view.ViewSession.Trigger("Create Account", "signup", submit.Props["action"] as ActionPlan);
            Assert.That(actions.Count, Is.EqualTo(1));
            Assert.That(actions[0].HumanFriendlyMessage, Is.EqualTo("Submit signup"));
            Assert.That(actions[0].FormName, Is.EqualTo("signup"));
            Assert.That(((actions[0].FormState["signup"] as OuiObject)?["name"] as OuiObject)?["value"], Is.EqualTo("Jane Doe"));
        }

        [Test]
        public void BoundInputWritesTheVariableAndRerendersDependents()
        {
            var view = NewView(StandardLibrary());
            view.SetResponse("$q = \"\"\nroot = Stack([box, CardHeader(\"You typed: \" + $q)])\nbox = Input(\"q\", \"Q\", \"text\", null, $q)\n", false);
            view.Flush();
            var (field, _, _) = TestInput.Fields["q"];
            Assert.That(field.IsBound, Is.True);
            field.SetValue("hello");
            view.Flush();
            Assert.That(view.Session.Store.Get("$q"), Is.EqualTo("hello"));
            var header = FindType(view.Session.Root, "CardHeader");
            Assert.That(header.Props["title"], Is.EqualTo("You typed: hello"));
            Assert.That(view.Tree.MountCount, Is.GreaterThan(0));
        }

        private static ElementNode FindStatement(ElementNode root, string id) => Find(root, n => n.StatementId == id);

        private static ElementNode FindType(ElementNode root, string type) => Find(root, n => n.TypeName == type);

        private static ElementNode Find(object v, System.Func<ElementNode, bool> match)
        {
            if (v is OuiList list)
            {
                foreach (var item in list)
                {
                    var f = Find(item, match);
                    if (f != null) return f;
                }
                return null;
            }
            if (!(v is ElementNode n)) return null;
            if (match(n)) return n;
            foreach (var kv in n.Props)
            {
                var f = Find(kv.Value, match);
                if (f != null) return f;
            }
            return null;
        }
    }
}
