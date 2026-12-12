using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Components.Charts;
using OpenUI.Lang;
using UnityEngine;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Charts.ChartTestUtil;

namespace OpenUI.UIToolkit.Tests.Charts
{
    public class ChartRenderTests
    {
        private OpenUIView _view;

        [SetUp]
        public void SetUp()
        {
            ChartElement.AnimationsEnabled = true;
            ErrorBoundary.LogExceptions = false;
            _view = View();
        }

        [TearDown]
        public void TearDown()
        {
            ErrorBoundary.LogExceptions = true;
            ChartElement.AnimationsEnabled = true;
        }

        private void AssertNoRenderErrors()
        {
            Assert.That(_view.Tree.RenderErrors, Is.Empty,
                _view.Tree.RenderErrors.Count > 0 ? _view.Tree.RenderErrors[0].Message : "");
        }

        private static ElementNode Bar(string id, OuiList labels, OuiList series, string variant = null) =>
            variant == null
                ? Named(id, "BarChart", ("labels", labels), ("series", series))
                : Named(id, "BarChart", ("labels", labels), ("series", series), ("variant", variant));

        [Test]
        public void RegistersAllThirteenChartNames()
        {
            var registry = StandardLibrary.CreateRegistry();
            foreach (var name in new[]
            {
                "BarChart", "HorizontalBarChart", "LineChart", "AreaChart", "RadarChart", "Series",
                "PieChart", "RadialChart", "SingleStackedBarChart", "Slice",
                "ScatterChart", "ScatterSeries", "Point",
            })
                Assert.That(registry.Contains(name), name);
        }

        [TestCase("BarChart", typeof(CartesianChartElement))]
        [TestCase("HorizontalBarChart", typeof(CartesianChartElement))]
        [TestCase("LineChart", typeof(CartesianChartElement))]
        [TestCase("AreaChart", typeof(CartesianChartElement))]
        [TestCase("RadarChart", typeof(RadarChartElement))]
        public void Mounts2DCharts(string type, System.Type elementType)
        {
            _view.RenderTree(Named("c", type,
                ("labels", List("Q1", "Q2", "Q3")),
                ("series", List(Series("A", 1.0, 2.0, 3.0), Series("B", 3.0, null, 1.0))),
                ("xLabel", "Quarter"), ("yLabel", "Revenue")), false);
            AssertNoRenderErrors();
            var chart = Component(_view, "c").Chart;
            Assert.That(chart, Is.InstanceOf(elementType));
            Assert.That(chart.HasData);
            Assert.That(chart.LegendElement.Count, Is.EqualTo(2));
            Assert.That(chart.LegendElement.NameAt(1), Is.EqualTo("B"));
            Assert.That(chart.ClassListContains(ChartElement.UssClassName));
        }

        [TestCase("PieChart", typeof(PieChartElement))]
        [TestCase("RadialChart", typeof(RadialChartElement))]
        [TestCase("SingleStackedBarChart", typeof(SingleStackedBarElement))]
        public void Mounts1DCharts(string type, System.Type elementType)
        {
            _view.RenderTree(Named("c", type, ("labels", List("A", "B")), ("values", List(30.0, 70.0))), false);
            AssertNoRenderErrors();
            var chart = Component(_view, "c").Chart;
            Assert.That(chart, Is.InstanceOf(elementType));
            Assert.That(chart.HasData);
            Assert.That(chart.LegendElement.Count, Is.EqualTo(2));
        }

        [Test]
        public void MountsScatterChart()
        {
            _view.RenderTree(Named("c", "ScatterChart",
                ("datasets", List(ScatterSeries("Golf", Point(12, 27.9), Point(45, 21.5)), ScatterSeries("Tesla", Point(15, 38.5, 4.0)))),
                ("xLabel", "Mileage"), ("yLabel", "Price")), false);
            AssertNoRenderErrors();
            var chart = Chart<ScatterChartElement>(_view, "c");
            Assert.That(chart, Is.Not.Null);
            Assert.That(chart.HasData);
            Assert.That(chart.XScale.Max, Is.GreaterThanOrEqualTo(45));
            Assert.That(chart.YScale.Max, Is.GreaterThanOrEqualTo(38.5));
        }

