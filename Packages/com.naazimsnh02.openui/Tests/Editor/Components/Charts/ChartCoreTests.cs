using System.Collections.Generic;
using NUnit.Framework;
using OpenUI.Components.Charts;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using static OpenUI.UIToolkit.Tests.Charts.ChartTestUtil;

namespace OpenUI.UIToolkit.Tests.Charts
{
    public class BarOutlineTests
    {
        /// <summary>
        /// Bars of every size, including ones shorter or narrower than their rounded corners (a bar
        /// growing in, a tiny value, a dense chart): the outline stays inside the bar, never doubles
        /// back and has no zero-length edge, so the fill draws no slivers or stray pixels.
        /// </summary>
        [Test]
        public void BarOutlinesHaveNoDegenerateEdges()
        {
            var points = new List<UnityEngine.Vector2>();
            foreach (float width in new[] { 0.3f, 1f, 1.6f, 2f, 7.9f, 8f, 8.6f, 18f })
            foreach (float len in new[] { 0.3f, 0.6f, 0.9f, 1f, 3.9f, 4f, 4.2f, 120f })
            foreach (float dir in new[] { -1f, 1f })
            {
                float x0 = 10.37f, baseline = 200.5f, end = baseline + dir * len;
                ChartElement.BarOutline(points, x0, x0 + width, baseline, end, 4f);
                string at = "width " + width + ", length " + len + ", dir " + dir;
                Assert.That(points.Count, Is.GreaterThanOrEqualTo(4), at);
                for (int i = 0; i < points.Count; i++)
                {
                    var a = points[i];
                    var b = points[(i + 1) % points.Count];
                    Assert.That((b - a).magnitude, Is.GreaterThan(0.05f), at + ": zero-length edge at " + i);
                    Assert.That(a.x, Is.InRange(x0 - 0.001f, x0 + width + 0.001f), at);
                    Assert.That(a.y, Is.InRange(System.Math.Min(baseline, end) - 0.001f, System.Math.Max(baseline, end) + 0.001f), at);
                }
                // Convex and wound one way: every turn has the same sign.
                float sign = 0f;
                for (int i = 0; i < points.Count; i++)
                {
                    var a = points[i];
                    var b = points[(i + 1) % points.Count];
                    var c = points[(i + 2) % points.Count];
                    float cross = (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
                    if (System.Math.Abs(cross) < 1e-5f) continue;
                    if (sign == 0f) sign = System.Math.Sign(cross);
                    Assert.That(System.Math.Sign(cross), Is.EqualTo(sign), at + ": the outline doubles back at " + i);
                }
            }
            ChartElement.BarOutline(points, 0f, 10f, 5f, 5.1f, 4f);
            Assert.That(points, Is.Empty, "nothing to draw");
        }
    }

    public class ChartScaleTests
    {
        [TestCase(0, 1542, 5, 0, 2000, 500)]
        [TestCase(0, 97, 5, 0, 100, 25)]
        [TestCase(0, 11880, 6, 0, 12500, 2500)]
        [TestCase(-0.2, 6.5, 6, -2, 8, 2)]
        [TestCase(0, 0.9, 5, 0, 1, 0.25)]
        [TestCase(-40, -10, 4, -40, 0, 20)]
        public void CreatesNiceDomains(double lo, double hi, int ticks, double min, double max, double step)
        {
            var s = NiceScale.Create(lo, hi, ticks);
            Assert.That(s.Min, Is.EqualTo(min).Within(1e-9));
            Assert.That(s.Max, Is.EqualTo(max).Within(1e-9));
            Assert.That(s.Step, Is.EqualTo(step).Within(1e-9));
            Assert.That(s.Min, Is.LessThanOrEqualTo(lo));
            Assert.That(s.Max, Is.GreaterThanOrEqualTo(hi));
        }

        [Test]
        public void DegenerateInputGivesUsableDomain()
        {
            var empty = NiceScale.Create(0, 0, 5);
            Assert.That(empty.Min, Is.EqualTo(0));
            Assert.That(empty.Max, Is.GreaterThan(0));

            var nan = NiceScale.Create(double.NaN, double.PositiveInfinity, 5);
            Assert.That(nan.Max, Is.GreaterThan(nan.Min));

            var single = NiceScale.Create(50, 50, 5, includeZero: false);
            Assert.That(single.Min, Is.LessThan(50));
            Assert.That(single.Max, Is.GreaterThan(50));
        }

        [Test]
        public void TicksAreRoundedAndCountMatches()
        {
            var s = NiceScale.Create(0, 0.3, 4);
            Assert.That(s.Step, Is.EqualTo(0.1).Within(1e-12));
            Assert.That(s.TickCount, Is.EqualTo(4));
            Assert.That(s.Tick(3), Is.EqualTo(0.3)); // not 0.30000000000000004
            Assert.That(ChartFormat.Tick(s.Tick(3)), Is.EqualTo("0.3"));
        }

