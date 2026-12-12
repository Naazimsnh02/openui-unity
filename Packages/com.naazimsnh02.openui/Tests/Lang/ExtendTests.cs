using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    /// <summary>Library.Extend() against lang-core's library.extend() (prompt.md 2.8).</summary>
    [TestFixture]
    public class ExtendTests
    {
        // Normalized: a git-URL install on Windows with core.autocrlf=true can check text out as CRLF.
        private static string Read(string path) => File.ReadAllText(path, new UTF8Encoding(false)).Replace("\r\n", "\n");

        private static OuiObject GoldenSpec() =>
            (OuiObject)Json.Parse(Read(Path.Combine(PromptParityTests.PromptsDir, "extended.spec.json")));

        /// <summary>
        /// The extended library of gen-prompt-options.mjs, built with Extend(): ModelViewer slotted into
        /// Card, ShareButton, ImageGallery removed, @Percent and @CopyToClipboard added. The schemas are
        /// the JSON lang-core wrote for the zod definitions.
        /// </summary>
        public static Library BuildExtended()
        {
            var golden = GoldenSpec();
            var schema = (OuiObject)golden["schema"];
            var defs = (OuiObject)schema["$defs"];
            var fn = (OuiObject)((OuiObject)schema["functions"])["Percent"];
            var act = (OuiObject)((OuiObject)schema["actions"])["CopyToClipboard"];
            return PromptParityTests.Standard().Extend()
                .Add("ModelViewer", Json.Stringify(defs["ModelViewer"]), slots: new[] { "Card" }, bindable: new[] { "selected" })
                .Add("ShareButton", Json.Stringify(defs["ShareButton"]))
                .Remove("ImageGallery")
                .AddFunction("Percent", (string)fn["description"], Json.Stringify(fn["params"]), Json.Stringify(fn["returns"]),
                    args => Math.Round(Ecma.AsDouble(args["part"]) / Ecma.AsDouble(args["total"]) * 100) + "%")
                .AddAction("CopyToClipboard", (string)act["description"], Json.Stringify(act["params"]))
                .Build();
        }

        [Test]
        public void ExtendedSpecMatchesLangCore()
        {
            var expected = Read(Path.Combine(PromptParityTests.PromptsDir, "extended.spec.json"));
            Assert.That(BuildExtended().ToSpecJson(), Is.EqualTo(expected));
        }

        [Test]
        public void BaseIsUntouched()
        {
            var standard = PromptParityTests.Standard();
            var before = standard.ToSpecJson();
            standard.Extend().Add("Foo", "{\"a\":{\"type\":\"string\"}}", "x", slots: new[] { "Card" }).Remove("ImageGallery").Build();
            Assert.That(standard.ToSpecJson(), Is.EqualTo(before));
            Assert.That(standard.HasComponent("Foo"), Is.False);
        }

        [Test]
        public void ParseAndValidationSeeNewComponents()
        {
            var lib = BuildExtended();
            Assert.That(lib.HasComponent("ModelViewer"), Is.True);
            Assert.That(lib.HasComponent("ImageGallery"), Is.False);
            Assert.That(lib.IsBindable("ModelViewer", "selected"), Is.True);
            var r = lib.Parse("root = Stack([card])\ncard = Card([mv])\nmv = ModelViewer(\"crate\", 2)\n");
            Assert.That(r.Errors, Is.Empty);
            var mv = (ElementNode)((OuiList)((ElementNode)((OuiList)r.Root.Props["children"])[0]).Props["children"])[0];
            Assert.That(mv.TypeName, Is.EqualTo("ModelViewer"));
            Assert.That(mv.Props["model"], Is.EqualTo("crate"));
            Assert.That(Ecma.AsDouble(mv.Props["spin"]), Is.EqualTo(2));
            Assert.That(lib.Functions["Percent"].Fn, Is.Not.Null);
        }

        [Test]
        public void ExtendedLibraryValidates()
        {
            Assert.That(BuildExtended().Validate(), Is.Empty);
        }

        [Test]
        public void ExtendHasNoId()
        {
            var spec = (OuiObject)Json.Parse(Read(Fixtures.StandardSpecPath));
            spec["id"] = "support";
            var lib = Library.FromSpecJson(Json.Stringify(spec));
            Assert.That(lib.Id, Is.EqualTo("support"));
            Assert.That(lib.Extend().Build().Id, Is.Null);
        }

        private static void Fails(Func<LibraryBuilder, LibraryBuilder> verbs, string message)
        {
            var e = Assert.Throws<InvalidOperationException>(() => verbs(PromptParityTests.Standard().Extend()).Build());
            Assert.That(e.Message, Does.Contain(message));
        }

        [Test]
        public void VerbErrorsMatchUpstream()
        {
            Fails(b => b.Add("Card", "{}"), "Component \"Card\" already exists. Use override.");
            Fails(b => b.Add("Foo", "{}", slots: new string[0]), "\"slots\" for \"Foo\" is empty.");
            Fails(b => b.Add("Foo", "{}", slots: new[] { "Stack" }), "\"Stack\" has no content slot");
            Fails(b => b.Add("Foo", "{}", slots: new[] { "Nope" }), "\"Nope\" is not in the library.");
            Fails(b => b.Override("Nope", "{}"), "Cannot override \"Nope\": not in the library. Use add.");
            Fails(b => b.Remove("Stack"), "it is the library root");
            Fails(b => b.Remove("Nope"), "Cannot remove \"Nope\": not in the library.");
            Fails(b => b.Remove("Buttons"), "it is the only type allowed in Form.buttons");
            Fails(b => b.Add("Count", "{}"), "reserved or built-in name");
            Fails(b => b.Add("lower", "{}"), "must start with an uppercase letter");
            Fails(b => b.AddAction("Card", "x", "{\"type\":\"object\",\"properties\":{}}"), "collides");
        }

        [Test]
        public void OverrideRebuildsTheSignature()
        {
            var lib = PromptParityTests.Standard().Extend()
                .Override("Separator", "{\"type\":\"object\",\"properties\":{\"thick\":{\"type\":\"boolean\"}}}", "A thick line")
                .Build();
            Assert.That(lib.GetSignature("Separator"), Is.EqualTo("Separator(thick?: boolean)"));
            Assert.That(lib.GetDescription("Separator"), Is.EqualTo("A thick line"));
            Assert.That(lib.ComponentNames.ToList().IndexOf("Separator"),
                Is.EqualTo(PromptParityTests.Standard().ComponentNames.ToList().IndexOf("Separator")));
            Assert.That(lib.GenerateSystemPrompt(), Does.Contain("Separator(thick?: boolean) — A thick line"));
        }

        [Test]
        public void RemovedComponentLeavesGroupsAndUnions()
        {
            var lib = BuildExtended();
            Assert.That(lib.GetSignature("Card"), Does.Not.Contain("ImageGallery"));
            Assert.That(lib.GetSignature("Card"), Does.Contain("| ModelViewer)[]"));
            Assert.That(lib.ToSpecJson(), Does.Not.Contain("\"ImageGallery\""));
        }
    }
}
