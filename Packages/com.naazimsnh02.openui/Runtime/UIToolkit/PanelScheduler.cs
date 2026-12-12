using System;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit
{
    /// <summary>
    /// Runs <c>Query(..., refresh)</c> timers on a VisualElement's scheduler
    /// (<c>schedule.Execute(...).Every(ms)</c>) instead of a thread timer: ticks run on the main
    /// thread, work on WebGL, and pause while the element is not in a panel (they resume when it is
    /// added again). <see cref="OpenUIView"/> uses one for the sessions it creates.
    /// </summary>
    public sealed class PanelScheduler : ISessionScheduler
    {
        private readonly VisualElement _owner;

        public PanelScheduler(VisualElement owner)
        {
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        }

        public IDisposable Every(TimeSpan interval, Action tick)
        {
            if (interval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval));
            if (tick == null) throw new ArgumentNullException(nameof(tick));
            long ms = Math.Max(1L, (long)interval.TotalMilliseconds);
            return new Timer(_owner.schedule.Execute(tick).StartingIn(ms).Every(ms));
        }

        private sealed class Timer : IDisposable
        {
            private IVisualElementScheduledItem _item;

            public Timer(IVisualElementScheduledItem item)
            {
                _item = item;
            }

            public void Dispose()
            {
                _item?.Pause();
                _item = null;
            }
        }
    }
}
