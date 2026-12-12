using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// Column widths like an HTML table with <c>table-layout: auto</c>. Each column has a minimum
    /// width (its longest unbreakable word) and a preferred width (its widest cell on one line):
    /// <list type="bullet">
    /// <item>everything fits on one line: columns get their preferred width and share the extra
    /// space in proportion to it;</item>
    /// <item>the minimums fit but the preferred widths do not: each column gets its minimum plus
    /// a share of the remaining space in proportion to how much it wants beyond its minimum, and
    /// its text wraps;</item>
    /// <item>even the minimums do not fit: columns get their minimum and the table scrolls.</item>
    /// </list>
    /// </summary>
    public static class TableLayout
    {
        /// <summary>
        /// Column widths for <paramref name="available"/> pixels. Returns one width per column; their
        /// sum is <paramref name="available"/>, or the sum of the minimums when that is larger.
        /// A preferred width below the minimum is raised to it; negative or NaN inputs count as 0.
        /// </summary>
        public static float[] Distribute(IReadOnlyList<float> min, IReadOnlyList<float> preferred, float available)
        {
            int n = Math.Min(min.Count, preferred.Count);
            var lo = new float[n];
            var hi = new float[n];
            float sumMin = 0, sumPref = 0;
            for (int i = 0; i < n; i++)
            {
                lo[i] = Clean(min[i]);
                hi[i] = Math.Max(lo[i], Clean(preferred[i]));
                sumMin += lo[i];
                sumPref += hi[i];
            }
            available = Clean(available);
            var widths = new float[n];
            if (n == 0) return widths;

            if (sumPref <= available)
            {
                float extra = available - sumPref;
                for (int i = 0; i < n; i++)
                    widths[i] = hi[i] + (sumPref > 0 ? extra * hi[i] / sumPref : extra / n);
            }
            else if (sumMin < available)
            {
                float t = (available - sumMin) / (sumPref - sumMin);
                for (int i = 0; i < n; i++) widths[i] = lo[i] + (hi[i] - lo[i]) * t;
            }
            else
            {
                Array.Copy(lo, widths, n);
            }
            return widths;
        }

        /// <summary>
        /// Rounds widths to whole pixels without changing their (floored) total: each column ends
        /// where the running sum ends, so columns line up and the last one reaches the edge.
        /// </summary>
        public static float[] WholePixels(IReadOnlyList<float> widths)
        {
            var result = new float[widths.Count];
            double sum = 0;
            float edge = 0;
            for (int i = 0; i < widths.Count; i++)
            {
                sum += Clean(widths[i]);
                float next = (float)Math.Floor(sum + 1e-3);
                result[i] = next - edge;
                edge = next;
            }
            return result;
        }

        private static float Clean(float v) => float.IsNaN(v) || v < 0 ? 0 : v;

        /// <summary>Width of <paramref name="text"/> on one line in <paramref name="element"/>'s font.</summary>
        public static float TextWidth(TextElement element, string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var size = element.MeasureTextSize(text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
            return float.IsNaN(size.x) ? 0 : Mathf.Ceil(size.x);
        }

        /// <summary>
        /// Width of the longest unbreakable run of <paramref name="text"/>: text breaks at spaces and
        /// after '/' and '-' (as the text engine wraps "Unreal/Unity/DirectX" or "i9-14900HX").
        /// Only the two longest runs (by character count) are measured.
        /// </summary>
        public static float LongestWordWidth(TextElement element, string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            string a = null, b = null;
            foreach (var word in Words(text))
            {
                if (a == null || word.Length > a.Length)
                {
                    b = a;
                    a = word;
                }
                else if (b == null || word.Length > b.Length) b = word;
            }
            float w = a == null ? 0 : TextWidth(element, a);
            if (b != null) w = Math.Max(w, TextWidth(element, b));
            return w;
        }

        /// <summary>The unbreakable runs of <paramref name="text"/> (see <see cref="LongestWordWidth"/>).</summary>
        public static IEnumerable<string> Words(string text)
        {
            int start = -1;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c))
                {
                    if (start >= 0) yield return text.Substring(start, i - start);
                    start = -1;
                    continue;
                }
                if (start < 0) start = i;
                // A break after '/' or '-' needs something after it (not "-5" or a trailing "/").
                if ((c == '/' || c == '-') && i > start && i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1]))
                {
                    yield return text.Substring(start, i + 1 - start);
                    start = -1;
                }
            }
            if (start >= 0) yield return text.Substring(start);
        }
    }

    /// <summary>
    /// Runs a table's column layout when its viewport width changes or its content changes, at most
    /// once per frame (or per <see cref="StreamingDelayMs"/> while rows stream in).
    /// </summary>
    internal sealed class TableLayoutScheduler
    {
        public const long StreamingDelayMs = 80;

        private readonly VisualElement _viewport;
        private readonly Action<float> _layout;
        private IVisualElementScheduledItem _pending;
        private float _lastWidth = -1;

        public TableLayoutScheduler(VisualElement viewport, Action<float> layout)
        {
            _viewport = viewport;
            _layout = layout;
            viewport.RegisterCallback<GeometryChangedEvent>(e =>
            {
                float w = e.newRect.width;
                if (float.IsNaN(w) || w <= 0 || Mathf.Abs(w - _lastWidth) < 0.5f) return;
                Run();
            });
        }

        public float Width => _viewport.layout.width;

        /// <summary>Content changed: lay out on the next frame (later while streaming).</summary>
        public void Invalidate(bool streaming)
        {
            if (_pending != null) return;
            _pending = _viewport.schedule.Execute(Run);
            if (streaming) _pending.ExecuteLater(StreamingDelayMs);
        }

        /// <summary>Lays out now when the viewport has a width.</summary>
        public void Run()
        {
            _pending?.Pause();
            _pending = null;
            float w = _viewport.layout.width;
            if (_viewport.panel == null || float.IsNaN(w) || w <= 0) return;
            _lastWidth = w;
            _layout(w);
        }
    }
}
