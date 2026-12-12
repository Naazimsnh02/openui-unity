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
    /// <summary>One recorded chunk: milliseconds since the request started, and the text delta.</summary>
    public readonly struct RecordedChunk
    {
        public RecordedChunk(long timeMs, string text)
        {
            TimeMs = timeMs;
            Text = text;
        }

        public long TimeMs { get; }
        public string Text { get; }

        /// <summary>One <c>.sse.jsonl</c> line (no newline).</summary>
        public string ToJsonLine() => "{\"t\":" + TimeMs.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                      + ",\"text\":" + NetJson.Quote(Text ?? string.Empty) + "}";
    }

    /// <summary>
    /// Replays a <c>.sse.jsonl</c> recording made by <see cref="StreamRecorder"/>: one JSON object
    /// per line, <c>{"t": ms_since_start, "text": "delta"}</c>. Chunks come out exactly as recorded,
    /// at their recorded times divided by <see cref="Speed"/>.
    /// </summary>
    public sealed class SseRecordingStream : IChunkSource
    {
        private readonly List<RecordedChunk> _chunks;
        private readonly Stopwatch _clock = new Stopwatch();
        private int _index;

        public SseRecordingStream(string jsonl, float speed = 1f)
        {
            _chunks = Parse(jsonl);
            Speed = speed;
        }

        public SseRecordingStream(IEnumerable<RecordedChunk> chunks, float speed = 1f)
        {
            _chunks = new List<RecordedChunk>(chunks ?? throw new ArgumentNullException(nameof(chunks)));
            Speed = speed;
        }

        public static SseRecordingStream FromFile(string path, float speed = 1f) => new SseRecordingStream(File.ReadAllText(path, Encoding.UTF8), speed);

        /// <summary>Playback speed multiplier. 0 or less, or infinity, plays instantly.</summary>
        public float Speed { get; set; }

        public IReadOnlyList<RecordedChunk> Chunks => _chunks;

        /// <summary>Recorded duration in milliseconds.</summary>
        public long DurationMs => _chunks.Count == 0 ? 0 : _chunks[_chunks.Count - 1].TimeMs;

        /// <summary>The whole answer.</summary>
        public string FullText
        {
            get
            {
                var sb = new StringBuilder();
                foreach (var c in _chunks) sb.Append(c.Text);
                return sb.ToString();
            }
        }

        public void Reset()
        {
            _index = 0;
            _clock.Reset();
        }

        public async Task<string> NextAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (_index >= _chunks.Count) return null;
            if (!_clock.IsRunning) _clock.Start();

            var chunk = _chunks[_index];
            int wait = ReplayStream.ScaledDelay(chunk.TimeMs, Speed) - (int)_clock.ElapsedMilliseconds;
            if (wait > 0) await Task.Delay(wait, ct);

            _index++;
            return chunk.Text;
        }

        /// <summary>True when the first non-blank line is a JSON object with a "text" field.</summary>
        public static bool LooksLikeRecording(string content)
        {
            if (string.IsNullOrEmpty(content)) return false;
            using (var reader = new StringReader(content))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    return line[0] == '{' && NetJson.TryParse(line, out var json) && NetJson.Get(json, "text") is string;
                }
            }
            return false;
        }

        public static List<RecordedChunk> Parse(string jsonl)
        {
            if (jsonl == null) throw new ArgumentNullException(nameof(jsonl));
            var result = new List<RecordedChunk>();
            int lineNo = 0;
            using (var reader = new StringReader(jsonl))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    lineNo++;
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    object json;
                    try { json = NetJson.Parse(line); }
                    catch (FormatException e) { throw new FormatException($"Recording line {lineNo}: {e.Message}", e); }
                    if (!(NetJson.Get(json, "text") is string text)) continue; // metadata lines are skipped
                    result.Add(new RecordedChunk(NetJson.GetLong(json, "t") ?? 0, text));
                }
            }
            return result;
        }
    }
}