        [TestCase(1, 1)]
        [TestCase(1.3, 2)]
        [TestCase(2.2, 2.5)]
        [TestCase(3, 5)]
        [TestCase(7, 10)]
        [TestCase(0.032, 0.05)]
        [TestCase(420, 500)]
        public void NiceStepRoundsUp(double rough, double expected)
        {
            Assert.That(NiceScale.NiceStep(rough), Is.EqualTo(expected).Within(1e-12));
        }

        [TestCase(0, "0")]
        [TestCase(500, "500")]
        [TestCase(1500, "1.5K")]
        [TestCase(2000, "2K")]
        [TestCase(-40, "-40")]
        [TestCase(2500000, "2.5M")]
        [TestCase(3e9, "3B")]
        [TestCase(0.25, "0.25")]
        public void FormatsCompactTicks(double v, string expected)
        {
            Assert.That(ChartFormat.Tick(v), Is.EqualTo(expected));
        }

        [Test]
        public void FormatsModelValuesLikeJavaScript()
        {
            Assert.That(ChartFormat.Value(8420), Is.EqualTo("8420"));
            Assert.That(ChartFormat.Value(88.6), Is.EqualTo("88.6"));
            Assert.That(ChartFormat.Value(double.NaN), Is.EqualTo("–"));
            Assert.That(ChartFormat.Percent(0.5), Is.EqualTo("50%"));
            Assert.That(ChartFormat.Percent(0.042), Is.EqualTo("4.2%"));
        }

        [TestCase(48310, "48,310")]
        [TestCase(8420, "8,420")]
        [TestCase(999, "999")]
        [TestCase(88.6, "88.6")]
        [TestCase(1234.5678, "1,234.568")]
        [TestCase(0.0004, "0")]
        [TestCase(-0.0004, "0")]
        [TestCase(-12500, "-12,500")]
        [TestCase(99999.9, "99,999.9")]
        [TestCase(100000, "100K")]
        [TestCase(123456, "123.4K")]
        [TestCase(1999999, "1.9M")]
        [TestCase(2000000, "2M")]
        [TestCase(-3.25e9, "-3.2B")]
        [TestCase(7e15, "7000T")]
        [TestCase(double.NaN, "–")]
        public void FormatsDisplayValuesLikeReactUiTooltips(double v, string expected)
        {
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                // Grouping and decimals must not follow the machine culture.
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.That(ChartFormat.Display(v), Is.EqualTo(expected));
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = culture;
            }
        }

        [Test]
        public void MapIsLinearAndHandlesFlippedRanges()
        {
            Assert.That(NiceScale.Map(50, 0, 100, 0, 200), Is.EqualTo(100f));
            Assert.That(NiceScale.Map(0, 0, 100, 300, 100), Is.EqualTo(300f));
            Assert.That(NiceScale.Map(5, 5, 5, 10, 20), Is.EqualTo(10f));
        }
    }

    public class ChartAnimatorTests
    {
        [Test]
        public void ConvergesToTargetsWithEaseOut()
        {
            var a = new ChartAnimator(0.5f);
            a.SetCount(2, 0f);
            a.SetTarget(0, 100f);
            a.SetTarget(1, -50f);
            Assert.That(a.Commit(), Is.True);
            Assert.That(a[0], Is.EqualTo(0f));
            a.Step(0.25f);
            Assert.That(a[0], Is.GreaterThan(50f).And.LessThan(100f), "ease-out passes the midpoint early");
            a.Step(0.3f);
            Assert.That(a.IsAnimating, Is.False);
            Assert.That(a[0], Is.EqualTo(100f));
            Assert.That(a[1], Is.EqualTo(-50f));
        }

        [Test]
        public void RetargetMidFlightStartsFromDisplayedValue()
        {
            var a = new ChartAnimator(0.5f);
            a.SetCount(1, 0f);
            a.SetTarget(0, 100f);
            a.Commit();
            a.Step(0.1f);
            float shown = a[0];
            a.SetTarget(0, 200f);
            a.Commit();
            Assert.That(a[0], Is.EqualTo(shown), "no jump on retarget");
            a.Step(0.05f);
            Assert.That(a[0], Is.GreaterThan(shown));
            a.Step(1f);
            Assert.That(a[0], Is.EqualTo(200f));
        }

        [Test]
        public void RetargetEveryFrameStillConverges()
        {
            var a = new ChartAnimator(0.5f);
            a.SetCount(1, 0f);
            float prev = 0;
            for (int frame = 1; frame <= 60; frame++)
            {
                a.SetTarget(0, frame * 10f);
                a.Commit();
                a.Step(1f / 60f);
                Assert.That(a[0], Is.GreaterThanOrEqualTo(prev), "monotone while the target keeps growing");
                prev = a[0];
            }
            a.Step(1f);
            Assert.That(a[0], Is.EqualTo(600f));
        }

        [Test]
        public void UnchangedTargetsDoNotRestartAndNaNIsIgnored()
        {
            var a = new ChartAnimator(0.5f);
            a.SetCount(1, 5f);
            a.SetTarget(0, 5f);
            Assert.That(a.Commit(), Is.False);
            a.SetTarget(0, float.NaN);
            Assert.That(a.Commit(), Is.False);
            Assert.That(a[0], Is.EqualTo(5f));
        }

