using System.Collections.Generic;
using UnityEngine.UIElements;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// A reusable set of absolutely positioned <see cref="Label"/>s (axis ticks, category names,
    /// radar spokes). Labels are created on demand and hidden, never destroyed, so streaming
    /// updates only change text and position.
    /// </summary>
    public sealed class LabelPool
    {
        private readonly VisualElement _parent;
        private readonly string _className;
        private readonly List<Label> _labels = new List<Label>();

        public LabelPool(VisualElement parent, string className)
        {
            _parent = parent;
            _className = className;
        }

        public int Count { get; private set; }

        public Label this[int index] => _labels[index];

        public void SetCount(int count)
        {
            while (_labels.Count < count)
            {
                var l = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
                l.AddToClassList("oui-chart__axis-label");
                l.AddToClassList(_className);
                _parent.Add(l);
                _labels.Add(l);
            }
            for (int i = 0; i < _labels.Count; i++)
            {
                var display = i < count ? DisplayStyle.Flex : DisplayStyle.None;
                if (_labels[i].style.display != display) _labels[i].style.display = display;
            }
            Count = count;
        }

        public void SetText(int index, string text)
        {
            var l = _labels[index];
            if (l.text != text) l.text = text ?? "";
        }

        /// <summary>Positions a label; <paramref name="width"/> &lt;= 0 leaves its width to the text.</summary>
        public void Place(int index, float left, float top, float width = -1, bool visible = true)
        {
            Axis.Place(_labels[index], left, top, width);
            Axis.SetVisible(_labels[index], visible);
        }
    }

    /// <summary>Axis helpers shared by the cartesian charts.</summary>
    public static class Axis
    {
        /// <summary>Gap between tick labels and the plot.</summary>
        public const float LabelGap = 8f;
        /// <summary>Height of a single-line tick label row.</summary>
        public const float LabelHeight = 16f;
        /// <summary>Minimum vertical pixels between value ticks (react-ui's MIN_TICK_SPACING).</summary>
        public const float MinTickSpacing = 40f;

        public static Label CreateTitle(VisualElement parent, string className)
        {
            var l = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
            l.AddToClassList("oui-chart__axis-title");
            l.AddToClassList(className);
            l.style.display = DisplayStyle.None;
            parent.Add(l);
            return l;
        }

        public static void Place(VisualElement e, float left, float top, float width = -1)
        {
            e.style.left = left;
            e.style.top = top;
            if (width > 0) e.style.width = width;
        }

        public static void SetVisible(VisualElement e, bool visible)
        {
            var v = visible ? Visibility.Visible : Visibility.Hidden;
            if (e.style.visibility != v) e.style.visibility = v;
        }

        /// <summary>Sets a title's text and shows it only when non-empty.</summary>
        public static bool SetTitle(Label title, string text)
        {
            bool show = !string.IsNullOrEmpty(text);
            if (title.text != (text ?? "")) title.text = text ?? "";
            var display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (title.style.display != display) title.style.display = display;
            return show;
        }

        /// <summary>The widest estimated tick label of a scale.</summary>
        public static float MaxTickWidth(NiceScale scale)
        {
            float w = 0;
            int n = scale.TickCount;
            for (int i = 0; i < n; i++)
            {
                float t = ChartFormat.EstimateWidth(ChartFormat.Tick(scale.Tick(i)));
                if (t > w) w = t;
            }
            // Slack for font metrics the estimate does not know (so ticks never ellipsize).
            return w > 0 ? w + 4f : 0f;
        }
    }
}
