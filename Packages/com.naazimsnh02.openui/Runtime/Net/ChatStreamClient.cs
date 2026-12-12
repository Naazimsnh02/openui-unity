using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenUI.Lang;
using UnityEngine.Networking;

namespace OpenUI.Net
{
    /// <summary>A failed streaming request. Messages never contain the API key.</summary>
    public sealed class ChatStreamException : Exception
    {
        public ChatStreamException(string message, long statusCode = 0, string errorType = null, bool isRefusal = false)
            : base(message)
        {
            StatusCode = statusCode;
            ErrorType = errorType;
            IsRefusal = isRefusal;
        }

        /// <summary>HTTP status of a rejected request, or 0 for transport errors and error events inside a stream (see <see cref="ErrorType"/>).</summary>
        public long StatusCode { get; }

        /// <summary>Provider error type (e.g. "overloaded_error", "authentication_error"), or "refusal".</summary>
        public string ErrorType { get; }

        public bool IsRefusal { get; }
    }

    /// <summary>
    /// Streams a chat completion over UnityWebRequest and yields the answer text as chunks.
    /// The request starts on the first <see cref="NextAsync"/>. Call from the main thread.
    /// Cancelling the token aborts the request.
    /// </summary>
    public sealed class ChatStreamClient : IChunkSource, IChunkSourceStatus, IDisposable
    {
        private readonly string _apiKey;
        private readonly string _body;
        private readonly DeltaExtractor _extractor;
        private UnityWebRequest _request;
        private SseDownloadHandler _handler;
        private TaskCompletionSource<bool> _signal;
        private bool _requestDone;
        private bool _finished;
        private CancellationTokenRegistration _abortRegistration;
        private long _lastActivity;

        public ChatStreamClient(ProviderPreset preset, string systemPrompt, IReadOnlyList<ChatMessage> messages,
            ChatRequestOptions options = null, string apiKey = null)
        {
            Preset = preset ?? throw new ArgumentNullException(nameof(preset));
            Options = options ?? new ChatRequestOptions();
            _apiKey = string.IsNullOrEmpty(apiKey) && preset.Auth != AuthStyle.None ? OpenUISecrets.Resolve(preset.ApiKeyVariable) : apiKey;
            if (string.IsNullOrEmpty(_apiKey) && preset.Auth != AuthStyle.None && !preset.KeyOptional)
                throw new ChatStreamException(
                    $"{preset.Name}: no API key. Set the {preset.ApiKeyVariable} environment variable or add it to UserSettings/{OpenUISecrets.UserSettingsFileName}.");
            _body = ChatRequestBuilder.BuildBody(preset, systemPrompt, messages, Options);
            _extractor = new DeltaExtractor(preset.Format);
        }

        public static ChatStreamClient Anthropic(string systemPrompt, IReadOnlyList<ChatMessage> messages,
            ChatRequestOptions options = null, string apiKey = null)
            => new ChatStreamClient(ProviderPreset.Anthropic(), systemPrompt, messages, options, apiKey);

        public static ChatStreamClient Gateway(string model, string systemPrompt, IReadOnlyList<ChatMessage> messages, string apiKey = null)
            => new ChatStreamClient(ProviderPreset.OpenUIGateway(), systemPrompt, messages, new ChatRequestOptions { Model = model }, apiKey);

        public ProviderPreset Preset { get; }
        public ChatRequestOptions Options { get; }

        /// <summary>Token usage so far (complete after the stream ends).</summary>
        public StreamUsage Usage => _extractor.Usage;

        public string StopReason => _extractor.StopReason;
        public bool IsRefusal => _extractor.IsRefusal;
        public string RefusalCategory => _extractor.RefusalCategory;

        /// <summary>The model that served the answer, as reported by the provider.</summary>
        public string ServedModel => _extractor.Model;

        /// <summary>Anthropic server-side fallback boundaries in this answer.</summary>
        public int FallbackCount => _extractor.FallbackCount;

        /// <summary>HTTP status once headers arrived, else 0.</summary>
        public long StatusCode => _request?.responseCode ?? 0;

