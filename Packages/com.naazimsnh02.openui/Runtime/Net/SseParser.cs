using System;
using System.Collections.Generic;
using System.Text;

namespace OpenUI.Net
{
    /// <summary>One server-sent event.</summary>
    public sealed class SseEvent
    {
        public SseEvent(string eventType, string data, string id)
        {
            Event = eventType;
            Data = data;
            Id = id;
        }

        /// <summary>The <c>event:</c> field, or "message" when the event had none.</summary>
        public string Event { get; }

        /// <summary>All <c>data:</c> lines joined with "\n".</summary>
        public string Data { get; }

        /// <summary>The last <c>id:</c> seen, or null.</summary>
        public string Id { get; }

        public override string ToString() => $"[{Event}] {Data}";
    }

    /// <summary>
    /// Incremental parser for the text/event-stream format (WHATWG HTML, server-sent events).
    /// Feed it decoded text in chunks of any size; lines may be split anywhere, including between
    /// the CR and LF of a CRLF. Handles LF, CR and CRLF line ends, multi-line <c>data:</c>,
    /// <c>event:</c>, <c>id:</c> and comment lines. Pure C#, not thread-safe.
    /// </summary>
    public sealed class SseParser
    {
        private readonly StringBuilder _line = new StringBuilder();
        private readonly StringBuilder _data = new StringBuilder();
        private string _eventType;
        private string _lastId;
        private bool _hasData;
        private bool _skipLf;
        private bool _started;

        /// <summary>Number of comment lines seen (keep-alives such as ": ping").</summary>
        public int CommentCount { get; private set; }

        public void Feed(string chunk, List<SseEvent> output)
        {
            if (string.IsNullOrEmpty(chunk)) return;
            Feed(chunk.ToCharArray(), 0, chunk.Length, output);
        }

        public void Feed(char[] chars, int offset, int count, List<SseEvent> output)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            for (int i = offset; i < offset + count; i++)
            {
                char c = chars[i];
                if (!_started)
                {
                    _started = true;
                    if (c == '\uFEFF') continue; // a leading BOM is not part of the stream
                }
                if (_skipLf)
                {
                    _skipLf = false;
                    if (c == '\n') continue;
                }
                if (c == '\r')
                {
                    ProcessLine(output);
                    _skipLf = true;
                }
                else if (c == '\n')
                {
                    ProcessLine(output);
                }
                else
                {
                    _line.Append(c);
                }
            }
        }

        /// <summary>
        /// Call at end of stream. Dispatches a final event that was not followed by a blank line
        /// (lenient: the spec discards it, but some servers omit the last blank line).
        /// </summary>
        public void Finish(List<SseEvent> output)
        {
            if (_line.Length > 0) ProcessLine(output);
            Dispatch(output);
        }

        private void ProcessLine(List<SseEvent> output)
        {
            if (_line.Length == 0)
            {
                Dispatch(output);
                return;
            }

            var line = _line.ToString();
            _line.Clear();

            if (line[0] == ':')
            {
                CommentCount++;
                return;
            }

            string field, value;
            int colon = line.IndexOf(':');
            if (colon < 0)
            {
                field = line;
                value = string.Empty;
            }
            else
            {
                field = line.Substring(0, colon);
                int start = colon + 1;
                if (start < line.Length && line[start] == ' ') start++;
                value = line.Substring(start);
            }

            switch (field)
            {
                case "data":
                    _data.Append(value).Append('\n');
                    _hasData = true;
                    break;
                case "event":
                    _eventType = value;
                    break;
                case "id":
                    if (value.IndexOf('\0') < 0) _lastId = value;
                    break;
                // "retry" and unknown fields are ignored.
            }
        }

        private void Dispatch(List<SseEvent> output)
        {
            if (_hasData)
            {
                if (_data.Length > 0 && _data[_data.Length - 1] == '\n') _data.Length--;
                output.Add(new SseEvent(string.IsNullOrEmpty(_eventType) ? "message" : _eventType, _data.ToString(), _lastId));
            }
            _data.Clear();
            _hasData = false;
            _eventType = null;
        }
    }

    /// <summary>
    /// Bytes in, events out: a stateful UTF-8 decoder (multi-byte characters may be split across
    /// packets) in front of an <see cref="SseParser"/>. Events go to a thread-safe queue.
    /// Pure C#, so it is testable without UnityWebRequest.
    /// </summary>
    public sealed class SseByteStream
    {
        private const int MaxRawText = 64 * 1024;

        private readonly Decoder _decoder = new UTF8Encoding(false, false).GetDecoder();
        private readonly SseParser _parser = new SseParser();
        private readonly List<SseEvent> _scratch = new List<SseEvent>();
        private readonly System.Collections.Concurrent.ConcurrentQueue<SseEvent> _queue =
            new System.Collections.Concurrent.ConcurrentQueue<SseEvent>();
        private readonly StringBuilder _raw = new StringBuilder();
        private readonly object _lock = new object();
        private char[] _chars = new char[4096];

        /// <summary>Raised after new bytes were processed (on the thread that fed them).</summary>
        public event Action DataReceived;

        public bool IsComplete { get; private set; }

        /// <summary>Total bytes fed.</summary>
        public long ByteCount { get; private set; }

        /// <summary>The first 64 KB of decoded text, for error bodies that are not SSE.</summary>
        public string RawText { get { lock (_lock) return _raw.ToString(); } }

        public SseParser Parser => _parser;

        /// <summary>Optional tap that receives all decoded text as it arrives (for capturing raw fixtures).</summary>
        public Action<string> TextTap;

        public void Feed(byte[] data, int offset, int count)
        {
            if (count <= 0) return;
            lock (_lock)
            {
                ByteCount += count;
                int needed = _decoder.GetCharCount(data, offset, count, false);
                if (needed > _chars.Length) _chars = new char[Math.Max(needed, _chars.Length * 2)];
                int n = _decoder.GetChars(data, offset, count, _chars, 0, false);
                Push(n);
            }
            DataReceived?.Invoke();
        }

        public void Complete()
        {
            lock (_lock)
            {
                if (IsComplete) return;
                int n = _decoder.GetChars(Array.Empty<byte>(), 0, 0, _chars, 0, true);
                Push(n);
                _parser.Finish(_scratch);
                Drain();
                IsComplete = true;
            }
            DataReceived?.Invoke();
        }

        public bool TryDequeue(out SseEvent ev) => _queue.TryDequeue(out ev);

        private void Push(int n)
        {
            if (n <= 0) return;
            TextTap?.Invoke(new string(_chars, 0, n));
            if (_raw.Length < MaxRawText) _raw.Append(_chars, 0, Math.Min(n, MaxRawText - _raw.Length));
            _parser.Feed(_chars, 0, n, _scratch);
            Drain();
        }

        private void Drain()
        {
            foreach (var e in _scratch) _queue.Enqueue(e);
            _scratch.Clear();
        }
    }
}
