using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using OpenUI.Components.Charts;
using OpenUI.Lang;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Charts.ChartTestUtil;

namespace OpenUI.UIToolkit.Tests.Charts
{
    /// <summary>Dense data and hostile values: bounded element counts, finite geometry, culture-proof text.</summary>
    public class ChartDensityAndValueTests
    {
        private const int Dense = 10000;

        private OpenUIView _view;
        private EditorWindow _window;

        [SetUp]
        public void SetUp()
        {
            ChartElement.AnimationsEnabled = false;
            ErrorBoundary.LogExceptions = false;
            _view = View();
        }

        [TearDown]
        public void TearDown()
        {
            ErrorBoundary.LogExceptions = true;
            ChartElement.AnimationsEnabled = true;
            if (_window != null) _window.Close();
            _window = null;
        }

        private static OuiList Labels(int n)
        {
            var items = new object[n];
            for (int i = 0; i < n; i++) items[i] = "C" + i.ToString(CultureInfo.InvariantCulture);
            return new OuiList(items);
        }

        private static ElementNode DenseSeries(string name, int n)
        {
            var values = new object[n];
            for (int i = 0; i < n; i++) values[i] = 100.0 + 50.0 * System.Math.Sin(i * 0.01) + (i % 97 == 0 ? 80.0 : 0.0);
            return El("Series", ("category", name), ("values", new OuiList(values)));
        }

        private static int Descendants(VisualElement e)
        {
            int n = 0;
            foreach (var child in e.Children()) n += 1 + Descendants(child);
            return n;
        }

        [UnityTest]
        public IEnumerator DenseCategoryChartsKeepElementCountBounded(
            [Values("LineChart", "BarChart", "AreaChart", "HorizontalBarChart")] string type)
        {
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.Show();
            _view.style.width = 720;
            _window.rootVisualElement.Add(_view);
            _view.RenderTree(Named("c", type, ("labels", Labels(Dense)), ("series", List(DenseSeries("A", Dense)))), false);
            for (int i = 0; i < 4; i++) yield return null;

            Assert.That(_view.Tree.RenderErrors, Is.Empty);
            var chart = Chart<CartesianChartElement>(_view, "c");
            Assert.That(chart, Is.Not.Null);
            Assert.That(chart.CategoryLabelCount, Is.LessThanOrEqualTo(CartesianChartElement.MaxCategoryLabels));
            Assert.That(Descendants(chart), Is.LessThan(200), "elements do not scale with categories");
            if (type == "HorizontalBarChart")
                Assert.That(chart.Q(name: "chart-plot").style.height.value.value,
                    Is.LessThanOrEqualTo(CartesianChartElement.MaxHorizontalHeight));
        }

        [Test]
        public void DenseCurvesAreDecimatedPerPixelColumn()
        {
            var points = new List<Vector2>();
            for (int i = 0; i < Dense; i++) points.Add(new Vector2(i * 600f / Dense, Mathf.Sin(i * 0.05f) * 50f + (i == 5003 ? 1000f : 0f)));
            Assert.That(Curves.IsDense(points));
            foreach (CurveType type in System.Enum.GetValues(typeof(CurveType)))
            {
                var output = new List<Vector2>();
                Curves.Flatten(points, type, output);
                Assert.That(output.Count, Is.LessThanOrEqualTo(4 * 601), type.ToString());
                Assert.That(output.Exists(p => p.y >= 900f), "the spike survives decimation");
                for (int i = 1; i < output.Count; i++) Assert.That(output[i].x, Is.GreaterThanOrEqualTo(output[i - 1].x));
            }

            var sparse = new List<Vector2> { new Vector2(0, 0), new Vector2(100, 10), new Vector2(200, 0) };
            Assert.That(Curves.IsDense(sparse), Is.False);
            var smooth = new List<Vector2>();
            Curves.Flatten(sparse, CurveType.Natural, smooth);
            Assert.That(smooth.Count, Is.GreaterThan(3), "sparse data still curves");
        }

