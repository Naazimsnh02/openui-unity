using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Components.Charts;
using OpenUI.Lang;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Gallery
{
    /// <summary>
    /// Renders every gallery program (<c>tests-data/gallery/&lt;Group&gt;/&lt;Component&gt;.oui</c>) and the
    /// four recordings through the real parser, session and standard registry into a runtime panel
    /// backed by a RenderTexture, and writes PNGs:
    /// <list type="bullet">
    /// <item><c>Logs/captures/&lt;theme&gt;/&lt;Group&gt;/&lt;Component&gt;.png</c>: one component program, 720 px wide.</item>
    /// <item><c>Logs/captures/&lt;theme&gt;/&lt;Group&gt;.png</c>: the group's contact sheet (two columns).</item>
    /// <item><c>Logs/captures/&lt;theme&gt;/recordings/&lt;name&gt;.png</c>: a recorded answer, full page.</item>
    /// </list>
    /// Explicit: needs a graphics device. Run Unity without <c>-nographics</c>:
    /// <c>tools/unity.ps1 -batchmode -projectPath . -runTests -testPlatform EditMode -testFilter GalleryCaptureTests -testResults TestResults/capture.xml -logFile Logs/capture.log</c>
    /// </summary>
    [Explicit, Category("Capture")]
    public class GalleryCaptureTests
    {
        private const int ViewWidth = 720;
        private const int NarrowWidth = 420;
        private const int Gap = 16;
        private const int LabelHeight = 28;
        private const int MaxComponentHeight = 2000;
        private const int SheetHeight = 8192;
        private const int RecordingHeight = 6000;
        private const float ImageWaitSeconds = 6f;
        private const float TransitionSeconds = 0.6f;

        private static readonly string[] Groups =
        {
            "Layout", "Content", "Buttons", "DataDisplay", "Cards", "Forms", "Tables", "Charts1D", "Charts2D", "ChartsScatter",
        };

        private static readonly string[] Recordings = { "revenue-dashboard", "signup-form", "laptop-compare", "tokyo-trip" };

        private static string Repo => Directory.GetCurrentDirectory();
        private static string OutDir => Path.Combine(Repo, "Logs", "captures");

        private Library _library;
        private FontAsset _font;
        private bool _uiToolkitFolderExisted;
        private bool _chartAnimations;
        private readonly List<string> _problems = new List<string>();

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            _uiToolkitFolderExisted = AssetDatabase.IsValidFolder("Assets/UI Toolkit");
            _library = StandardLibrary.Create();
            // The package's own body font (what .oui-view uses), not the editor's, so captures match builds.
            // It only styles the capture labels outside the views.
            _font = Resources.Load<FontAsset>("OpenUI/fonts/Inter SDF");
            Assert.That(_font, Is.Not.Null, "package font OpenUI/fonts/Inter SDF");
            _chartAnimations = ChartElement.AnimationsEnabled;
            ChartElement.AnimationsEnabled = false;
            ErrorBoundary.LogExceptions = false;
            LogAssert.ignoreFailingMessages = true;
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            ChartElement.AnimationsEnabled = _chartAnimations;
            ErrorBoundary.LogExceptions = true;
            // A PanelSettings/UIDocument in the editor may create the default runtime theme asset.
            if (!_uiToolkitFolderExisted && AssetDatabase.IsValidFolder("Assets/UI Toolkit"))
                AssetDatabase.DeleteAsset("Assets/UI Toolkit");
        }

        [UnityTest]
        public IEnumerator CaptureGallery([Values] ThemeMode mode)
        {
            _problems.Clear();
            var galleryDir = Path.Combine(Repo, "tests-data", "gallery");
            if (!Directory.Exists(galleryDir)) Assert.Ignore("tests-data/gallery not found");
            foreach (var group in Groups)
            {
                var files = Directory.GetFiles(Path.Combine(galleryDir, group), "*.oui").OrderBy(f => f, StringComparer.Ordinal).ToArray();
                var items = files.Select(f => (Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))).ToList();
                yield return CaptureSheet(mode, items, 2, SheetHeight, Path.Combine(OutDir, Theme(mode), group + ".png"),
                    Path.Combine(OutDir, Theme(mode), group));
            }
            WriteProblems(mode, "gallery");
        }

        [UnityTest]
        public IEnumerator CaptureRecordings([Values] ThemeMode mode)
        {
            _problems.Clear();
            var dir = Path.Combine(Repo, "tests-data", "recordings");
            if (!Directory.Exists(dir)) Assert.Ignore("tests-data/recordings not found");
            foreach (var name in Recordings)
            {
                var file = Path.Combine(dir, name + ".oui");
                if (!File.Exists(file)) continue;
                var items = new List<(string, string)> { (name, File.ReadAllText(file)) };
                yield return CaptureSheet(mode, items, 1, RecordingHeight, null, Path.Combine(OutDir, Theme(mode), "recordings"), false);
            }
            WriteProblems(mode, "recordings");
        }

        /// <summary>The table-heavy recordings at a phone-like width: <c>recordings-narrow/&lt;name&gt;.png</c>.</summary>
        [UnityTest]
        public IEnumerator CaptureNarrowRecordings([Values] ThemeMode mode)
        {
            _problems.Clear();
            var dir = Path.Combine(Repo, "tests-data", "recordings");
            if (!Directory.Exists(dir)) Assert.Ignore("tests-data/recordings not found");
            foreach (var name in new[] { "laptop-compare", "revenue-dashboard" })
            {
                var file = Path.Combine(dir, name + ".oui");
                if (!File.Exists(file)) continue;
                var items = new List<(string, string)> { (name, File.ReadAllText(file)) };
                yield return CaptureSheet(mode, items, 1, RecordingHeight, null, Path.Combine(OutDir, Theme(mode), "recordings-narrow"), false, NarrowWidth);
            }
            WriteProblems(mode, "recordings-narrow");
        }

        /// <summary>
        /// The revenue-dashboard bar chart (its "Bar" tab) at the panel scales a player uses
        /// (ScaleWithScreenSize from 1600x900): <c>bar-scale/&lt;scale&gt;.png</c>, for pixel artifacts.
        /// </summary>
        [UnityTest]
        public IEnumerator CaptureBarChartAtPlayerScales([Values] ThemeMode mode)
        {
            _problems.Clear();
            var file = Path.Combine(Repo, "tests-data", "recordings", "revenue-dashboard.oui");
            if (!File.Exists(file)) Assert.Ignore("tests-data/recordings not found");
            var program = File.ReadAllText(file).Replace(
                "tabs = Tabs([TabItem(\"line\", \"Line\", [lineChart]), TabItem(\"bar\", \"Bar\", [barChart])])",
                "tabs = Tabs([TabItem(\"bar\", \"Bar\", [barChart])])");
            Assert.That(program, Does.Contain("TabItem(\"bar\", \"Bar\", [barChart])])"));
            var items = new List<(string, string)> { ("revenue-bar", "root = Card([tabs])\n" + program.Substring(program.IndexOf("tabs = ", StringComparison.Ordinal))) };
            foreach (var scale in new[] { 1f, 0.8f, 1.2f, 1.35f })
            {
                yield return CaptureSheet(mode, items, 1, 900, Path.Combine(OutDir, Theme(mode), "bar-scale", scale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ".png"),
                    null, false, ViewWidth, scale);
            }
            WriteProblems(mode, "bar-scale");
        }

        private static string Theme(ThemeMode mode) => mode == ThemeMode.Light ? "light" : "dark";

        private void WriteProblems(ThemeMode mode, string what)
        {
            var path = Path.Combine(OutDir, Theme(mode), what + "-errors.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, string.Join("\n", _problems));
        }

        /// <summary>
        /// Renders <paramref name="items"/> as cells in a <paramref name="columns"/>-column grid in one
        /// panel, waits for layout, images and charts, then writes each cell (to
        /// <paramref name="cellDir"/>) and the whole grid (to <paramref name="sheetPath"/>, optional).
        /// </summary>
        private IEnumerator CaptureSheet(ThemeMode mode, List<(string name, string text)> items, int columns, int height,
            string sheetPath, string cellDir, bool labels = true, int viewWidth = ViewWidth, float scale = 1f)
        {
            int width = Gap + columns * (viewWidth + Gap);
            var rt = new RenderTexture(Mathf.CeilToInt(width * scale), Mathf.CeilToInt(height * scale), 24, RenderTextureFormat.ARGB32);
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.targetTexture = rt;
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = scale;
            settings.clearColor = true;
            settings.colorClearValue = Page(mode);
            settings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            var go = new GameObject("gallery-capture");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            var views = new List<(string name, VisualElement cell, OpenUIView view)>();
            try
            {
                yield return null;
                var root = doc.rootVisualElement;
                root.style.unityFontDefinition = FontDefinition.FromSDFFont(_font);
                root.style.backgroundColor = Page(mode);
                var grid = new VisualElement();
                grid.style.position = Position.Absolute;
                grid.style.left = 0;
                grid.style.top = 0;
                grid.style.width = width;
                grid.style.flexDirection = FlexDirection.Row;
                grid.style.flexWrap = Wrap.Wrap;
                grid.style.alignItems = Align.FlexStart;
                grid.style.paddingLeft = Gap;
                grid.style.paddingTop = Gap;
                root.Add(grid);

                foreach (var (name, text) in items)
                {
                    var cell = new VisualElement();
                    cell.style.width = viewWidth;
                    cell.style.marginRight = Gap;
                    cell.style.marginBottom = Gap;
                    if (labels)
                    {
                        var label = new Label(name);
                        label.style.height = LabelHeight;
                        label.style.fontSize = 13;
                        label.style.unityFontStyleAndWeight = FontStyle.Bold;
                        label.style.color = mode == ThemeMode.Light ? new Color(0.35f, 0.35f, 0.4f) : new Color(0.6f, 0.6f, 0.65f);
                        label.style.unityTextAlign = TextAnchor.MiddleLeft;
                        cell.Add(label);
                    }
                    var view = new OpenUIView
                    {
                        Library = _library,
                        Components = StandardLibrary.CreateRegistry(_library),
                        ShowDiagnostics = true,
                        AnimateEntries = false,
                        ThemeMode = mode,
                    };
                    view.style.width = viewWidth;
                    view.style.flexGrow = 0;
                    // Modals overlay the view: give them room (a host view usually fills the screen).
                    if (text.Contains("Modal(")) view.style.minHeight = 560;
                    view.style.borderTopLeftRadius = view.style.borderTopRightRadius = 8;
                    view.style.borderBottomLeftRadius = view.style.borderBottomRightRadius = 8;
                    cell.Add(view);
                    grid.Add(cell);
                    views.Add((name, cell, view));
                    try
                    {
                        view.SetResponse(text, false);
                    }
                    catch (Exception e)
                    {
                        _problems.Add(name + ": " + e.Message);
                    }
                }

                yield return Settle(root);

                foreach (var (name, _, view) in views)
                {
                    foreach (var err in view.Errors) _problems.Add(name + ": [" + err.Source + "/" + err.Code + "] " + err.StatementId + ": " + err.Message);
                }

                var tex = Read(rt);
                try
                {
                    if (cellDir != null)
                    {
                        Directory.CreateDirectory(cellDir);
                        foreach (var (name, cell, _) in views)
                        {
                            var r = cell.worldBound;
                            int h = Mathf.Min(Mathf.CeilToInt(r.height), MaxComponentHeight, height - Mathf.FloorToInt(r.y));
                            Save(tex, Mathf.FloorToInt(r.x), Mathf.FloorToInt(r.y), viewWidth, h, Path.Combine(cellDir, name + ".png"));
                        }
                    }
                    if (sheetPath != null)
                    {
                        int h = Mathf.Min(Mathf.CeilToInt(grid.layout.height * scale), rt.height);
                        Save(tex, 0, 0, rt.width, h, sheetPath);
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(tex);
                }
            }
            finally
            {
                foreach (var (_, _, view) in views) view.ClearAnswer();
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(settings.themeStyleSheet);
                UnityEngine.Object.DestroyImmediate(settings);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static Color Page(ThemeMode mode) =>
            mode == ThemeMode.Light ? new Color(0.93f, 0.93f, 0.95f) : new Color(0.03f, 0.03f, 0.035f);

        /// <summary>Lets layout, scheduled work, image downloads and charts settle.</summary>
        private static IEnumerator Settle(VisualElement root)
        {
            for (int i = 0; i < 8; i++) yield return Frame();
            float until = Time.realtimeSinceStartup + ImageWaitSeconds;
            while (Time.realtimeSinceStartup < until && root.Query<VisualElement>(className: ImageLoader.LoadingClassName).ToList().Count > 0)
                yield return Frame();
            root.Query<ChartElement>().ForEach(c => c.FinishAnimations());
            // Let USS transitions (image fade-in, accordion height) finish.
            float settled = Time.realtimeSinceStartup + TransitionSeconds;
            while (Time.realtimeSinceStartup < settled) yield return Frame();
        }

        private static object Frame()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            return null;
        }

        private static Texture2D Read(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        /// <summary>Writes a region given in panel coordinates (top-left origin) as a PNG.</summary>
        private static void Save(Texture2D tex, int x, int y, int w, int h, string path)
        {
            x = Mathf.Clamp(x, 0, tex.width - 1);
            w = Mathf.Clamp(w, 1, tex.width - x);
            y = Mathf.Clamp(y, 0, tex.height - 1);
            h = Mathf.Clamp(h, 1, tex.height - y);
            var pixels = tex.GetPixels(x, tex.height - y - h, w, h);
            var crop = new Texture2D(w, h, TextureFormat.RGBA32, false);
            crop.SetPixels(pixels);
            crop.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, crop.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(crop);
        }
    }
}
