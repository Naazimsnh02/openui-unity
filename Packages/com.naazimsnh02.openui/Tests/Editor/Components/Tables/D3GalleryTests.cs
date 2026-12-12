using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenUI.Components;
using static OpenUI.UIToolkit.Tests.Components.D3;

namespace OpenUI.UIToolkit.Tests.Components
{
    /// <summary>
    /// The gallery examples of the Cards, DataDisplay and Tables groups, and the two recorded model
    /// answers that use them most, rendered in one pass and streamed in small chunks: no render errors.
    /// </summary>
    public class D3GalleryTests
    {
        public static IEnumerable<string> GalleryFiles()
        {
            var root = TestsData();
            if (root == null)
            {
                // One case that ignores itself (Read), rather than an empty source, which NUnit fails.
                yield return "(tests-data not found)";
                yield break;
            }
            foreach (var group in new[] { "Cards", "DataDisplay", "Tables" })
            {
                var dir = Path.Combine(root, "gallery", group);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir, "*.oui").OrderBy(f => f))
                    yield return group + "/" + Path.GetFileName(f);
            }
        }

        public static IEnumerable<string> Recordings() => new[] { "revenue-dashboard.oui", "laptop-compare.oui" };

        private static string Read(params string[] parts)
        {
            var root = TestsData();
            if (root == null) Assert.Ignore("tests-data not found next to the package");
            return File.ReadAllText(Path.Combine(new[] { root }.Concat(parts).ToArray()));
        }

        [TestCaseSource(nameof(GalleryFiles))]
        public void GalleryRendersBatchAndStreamed(string file)
        {
            var text = Read("gallery", file);
            var view = View();
            RenderBatch(view, text);
            AssertNoRenderErrors(view, file + " batch");
            Assert.That(view.Tree.MountCount, Is.GreaterThan(1), file + " rendered something");

            var streamed = View();
            RenderStreamed(streamed, text, 11);
            AssertNoRenderErrors(streamed, file + " streamed");
            Assert.That(streamed.Tree.MountCount, Is.EqualTo(view.Tree.MountCount), file + ": streamed equals batch");
        }

        [TestCaseSource(nameof(Recordings))]
        public void RecordingRendersBatchAndStreamed(string file)
        {
            var text = Read("recordings", file);
            var view = View();
            RenderBatch(view, text);
            AssertNoRenderErrors(view, file + " batch");

            var streamed = View();
            TableComponent table = null;
            TableCell firstCell = null;
            RenderStreamed(streamed, text, 9, _ =>
            {
                var t = Find<TableComponent>(streamed, "tbl");
                if (t != null && table == null) table = t;
                if (t != null) Assert.That(t, Is.SameAs(table), "table mounted once");
                if (firstCell == null && t != null && t.ColumnCount > 0 && t.VisibleRows > 0) firstCell = t.CellAt(0, 0);
            });
            AssertNoRenderErrors(streamed, file + " streamed");
            Assert.That(streamed.Tree.MountCount, Is.EqualTo(view.Tree.MountCount), file + ": streamed equals batch");

            table ??= Find<TableComponent>(streamed, "tbl");
            Assert.That(table, Is.Not.Null, "table rendered");
            Assert.That(table.RowCount, Is.GreaterThanOrEqualTo(9));
            Assert.That(table.CellAt(0, 0), Is.SameAs(firstCell), "first cell kept while rows streamed in");
        }
    }
}