        [Test]
        public void DataItemsOnTheirOwnRenderNothing()
        {
            foreach (var type in new[] { "Series", "Slice", "ScatterSeries", "Point" })
            {
                _view.RenderTree(Named("item", type, ("category", "Rent"), ("value", 1350.0)), false);
                AssertNoRenderErrors();
                var root = _view.Tree.Find("item").Root;
                Assert.That(root.style.display.value, Is.EqualTo(DisplayStyle.None), type);
            }
        }

        [Test]
        public void StreamingUpdatesKeepTheSameChartElement()
        {
            _view.RenderTree(Bar("c", List("Q1"), List()), true);
            var component = Component(_view, "c");
            var chart = component.Chart;
            Assert.That(chart.HasData, Is.False);
            Assert.That(chart.IsStreaming);

            _view.RenderTree(Bar("c", List("Q1", "Q2"), List(Series("A", 10.0))), true);
            _view.RenderTree(Bar("c", List("Q1", "Q2", "Q3"), List(Series("A", 10.0, 20.0), Series("B", 5.0))), true);
            _view.RenderTree(Bar("c", List("Q1", "Q2", "Q3"), List(Series("A", 10.0, 20.0, 30.0), Series("B", 5.0, 6.0, 7.0)), "stacked"), false);

            AssertNoRenderErrors();
            Assert.That(Component(_view, "c"), Is.SameAs(component));
            Assert.That(component.Chart, Is.SameAs(chart));
            Assert.That(component.Root, Is.SameAs(chart));
            Assert.That(chart.IsStreaming, Is.False);
            var bar = (CartesianChartElement)chart;
            Assert.That(bar.Stacked);
            Assert.That(bar.Data.SeriesCount, Is.EqualTo(2));
            Assert.That(bar.LegendElement.Count, Is.EqualTo(2));
        }

        [Test]
        public void BarsGrowFromZeroAndConverge()
        {
            _view.RenderTree(Bar("c", List("Q1", "Q2"), List(Series("A", 100.0, 40.0))), true);
            var chart = Chart<CartesianChartElement>(_view, "c");
            Assert.That(chart.DisplayedValue(0, 0), Is.EqualTo(0f));
            Assert.That(chart.IsAnimating);
            Assert.That(chart.DisplayedDomain.y, Is.EqualTo(100f), "the axis appears at its scale at once");

            chart.Advance(0.1f);
            float mid = chart.DisplayedValue(0, 0);
            Assert.That(mid, Is.GreaterThan(0f).And.LessThan(100f));

            for (int i = 0; i < 60; i++) chart.Advance(1f / 60f);
            Assert.That(chart.IsAnimating, Is.False);
            Assert.That(chart.DisplayedValue(0, 0), Is.EqualTo(100f));
            Assert.That(chart.DisplayedValue(0, 1), Is.EqualTo(40f));
        }

        [Test]
        public void NewValuesAnimateFromWhatIsOnScreen()
        {
            _view.RenderTree(Bar("c", List("Q1", "Q2"), List(Series("A", 100.0))), true);
            var chart = Chart<CartesianChartElement>(_view, "c");
            chart.FinishAnimations();
            Assert.That(chart.DisplayedValue(0, 0), Is.EqualTo(100f));

            // Q2 arrives and Q1 is revised while the answer streams.
            _view.RenderTree(Bar("c", List("Q1", "Q2"), List(Series("A", 200.0, 50.0))), true);
            Assert.That(chart.DisplayedValue(0, 0), Is.EqualTo(100f), "no jump");
            Assert.That(chart.DisplayedValue(0, 1), Is.EqualTo(0f), "new bar grows from the baseline");
            chart.Advance(2f);
            Assert.That(chart.DisplayedValue(0, 0), Is.EqualTo(200f));
            Assert.That(chart.DisplayedValue(0, 1), Is.EqualTo(50f));
        }

