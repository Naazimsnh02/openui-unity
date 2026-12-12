using System;
using System.Collections.Generic;

namespace OpenUI.Net
{
    public enum ProviderKind
    {
        Anthropic,
        OpenUIGateway,
        Nebius,
        OpenAI,
        Ollama,
        Custom,
    }

    /// <summary>How the API key is sent.</summary>
    public enum AuthStyle
    {
        None,
        /// <summary><c>Authorization: Bearer KEY</c></summary>
        Bearer,
        /// <summary><c>x-api-key: KEY</c> (Anthropic)</summary>
        XApiKey,
    }

    /// <summary>A chat message: role ("user", "assistant") and text content.</summary>
    [Serializable]
    public sealed class ChatMessage
    {
        public string Role;
        public string Content;

        public ChatMessage() { }

        public ChatMessage(string role, string content)
        {
            Role = role ?? throw new ArgumentNullException(nameof(role));
            Content = content ?? string.Empty;
        }

        public static ChatMessage User(string content) => new ChatMessage("user", content);
        public static ChatMessage Assistant(string content) => new ChatMessage("assistant", content);
    }

    /// <summary>Endpoint, wire format, auth and defaults for one provider.</summary>
    public sealed class ProviderPreset
    {
        public ProviderKind Kind;
        public string Name;
        public string Endpoint;
        public StreamFormat Format = StreamFormat.OpenAIChatCompletions;
        public AuthStyle Auth = AuthStyle.Bearer;

        /// <summary>Environment variable (and secrets key) holding the API key, or null when none is needed.</summary>
        public string ApiKeyVariable;

        public string DefaultModel;

        /// <summary>Extra headers sent with every request (never put keys here in committed assets).</summary>
        public Dictionary<string, string> Headers = new Dictionary<string, string>();

        /// <summary>True when a request without a key is acceptable.</summary>
        public bool KeyOptional;

        public ProviderPreset Clone()
        {
            var copy = (ProviderPreset)MemberwiseClone();
            copy.Headers = new Dictionary<string, string>(Headers);
            return copy;
        }

        public const string AnthropicVersion = "2026-10-21";
        public const string AnthropicFallbackBeta = "server-side-fallback-2026-07-01";

        /// <summary>Anthropic Messages API, the primary preset. Key: <c>ANTHROPIC_API_KEY</c>.</summary>
        public static ProviderPreset Anthropic() => new ProviderPreset
        {
            Kind = ProviderKind.Anthropic,
            Name = "Anthropic",
            Endpoint = "https://api.anthropic.com/v1/messages",
            Format = StreamFormat.AnthropicMessages,
            Auth = AuthStyle.XApiKey,
            ApiKeyVariable = "ANTHROPIC_API_KEY",
            DefaultModel = "claude-opus-5-5",
            Headers = new Dictionary<string, string>
            {
                ["anthropic-version"] = AnthropicVersion,
                ["anthropic-beta"] = AnthropicFallbackBeta,
            },
        };

        /// <summary>OpenUI Gateway (Thesys), OpenAI-compatible. Key: <c>THESYS_API_KEY</c>. Pass the model explicitly.</summary>
        public static ProviderPreset OpenUIGateway() => new ProviderPreset
        {
            Kind = ProviderKind.OpenUIGateway,
            Name = "OpenUI Gateway",
            Endpoint = "https://api.thesys.dev/v1/chat/completions",
            ApiKeyVariable = "THESYS_API_KEY",
        };

        /// <summary>Nebius AI Studio, OpenAI-compatible. Key: <c>NEBIUS_API_KEY</c>.</summary>
        public static ProviderPreset Nebius() => new ProviderPreset
        {
            Kind = ProviderKind.Nebius,
            Name = "Nebius",
            Endpoint = "https://api.studio.nebius.com/v1/chat/completions",
            ApiKeyVariable = "NEBIUS_API_KEY",
            DefaultModel = "meta-llama/Llama-3.3-70B-Instruct",
        };

