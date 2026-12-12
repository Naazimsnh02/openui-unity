using System;
using System.Collections.Generic;

namespace OpenUI.Net
{
    /// <summary>Builds streaming request bodies. Pure, so tests can pin the exact JSON.</summary>
    public static class ChatRequestBuilder
    {
        public const int DefaultAnthropicMaxTokens = 16000;

        public static string BuildBody(ProviderPreset preset, string systemPrompt, IReadOnlyList<ChatMessage> messages,
            ChatRequestOptions options = null)
        {
            if (preset == null) throw new ArgumentNullException(nameof(preset));
            if (messages == null) throw new ArgumentNullException(nameof(messages));
            options ??= new ChatRequestOptions();
            var model = string.IsNullOrEmpty(options.Model) ? preset.DefaultModel : options.Model;
            if (string.IsNullOrEmpty(model)) throw new ArgumentException($"{preset.Name} has no default model; set ChatRequestOptions.Model.");

            switch (preset.Format)
            {
                case StreamFormat.AnthropicMessages: return BuildAnthropic(model, systemPrompt, messages, options);
                case StreamFormat.OpenAIResponses: return BuildResponses(model, systemPrompt, messages, options);
                default: return BuildChatCompletions(preset, model, systemPrompt, messages, options);
            }
        }

        // No temperature/top_p (rejected on anthropic-version 2026-10-21) and no thinking config
        // (Opus 5.5 thinks adaptively; only text deltas are rendered).
        private static string BuildAnthropic(string model, string systemPrompt, IReadOnlyList<ChatMessage> messages, ChatRequestOptions o)
        {
            var body = new JsonObject()
                .Add("model", model)
                .Add("max_tokens", o.MaxTokens ?? DefaultAnthropicMaxTokens)
                .Add("stream", true);

            if (!string.IsNullOrEmpty(systemPrompt))
            {
                var block = new JsonObject().Add("type", "text").Add("text", systemPrompt);
                if (o.CacheSystemPrompt) block.Add("cache_control", new JsonObject().Add("type", "ephemeral"));
                body.Add("system", new List<object> { block });
            }

            body.Add("messages", MessageList(messages, includeSystem: false));
            if (!string.IsNullOrEmpty(o.Effort)) body.Add("output_config", new JsonObject().Add("effort", o.Effort));
            if (o.ServerSideFallbacks) body.Add("fallbacks", "default");
            return body.ToString();
        }

        private static string BuildChatCompletions(ProviderPreset preset, string model, string systemPrompt,
            IReadOnlyList<ChatMessage> messages, ChatRequestOptions o)
        {
            var list = new List<object>();
            if (!string.IsNullOrEmpty(systemPrompt)) list.Add(new JsonObject().Add("role", "system").Add("content", systemPrompt));
            list.AddRange(MessageList(messages, includeSystem: true));

            var body = new JsonObject()
                .Add("model", model)
                .Add("stream", true)
                .Add("messages", list);
            if (o.MaxTokens.HasValue) body.Add("max_tokens", o.MaxTokens.Value);
            if (preset.Kind == ProviderKind.OpenAI) body.Add("stream_options", new JsonObject().Add("include_usage", true));
            return body.ToString();
        }

        private static string BuildResponses(string model, string systemPrompt, IReadOnlyList<ChatMessage> messages, ChatRequestOptions o)
        {
            var body = new JsonObject()
                .Add("model", model)
                .Add("stream", true);
            if (!string.IsNullOrEmpty(systemPrompt)) body.Add("instructions", systemPrompt);
            body.Add("input", MessageList(messages, includeSystem: true));
            if (o.MaxTokens.HasValue) body.Add("max_output_tokens", o.MaxTokens.Value);
            return body.ToString();
        }

        private static List<object> MessageList(IReadOnlyList<ChatMessage> messages, bool includeSystem)
        {
            var list = new List<object>(messages.Count);
            foreach (var m in messages)
            {
                if (m == null) continue;
                if (!includeSystem && m.Role == "system" && list.Count == 0)
                    throw new ArgumentException("Anthropic takes the system prompt separately; a system message cannot come first.");
                list.Add(new JsonObject().Add("role", m.Role).Add("content", m.Content ?? string.Empty));
            }
            return list;
        }
    }
}
