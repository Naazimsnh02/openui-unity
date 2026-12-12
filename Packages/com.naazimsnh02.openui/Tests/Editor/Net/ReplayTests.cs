using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenUI.Lang;

namespace OpenUI.Net.Tests
{
    public class ReplayTests
    {
        private const string Answer = "root = Stack([title, chart])\ntitle = TextContent(\"Revenue 🙂 日本\")\nchart = BarChart(labels, [s1])\n";

        /// <summary>Drains a source off the main thread so Task.Delay continuations do not need the editor loop.</summary>
        internal static List<string> Drain(IChunkSource source)
        {
            return Task.Run(async () =>
            {
                var list = new List<string>();
                string chunk;
                while ((chunk = await source.NextAsync(CancellationToken.None)) != null) list.Add(chunk);
                return list;
            }).GetAwaiter().GetResult();
        }

        [Test]
        public void ReplayStreamIsDeterministicAndComplete()
        {
            var a = Drain(new ReplayStream(Answer, 8, 0, seed: 42));
            var b = Drain(new ReplayStream(Answer, 8, 0, seed: 42));
            CollectionAssert.AreEqual(a, b);
            Assert.AreEqual(Answer, string.Concat(a));
            Assert.Greater(a.Count, 5);
            foreach (var c in a) Assert.IsFalse(char.IsHighSurrogate(c[c.Length - 1]), "split surrogate pair");

            var other = Drain(new ReplayStream(Answer, 8, 0, seed: 7));
            Assert.AreEqual(Answer, string.Concat(other));
        }

        [Test]
        public void ReplayStreamResetReplaysSameChunks()
        {
            var stream = new ReplayStream(Answer, 5, 0, seed: 3);
            var first = Drain(stream);
            Assert.IsTrue(stream.IsFinished);
            stream.Reset();
            CollectionAssert.AreEqual(first, Drain(stream));
        }

        [Test]
        public void ReplayStreamOriginalConstructorStillWorks()
        {
            var stream = new ReplayStream(Answer) { Speed = 0 };
            Assert.AreEqual(Answer, string.Concat(Drain(stream)));
        }

        private static string Recording(params (long t, string text)[] items)
        {
            var sw = new StringWriter();
            foreach (var (t, text) in items) sw.Write(new RecordedChunk(t, text).ToJsonLine() + "\n");
            return sw.ToString();
        }

        [Test]
        public void SseRecordingStreamReplaysExactChunks()
        {
            var jsonl = Recording((0, "root = "), (120, "Stack([\"a\\b\"])\n"), (250, "x = \"🙂\""));
            var a = Drain(new SseRecordingStream(jsonl, speed: 0));
            var b = Drain(new SseRecordingStream(jsonl, speed: 0));
            CollectionAssert.AreEqual(new[] { "root = ", "Stack([\"a\\b\"])\n", "x = \"🙂\"" }, a);
            CollectionAssert.AreEqual(a, b);
            Assert.AreEqual(250, new SseRecordingStream(jsonl).DurationMs);
        }

        [Test]
        public void SseRecordingStreamHonoursTimingAndSpeed()
        {
            var jsonl = Recording((0, "a"), (200, "b"), (400, "c"));
            var sw = Stopwatch.StartNew();
            Drain(new SseRecordingStream(jsonl, speed: 4));   // ~100 ms
            var fast = sw.ElapsedMilliseconds;
            Assert.GreaterOrEqual(fast, 80);
            Assert.Less(fast, 380);
        }

        [Test]
        public void FromContentDetectsFormat()
        {
            Assert.IsInstanceOf<SseRecordingStream>(ReplayStream.FromContent("\n{\"t\":0,\"text\":\"x\"}\n"));
            Assert.IsInstanceOf<ReplayStream>(ReplayStream.FromContent("root = Stack([])"));
            Assert.IsInstanceOf<ReplayStream>(ReplayStream.FromContent("{\"not\":\"a recording\"}"));
        }

        [Test]
        public void RecordingParseSkipsMetadataAndReportsBadLines()
        {
            var chunks = SseRecordingStream.Parse("{\"meta\":true}\n{\"t\":5,\"text\":\"a\"}\n\n");
            Assert.AreEqual(1, chunks.Count);
            Assert.AreEqual(5, chunks[0].TimeMs);
            Assert.Throws<FormatException>(() => SseRecordingStream.Parse("{\"t\":1,\"text\":\"a\"}\n{oops"));
        }

        [Test]
        public void StreamRecorderRoundTrip()
        {
            long now = 1000;
            var source = new ReplayStream(Answer, 6, 0, seed: 11);
            var writer = new StringWriter();
            var recorder = new StreamRecorder(source, writer, clock: () => now += 37);
            var recorded = Drain(recorder);

            Assert.AreEqual(Answer, recorder.Text);
            Assert.IsTrue(recorder.IsComplete);
            Assert.AreEqual(writer.ToString(), recorder.ToJsonl());
            Assert.AreEqual(37, recorder.Chunks[0].TimeMs);

            var replay = new SseRecordingStream(writer.ToString(), speed: 0);
            CollectionAssert.AreEqual(recorded, Drain(replay));
            for (int i = 0; i < recorder.Chunks.Count; i++)
                Assert.AreEqual(recorder.Chunks[i].TimeMs, replay.Chunks[i].TimeMs);
        }

        [Test]
        public void StreamRecorderWritesFile()
        {
            var path = Path.Combine(Path.GetTempPath(), "openui-rec-" + Guid.NewGuid().ToString("N") + ".sse.jsonl");
            try
            {
                using (var recorder = StreamRecorder.ToFile(new ReplayStream(Answer, 9, 0), path)) Drain(recorder);
                Assert.AreEqual(Answer, SseRecordingStream.FromFile(path, 0).FullText);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Test]
        public void CancellationStopsReplay()
        {
            var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.Catch<OperationCanceledException>(() =>
                new ReplayStream(Answer).NextAsync(cts.Token).GetAwaiter().GetResult());
        }
    }
}
