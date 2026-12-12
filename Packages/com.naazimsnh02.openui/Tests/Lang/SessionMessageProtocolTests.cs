// Port of lang-core/src/__tests__/message.test.ts @ d347e54
using NUnit.Framework;

namespace OpenUI.Lang.Tests
{
    [TestFixture]
    public class SessionMessageProtocolTests
    {
        private static void AssertMessage(ParsedMessage m, string content, object context, OuiObject attributes, bool end)
        {
            Assert.That(m.Content, Is.EqualTo(content));
            Assert.That(Json.DeepEquals(m.Context, context), Is.True, "context " + Json.Stringify(m.Context));
            Assert.That(Json.DeepEquals(m.Attributes, attributes ?? new OuiObject()), Is.True, "attributes " + Json.Stringify(m.Attributes));
            Assert.That(m.End, Is.EqualTo(end));
        }

        [Test]
        public void RoundTripsContentContextAttributesAndEnd()
        {
            var content = "root = Card([title])\ntitle = TextContent(\"a ]]>openui:end\")";
            var context = new OuiList { new OuiObject { ["note"] = "rush" } };
            var attributes = new OuiObject { ["library"] = "@acme/support@1.2.0", ["note"] = "a b!" };
            var raw = MessageProtocol.Build(content, context, attributes, true);
            // new URLSearchParams(attributes).toString()
            Assert.That(raw.Split('\n')[0], Is.EqualTo("]]>openui:content?library=%40acme%2Fsupport%401.2.0&note=a+b%21"));
            AssertMessage(MessageProtocol.Parse(raw), content, context, attributes, true);
            Assert.That(MessageProtocol.Parse(raw + "\n").Content, Is.EqualTo(content));
        }

        [Test]
        public void KeepsPlainTextByteForByte()
        {
            var plain = "Hi\r\n```openui-lang\nroot = A()\n```\n";
            var m = MessageProtocol.Parse(plain);
            Assert.That(m.Content, Is.EqualTo(plain));
            Assert.That(m.Context, Is.Null);
            Assert.That(m.End, Is.False);
        }

        [Test]
        public void UsesTheLastContentAndKeepsNonJsonContextAsText()
        {
            var raw = "]]>openui:content\nold\n]]>openui:context\n{}\n]]>openui:content?v=2\nnew\r\n]]>openui:context\n{\"a\":";
            AssertMessage(MessageProtocol.Parse(raw), "new", "{\"a\":", new OuiObject { ["v"] = "2" }, false);
        }

        [Test]
        public void HoldsBackAMarkerLineCutMidStream()
        {
            var raw = "]]>openui:content\nroot = A()\n]]>open";
            Assert.That(MessageProtocol.Parse(raw, true).Content, Is.EqualTo("root = A()"));
            Assert.That(MessageProtocol.Parse(raw).Content, Is.EqualTo("root = A()\n]]>open"));
        }

        [Test]
        public void ReadsAContentLineThatStartsMidLineAfterACutOffAttempt()
        {
            var header = "]]>openui:content?v=2";
            var raw = header + "\nroot = A(\"Broken" + header + "\nroot = B()\n]]>openui:end";
            var m = MessageProtocol.Parse(raw);
            Assert.That(m.Content, Is.EqualTo("root = B()"));
            Assert.That(m.Attributes["v"], Is.EqualTo("2"));
            Assert.That(m.End, Is.True);
        }

        [Test]
        public void HoldsBackAMidLineContentLineCutMidStream()
        {
            var raw = "]]>openui:content\nroot = A(\"Broken]]>openui:content?v=2\nroot = B()";
            int header = raw.IndexOf("]]>", 3, System.StringComparison.Ordinal);
            foreach (var end in new[] { header + 3, header + 14, raw.IndexOf("\nroot = B", System.StringComparison.Ordinal) })
                Assert.That(MessageProtocol.Parse(raw.Substring(0, end), true).Content, Is.EqualTo("root = A(\"Broken"), "cut at " + end);
            var m = MessageProtocol.Parse(raw, true);
            Assert.That(m.Content, Is.EqualTo("root = B()"));
            Assert.That(m.Attributes["v"], Is.EqualTo("2"));
        }

        [Test]
        public void IgnoresAnEndLineBeforeTheWinningContent()
        {
            var raw = "]]>openui:context\n{\"$x\":1}\n]]>openui:end\n]]>openui:content\nroot = A()";
            var m = MessageProtocol.Parse(raw);
            Assert.That(m.Content, Is.EqualTo("root = A()"));
            Assert.That(m.Context, Is.Null);
            Assert.That(m.End, Is.False);
        }

        [Test]
        public void HoldsBackAPlainTextPrefixOfAMarkerWhileStreaming()
        {
            Assert.That(MessageProtocol.Parse("root = A()\n]", true).Content, Is.EqualTo("root = A()"));
            Assert.That(MessageProtocol.Parse("root = A()\n]", false).Content, Is.EqualTo("root = A()\n]"));
        }

        [Test]
        public void MalformedPercentEncodingIsKeptAsIs()
        {
            var m = MessageProtocol.Parse("]]>openui:content?a=%E0%A4%A&b=%ZZ&c=%C3%A9\nx");
            Assert.That(m.Attributes["a"], Is.EqualTo("%E0%A4%A"));
            Assert.That(m.Attributes["b"], Is.EqualTo("%ZZ"));
            Assert.That(m.Attributes["c"], Is.EqualTo("é"));
        }
    }
}