        /// <summary>OpenAI Chat Completions. Key: <c>OPENAI_API_KEY</c>.</summary>
        public static ProviderPreset OpenAI() => new ProviderPreset
        {
            Kind = ProviderKind.OpenAI,
            Name = "OpenAI",
            Endpoint = "https://api.openai.com/v1/chat/completions",
            ApiKeyVariable = "OPENAI_API_KEY",
            DefaultModel = "gpt-4.1",
        };

        /// <summary>Local Ollama through its OpenAI-compatible endpoint. No key.</summary>
        public static ProviderPreset Ollama(string baseUrl = "http://localhost:11434") => new ProviderPreset
        {
            Kind = ProviderKind.Ollama,
            Name = "Ollama",
            Endpoint = baseUrl.TrimEnd('/') + "/v1/chat/completions",
            Auth = AuthStyle.None,
            KeyOptional = true,
            DefaultModel = "llama3.1",
        };

        /// <summary>
        /// Your own backend: the recommended setup for a shipped game, which must never hold a
        /// provider key. The backend adds the key and forwards the stream.
        /// </summary>
        public static ProviderPreset Custom(string endpoint, StreamFormat format = StreamFormat.OpenAIChatCompletions,
            IDictionary<string, string> headers = null, string apiKeyVariable = null, AuthStyle auth = AuthStyle.Bearer) => new ProviderPreset
        {
            Kind = ProviderKind.Custom,
            Name = "Custom",
            Endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint)),
            Format = format,
            Auth = apiKeyVariable == null ? AuthStyle.None : auth,
            ApiKeyVariable = apiKeyVariable,
            KeyOptional = true,
            Headers = headers != null ? new Dictionary<string, string>(headers) : new Dictionary<string, string>(),
        };

        public static ProviderPreset For(ProviderKind kind)
        {
            switch (kind)
            {
                case ProviderKind.Anthropic: return Anthropic();
                case ProviderKind.OpenUIGateway: return OpenUIGateway();
                case ProviderKind.Nebius: return Nebius();
                case ProviderKind.OpenAI: return OpenAI();
                case ProviderKind.Ollama: return Ollama();
                default: throw new ArgumentException("Custom presets need an endpoint; use ProviderPreset.Custom(...).");
            }
        }
    }

    /// <summary>Per-request options. Unset values fall back to the preset defaults.</summary>
    public sealed class ChatRequestOptions
    {
        /// <summary>Model id; null uses the preset default.</summary>
        public string Model;

        /// <summary>Maximum output tokens. Anthropic requires it (default 16000); others send it only when set.</summary>
        public int? MaxTokens;

        /// <summary>Anthropic <c>output_config.effort</c>: "low", "medium", "high", "xhigh", "max"; null omits it.</summary>
        public string Effort = "low";

        /// <summary>Anthropic: cache the system prompt (<c>cache_control: ephemeral</c>).</summary>
        public bool CacheSystemPrompt = true;

        /// <summary>Anthropic: send <c>"fallbacks": "default"</c> so a refusal is retried on a fallback model.</summary>
        public bool ServerSideFallbacks = true;

        /// <summary>Throw when the provider reports a refusal at the end of the stream.</summary>
        public bool ThrowOnRefusal = true;

        /// <summary>
        /// Total request timeout in seconds (<c>UnityWebRequest.timeout</c>): a long answer that is still
        /// streaming is cut off too. 0 means no limit. Prefer <see cref="IdleTimeoutSeconds"/>.
        /// </summary>
        public int TimeoutSeconds;

        /// <summary>
        /// Fail when no bytes arrive for this many seconds (before the headers or between stream
        /// events); a long answer that keeps streaming is never cut off. 0 disables it. Anthropic sends
        /// <c>ping</c> events while the model thinks, so 60 s is safe. Uses <c>Task.Delay</c>: not
        /// applied on WebGL, where only <see cref="TimeoutSeconds"/> works.
        /// </summary>
        public int IdleTimeoutSeconds;
    }
}