        [Test]
        public void ValueAxisRescalesSmoothly()
        {
            _view.RenderTree(Bar("c", List("a"), List(Series("A", 10.0))), true);
            var chart = Chart<CartesianChartElement>(_view, "c");
            chart.FinishAnimations();
            Assert.That(chart.DisplayedDomain.y, Is.EqualTo(10f));

            _view.RenderTree(Bar("c", List("a", "b"), List(Series("A", 10.0, 1000.0))), true);
            Assert.That(chart.Scale.Max, Is.EqualTo(1000));
            Assert.That(chart.DisplayedDomain.y, Is.EqualTo(10f), "rescale starts from the old axis");
            chart.Advance(0.1f);
            Assert.That(chart.DisplayedDomain.y, Is.GreaterThan(10f).And.LessThan(1000f));
            chart.Advance(2f);
            Assert.That(chart.DisplayedDomain.y, Is.EqualTo(1000f));
        }

        [Test]
        public void LinesExtendAsPointsArrive()
        {
            ElementNode Line(params object[] values) => Named("c", "LineChart",
                ("labels", List("1", "2", "3", "4", "5")), ("series", List(Series("S", values))), ("variant", "linear"));

            _view.RenderTree(Line(5.0, 7.0, 6.0), true);
            var chart = Chart<CartesianChartElement>(_view, "c");
            Assert.That(chart.Curve, Is.EqualTo(CurveType.Linear));
            Assert.That(chart.DisplayedReveal(0), Is.EqualTo(0f));
            chart.Advance(2f);
            Assert.That(chart.DisplayedReveal(0), Is.EqualTo(2f));

            _view.RenderTree(Line(5.0, 7.0, 6.0, 9.0, 4.0), true);
            Assert.That(chart.DisplayedReveal(0), Is.EqualTo(2f), "extends from where it was");
            Assert.That(chart.DisplayedValue(0, 3), Is.EqualTo(9f), "a new point appears in place");
            chart.Advance(0.2f);
            Assert.That(chart.DisplayedReveal(0), Is.GreaterThan(2f).And.LessThan(4f));
            chart.Advance(2f);
            Assert.That(chart.DisplayedReveal(0), Is.EqualTo(4f));
        }

        [Test]
        public void LineAndAreaVariantsParse()
        {
            _view.RenderTree(Named("c", "AreaChart", ("labels", List("a", "b")),
                ("series", List(Series("A", 1.0, 2.0), Series("B", 2.0, 1.0))), ("variant", "step")), false);
            var area = Chart<CartesianChartElement>(_view, "c");
            Assert.That(area.Curve, Is.EqualTo(CurveType.Step));
            Assert.That(area.Stacked, "multi-series areas stack, as react-ui");
            Assert.That(area.Scale.Max, Is.GreaterThanOrEqualTo(3));

            _view.RenderTree(Named("l", "LineChart", ("labels", List("a")), ("series", List(Series("A", 1.0)))), false);
            Assert.That(Chart<CartesianChartElement>(_view, "l").Curve, Is.EqualTo(CurveType.Natural), "default is natural");
        }

        [Test]
        public void PieSweepsInAndSlicesGrow()
        {
            _view.RenderTree(Named("p", "PieChart", ("labels", List("A", "B")), ("values", List(30.0, 70.0)), ("variant", "donut"), ("appearance", "semiCircular")), true);
            var pie = Chart<PieChartElement>(_view, "p");
            Assert.That(pie.Donut);
            Assert.That(pie.SemiCircular);
            Assert.That(pie.DisplayedSweep, Is.EqualTo(0f));
            Assert.That(pie.DisplayedValue(1), Is.EqualTo(0f));
            pie.Advance(0.2f);
            Assert.That(pie.DisplayedSweep, Is.GreaterThan(0f).And.LessThan(1f));
            pie.Advance(2f);
            Assert.That(pie.DisplayedSweep, Is.EqualTo(1f));
            Assert.That(pie.DisplayedValue(1), Is.EqualTo(70f));

            // A third slice streams in: it grows from zero, the others reflow from where they are.
            _view.RenderTree(Named("p", "PieChart", ("labels", List("A", "B", "C")), ("values", List(30.0, 70.0, 50.0)), ("variant", "donut")), true);
            Assert.That(pie.DisplayedValue(2), Is.EqualTo(0f));
            Assert.That(pie.DisplayedSweep, Is.EqualTo(1f), "the sweep plays once");
            pie.Advance(2f);
            Assert.That(pie.DisplayedValue(2), Is.EqualTo(50f));
            Assert.That(pie.LegendElement.Count, Is.EqualTo(3));
        }

