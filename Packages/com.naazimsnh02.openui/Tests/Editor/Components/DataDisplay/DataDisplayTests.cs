using System.Collections.Generic;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Components.D3;

namespace OpenUI.UIToolkit.Tests.Components
{
    public class IconTests
    {
        [Test]
        public void FontAndCodepointsLoad()
        {
            Assert.That(LucideIcons.Font, Is.Not.Null, "lucide.ttf in Resources/OpenUI");
            Assert.That(LucideIcons.Count, Is.GreaterThan(1500));
            Assert.That(LucideIcons.TryGetCodepoint("circle-check", out var cp), Is.True);
            Assert.That(cp, Is.GreaterThanOrEqualTo(0xE000));
        }

        [Test]
        public void KnownNameDrawsItsGlyph()
        {
            var icon = new IconElement("circle-dollar-sign");
            LucideIcons.TryGetCodepoint("circle-dollar-sign", out var cp);
            Assert.That(icon.Glyph, Is.EqualTo(char.ConvertFromUtf32(cp)));
            Assert.That(icon.IsFallback, Is.False);
            Assert.That(icon.IconName, Is.EqualTo("circle-dollar-sign"));
        }

        [Test]
        public void AliasesAndOtherCasingsResolve()
        {
            Assert.That(LucideIcons.IsKnown("alert-triangle"), Is.True, "lucide alias");
            Assert.That(LucideIcons.IsKnown("CircleCheck"), Is.True);
            Assert.That(LucideIcons.IsKnown("circle_check"), Is.True);
            Assert.That(LucideIcons.IsKnown("Undo2"), Is.True);
            Assert.That(LucideIcons.Normalize("ArrowUpRight"), Is.EqualTo("arrow-up-right"));
        }

        [Test]
        public void UnknownNameFallsBackByCategoryThenCircleDot()
        {
            var icon = new IconElement("definitely-not-an-icon") { Category = "finance" };
            Assert.That(icon.IsFallback, Is.True);
            Assert.That(icon.ClassListContains(IconElement.FallbackUssClassName), Is.True);
            Assert.That(icon.Glyph, Is.EqualTo(LucideIcons.GlyphFor("dollar-sign")));

            icon.Category = null;
            Assert.That(icon.Glyph, Is.EqualTo(LucideIcons.GlyphFor("circle-dot")));

            icon.IconName = "";
            Assert.That(icon.Glyph, Is.EqualTo(""));
            Assert.That(icon.IsFallback, Is.False);
        }

        [Test]
        public void IconComponentUpdatesInPlace()
        {
            var view = View();
            view.RenderTree(S("i", "Icon", ("name", "su")), true);
            var el = view.Content[0];
            view.RenderTree(S("i", "Icon", ("name", "sun"), ("category", "weather")), false);
            Assert.That(view.Content[0], Is.SameAs(el));
            Assert.That(((IconElement)el).Glyph, Is.EqualTo(LucideIcons.GlyphFor("sun")));
            AssertNoRenderErrors(view, "icon");
        }
    }

    public class TagTests
    {
        [Test]
        public void TagUpdatesTextVariantAndIconInPlace()
        {
            var view = View();
            view.RenderTree(S("t", "Tag", ("text", "Pa")), true);
            var tag = (TagElement)view.Content[0];
            Assert.That(tag.ClassListContains("oui-tag--md"), Is.True);
            Assert.That(tag.ClassListContains("oui-tag--neutral"), Is.True);

            view.RenderTree(S("t", "Tag", ("text", "Paid"), ("icon", I("Icon", ("name", "circle-check"))), ("size", "sm"), ("variant", "success")), false);
            Assert.That(view.Content[0], Is.SameAs(tag));
            Assert.That(tag.Text, Is.EqualTo("Paid"));
            Assert.That(tag.ClassListContains("oui-tag--sm"), Is.True);
            Assert.That(tag.ClassListContains("oui-tag--md"), Is.False);
            Assert.That(tag.ClassListContains("oui-tag--success"), Is.True);
            Assert.That(tag.ClassListContains("oui-tag--neutral"), Is.False);
            Assert.That(tag.Icon.IconName, Is.EqualTo("circle-check"));
        }

        [Test]
        public void TagBlockKeepsTagsAsMoreArrive()
        {
            var view = View();
            view.RenderTree(S("b", "TagBlock", ("tags", List("Pool"))), true);
            var block = Find<TagBlockComponent>(view, "b");
            var first = block.Tags[0];
            view.RenderTree(S("b", "TagBlock", ("tags", List("Pool", "Sea view", "Wi-Fi")), ("size", "lg")), false);
            Assert.That(block.Tags.Count, Is.EqualTo(3));
            Assert.That(block.Tags[0], Is.SameAs(first));
            Assert.That(block.Tags[2].Text, Is.EqualTo("Wi-Fi"));
            Assert.That(block.Tags[1].Size, Is.EqualTo("lg"));
        }
    }

    public class ListTests
    {
        private static ElementNode Item(string title, string subtitle = null, ActionPlan action = null)
        {
            var node = I("ListItem", ("title", title));
            if (subtitle != null) node.Props["subtitle"] = subtitle;
            if (action != null) node.Props["action"] = action;
            return node;
        }

