using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Components.D3;

namespace OpenUI.UIToolkit.Tests.Components
{
    public class TableTests
    {
        private static ElementNode Col(string label, OuiList data, string type = null)
        {
            var c = I("Col", ("label", label), ("data", data));
            if (type != null) c.Props["type"] = type;
            return c;
        }

        private static ElementNode Table(params ElementNode[] cols) => S("tbl", "Table", ("columns", new OuiList(cols)));

        [Test]
        public void HeadersCellsAndNumberColumns()
        {
            var view = View();
            view.RenderTree(Table(Col("Month", List("Jan", "Feb")), Col("Revenue ($K)", List(352.0, 368.5), "number")), false);
            var t = Find<TableComponent>(view, "tbl");
            Assert.That(t.ColumnCount, Is.EqualTo(2));
            Assert.That(t.RowCount, Is.EqualTo(2));
            Assert.That(t.HeaderAt(1).text, Is.EqualTo("Revenue ($K)"));
            Assert.That(t.CellAt(0, 1).Label.text, Is.EqualTo("Feb"));
            Assert.That(t.CellAt(1, 1).Label.text, Is.EqualTo("368.5"));
            Assert.That(t.CellAt(1, 0).ClassListContains("oui-table__cell--number"), Is.True);
            Assert.That(t.HeaderAt(1).ClassListContains("oui-table__head--number"), Is.True);
            Assert.That(t.CellAt(0, 1).ClassListContains("oui-table__cell--even"), Is.True, "zebra rows");
        }

        [Test]
        public void NumericCellsShareTheirRow()
        {
            // Cells of one row live in one row element, so a right-aligned number can never drift
            // above or below its row's text; headers share the header row.
            var view = View();
            view.RenderTree(Table(Col("Item", List("Plasma cutter", "Grav boots")), Col("Stock", List(4.0, 7.0), "number"),
                Col("Price", List(320.0, 180.0), "number")), false);
            var t = Find<TableComponent>(view, "tbl");
            for (int r = 0; r < 2; r++)
            {
                var row = t.CellAt(0, r).parent;
                Assert.That(row.ClassListContains("oui-table__row"), Is.True);
                Assert.That(t.CellAt(1, r).parent, Is.SameAs(row));
                Assert.That(t.CellAt(2, r).parent, Is.SameAs(row));
                Assert.That(row.IndexOf(t.CellAt(2, r)), Is.EqualTo(2));
            }
            Assert.That(t.HeaderAt(1).parent, Is.SameAs(t.HeaderAt(0).parent));
            Assert.That(t.HeaderAt(2).parent, Is.SameAs(t.HeaderAt(0).parent));
        }

        [Test]
        public void RowsAddedMidStreamKeepExistingCells()
        {
            var view = View();
            view.RenderTree(Table(Col("Month", List("Jan"))), true);
            var t = Find<TableComponent>(view, "tbl");
            var jan = t.CellAt(0, 0);
            var janLabel = jan.Label;

            view.RenderTree(Table(Col("Month", List("Jan", "Feb")), Col("Revenue", List(352.0))), true);
            var feb = t.CellAt(0, 1);
            view.RenderTree(Table(Col("Month", List("Jan", "Feb", "Mar")), Col("Revenue", List(352.0, 368.0, 395.0), "number")), false);

            Assert.That(t.CellAt(0, 0), Is.SameAs(jan));
            Assert.That(t.CellAt(0, 0).Label, Is.SameAs(janLabel));
            Assert.That(t.CellAt(0, 1), Is.SameAs(feb));
            Assert.That(t.CellAt(1, 2).Label.text, Is.EqualTo("395"));
            Assert.That(t.CellAt(0, 2).ClassListContains("oui-table__cell--last"), Is.True);
            Assert.That(t.CellAt(0, 1).ClassListContains("oui-table__cell--last"), Is.False);
        }

