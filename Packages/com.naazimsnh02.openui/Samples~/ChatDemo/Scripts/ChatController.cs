using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using OpenUI.Components;
using OpenUI.Lang;
using OpenUI.Net;
using OpenUI.UIToolkit;

namespace OpenUI.Samples.ChatDemo
{
    /// <summary>
    /// The chat logic: conversation history, one streaming answer at a time, and the actions that
    /// answers raise. Button clicks and form submits (<c>continue_conversation</c>) become the next
    /// user turn in the reference format of spec prompt.md 6.3; <c>open_url</c> opens the browser.
    /// </summary>
    public sealed class ChatController : IDisposable
    {
        private readonly ChatDemoView _view;
        private readonly List<ChatTurn> _turns = new List<ChatTurn>();
        private CancellationTokenSource _cts;
        private IChatBackend _backend;
        private bool _disposed;
        // Bumped by NewChat: an answer that settles after the conversation was cleared must not
        // write its turns into the new one.
        private int _conversation;

        public ChatController(ChatDemoView view, IChatBackend backend, Library library = null, ComponentRegistry components = null)
        {
            _view = view ?? throw new ArgumentNullException(nameof(view));
            Library = library ?? StandardLibrary.Create();
            Components = components ?? StandardLibrary.CreateRegistry(Library);
            Backend = backend ?? throw new ArgumentNullException(nameof(backend));

            _view.SendRequested += OnSendRequested;
            _view.StopRequested += Stop;
            _view.NewChatRequested += NewChat;
            _view.ThemeToggleRequested += ToggleTheme;
            _view.SetSuggestions(ChatSuggestion.Defaults);
        }

        public Library Library { get; }
        public ComponentRegistry Components { get; }

        public IChatBackend Backend
        {
            get => _backend;
            set
            {
                _backend = value ?? throw new ArgumentNullException(nameof(value));
                _view.SetProvider(value, ProviderHint?.Invoke(value));
            }
        }

        /// <summary>Optional text for the provider pill tooltip and the offline note.</summary>
        public Func<IChatBackend, string> ProviderHint { get; set; }

        /// <summary>Speed of the offline replay that a failed live answer offers to switch to (1 = recorded timing).</summary>
        public float ReplaySpeed { get; set; } = 1f;

        /// <summary>Opens <c>@OpenUrl</c> targets; defaults to <c>Application.OpenURL</c>.</summary>
        public Action<string> OpenUrl { get; set; } = UnityEngine.Application.OpenURL;

        /// <summary>Called when a custom action (not continue_conversation or open_url) fires.</summary>
        public event Action<ActionEvent> CustomAction;

        /// <summary>Raised when an answer finished (or failed); argument is the answer view.</summary>
        public event Action<AssistantMessageView> AnswerFinished;

        public IReadOnlyList<ChatTurn> Turns => _turns;
        public bool IsBusy => _cts != null;

        /// <summary>The messages sent to the model: user and assistant turns, markers stripped.</summary>
        public List<ChatMessage> BuildHistory()
        {
            var history = new List<ChatMessage>();
            foreach (var t in _turns)
            {
                if (t.Excluded) continue;
                history.Add(new ChatMessage(t.Role == ChatRole.User ? "user" : "assistant", t.ModelText));
            }
            return history;
        }

        public Task Send(string text)
        {
            text = text?.Trim();
            if (string.IsNullOrEmpty(text)) return Task.CompletedTask;
            return SendTurn(ChatTurn.User(text));
        }

        /// <summary>Handles an action raised by any answer in the conversation.</summary>
        public void HandleAction(ActionEvent e)
        {
            if (e == null || _disposed) return;
            switch (e.Type)
            {
                case BuiltinActionType.ContinueConversation:
                    _ = SendTurn(ChatTurn.FromActionEvent(e));
                    break;
                case BuiltinActionType.OpenUrl:
                    if (e.Params != null && e.Params.TryGetValue("url", out var url) && url is string s && IsSafeUrl(s))
                        OpenUrl?.Invoke(s);
                    break;
                default:
                    CustomAction?.Invoke(e);
                    break;
            }
        }

        public void Stop() => _cts?.Cancel();

        public void NewChat()
        {
            Stop();
            _conversation++;
            _turns.Clear();
            _view.ClearMessages();
        }

        public void ToggleTheme() =>
            _view.Theme = _view.Theme == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;

        private void OnSendRequested(string text) => _ = Send(text);

