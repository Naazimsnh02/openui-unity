using System;
using System.Collections.Generic;
using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.Net;
using UnityEngine;

namespace OpenUI.Samples.ChatDemo
{
    /// <summary>A stream to play for one answer, with a one-line note shown above it (or null).</summary>
    public sealed class BackendStream
    {
        public BackendStream(IChunkSource source, string note = null)
        {
            Source = source ?? throw new ArgumentNullException(nameof(source));
            Note = note;
        }

        public IChunkSource Source { get; }
        public string Note { get; }
    }

    /// <summary>Where answers come from: a live model or recorded streams.</summary>
    public interface IChatBackend
    {
        /// <summary>Short label for the header pill, e.g. "Live" or "Offline replay".</summary>
        string Label { get; }

        /// <summary>Second part of the pill, e.g. the model id.</summary>
        string Detail { get; }

        bool IsLive { get; }

        /// <summary>Starts the answer to the last user turn of <paramref name="history"/>.</summary>
        BackendStream CreateStream(IReadOnlyList<ChatMessage> history);
    }

    /// <summary>
    /// Live answers from the Anthropic Messages API through <see cref="ChatStreamClient"/>: model
    /// <c>claude-opus-5-5</c>, the standard OpenUI system prompt (byte-identical to react-ui's),
    /// streamed over SSE. The key is resolved by <see cref="OpenUISecrets"/> inside the client and
    /// never passes through this class.
    /// </summary>
    public sealed class AnthropicBackend : IChatBackend
    {
        public const string KeyVariable = "ANTHROPIC_API_KEY";
        public const string DefaultModel = "claude-opus-5-5";

        private string _systemPrompt;

        public AnthropicBackend(string model = DefaultModel, string systemPrompt = null)
        {
            Model = string.IsNullOrEmpty(model) ? DefaultModel : model;
            _systemPrompt = systemPrompt;
        }

        public string Model { get; }

        /// <summary>The system prompt sent with every request (generated once from the standard library).</summary>
        public string SystemPrompt => _systemPrompt ??= StandardLibrary.SystemPrompt();

        public string Label => "Live";
        public string Detail => "Anthropic · " + Model;
        public bool IsLive => true;

        /// <summary>True when a key is configured (environment, UserSettings, or .env in the Editor). Only presence is checked.</summary>
        public static bool IsConfigured() => !string.IsNullOrEmpty(OpenUISecrets.Resolve(KeyVariable));

        public BackendStream CreateStream(IReadOnlyList<ChatMessage> history)
        {
            var client = ChatStreamClient.Anthropic(SystemPrompt, history, new ChatRequestOptions
            {
                Model = Model,
                Effort = "low",
                IdleTimeoutSeconds = 60, // no bytes for 60 s: fail (a long answer that keeps streaming is fine)
                TimeoutSeconds = 600, // backstop where the idle timeout does not apply (WebGL)
            });
            return new BackendStream(client);
        }
    }

    /// <summary>A suggested prompt and the recorded answer that offline mode replays for it.</summary>
    public sealed class ChatSuggestion
    {
        public ChatSuggestion(string slug, string title, string icon, string prompt, params string[] keywords)
        {
            Slug = slug;
            Title = title;
            Icon = icon;
            Prompt = prompt;
            Keywords = keywords ?? Array.Empty<string>();
        }

        public string Slug { get; }
        public string Title { get; }
        /// <summary>Lucide icon name.</summary>
        public string Icon { get; }
        public string Prompt { get; }
        public IReadOnlyList<string> Keywords { get; }

        /// <summary>The four prompts recorded live from claude-opus-5-5 (tests-data/recordings).</summary>
        public static readonly IReadOnlyList<ChatSuggestion> Defaults = new[]
        {
            new ChatSuggestion("revenue-dashboard", "Revenue dashboard", "chart-column",
                "Show me a dashboard of our monthly revenue for 2025 with a chart and key stats",
                "revenue", "dashboard", "sales", "kpi", "chart", "metric", "finance", "monthly"),
            new ChatSuggestion("signup-form", "Signup form", "clipboard-list",
                "Create a signup form with name, email, password, a plan choice and terms checkbox",
                "signup", "sign up", "form", "register", "account", "email", "password", "login"),
            new ChatSuggestion("laptop-compare", "Compare laptops", "laptop",
                "Compare three laptops for a game developer in a table with a recommendation",
                "laptop", "compare", "comparison", "table", "computer", "hardware", "pc"),
            new ChatSuggestion("tokyo-trip", "Plan a trip", "plane",
                "Plan a 3-day trip to Tokyo with a day-by-day itinerary",
                "trip", "tokyo", "travel", "itinerary", "japan", "vacation", "plan", "day"),
        };
    }

    /// <summary>
    /// Offline mode: replays real claude-opus-5-5 answers recorded with their original chunk timing
    /// (<see cref="SseRecordingStream"/>), so the demo streams like the live model with no key and no
    /// network. A question that matches no recording gets the closest one; a follow-up from a button or
    /// form gets a locally built answer that shows exactly what would be sent to the model.
    /// </summary>
    public sealed class ReplayBackend : IChatBackend
    {
        public const string ResourceFolder = "OpenUISamples/ChatDemo/Recordings/";

