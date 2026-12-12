using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    /// <summary>
    /// Byte parity of the C# prompt generator with lang-core's generateSystemPrompt, on the goldens
    /// written by tools/reference/gen-prompt-options.mjs (tests-data/golden/prompts/index.json) and on
    /// the prompts that ship in the package (standard.prompt.txt, gateway.prompt.txt).
    /// </summary>
    [TestFixture]
    public class PromptParityTests
    {
        public static string PromptsDir => Path.Combine(GoldenTests.RequireRoot(), "prompts");

        // Normalized: a git-URL install on Windows with core.autocrlf=true can check text out as CRLF.
        private static string Read(string path) => File.ReadAllText(path, new UTF8Encoding(false)).Replace("\r\n", "\n");

        private static string ResourcesDir => Path.GetDirectoryName(Fixtures.StandardSpecPath);

        public static Library Standard() => Library.FromSpecJson(Read(Fixtures.StandardSpecPath));

        public static PromptOptions StandardOptions() =>
            PromptOptions.FromJson(Read(Path.Combine(ResourcesDir, "openui-prompt-options.json")));

        public static IEnumerable<TestCaseData> Cases()
        {
            var root = GoldenTests.Root;
            if (root == null || !File.Exists(Path.Combine(root, "prompts", "index.json")))
            {
                yield return new TestCaseData("(missing)").SetName("PromptGolden(missing)");
                yield break;
            }
            foreach (var c in ((OuiList)Json.Parse(Read(Path.Combine(root, "prompts", "index.json")))).OfType<OuiObject>())
                yield return new TestCaseData((string)c["name"]).SetName("PromptGolden(" + c["name"] + ")");
        }

        private static OuiObject Case(string name) =>
            ((OuiList)Json.Parse(Read(Path.Combine(PromptsDir, "index.json")))).OfType<OuiObject>().First(c => (string)c["name"] == name);

        internal static PromptOptions OptionsOf(OuiObject c)
        {
            var options = c["options"] is OuiObject o ? PromptOptions.FromObject(o) : null;
            if (c["cloud"] is bool cloud && cloud)
            {
                options = options ?? new PromptOptions();
                options.Cloud = true;
                options.Instructions = c["instructions"] as string;
            }
            return options;
        }

        [TestCaseSource(nameof(Cases))]
        public void PromptGolden(string name)
        {
            if (name == "(missing)") Assert.Ignore("tests-data/golden/prompts not found.");
            var c = Case(name);
            var expected = Read(Path.Combine(PromptsDir, (string)c["file"]));
            var options = OptionsOf(c);
            string actual;
            switch (c["library"] as string)
            {
                case "standard":
                    actual = Standard().GenerateSystemPrompt(options);
                    break;
                case "extended":
                    // The generator alone, on lang-core's extended spec ...
                    actual = Library.FromSpecJson(Read(Path.Combine(PromptsDir, "extended.spec.json"))).GenerateSystemPrompt(options);
                    Assert.That(actual, Is.EqualTo(expected), "prompt from extended.spec.json");
                    // ... and on the library built with Extend().
                    actual = ExtendTests.BuildExtended().GenerateSystemPrompt(options);
                    break;
                default:
                    actual = CloudConfig.Generate(null, options, options?.Instructions);
                    break;
            }
            Assert.That(actual, Is.EqualTo(expected));
        }

        [Test]
        public void ShippedStandardPromptIsByteIdentical()
        {
            var expected = Read(Path.Combine(ResourcesDir, "standard.prompt.txt"));
            Assert.That(Standard().GenerateSystemPrompt(StandardOptions()), Is.EqualTo(expected));
        }

        [Test]
        public void ShippedGatewayPromptIsByteIdentical()
        {
            var expected = Read(Path.Combine(ResourcesDir, "gateway.prompt.txt"));
            var options = StandardOptions();
            options.Cloud = true;
            Assert.That(Standard().GenerateSystemPrompt(options), Is.EqualTo(expected));
        }

        [Test]
        public void SignaturesRebuiltFromSchemaMatchTheSpec()
        {
            var lib = Standard();
            var defs = (OuiObject)lib.Schema["$defs"];
            var actions = new HashSet<string> { "OpenUrl", "ToAssistant" };
            foreach (var name in lib.ComponentNames)
            {
                var sig = lib.GetSignature(name);
                var bindable = System.Text.RegularExpressions.Regex.Matches(sig, @"([A-Za-z0-9_]+)\??: \$binding<")
                    .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToList();
                Assert.That(Signature.ForComponent(name, (OuiObject)defs[name], bindable, actions), Is.EqualTo(sig), name);
            }
        }

        [Test]
        public void StandardLibraryValidates()
        {
            Assert.That(Standard().Validate(), Is.Empty);
        }

        [Test]
        public void ValidateReportsBrokenRefsAndGroups()
        {
            var spec = (OuiObject)Json.Parse(
                "{\"root\":\"Nope\",\"componentGroups\":[{\"name\":\"G\",\"components\":[\"Ghost\"]}],\"schema\":{\"$defs\":{\"Card\":{\"type\":\"object\",\"properties\":{\"x\":{\"$ref\":\"#/$defs/Missing\"}},\"required\":[\"y\"]}}}}");
            var codes = ValidateLibrary.Validate(spec).Select(i => i.Code).ToList();
            Assert.That(codes, Is.EquivalentTo(new[] { "root-not-found", "invalid-required", "unresolved-ref", "unknown-group-component" }));
            Assert.That(() => CloudConfig.Generate(spec), Throws.InvalidOperationException);
        }

        [Test]
        public void CloudWithoutLibraryRejectsPromptOptions()
        {
            Assert.That(CloudConfig.Generate(null), Is.EqualTo("]]>openui:config\n{\"libraryVersion\":\"0.1.0\"}"));
            Assert.That(() => CloudConfig.Generate(null, new PromptOptions { Preamble = "x" }), Throws.InvalidOperationException);
        }

        [Test]
        public void DefaultPromptIsCached()
        {
            var lib = Standard();
            Assert.That(ReferenceEquals(lib.GenerateSystemPrompt(), lib.GenerateSystemPrompt()), Is.True);
        }
    }
}