        [Test]
        public void CommitWithoutAnimationJumps()
        {
            var a = new ChartAnimator(0.5f);
            a.SetCount(3, 0f);
            a.SetTarget(2, 7f);
            a.Commit(animate: false);
            Assert.That(a.IsAnimating, Is.False);
            Assert.That(a[2], Is.EqualTo(7f));
        }
    }

    public class ChartDataTests
    {
        [Test]
        public void ReadsSeriesWithNullsAndPartialValues()
        {
            var props = new Props(Obj(
                ("labels", List("Q1", "Q2", "Q3")),
                ("series", List(
                    Series("Starter", 182.0, null, 214.0),
                    Series("Pro", 540.0)))));
            var data = new CategoricalData();
            data.Read(props);
            Assert.That(data.CategoryCount, Is.EqualTo(3));
            Assert.That(data.SeriesCount, Is.EqualTo(2));
            Assert.That(data.Series(0).Name, Is.EqualTo("Starter"));
            Assert.That(data.Series(0).Value(0), Is.EqualTo(182));
            Assert.That(double.IsNaN(data.Series(0).Value(1)), "null is a gap");
            Assert.That(double.IsNaN(data.Series(1).Value(2)), "missing tail is a gap");
            Assert.That(data.HasData);
        }

        [Test]
        public void ReadsTabularRows()
        {
            var props = new Props(Obj(
                ("labels", List("day", "views", "users")),
                ("series", List(List("Mon", 100.0, 50.0), List("Tue", 200.0, null)))));
            var data = new CategoricalData();
            data.Read(props);
            Assert.That(data.Labels, Is.EqualTo(new[] { "Mon", "Tue" }));
            Assert.That(data.SeriesCount, Is.EqualTo(2));
            Assert.That(data.Series(1).Name, Is.EqualTo("users"));
            Assert.That(data.Series(0).Value(1), Is.EqualTo(200));
            Assert.That(double.IsNaN(data.Series(1).Value(1)));
        }

        [Test]
        public void ReusesSeriesObjectsAcrossReads()
        {
            var data = new CategoricalData();
            data.Read(new Props(Obj(("labels", List("a")), ("series", List(Series("S", 1.0))))));
            var first = data.Series(0);
            data.Read(new Props(Obj(("labels", List("a", "b")), ("series", List(Series("S", 1.0, 2.0))))));
            Assert.That(data.Series(0), Is.SameAs(first));
            Assert.That(first.Values.Count, Is.EqualTo(2));
        }

        [Test]
        public void ToleratesGarbage()
        {
            var data = new CategoricalData();
            data.Read(new Props(Obj(("labels", "solo"), ("series", 42.0))));
            Assert.That(data.Labels, Is.EqualTo(new[] { "solo" }));
            Assert.That(data.SeriesCount, Is.EqualTo(0));
            data.Read(new Props(null));
            Assert.That(data.HasData, Is.False);

            var mixed = new CategoricalData();
            mixed.Read(new Props(Obj(("labels", List(2024.0, null)), ("series", List(Series("S", "12", "x", true))))));
            Assert.That(mixed.Labels[0], Is.EqualTo("2024"));
            Assert.That(mixed.Series(0).Value(0), Is.EqualTo(12));
            Assert.That(double.IsNaN(mixed.Series(0).Value(1)));
        }

        [Test]
        public void ReadsSlicesFromArraysAndLegacySliceElements()
        {
            var data = new SliceData();
            data.Read(new Props(Obj(("labels", List("A", "B", "C")), ("values", List(3.0, 1.0)))));
            Assert.That(data.Count, Is.EqualTo(3));
            Assert.That(data.Values[2], Is.EqualTo(0), "value still streaming counts as 0");
            Assert.That(data.Total, Is.EqualTo(4));

            data.Read(new Props(Obj(("labels", List(Slice("Rent", 1350.0), Slice("Food", 620.0))))));
            Assert.That(data.Labels, Is.EqualTo(new[] { "Rent", "Food" }));
            Assert.That(data.Values[1], Is.EqualTo(620));
        }

        [Test]
        public void ReadsScatterPointsSkippingIncompleteOnes()
        {
            var props = new Props(Obj(("datasets", List(
                ScatterSeries("Europe", Point(0.8, 2.4, 84.0), Point(1.1, null), Point(-0.2, 2.5)),
                ScatterSeries("Asia")))));
            var data = new ScatterData();
            data.Read(props);
            Assert.That(data.SeriesCount, Is.EqualTo(2));
            var eu = data.Series(0);
            Assert.That(eu.Points.Count, Is.EqualTo(2));
            Assert.That(eu.Points[0].HasZ, Is.True);
            Assert.That(eu.Points[0].Z, Is.EqualTo(84));
            Assert.That(eu.Points[1].HasZ, Is.False);
            Assert.That(data.Series(1).Points.Count, Is.EqualTo(0));
            Assert.That(data.HasData);
        }
    }
}
