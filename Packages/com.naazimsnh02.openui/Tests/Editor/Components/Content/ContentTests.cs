using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Lang;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Components.D1;

namespace OpenUI.UIToolkit.Tests.Components
{
    public class ContentTests
    {
        [SetUp]
        public void SetUp() => ErrorBoundary.LogExceptions = false;

        [TearDown]
        public void TearDown() => ErrorBoundary.LogExceptions = true;

        [Test]
        public void CardMountsVariantAndChildrenInPlace()
        {
            var view = View();
            view.RenderTree(S("c", "Card", ("children", L(S("h", "CardHeader", ("title", "Rev"))))), true);
            var card = Find<CardComponent>(view, "c");
            var header = Find<CardHeaderComponent>(view, "h");
            Assert.That(card.Root.ClassListContains("oui-card--card"), Is.True);
            view.RenderTree(S("c", "Card", ("children", L(S("h", "CardHeader", ("title", "Revenue"), ("subtitle", "Q3")), Text("t", "body"))), ("variant", "sunk"), ("direction", "row")), false);
            AssertNoErrors(view);
            Assert.That(Find<CardComponent>(view, "c"), Is.SameAs(card));
            Assert.That(Find<CardHeaderComponent>(view, "h"), Is.SameAs(header));
            Assert.That(header.Title.text, Is.EqualTo("Revenue"));
            Assert.That(header.Subtitle.text, Is.EqualTo("Q3"));
            Assert.That(card.Root.ClassListContains("oui-card--sunk"), Is.True);
            Assert.That(card.Root.ClassListContains("oui-card--card"), Is.False);
            Assert.That(card.Content.ClassListContains("oui-flex--row"), Is.True);
            Assert.That(card.Content.childCount, Is.EqualTo(2));
        }

