using System.Linq;
using NUnit.Framework;
using OpenUI.Components;

namespace OpenUI.UIToolkit.Tests.Components
{
    public class TableLayoutTests
    {
        private static float Sum(float[] w) => w.Sum();

        [Test]
        public void EverythingFitsSharesExtraSpaceByPreferredWidth()
        {
            var w = TableLayout.Distribute(new[] { 50f, 50f }, new[] { 100f, 300f }, 800);
            Assert.That(w[0], Is.EqualTo(200).Within(0.01));
            Assert.That(w[1], Is.EqualTo(600).Within(0.01));
        }

        [Test]
        public void ExactFitUsesPreferredWidths()
        {
            var w = TableLayout.Distribute(new[] { 40f, 60f, 80f }, new[] { 100f, 200f, 300f }, 600);
            Assert.That(w, Is.EqualTo(new[] { 100f, 200f, 300f }).Within(0.01));
        }

        [Test]
        public void TooNarrowForOneLineInterpolatesBetweenMinAndPreferred()
        {
            // Minimums 100 + 100 = 200; preferred 200 + 600 = 800; 500 available: halfway.
            var w = TableLayout.Distribute(new[] { 100f, 100f }, new[] { 200f, 600f }, 500);
            Assert.That(w[0], Is.EqualTo(150).Within(0.01));
            Assert.That(w[1], Is.EqualTo(350).Within(0.01));
            Assert.That(Sum(w), Is.EqualTo(500).Within(0.01));
        }

        [Test]
        public void ColumnThatAlreadyFitsDoesNotGrowWhileOthersWrap()
        {
            // The first column's text is one word (min == preferred): it keeps its width.
            var w = TableLayout.Distribute(new[] { 80f, 100f, 100f }, new[] { 80f, 400f, 400f }, 480);
            Assert.That(w[0], Is.EqualTo(80).Within(0.01));
            Assert.That(w[1], Is.EqualTo(200).Within(0.01));
            Assert.That(w[2], Is.EqualTo(200).Within(0.01));
        }

        [Test]
        public void MinimumsWiderThanAvailableScroll()
        {
            var w = TableLayout.Distribute(new[] { 300f, 250f }, new[] { 500f, 400f }, 420);
            Assert.That(w, Is.EqualTo(new[] { 300f, 250f }));
            Assert.That(Sum(w), Is.GreaterThan(420));
        }

        [Test]
        public void PreferredBelowMinimumIsRaisedAndBadInputIsZero()
        {
            var w = TableLayout.Distribute(new[] { 100f, float.NaN, -5f }, new[] { 50f, 100f, float.NaN }, 1000);
            // min 100/0/0, preferred 100/100/0 -> extra 800 shared 1:1 between the first two.
            Assert.That(w[0], Is.EqualTo(500).Within(0.01));
            Assert.That(w[1], Is.EqualTo(500).Within(0.01));
            Assert.That(w[2], Is.EqualTo(0).Within(0.01));
        }

        [Test]
        public void AllZeroPreferredSplitsEvenly()
        {
            var w = TableLayout.Distribute(new[] { 0f, 0f }, new[] { 0f, 0f }, 300);
            Assert.That(w, Is.EqualTo(new[] { 150f, 150f }).Within(0.01));
        }

        [Test]
        public void NoColumns()
        {
            Assert.That(TableLayout.Distribute(new float[0], new float[0], 500), Is.Empty);
        }

        [TestCase("Windows; full Unreal/Unity/DirectX", new[] { "Windows;", "full", "Unreal/", "Unity/", "DirectX" })]
        [TestCase("Intel Core i9-14900HX", new[] { "Intel", "Core", "i9-", "14900HX" })]
        [TestCase("  -1.6%  ", new[] { "-1.6%" })]
        [TestCase("a/ b-", new[] { "a/", "b-" })]
        [TestCase("", new string[0])]
        public void WordsBreakAtSpacesSlashesAndHyphens(string text, string[] expected)
        {
            Assert.That(TableLayout.Words(text).ToArray(), Is.EqualTo(expected));
        }

        [Test]
        public void WholePixelsKeepTheTotalAndLineUp()
        {
            var w = TableLayout.WholePixels(new[] { 100.4f, 100.4f, 100.4f, 385.3f });
            Assert.That(w.All(x => x == (int)x), Is.True);
            Assert.That(Sum(w), Is.EqualTo(686));
            Assert.That(w, Is.EqualTo(new[] { 100f, 100f, 101f, 385f }));
        }
    }
}
