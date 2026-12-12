using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// Hover card: a title and rows of (swatch, name, value). Absolutely positioned inside the
    /// chart, never takes pointer input, kept inside the chart's bounds.
    /// </summary>
    public sealed class ChartTooltip : VisualElement
    {
        public const string UssClassName = "oui-chart-tooltip";

        private sealed class Row
        {
            public VisualElement Root;
            public VisualElement Swatch;
            public Label Name;
            public Label Value;
        }

        private readonly Label _title;
        private readonly List<Row> _rows = new List<Row>();
        private int _used;

        public ChartTooltip()
        {
            AddToClassList(UssClassName);
            pickingMode = PickingMode.Ignore;
            _title = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
            _title.AddToClassList(UssClassName + "__title");
            Add(_title);
            style.display = DisplayStyle.None;
        }

        public bool IsShown => style.display == DisplayStyle.Flex;

        /// <summary>The title text (for tests).</summary>
        public string Title => _title.text;

        public void Begin(string title)
        {
            _used = 0;
            if (_title.text != (title ?? "")) _title.text = title ?? "";
            _title.style.display = string.IsNullOrEmpty(title) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void AddRow(Color color, string name, string value)
        {
            if (_used == _rows.Count)
            {
                var r = new Row { Root = new VisualElement(), Swatch = new VisualElement() };
                r.Root.pickingMode = PickingMode.Ignore;
                r.Swatch.pickingMode = PickingMode.Ignore;
                r.Root.AddToClassList(UssClassName + "__row");
                r.Swatch.AddToClassList(UssClassName + "__swatch");
                r.Name = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
                r.Name.AddToClassList(UssClassName + "__name");
                r.Value = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
                r.Value.AddToClassList(UssClassName + "__value");
                r.Root.Add(r.Swatch);
                r.Root.Add(r.Name);
                r.Root.Add(r.Value);
                Add(r.Root);
                _rows.Add(r);
            }
            var row = _rows[_used++];
            row.Root.style.display = DisplayStyle.Flex;
            row.Swatch.style.backgroundColor = color;
            if (row.Name.text != (name ?? "")) row.Name.text = name ?? "";
            if (row.Value.text != (value ?? "")) row.Value.text = value ?? "";
        }

        /// <summary>Hides unused rows and shows the card near <paramref name="anchor"/> (chart coordinates).</summary>
        public void ShowAt(Vector2 anchor, Rect bounds)
        {
            for (int i = _used; i < _rows.Count; i++) _rows[i].Root.style.display = DisplayStyle.None;
            style.display = DisplayStyle.Flex;
            float w = float.IsNaN(layout.width) || layout.width <= 0 ? 140 : layout.width;
            float h = float.IsNaN(layout.height) || layout.height <= 0 ? 24 + 18 * _used : layout.height;
            float x = anchor.x + 14;
            if (x + w > bounds.xMax) x = anchor.x - 14 - w;
            if (x < bounds.xMin) x = bounds.xMin;
            float y = anchor.y - h * 0.5f;
            y = Mathf.Clamp(y, bounds.yMin, Mathf.Max(bounds.yMin, bounds.yMax - h));
            style.left = x;
            style.top = y;
        }

        public void Hide()
        {
            if (style.display != DisplayStyle.None) style.display = DisplayStyle.None;
        }
    }
}