        /// <summary>Optional: receives the raw decoded SSE text (no headers, so never the key). Set before the first NextAsync.</summary>
        public System.IO.TextWriter RawSseCapture { get; set; }

        /// <summary>The JSON body that is sent (contains no key).</summary>
        public string RequestBody => _body;

        public async Task<string> NextAsync(CancellationToken ct)
        {
            if (_finished) return null;
            ct.ThrowIfCancellationRequested();
            if (_request == null) Start(ct);

            while (true)
            {
                // Disposed while waiting: the stream is over.
                if (_request == null) return null;

                // Arm the signal before draining so a packet that lands in between is not missed.
                var signal = _signal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

                if (!IsSuccessStatus())
                {
                    if (_requestDone) Fail();
                }
                else
                {
                    var text = Drain();
                    if (text != null) return text;
                    if (_extractor.HasError) Fail();
                    if (_extractor.IsDone || _requestDone)
                    {
                        if (_requestDone && _request.result != UnityWebRequest.Result.Success && !_extractor.IsDone) Fail();
                        Finish();
                        if (_extractor.IsRefusal && Options.ThrowOnRefusal)
                            throw new ChatStreamException(
                                $"{Preset.Name}: the model declined this request (refusal{(RefusalCategory != null ? ", category " + RefusalCategory : string.Empty)}).",
                                errorType: "refusal", isRefusal: true);
                        return null;
                    }
                }

                using (ct.Register(() => signal.TrySetCanceled()))
                {
                    try { await WaitForData(signal.Task); }
                    catch (TaskCanceledException) { }
                }
                if (ct.IsCancellationRequested)
                {
                    Abort();
                    ct.ThrowIfCancellationRequested();
                }
                if (_request != null && !_requestDone && IdleSecondsLeft() <= 0)
                {
                    Abort();
                    Finish();
                    throw new ChatStreamException(
                        $"{Preset.Name}: no data for {Options.IdleTimeoutSeconds} s (idle timeout); the request was aborted.",
                        errorType: IdleTimeoutErrorType);
                }
            }
        }

        /// <summary><see cref="ChatStreamException.ErrorType"/> of a request aborted by <see cref="ChatRequestOptions.IdleTimeoutSeconds"/>.</summary>
        public const string IdleTimeoutErrorType = "idle_timeout";

