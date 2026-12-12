using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenUI.Lang;

namespace OpenUI.Net
{
    /// <summary>
    /// Wraps any <see cref="IChunkSource"/> and records each chunk with its time since the first
    /// <see cref="NextAsync"/>, in the <c>.sse.jsonl</c> format that <see cref="SseRecordingStream"/>
    /// replays. Chunks pass through unchanged.
    /// </summary>
    public sealed class StreamRecorder : IChunkSource, IDisposable
    {
        private readonly IChunkSource _inner;
        private readonly TextWriter _writer;
        private readonly bool _ownsWriter;
        private readonly Func<long> _clock;
        private readonly List<RecordedChunk> _chunks = new List<RecordedChunk>();
        private readonly StringBuilder _text = new StringBuilder();
        private long _startMs = -1;

        /// <param name="writer">Where lines go as they arrive; null keeps them in memory only.</param>
        /// <param name="clock">Milliseconds clock, for tests; defaults to a stopwatch.</param>
        public StreamRecorder(IChunkSource inner, TextWriter writer = null, bool ownsWriter = false, Func<long> clock = null)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _writer = writer;
            _ownsWriter = ownsWriter;
            if (clock == null)
            {
                var sw = Stopwatch.StartNew();
                clock = () => sw.ElapsedMilliseconds;
            }
            _clock = clock;
        }

        /// <summary>Records to a UTF-8 file (no BOM), created or overwritten.</summary>
        public static StreamRecorder ToFile(IChunkSource inner, string path)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var writer = new StreamWriter(path, false, new UTF8Encoding(false)) { NewLine = "\n" };
            return new StreamRecorder(inner, writer, ownsWriter: true);
        }

        public IChunkSource Inner => _inner;
        public IReadOnlyList<RecordedChunk> Chunks => _chunks;

        /// <summary>The full text seen so far.</summary>
        public string Text => _text.ToString();

        public bool IsComplete { get; private set; }

        public async Task<string> NextAsync(CancellationToken ct)
        {
            if (_startMs < 0) _startMs = _clock();
            var chunk = await _inner.NextAsync(ct);
            if (chunk == null)
            {
                if (!IsComplete)
                {
                    IsComplete = true;
                    _writer?.Flush();
                }
                return null;
            }
            var entry = new RecordedChunk(Math.Max(0, _clock() - _startMs), chunk);
            _chunks.Add(entry);
            _text.Append(chunk);
            _writer?.Write(entry.ToJsonLine() + "\n");
            return chunk;
        }

        /// <summary>The recording as <c>.sse.jsonl</c> text.</summary>
        public string ToJsonl()
        {
            var sb = new StringBuilder();
            foreach (var c in _chunks) sb.Append(c.ToJsonLine()).Append('\n');
            return sb.ToString();
        }

        public void Dispose()
        {
            _writer?.Flush();
            if (_ownsWriter) _writer?.Dispose();
            (_inner as IDisposable)?.Dispose();
        }
    }
}
