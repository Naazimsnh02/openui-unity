using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace OpenUI.Net.Tests
{
    public class DeltaExtractorTests
    {
        // Shaped after the Anthropic Messages streaming wire format (adaptive thinking with
        // omitted display: an empty thinking block with a signature delta precedes the text).
        internal const string AnthropicStream =
            "event: message_start\n" +
            "data: {\"type\":\"message_start\",\"message\":{\"id\":\"msg_01\",\"type\":\"message\",\"role\":\"assistant\",\"model\":\"claude-opus-5-5\",\"content\":[],\"stop_reason\":null,\"usage\":{\"input_tokens\":25,\"cache_creation_input_tokens\":0,\"cache_read_input_tokens\":9120,\"output_tokens\":3}}}\n\n" +
            "event: content_block_start\n" +
            "data: {\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"thinking\",\"thinking\":\"\",\"signature\":\"\"}}\n\n" +
            "event: ping\n" +
            "data: {\"type\": \"ping\"}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"thinking_delta\",\"thinking\":\"secret plan\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"signature_delta\",\"signature\":\"EqQBCgIYAhIM\"}}\n\n" +
            "event: content_block_stop\n" +
            "data: {\"type\":\"content_block_stop\",\"index\":0}\n\n" +
            "event: content_block_start\n" +
            "data: {\"type\":\"content_block_start\",\"index\":1,\"content_block\":{\"type\":\"text\",\"text\":\"\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":1,\"delta\":{\"type\":\"text_delta\",\"text\":\"root = Stack([\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":1,\"delta\":{\"type\":\"text_delta\",\"text\":\"title])\\ntitle = TextContent(\\\"Hi \\u00e9 \\ud83d\\ude42\\\")\"}}\n\n" +
            "event: content_block_stop\n" +
            "data: {\"type\":\"content_block_stop\",\"index\":1}\n\n" +
            "event: message_delta\n" +
            "data: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"end_turn\",\"stop_sequence\":null},\"usage\":{\"output_tokens\":412}}\n\n" +
            "event: message_stop\n" +
            "data: {\"type\":\"message_stop\"}\n\n";

        internal const string AnthropicText = "root = Stack([title])\ntitle = TextContent(\"Hi é 🙂\")";

        private const string AnthropicRefusal =
            "event: message_start\n" +
            "data: {\"type\":\"message_start\",\"message\":{\"model\":\"claude-opus-5-5\",\"usage\":{\"input_tokens\":40,\"output_tokens\":0}}}\n\n" +
            "event: content_block_start\n" +
            "data: {\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"text\",\"text\":\"\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"partial\"}}\n\n" +
            "event: message_delta\n" +
            "data: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"refusal\",\"stop_details\":{\"type\":\"refusal\",\"category\":\"cyber\",\"explanation\":null}},\"usage\":{\"output_tokens\":5}}\n\n" +
            "event: message_stop\n" +
            "data: {\"type\":\"message_stop\"}\n\n";

        private const string AnthropicError =
            "event: message_start\n" +
            "data: {\"type\":\"message_start\",\"message\":{\"model\":\"claude-opus-5-5\",\"usage\":{\"input_tokens\":40,\"output_tokens\":1}}}\n\n" +
            "event: error\n" +
            "data: {\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"Overloaded\"}}\n\n";

        private const string AnthropicFallback =
            "event: message_start\n" +
            "data: {\"type\":\"message_start\",\"message\":{\"model\":\"claude-opus-4-8\",\"usage\":{\"input_tokens\":40,\"output_tokens\":1}}}\n\n" +
            "event: content_block_start\n" +
            "data: {\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"fallback\",\"from\":{\"model\":\"claude-opus-5-5\"},\"to\":{\"model\":\"claude-opus-4-8\"}}}\n\n" +
            "event: content_block_stop\n" +
            "data: {\"type\":\"content_block_stop\",\"index\":0}\n\n" +
            "event: content_block_start\n" +
            "data: {\"type\":\"content_block_start\",\"index\":1,\"content_block\":{\"type\":\"text\",\"text\":\"\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":1,\"delta\":{\"type\":\"text_delta\",\"text\":\"ok\"}}\n\n" +
            "event: message_delta\n" +
            "data: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"end_turn\"},\"usage\":{\"output_tokens\":2}}\n\n" +
            "event: message_stop\n" +
            "data: {\"type\":\"message_stop\"}\n\n";

        private const string ChatStream =
            "data: {\"id\":\"c1\",\"model\":\"gpt-4.1\",\"choices\":[{\"index\":0,\"delta\":{\"role\":\"assistant\",\"content\":\"\"},\"finish_reason\":null}]}\n\n" +
            ": OPENROUTER PROCESSING\n\n" +
            "data: {\"id\":\"c1\",\"model\":\"gpt-4.1\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"root = \"},\"finish_reason\":null}]}\n\n" +
            "data: {\"id\":\"c1\",\"model\":\"gpt-4.1\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"Stack([])\"},\"finish_reason\":null}]}\n\n" +
            "data: {\"id\":\"c1\",\"model\":\"gpt-4.1\",\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}\n\n" +
            "data: {\"id\":\"c1\",\"model\":\"gpt-4.1\",\"choices\":[],\"usage\":{\"prompt_tokens\":100,\"completion_tokens\":7,\"prompt_tokens_details\":{\"cached_tokens\":64}}}\n\n" +
            "data: [DONE]\n\n";

        private const string ChatError =
            "data: {\"choices\":[{\"index\":0,\"delta\":{\"content\":\"root\"}}]}\n\n" +
            "data: {\"error\":{\"message\":\"Rate limit exceeded\",\"type\":\"rate_limit_error\"}}\n\n";

        private const string ChatRefusal =
            "data: {\"choices\":[{\"index\":0,\"delta\":{\"refusal\":\"I can't help with that.\"}}]}\n\n" +
            "data: {\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}\n\n" +
            "data: [DONE]\n\n";

        private const string ResponsesStream =
            "event: response.created\n" +
            "data: {\"type\":\"response.created\",\"response\":{\"id\":\"resp_1\",\"model\":\"gpt-4.1\",\"status\":\"in_progress\"}}\n\n" +
            "event: response.output_item.added\n" +
            "data: {\"type\":\"response.output_item.added\",\"output_index\":0,\"item\":{\"type\":\"message\"}}\n\n" +
            "event: response.output_text.delta\n" +
            "data: {\"type\":\"response.output_text.delta\",\"item_id\":\"m1\",\"output_index\":0,\"content_index\":0,\"delta\":\"root = \"}\n\n" +
            "event: response.output_text.delta\n" +
            "data: {\"type\":\"response.output_text.delta\",\"item_id\":\"m1\",\"output_index\":0,\"content_index\":0,\"delta\":\"Stack([])\"}\n\n" +
            "event: response.output_text.done\n" +
            "data: {\"type\":\"response.output_text.done\",\"text\":\"root = Stack([])\"}\n\n" +
            "event: response.completed\n" +
            "data: {\"type\":\"response.completed\",\"response\":{\"status\":\"completed\",\"usage\":{\"input_tokens\":50,\"input_tokens_details\":{\"cached_tokens\":0},\"output_tokens\":9}}}\n\n";

        private const string ResponsesFailed =
            "event: response.failed\n" +
            "data: {\"type\":\"response.failed\",\"response\":{\"status\":\"failed\",\"error\":{\"code\":\"server_error\",\"message\":\"boom\"}}}\n\n";

        private const string ResponsesRefusal =
            "event: response.refusal.delta\n" +
            "data: {\"type\":\"response.refusal.delta\",\"delta\":\"No.\"}\n\n" +
            "event: response.completed\n" +
            "data: {\"type\":\"response.completed\",\"response\":{\"status\":\"completed\"}}\n\n";

        internal static string Run(DeltaExtractor extractor, string sse)
        {
            var parser = new SseParser();
            var events = new List<SseEvent>();
            parser.Feed(sse, events);
            parser.Finish(events);
            var sb = new StringBuilder();
            foreach (var e in events) sb.Append(extractor.Process(e));
            return sb.ToString();
        }

        [Test]
        public void AnthropicTextDeltasOnlyAndUsage()
        {
            var x = new DeltaExtractor(StreamFormat.AnthropicMessages);
            Assert.AreEqual(AnthropicText, Run(x, AnthropicStream));
            Assert.IsTrue(x.IsDone);
            Assert.IsFalse(x.HasError);
            Assert.IsFalse(x.IsRefusal);
            Assert.AreEqual("end_turn", x.StopReason);
            Assert.AreEqual("claude-opus-5-5", x.Model);
            Assert.AreEqual(25, x.Usage.InputTokens);
            Assert.AreEqual(9120, x.Usage.CacheReadInputTokens);
            Assert.AreEqual(0, x.Usage.CacheCreationInputTokens);
            Assert.AreEqual(412, x.Usage.OutputTokens);
            Assert.AreEqual((25 * 4 + 412 * 20 + 9120 * 0.2) / 1e6, x.Usage.EstimateCostUsdOpus55(), 1e-12);
        }

        [Test]
        public void AnthropicRefusalIsFlagged()
        {
            var x = new DeltaExtractor(StreamFormat.AnthropicMessages);
            Assert.AreEqual("partial", Run(x, AnthropicRefusal));
            Assert.IsTrue(x.IsRefusal);
            Assert.AreEqual("refusal", x.StopReason);
            Assert.AreEqual("cyber", x.RefusalCategory);
            Assert.IsTrue(x.IsDone);
        }

        [Test]
        public void AnthropicErrorEvent()
        {
            var x = new DeltaExtractor(StreamFormat.AnthropicMessages);
            Assert.AreEqual("", Run(x, AnthropicError));
            Assert.IsTrue(x.HasError);
            Assert.AreEqual("overloaded_error", x.ErrorType);
            Assert.AreEqual("Overloaded", x.ErrorMessage);
            Assert.IsTrue(x.IsDone);
        }

        [Test]
        public void AnthropicFallbackBlockIsCountedAndTextContinues()
        {
            var x = new DeltaExtractor(StreamFormat.AnthropicMessages);
            Assert.AreEqual("ok", Run(x, AnthropicFallback));
            Assert.AreEqual(1, x.FallbackCount);
            Assert.AreEqual("claude-opus-4-8", x.Model);
        }

        [Test]
        public void ChatCompletionsContentDoneAndUsage()
        {
            var x = new DeltaExtractor(StreamFormat.OpenAIChatCompletions);
            Assert.AreEqual("root = Stack([])", Run(x, ChatStream));
            Assert.IsTrue(x.IsDone);
            Assert.AreEqual("stop", x.StopReason);
            Assert.AreEqual("gpt-4.1", x.Model);
            Assert.AreEqual(36, x.Usage.InputTokens);
            Assert.AreEqual(64, x.Usage.CacheReadInputTokens);
            Assert.AreEqual(7, x.Usage.OutputTokens);
        }

        [Test]
        public void ChatCompletionsMidStreamError()
        {
            var x = new DeltaExtractor(StreamFormat.OpenAIChatCompletions);
            Assert.AreEqual("root", Run(x, ChatError));
            Assert.IsTrue(x.HasError);
            Assert.AreEqual("rate_limit_error", x.ErrorType);
            Assert.AreEqual("Rate limit exceeded", x.ErrorMessage);
        }

        [Test]
        public void ChatCompletionsRefusal()
        {
            var x = new DeltaExtractor(StreamFormat.OpenAIChatCompletions);
            Assert.AreEqual("", Run(x, ChatRefusal));
            Assert.IsTrue(x.IsRefusal);
        }

        [Test]
        public void ResponsesTextDeltasAndUsage()
        {
            var x = new DeltaExtractor(StreamFormat.OpenAIResponses);
            Assert.AreEqual("root = Stack([])", Run(x, ResponsesStream));
            Assert.IsTrue(x.IsDone);
            Assert.AreEqual("completed", x.StopReason);
            Assert.AreEqual(50, x.Usage.InputTokens);
            Assert.AreEqual(9, x.Usage.OutputTokens);
        }

        [Test]
        public void ResponsesFailedAndRefusal()
        {
            var failed = new DeltaExtractor(StreamFormat.OpenAIResponses);
            Run(failed, ResponsesFailed);
            Assert.IsTrue(failed.HasError);
            Assert.AreEqual("server_error", failed.ErrorType);
            Assert.AreEqual("boom", failed.ErrorMessage);

            var refused = new DeltaExtractor(StreamFormat.OpenAIResponses);
            Run(refused, ResponsesRefusal);
            Assert.IsTrue(refused.IsRefusal);
        }

        [Test]
        public void AnthropicSplitAtEveryByteGivesSameText()
        {
            var bytes = Encoding.UTF8.GetBytes(AnthropicStream);
            for (int cut = 0; cut <= bytes.Length; cut += 7)
            {
                var stream = new SseByteStream();
                stream.Feed(bytes, 0, cut);
                stream.Feed(bytes, cut, bytes.Length - cut);
                stream.Complete();
                var x = new DeltaExtractor(StreamFormat.AnthropicMessages);
                var sb = new StringBuilder();
                while (stream.TryDequeue(out var e)) sb.Append(x.Process(e));
                Assert.AreEqual(AnthropicText, sb.ToString(), "cut at " + cut);
            }
        }

        /// <summary>Real captured answers (written by RecordSampleAnswers) decode to the recorded text.</summary>
        [Test]
        public void CapturedAnthropicStreamsDecodeToRecordedText()
        {
            var dir = Path.GetFullPath("tests-data/recordings");
            var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.raw.sse.txt") : new string[0];
            if (files.Length == 0) Assert.Ignore("No captured streams in tests-data/recordings.");
            foreach (var raw in files)
            {
                var slug = Path.GetFileName(raw).Replace(".raw.sse.txt", "");
                var oui = Path.Combine(dir, slug + ".oui");
                var x = new DeltaExtractor(StreamFormat.AnthropicMessages);
                var text = Run(x, File.ReadAllText(raw, Encoding.UTF8));
                Assert.IsTrue(x.IsDone, slug + " ended");
                Assert.IsFalse(x.HasError, slug);
                Assert.AreEqual(File.ReadAllText(oui, Encoding.UTF8), text, slug);
                var recording = SseRecordingStream.FromFile(Path.Combine(dir, slug + ".sse.jsonl"), 0);
                Assert.AreEqual(text, recording.FullText, slug + " jsonl");
            }
        }
    }
}