        private bool IdleTimeoutEnabled
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return false;
#else
                return Options.IdleTimeoutSeconds > 0;
#endif
            }
        }

        private double IdleSecondsLeft()
        {
            if (!IdleTimeoutEnabled) return double.PositiveInfinity;
            double idle = (System.Diagnostics.Stopwatch.GetTimestamp() - _lastActivity) / (double)System.Diagnostics.Stopwatch.Frequency;
            return Options.IdleTimeoutSeconds - idle;
        }

        /// <summary>Waits for the next packet, or until the idle timeout would expire.</summary>
        private async Task WaitForData(Task signal)
        {
            double left = IdleSecondsLeft();
            if (double.IsPositiveInfinity(left))
            {
                await signal;
                return;
            }
            if (left <= 0) return;
            using (var delayCts = new CancellationTokenSource())
            {
                var first = await Task.WhenAny(signal, Task.Delay(TimeSpan.FromSeconds(left) + TimeSpan.FromMilliseconds(10), delayCts.Token));
                delayCts.Cancel();
                if (first == signal) await signal; // rethrows a cancellation
            }
        }

        private void Start(CancellationToken ct)
        {
            _lastActivity = System.Diagnostics.Stopwatch.GetTimestamp();
            _handler = new SseDownloadHandler();
            _handler.Stream.DataReceived += Signal;
            if (RawSseCapture != null) _handler.Stream.TextTap = RawSseCapture.Write;

            _request = new UnityWebRequest(Preset.Endpoint, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(_body)) { contentType = "application/json" },
                downloadHandler = _handler,
                disposeDownloadHandlerOnDispose = true,
                disposeUploadHandlerOnDispose = true,
                timeout = Math.Max(0, Options.TimeoutSeconds),
            };
            _request.SetRequestHeader("Accept", "text/event-stream");
            foreach (var h in Preset.Headers) _request.SetRequestHeader(h.Key, h.Value);
            if (!string.IsNullOrEmpty(_apiKey))
            {
                if (Preset.Auth == AuthStyle.XApiKey) _request.SetRequestHeader("x-api-key", _apiKey);
                else if (Preset.Auth == AuthStyle.Bearer) _request.SetRequestHeader("Authorization", "Bearer " + _apiKey);
            }

            var op = _request.SendWebRequest();
            op.completed += _ =>
            {
                _requestDone = true;
                _handler?.Stream.Complete();
                Signal();
            };
            // Cancellation may come from any thread; UnityWebRequest must be aborted on the main thread.
            var mainThread = SynchronizationContext.Current;
            _abortRegistration = ct.Register(() =>
            {
                if (mainThread != null) mainThread.Post(_ => Abort(), null);
                else Abort();
            });
        }

        private void Signal()
        {
            _lastActivity = System.Diagnostics.Stopwatch.GetTimestamp();
            _signal?.TrySetResult(true);
        }

        private bool IsSuccessStatus()
        {
            long code = _request.responseCode;
            return code == 0 || (code >= 200 && code < 300);
        }

        /// <summary>Returns concatenated text from all queued events, or null when there is none yet.</summary>
        private string Drain()
        {
            StringBuilder sb = null;
            while (_handler.Stream.TryDequeue(out var ev))
            {
                var text = _extractor.Process(ev);
                if (text != null) (sb ??= new StringBuilder()).Append(text);
            }
            return sb?.ToString();
        }

        private void Fail()
        {
            long code = _request.responseCode;
            string message, type = _extractor.ErrorType;
            if (_extractor.HasError)
            {
                // An error event inside the stream: the response headers said 200, but that is not the
                // status of this failure. Report 0 and let ErrorType (e.g. "overloaded_error") describe it.
                code = 0;
                message = $"{Preset.Name} stream error ({_extractor.ErrorType}): {_extractor.ErrorMessage}";
            }
            else if (_request.result == UnityWebRequest.Result.ProtocolError && code >= 300)
            {
                var raw = _handler.Stream.RawText;
                string detail = raw;
                if (NetJson.TryParse(raw, out var json))
                {
                    detail = NetJson.GetString(json, "error", "message") ?? NetJson.GetString(json, "message") ?? raw;
                    type = NetJson.GetString(json, "error", "type") ?? NetJson.GetString(json, "error", "code") ?? NetJson.GetString(json, "type");
                }
                if (detail != null && detail.Length > 2000) detail = detail.Substring(0, 2000) + "…";
                message = $"{Preset.Name} returned HTTP {code}{(type != null ? " (" + type + ")" : string.Empty)}: {detail}";
            }
            else
            {
                // A transport failure (e.g. the connection dropped after the 200 headers): the response code
                // is not the status of this failure, so report 0 as documented on StatusCode.
                code = 0;
                message = $"{Preset.Name} request failed: {_request.error ?? "connection closed before the answer finished"}";
            }
            Finish();
            throw new ChatStreamException(Scrub(message), code, type);
        }

        private string Scrub(string message)
        {
            if (string.IsNullOrEmpty(_apiKey) || string.IsNullOrEmpty(message)) return message;
            return message.Replace(_apiKey, "***");
        }

        private void Abort()
        {
            if (_request != null && !_requestDone)
            {
                try { _request.Abort(); } catch (Exception) { /* already disposed */ }
            }
        }

        private void Finish()
        {
            _finished = true;
            _abortRegistration.Dispose();
        }

        public void Dispose()
        {
            _finished = true;
            _abortRegistration.Dispose();
            if (_handler != null) _handler.Stream.DataReceived -= Signal;
            Abort();
            _request?.Dispose();
            _request = null;
            // Wake a pending NextAsync; it sees the request gone and ends the stream.
            _signal?.TrySetCanceled();
        }
    }
}