        [Test]
        public void OneDimensionalChartsAcceptLegacySlices()
        {
            _view.RenderTree(Named("r", "RadialChart", ("labels", List(Slice("Move", 88.6), Slice("Stand", 75.0)))), false);
            var radial = Chart<RadialChartElement>(_view, "r");
            Assert.That(radial.Data.Count, Is.EqualTo(2));
            radial.Advance(2f);
            Assert.That(radial.DisplayedValue(0), Is.EqualTo(88.6f).Within(1e-4));
        }

        [Test]
        public void AnimationsCanBeDisabled()
        {
            ChartElement.AnimationsEnabled = false;
            _view.RenderTree(Bar("c", List("a"), List(Series("A", 42.0))), false);
            var chart = Chart<CartesianChartElement>(_view, "c");
            Assert.That(chart.IsAnimating, Is.False);
            Assert.That(chart.DisplayedValue(0, 0), Is.EqualTo(42f));
        }

        [TestCase("BarChart")]
        [TestCase("HorizontalBarChart")]
        [TestCase("LineChart")]
        [TestCase("AreaChart")]
        [TestCase("RadarChart")]
        [TestCase("PieChart")]
        [TestCase("RadialChart")]
        [TestCase("SingleStackedBarChart")]
        [TestCase("ScatterChart")]
        public void NullPartialAndGarbagePropsAreSafe(string type)
        {
            var trees = new[]
            {
                Named("c", type),
                Named("c", type, ("labels", null), ("series", null), ("values", null), ("datasets", null)),
                Named("c", type, ("labels", List("a", "b", "c"))),
                Named("c", type, ("labels", List("a", "b", "c")), ("series", List(Series("S"))), ("values", List())),
                Named("c", type, ("labels", List("a", "b")), ("series", List(Series("S", null, null))), ("values", List(null, -5.0)),
                    ("datasets", List(ScatterSeries("S", Point(1, null))))),
                Named("c", type, ("labels", "oops"), ("series", 3.0), ("values", "x"), ("datasets", true), ("variant", 7.0), ("height", "tall")),
                Named("c", type, ("labels", List(List("nested"), 1.0, true)), ("series", List(Series("S", 1.0, double.NaN, "9"))),
                    ("values", List(double.PositiveInfinity, 2.0)), ("datasets", List(ScatterSeries("S", Point(1, 2.0))))),
                Named("c", type, ("labels", List("a", "b")), ("series", List(Series("Zero", 0.0, 0.0))), ("values", List(0.0, 0.0))),
            };
            foreach (var tree in trees)
            {
                _view.RenderTree(tree, true);
                var chart = Component(_view, "c")?.Chart;
                Assert.That(chart, Is.Not.Null);
                chart.Advance(0.1f);
                chart.Advance(5f);
                chart.SimulateHover(new Vector2(10, 10));
            }
            _view.RenderTree(trees[0], false);
            AssertNoRenderErrors();
        }

        [Test]
        public void ChartsDrawInAPanelWithoutErrors()
        {
            var window = ScriptableObject.CreateInstance<UnityEditor.EditorWindow>();
            try
            {
                window.Show();
                window.rootVisualElement.Add(_view);
                _view.style.width = 600;
                _view.RenderTree(Bar("c", List("Q1", "Q2", "Q3"), List(Series("A", 1.0, 2.0, 3.0), Series("B", 2.0, 2.0, 1.0))), true);
                var chart = Chart<CartesianChartElement>(_view, "c");
                Assert.That(chart.panel, Is.Not.Null);
                chart.Advance(0.1f);
                chart.FinishAnimations();
                AssertNoRenderErrors();
            }
            finally
            {
                window.Close();
            }
        }
    }
}
