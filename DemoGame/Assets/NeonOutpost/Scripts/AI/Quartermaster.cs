using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.Net;
using OpenUI.UIToolkit;
using UnityEngine;

namespace NeonOutpost
{
    /// <summary>
    /// The AI quartermaster: one <see cref="OpenUISession"/> shared by two views, the HUD panel and the
    /// holo-terminal, so a single stream (and its state, forms, queries and actions) renders in both places.
    /// Answers come live from the Anthropic preset through <see cref="ChatStreamClient"/> when a key is set,
    /// otherwise from real recordings replayed on the game clock. Game tools are registered on the session.
    /// </summary>
    public sealed class Quartermaster : IDisposable
    {
        public const string KeyVariable = "ANTHROPIC_API_KEY";

        private readonly OpenUIView _primary;
        private readonly OpenUIView _mirror;
        private readonly List<ChatMessage> _history = new List<ChatMessage>();
        private readonly Dictionary<string, RecordedAnswer> _recordings = new Dictionary<string, RecordedAnswer>();
        private TimedChunkPump _pump;
        private CancellationTokenSource _live;
        private double _startTime;
        private double _now;
        private int _chars;
        private string _model;

        public Quartermaster(OpenUIView hud, OpenUIView terminal, ISessionScheduler scheduler, bool preferLive)
        {
            _primary = hud ?? throw new ArgumentNullException(nameof(hud));
            _mirror = terminal;
            Library = StandardLibrary.Create();
            Session = new OpenUISession(Library, new SessionOptions { Scheduler = scheduler });
            _primary.UseSession(new OpenUISessionAdapter(Session), owned: true);
            _mirror?.UseSession(new OpenUISessionAdapter(Session), owned: false);
            _primary.ActionTriggered += e => ActionTriggered?.Invoke(e);
            IsLive = preferLive && !string.IsNullOrEmpty(OpenUISecrets.Resolve(KeyVariable));
        }

        public Library Library { get; }

        /// <summary>Replay speed of recorded answers (1 = the recorded timing).</summary>
        public float ReplaySpeed { get; set; } = 1f;

        /// <summary>The session both views render.</summary>
        public OpenUISession Session { get; }

        /// <summary>True when answers come from the live model (a key is configured and live mode was asked for).</summary>
        public bool IsLive { get; }

        public QuartermasterRequest Current { get; private set; }
        public bool IsStreaming { get; private set; }
        public int StreamedChars => _chars;
        public double StreamSeconds => (IsStreaming ? _now : _endTime) - _startTime;
        public string ModelLabel => _model ?? (IsLive ? ProviderPreset.Anthropic().DefaultModel : "claude-opus-5-5");
        private double _endTime;

        public event Action<QuartermasterRequest> Started;
        public event Action<QuartermasterRequest> Completed;
        public event Action<string> Failed;
        public event Action<ActionEvent> ActionTriggered;

        /// <summary>Registers a game tool that <c>Query()</c> and <c>Mutation()</c> can call.</summary>
        public void RegisterTool(string name, Func<OuiObject, object> tool) =>
            Session.RegisterTool(name, args => Task.FromResult(tool(args)));

        /// <summary>Asks a scripted request: its recording offline, the model live.</summary>
        public void Ask(QuartermasterRequest request, double now)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (IsLive)
            {
                StartLive(request, request.Prompt, now);
                return;
            }
            var answer = Recording(request.Slug);
            if (answer == null)
            {
                Begin(request, now);
                _pump = new TimedChunkPump(LocalChunks(MissingProgram(request.Slug)), now);
                return;
            }
            Begin(request, now);
            _model = answer.Model;
            _pump = new TimedChunkPump(answer.Chunks, now, ReplaySpeed);
        }