        [Test]
        public void RowsAreReusedWhileItemsStream()
        {
            var view = View();
            view.RenderTree(S("l", "ListBlock", ("items", List(Item("APT.")))), true);
            var list = Find<ListBlockComponent>(view, "l");
            var row = list.Rows[0];
            view.RenderTree(S("l", "ListBlock", ("items", List(Item("APT. — ROSÉ", "48.2M streams"), Item("Espresso")))), true);
            Assert.That(list.Rows.Count, Is.EqualTo(2));
            Assert.That(list.Rows[0], Is.SameAs(row));
            Assert.That(row.Title.text, Is.EqualTo("APT. — ROSÉ"));
            Assert.That(row.Subtitle.text, Is.EqualTo("48.2M streams"));
            Assert.That(list.Rows[1].Number.text, Is.EqualTo("2"));
        }

        [Test]
        public void ItemWithActionTriggersOnlyAfterStreaming()
        {
            var view = View();
            var events = new List<ActionEvent>();
            view.ActionTriggered += events.Add;
            var plan = new ActionPlan();
            plan.Steps.Add(new ActionStep { Type = ActionStepTypes.ContinueConversation, Message = "Play GNX" });
            var tree = S("l", "ListBlock", ("items", List(Item("GNX", "Kendrick", plan), Item("Moon Music"))), ("variant", "image"));

            view.RenderTree(tree, true);
            var list = Find<ListBlockComponent>(view, "l");
            Assert.That(list.Rows[0].Clickable, Is.True);
            Assert.That(list.Rows[1].Clickable, Is.False);
            list.Rows[0].Click();
            Assert.That(events, Is.Empty, "no actions while streaming");

            view.RenderTree(tree, false);
            list.Rows[0].Click();
            Assert.That(events.Count, Is.EqualTo(1));
            Assert.That(events[0].HumanFriendlyMessage, Is.EqualTo("Play GNX"));
        }

        [Test]
        public void StandaloneListItemRenders()
        {
            var view = View();
            view.RenderTree(S("x", "ListItem", ("title", "Get pre-approval")), false);
            AssertNoRenderErrors(view, "list item");
            Assert.That(view.Content[0].Q<Label>(className: "oui-list-item__title").text, Is.EqualTo("Get pre-approval"));
        }

        [Test]
        public void EntityListHeaderAndFooterOnlyInDefaultSize()
        {
            var view = View();
            var rows = List(Obj(("left", "AAPL"), ("right", "$48,212.40"), ("rightVariant", "number")), Obj(("left", "Risk"), ("right", "**Balanced**")));
            var header = Obj(("left", "Position"), ("right", "Value"));
            var footer = Obj(("left", "Total"), ("right", "$110,087.43"), ("rightVariant", "number"));
            view.RenderTree(S("e", "EntityList", ("rows", rows), ("size", "default"), ("header", header), ("footer", footer)), false);
            var list = Find<EntityListComponent>(view, "e");
            Assert.That(list.RowElements.Count, Is.EqualTo(4));
            Assert.That(((Label)list.RowElements[2][1]).text, Is.EqualTo("Balanced"), "inline markdown is drawn as plain text");
            Assert.That(list.RowElements[1][1].ClassListContains("oui-entity-list__right--number"), Is.True);

            view.RenderTree(S("e", "EntityList", ("rows", rows), ("size", "small"), ("header", header), ("footer", footer)), false);
            Assert.That(list.RowElements.Count, Is.EqualTo(2));
        }
    }

    public class D3NullSafetyTests
    {
        private static readonly string[] Names =
        {
            "Text", "BoldText", "IconText", "ImageText", "ImageTextLarge", "MetricIndicatorInline",
            "MetricIndicatorWithStrikethrough", "OverviewCardBlock", "OverviewCardItem", "CompositeCardBlock",
            "CompositeCardItem", "ContextCardBlock", "ContextCardItem", "SnippetCardBlock", "SnippetCardItem",
            "VisualCardBlock", "VisualCardItem", "Icon", "Tag", "TagBlock", "ListBlock", "ListItem", "EntityList",
            "Table", "Col", "EditableTable",
        };

        [Test]
        public void AllComponentsAreRegistered()
        {
            var registry = StandardLibrary.CreateRegistry();
            foreach (var name in Names) Assert.That(registry.Contains(name), Is.True, name);
        }

        [Test]
        public void EveryComponentRendersWithMissingAndWrongProps()
        {
            foreach (var name in Names)
            {
                var view = View();
                view.RenderTree(S("x", name), true);
                AssertNoRenderErrors(view, name + " empty");
                // Wrong types everywhere: strings where lists go, numbers where strings go.
                view.RenderTree(S("x", name, ("items", "oops"), ("columns", 3.0), ("data", "x"), ("rows", true),
                    ("value", 5.0), ("title", List()), ("icon", "star"), ("trend", "up"), ("tags", 1.0),
                    ("top", "text"), ("body", 2.0), ("footer", "f"), ("src", 1.0)), true);
                AssertNoRenderErrors(view, name + " wrong types");
                view.RenderTree(S("x", name), false);
                AssertNoRenderErrors(view, name + " complete");
            }
        }
    }
}
