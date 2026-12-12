using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace OpenUI.Net.Tests
{
    public class SseParserTests
    {
        // Mixed line ends, a comment, multi-line data, an event name, an id, a field with no
        // colon, a "data" without space, an event with no data (must not dispatch), and a
        // final event with no trailing blank line.
        internal const string Sample =
            "\uFEFF: keep-alive\r\n" +
            "event: message_start\r\n" +
            "data: {\"type\":\"message_start\"}\r\n" +
            "\r\n" +
            "data: line one\n" +
            "data: line two\n" +
            "data\n" +
            "id: 7\n" +
            "\n" +
            "event: ping\r" +
            "\r" +
            "data:no-space\r\n" +
            "data:  two-spaces\r\n" +
            "\r\n" +
            ":comment only\n\n" +
            "data: 日本語 and 🙂 emoji\n\n" +
            "event: last\n" +
            "data: tail";

        internal static List<SseEvent> Expected()
        {
            return new List<SseEvent>
            {
                new SseEvent("message_start", "{\"type\":\"message_start\"}", null),
                new SseEvent("message", "line one\nline two\n", "7"),
                new SseEvent("message", "no-space\n two-spaces", "7"),
                new SseEvent("message", "日本語 and 🙂 emoji", "7"),
                new SseEvent("last", "tail", "7"),
            };
        }

        internal static void AssertSame(List<SseEvent> expected, List<SseEvent> actual, string context = "")
        {
            Assert.AreEqual(expected.Count, actual.Count, "event count " + context);
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.AreEqual(expected[i].Event, actual[i].Event, $"event[{i}].Event {context}");
                Assert.AreEqual(expected[i].Data, actual[i].Data, $"event[{i}].Data {context}");
                Assert.AreEqual(expected[i].Id, actual[i].Id, $"event[{i}].Id {context}");
            }
        }

        private static List<SseEvent> ParseBytes(byte[] bytes, params int[] cuts)
        {
            var stream = new SseByteStream();
            int start = 0;
            foreach (var cut in cuts.Concat(new[] { bytes.Length }))
            {
                stream.Feed(bytes, start, cut - start);
                start = cut;
            }
            stream.Complete();
            var events = new List<SseEvent>();
            while (stream.TryDequeue(out var e)) events.Add(e);
            return events;
        }

        [Test]
        public void ParsesWholeStream()
        {
            var parser = new SseParser();
            var events = new List<SseEvent>();
            parser.Feed(Sample, events);
            parser.Finish(events);
            AssertSame(Expected(), events);
            Assert.AreEqual(2, parser.CommentCount);
        }

        [Test]
        public void SplitAtEveryBytePositionGivesIdenticalEvents()
        {
            var bytes = Encoding.UTF8.GetBytes(Sample);
            var expected = Expected();
            for (int cut = 0; cut <= bytes.Length; cut++)
                AssertSame(expected, ParseBytes(bytes, cut), "cut at " + cut);
        }

        [Test]
        public void SplitAtEveryPairOfPositionsGivesIdenticalEvents()
        {
            var bytes = Encoding.UTF8.GetBytes(Sample);
            var expected = Expected();
            for (int a = 0; a <= bytes.Length; a += 3)
                for (int b = a; b <= bytes.Length; b += 5)
                    AssertSame(expected, ParseBytes(bytes, a, b), $"cuts at {a},{b}");
        }

        [Test]
        public void ByteByByteGivesIdenticalEvents()
        {
            var bytes = Encoding.UTF8.GetBytes(Sample);
            var cuts = Enumerable.Range(1, bytes.Length - 1).ToArray();
            AssertSame(Expected(), ParseBytes(bytes, cuts));
        }

        [TestCase("🙂🎉")]
        [TestCase("漢字かな交じり文")]
        [TestCase("mixed é ü 中文 👩‍💻 end")]
        public void Utf8SplitAcrossPacketsSurvives(string text)
        {
            var payload = "data: " + text + "\n\n";
            var bytes = Encoding.UTF8.GetBytes(payload);
            for (int cut = 0; cut <= bytes.Length; cut++)
            {
                var events = ParseBytes(bytes, cut);
                Assert.AreEqual(1, events.Count, "cut at " + cut);
                Assert.AreEqual(text, events[0].Data, "cut at " + cut);
                Assert.IsFalse(events[0].Data.Contains('\uFFFD'), "replacement char at cut " + cut);
            }
        }

        [Test]
        public void CrLfSplitBetweenCrAndLfIsOneLineEnd()
        {
            var parser = new SseParser();
            var events = new List<SseEvent>();
            parser.Feed("data: a\r", events);
            parser.Feed("\ndata: b\r", events);
            parser.Feed("\n\r", events);
            parser.Feed("\n", events);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual("a\nb", events[0].Data);
        }

        [Test]
        public void EventWithoutDataIsNotDispatched()
        {
            var parser = new SseParser();
            var events = new List<SseEvent>();
            parser.Feed("event: ping\n\nretry: 100\n\n", events);
            parser.Finish(events);
            Assert.AreEqual(0, events.Count);
        }

        [Test]
        public void RawTextKeepsNonSseErrorBody()
        {
            var stream = new SseByteStream();
            var body = Encoding.UTF8.GetBytes("{\"type\":\"error\",\"error\":{\"type\":\"authentication_error\",\"message\":\"invalid x-api-key\"}}");
            stream.Feed(body, 0, body.Length);
            stream.Complete();
            StringAssert.Contains("authentication_error", stream.RawText);
        }
    }
}
