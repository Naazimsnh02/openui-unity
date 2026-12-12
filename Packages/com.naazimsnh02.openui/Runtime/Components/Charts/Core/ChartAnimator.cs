using System;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// Tweens a set of float slots from their displayed values to new targets with an ease-out
    /// curve. Retargeting mid-flight starts from what is on screen, so data that changes every
    /// frame while an answer streams still moves smoothly and never jumps. No allocations after
    /// the slot arrays have grown.
    /// </summary>
    public sealed class ChartAnimator
    {
        private float[] _from = new float[8];
        private float[] _to = new float[8];
        private float[] _current = new float[8];
        private int _count;
        private float _elapsed;
        private bool _dirty;

        public ChartAnimator(float duration = 0.5f)
        {
            Duration = duration;
        }

        /// <summary>Seconds per transition.</summary>
        public float Duration { get; set; }

        public int Count => _count;

        public bool IsAnimating { get; private set; }

        /// <summary>The value to draw now.</summary>
        public float this[int index] => index >= 0 && index < _count ? _current[index] : 0f;

        public float Target(int index) => index >= 0 && index < _count ? _to[index] : 0f;

        /// <summary>
        /// Sets the slot count. New slots start (and rest) at <paramref name="initial"/>: give 0 so
        /// bars grow from the baseline, or the target so a value appears in place.
        /// </summary>
        public void SetCount(int count, float initial = 0f)
        {
            if (count < 0) count = 0;
            if (count > _to.Length)
            {
                int size = Math.Max(count, _to.Length * 2);
                Array.Resize(ref _from, size);
                Array.Resize(ref _to, size);
                Array.Resize(ref _current, size);
            }
            for (int i = _count; i < count; i++) _from[i] = _to[i] = _current[i] = initial;
            _count = count;
        }

        /// <summary>Places a slot without animating it. NaN and infinity are ignored.</summary>
        public void Seed(int index, float value)
        {
            if (index < 0 || index >= _count || float.IsNaN(value) || float.IsInfinity(value)) return;
            _from[index] = _to[index] = _current[index] = value;
        }

        /// <summary>Sets a target; takes effect at <see cref="Commit"/>. NaN and infinity are ignored.</summary>
        public void SetTarget(int index, float value)
        {
            if (index < 0 || index >= _count || float.IsNaN(value) || float.IsInfinity(value)) return;
            if (_to[index] == value) return;
            _to[index] = value;
            _dirty = true;
        }

        /// <summary>Starts a transition from the displayed values if any target changed.</summary>
        /// <returns>True when a transition started.</returns>
        public bool Commit(bool animate = true)
        {
            if (!_dirty) return false;
            _dirty = false;
            if (!animate || Duration <= 0)
            {
                Finish();
                return false;
            }
            Array.Copy(_current, _from, _count);
            _elapsed = 0;
            IsAnimating = true;
            return true;
        }

        /// <summary>Advances time. Returns true while still animating.</summary>
        public bool Step(float seconds)
        {
            if (!IsAnimating) return false;
            _elapsed += Math.Max(0, seconds);
            float t = Duration <= 0 ? 1 : Math.Min(1, _elapsed / Duration);
            float e = EaseOutCubic(t);
            for (int i = 0; i < _count; i++) _current[i] = _from[i] + (_to[i] - _from[i]) * e;
            if (t >= 1) Finish();
            return IsAnimating;
        }

        /// <summary>Jumps to the targets.</summary>
        public void Finish()
        {
            Array.Copy(_to, _current, _count);
            Array.Copy(_to, _from, _count);
            IsAnimating = false;
        }

        public static float EaseOutCubic(float t)
        {
            float u = 1 - t;
            return 1 - u * u * u;
        }
    }
}
