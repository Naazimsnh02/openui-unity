using NUnit.Framework;
using OpenUI.Components;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Components
{
    public class MarkdownParserTests
    {
        [Test]
        public void ParsesEveryBlockKind()
        {
            var md = "# Title\n\nSome **bold** text.\n\n- one\n- two\n  - nested\n\n1. first\n2. second\n\n> quoted\n\n```cs\nvar x = 1;\n```\n\n| A | B |\n|---|--:|\n| 1 | 2 |\n\n---\n";
            var blocks = MarkdownParser.Parse(md);
            var kinds = blocks.ConvertAll(b => b.Kind);
            Assert.That(kinds, Is.EqualTo(new[]
            {
                MdBlockKind.Heading, MdBlockKind.Paragraph, MdBlockKind.List, MdBlockKind.List,
                MdBlockKind.Quote, MdBlockKind.Code, MdBlockKind.Table, MdBlockKind.Rule,
            }));
            Assert.That(blocks[0].Level, Is.EqualTo(1));
            Assert.That(blocks[2].Items.Count, Is.EqualTo(2));
            Assert.That(blocks[2].Items[1][1].Kind, Is.EqualTo(MdBlockKind.List), "nested list");
            Assert.That(blocks[3].Ordered, Is.True);
            Assert.That(blocks[5].Language, Is.EqualTo("cs"));
            Assert.That(blocks[5].Text, Is.EqualTo("var x = 1;"));
            Assert.That(blocks[6].Header, Is.EqualTo(new[] { "A", "B" }));
            Assert.That(blocks[6].Align[1], Is.EqualTo(MdAlign.Right));
            Assert.That(blocks[6].Rows[0], Is.EqualTo(new[] { "1", "2" }));
        }

        [Test]
        public void OpenFenceIsAnUnclosedCodeBlock()
        {
            var blocks = MarkdownParser.Parse("Intro\n\n```python\ndef f():\n    return 1");
            Assert.That(blocks.Count, Is.EqualTo(2));
            Assert.That(blocks[1].Kind, Is.EqualTo(MdBlockKind.Code));
            Assert.That(blocks[1].Closed, Is.False);
            Assert.That(blocks[1].Text, Is.EqualTo("def f():\n    return 1"));
        }

        [Test]
        public void TableHeaderAloneAtTheEndIsATable()
        {
            var blocks = MarkdownParser.Parse("| Name | Score |");
            Assert.That(blocks[0].Kind, Is.EqualTo(MdBlockKind.Table));
            blocks = MarkdownParser.Parse("| Name | Score |\n|---");
            Assert.That(blocks.Count, Is.EqualTo(1));
            Assert.That(blocks[0].Kind, Is.EqualTo(MdBlockKind.Table));
        }

        [Test]
        public void EveryPrefixParsesWithoutThrowing()
        {
            var md = "## Plan\n\n1. **Wake** at `6:00`\n2. Run [5k](https://example.com)\n\n| a | b |\n|:-:|---|\n| x | *y* |\n\n> note\n\n```js\nconst a = \"s\";\n```\n";
            for (int i = 0; i <= md.Length; i++)
            {
                var prefix = md.Substring(0, i);
                Assert.DoesNotThrow(() => MarkdownParser.Parse(prefix), prefix);
                Assert.DoesNotThrow(() => MarkdownInline.ToRichText(prefix, MdPalette.Default), prefix);
            }
        }
    }

    public class MarkdownInlineTests
    {
        private static string Rich(string s) => MarkdownInline.ToRichText(s, MdPalette.Default);

        [Test]
        public void FormatsEmphasisCodeAndLinks()
        {
            Assert.That(Rich("a **b** *c* ~~d~~"), Is.EqualTo("a <b>b</b> <i>c</i> <s>d</s>"));
            Assert.That(Rich("x `y` z"), Does.Contain("y").And.Contain("<mark="));
            var link = Rich("see [docs](https://a.dev)");
            Assert.That(link, Does.Contain("<link=\"https://a.dev\">"));
            Assert.That(MarkdownInline.ToPlainText("see [docs](https://a.dev)"), Is.EqualTo("see docs"));
        }

        [Test]
        public void UnclosedBoldFormatsToTheEndWhileStreaming()
        {
            Assert.That(Rich("hello **wor"), Is.EqualTo("hello <b>wor</b>"));
            Assert.That(Rich("hello **"), Is.EqualTo("hello "), "a bare delimiter at the tail is hidden");
            Assert.That(MarkdownInline.ToPlainText("go to [site](https://ex"), Is.EqualTo("go to site"));
        }

        [Test]
        public void LiteralsStayLiteral()
        {
            Assert.That(Rich("2 * 3 * 4"), Is.EqualTo("2 * 3 * 4"));
            Assert.That(Rich("snake_case_name"), Is.EqualTo("snake_case_name"));
            Assert.That(Rich("5*3"), Is.EqualTo("5*3"));
        }

        [Test]
        public void ModelMarkupIsEscaped()
        {
            var rich = Rich("<size=999>big</size>");
            Assert.That(rich, Does.Not.StartWith("<size"));
            Assert.That(MarkdownInline.ToPlainText("<size=999>big</size>"), Is.EqualTo("<size=999>big</size>"));
        }
    }

    public class MarkdownViewTests
    {
        [Test]
        public void StreamingParagraphKeepsItsLabel()
        {
            var view = new MarkdownView();
            view.Markdown = "Hel";
            var label = view.Q<Label>(className: MarkdownView.ParagraphUssClassName);
            Assert.That(label, Is.Not.Null);
            view.Markdown = "Hello **wor";
            view.Markdown = "Hello **world**, more text";
            Assert.That(view.Q<Label>(className: MarkdownView.ParagraphUssClassName), Is.SameAs(label));
            Assert.That(label.text, Is.EqualTo("Hello <b>world</b>, more text"));
        }

        [Test]
        public void GrowingListAndCodeUpdateInPlace()
        {
            var view = new MarkdownView();
            view.Markdown = "- a\n- b";
            var list = view.Q(className: MarkdownView.ListUssClassName);
            var firstRow = list.Q(className: MarkdownView.ListItemUssClassName);
            view.Markdown = "- a\n- b\n- c\n\n```py\nprint(1";
            Assert.That(view.Q(className: MarkdownView.ListUssClassName), Is.SameAs(list));
            Assert.That(list.Q(className: MarkdownView.ListItemUssClassName), Is.SameAs(firstRow));
            Assert.That(list.Query(className: MarkdownView.ListItemUssClassName).ToList().Count, Is.EqualTo(3));
            var code = view.Q<CodeView>();
            Assert.That(code, Is.Not.Null);
            view.Markdown = "- a\n- b\n- c\n\n```py\nprint(1)\n```";
            Assert.That(view.Q<CodeView>(), Is.SameAs(code));
            Assert.That(code.Code, Is.EqualTo("print(1)"));
            Assert.That(view.BlockCount, Is.EqualTo(2));
        }

        [Test]
        public void RendersTablesRulesQuotesAndHeadings()
        {
            var view = new MarkdownView { Markdown = "# H\n\n> q\n\n| a | b |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n\n***" };
            Assert.That(view.Q(className: MarkdownView.HeadingUssClassName + "1"), Is.Not.Null);
            Assert.That(view.Q(className: MarkdownView.QuoteUssClassName), Is.Not.Null);
            Assert.That(view.Query(className: MarkdownView.RowUssClassName).ToList().Count, Is.EqualTo(3));
            Assert.That(view.Query(className: MarkdownView.CellUssClassName).ToList().Count, Is.EqualTo(6));
            Assert.That(view.Q(className: MarkdownView.RuleUssClassName), Is.Not.Null);
        }

        [Test]
        public void NullAndEmptyMarkdownRenderNothing()
        {
            var view = new MarkdownView();
            Assert.DoesNotThrow(() => view.Markdown = null);
            Assert.That(view.BlockCount, Is.EqualTo(0));
            view.Markdown = "text";
            view.Markdown = "";
            Assert.That(view.BlockCount, Is.EqualTo(0));
        }

        [Test]
        public void HighlighterColorsTokensAndEscapesMarkup()
        {
            var rich = CodeHighlighter.Highlight("if (x < 1) return \"s\"; // c", "js");
            Assert.That(rich, Does.Contain("<color=").And.Contain("<noparse><</noparse>"));
            Assert.That(CodeHighlighter.Highlight("", "js"), Is.EqualTo(""));
        }
    }
}
