using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenUI.Lang;

namespace OpenUI.Samples.ChatDemo
{
    public enum ChatRole
    {
        User,
        Assistant,
    }

    /// <summary>
    /// One turn of the conversation in three forms: what the chat shows, what is stored (the OpenUI
    /// message protocol, spec prompt.md section 7) and what the model receives (markers stripped).
    /// </summary>
    public sealed class ChatTurn
    {
        public ChatRole Role { get; private set; }

        /// <summary>The text shown in the chat (for a user turn) or the program (for an answer).</summary>
        public string DisplayText { get; private set; }

        /// <summary>The message as stored by a host: <c>]]>openui:content</c> plus an optional <c>context</c> section.</summary>
        public string StoredText { get; private set; }

        /// <summary>What goes to the model: no marker lines, context appended in the reference format.</summary>
        public string ModelText { get; private set; }

        /// <summary>True for a user turn produced by a button or form inside an answer.</summary>
        public bool FromAction { get; private set; }

        /// <summary>The <c>context</c> section (an array for action turns), or null.</summary>
        public OuiList Context { get; private set; }

        /// <summary>Left out of the model history (for example a question whose answer failed).</summary>
        public bool Excluded { get; set; }

        public static ChatTurn User(string text) => new ChatTurn
        {
            Role = ChatRole.User,
            DisplayText = text,
            StoredText = MessageProtocol.Build(text),
            ModelText = text,
        };

        /// <summary>
        /// The user turn for a <c>continue_conversation</c> action (spec prompt.md 6.3, reference format),
        /// built like react-ui's <c>buildActionUserMessage</c>: stored as <c>content</c> + <c>context</c> =
        /// <c>["User clicked: msg", formState, context]</c>, where the form state is present when the event
        /// has one or a context follows, and the context when <c>@ToAssistant</c> gave one. An empty message
        /// stays empty (stored without the content line). The model receives <c>msg</c>, a newline, then
        /// <c>context and form values = JSON</c>; with an empty message, only the context line (as react-ui
        /// drops the content line).
        /// </summary>
        public static ChatTurn FromActionEvent(ActionEvent e)
        {
            if (e == null) throw new ArgumentNullException(nameof(e));
            var message = e.HumanFriendlyMessage ?? string.Empty;
            var context = new OuiList { "User clicked: " + message };
            object extra = null;
            bool hasContext = e.Params != null && e.Params.TryGetValue("context", out extra);
            if (e.FormState != null || hasContext) context.Add((object)e.FormState ?? new OuiObject());
            if (hasContext) context.Add(extra);
            var stored = MessageProtocol.Build(message, context);
            if (message.Length == 0) stored = stored.Substring(stored.IndexOf('\n') + 1);
            return new ChatTurn
            {
                Role = ChatRole.User,
                DisplayText = message,
                FromAction = true,
                Context = context,
                StoredText = stored,
                ModelText = (message.Length > 0 ? message + "\n" : string.Empty) + "context and form values = " + Json.Stringify(context),
            };
        }

        /// <summary>An answer: the model sees its program text only; the host stores it with an end marker.</summary>
        public static ChatTurn Assistant(string program, bool complete) => new ChatTurn
        {
            Role = ChatRole.Assistant,
            DisplayText = program,
            StoredText = MessageProtocol.Build(program, end: complete),
            ModelText = program,
        };
    }

    /// <summary>
    /// Wraps a chunk source and keeps the text that passed through (the answer program, for history
    /// and the "Source" panel). Forwards stop reason and refusal so <c>OpenUIView.Play</c> still sees them.
    /// </summary>
    public sealed class RecordingChunkSource : IChunkSource, IChunkSourceStatus, IDisposable
    {
        private readonly IChunkSource _inner;
        private readonly StringBuilder _text = new StringBuilder();

        public RecordingChunkSource(IChunkSource inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        public IChunkSource Inner => _inner;
        public string Text => _text.ToString();
        public int Length => _text.Length;
        public int ChunkCount { get; private set; }

        /// <summary>Raised on the caller's thread after each chunk.</summary>
        public event Action<string> ChunkReceived;

        public bool IsRefusal => (_inner as IChunkSourceStatus)?.IsRefusal ?? false;
        public string StopReason => (_inner as IChunkSourceStatus)?.StopReason;

        public async Task<string> NextAsync(CancellationToken ct)
        {
            var chunk = await _inner.NextAsync(ct);
            if (chunk != null)
            {
                _text.Append(chunk);
                ChunkCount++;
                ChunkReceived?.Invoke(chunk);
            }
            return chunk;
        }

        public void Dispose() => (_inner as IDisposable)?.Dispose();
    }
}
