using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests
{
    /// <summary>The model's view of the typed example component (a ModelViewer added to the Card slot).</summary>
    [OpenUIComponent("ModelViewer", "Shows a spinning 3D model from the game's catalog")]
    public sealed class ModelViewer : TypedComponent<ModelViewer.Args>
    {
        public enum Size { Small, Large, ExtraLarge }

        public sealed class Args
        {
            [Prop(0, Required = true, Description = "Catalog id of the prefab")] public string model;
            [Prop(1)] public double? spin;
            [Prop(2)] public ActionPlan onSelect;
            [Prop(3)] public Size? size;
            [Prop(4, BindingType = typeof(bool))] public StateBinding selected;
            [Prop(5)] public List<string> tags;
            [Prop(6)] public bool? autoRotate;
            [Prop(7, Components = new[] { "TextContent", "Image" })] public List<ElementNode> caption;
            [Prop(8)] public object payload;
        }

        public static Args Last;

        protected override VisualElement Create(RenderContext ctx) => new Label { name = "model-viewer" };

        protected override void Update(Args a, RenderContext ctx)
        {
            Last = a;
            ((Label)Root).text = a.model;
        }
    }

    public sealed class ShareButtonView : OpenUIComponent
    {
        protected override VisualElement Create(RenderContext ctx) => new Button();
        protected override void Update(Props props, RenderContext ctx) => ((Button)Root).text = props.String("label");
    }

    /// <summary>Typed components through Extend(), checked against lang-core's extend() goldens.</summary>
    public class TypedComponentTests
    {
        private static string Golden(string file)
        {
            for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir != null; dir = dir.Parent)
            {
                var path = Path.Combine(dir.FullName, "tests-data", "golden", "prompts", file);
                if (File.Exists(path)) return File.ReadAllText(path, new UTF8Encoding(false)).Replace("\r\n", "\n");
            }
            Assert.Ignore("tests-data/golden/prompts not found (dev-only).");
            return null;
        }

        /// <summary>The extended library of tools/reference/gen-prompt-options.mjs, with ModelViewer as a typed component.</summary>
        private static Library BuildExtended()
        {
            var golden = (OuiObject)Json.Parse(Golden("extended.spec.json"));
            var schema = (OuiObject)golden["schema"];
            var defs = (OuiObject)schema["$defs"];
            var fn = (OuiObject)((OuiObject)schema["functions"])["Percent"];
            var act = (OuiObject)((OuiObject)schema["actions"])["CopyToClipboard"];
            return StandardLibrary.Create().Extend()
                .Add<ModelViewer>(slot: "Card")
                .Add("ShareButton", Json.Stringify(defs["ShareButton"]), () => new ShareButtonView())
                .Remove("ImageGallery")
                .AddFunction("Percent", (string)fn["description"], Json.Stringify(fn["params"]), Json.Stringify(fn["returns"]), null)
                .AddAction("CopyToClipboard", (string)act["description"], Json.Stringify(act["params"]))
                .Build();
        }

        [Test]
        public void SignatureComesFromAttributes()
        {
            var def = TypedSchema.Describe<ModelViewer>();
            Assert.That(def.Name, Is.EqualTo("ModelViewer"));
            Assert.That(def.Bindable, Is.EquivalentTo(new[] { "selected" }));
            Assert.That(Signature.ForComponent(def.Name, def.Props, def.Bindable, new[] { "OpenUrl", "ToAssistant" }),
                Is.EqualTo("ModelViewer(model: string, spin?: number, onSelect?: ActionExpression, size?: \"small\" | \"large\" | \"extra-large\", selected?: $binding<boolean>, tags?: string[], autoRotate?: boolean, caption?: (TextContent | Image)[], payload?: any)"));
        }

        [Test]
        public void TypedExtendMatchesLangCorePrompt()
        {
            var lib = BuildExtended();
            Assert.That(lib.GenerateSystemPrompt(StandardLibrary.DefaultPromptOptions()), Is.EqualTo(Golden("extended.prompt.txt")));
            Assert.That(lib.GenerateSystemPrompt(), Is.EqualTo(Golden("extended-default.prompt.txt")));
        }

        [Test]
        public void TypedExtendMatchesLangCoreSpecExceptPropDescriptions()
        {
            // zod drops .describe() from the library JSON Schema; we keep [Prop(Description)] there.
            var spec = (OuiObject)Json.Parse(BuildExtended().ToSpecJson());
            var model = (OuiObject)((OuiObject)((OuiObject)((OuiObject)((OuiObject)spec["schema"])["$defs"])["ModelViewer"])["properties"])["model"];
            Assert.That(model["description"], Is.EqualTo("Catalog id of the prefab"));
            model.Remove("description");
            Assert.That(Json.Stringify(spec, 2) + "\n", Is.EqualTo(Golden("extended.spec.json")));
        }

        [Test]
        public void StandardPromptMatchesReactUi()
        {
            var expected = UnityEngine.Resources.Load<UnityEngine.TextAsset>("OpenUI/standard.prompt").text.Replace("\r\n", "\n");
            Assert.That(StandardLibrary.SystemPrompt(), Is.EqualTo(expected));
            Assert.That(ReferenceEquals(StandardLibrary.Create(), StandardLibrary.Create()), Is.True);
        }

        [Test]
        public void RegistryAndViewRenderTypedComponent()
        {
            var lib = BuildExtended();
            var registry = StandardLibrary.CreateRegistry(lib);
            Assert.That(registry.Contains("ModelViewer"), Is.True);
            Assert.That(registry.Contains("ShareButton"), Is.True);

            var view = new OpenUIView { Library = lib, Components = registry };
            ModelViewer.Last = null;
            // Parse with the extended library, then draw the tree (the session path is the runtime stream's).
            var parsed = lib.Parse("root = ModelViewer(\"crate\", 2, null, \"extra-large\", null, [\"a\", \"b\"], true)\n");
            Assert.That(parsed.Errors, Is.Empty);
            view.RenderTree(parsed.Root, false);
            view.Flush();
            Assert.That(view.Content.Query<Label>("model-viewer").First()?.text, Is.EqualTo("crate"));
            var args = ModelViewer.Last;
            Assert.That(args, Is.Not.Null);
            Assert.That(args.spin, Is.EqualTo(2));
            Assert.That(args.size, Is.EqualTo(ModelViewer.Size.ExtraLarge));
            Assert.That(args.tags, Is.EqualTo(new[] { "a", "b" }));
            Assert.That(args.autoRotate, Is.True);
        }

        [Test]
        public void PascalToKebab()
        {
            Assert.That(TypedSchema.PascalToKebab("ExtraLarge"), Is.EqualTo("extra-large"));
            Assert.That(TypedSchema.PascalToKebab("Small"), Is.EqualTo("small"));
            Assert.That(TypedSchema.PascalToKebab("H2Title"), Is.EqualTo("h2-title"));
        }
    }
}
