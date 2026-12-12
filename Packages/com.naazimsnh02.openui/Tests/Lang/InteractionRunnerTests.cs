using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    /// <summary>The Level 2 runner itself: a wrong expectation must fail, so 12/12 means something.</summary>
    [TestFixture]
    public class InteractionRunnerTests
    {
        private const string Program =
            "$sel = \"a\"\nroot = Stack([save, pick])\nsave = Button(\"Save\", @ToAssistant(\"Save order\"))\npick = Button(\"Pick B\", @Set($sel, \"b\"))\n";

        private static OuiObject Spec(string expected) =>
            (OuiObject)Json.Parse("{\"interactions\":[{\"click\":\"save\"},{\"click\":\"pick\"}],\"expected\":" + expected + "}");

        [Test]
        public void MatchingExpectationsPass()
        {
            var diffs = InteractionRunner.Run(Program, Spec("{\"events\":[{\"type\":\"continue_conversation\",\"humanFriendlyMessage\":\"Save order\"}],\"state\":{\"$sel\":\"b\"}}"), ConformanceRunner.FixtureLibrary());
            Assert.That(diffs, Is.Empty);
        }

        [TestCase("{\"events\":[],\"state\":{\"$sel\":\"b\"}}", "events")]
        [TestCase("{\"events\":[{\"type\":\"open_url\"}],\"state\":{\"$sel\":\"b\"}}", "events")]
        [TestCase("{\"events\":[{\"type\":\"continue_conversation\"}],\"state\":{\"$sel\":\"a\"}}", "state $sel")]
        [TestCase("{\"events\":[{\"type\":\"continue_conversation\"}],\"toolCalls\":[{\"tool\":\"x\",\"args\":{}}]}", "toolCalls")]
        public void WrongExpectationsFail(string expected, string diffPrefix)
        {
            var diffs = InteractionRunner.Run(Program, Spec(expected), ConformanceRunner.FixtureLibrary());
            Assert.That(diffs, Has.Some.StartsWith(diffPrefix));
        }

        [Test]
        public void MissingElementFails()
        {
            var spec = (OuiObject)Json.Parse("{\"interactions\":[{\"click\":\"nope\"}],\"expected\":{\"events\":[]}}");
            Assert.That(InteractionRunner.Run(Program, spec, ConformanceRunner.FixtureLibrary()), Has.Some.Contains("nothing rendered for nope"));
        }
    }
}