        [Test]
        public void HugeAndNonFiniteValuesAreMissing()
        {
            Assert.That(ChartValues.Number(3.5e38), Is.NaN);
            Assert.That(ChartValues.Number(-1e31), Is.NaN);
            Assert.That(ChartValues.Number(double.MaxValue), Is.NaN);
            Assert.That(ChartValues.Number(double.PositiveInfinity), Is.NaN);
            Assert.That(ChartValues.Number("1e300"), Is.NaN);
            Assert.That(ChartValues.Number(1e29), Is.EqualTo(1e29));

            _view.RenderTree(Named("c", "BarChart", ("labels", List("a", "b", "c")),
                ("series", List(Series("A", 1.0, 3.5e38, 2.0)))), false);
            Assert.That(_view.Tree.RenderErrors, Is.Empty);
            var chart = Chart<CartesianChartElement>(_view, "c");
            var domain = chart.DisplayedDomain;
            Assert.That(float.IsNaN(domain.x) || float.IsNaN(domain.y) || float.IsInfinity(domain.y), Is.False);
            Assert.That(chart.Scale.Max, Is.LessThan(100));
            Assert.That(float.IsNaN(chart.DisplayedValue(0, 1)), Is.False);
        }

        [Test]
        public void AnimatorSeedIgnoresNonFiniteValues()
        {
            var a = new ChartAnimator();
            a.SetCount(2, 5f);
            a.Seed(0, float.NaN);
            a.Seed(1, float.PositiveInfinity);
            Assert.That(a[0], Is.EqualTo(5f));
            Assert.That(a[1], Is.EqualTo(5f));
            a.Seed(0, 7f);
            Assert.That(a[0], Is.EqualTo(7f));
        }

        [Test]
        public void BooleansPlotAsOneAndZero()
        {
            Assert.That(ChartValues.Number(true), Is.EqualTo(1));
            Assert.That(ChartValues.Number(false), Is.EqualTo(0));
        }

        [Test]
        public void LabelTextIgnoresTheMachineCulture()
        {
            var previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                Assert.That(ChartValues.Text(1.5m), Is.EqualTo("1.5"));
                Assert.That(ChartValues.Text((short)-3), Is.EqualTo("-3"));
                Assert.That(ChartValues.Text(2.25), Is.EqualTo("2.25"));
                Assert.That(ChartValues.Number("2.5"), Is.EqualTo(2.5));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [Test]
        public void ScatterHoverIndexRoundTripsBeyondSixteenBits()
        {
            var points = new ElementNode[70000];
            for (int i = 0; i < points.Length; i++) points[i] = Point(i, i % 100);
            _view.RenderTree(Named("s", "ScatterChart", ("datasets", List(
                ScatterSeries("small", Point(1, 1), Point(2, 2)),
                ScatterSeries("big", points)))), false);
            Assert.That(_view.Tree.RenderErrors, Is.Empty);
            var chart = Chart<ScatterChartElement>(_view, "s");

            int index = chart.EncodePoint(1, 66000);
            Assert.That(chart.TryDecodePoint(index, out int s, out int p));
            Assert.That(s, Is.EqualTo(1));
            Assert.That(p, Is.EqualTo(66000));
            Assert.That(chart.TryDecodePoint(chart.EncodePoint(0, 1), out s, out p));
            Assert.That((s, p), Is.EqualTo((0, 1)));
            Assert.That(chart.TryDecodePoint(2 + 70000, out _, out _), Is.False);
        }

        [Test]
        public void PieLegendClampsNegativeShares()
        {
            _view.RenderTree(Named("p", "PieChart", ("labels", List("Up", "Refunds", "Other")),
                ("values", List(75.0, -40.0, 25.0))), false);
            Assert.That(_view.Tree.RenderErrors, Is.Empty);
            var legend = Chart<PieChartElement>(_view, "p").LegendElement;
            Assert.That(legend.DetailAt(0), Is.EqualTo("75%"));
            Assert.That(legend.DetailAt(1), Is.EqualTo("0%"));
            Assert.That(legend.DetailAt(2), Is.EqualTo("25%"));
        }
    }
}
