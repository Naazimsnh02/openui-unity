using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Components.D3;

namespace OpenUI.UIToolkit.Tests.Components
{
    public class CardPrimitiveTests
    {
        [Test]
        public void TextGrowsInPlaceAndColorsMetricSubtext()
        {
            var view = View();
            view.RenderTree(S("t", "BoldText", ("variant", "number"), ("value", "$184")), true);
            var text = Find<TextComponent>(view, "t");
            var primary = text.Block.Primary;
            view.RenderTree(S("t", "BoldText", ("variant", "number"), ("value", "$184,920"), ("subtext", "+12.4%"), ("subtextVariant", "metric"), ("size", "lg")), false);
            Assert.That(text.Block.Primary, Is.SameAs(primary));
            Assert.That(primary.text, Is.EqualTo("$184,920"));
            Assert.That(primary.ClassListContains("oui-t-18"), Is.True);
            Assert.That(primary.ClassListContains("oui-t-bold"), Is.True);
            Assert.That(text.Block.Secondary.ClassListContains("oui-tb__secondary--positive"), Is.True);

            view.RenderTree(S("t", "BoldText", ("value", "x"), ("subtext", "-0.8%"), ("subtextVariant", "metric")), false);
            Assert.That(text.Block.Secondary.ClassListContains("oui-tb__secondary--negative"), Is.True);
            Assert.That(text.Block.Secondary.ClassListContains("oui-tb__secondary--positive"), Is.False);
        }

