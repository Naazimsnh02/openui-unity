using System.Collections.Generic;
using System.Globalization;

namespace OpenUI.Net
{
    /// <summary>The wire format of a streaming chat API.</summary>
    public enum StreamFormat
    {
        /// <summary>Anthropic Messages API (<c>content_block_delta</c> / <c>text_delta</c>).</summary>
        AnthropicMessages,

        /// <summary>OpenAI Chat Completions (<c>choices[0].delta.content</c>, <c>[DONE]</c>).</summary>
        OpenAIChatCompletions,

        /// <summary>OpenAI Responses API (<c>response.output_text.delta</c>).</summary>
        OpenAIResponses,
    }

    /// <summary>Token usage reported by the provider. Zero when the provider did not report it.</summary>
    public sealed class StreamUsage
    {
        public long InputTokens;
        public long CacheCreationInputTokens;
        public long CacheReadInputTokens;
        public long OutputTokens;

        /// <summary>Estimated cost in USD for the given per-million-token prices.</summary>
        public double EstimateCostUsd(double inputPerM, double outputPerM, double cacheReadPerM, double cacheWritePerM)
        {
            return (InputTokens * inputPerM + OutputTokens * outputPerM
                    + CacheReadInputTokens * cacheReadPerM + CacheCreationInputTokens * cacheWritePerM) / 1_000_000.0;
        }

        /// <summary>Estimated cost at Claude Opus 5.5 prices ($4 in, $20 out, $0.20 cache read, $5 cache write per million).</summary>
        public double EstimateCostUsdOpus55() => EstimateCostUsd(4, 20, 0.20, 5);

        public void Add(StreamUsage other)
        {
            if (other == null) return;
            InputTokens += other.InputTokens;
            CacheCreationInputTokens += other.CacheCreationInputTokens;
            CacheReadInputTokens += other.CacheReadInputTokens;
            OutputTokens += other.OutputTokens;
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "input {0}, cache write {1}, cache read {2}, output {3}",
            InputTokens, CacheCreationInputTokens, CacheReadInputTokens, OutputTokens);
    }

    /// <summary>
    /// Turns server-sent events of one streaming response into text deltas, and tracks the end of
    /// the stream, the stop reason, refusals, errors and usage. One instance per response.
    /// </summary>
    public sealed class DeltaExtractor
    {
        public DeltaExtractor(StreamFormat format)
        {
            Format = format;
        }

        public StreamFormat Format { get; }

        /// <summary>True once the provider signalled the end of the response.</summary>
        public bool IsDone { get; private set; }

        /// <summary>Provider stop or finish reason (e.g. "end_turn", "max_tokens", "refusal", "stop").</summary>
        public string StopReason { get; private set; }

        /// <summary>True when the model or a safety classifier declined (Anthropic <c>stop_reason: "refusal"</c>, OpenAI refusal deltas).</summary>
        public bool IsRefusal { get; private set; }

        /// <summary>Refusal category from Anthropic <c>stop_details.category</c>, when given.</summary>
        public string RefusalCategory { get; private set; }

        /// <summary>Error type from an error event (e.g. "overloaded_error"), or null.</summary>
        public string ErrorType { get; private set; }

        /// <summary>Error message from an error event, or null.</summary>
        public string ErrorMessage { get; private set; }

        public bool HasError => ErrorMessage != null || ErrorType != null;

        /// <summary>The model named by the provider (Anthropic <c>message_start</c>, OpenAI <c>model</c>).</summary>
        public string Model { get; private set; }

        /// <summary>
        /// Number of Anthropic server-side fallback boundaries seen (a <c>fallback</c> content block).
        /// Text keeps streaming after a boundary; the partial before it stays.
        /// </summary>
        public int FallbackCount { get; private set; }

        public StreamUsage Usage { get; } = new StreamUsage();

        /// <summary>Returns the text carried by the event, or null when it carries none.</summary>
        public string Process(SseEvent ev)
        {
            if (ev == null || IsDone && Format != StreamFormat.AnthropicMessages) return null;
            switch (Format)
            {
                case StreamFormat.AnthropicMessages: return ProcessAnthropic(ev);
                case StreamFormat.OpenAIChatCompletions: return ProcessChat(ev);
                default: return ProcessResponses(ev);
            }
        }

        // ---------- Anthropic Messages ----------

        private string ProcessAnthropic(SseEvent ev)
        {
            if (!NetJson.TryParse(ev.Data, out var json)) return null;
            var type = NetJson.GetString(json, "type") ?? ev.Event;
            switch (type)
            {
                case "message_start":
                {
                    var message = NetJson.Get(json, "message");
                    Model = NetJson.GetString(message, "model") ?? Model;
                    ReadAnthropicUsage(NetJson.Get(message, "usage"));
                    return null;
                }
                case "content_block_start":
                    if (NetJson.GetString(json, "content_block", "type") == "fallback") FallbackCount++;
                    // A text block may start with initial text (normally empty).
                    if (NetJson.GetString(json, "content_block", "type") == "text")
                    {
                        var initial = NetJson.GetString(json, "content_block", "text");
                        return string.IsNullOrEmpty(initial) ? null : initial;
                    }
                    return null;
                case "content_block_delta":
                    // Only text deltas are rendered; thinking, signature and tool input deltas are ignored.
                    if (NetJson.GetString(json, "delta", "type") == "text_delta")
                    {
                        var text = NetJson.GetString(json, "delta", "text");
                        return string.IsNullOrEmpty(text) ? null : text;
                    }
                    return null;
                case "message_delta":
                {
                    var stop = NetJson.GetString(json, "delta", "stop_reason");
                    if (stop != null)
                    {
                        StopReason = stop;
                        if (stop == "refusal")
                        {
                            IsRefusal = true;
                            RefusalCategory = NetJson.GetString(json, "delta", "stop_details", "category");
                        }
                    }
                    ReadAnthropicUsage(NetJson.Get(json, "usage"));
                    return null;
                }
                case "message_stop":
                    IsDone = true;
                    return null;
                case "error":
                    ErrorType = NetJson.GetString(json, "error", "type") ?? "error";
                    ErrorMessage = NetJson.GetString(json, "error", "message") ?? "Stream error";
                    IsDone = true;
                    return null;
                default:
                    return null; // ping, content_block_stop, unknown future events
            }
        }

