using System.Collections;
using System.IO;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Components.Charts;
using OpenUI.Lang;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Charts.ChartTestUtil;

namespace OpenUI.UIToolkit.Tests.Charts
{
    /// <summary>
    /// Renders sample charts into a RenderTexture through a runtime panel and writes PNGs to
    /// Logs/chart-captures, for eyeballing the look in both themes. Explicit: needs a graphics
    /// device (run without -nographics, with -testFilter ChartCaptureTests).
    /// </summary>
    [Explicit]
    public class ChartCaptureTests
    {
        private sealed class Column : OpenUIComponent
        {
            private VisualElement _root;

            protected override VisualElement Create(RenderContext ctx)
            {
                _root = new VisualElement();
                _root.style.flexDirection = FlexDirection.Row;
                _root.style.flexWrap = Wrap.Wrap;
                return _root;
            }

            protected override void Update(Props props, RenderContext ctx) => ctx.RenderChildren(_root, props.Raw("children"));
        }

        private sealed class Cell : OpenUIComponent
        {
            private VisualElement _root;
            private Label _title;
            private VisualElement _body;

            protected override VisualElement Create(RenderContext ctx)
            {
                _root = new VisualElement();
                _root.style.width = new Length(48, LengthUnit.Percent);
                _root.style.marginRight = 12;
                _root.style.marginBottom = 12;
                _root.style.paddingLeft = _root.style.paddingRight = 14;
                _root.style.paddingTop = _root.style.paddingBottom = 12;
                _root.style.borderTopLeftRadius = _root.style.borderTopRightRadius = 10;
                _root.style.borderBottomLeftRadius = _root.style.borderBottomRightRadius = 10;
                _root.AddToClassList("capture-cell");
                _title = new Label();
                _title.style.unityFontStyleAndWeight = FontStyle.Bold;
                _title.style.marginBottom = 6;
                _body = new VisualElement();
                _root.Add(_title);
                _root.Add(_body);
                return _root;
            }

            protected override void Update(Props props, RenderContext ctx)
            {
                _title.text = props.String("title", "");
                ctx.RenderChildren(_body, props.Raw("children"));
            }
        }

