using System;
using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    internal static class TableStyles
    {
        public const string Path = "OpenUI/tables";

        public static T Use<T>(T root) where T : VisualElement
        {
            ComponentKit.UseStyleSheet(root, Path);
            return root;
        }

        /// <summary>Display text for a plain cell value, with the kernel's JavaScript-style number formatting.</summary>
        public static string CellText(object value)
        {
            switch (value)
            {
                case null: return "";
                case string s: return s;
                case OuiList list:
                    var parts = new List<string>(list.Count);
                    foreach (var v in list) parts.Add(CellText(v));
                    return string.Join(", ", parts);
                case OuiObject o: return Json.Stringify(o);
                default: return new Props(new OuiObject { ["v"] = value }).String("v", "");
            }
        }

        /// <summary>
        /// Horizontal scroller whose content is at least as wide as the viewport, so a narrow table
        /// fills the width and a wide one scrolls.
        /// </summary>
        public static ScrollView HorizontalScroll(VisualElement content)
        {
            var scroll = new ScrollView(ScrollViewMode.Horizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Auto,
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
            };
            scroll.AddToClassList("oui-table__scroll");
            scroll.Add(content);
            scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(e =>
            {
                var w = e.newRect.width;
                if (w > 0 && !float.IsNaN(w)) content.style.minWidth = w;
            });
            return scroll;
        }
    }

    /// <summary>One body cell: text, or a component rendered into its slot.</summary>
    public sealed class TableCell : VisualElement
    {
        public readonly Label Label = ComponentKit.Label("oui-table__cell-text");
        public readonly VisualElement Slot = ComponentKit.Box("oui-table__cell-slot");
        private bool _hasElement;
        private string _measured;
        private float _min, _pref;

        public TableCell()
        {
            AddToClassList("oui-table__cell");
            Add(Label);
            Add(Slot);
        }

        public bool HasElement => _hasElement;

        public void Set(object value, RenderContext ctx)
        {
            var node = value as ElementNode;
            if (node != null || _hasElement) ctx.RenderChildren(Slot, node);
            _hasElement = node != null;
            ComponentKit.Show(Slot, _hasElement);
            ComponentKit.Show(Label, !_hasElement);
            var text = _hasElement ? "" : TableStyles.CellText(value);
            if (Label.text != text) Label.text = text;
        }

        /// <summary>
        /// Content widths without padding: the longest word and the whole text on one line, cached
        /// until the text changes. A component cell reports its laid-out width for both.
        /// </summary>
        public void Measure(out float min, out float preferred)
        {
            if (_hasElement)
            {
                float w = Slot.layout.width;
                min = preferred = float.IsNaN(w) ? 0 : w;
                return;
            }
            if (_measured != Label.text)
            {
                _measured = Label.text;
                _min = TableLayout.LongestWordWidth(Label, _measured);
                _pref = TableLayout.TextWidth(Label, _measured);
            }
            min = _min;
            preferred = _pref;
        }

        public void Clear(RenderContext ctx)
        {
            if (_hasElement) ctx.ClearChildren(Slot);
            _hasElement = false;
        }
    }

    /// <summary>
    /// <c>Table(columns: Col[])</c>: a grid of rows with HTML-like automatic column widths
    /// (<see cref="TableLayout"/>): columns share the width by content, long text wraps, and the
    /// table scrolls sideways only when the columns' longest words do not fit. Cells are kept by
    /// index: rows arriving while the answer streams are appended and existing cells are only
    /// updated. Ten rows per page, as react-ui. Number columns are right-aligned.
    /// </summary>
    public sealed class TableComponent : OpenUIComponent
    {
        public const int PageSize = 10;
        /// <summary>No column is laid out narrower than this (padding included).</summary>
        public const float MinColumnWidth = 56;

        private sealed class Column
        {
            public Label Head;
            public string HeadMeasured;
            public float HeadMin, HeadPref;
            public readonly List<TableCell> Cells = new List<TableCell>();
        }

        private readonly List<Column> _columns = new List<Column>();
        private readonly List<VisualElement> _rows = new List<VisualElement>();
        private VisualElement _root, _grid, _headRow, _pager;
        private Label _pageLabel, _empty;
        private Button _prev, _next;
        private TableLayoutScheduler _layout;
        private RenderContext _ctx;
        private Props _props;
        private int _page;

        public int ColumnCount => _columns.Count;
        public int RowCount { get; private set; }
        public int PageCount => Math.Max(1, (RowCount + PageSize - 1) / PageSize);
        public int Page => _page;

        public Label HeaderAt(int column) => _columns[column].Head;
        public TableCell CellAt(int column, int visibleRow) => _columns[column].Cells[visibleRow];
        public int VisibleRows => _rows.Count;

        /// <summary>The widths of the last layout pass, one per column (empty before layout).</summary>
        public float[] ColumnWidths { get; private set; } = new float[0];

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            _root = TableStyles.Use(ComponentKit.Box("oui-table"));
            var frame = ComponentKit.Box("oui-table__frame", _root);
            _grid = ComponentKit.Box("oui-table__grid");
            _headRow = ComponentKit.Box("oui-table__row", _grid);
            _headRow.AddToClassList("oui-table__row--head");
            var scroll = TableStyles.HorizontalScroll(_grid);
            frame.Add(scroll);
            _layout = new TableLayoutScheduler(scroll.contentViewport, Layout);
            _empty = ComponentKit.Label("oui-table__empty", frame);
            _empty.text = "No data";

            _pager = ComponentKit.Box("oui-table__pager", _root);
            _prev = PagerButton("chevron-left", () => GoTo(_page - 1));
            _pageLabel = ComponentKit.Label("oui-table__page", _pager);
            _next = PagerButton("chevron-right", () => GoTo(_page + 1));
            _pager.Insert(0, _prev);
            _pager.Add(_next);
            return _root;
        }

        private Button PagerButton(string icon, Action onClick)
        {
            var b = new Button(onClick);
            b.AddToClassList("oui-table__page-button");
            b.Add(new IconElement(icon));
            return b;
        }

        public void GoTo(int page)
        {
            page = Math.Max(0, Math.Min(page, PageCount - 1));
            if (page == _page) return;
            _page = page;
            Apply();
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            _props = props;
            Apply();
        }

        protected override void OnUnmount()
        {
            foreach (var c in _columns)
                foreach (var cell in c.Cells) cell.Clear(_ctx);
        }

        private void Apply()
        {
            var cols = new List<ElementNode>();
            foreach (var e in _props.Elements("columns"))
                if (e.TypeName == "Col") cols.Add(e);

            var data = new List<IReadOnlyList<object>>(cols.Count);
            int rows = 0;
            foreach (var c in cols)
            {
                var d = new Props(c.Props).List("data");
                data.Add(d);
                rows = Math.Max(rows, d.Count);
            }
            RowCount = rows;
            _page = Math.Max(0, Math.Min(_page, PageCount - 1));
            int start = _page * PageSize;
            int visible = Math.Max(0, Math.Min(PageSize, rows - start));

            while (_columns.Count < cols.Count)
            {
                var col = new Column { Head = ComponentKit.Label("oui-table__head", _headRow) };
                _columns.Add(col);
            }
            while (_columns.Count > cols.Count)
            {
                var col = _columns[_columns.Count - 1];
                foreach (var cell in col.Cells)
                {
                    cell.Clear(_ctx);
                    cell.RemoveFromHierarchy();
                }
                col.Head.RemoveFromHierarchy();
                _columns.RemoveAt(_columns.Count - 1);
            }

            // Rows first, then each column fills its missing cells: a row always holds its cells in
            // column order, also when columns and rows arrive in the same chunk.
            while (_rows.Count < visible) _rows.Add(ComponentKit.Box("oui-table__row", _grid));
            while (_rows.Count > visible)
            {
                _rows[_rows.Count - 1].RemoveFromHierarchy();
                _rows.RemoveAt(_rows.Count - 1);
            }
            for (int r = 0; r < _rows.Count; r++)
            {
                _rows[r].EnableInClassList("oui-table__row--even", r % 2 == 1);
                _rows[r].EnableInClassList("oui-table__row--last", r == visible - 1);
            }

            for (int c = 0; c < cols.Count; c++)
            {
                var col = _columns[c];
                var p = new Props(cols[c].Props);
                var head = ComponentKit.PlainText(p.String("label", ""));
                if (col.Head.text != head) col.Head.text = head;
                var type = p.String("type", "string");
                bool number = type == "number";
                col.Head.EnableInClassList("oui-table__head--number", number);

                while (col.Cells.Count < visible)
                {
                    var cell = new TableCell();
                    cell.Slot.RegisterCallback<GeometryChangedEvent>(OnSlotResized);
                    _rows[col.Cells.Count].Add(cell);
                    col.Cells.Add(cell);
                }
                while (col.Cells.Count > visible)
                {
                    var last = col.Cells[col.Cells.Count - 1];
                    last.Clear(_ctx);
                    last.RemoveFromHierarchy();
                    col.Cells.RemoveAt(col.Cells.Count - 1);
                }
                var values = data[c];
                for (int r = 0; r < visible; r++)
                {
                    var cell = col.Cells[r];
                    int row = start + r;
                    cell.Set(row < values.Count ? values[row] : null, _ctx);
                    cell.EnableInClassList("oui-table__cell--number", number);
                    cell.EnableInClassList("oui-table__cell--action", type == "action");
                    cell.EnableInClassList("oui-table__cell--first", c == 0);
                    cell.EnableInClassList("oui-table__cell--even", r % 2 == 1);
                    cell.EnableInClassList("oui-table__cell--last", r == visible - 1);
                }
            }

            ComponentKit.Show(_empty, cols.Count > 0 && rows == 0);
            _root.EnableInClassList("oui-table--empty", cols.Count == 0);
            bool paged = PageCount > 1;
            ComponentKit.Show(_pager, paged);
            if (paged)
            {
                _pageLabel.text = (_page + 1) + " / " + PageCount;
                _prev.SetEnabled(_page > 0);
                _next.SetEnabled(_page < PageCount - 1);
            }
            _layout.Invalidate(_ctx != null && _ctx.IsStreaming);
        }

        private void OnSlotResized(GeometryChangedEvent e)
        {
            if (Mathf.Abs(e.newRect.width - e.oldRect.width) >= 0.5f) _layout.Invalidate(false);
        }

        /// <summary>Measures every column and sets each cell's width (see <see cref="TableLayout"/>).</summary>
        private void Layout(float available)
        {
            int n = _columns.Count;
            if (n == 0) return;
            var min = new float[n];
            var pref = new float[n];
            for (int c = 0; c < n; c++)
            {
                var col = _columns[c];
                if (col.HeadMeasured != col.Head.text)
                {
                    col.HeadMeasured = col.Head.text;
                    col.HeadMin = TableLayout.LongestWordWidth(col.Head, col.HeadMeasured);
                    col.HeadPref = TableLayout.TextWidth(col.Head, col.HeadMeasured);
                }
                float lo = col.HeadMin, hi = col.HeadPref;
                foreach (var cell in col.Cells)
                {
                    cell.Measure(out var cMin, out var cPref);
                    lo = Math.Max(lo, cMin);
                    hi = Math.Max(hi, cPref);
                }
                float pad = Padding(col.Head) + 1; // +1: sub-pixel text never wraps at its exact width
                min[c] = Math.Max(MinColumnWidth, lo + pad);
                pref[c] = Math.Max(min[c], hi + pad);
            }
            var widths = TableLayout.Distribute(min, pref, available);
            ColumnWidths = widths;
            var whole = TableLayout.WholePixels(widths);
            for (int c = 0; c < n; c++)
            {
                var w = whole[c];
                var col = _columns[c];
                SetWidth(col.Head, w);
                foreach (var cell in col.Cells) SetWidth(cell, w);
            }
        }

        private static float Padding(VisualElement e)
        {
            var s = e.resolvedStyle;
            float p = s.paddingLeft + s.paddingRight + s.borderLeftWidth + s.borderRightWidth;
            return float.IsNaN(p) ? 24 : p;
        }

        private static void SetWidth(VisualElement e, float w)
        {
            if (e.style.width.value.value != w || e.style.width.keyword != StyleKeyword.Undefined) e.style.width = w;
        }
    }

    /// <summary><c>Col(label, data, type?)</c> is drawn by its Table; on its own it renders nothing.</summary>
    public sealed class ColComponent : OpenUIComponent
    {
        protected override VisualElement Create(RenderContext ctx)
        {
            var el = new VisualElement();
            el.AddToClassList("oui-col");
            el.style.display = DisplayStyle.None;
            return el;
        }

        protected override void Update(Props props, RenderContext ctx) { }
    }
}
