using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>
    /// <c>Select(name, items, placeholder?, rules?, value?, size?)</c>: a trigger showing the chosen
    /// label (or the placeholder) that opens a list of <c>SelectItem(value, label)</c> in a
    /// <see cref="PopupLayer"/>. Keyboard: Enter, Space or Down opens; arrows move; Enter picks; Escape closes.
    /// </summary>
    public sealed class SelectComponent : FieldComponent
    {
        private readonly List<(string value, string label)> _items = new List<(string, string)>();
        private VisualElement _trigger;
        private Label _valueText;
        private string _size;
        private PopupLayer _popup;
        private readonly List<VisualElement> _rows = new List<VisualElement>();
        private int _highlight = -1;

        protected override string ComponentType => "select";

        /// <summary>The trigger element (focusable).</summary>
        public VisualElement Trigger => _trigger;

        /// <summary>The text on the trigger: the chosen label or the placeholder.</summary>
        public string DisplayText => _valueText.text;

        public bool IsOpen => _popup != null && _popup.IsOpen;

        /// <summary>The options as drawn: (value, label).</summary>
        public IReadOnlyList<(string value, string label)> Options => _items;

        protected override void Build(VisualElement body)
        {
            _trigger = new VisualElement { focusable = true, tabIndex = 0 };
            _trigger.AddToClassList("oui-select__trigger");
            _valueText = FormUi.Text("oui-select__value");
            _trigger.Add(_valueText);
            _trigger.Add(FormUi.Chevron("down"));
            _trigger.AddManipulator(new Clickable(Toggle));
            _trigger.RegisterCallback<KeyDownEvent>(OnTriggerKey);
            _trigger.RegisterCallback<FocusInEvent>(_ => ClearError());
            body.Add(_trigger);
        }

        protected override void Apply(Props props, RenderContext ctx)
        {
            _items.Clear();
            foreach (var item in FormUi.Items(props, "items", "SelectItem"))
            {
                var p = new Props(item.Props);
                var value = p.String("value");
                if (string.IsNullOrEmpty(value)) continue;
                var label = p.String("label");
                _items.Add((value, string.IsNullOrEmpty(label) ? value : label));
            }

            var size = props.String("size", "medium") ?? "medium";
            if (size != _size)
            {
                if (_size != null) _trigger.RemoveFromClassList("oui-select__trigger--" + _size);
                _size = size;
                _trigger.AddToClassList("oui-select__trigger--" + size);
            }

            var current = StoredValue as string;
            var label2 = LabelOf(current);
            bool placeholder = label2 == null;
            FormUi.SetText(_valueText, placeholder ? props.String("placeholder", "Select...") ?? "Select..." : label2);
            _valueText.EnableInClassList("oui-select__value--placeholder", placeholder);
            // The option rows were built for the old item list: close rather than index past it.
            if (IsOpen && (ctx.IsStreaming || _rows.Count != _items.Count)) _popup.Close();
            else if (IsOpen) RefreshRows();
        }

        private string LabelOf(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            foreach (var (v, l) in _items)
                if (v == value) return l;
            return value;
        }

        /// <summary>Picks an option as the user would: writes the value, validates, closes the list.</summary>
        public void Choose(string value)
        {
            if (IsStreaming) return;
            Write(value);
            ValidateIfRules();
            _popup?.Close();
            Apply(CurrentProps, Ctx);
        }

        public void Open()
        {
            if (IsStreaming || IsOpen || _items.Count == 0) return;
            var list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("oui-select__list");
            _rows.Clear();
            var current = StoredValue as string;
            _highlight = -1;
            for (int i = 0; i < _items.Count; i++)
            {
                var (value, label) = _items[i];
                var row = new VisualElement();
                row.AddToClassList("oui-select__option");
                var text = FormUi.Text("oui-select__option-text", label);
                row.Add(text);
                var check = FormUi.CheckMark();
                check.AddToClassList("oui-select__check");
                row.Add(check);
                int index = i;
                var itemValue = value;
                row.AddManipulator(new Clickable(() => Choose(itemValue)));
                row.RegisterCallback<PointerEnterEvent>(_ => SetHighlight(index));
                if (value == current) _highlight = i;
                list.Add(row);
                _rows.Add(row);
            }
            if (_highlight < 0) _highlight = 0;
            _popup = PopupLayer.Open(_trigger, list, () =>
            {
                _popup = null;
                _trigger.RemoveFromClassList("oui-select__trigger--open");
            });
            if (_popup == null) return;
            _trigger.AddToClassList("oui-select__trigger--open");
            _popup.Popup.RegisterCallback<KeyDownEvent>(OnListKey);
            RefreshRows();
        }

        private void Toggle()
        {
            if (IsOpen) _popup.Close();
            else Open();
        }

        private void RefreshRows()
        {
            var current = StoredValue as string;
            for (int i = 0; i < _rows.Count && i < _items.Count; i++)
            {
                _rows[i].EnableInClassList("oui-select__option--selected", _items[i].value == current);
                _rows[i].EnableInClassList("oui-select__option--highlight", i == _highlight);
            }
        }

        private void SetHighlight(int index)
        {
            _highlight = Mathf.Clamp(index, 0, _rows.Count - 1);
            RefreshRows();
            if (_highlight < 0) return;
            var sv = _rows[_highlight].GetFirstAncestorOfType<ScrollView>();
            if (sv != null && sv.panel != null) sv.ScrollTo(_rows[_highlight]);
        }

        private void OnTriggerKey(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Space || e.keyCode == KeyCode.DownArrow)
            {
                Open();
                e.StopPropagation();
            }
        }

        private void OnListKey(KeyDownEvent e)
        {
            switch (e.keyCode)
            {
                case KeyCode.DownArrow: SetHighlight(_highlight + 1); break;
                case KeyCode.UpArrow: SetHighlight(_highlight - 1); break;
                case KeyCode.Home: SetHighlight(0); break;
                case KeyCode.End: SetHighlight(_rows.Count - 1); break;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                case KeyCode.Space:
                    if (_highlight >= 0 && _highlight < _items.Count)
                    {
                        Choose(_items[_highlight].value);
                        _trigger.Focus();
                    }
                    break;
                case KeyCode.Tab:
                    _popup?.Close();
                    break;
                default: return;
            }
            e.StopPropagation();
        }

        protected override void OnUnmount()
        {
            base.OnUnmount();
            _popup?.Close();
        }
    }
}
