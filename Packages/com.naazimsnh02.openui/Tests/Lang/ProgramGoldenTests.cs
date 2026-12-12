using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    /// <summary>
    /// Differential tests: every program in tests-data/golden/programs, parsed with the standard
    /// library, must give the canonical output the real lang-core 1.3.0 gave, both as a batch
    /// parse and streamed in chunks of 7 characters.
    /// </summary>
    [TestFixture]
    public class ProgramGoldenTests
    {
        private static ConformanceRunner _runner;

        private static ConformanceRunner Runner
        {
            get
            {
                if (_runner != null) return _runner;
                var spec = Fixtures.StandardSpecPath;
                return _runner = new ConformanceRunner(Library.FromSpecJson(File.ReadAllText(spec, Encoding.UTF8)));
            }
        }

        public static IEnumerable<TestCaseData> Programs()
        {
            var dir = GoldenTests.Root == null ? null : Path.Combine(GoldenTests.Root, "programs");
            if (dir == null || !Directory.Exists(dir))
            {
                yield return Fixtures.Missing("Golden programs");
                yield break;
            }
            foreach (var file in Directory.GetFiles(dir, "*.oui", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(Path.GetDirectoryName(file)) + "/" + Path.GetFileNameWithoutExtension(file);
                yield return new TestCaseData(file).SetName("Golden " + name);
            }
        }

        [TestCaseSource(nameof(Programs))]
        public void MatchesReference(string file)
        {
            var text = File.ReadAllText(file, Encoding.UTF8);
            var expected = (OuiObject)Json.Parse(File.ReadAllText(Path.ChangeExtension(file, ".expected.json"), Encoding.UTF8));
            var id = Path.GetFileNameWithoutExtension(file);
            var diffs = Runner.Check(id, expected, Runner.Parse(text)).Select(d => "batch " + d).ToList();

            var parser = Runner.Library.CreateStreamParser();
            for (int i = 0; i < text.Length; i += 7) parser.Push(text.Substring(i, Math.Min(7, text.Length - i)));
            diffs.AddRange(Runner.Check(id, expected, parser.GetResult(true)).Select(d => "streamed " + d));
            if (diffs.Count > 0) Assert.Fail(string.Join("\n", diffs));
        }
    }
}
