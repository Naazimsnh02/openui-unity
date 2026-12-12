using System;
using System.Collections.Generic;
using System.Globalization;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// <c>EditableTable(name?, columns?, data?)</c>: a spreadsheet-like grid with text, number, url,
    /// date and select cells. Edits stay local until "Save Changes", which writes
    /// <c>[{id, values}]</c> to form field <c>name</c> (form <c>name</c>, as react-ui) and sends
    /// "Save Changes" to the assistant. "Reset" restores the last saved values. A saved field value
    /// takes precedence over the <c>data</c> prop. Editors are kept per cell and updated without
    /// notifications, so focus and caret survive every chunk.
    /// </summary>
    public sealed class EditableTableComponent : OpenUIComponent
    {
        public const string DefaultName = "editable-table";

        public sealed class ColumnDef
        {
            public string Type, Key, Header;
            /// <summary>The <c>width</c> prop (default 120): the column's preferred width.</summary>
            public float Width;
            public List<(string value, string label)> Options = new List<(string, string)>();
        }

        public sealed class RowModel
        {
            public string Id;
            public object[] Values;
        }

        private sealed class Column
        {
            public VisualElement HeadBox;
            public Label Head;
            public IconElement Icon;
            public string Type;
            public readonly List<EditableCell> Cells = new List<EditableCell>();
        }

        private readonly List<Column> _columns = new List<Column>();
        private readonly List<VisualElement> _rowElements = new List<VisualElement>();
        private readonly List<ColumnDef> _defs = new List<ColumnDef>();
        private List<RowModel> _rows = new List<RowModel>();
        private List<RowModel> _baseline = new List<RowModel>();
        private VisualElement _root, _grid, _headRow, _bar;
        private TableLayoutScheduler _layout;
        private Label _changes;
        private Button _reset, _save;
        private RenderContext _ctx;
        private StateField _field;
        private string _name;
        private bool _dirty;

        public IReadOnlyList<RowModel> Rows => _rows;
        public IReadOnlyList<ColumnDef> Columns => _defs;
        public int ChangedCellCount { get; private set; }
        public EditableCell CellAt(int column, int row) => _columns[column].Cells[row];
        public Label HeaderAt(int column) => _columns[column].Head;

        /// <summary>The widths of the last layout pass, one per column (empty before layout).</summary>
        public float[] ColumnWidths { get; private set; } = new float[0];

        protected override VisualElement Create(RenderContext ctx)
        {
            _ctx = ctx;
            _root = TableStyles.Use(ComponentKit.Box("oui-editable-table"));
            var frame = ComponentKit.Box("oui-editable-table__frame", _root);
            _grid = ComponentKit.Box("oui-table__grid");
            _headRow = ComponentKit.Box("oui-editable-table__row", _grid);
            var scroll = TableStyles.HorizontalScroll(_grid);
            frame.Add(scroll);
            _layout = new TableLayoutScheduler(scroll.contentViewport, Layout);

            _bar = ComponentKit.Box("oui-editable-table__bar", _root);
            _changes = ComponentKit.Label("oui-editable-table__changes", _bar);
            var buttons = ComponentKit.Box("oui-editable-table__buttons", _bar);
            _reset = new Button(Reset) { text = "Reset" };
            _reset.AddToClassList("oui-editable-table__reset");
            _save = new Button(Save) { text = "Save Changes" };
            _save.AddToClassList("oui-editable-table__save");
            buttons.Add(_reset);
            buttons.Add(_save);
            ComponentKit.Show(_bar, false);
            return _root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            _ctx = ctx;
            _name = props.String("name");
            if (string.IsNullOrEmpty(_name)) _name = DefaultName;

            ReadColumns(props.List("columns"));
            // Unsaved edits keep their rows; give them one value per column as columns stream in.
            Resize(_rows);
            Resize(_baseline);
            _field = ctx.ForForm(_name).Field(_name, null, "EditableTable");
            var source = ReadRows(_field.Value as OuiList ?? props.Raw("data") as OuiList);
            if (!_dirty) _rows = Clone(source);
            _baseline = _dirty ? _baseline : Clone(source);

            SyncColumns();
            SyncCells(!ctx.IsStreaming);
            UpdateChanges();
            _root.EnableInClassList("oui-editable-table--empty", _defs.Count == 0);
            _layout.Invalidate(ctx.IsStreaming);
        }

        private void ReadColumns(IReadOnlyList<object> columns)
        {
            _defs.Clear();
            for (int i = 0; i < columns.Count; i++)
            {
                if (!(columns[i] is OuiObject o)) continue;
                var p = new Props(o);
                var def = new ColumnDef
                {
                    Type = p.String("type", "text"),
                    Key = p.String("key") ?? "col" + i,
                    Header = p.String("header") ?? p.String("key") ?? "",
                    Width = (float)Math.Max(60, Math.Min(600, p.Number("width") ?? 120)),
                };
                foreach (var opt in p.List("options"))
                {
                    if (!(opt is OuiObject oo)) continue;
                    var op = new Props(oo);
                    var value = op.String("value");
                    if (value == null) continue;
                    def.Options.Add((value, op.String("label", value)));
                }
                _defs.Add(def);
            }
        }

        private List<RowModel> ReadRows(OuiList data)
        {
            var rows = new List<RowModel>();
            if (data == null) return rows;
            for (int i = 0; i < data.Count; i++)
            {
                if (!(data[i] is OuiObject o)) continue;
                var p = new Props(o);
                var values = new object[_defs.Count];
                var list = p.List("values");
                for (int c = 0; c < values.Length && c < list.Count; c++) values[c] = list[c];
                rows.Add(new RowModel { Id = p.String("id") ?? "row-" + i, Values = values });
            }
            return rows;
        }

        private void Resize(List<RowModel> rows)
        {
            foreach (var r in rows)
            {
                if (r.Values.Length == _defs.Count) continue;
                var values = r.Values;
                Array.Resize(ref values, _defs.Count);
                r.Values = values;
            }
        }

        private static List<RowModel> Clone(List<RowModel> rows)
        {
            var copy = new List<RowModel>(rows.Count);
            foreach (var r in rows) copy.Add(new RowModel { Id = r.Id, Values = (object[])r.Values.Clone() });
            return copy;
        }

        private void SyncColumns()
        {
            while (_columns.Count < _defs.Count)
            {
                var col = new Column { HeadBox = ComponentKit.Box("oui-editable-table__head", _headRow) };
                col.Head = ComponentKit.Label("oui-editable-table__head-text", col.HeadBox);
                col.Icon = new IconElement();
                col.Icon.AddToClassList("oui-editable-table__head-icon");
                col.HeadBox.Add(col.Icon);
                _columns.Add(col);
            }
            while (_columns.Count > _defs.Count)
            {
                var col = _columns[_columns.Count - 1];
                col.HeadBox.RemoveFromHierarchy();
                foreach (var cell in col.Cells) cell.RemoveFromHierarchy();
                _columns.RemoveAt(_columns.Count - 1);
            }
            for (int c = 0; c < _defs.Count; c++)
            {
                var def = _defs[c];
                var col = _columns[c];
                bool last = c == _defs.Count - 1;
                col.HeadBox.EnableInClassList("oui-editable-table__head--last", last);
                if (col.Head.text != def.Header) col.Head.text = def.Header;
                col.Icon.IconName = HeaderIcon(def.Type);
                if (col.Type != def.Type)
                {
                    // A changed column type needs other editors: rebuild only this column's cells.
                    foreach (var cell in col.Cells) cell.RemoveFromHierarchy();
                    col.Cells.Clear();
                    col.Type = def.Type;
                }
                foreach (var cell in col.Cells) cell.EnableInClassList("oui-editable-table__cell--col-last", last);
            }
        }

        private static string HeaderIcon(string type)
        {
            switch (type)
            {
                case "url": return "link";
                case "date-single": return "calendar-days";
                case "select": return "list";
                case "number": return "hash";
                default: return "type";
            }
        }

        private void SyncCells(bool enabled)
        {
            while (_rowElements.Count < _rows.Count) _rowElements.Add(ComponentKit.Box("oui-editable-table__row", _grid));
            while (_rowElements.Count > _rows.Count)
            {
                _rowElements[_rowElements.Count - 1].RemoveFromHierarchy();
                _rowElements.RemoveAt(_rowElements.Count - 1);
            }
            for (int c = 0; c < _columns.Count; c++)
            {
                var col = _columns[c];
                var def = _defs[c];
                while (col.Cells.Count > _rows.Count)
                {
                    col.Cells[col.Cells.Count - 1].RemoveFromHierarchy();
                    col.Cells.RemoveAt(col.Cells.Count - 1);
                }
                while (col.Cells.Count < _rows.Count)
                {
                    int row = col.Cells.Count, column = c;
                    var cell = new EditableCell(def.Type, v => OnEdit(row, column, v));
                    cell.EnableInClassList("oui-editable-table__cell--col-last", c == _columns.Count - 1);
                    col.Cells.Add(cell);
                }
                for (int r = 0; r < _rows.Count; r++)
                {
                    var cell = col.Cells[r];
                    // A rebuilt column's editors go back to their column position in the row.
                    if (cell.parent != _rowElements[r] || _rowElements[r].IndexOf(cell) != c)
                        _rowElements[r].Insert(Math.Min(c, _rowElements[r].childCount), cell);
                    cell.Show(_rows[r].Values[c], def);
                    cell.SetEnabled(enabled);
                    cell.EnableInClassList("oui-editable-table__cell--last", r == _rows.Count - 1);
                }
            }
            if (_ctx != null) _layout?.Invalidate(_ctx.IsStreaming);
        }

        /// <summary>Measures the columns and sets each header's and cell's width (see <see cref="TableLayout"/>).</summary>
        private void Layout(float available)
        {
            int n = _columns.Count;
            if (n == 0) return;
            var min = new float[n];
            var pref = new float[n];
            for (int c = 0; c < n; c++)
            {
                var col = _columns[c];
                var def = _defs[c];
                var measure = col.Head;
                float pad = Padding(col.HeadBox) + 2;
                float icon = 22;
                float headMin = TableLayout.LongestWordWidth(measure, def.Header) + icon + pad;
                float headPref = TableLayout.TextWidth(measure, def.Header) + icon + pad;
                float content = 0, word = 0;
                float editor = def.Type == "select" ? 28 : 0; // dropdown arrow
                foreach (var cell in col.Cells)
                {
                    var text = cell.DisplayText ?? "";
                    content = Math.Max(content, TableLayout.TextWidth(measure, text));
                    if (def.Type == "text") word = Math.Max(word, TableLayout.LongestWordWidth(measure, text));
                }
                content += pad + editor;
                // The author's width is the preferred width, widened to fit the content on one line.
                // URLs keep the author's width and end in an ellipsis rather than take space from names.
                float p = Math.Min(600, Math.Max(def.Width, Math.Max(headPref, def.Type == "url" ? 0 : content)));
                float m;
                switch (def.Type)
                {
                    case "number":
                    case "date-single":
                    case "select":
                        m = content; // never cut numbers, dates or choices
                        break;
                    case "url":
                        m = 120; // ellipsis, full URL in the tooltip
                        break;
                    default:
                        m = Math.Max(word + pad, 120);
                        break;
                }
                min[c] = Math.Min(p, Math.Max(Math.Max(m, headMin), 72));
                pref[c] = p;
            }
            var widths = TableLayout.Distribute(min, pref, available);
            ColumnWidths = widths;
            var whole = TableLayout.WholePixels(widths);
            for (int c = 0; c < n; c++)
            {
                var col = _columns[c];
                SetWidth(col.HeadBox, whole[c]);
                foreach (var cell in col.Cells) SetWidth(cell, whole[c]);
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

        private void OnEdit(int row, int column, object value)
        {
            if (row >= _rows.Count || column >= _defs.Count) return;
            _rows[row].Values[column] = value;
            _dirty = true;
            UpdateChanges();
        }

        private void UpdateChanges()
        {
            int count = 0;
            var baseline = new Dictionary<string, RowModel>();
            foreach (var b in _baseline) baseline[b.Id] = b;
            foreach (var r in _rows)
            {
                if (!baseline.TryGetValue(r.Id, out var b)) continue;
                for (int c = 0; c < r.Values.Length && c < b.Values.Length; c++)
                    if (!SameValue(r.Values[c], b.Values[c])) count++;
            }
            ChangedCellCount = count;
            if (count == 0) _dirty = false;
            ComponentKit.Show(_bar, count > 0);
            _changes.text = count == 1 ? "1 cell changed" : count + " cells changed";
        }

        private static bool SameValue(object a, object b) =>
            RendersSame.Check(a, b) || TableStyles.CellText(a) == TableStyles.CellText(b);

        /// <summary>Restores the last saved (or received) values.</summary>
        public void Reset()
        {
            _rows = Clone(_baseline);
            _dirty = false;
            SyncCells(!_ctx.IsStreaming);
            UpdateChanges();
        }

        /// <summary>Writes the edited rows to the form field and tells the assistant.</summary>
        public void Save()
        {
            if (_ctx == null || _field == null) return;
            var list = new OuiList();
            foreach (var r in _rows)
            {
                var values = new OuiList();
                foreach (var v in r.Values) values.Add(v);
                list.Add(new OuiObject { ["id"] = r.Id, ["values"] = values });
            }
            _baseline = Clone(_rows);
            _dirty = false;
            _field.SetValue(list);
            UpdateChanges();
            _ctx.ForForm(_name).Trigger("Save Changes", null);
        }
    }

    /// <summary>One editable cell: a text field, or a dropdown for select columns.</summary>
    public sealed class EditableCell : VisualElement
    {
        public readonly TextField Text;
        public readonly DropdownField Select;
        private readonly string _type;
        private readonly Action<object> _onEdit;
        private List<(string value, string label)> _options = new List<(string, string)>();

        public EditableCell(string type, Action<object> onEdit)
        {
            _type = type;
            _onEdit = onEdit;
            AddToClassList("oui-editable-table__cell");
            AddToClassList("oui-editable-table__cell--" + type);
            if (type == "select")
            {
                Select = new DropdownField();
                Select.AddToClassList("oui-editable-table__select");
                // Option labels are model text: the menu draws them with rich text, so escape them.
                Select.formatListItemCallback = NoParse;
                Select.RegisterValueChangedCallback(e => _onEdit(ValueOf(e.newValue)));
                Add(Select);
            }
            else
            {
                Text = new TextField { isDelayed = false };
                Text.AddToClassList("oui-editable-table__input");
                Text.textEdition.placeholder = type == "date-single" ? "YYYY-MM-DD" : type == "url" ? "https://" : "";
                Text.textEdition.hidePlaceholderOnFocus = true;
                Text.RegisterValueChangedCallback(e => _onEdit(Parse(e.newValue)));
                Add(Text);
            }
            OpenUIElements.DisableRichText(this);
        }

        /// <summary>Shows <paramref name="text"/> literally where rich text cannot be turned off.</summary>
        internal static string NoParse(string text) =>
            "<noparse>" + (text ?? "").Replace("</noparse>", "</noparse\u200B>") + "</noparse>";

        public string DisplayText => Select != null ? Select.value : Text.value;

        public void Show(object value, EditableTableComponent.ColumnDef def)
        {
            if (Select != null)
            {
                _options = def.Options;
                var labels = new List<string>(_options.Count);
                foreach (var o in _options) labels.Add(o.label);
                Select.choices = labels;
                var key = TableStyles.CellText(value);
                var label = key;
                foreach (var o in _options)
                    if (o.value == key) label = o.label;
                if (Select.value != label) Select.SetValueWithoutNotify(label);
                return;
            }
            var text = TableStyles.CellText(value);
            if (Text.value != text && Text.focusController?.focusedElement != Text) Text.SetValueWithoutNotify(text);
            // Long URLs end in an ellipsis; the tooltip shows the whole address.
            if (_type == "url" && tooltip != Text.value) tooltip = Text.value;
        }

        /// <summary>Simulates a user edit (tests, scripted input).</summary>
        public void Edit(string text)
        {
            if (Select != null)
            {
                Select.SetValueWithoutNotify(text);
                _onEdit(ValueOf(text));
            }
            else
            {
                Text.SetValueWithoutNotify(text);
                _onEdit(Parse(text));
            }
        }

        private object ValueOf(string label)
        {
            foreach (var o in _options)
                if (o.label == label) return o.value;
            return label;
        }

        private object Parse(string text)
        {
            if (_type == "number" && double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
            return text;
        }
    }
}
