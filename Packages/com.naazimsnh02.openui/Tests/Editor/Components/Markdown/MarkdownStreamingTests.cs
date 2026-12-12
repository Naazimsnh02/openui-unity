using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Components.D1;

namespace OpenUI.UIToolkit.Tests.Components
{
    /// <summary>Link safety, streaming-only auto-close, incremental parsing and highlighting, images, lists.</summary>
    public class MarkdownStreamingTests
    {
        private static string Rich(string s, bool autoClose) => MarkdownInline.ToRichText(s, MdPalette.Default, autoClose);

        [Test]
        public void OnlyHttpHttpsAndMailtoBecomeLinks()
        {
            Assert.That(MarkdownInline.IsSafeUrl("https://a.dev"), Is.True);
            Assert.That(MarkdownInline.IsSafeUrl("HTTP://a.dev"), Is.True);
            Assert.That(MarkdownInline.IsSafeUrl("mailto:x@a.dev"), Is.True);
            foreach (var bad in new[] { "javascript:alert(1)", "file:///etc/passwd", "data:text/html,x", "steam://run/1", "/relative", "", null })
                Assert.That(MarkdownInline.IsSafeUrl(bad), Is.False, bad ?? "null");

            var js = Rich("click [here](javascript:alert) now", false);
            Assert.That(js, Does.Not.Contain("<link"));
            Assert.That(js, Does.Contain("here"));
            Assert.That(Rich("[mail](mailto:a@b.c)", false), Does.Contain("<link=\"mailto:a@b.c\">"));
        }

        [Test]
        public void OpenUrlOnlyPlansAreRecognized()
        {
            Assert.That(RenderContext.IsOpenUrlOnly(new ActionPlan { Steps = { new ActionStep { Type = ActionStepTypes.OpenUrl, Url = "https://a.dev" } } }), Is.True);
            Assert.That(RenderContext.IsOpenUrlOnly(ToAssistant("hi")), Is.False);
            Assert.That(RenderContext.IsOpenUrlOnly(null), Is.False);
            Assert.That(RenderContext.IsOpenUrlOnly(new ActionPlan()), Is.False);
        }

        [Test]
        public void UnclosedMarkupClosesOnlyWhileStreaming()
        {
            Assert.That(Rich("**Note", true), Is.EqualTo("<b>Note</b>"));
            Assert.That(Rich("**Note", false), Is.EqualTo("**Note"));
            Assert.That(Rich("a `code", false), Does.Not.Contain("<mark"));
            Assert.That(Rich("go [site](https://ex", false), Does.StartWith("go [site]("), "an unfinished link stays literal");

            var view = new MarkdownView { Streaming = true };
            view.Markdown = "First paragraph.\n\n**Note";
            var labels = view.Query<Label>(className: MarkdownView.ParagraphUssClassName).ToList();
            Assert.That(labels.Last().text, Is.EqualTo("<b>Note</b>"));
            view.Streaming = false;
            labels = view.Query<Label>(className: MarkdownView.ParagraphUssClassName).ToList();
            Assert.That(labels.Last().text, Is.EqualTo("**Note"), "a finished answer keeps literal asterisks");
        }

        [Test]
        public void AParagraphThatIsOnlyAnImageBecomesAnImageBlock()
        {
            var blocks = MarkdownParser.Parse("Intro.\n\n![A cat](https://a.dev/cat.png)\n\nText ![inline](https://a.dev/x.png) here.");
            Assert.That(blocks.Select(b => b.Kind), Is.EqualTo(new[] { MdBlockKind.Paragraph, MdBlockKind.Image, MdBlockKind.Paragraph }));
            Assert.That(blocks[1].Url, Is.EqualTo("https://a.dev/cat.png"));
            Assert.That(blocks[1].Text, Is.EqualTo("A cat"));

            var view = new MarkdownView { Markdown = "![A cat](javascript:x)" };
            var image = view.Q<VisualElement>(className: MarkdownView.ImageUssClassName);
            Assert.That(image, Is.Not.Null);
            Assert.That(image.Q<Image>().ClassListContains(UIToolkit.ImageLoader.ErrorClassName), Is.True, "unsafe sources are never requested");
        }

        [Test]
        public void TabIndentedListItemsAreRecognized()
        {
            var blocks = MarkdownParser.Parse("- top\n\t- nested\n\t- nested two");
            Assert.That(blocks.Count, Is.EqualTo(1));
            Assert.That(blocks[0].Kind, Is.EqualTo(MdBlockKind.List));
            var nested = blocks[0].Items[0].FirstOrDefault(b => b.Kind == MdBlockKind.List);
            Assert.That(nested, Is.Not.Null, "tab-indented items form a nested list");
            Assert.That(nested.Items.Count, Is.EqualTo(2));
            Assert.That(MarkdownParser.Parse("\t- tabbed")[0].Kind, Is.EqualTo(MdBlockKind.List));
        }