        private async Task SendTurn(ChatTurn user)
        {
            if (_disposed) return;
            if (IsBusy) Stop();
            // Let the cancelled answer settle (its finally block clears _cts) before starting the next.
            while (IsBusy) await Task.Yield();
            if (_disposed) return;

            int conversation = _conversation;
            _turns.Add(user);
            _view.AddUserMessage(user);
            var history = BuildHistory();

            var message = _view.AddAssistantMessage();
            var answer = message.Answer;
            answer.Library = Library;
            answer.Components = Components;
            answer.ActionTriggered += HandleAction;

            var cts = new CancellationTokenSource();
            _cts = cts;
            _view.SetBusy(true);
            var clock = Stopwatch.StartNew();
            bool live = Backend.IsLive;
            RecordingChunkSource source = null;
            bool completed = false, failed = false;
            try
            {
                var plan = Backend.CreateStream(history);
                message.SetBanner(plan.Note);
                source = new RecordingChunkSource(plan.Source);
                source.ChunkReceived += _ =>
                {
                    if (source.ChunkCount == 1) message.SetWaiting(false);
                    message.SetStatus("Streaming  ·  " + source.Length.ToString("N0", CultureInfo.InvariantCulture) + " chars  ·  " + Seconds(clock), "streaming");
                    message.SetSource(source.Text);
                };
                message.SetStatus(live ? "Waiting for " + Backend.Detail + "…" : "Starting replay…", "streaming");

                await answer.Play(source, cts.Token);

                if (cts.IsCancellationRequested)
                    message.SetStatus("Stopped after " + Seconds(clock) + "  ·  " + source.Length.ToString("N0", CultureInfo.InvariantCulture) + " chars", "warning");
                else
                {
                    completed = true;
                    int issues = 0;
                    foreach (var err in answer.Errors) if (!err.IsWarning) issues++;
                    message.SetStatus(FinishedStatus(source, clock, live) + (issues > 0 ? "  ·  " + issues + " render issue(s)" : string.Empty),
                        issues > 0 ? "warning" : null);
                }
            }
            catch (ChatStreamException e)
            {
                failed = true;
                var (title, detail) = Describe(e);
                message.SetStatus("Failed after " + Seconds(clock), "error");
                message.ShowError(title, detail, live ? "Use offline replay" : null, live ? SwitchToReplay : (Action)null);
            }
            catch (Exception e)
            {
                failed = true;
                message.SetStatus("Failed after " + Seconds(clock), "error");
                message.ShowError("The answer could not be streamed", e.Message);
            }
            finally
            {
                message.SetWaiting(false);
                var text = source?.Text ?? string.Empty;
                bool refused = source?.IsRefusal ?? false;
                // New Chat while this answer streamed: the turns belong to a conversation that is gone.
                if (conversation == _conversation)
                {
                    // A failed answer is dropped from the history (the model never finished it), and so is
                    // its question, to keep the history alternating user / assistant. A stopped one is kept.
                    if (text.Length > 0 && !refused && !failed) _turns.Add(ChatTurn.Assistant(text, completed));
                    else user.Excluded = true;
                }
                message.SetSource(text);
                if (_cts == cts) _cts = null;
                cts.Dispose();
                _view.SetBusy(false);
                AnswerFinished?.Invoke(message);
            }
        }

        private void SwitchToReplay() => Backend = new ReplayBackend(ReplaySpeed);

        private static string FinishedStatus(RecordingChunkSource source, Stopwatch clock, bool live)
        {
            var status = "Rendered in " + Seconds(clock) + "  ·  " + source.Length.ToString("N0", CultureInfo.InvariantCulture)
                         + " chars in " + source.ChunkCount + " chunks  ·  " + (live ? "live" : "replay");
            if (source.StopReason == "max_tokens") status += "  ·  truncated at max_tokens";
            return status;
        }

        private static string Seconds(Stopwatch clock) =>
            (clock.ElapsedMilliseconds / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s";

        /// <summary>A friendly title and detail for a failed request. Messages never contain the key.</summary>
        public static (string Title, string Detail) Describe(ChatStreamException e)
        {
            if (e.IsRefusal)
                return ("Claude declined this request", "The model returned a refusal, so the partial answer was removed. Try rephrasing the question.");
            // An error event inside a 200 stream has no HTTP status of its own (StatusCode 0): use its type.
            string status = e.StatusCode > 0 ? " (HTTP " + e.StatusCode + ")" : string.Empty;
            switch (e.ErrorType)
            {
                case "overloaded_error":
                    return ("Anthropic is overloaded" + status, "The service is busy. Try again in a few seconds.");
                case "rate_limit_error":
                    return ("Rate limited" + status, "Too many requests for this key right now. Wait a moment and send again.");
                case "authentication_error":
                    return ("The API key was rejected" + status, KeyHelp);
                case "permission_error":
                    return ("This key cannot use the model" + status, e.Message);
                case "invalid_request_error":
                    return ("The request was rejected" + status, e.Message);
                case ChatStreamClient.IdleTimeoutErrorType:
                    return ("The answer stopped arriving", "No data came from the model for a while, so the request was stopped. Send again.");
                case "api_error":
                    return ("Anthropic had an internal error" + status, "The answer was interrupted on the server side. Send again.");
            }
            switch (e.StatusCode)
            {
                case 401:
                    return ("The API key was rejected (HTTP 401)", KeyHelp);
                case 403:
                    return ("This key cannot use the model (HTTP 403)", e.Message);
                case 429:
                    return ("Rate limited (HTTP 429)", "Too many requests for this key right now. Wait a moment and send again.");
                case 529:
                case 503:
                    return ("Anthropic is overloaded (HTTP " + e.StatusCode + ")", "The service is busy. Try again in a few seconds.");
                case 0:
                    if (e.Message.IndexOf("no API key", StringComparison.OrdinalIgnoreCase) >= 0)
                        return ("No API key", e.Message);
                    if (e.ErrorType != null)
                        return ("The answer stream failed (" + e.ErrorType + ")", e.Message);
                    return ("Network error", e.Message);
                default:
                    return ("The request failed (HTTP " + e.StatusCode + ")", e.Message);
            }
        }

        private const string KeyHelp =
            "Check " + AnthropicBackend.KeyVariable + " (environment variable, UserSettings/OpenUISecrets.json, or .env in the Editor), or continue with offline replay.";

        private static bool IsSafeUrl(string url) =>
            url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
            _view.SendRequested -= OnSendRequested;
            _view.StopRequested -= Stop;
            _view.NewChatRequested -= NewChat;
            _view.ThemeToggleRequested -= ToggleTheme;
            foreach (var a in _view.Answers)
            {
                a.Answer.ActionTriggered -= HandleAction;
                a.Answer.Dispose();
            }
        }
    }
}
