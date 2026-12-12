using System;
using System.Text;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Smooths bursty network chunks into a steady characters-per-frame feed, so an answer that
    /// arrives in three big packets still builds up evenly (spec section 10 allows pacing).
    /// Off when <see cref="CharsPerFrame"/> is 0: everything buffered is released each frame.
    /// The pace rises with the backlog, so the view never trails the stream by more than
    /// <see cref="MaxLagFrames"/> frames.
    /// </summary>
    public sealed class RevealPacer
    {
        private readonly StringBuilder _buffer = new StringBuilder();
        private int _charsPerFrame;
        private int _maxLagFrames = 45;

        /// <summary>Characters released per frame; 0 turns pacing off.</summary>
        public int CharsPerFrame
        {
            get => _charsPerFrame;
            set => _charsPerFrame = Math.Max(0, value);
        }

        /// <summary>Upper bound on how many frames the backlog may take to drain.</summary>
        public int MaxLagFrames
        {
            get => _maxLagFrames;
            set => _maxLagFrames = Math.Max(1, value);
        }

        public bool Enabled => _charsPerFrame > 0;
        public bool HasPending => _buffer.Length > 0;
        public int Pending => _buffer.Length;

        public void Push(string chunk)
        {
            if (!string.IsNullOrEmpty(chunk)) _buffer.Append(chunk);
        }

        /// <summary>The text to release this frame (everything when pacing is off).</summary>
        public string Take()
        {
            if (_buffer.Length == 0) return string.Empty;
            if (!Enabled) return TakeAll();
            int count = Math.Max(_charsPerFrame, (_buffer.Length + _maxLagFrames - 1) / _maxLagFrames);
            if (count >= _buffer.Length) return TakeAll();
            // Never split a surrogate pair.
            if (char.IsHighSurrogate(_buffer[count - 1])) count++;
            var text = _buffer.ToString(0, count);
            _buffer.Remove(0, count);
            return text;
        }

        public string TakeAll()
        {
            var text = _buffer.ToString();
            _buffer.Clear();
            return text;
        }

        public void Clear() => _buffer.Clear();
    }
}