        /// <summary>Asks free text typed by the player: live when possible, else the closest recording.</summary>
        public void AskText(string text, double now)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            text = text.Trim();
            if (IsLive)
            {
                StartLive(new QuartermasterRequest("live", "Live", text, false), text, now);
                return;
            }
            var match = QuartermasterRequest.Match(text);
            if (match != null)
            {
                Ask(match, now);
                return;
            }
            Begin(new QuartermasterRequest("offline", "Offline", text, false), now);
            _pump = new TimedChunkPump(LocalChunks(OfflineHelpProgram), now);
        }

        /// <summary>Feeds due chunks to the HUD view (the terminal follows through the shared session).</summary>
        public void Update(double now)
        {
            _now = now;
            if (_pump == null) return;
            _chars += _pump.Pump(now, chunk => _primary.AppendChunk(chunk));
            if (!_pump.Finished) return;
            _pump = null;
            _primary.Complete();
            Finish(_primary.Session?.Text ?? string.Empty);
        }

        private void Begin(QuartermasterRequest request, double now)
        {
            Cancel();
            Current = request;
            _primary.ClearAnswer();
            _chars = 0;
            _startTime = now;
            _now = now;
            _model = null;
            IsStreaming = true;
            Started?.Invoke(request);
        }

        private void Finish(string answer)
        {
            IsStreaming = false;
            _endTime = _now;
            if (Current != null)
            {
                _history.Add(ChatMessage.User(Current.Prompt));
                _history.Add(ChatMessage.Assistant(answer));
            }
            Completed?.Invoke(Current);
        }

        private async void StartLive(QuartermasterRequest request, string prompt, double now)
        {
            Begin(request, now);
            var messages = new List<ChatMessage>(_history) { ChatMessage.User(prompt) };
            var client = ChatStreamClient.Anthropic(QuartermasterPrompt.SystemPrompt(), messages, new ChatRequestOptions
            {
                IdleTimeoutSeconds = 60,
                TimeoutSeconds = 600,
            });
            var cts = _live = new CancellationTokenSource();
            var counter = new CountingSource(client, n => _chars += n);
            try
            {
                await _primary.Play(counter, cts.Token);
                _model = client.ServedModel;
                if (_live == cts) Finish(_primary.Session?.Text ?? string.Empty);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                IsStreaming = false;
                Failed?.Invoke(e is ChatStreamException ce && ce.StatusCode > 0 ? "HTTP " + ce.StatusCode + ": " + ce.Message : e.Message);
            }
        }

        public void Cancel()
        {
            _pump = null;
            _live?.Cancel();
            _live = null;
            IsStreaming = false;
        }

        private RecordedAnswer Recording(string slug)
        {
            if (_recordings.TryGetValue(slug, out var a)) return a;
            a = RecordedAnswer.Load(slug);
            if (a != null) _recordings[slug] = a;
            return a;
        }

        /// <summary>Chunks for a locally built answer, at a steady streaming pace.</summary>
        private static List<RecordedChunk> LocalChunks(string text)
        {
            var chunks = new List<RecordedChunk>();
            for (int i = 0, t = 0; i < text.Length; i += 16, t += 40)
                chunks.Add(new RecordedChunk(t, text.Substring(i, Math.Min(16, text.Length - i))));
            return chunks;
        }

        private const string OfflineHelpProgram =
            "root = Card([head, note, opts])\n" +
            "head = CardHeader(\"Offline replay\", \"No ANTHROPIC_API_KEY found\")\n" +
            "note = Callout(\"info\", \"Recorded answers only\", \"Without a key the quartermaster replays real recorded answers. Set ANTHROPIC_API_KEY in the environment and restart to ask anything live.\")\n" +
            "opts = TagBlock([\"Brief me on the run\", \"Configure the drone loadout\", \"Show live telemetry\", \"Press 4 for the red alert\"])\n";

        private static string MissingProgram(string slug) =>
            "root = Callout(\"warning\", \"Recording missing\", " + Json.Stringify("Resources/" + RecordedAnswer.Folder + slug + ".txt was not found.") + ")\n";

        public void Dispose()
        {
            Cancel();
            _mirror?.Dispose();
            _primary.Dispose();
        }

        /// <summary>Counts streamed characters for the HUD footer while passing chunks through.</summary>
        private sealed class CountingSource : IChunkSource, IChunkSourceStatus, IDisposable
        {
            private readonly IChunkSource _inner;
            private readonly Action<int> _count;

            public CountingSource(IChunkSource inner, Action<int> count)
            {
                _inner = inner;
                _count = count;
            }

            public bool IsRefusal => (_inner as IChunkSourceStatus)?.IsRefusal ?? false;
            public string StopReason => (_inner as IChunkSourceStatus)?.StopReason;

            public async Task<string> NextAsync(CancellationToken ct)
            {
                var chunk = await _inner.NextAsync(ct);
                if (chunk != null) _count(chunk.Length);
                return chunk;
            }

            public void Dispose() => (_inner as IDisposable)?.Dispose();
        }
    }
}