        [Test]
        public void ComponentCellsRenderAndUpdateInPlace()
        {
            var view = View();
            var tags = List(I("Tag", ("text", "ETH"), ("size", "sm")), I("Tag", ("text", "KEN")));
            view.RenderTree(Table(Col("Country", tags)), true);
            var t = Find<TableComponent>(view, "tbl");
            var tag = t.CellAt(0, 0).Slot.Q<TagElement>();
            Assert.That(tag, Is.Not.Null);
            Assert.That(tag.Text, Is.EqualTo("ETH"));

            view.RenderTree(Table(Col("Country", List(I("Tag", ("text", "ETH!"), ("size", "sm")), I("Tag", ("text", "KEN"))))), false);
            Assert.That(t.CellAt(0, 0).Slot.Q<TagElement>(), Is.SameAs(tag));
            Assert.That(tag.Text, Is.EqualTo("ETH!"));
            AssertNoRenderErrors(view, "tag cells");
        }

        [Test]
        public void PagesTenRowsAtATime()
        {
            var view = View();
            var months = new OuiList(Enumerable.Range(1, 12).Select(i => (object)("M" + i)));
            view.RenderTree(Table(Col("Month", months)), false);
            var t = Find<TableComponent>(view, "tbl");
            Assert.That(t.PageCount, Is.EqualTo(2));
            Assert.That(t.VisibleRows, Is.EqualTo(10));
            var firstCell = t.CellAt(0, 0);

            t.GoTo(1);
            Assert.That(t.VisibleRows, Is.EqualTo(2));
            Assert.That(t.CellAt(0, 0), Is.SameAs(firstCell), "cells are reused across pages");
            Assert.That(t.CellAt(0, 1).Label.text, Is.EqualTo("M12"));
        }

        [Test]
        public void ColAloneRendersNothing()
        {
            var view = View();
            view.RenderTree(S("c", "Col", ("label", "x"), ("data", List(1.0))), false);
            AssertNoRenderErrors(view, "col");
            Assert.That(view.Content[0].style.display.value, Is.EqualTo(DisplayStyle.None));
        }
    }

    public class EditableTableTests
    {
        private static ElementNode Editable(OuiList rows) => S("et", "EditableTable", ("name", "sites"),
            ("columns", List(
                Obj(("type", "text"), ("key", "site"), ("header", "Site"), ("width", 220.0)),
                Obj(("type", "select"), ("key", "country"), ("header", "Country"),
                    ("options", List(Obj(("value", "de"), ("label", "Germany")), Obj(("value", "fr"), ("label", "France"))))),
                Obj(("type", "number"), ("key", "target"), ("header", "Target")))),
            ("data", rows));

        private static OuiObject Row(string id, string site, string country, double target) =>
            Obj(("id", id), ("values", List(site, country, target)));

        [Test]
        public void RendersEditorsPerColumnType()
        {
            var view = View();
            view.RenderTree(Editable(List(Row("s-101", "Charité Berlin", "de", 48))), false);
            var t = Find<EditableTableComponent>(view, "et");
            Assert.That(t.HeaderAt(2).text, Is.EqualTo("Target"));
            Assert.That(t.CellAt(0, 0).Text.value, Is.EqualTo("Charité Berlin"));
            Assert.That(t.CellAt(1, 0).Select.value, Is.EqualTo("Germany"));
            Assert.That(t.CellAt(2, 0).Text.value, Is.EqualTo("48"));
        }

        [Test]
        public void StreamedRowsKeepEditors()
        {
            var view = View();
            view.RenderTree(Editable(List(Row("s-101", "Char", "de", 4))), true);
            var t = Find<EditableTableComponent>(view, "et");
            var cell = t.CellAt(0, 0);
            Assert.That(cell.enabledSelf, Is.False, "disabled while streaming");
            view.RenderTree(Editable(List(Row("s-101", "Charité Berlin", "de", 48), Row("s-102", "Pitié", "fr", 36))), false);
            Assert.That(t.CellAt(0, 0), Is.SameAs(cell));
            Assert.That(cell.Text.value, Is.EqualTo("Charité Berlin"));
            Assert.That(t.CellAt(1, 1).Select.value, Is.EqualTo("France"));
        }

