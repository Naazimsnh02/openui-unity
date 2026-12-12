using System;
using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.Net;
using UnityEngine.UIElements;

namespace NeonOutpost
{
    /// <summary>
    /// Replays recorded chunks on the game clock instead of the wall clock: with
    /// <c>Time.captureFramerate</c> set, a captured video shows exactly the recorded token timing however
    /// long each frame takes to render and save. Leading latency (time to first token) is capped.
    /// </summary>
    public sealed class TimedChunkPump
    {
        private readonly IReadOnlyList<RecordedChunk> _chunks;
        private readonly double _start;
        private readonly double _offsetMs;
        private readonly double _speed;
        private int _index;

        /// <param name="speed">Playback speed: 1 is the recorded timing; 2 halves every gap (chunks are unchanged).</param>
        public TimedChunkPump(IReadOnlyList<RecordedChunk> chunks, double startSeconds, double speed = 1.0, double maxLeadMs = 450)
        {
            _chunks = chunks ?? throw new ArgumentNullException(nameof(chunks));
            _start = startSeconds;
            _speed = speed > 0 ? speed : 1.0;
            _offsetMs = chunks.Count > 0 ? Math.Max(0, chunks[0].TimeMs - maxLeadMs) : 0;
        }

        public bool Finished => _index >= _chunks.Count;

        /// <summary>Recorded duration after the latency cap, in seconds.</summary>
        public double DurationSeconds => _chunks.Count == 0 ? 0 : (_chunks[_chunks.Count - 1].TimeMs - _offsetMs) / 1000.0 / _speed;

        /// <summary>Emits every chunk due at <paramref name="nowSeconds"/>; returns how many characters went out.</summary>
        public int Pump(double nowSeconds, Action<string> emit)
        {
            double elapsedMs = (nowSeconds - _start) * 1000.0 * _speed;
            int chars = 0;
            while (_index < _chunks.Count && _chunks[_index].TimeMs - _offsetMs <= elapsedMs)
            {
                var text = _chunks[_index++].Text;
                chars += text.Length;
                emit(text);
            }
            return chars;
        }
    }

    /// <summary>
    /// <see cref="ISessionScheduler"/> on the game clock: <c>Query(..., refresh)</c> timers tick from
    /// <see cref="Tick"/> (called once per frame), so polling is deterministic in captured runs too.
    /// </summary>
    public sealed class GameClockScheduler : ISessionScheduler
    {
        private sealed class Timer : IDisposable
        {
            public double Interval;
            public double Next;
            public Action Tick;
            public bool Disposed;
            public void Dispose() => Disposed = true;
        }

        private readonly List<Timer> _timers = new List<Timer>();
        private double _now;

        public IDisposable Every(TimeSpan interval, Action tick)
        {
            if (interval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval));
            var t = new Timer { Interval = interval.TotalSeconds, Next = _now + interval.TotalSeconds, Tick = tick ?? throw new ArgumentNullException(nameof(tick)) };
            _timers.Add(t);
            return t;
        }

        public void Tick(double nowSeconds)
        {
            _now = nowSeconds;
            for (int i = _timers.Count - 1; i >= 0; i--)
            {
                var t = _timers[i];
                if (t.Disposed)
                {
                    _timers.RemoveAt(i);
                    continue;
                }
                if (nowSeconds < t.Next) continue;
                t.Next = nowSeconds + t.Interval;
                t.Tick();
            }
        }
    }

    /// <summary>
    /// Puts UI Toolkit on the game clock as well (scheduled items, USS transitions, chart animations),
    /// through the internal <c>Panel.TimeSinceStartup</c> hook. Used for deterministic capture only; when the
    /// hook is missing in another Unity version the UI simply keeps real time.
    /// </summary>
    public static class UiClock
    {
        public static bool Install(Func<long> milliseconds)
        {
            try
            {
                var panel = typeof(VisualElement).Assembly.GetType("UnityEngine.UIElements.Panel");
                var prop = panel?.GetProperty("TimeSinceStartup", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                if (prop == null) return false;
                _source = milliseconds;
                var method = typeof(UiClock).GetMethod(nameof(Now), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                prop.SetValue(null, Delegate.CreateDelegate(prop.PropertyType, method));
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("NeonOutpost: could not put UI Toolkit on the game clock: " + e.Message);
                return false;
            }
        }

        private static Func<long> _source;
        private static long Now() => _source();
    }
}