        [Test]
        public void MetricShowsTrendAndStrikethrough()
        {
            var view = View();
            view.RenderTree(S("m", "MetricIndicatorWithStrikethrough", ("value", "$79.99"), ("subtext", "Holiday deal"), ("previousValue", "$99.99"),
                ("trend", Obj(("direction", "down"), ("value", 20.0)))), false);
            var metric = Find<MetricIndicatorComponent>(view, "m");
            Assert.That(metric.Value.text, Is.EqualTo("$79.99"));
            Assert.That(metric.PreviousValue.text, Is.EqualTo("$99.99"));
            Assert.That(metric.Trend.text, Is.EqualTo("-20%"));
            Assert.That(metric.Trend.ClassListContains("oui-metric__trend--down"), Is.True);

            view.RenderTree(S("m", "MetricIndicatorWithStrikethrough", ("value", "$79.99"), ("trend", Obj(("direction", "up"), ("value", 7.4)))), false);
            Assert.That(metric.Trend.text, Is.EqualTo("+7.4%"));
            Assert.That(metric.PreviousValue.style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        [Test]
        public void IconTextUsesBadgeSizeAndVariant()
        {
            var view = View();
            view.RenderTree(S("it", "IconText", ("icon", I("Icon", ("name", "trophy"), ("category", "awards"))), ("iconVariant", "success"),
                ("iconSize", "md"), ("title", "Best Month"), ("subtitle", "December")), false);
            var it = Find<IconTextComponent>(view, "it");
            Assert.That(it.IconTag.ClassListContains("oui-icon-tag--m"), Is.True);
            Assert.That(it.IconTag.ClassListContains("oui-icon-tag--v-success"), Is.True);
            Assert.That(it.IconTag.Icon.IsFallback, Is.False);
        }
    }

    public class CardBlockTests
    {
        private static ElementNode Overview(string id, string title, string value) =>
            I("OverviewCardItem", ("id", id),
                ("top", I("IconText", ("icon", I("Icon", ("name", "circle-dollar-sign"))), ("title", title))),
                ("bottom", I("MetricIndicatorInline", ("value", value), ("trend", Obj(("direction", "up"), ("value", 18.0))))));

        [Test]
        public void RowConfigurationAvoidsLoneCards()
        {
            Assert.That(CardBlockComponent.RowConfiguration(4, 3), Is.EqualTo(new[] { 2, 2 }));
            Assert.That(CardBlockComponent.RowConfiguration(5, 3), Is.EqualTo(new[] { 3, 2 }));
            Assert.That(CardBlockComponent.RowConfiguration(6, 3), Is.EqualTo(new[] { 3, 3 }));
            Assert.That(CardBlockComponent.RowConfiguration(7, 3), Is.EqualTo(new[] { 3, 2, 2 }));
            Assert.That(CardBlockComponent.RowConfiguration(3, 2), Is.EqualTo(new[] { 2, 1 }));
            Assert.That(CardBlockComponent.RowConfiguration(1, 3), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void CardsArriveMidStreamWithoutRebuildingEarlierOnes()
        {
            var view = View();
            view.RenderTree(S("k", "OverviewCardBlock", ("items", List(Overview("total", "Total Rev", "$5.4")))), true);
            var block = Find<CardBlockComponent>(view, "k");
            var first = block.Shells[0];
            var firstCard = first.Card;
            var metricLabel = firstCard.Q<Label>(className: "oui-metric__value");
            Assert.That(metricLabel.text, Is.EqualTo("$5.4"));

            view.RenderTree(S("k", "OverviewCardBlock", ("items", List(Overview("total", "Total Revenue", "$5.42M"), Overview("avg", "Average", "$451.7K")))), true);
            view.RenderTree(S("k", "OverviewCardBlock", ("items", List(Overview("total", "Total Revenue", "$5.42M"), Overview("avg", "Average", "$451.7K"),
                Overview("best", "Best", "$612K"), Overview("growth", "Growth", "4.1%")))), false);

            Assert.That(block.Shells.Count, Is.EqualTo(4));
            Assert.That(block.Shells[0], Is.SameAs(first));
            Assert.That(block.Shells[0].Card.Q<Label>(className: "oui-metric__value"), Is.SameAs(metricLabel), "metric label kept");
            Assert.That(metricLabel.text, Is.EqualTo("$5.42M"));
            // Four overview cards lay out as two rows of two.
            Assert.That(block.Shells[0].Cell.style.width.value.value, Is.EqualTo(50f).Within(0.01f));
            Assert.That(block.Shells[3].Cell.style.paddingTop.value.value, Is.GreaterThan(0f));
            AssertNoRenderErrors(view, "overview");
        }

        [Test]
        public void BlockActionMakesCardsClickableWithItemContext()
        {
            var view = View();
            var events = new List<ActionEvent>();
            view.ActionTriggered += events.Add;
            var plan = new ActionPlan();
            plan.Steps.Add(new ActionStep { Type = ActionStepTypes.ContinueConversation, Message = "Explain my audience growth" });
            var tree = S("g", "OverviewCardBlock", ("items", List(Overview("listeners", "Monthly listeners", "1.24M"))), ("action", plan));
            view.RenderTree(tree, true);
            var block = Find<CardBlockComponent>(view, "g");
            Assert.That(block.Shells[0].IsClickable, Is.False, "react-ui: clickable only when action && !isStreaming");
            Assert.That(block.Shells[0].Card.ClassListContains("oui-item-card--clickable"), Is.False);
            block.Shells[0].Click();
            Assert.That(events, Is.Empty);

            view.RenderTree(tree, false);
            Assert.That(block.Shells[0].IsClickable, Is.True);
            Assert.That(block.Shells[0].Card.ClassListContains("oui-item-card--clickable"), Is.True);

            block.Shells[0].Click();
            Assert.That(events.Count, Is.EqualTo(1));
            Assert.That(events[0].HumanFriendlyMessage, Is.EqualTo("Explain my audience growth"));
            var context = events[0].Params["context"] as string;
            Assert.That(context, Does.Contain("Selected item:"));
            Assert.That(context, Does.Contain("listeners"));
            Assert.That(plan.Steps[0].HasContext, Is.False, "the source plan is not mutated");
        }

        [Test]
        public void CompositeBodyIsCompactedAndFooterRendered()
        {
            var view = View();
            var item = I("CompositeCardItem", ("id", "mba"),
                ("header", I("IconText", ("icon", I("Icon", ("name", "laptop"))), ("title", "MacBook Air"))),
                ("body", List(S("bodyText", "Text", ("value", "18-hour battery"), ("size", "lg")), I("TagBlock", ("tags", List("Best seller"))))),
                ("footer", Obj(("price", I("BoldText", ("variant", "number"), ("value", "$1,499"))))));
            view.RenderTree(S("c", "CompositeCardBlock", ("items", List(item))), false);
            AssertNoRenderErrors(view, "composite");
            var bodyText = Find<TextComponent>(view, "bodyText");
            Assert.That(bodyText, Is.Not.Null);
            Assert.That(bodyText.Block.Primary.ClassListContains("oui-t-14"), Is.True, "body Text is forced to size xs");
            var tags = view.Content.Query<TagElement>().ToList();
            Assert.That(tags.Single().Size, Is.EqualTo("sm"), "TagBlock forced to sm");
            Assert.That(view.Content.Query<Label>(className: "oui-tb__primary").ToList().Any(l => l.text == "$1,499"), Is.True);
        }

        [Test]
        public void ContextCardTakesStringOrTagTitleAndPlainBody()
        {
            var view = View();
            var items = List(
                I("ContextCardItem", ("id", "razer"), ("title", I("Tag", ("text", "Max Power"), ("size", "lg"), ("variant", "info"))), ("body", "Razer — **top GPU**")),
                I("ContextCardItem", ("title", "Churn is down"), ("body", "Fell to **1.8%**"), ("bgColor", "gray")));
            view.RenderTree(S("cc", "ContextCardBlock", ("items", items)), false);
            var block = Find<CardBlockComponent>(view, "cc");
            var razer = block.Shells[0].Card;
            var tag = razer.Q<TagElement>();
            Assert.That(tag.Text, Is.EqualTo("Max Power"));
            Assert.That(tag.Size, Is.EqualTo("sm"), "card tags are small");
            Assert.That(razer.Q<MarkdownView>(className: "oui-context-card__body").Markdown, Is.EqualTo("Razer — **top GPU**"), "the body is markdown (react-ui: InlineMarkdownRenderer)");
            Assert.That(block.Shells[1].Card.ClassListContains("oui-context-card--gray"), Is.True);
        }

        [Test]
        public void CarouselLayoutUsesFixedWidthCells()
        {
            var view = View();
            var items = List(I("VisualCardItem", ("body", I("BoldText", ("value", "Paris")))), I("VisualCardItem", ("body", I("BoldText", ("value", "Rome")))));
            view.RenderTree(S("v", "VisualCardBlock", ("items", items), ("layout", "carousel"), ("gap", 14.0)), false);
            var block = Find<CardBlockComponent>(view, "v");
            Assert.That(block.IsCarousel, Is.True);
            Assert.That(block.Track.GetFirstAncestorOfType<ScrollView>(), Is.Not.Null);
            Assert.That(block.Shells[0].Cell.style.paddingRight.value.value, Is.EqualTo(14f));
            Assert.That(block.Shells[1].Cell.style.paddingRight.value.value, Is.EqualTo(0f));

            view.RenderTree(S("v", "VisualCardBlock", ("items", items), ("layout", "grid")), false);
            Assert.That(block.IsCarousel, Is.False);
            Assert.That(block.Track.GetFirstAncestorOfType<ScrollView>(), Is.Null);
        }

        [Test]
        public void UnexpectedItemTypeDegradesInsteadOfDropping()
        {
            var view = View();
            view.RenderTree(S("s", "SnippetCardBlock", ("items", List(I("Tag", ("text", "stray"))))), false);
            AssertNoRenderErrors(view, "generic");
            Assert.That(view.Content.Query<TagElement>().ToList().Count, Is.EqualTo(1));
        }

        [Test]
        public void StandaloneItemsRender()
        {
            foreach (var name in new[] { "OverviewCardItem", "SnippetCardItem", "CompositeCardItem", "ContextCardItem", "VisualCardItem" })
            {
                var view = View();
                view.RenderTree(S("x", name, ("top", I("Text", ("value", "a"))), ("lhs", I("Text", ("value", "b"))),
                    ("title", "t"), ("body", I("BoldText", ("value", "c")))), false);
                AssertNoRenderErrors(view, name);
                Assert.That(view.Content.childCount, Is.EqualTo(1), name);
            }
        }
    }
}