        [Test]
        public void CodeLanguageLabelIsNotRichText()
        {
            var code = new CodeView { Language = "<b>py</b>", Code = "x = 1" };
            var label = code.Q<Label>(className: CodeView.LanguageUssClassName);
            Assert.That(label.enableRichText, Is.False);
        }

        private const string Sample =
            "## Plan\n\nSome **bold** text and a [link](https://a.dev).\n\n- one\n- two\n  - nested\n\nAfter the list.\n\n" +
            "1. first\n2. second\n\n> a quote\n> more\n\n```python\n# comment\ndef f(x):\n    return \"s\" + x\n\n\nprint(f('a'))\n```\n\n" +
            "| A | B |\n|---|--:|\n| 1 | 2 |\n\nTail paragraph with *emphasis*.\n\n---\n\nEnd.";

        private static string Signature(VisualElement root)
        {
            var sb = new StringBuilder();
            void Walk(VisualElement e, int depth)
            {
                if (e is Label l) sb.Append(depth).Append(':').Append(string.Join(".", e.GetClasses())).Append('=').Append(l.text).Append('\n');
                else if (e.ClassListContains(MarkdownView.ListUssClassName) || e.ClassListContains(MarkdownView.QuoteUssClassName)
                         || e.ClassListContains(MarkdownView.TableUssClassName) || e.ClassListContains(MarkdownView.RuleUssClassName))
                    sb.Append(depth).Append(":block ").Append(string.Join(".", e.GetClasses().Where(c => !c.EndsWith("__first") && !c.EndsWith("__last")))).Append('\n');
                foreach (var c in e.Children()) Walk(c, depth + 1);
            }
            Walk(root, 0);
            return sb.ToString();
        }

        [Test]
        public void IncrementalStreamingRendersTheSameAsOneShot()
        {
            foreach (var doc in new[] { Sample, Sample.Replace("\n", "\r\n"), "- a\n\n- b\n\nPara\n\n  indented\n\nnext", "```\nopen fence\n\nstill code" })
            {
                var streamed = new MarkdownView { Streaming = true, AnimateNewBlocks = false };
                for (int i = 1; i <= doc.Length; i++) streamed.Markdown = doc.Substring(0, i);
                streamed.Streaming = false;

                var once = new MarkdownView { Markdown = doc };
                Assert.That(Signature(streamed), Is.EqualTo(Signature(once)), doc);
            }
        }

        [Test]
        public void StreamingFiveKilobytesOneCharAtATimeIsFast()
        {
            var sb = new StringBuilder();
            int n = 0;
            while (sb.Length < 5000) sb.Append(Sample.Replace("Plan", "Plan " + n++)).Append("\n\n");
            var doc = sb.ToString();
            var view = new MarkdownView { Streaming = true, AnimateNewBlocks = false };
            var watch = Stopwatch.StartNew();
            for (int i = 1; i <= doc.Length; i++) view.Markdown = doc.Substring(0, i);
            view.Streaming = false;
            watch.Stop();
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(8), "streamed " + doc.Length + " chars");
            Assert.That(Signature(view), Is.EqualTo(Signature(new MarkdownView { Markdown = doc })));
        }

        [Test]
        public void IncrementalHighlightEqualsFullHighlight()
        {
            const string code = "// header\nconst a = `tmpl\nline`;\n/* block\n comment */\nfunction f(x) {\n  return \"s\" + x; // trailing\n}\nlet n = 42;\n";
            foreach (var lang in new[] { "typescript", "python", "sql" })
            {
                var view = new CodeView { Language = lang };
                for (int i = 1; i <= code.Length; i++)
                {
                    view.Code = code.Substring(0, i);
                    Assert.That(view.TextElement.text, Is.EqualTo(CodeHighlighter.Highlight(code.Substring(0, i), lang)), lang + " @" + i);
                }
            }
        }

        [Test]
        public void PlainTextKeepsArithmeticAsterisks()
        {
            Assert.That(ComponentKit.PlainText("5 * 3 = 15"), Is.EqualTo("5 * 3 = 15"));
            Assert.That(ComponentKit.PlainText("5*3"), Is.EqualTo("5*3"));
            Assert.That(ComponentKit.PlainText("**bold** and *it*"), Is.EqualTo("bold and it"));
        }

        [Test]
        public void AccordionOpensTheNewestSectionWhenStreamingFromEmpty()
        {
            ErrorBoundary.LogExceptions = false;
            try
            {
                ElementNode Section(string id, string trigger) =>
                    S(id, "AccordionItem", ("value", id), ("trigger", trigger), ("content", L(Text(id + "-t", trigger))));
                var view = View();
                view.RenderTree(S("acc", "Accordion", ("items", null)), true);
                var acc = Find<AccordionComponent>(view, "acc");
                view.RenderTree(S("acc", "Accordion", ("items", L(Section("s1", "One"), Section("s2", "Two")))), true);
                Assert.That(acc.OpenIndex, Is.EqualTo(1));
            }
            finally
            {
                ErrorBoundary.LogExceptions = true;
            }
        }
    }
}
