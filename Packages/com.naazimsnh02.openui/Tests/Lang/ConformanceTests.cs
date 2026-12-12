using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    /// <summary>
    /// OpenUI 1.0 conformance suite (spec/fixtures/1.0/README.md).
    /// Level 1: program cases, parser and evaluator only. Level 2: interactions.json, actions run.
    /// The same file runs under dotnet test and in Unity EditMode.
    /// </summary>
    [TestFixture]
    public class ConformanceTests
    {
        public static IEnumerable<TestCaseData> ProgramCases()
        {
            if (Fixtures.Root == null) yield return Fixtures.Missing("L1");
            foreach (var dir in Fixtures.AllCases())
                yield return new TestCaseData(dir).SetName("L1 " + Fixtures.Name(dir));
        }

        public static IEnumerable<TestCaseData> InteractionCases()
        {
            if (Fixtures.Root == null) yield return Fixtures.Missing("L2");
            foreach (var dir in Fixtures.InteractionCases())
                yield return new TestCaseData(dir).SetName("L2 " + Fixtures.Name(dir));
        }

        [Test]
        public void SuiteIsComplete()
        {
            // Pinned upstream d347e54: 59 program cases, 12 of them with interactions.
            Fixtures.RequireRoot();
            Assert.That(new List<string>(Fixtures.AllCases()).Count, Is.EqualTo(59), "program cases");
            Assert.That(new List<string>(Fixtures.InteractionCases()).Count, Is.EqualTo(12), "interaction cases");
        }

        [Test]
        public void PackagedFixturesMatchSpec()
        {
            // Tests/Lang/Fixtures~/1.0 ships in the package; it must stay a byte-identical copy of spec/fixtures/1.0.
            var spec = Fixtures.SpecRoot;
            if (spec == null) Assert.Ignore("spec/fixtures/1.0 not found (installed package).");
            var packaged = Fixtures.TestsDir == null ? null : Path.Combine(Fixtures.TestsDir, Fixtures.PackagedPath);
            Assert.That(packaged != null && Directory.Exists(packaged), Is.True, "Tests/Lang/" + Fixtures.PackagedPath + " is missing");
            var a = RelativeFiles(spec);
            var b = RelativeFiles(packaged);
            Assert.That(b, Is.EqualTo(a), "file lists differ");
            var differ = new List<string>();
            foreach (var rel in a)
                if (!BytesEqual(File.ReadAllBytes(Path.Combine(spec, rel)), File.ReadAllBytes(Path.Combine(packaged, rel))))
                    differ.Add(rel);
            Assert.That(differ, Is.Empty, "files differ from spec/fixtures/1.0");
        }

        private static List<string> RelativeFiles(string root)
        {
            var list = new List<string>();
            foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                list.Add(f.Substring(root.Length + 1).Replace('\\', '/'));
            list.Sort(string.CompareOrdinal);
            return list;
        }

        private static bool BytesEqual(byte[] x, byte[] y)
        {
            if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
            return true;
        }

        private static ConformanceRunner _runner;

        private static ConformanceRunner Runner => _runner ?? (_runner = new ConformanceRunner(ConformanceRunner.FixtureLibrary()));

        [TestCaseSource(nameof(ProgramCases))]
        public void Level1_Program(string caseDir)
        {
            var diffs = Runner.Run(caseDir);
            if (diffs.Count > 0) Assert.Fail(Fixtures.Name(caseDir) + "\n  " + string.Join("\n  ", diffs));
        }

        [TestCaseSource(nameof(InteractionCases))]
        public void Level2_Interactions(string caseDir)
        {
            var diffs = InteractionRunner.Run(caseDir, ConformanceRunner.FixtureLibrary());
            if (diffs.Count > 0) Assert.Fail(Fixtures.Name(caseDir) + "#interactions\n  " + string.Join("\n  ", diffs));
        }
    }
}