        [Test]
        public void HeadersHideEmptyPartsAndShowModelTextLiterally()
        {
            var view = View();
            view.RenderTree(S("root", "Stack", ("children", L(
                S("h", "CardHeader", ("title", "<b>x</b>"), ("subtitle", null)),
                S("ih", "InlineHeader", ("heading", "Plan **A**"), ("description", null)),
                S("empty", "InlineHeader")))), false);
            AssertNoErrors(view);
            var h = Find<CardHeaderComponent>(view, "h");
            Assert.That(h.Title.enableRichText, Is.False);
            Assert.That(h.Subtitle.style.display.value, Is.EqualTo(DisplayStyle.None));
            var ih = Find<InlineHeaderComponent>(view, "ih");
            Assert.That(ih.Heading.text, Is.EqualTo("Plan <b>A</b>"));
            Assert.That(ih.Description.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(Find<InlineHeaderComponent>(view, "empty").Root.style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        [Test]
        public void TextContentStreamsMarkdownInPlace()
        {
            var view = View();
            view.RenderTree(S("t", "TextContent", ("text", "Hello **wo"), ("size", "large-heavy")), true);
            var tc = Find<TextContentComponent>(view, "t");
            var label = tc.Markdown.Q<Label>();
            Assert.That(tc.Markdown.ClassListContains("oui-text-content--large-heavy"), Is.True);
            view.RenderTree(S("t", "TextContent", ("text", "Hello **world**"), ("size", "bogus")), false);
            Assert.That(tc.Markdown.Q<Label>(), Is.SameAs(label));
            Assert.That(label.text, Is.EqualTo("Hello <b>world</b>"));
            Assert.That(tc.Markdown.ClassListContains("oui-text-content--default"), Is.True);
            view.RenderTree(S("t", "TextContent", ("text", null)), false);
            AssertNoErrors(view);
        }

        [Test]
        public void MarkDownRendererAppliesVariantAndLinksOpenUrls()
        {
            var view = View();
            var events = Capture(view);
            view.RenderTree(S("m", "MarkDownRenderer", ("textMarkdown", "# T\n\nSee [docs](https://openui.dev)"), ("variant", "card")), false);
            AssertNoErrors(view);
            var md = Find<MarkDownRendererComponent>(view, "m");
            Assert.That(md.Root.ClassListContains("oui-markdown-renderer--card"), Is.True);
            Assert.That(md.Markdown.BlockCount, Is.EqualTo(2));
            // A link click raises LinkClicked; the component turns it into an open_url action.
            typeof(MarkdownView).GetMethod("RaiseLink", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(md.Markdown, new object[] { "https://openui.dev" });
            Assert.That(events.Count, Is.EqualTo(1));
            Assert.That(events[0].Type, Is.EqualTo(BuiltinActionType.OpenUrl));
            Assert.That(events[0].Params["url"], Is.EqualTo("https://openui.dev"));
        }

        [Test]
        public void CalloutShowsVariantAndHonoursVisibleBinding()
        {
            var view = View();
            ElementNode Tree(string variant) => S("root", "Stack", ("children", L(
                S("c", "Callout", ("variant", variant), ("title", "Saved"), ("description", "All **good**"), ("visible", new StateBinding("$shown"))))));
            view.RenderTree(Tree("success"), false);
            var callout = Find<CalloutComponent>(view, "c");
            Assert.That(callout.IsShown, Is.False, "binding unset: hidden");
            SetBinding(view, "$shown", true);
            Assert.That(callout.IsShown, Is.True);
            Assert.That(callout.Root.ClassListContains("oui-callout--success"), Is.True);
            view.RenderTree(Tree("error"), false);
            Assert.That(Find<CalloutComponent>(view, "c"), Is.SameAs(callout));
            Assert.That(callout.Root.ClassListContains("oui-callout--error"), Is.True);
            callout.Dismiss();
            view.Flush();
            Assert.That(Binding(view, "$shown"), Is.EqualTo(false));
            Assert.That(callout.IsShown, Is.False);
        }

        [Test]
        public void CalloutsTolerateMissingProps()
        {
            var view = View();
            view.RenderTree(S("root", "Stack", ("children", L(S("c", "Callout"), S("tc", "TextCallout"), S("tc2", "TextCallout", ("variant", "danger"), ("title", "Careful"))))), true);
            AssertNoErrors(view);
            Assert.That(Find<CalloutComponent>(view, "c").IsShown, Is.True, "no binding: always shown");
            Assert.That(Find<CalloutComponent>(view, "c").Root.ClassListContains("oui-callout--info"), Is.True);
            Assert.That(Find<TextCalloutComponent>(view, "tc").Root.ClassListContains("oui-callout--neutral"), Is.True);
            var tc2 = Find<TextCalloutComponent>(view, "tc2");
            Assert.That(tc2.Root.ClassListContains("oui-callout--error"), Is.True);
            Assert.That(tc2.Title.text, Is.EqualTo("Careful"));
            Assert.That(tc2.Description.style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        [Test]
        public void ImagesKeepTheirElementAndShowAltText()
        {
            var view = View();
            view.RenderTree(S("root", "Stack", ("children", L(
                S("i", "Image", ("alt", "Cat")),
                S("ib", "ImageBlock", ("src", null))))), true);
            AssertNoErrors(view);
            var img = Find<ImageComponent>(view, "i");
            var element = img.ImageElement;
            var block = Find<ImageBlockComponent>(view, "ib");
            Assert.That(block.Root.style.display.value, Is.EqualTo(DisplayStyle.None), "ImageBlock without src draws nothing");
            view.RenderTree(S("root", "Stack", ("children", L(
                S("i", "Image", ("alt", "Cat photo"), ("src", "not a url")),
                S("ib", "ImageBlock", ("src", "file:///etc/passwd"), ("alt", "x"))))), false);
            Assert.That(Find<ImageComponent>(view, "i").ImageElement, Is.SameAs(element));
            Assert.That(img.Root.Q<Label>().text, Is.EqualTo("Cat photo"));
            Assert.That(element.ClassListContains(ImageLoader.ErrorClassName), Is.True, "disallowed URLs fail without a request");
            Assert.That(block.Root.style.display.value, Is.EqualTo(DisplayStyle.Flex));
        }

        [Test]
        public void GalleryArrangesTilesAndOpensPreview()
        {
            var view = View();
            OuiObject Img(int i) => Obj(("src", "https://example.invalid/" + i + ".jpg"), ("alt", "Photo " + i), ("details", "d" + i));
            view.RenderTree(S("g", "ImageGallery", ("images", L(Img(1), Img(2)))), true);
            var gallery = Find<ImageGalleryComponent>(view, "g");
            Assert.That(gallery.TileCount, Is.EqualTo(2));
            view.RenderTree(S("g", "ImageGallery", ("images", L(Img(1), Img(2), Img(3), Img(4), Img(5), Img(6), Img(7), "junk", null))), false);
            AssertNoErrors(view);
            Assert.That(Find<ImageGalleryComponent>(view, "g"), Is.SameAs(gallery));
            Assert.That(gallery.ImageCount, Is.EqualTo(7));
            Assert.That(gallery.TileCount, Is.EqualTo(5));
            Assert.That(gallery.Root.Q<Label>(className: "oui-gallery__more").text, Is.EqualTo("+2"));
            gallery.OpenPreview(3);
            Assert.That(gallery.PreviewIndex, Is.EqualTo(3));
            gallery.ClosePreview();
            Assert.That(gallery.PreviewIndex, Is.EqualTo(-1));
            view.RenderTree(S("g", "ImageGallery", ("images", null)), false);
            AssertNoErrors(view);
            Assert.That(gallery.Root.style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        [Test]
        public void CodeBlockStreamsCodeInPlace()
        {
            var view = View();
            view.RenderTree(S("cb", "CodeBlock", ("language", "python"), ("codeString", "def f(")), true);
            var cb = Find<CodeBlockComponent>(view, "cb");
            var label = cb.Code.TextElement;
            view.RenderTree(S("cb", "CodeBlock", ("language", "python"), ("codeString", "def f():\n    return 1")), false);
            Assert.That(cb.Code.TextElement, Is.SameAs(label));
            Assert.That(cb.Code.Code, Is.EqualTo("def f():\n    return 1"));
            Assert.That(label.text, Does.Contain("<color="));
            view.RenderTree(S("cb", "CodeBlock"), false);
            AssertNoErrors(view);
            Assert.That(cb.Code.Code, Is.EqualTo(""));
            Assert.DoesNotThrow(() => cb.Code.CopyToClipboard());
        }
    }

    public class ButtonsTests
    {
        [SetUp]
        public void SetUp() => ErrorBoundary.LogExceptions = false;

        [TearDown]
        public void TearDown() => ErrorBoundary.LogExceptions = true;

        [Test]
        public void ButtonAppliesStyleUpdatesInPlaceAndTriggers()
        {
            var view = View();
            var events = Capture(view);
            view.RenderTree(S("b", "Button", ("label", "Sa")), true);
            var b = Find<ButtonComponent>(view, "b");
            var element = b.Button;
            Assert.That(element.enabledSelf, Is.False, "disabled while streaming");
            b.Click();
            Assert.That(events.Count, Is.EqualTo(0), "no actions while streaming");

            view.RenderTree(S("b", "Button", ("label", "Save"), ("action", ToAssistant("Save it")), ("variant", "secondary"), ("type", "destructive"), ("size", "small")), false);
            Assert.That(b.Button, Is.SameAs(element));
            Assert.That(element.text, Is.EqualTo("Save"));
            Assert.That(element.ClassListContains("oui-btn--secondary"), Is.True);
            Assert.That(element.ClassListContains("oui-btn--destructive"), Is.True);
            Assert.That(element.ClassListContains("oui-btn--size-small"), Is.True);
            Assert.That(element.enabledSelf, Is.True);
            b.Click();
            Assert.That(events.Count, Is.EqualTo(1));
            Assert.That(events[0].Type, Is.EqualTo(BuiltinActionType.ContinueConversation));
            Assert.That(events[0].HumanFriendlyMessage, Is.EqualTo("Save it"));
        }

        [Test]
        public void ButtonWithoutActionSendsItsLabel()
        {
            var view = View();
            var events = Capture(view);
            view.RenderTree(S("b", "Button", ("label", "Tell me more"), ("variant", "nope")), false);
            var b = Find<ButtonComponent>(view, "b");
            Assert.That(b.Button.ClassListContains("oui-btn--primary"), Is.True);
            b.Click();
            Assert.That(events[0].HumanFriendlyMessage, Is.EqualTo("Tell me more"));
            view.RenderTree(S("b", "Button"), false);
            AssertNoErrors(view);
            Assert.That(b.Button.text, Is.EqualTo(""));
        }

        [Test]
        public void ButtonsLayOutChildrenAndSwitchDirection()
        {
            var view = View();
            view.RenderTree(S("bs", "Buttons", ("buttons", L(S("b1", "Button", ("label", "A"))))), true);
            var bs = Find<ButtonsComponent>(view, "bs");
            var b1 = Find<ButtonComponent>(view, "b1");
            Assert.That(bs.Content.ClassListContains("oui-flex--row"), Is.True);
            view.RenderTree(S("bs", "Buttons", ("buttons", L(S("b1", "Button", ("label", "A")), S("b2", "Button", ("label", "B")))), ("direction", "column")), false);
            Assert.That(Find<ButtonComponent>(view, "b1"), Is.SameAs(b1));
            Assert.That(bs.Content.childCount, Is.EqualTo(2));
            Assert.That(bs.Content.ClassListContains("oui-flex--column"), Is.True);
            view.RenderTree(S("bs", "Buttons", ("buttons", null)), false);
            AssertNoErrors(view);
            Assert.That(bs.Content.childCount, Is.EqualTo(0));
        }

        [Test]
        public void IconButtonRendersIconSlotAndTriggersWithName()
        {
            var view = View();
            var events = Capture(view);
            view.RenderTree(S("ib", "IconButton", ("name", "Settings"), ("icon", I("Icon", ("name", "settings"))), ("shape", "circle")), false);
            AssertNoErrors(view);
            var ib = Find<IconButtonComponent>(view, "ib");
            var element = ib.Button;
            Assert.That(ib.IconHost.childCount, Is.EqualTo(1));
            Assert.That(element.tooltip, Is.EqualTo("Settings"));
            Assert.That(element.ClassListContains("oui-icon-btn--circle"), Is.True);
            Assert.That(element.ClassListContains("oui-btn--secondary"), Is.True, "secondary by default");
            ib.Click();
            Assert.That(events[0].HumanFriendlyMessage, Is.EqualTo("Settings"));

            view.RenderTree(S("ib", "IconButton", ("name", "Gear"), ("icon", "settings"), ("size", "large")), false);
            Assert.That(ib.Button, Is.SameAs(element));
            Assert.That(element.ClassListContains("oui-btn--size-large"), Is.True);
            Assert.That(element.Q<IconElement>(), Is.Not.Null, "a bare icon name draws an IconElement");
            view.RenderTree(S("ib", "IconButton"), true);
            AssertNoErrors(view);
        }
    }
}

namespace OpenUI.UIToolkit.Tests.Components
{
    public class ButtonFormValidationTests
    {
        private static ElementNode SignupForm(string buttonVariant = "primary") => D1.S("root", "Stack", ("children", D1.L(
            D1.S("f", "Form", ("name", "signup"),
                ("buttons", D1.I("Buttons", ("buttons", D1.L(D1.S("submit", "Button", ("label", "Send"), ("action", D1.ToAssistant("Send")), ("variant", buttonVariant)))))),
                ("fields", D1.L(D1.S("c", "FormControl", ("label", "Name"),
                    ("input", D1.S("name", "Input", ("name", "name"), ("rules", D1.Obj(("required", true))))))))))));

        [Test]
        public void PrimaryButtonInFormValidatesBeforeSending()
        {
            ErrorBoundary.LogExceptions = false;
            UnityEditor.EditorWindow window = null;
            try
            {
                var view = D1.View();
                window = UnityEngine.ScriptableObject.CreateInstance<UnityEditor.EditorWindow>();
                window.Show();
                window.rootVisualElement.Add(view); // change events (typing) need a panel
                var events = D1.Capture(view);
                view.RenderTree(SignupForm(), false);
                D1.AssertNoErrors(view);
                var button = D1.Find<ButtonComponent>(view, "submit");

                button.Click();
                Assert.That(events.Count, Is.EqualTo(0), "required field empty: nothing is sent");

                D1.Find<OpenUI.Components.Forms.InputComponent>(view, "name").TextField.value = "Ada";
                view.Flush();
                button.Click();
                Assert.That(events.Count, Is.EqualTo(1));
                Assert.That(events[0].FormName, Is.EqualTo("signup"));
                var signup = (OuiObject)events[0].FormState["signup"];
                Assert.That(((OuiObject)signup["name"])["value"], Is.EqualTo("Ada"), "formState is { formName: fields }");
            }
            finally
            {
                ErrorBoundary.LogExceptions = true;
                if (window != null) window.Close();
            }
        }

        [Test]
        public void SecondaryButtonInFormSkipsValidation()
        {
            var view = D1.View();
            var events = D1.Capture(view);
            view.RenderTree(SignupForm("secondary"), false);
            D1.Find<ButtonComponent>(view, "submit").Click();
            Assert.That(events.Count, Is.EqualTo(1));
        }
    }
}
