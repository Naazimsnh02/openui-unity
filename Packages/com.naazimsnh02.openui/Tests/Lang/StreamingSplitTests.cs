using System.Collections.Generic;
using System.Text;
using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    /// <summary>
    /// language.md section 4: streaming equals parsing. Every fixture program, split at every
    /// character into two chunks and then completed, gives the same canonical result as a batch
    /// parse; a few programs are also fed one character at a time.
    /// </summary>
    [TestFixture]
    public class StreamingSplitTests
    {
        private static ConformanceRunner _runner;

        private static ConformanceRunner Runner => _runner ?? (_runner = new ConformanceRunner(ConformanceRunner.FixtureLibrary()));

        public static IEnumerable<TestCaseData> Programs()
        {
            if (Fixtures.Root == null) yield return Fixtures.Missing("Split");
            foreach (var dir in Fixtures.AllCases())
            {
                var text = ConformanceRunner.ProgramText(ConformanceRunner.ReadFiles(dir));
                if (text != null) yield return new TestCaseData(dir).SetName("Split " + Fixtures.Name(dir));
            }
        }

        private static string Canonical(ParseResult result)
        {
            var actual = Runner.EvaluateResult(result).Actual;
            actual.Remove("errorObjects"); // messages may name the partial input; structure is in errors
            return ConformanceRunner.Pretty(actual);
        }

        [TestCaseSource(nameof(Programs))]
        public void EverySplitPointEqualsBatch(string caseDir)
        {
            var text = ConformanceRunner.ProgramText(ConformanceRunner.ReadFiles(caseDir));
            var batch = Canonical(Runner.Parse(text));
            var failures = new StringBuilder();
            for (int k = 0; k <= text.Length; k++)
            {
                var parser = Runner.Library.CreateStreamParser();
                parser.Push(text.Substring(0, k));
                parser.Push(text.Substring(k), true);
                var streamed = Canonical(parser.GetResult(true));
                if (streamed != batch)
                {
                    failures.AppendLine("split at " + k + " (" + Json.Quote(text.Substring(0, k)) + "):\n" + streamed);
                    break;
                }
            }
            if (failures.Length > 0) Assert.Fail("batch:\n" + batch + "\n" + failures);
        }

        [TestCaseSource(nameof(Programs))]
        public void CharByCharEqualsBatch(string caseDir)
        {
            var text = ConformanceRunner.ProgramText(ConformanceRunner.ReadFiles(caseDir));
            var batch = Canonical(Runner.Parse(text));
            var parser = Runner.Library.CreateStreamParser();
            foreach (var c in text) parser.Push(c.ToString());
            Assert.That(Canonical(parser.GetResult(true)), Is.EqualTo(batch));
        }

        [TestCaseSource(nameof(Programs))]
        public void SetWithGrowingTextEqualsBatch(string caseDir)
        {
            var text = ConformanceRunner.ProgramText(ConformanceRunner.ReadFiles(caseDir));
            var batch = Canonical(Runner.Parse(text));
            var parser = Runner.Library.CreateStreamParser();
            for (int k = 0; k <= text.Length; k += 5) parser.Set(text.Substring(0, k));
            Assert.That(Canonical(parser.Set(text, true)), Is.EqualTo(batch));
        }
    }
}