        [Test]
        public void EditsCountResetAndSaveWritesTheField()
        {
            var view = View();
            var events = new List<ActionEvent>();
            view.ActionTriggered += events.Add;
            view.RenderTree(Editable(List(Row("s-101", "Charité Berlin", "de", 48), Row("s-102", "Pitié", "fr", 36))), false);
            var t = Find<EditableTableComponent>(view, "et");

            t.CellAt(2, 0).Edit("52");
            t.CellAt(1, 1).Edit("Germany");
            Assert.That(t.ChangedCellCount, Is.EqualTo(2));
            Assert.That(t.Rows[0].Values[2], Is.EqualTo(52.0));
            Assert.That(t.Rows[1].Values[1], Is.EqualTo("de"));

            t.Reset();
            Assert.That(t.ChangedCellCount, Is.EqualTo(0));
            Assert.That(t.CellAt(2, 0).Text.value, Is.EqualTo("48"));

            t.CellAt(0, 1).Edit("Hôpital Pitié");
            t.Save();
            Assert.That(t.ChangedCellCount, Is.EqualTo(0));
            var stored = view.Session.GetFieldValue("sites", "sites") as OuiList;
            Assert.That(stored, Is.Not.Null);
            var second = (OuiObject)stored[1];
            Assert.That(second["id"], Is.EqualTo("s-102"));
            Assert.That(((OuiList)second["values"])[0], Is.EqualTo("Hôpital Pitié"));
            Assert.That(events.Count, Is.EqualTo(1));
            Assert.That(events[0].HumanFriendlyMessage, Is.EqualTo("Save Changes"));
            Assert.That(events[0].FormName, Is.EqualTo("sites"));

            // The saved field wins over the data prop on the next update.
            view.RenderTree(Editable(List(Row("s-101", "Charité Berlin", "de", 48), Row("s-102", "Pitié", "fr", 36))), false, true);
            Assert.That(t.CellAt(0, 1).Text.value, Is.EqualTo("Hôpital Pitié"));
        }

        [Test]
        public void UnsavedEditsSurviveColumnsStreamingIn()
        {
            var view = View();
            var oneColumn = S("et", "EditableTable", ("name", "sites"),
                ("columns", List(Obj(("type", "text"), ("key", "site"), ("header", "Site")))),
                ("data", List(Row("s-101", "Charité Berlin", "de", 48))));
            view.RenderTree(oneColumn, true);
            var t = Find<EditableTableComponent>(view, "et");
            view.RenderTree(oneColumn, false);
            t.CellAt(0, 0).Edit("Charité <b>Mitte</b>");

            // More columns arrive while the edit is unsaved: rows grow instead of indexing past their values.
            Assert.DoesNotThrow(() => view.RenderTree(Editable(List(Row("s-101", "Charité Berlin", "de", 48))), false));
            Assert.That(view.Tree.RenderErrors, Is.Empty);
            Assert.That(t.Rows[0].Values.Length, Is.EqualTo(3));
            Assert.That(t.CellAt(0, 0).Text.value, Is.EqualTo("Charité <b>Mitte</b>"), "the unsaved edit is kept");
            Assert.That(t.ChangedCellCount, Is.EqualTo(1));

            // Cell text is data, not markup.
            t.CellAt(0, 0).Query<TextElement>().ForEach(te => Assert.That(te.enableRichText, Is.False));
            t.CellAt(1, 0).Query<TextElement>().ForEach(te => Assert.That(te.enableRichText, Is.False));
            Assert.That(t.CellAt(1, 0).Select.formatListItemCallback("<b>France</b>"), Is.EqualTo("<noparse><b>France</b></noparse>"));
        }
    }
}
