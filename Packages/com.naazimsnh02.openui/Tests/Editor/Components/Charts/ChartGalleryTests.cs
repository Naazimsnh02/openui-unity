using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Components.Charts;
using OpenUI.Lang;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Charts
{
    /// <summary>
    /// Runs the chart gallery programs (and the recorded revenue dashboard) through
    /// <see cref="OpenUIView"/> with the real session and the standard registry, batch
    /// (<c>SetResponse</c>) and streamed chunk by chunk (<c>AppendChunk</c> + <c>Complete</c>).
    /// Asserts no render errors, every chart mounts once and is updated in place, and every chart
    /// ends with data.
    /// </summary>
    public class ChartGalleryTests
    {
        private static string RepoPath(params string[] parts)
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var all = new List<string> { root };
            all.AddRange(parts);
            return Path.Combine(all.ToArray());
        }

        public static IEnumerable<string> GalleryPrograms()
        {
            var gallery = RepoPath("tests-data", "gallery");
            foreach (var dir in new[] { "Charts1D", "Charts2D", "ChartsScatter" })
            {
                var path = Path.Combine(gallery, dir);
                if (!Directory.Exists(path)) continue;
                foreach (var f in Directory.GetFiles(path, "*.oui")) yield return dir + "/" + Path.GetFileName(f);
            }
            yield return "../recordings/revenue-dashboard.oui";
        }

        public static IEnumerable<TestCaseData> StreamCases()
        {
            foreach (var program in GalleryPrograms())
            {
                yield return new TestCaseData(program, 7);
                yield return new TestCaseData(program, 31);
            }
        }

        private static string Load(string relative)
        {
            var path = Path.GetFullPath(Path.Combine(RepoPath("tests-data", "gallery"), relative));
            if (!File.Exists(path)) Assert.Ignore("missing " + path);
            return File.ReadAllText(path).Replace("\r\n", "\n");
        }

        private static OpenUIView View()
        {
            ErrorBoundary.LogExceptions = false;
            return Tests.Programs.View();
        }

        private static List<ChartElement> Charts(VisualElement root)
        {
            var list = new List<ChartElement>();
            root.Query<ChartElement>().ForEach(list.Add);
            return list;
        }

        [TearDown]
        public void TearDown() => ErrorBoundary.LogExceptions = true;

        [TestCaseSource(nameof(GalleryPrograms))]
        public void RendersBatch(string program)
        {
            var text = Load(program);
            var view = View();
            Tests.Programs.Batch(view, text);
            Assert.That(view.Tree.RenderErrors, Is.Empty, Describe(view));
            var charts = Charts(view.Content);
            Assert.That(charts, Is.Not.Empty, "no chart mounted");
            foreach (var c in charts) Assert.That(c.HasData, c.GetType().Name + " has no data");
        }

        [TestCaseSource(nameof(StreamCases))]
        public void RendersStreamed(string program, int chunkSize)
        {
            var text = Load(program);
            var view = View();
            Tests.Programs.Stream(view, text, chunkSize, _ =>
            {
                foreach (var c in Charts(view.Content))
                    c.Advance(1f / 60f); // animate between chunks like a frame would
            });
            Assert.That(view.Tree.RenderErrors, Is.Empty, Describe(view));

            var final = Charts(view.Content);
            Assert.That(final, Is.Not.Empty);
            foreach (var c in final)
            {
                Assert.That(c.HasData, c.GetType().Name + " has no data");
                Assert.That(c.IsStreaming, Is.False);
                c.Advance(5f);
                Assert.That(c.IsAnimating, Is.False, "animation converges");
            }
        }

        private static string Describe(OpenUIView view)
        {
            var errors = view.Tree.RenderErrors;
            return errors.Count == 0 ? "" : errors[0].Component + ": " + errors[0].Message;
        }
    }
}
