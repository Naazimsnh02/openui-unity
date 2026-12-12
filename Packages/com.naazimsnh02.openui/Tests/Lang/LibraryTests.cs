using System.IO;
using System.Text;
using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    [TestFixture]
    public class LibraryTests
    {
        private static string StandardSpecPath => Fixtures.StandardSpecPath;

        [Test]
        public void StandardSpecLoads()
        {
            var library = Library.FromSpecJson(File.ReadAllText(StandardSpecPath, Encoding.UTF8));
            Assert.That(library.Root, Is.EqualTo("Stack"));
            Assert.That(library.ComponentNames.Count, Is.EqualTo(82));
            Assert.That(library.ParamMap.Components.Count, Is.EqualTo(82));
        }

        [Test]
        public void ToSpecJsonRoundTrips()
        {
            var text = File.ReadAllText(StandardSpecPath, Encoding.UTF8);
            var library = Library.FromSpecJson(text);
            Assert.That(Json.DeepEquals(Json.Parse(library.ToSpecJson()), Json.Parse(text)), Is.True);
            Assert.That(library.ToSpecJson(), Is.EqualTo(text.Replace("\r\n", "\n")));
        }

        [Test]
        public void FixtureBindablePropsComeFromSignatures()
        {
            var library = Library.FromSpecJson(Fixtures.LibraryJson);
            Assert.That(library.IsBindable("Input", "value"), Is.True);
            Assert.That(library.IsBindable("Select", "value"), Is.True);
            Assert.That(library.IsBindable("Input", "name"), Is.False);
        }

        [Test]
        public void ParseNeverThrowsAndStreamsLikeBatch()
        {
            var library = ConformanceRunner.FixtureLibrary();
            var parser = library.CreateStreamParser();
            parser.Push("root = Stack([Text(\"hi");
            var partial = parser.GetResult();
            Assert.That(partial.Incomplete, Is.True);
            Assert.That(partial.Root, Is.Not.Null);
            var done = parser.Push("\")])\n", true);
            Assert.That(done.Incomplete, Is.False);
            Assert.That(((ElementNode)((OuiList)done.Root.Props["children"])[0]).Props["text"], Is.EqualTo("hi"));
        }
    }
}