        private readonly Dictionary<string, string> _recordings = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Func<string, string> _load;

        /// <param name="load">Returns the recording text for a slug; default loads it from Resources.</param>
        public ReplayBackend(float speed = 1f, IReadOnlyList<ChatSuggestion> suggestions = null, Func<string, string> load = null)
        {
            Speed = speed;
            Suggestions = suggestions ?? ChatSuggestion.Defaults;
            _load = load ?? (slug => Resources.Load<TextAsset>(ResourceFolder + slug)?.text);
        }

        /// <summary>Playback speed: 1 is the recorded timing.</summary>
        public float Speed { get; set; }

        public IReadOnlyList<ChatSuggestion> Suggestions { get; }

        public string Label => "Offline replay";
        public string Detail => "recorded claude-opus-5-5 streams";
        public bool IsLive => false;

        public BackendStream CreateStream(IReadOnlyList<ChatMessage> history)
        {
            var last = history != null && history.Count > 0 ? history[history.Count - 1].Content ?? string.Empty : string.Empty;

            if (SplitFollowUp(last, out _, out _))
                return new BackendStream(new ReplayStream(FollowUpProgram(last), charsPerChunk: 14, delayMs: 22),
                    "Offline replay · follow-up turn built locally (no model call)");

            var match = Match(last, out bool exact);
            var text = Recording(match.Slug);
            if (text == null)
                return new BackendStream(new ReplayStream(MissingRecordingProgram(match.Slug)), "Offline replay");
            var note = exact
                ? "Offline replay · real claude-opus-5-5 stream, original timing"
                : "Offline replay · closest recorded answer: “" + match.Prompt + "”";
            return new BackendStream(new SseRecordingStream(text, Speed), note);
        }

        /// <summary>The recording whose prompt or keywords best match <paramref name="question"/>.</summary>
        public ChatSuggestion Match(string question, out bool exact)
        {
            var q = (question ?? string.Empty).Trim().ToLowerInvariant();
            ChatSuggestion best = Suggestions[0];
            int bestScore = 0;
            exact = false;
            foreach (var s in Suggestions)
            {
                if (string.Equals(s.Prompt, question?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    exact = true;
                    return s;
                }
                int score = 0;
                foreach (var k in s.Keywords)
                    if (q.Contains(k)) score++;
                if (score > bestScore)
                {
                    best = s;
                    bestScore = score;
                }
            }
            return best;
        }

        private string Recording(string slug)
        {
            if (_recordings.TryGetValue(slug, out var text)) return text;
            text = _load(slug);
            if (text != null) _recordings[slug] = text;
            return text;
        }

        /// <summary>An OpenUI Lang answer that shows the follow-up turn the live model would receive.</summary>
        public static string FollowUpProgram(string modelText)
        {
            SplitFollowUp(modelText, out var message, out var json);
            string pretty = json;
            if (Json.TryParse(json, out var parsed)) pretty = Json.Stringify(parsed, 2);

            var sb = new System.Text.StringBuilder();
            sb.Append("root = Card([header, callout, steps, payload])\n");
            sb.Append("header = CardHeader(").Append(Json.Stringify("Follow-up: " + message))
              .Append(", \"Your click became the next user turn\")\n");
            sb.Append("callout = Callout(\"info\", \"Offline replay\", \"With ANTHROPIC_API_KEY set, this turn is sent to claude-opus-5-5 with the whole conversation and the next answer streams in here.\")\n");
            sb.Append("steps = Steps([s1, s2, s3])\n");
            sb.Append("s1 = StepsItem(\"Action ran\", \"@ToAssistant raised continue_conversation with the form state read at click time.\")\n");
            sb.Append("s2 = StepsItem(\"Stored\", \"The host stores the message with a ]]>openui:context section (spec prompt.md 6.3).\")\n");
            sb.Append("s3 = StepsItem(\"Sent\", \"The model receives the message plus: context and form values = JSON.\")\n");
            sb.Append("payload = CodeBlock(\"json\", ").Append(Json.Stringify(pretty)).Append(")\n");
            return sb.ToString();
        }

        private const string ContextLabel = "context and form values = ";

        /// <summary>
        /// Splits an action turn's model text (<see cref="ChatTurn.FromActionEvent"/>) into its message and
        /// context JSON. False (the whole text as the message, "[]" as the JSON) for a typed question.
        /// </summary>
        private static bool SplitFollowUp(string modelText, out string message, out string json)
        {
            if (modelText.StartsWith(ContextLabel, StringComparison.Ordinal))
            {
                message = string.Empty;
                json = modelText.Substring(ContextLabel.Length);
                return true;
            }
            int marker = modelText.IndexOf("\n" + ContextLabel, StringComparison.Ordinal);
            message = marker >= 0 ? modelText.Substring(0, marker) : modelText;
            json = marker >= 0 ? modelText.Substring(marker + 1 + ContextLabel.Length) : "[]";
            return marker >= 0;
        }

        private static string MissingRecordingProgram(string slug) =>
            "root = Callout(\"warning\", \"Recording missing\", " + Json.Stringify("Resources/" + ResourceFolder + slug + ".txt was not found in the sample.") + ")\n";
    }
}