        private void ReadAnthropicUsage(object usage)
        {
            if (usage == null) return;
            // message_delta usage is cumulative; only overwrite fields that are present.
            var v = NetJson.GetLong(usage, "input_tokens"); if (v.HasValue) Usage.InputTokens = v.Value;
            v = NetJson.GetLong(usage, "cache_creation_input_tokens"); if (v.HasValue) Usage.CacheCreationInputTokens = v.Value;
            v = NetJson.GetLong(usage, "cache_read_input_tokens"); if (v.HasValue) Usage.CacheReadInputTokens = v.Value;
            v = NetJson.GetLong(usage, "output_tokens"); if (v.HasValue) Usage.OutputTokens = v.Value;
        }

        // ---------- OpenAI Chat Completions ----------

        private string ProcessChat(SseEvent ev)
        {
            var data = ev.Data.Trim();
            if (data == "[DONE]")
            {
                IsDone = true;
                return null;
            }
            if (!NetJson.TryParse(data, out var json)) return null;

            var error = NetJson.Get(json, "error");
            if (error != null)
            {
                ErrorType = NetJson.GetString(error, "type") ?? NetJson.GetString(error, "code") ?? "error";
                ErrorMessage = (error as string) ?? NetJson.GetString(error, "message") ?? "Stream error";
                IsDone = true;
                return null;
            }

            Model = NetJson.GetString(json, "model") ?? Model;
            ReadOpenAIUsage(NetJson.Get(json, "usage"));

            if (!(NetJson.Get(json, "choices") is List<object> choices) || choices.Count == 0) return null;
            var choice = choices[0];
            var finish = NetJson.GetString(choice, "finish_reason");
            if (finish != null) StopReason = finish;
            if (finish == "content_filter") IsRefusal = true;
            if (NetJson.GetString(choice, "delta", "refusal") is string refusal && refusal.Length > 0) IsRefusal = true;

            var content = NetJson.GetString(choice, "delta", "content");
            return string.IsNullOrEmpty(content) ? null : content;
        }

        private void ReadOpenAIUsage(object usage)
        {
            if (usage == null) return;
            var input = NetJson.GetLong(usage, "prompt_tokens") ?? NetJson.GetLong(usage, "input_tokens");
            var output = NetJson.GetLong(usage, "completion_tokens") ?? NetJson.GetLong(usage, "output_tokens");
            var cached = NetJson.GetLong(usage, "prompt_tokens_details", "cached_tokens")
                         ?? NetJson.GetLong(usage, "input_tokens_details", "cached_tokens");
            if (input.HasValue) Usage.InputTokens = input.Value - (cached ?? 0);
            if (cached.HasValue) Usage.CacheReadInputTokens = cached.Value;
            if (output.HasValue) Usage.OutputTokens = output.Value;
        }

        // ---------- OpenAI Responses ----------

        private string ProcessResponses(SseEvent ev)
        {
            if (!NetJson.TryParse(ev.Data, out var json)) return null;
            var type = NetJson.GetString(json, "type") ?? ev.Event;
            switch (type)
            {
                case "response.created":
                    Model = NetJson.GetString(json, "response", "model") ?? Model;
                    return null;
                case "response.output_text.delta":
                {
                    var delta = NetJson.GetString(json, "delta");
                    return string.IsNullOrEmpty(delta) ? null : delta;
                }
                case "response.refusal.delta":
                case "response.refusal.done":
                    IsRefusal = true;
                    StopReason = "refusal";
                    return null;
                case "response.completed":
                    StopReason ??= NetJson.GetString(json, "response", "status") ?? "completed";
                    ReadOpenAIUsage(NetJson.Path(json, "response", "usage"));
                    IsDone = true;
                    return null;
                case "response.incomplete":
                    StopReason = NetJson.GetString(json, "response", "incomplete_details", "reason") ?? "incomplete";
                    ReadOpenAIUsage(NetJson.Path(json, "response", "usage"));
                    IsDone = true;
                    return null;
                case "response.failed":
                    ErrorType = NetJson.GetString(json, "response", "error", "code") ?? "response.failed";
                    ErrorMessage = NetJson.GetString(json, "response", "error", "message") ?? "Response failed";
                    IsDone = true;
                    return null;
                case "error":
                    ErrorType = NetJson.GetString(json, "code") ?? NetJson.GetString(json, "error", "type") ?? "error";
                    ErrorMessage = NetJson.GetString(json, "message") ?? NetJson.GetString(json, "error", "message") ?? "Stream error";
                    IsDone = true;
                    return null;
                default:
                    return null;
            }
        }
    }
}
