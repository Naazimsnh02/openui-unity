using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    /// <summary>
    /// No exception escapes the parser or the evaluator for arbitrary input. Calls the unwrapped
    /// Parser (Library.Parse also catches and reports parse-exception) so crashes are visible.
    /// </summary>
    [TestFixture]
    public class FuzzTests
    {
        private const string Alphabet = "abcXYZ$@_ 0123456789.,:;=!<>&|?+-*/%#\"'\\()[]{}\n\t\r`é😀";

        private static IEnumerable<string> Corpus(int count, int seed)
        {
            var rng = new Random(seed);
            var programs = Fixtures.AllCases()
                .Select(d => ConformanceRunner.ProgramText(ConformanceRunner.ReadFiles(d)))
                .Where(t => t != null).ToList();
            for (int i = 0; i < count; i++)
            {
                var sb = new StringBuilder();
                switch (i % 3)
                {
                    case 0:
                    {
                        int n = rng.Next(1, 80);
                        for (int j = 0; j < n; j++) sb.Append(Alphabet[rng.Next(Alphabet.Length)]);
                        break;
                    }
                    case 1:
                    {
                        // A real program with random edits
                        sb.Append(programs[rng.Next(programs.Count)]);
                        int edits = rng.Next(1, 6);
                        for (int e = 0; e < edits && sb.Length > 0; e++)
                        {
                            int at = rng.Next(sb.Length);
                            if (rng.Next(2) == 0) sb.Remove(at, Math.Min(rng.Next(1, 5), sb.Length - at));
                            else sb.Insert(at, Alphabet[rng.Next(Alphabet.Length)]);
                        }
                        break;
                    }
                    default:
                    {
                        var p = programs[rng.Next(programs.Count)];
                        sb.Append(p.Substring(0, rng.Next(p.Length + 1)));
                        break;
                    }
                }
                yield return sb.ToString();
            }
        }

        [Test]
        public void ParseAndEvaluateNeverThrow()
        {
            Fixtures.RequireRoot();
            var library = ConformanceRunner.FixtureLibrary();
            var runner = new ConformanceRunner(library);
            int n = 0;
            foreach (var text in Corpus(10000, 20241220))
            {
                n++;
                try
                {
                    var result = Parser.Parse(text, library.ParamMap, library.Root);
                    runner.EvaluateResult(result);
                    var stream = Parser.CreateStreamParser(library.ParamMap, library.Root);
                    int cut = text.Length / 2;
                    stream.Push(text.Substring(0, cut));
                    stream.Push(text.Substring(cut), true);
                    Merge.MergeStatements(text, text);
                }
                catch (Exception e)
                {
                    Assert.Fail("case " + n + " " + Json.Quote(text) + " threw " + e);
                }
            }
        }
    }
}
