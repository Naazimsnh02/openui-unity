using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenUI.Lang;
using UnityEngine;

namespace OpenUI.UIToolkit.Tests.Components
{
    /// <summary>
    /// Renders each D1 component's gallery program (tests-data/gallery) through OpenUIView and the
    /// real session, in one piece and streamed in small chunks, and checks for render errors.
    /// </summary>
    public class D1GalleryTests
    {
        private static readonly string[] Files =
        {
            "Layout/Stack", "Layout/Tabs", "Layout/TabItem", "Layout/Accordion", "Layout/AccordionItem",
            "Layout/Steps", "Layout/StepsItem", "Layout/Carousel", "Layout/Modal", "Layout/Separator",
            "Content/Card", "Content/CardHeader", "Content/TextContent", "Content/MarkDownRenderer",
            "Content/Callout", "Content/TextCallout", "Content/Image", "Content/ImageBlock",
            "Content/ImageGallery", "Content/CodeBlock", "Content/InlineHeader",
            "Buttons/Button", "Buttons/Buttons", "Buttons/IconButton",
        };

        private static string GalleryDir => Path.Combine(Directory.GetCurrentDirectory(), "tests-data", "gallery");

        [SetUp]
        public void SetUp()
        {
            ErrorBoundary.LogExceptions = false;
            if (!Directory.Exists(GalleryDir)) Assert.Ignore("tests-data/gallery not found");
        }

        private UnityEditor.EditorWindow _window;

        [TearDown]
        public void TearDown()
        {
            ErrorBoundary.LogExceptions = true;
            if (_window != null) _window.Close();
            _window = null;
        }

        [TestCaseSource(nameof(Files))]
        public void GalleryProgramRenders(string file)
        {
            var component = file.Substring(file.IndexOf('/') + 1);
            var text = File.ReadAllText(Path.Combine(GalleryDir, file + ".oui"));

            // In one piece, through the real session.
            var view = Programs.View();
            _window = ScriptableObject.CreateInstance<UnityEditor.EditorWindow>();
            _window.Show();
            _window.rootVisualElement.Add(view); // attach paths: overlays, scroll geometry
            Programs.Batch(view, text);
            D1.AssertNoErrors(view);
            var root = view.Session.Root;
            Assert.That(root, Is.Not.Null, "program has a root");
            int expected = ExpectedInstances(component);
            int found = Programs.Count(root, component);
            if (expected > 0) Assert.That(found, Is.EqualTo(expected), "instances of " + component + " in the evaluated tree");
            else Assert.That(found, Is.GreaterThan(0));
            int mounts = view.Tree.MountCount;
            Assert.That(mounts, Is.GreaterThan(0));

            // Streamed in small chunks: AppendChunk (one flush per chunk), then Complete.
            var streamed = Programs.View();
            Programs.Stream(streamed, Programs.RandomChunks(text, file.Length * 31 + text.Length), _ => D1.AssertNoErrors(streamed));
            D1.AssertNoErrors(streamed);
            // Tabs and Accordion follow the streaming section, so the open panel (and the mount
            // count) may legitimately differ from the one-piece render.
            Assert.That(streamed.Tree.MountCount, Is.GreaterThan(0));
            Assert.That(Programs.Count(streamed.Session.Root, component), Is.EqualTo(found), "streamed tree equals the batch tree");
        }

        private static int ExpectedInstances(string component)
        {
            var index = Path.Combine(GalleryDir, "index.json");
            if (!File.Exists(index)) return 0;
            var m = Regex.Match(File.ReadAllText(index), "\"" + component + "\":\\s*\\{.*?\"instances\":\\s*(\\d+)", RegexOptions.Singleline);
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }
    }
}
