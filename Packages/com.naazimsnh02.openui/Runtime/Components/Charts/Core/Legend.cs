using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// Chart legend: one item per series or slice (color swatch, name, optional value and share).
    /// Items are pooled and updated in place. Lays out as a wrapping row under the plot, or as a
    /// column beside it when the chart has the <c>oui-chart--legend-side</c> class.
    /// </summary>
    public sealed class ChartLegend : VisualElement
    {
        public const string UssClassName = "oui-chart-legend";

        private sealed class Item
        {
            public VisualElement Root;
            public VisualElement Swatch;
            public Label Name;
            public Label Value;
            public Label Detail;
            public int ColorIndex;
        }

        private readonly List<Item> _items = new List<Item>();

        public ChartLegend()
        {
            AddToClassList(UssClassName);
        }

        public int Count { get; private set; }

        /// <summary>The name text of item <paramref name="index"/> (for tests).</summary>
        public string NameAt(int index) => index < Count ? _items[index].Name.text : null;

        /// <summary>The detail text (e.g. the share) of item <paramref name="index"/> (for tests).</summary>
        public string DetailAt(int index) => index < Count ? _items[index].Detail.text : null;

        public void SetCount(int count)
        {
            while (_items.Count < count)
            {
                var item = new Item { Root = new VisualElement(), Swatch = new VisualElement() };
                item.Root.AddToClassList(UssClassName + "__item");
                item.Swatch.AddToClassList(UssClassName + "__swatch");
                item.Name = MakeLabel(UssClassName + "__name");
                item.Value = MakeLabel(UssClassName + "__value");
                item.Detail = MakeLabel(UssClassName + "__detail");
                item.Root.Add(item.Swatch);
                item.Root.Add(item.Name);
                item.Root.Add(item.Value);
                item.Root.Add(item.Detail);
                Add(item.Root);
                _items.Add(item);
            }
            for (int i = 0; i < _items.Count; i++)
            {
                var display = i < count ? DisplayStyle.Flex : DisplayStyle.None;
                if (_items[i].Root.style.display != display) _items[i].Root.style.display = display;
            }
            Count = count;
            var self = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (style.display != self) style.display = self;
        }

        public void SetItem(int index, string name, int colorIndex, string value = null, string detail = null)
        {
            var item = _items[index];
            item.ColorIndex = colorIndex;
            SetText(item.Name, name);
            SetText(item.Value, value);
            SetText(item.Detail, detail);
        }

        /// <summary>Applies palette colors to the swatches.</summary>
        public void Recolor(ChartPalette palette)
        {
            for (int i = 0; i < Count; i++)
            {
                var c = palette.Series(_items[i].ColorIndex);
                if (_items[i].Swatch.style.backgroundColor != c) _items[i].Swatch.style.backgroundColor = c;
            }
        }

        /// <summary>Dims every item except <paramref name="index"/> (-1 clears).</summary>
        public void Highlight(int index)
        {
            for (int i = 0; i < Count; i++)
                _items[i].Root.EnableInClassList(UssClassName + "__item--dim", index >= 0 && i != index);
        }

        private static Label MakeLabel(string className)
        {
            var l = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
            l.AddToClassList(className);
            return l;
        }

        private static void SetText(Label l, string text)
        {
            bool show = !string.IsNullOrEmpty(text);
            if (l.text != (text ?? "")) l.text = text ?? "";
            var d = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (l.style.display != d) l.style.display = d;
        }
    }
}
