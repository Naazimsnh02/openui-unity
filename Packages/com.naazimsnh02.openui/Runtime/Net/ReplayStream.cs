using System;
using System.Threading;
using System.Threading.Tasks;
using OpenUI.Lang;

namespace OpenUI.Net
{
    /// <summary>
    /// Plays a recorded OpenUI Lang answer as a stream of chunks, so samples run with no API key
    /// and demos are deterministic. Chunk sizes vary with a seeded jitter, like a real network.
    /// For <c>.sse.jsonl</c> recordings with real timing, use <see cref="SseRecordingStream"/>, or
    /// <see cref="FromContent"/> to pick by content.
    /// </summary>
    public sealed class ReplayStream : IChunkSource
    {
        private readonly string _text;
        private readonly int _charsPerChunk;
        private readonly int _delayMs;
        private readonly int _seed;
        private Random _random;
        private int _position;

        public ReplayStream(string text, int charsPerChunk = 12, int delayMs = 30, int seed = 1)
        {
            _text = text ?? throw new ArgumentNullException(nameof(text));
            if (charsPerChunk < 1) throw new ArgumentOutOfRangeException(nameof(charsPerChunk));
            _charsPerChunk = charsPerChunk;
            _delayMs = Math.Max(0, delayMs);
            _seed = seed;
            _random = new Random(seed);
        }

        /// <summary>The full answer being replayed.</summary>
        public string Text => _text;

        /// <summary>Multiplies playback speed (2 = twice as fast). 0 or less, or infinity, plays with no delay.</summary>
        public float Speed { get; set; } = 1f;

        public bool IsFinished => _position >= _text.Length;

        /// <summary>Rewinds to the start; the same chunks are produced again.</summary>
        public void Reset()
        {
            _position = 0;
            _random = new Random(_seed);
        }

        public async Task<string> NextAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (_position >= _text.Length) return null;
            int delay = ScaledDelay(_delayMs, Speed);
            if (delay > 0) await Task.Delay(delay, ct);

            var jitter = _random.Next(-_charsPerChunk / 2, _charsPerChunk / 2 + 1);
            var size = Math.Max(1, Math.Min(_charsPerChunk + jitter, _text.Length - _position));
            // Never split a UTF-16 surrogate pair across chunks.
            if (_position + size < _text.Length && char.IsHighSurrogate(_text[_position + size - 1])) size++;

            var chunk = _text.Substring(_position, size);
            _position += size;
            return chunk;
        }

        internal static int ScaledDelay(double ms, float speed)
        {
            if (ms <= 0 || speed <= 0 || float.IsInfinity(speed) || float.IsNaN(speed)) return 0;
            return (int)Math.Round(ms / speed);
        }

        /// <summary>
        /// Picks the replay source by content: a <c>.sse.jsonl</c> recording (lines of
        /// <c>{"t":..,"text":..}</c>) plays with its real timing, anything else is treated as a
        /// plain OpenUI Lang answer and chunked.
        /// </summary>
        public static IChunkSource FromContent(string content, float speed = 1f, int seed = 1)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            if (SseRecordingStream.LooksLikeRecording(content)) return new SseRecordingStream(content, speed);
            return new ReplayStream(content, seed: seed) { Speed = speed };
        }
    }
}