        private static ElementNode Tree()
        {
            var quarters = List("Q1", "Q2", "Q3", "Q4");
            var starter = Series("Starter", 182.0, 196.0, 214.0, 231.0);
            var pro = Series("Pro", 540.0, 588.0, 642.0, 705.0);
            var ent = Series("Enterprise", 1210.0, 1325.0, 1388.0, 1542.0);
            var days = List("1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14");
            var visits = Series("Sessions", 8420.0, 9105.0, 8890.0, 9760.0, 10230.0, 7410.0, 6980.0, 9850.0, 10420.0, 11030.0, null, 11880.0, 8120.0, 7650.0);
            var signups = Series("Sign-ups", 3120.0, 3400.0, 3280.0, 3650.0, 4010.0, 2550.0, 2300.0, 3720.0, 3980.0, 4270.0, null, 4550.0, 2900.0, 2710.0);
            var hours = List("06:00", "08:00", "10:00", "12:00", "14:00", "16:00", "18:00");
            var hospitals = List("St. Mary's Regional Medical Center", "Lakeside Community Hospital", "University Hospital North", "Riverside General");

            ElementNode C(string id, string title, ElementNode chart) =>
                Named("cell-" + id, "Cell", ("title", title), ("children", List(chart)));

            return Named("root", "Column", ("children", List(
                C("bar", "BarChart grouped", Named("bar", "BarChart", ("labels", quarters), ("series", List(starter, pro, ent)), ("variant", "grouped"), ("xLabel", "Quarter"), ("yLabel", "Revenue ($k)"), ("height", 240.0))),
                C("stack", "BarChart stacked", Named("stack", "BarChart", ("labels", quarters), ("series", List(starter, pro, ent)), ("variant", "stacked"), ("height", 240.0))),
                C("line", "LineChart natural", Named("line", "LineChart", ("labels", days), ("series", List(visits, signups)), ("xLabel", "Day"), ("yLabel", "Sessions"), ("height", 220.0))),
                C("area", "AreaChart step / stacked", Named("area", "AreaChart", ("labels", hours), ("series", List(Series("Import", 1.8, 1.1, 0.0, 0.0, 0.0, 0.4, 2.6), Series("Export", 0.0, 0.0, 1.2, 2.9, 2.1, 0.0, 0.0))), ("variant", "natural"), ("height", 220.0))),
                C("hbar", "HorizontalBarChart", Named("hbar", "HorizontalBarChart", ("labels", hospitals), ("series", List(Series("Triage", 9.0, 12.0, 14.0, 15.0), Series("Waiting", 21.0, 30.0, 35.0, 44.0))), ("variant", "stacked"), ("xLabel", "Hospital"), ("yLabel", "Minutes"))),
                C("radar", "RadarChart", Named("radar", "RadarChart", ("labels", List("Goals", "Assists", "Dribbles", "Key passes", "Pressures", "Aerials")), ("series", List(Series("Saka", 78.0, 95.0, 82.0, 97.0, 74.0, 40.0), Series("Salah", 99.0, 93.0, 70.0, 88.0, 51.0, 35.0))))),
                C("pie", "PieChart pie", Named("pie", "PieChart", ("labels", List("Compute", "Storage", "Database", "Networking", "Other")), ("values", List(21480.0, 9320.0, 11050.0, 4120.0, 2340.0)))),
                C("donut", "PieChart donut", Named("donut", "PieChart", ("labels", List("Platform", "Data", "Growth", "Mobile")), ("values", List(19870.0, 15240.0, 8150.0, 5050.0)), ("variant", "donut"))),
                C("semi", "PieChart semicircular", Named("semi", "PieChart", ("labels", List("Spent", "Remaining")), ("values", List(48310.0, 11690.0)), ("variant", "donut"), ("appearance", "semiCircular"))),
                C("radial", "RadialChart", Named("radial", "RadialChart", ("labels", List("Move", "Exercise", "Stand")), ("values", List(88.6, 140.0, 75.0)))),
                C("ssb", "SingleStackedBarChart", Named("ssb", "SingleStackedBarChart", ("labels", List("Apps", "Photos", "Documents", "System", "Free")), ("values", List(142.0, 96.0, 61.0, 95.0, 118.0)))),
                C("scatter", "ScatterChart", Named("scatter", "ScatterChart", ("datasets", List(
                    ScatterSeries("VW Golf", Point(12, 27.9), Point(45, 21.5), Point(88, 15.2), Point(130, 10.4)),
                    ScatterSeries("Tesla", Point(15, 38.5, 4.0), Point(52, 31.0, 7.0), Point(98, 24.2, 3.0)))), ("xLabel", "Mileage (k km)"), ("yLabel", "Price (€k)")))
            )));
        }

        [UnityTest]
        public IEnumerator CaptureDark() => Capture(ThemeMode.Dark, "charts-dark.png", 1f);

        [UnityTest]
        public IEnumerator CaptureLight() => Capture(ThemeMode.Light, "charts-light.png", 1f);

        [UnityTest]
        public IEnumerator CaptureMidAnimation() => Capture(ThemeMode.Dark, "charts-mid.png", 0.18f);

        private static IEnumerator Capture(ThemeMode mode, string file, float progressSeconds)
        {
            ChartElement.AnimationsEnabled = true;
            var rt = new RenderTexture(1200, 1900, 24, RenderTextureFormat.ARGB32);
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.targetTexture = rt;
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.clearColor = true;
            settings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            var go = new GameObject("chart-capture");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            try
            {
                yield return null;
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                var registry = StandardLibrary.CreateRegistry();
                registry.Register("Column", () => new Column());
                registry.Register("Cell", () => new Cell());
                var view = new OpenUIView { Components = registry, ShowDiagnostics = true, AnimateEntries = false, ThemeMode = mode };
                view.style.unityFontDefinition = FontDefinition.FromFont(font);
                view.style.width = 1200;
                view.style.height = 1900;
                doc.rootVisualElement.Add(view);
                view.RenderTree(Tree(), false);
                view.Query<VisualElement>(className: "capture-cell").ForEach(c =>
                    c.style.backgroundColor = mode == ThemeMode.Dark ? new Color(0.067f, 0.067f, 0.075f) : Color.white);

                for (int i = 0; i < 6; i++)
                {
                    EditorApplication.QueuePlayerLoopUpdate();
                    yield return null;
                }
                view.Query<ChartElement>().ForEach(c =>
                {
                    if (progressSeconds >= 1f) c.FinishAnimations();
                    else c.Advance(progressSeconds);
                });
                for (int i = 0; i < 4; i++)
                {
                    EditorApplication.QueuePlayerLoopUpdate();
                    yield return null;
                }

                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "chart-captures"));
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                Assert.That(view.Tree.RenderErrors, Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(settings);
                rt.Release();
            }
        }
    }
}
