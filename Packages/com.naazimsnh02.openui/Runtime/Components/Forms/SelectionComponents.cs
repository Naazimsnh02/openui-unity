using System;
using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>A selectable chip or card. Click, Space or Enter toggles it unless disabled.</summary>
    public sealed class SelectableItem : VisualElement
    {
        private readonly Label _title;
        private readonly Label _subtitle;
        private bool _selected;
        private bool _disabled;

        internal SelectableItem(string ussClass, bool card)
        {
            AddToClassList(ussClass);
            focusable = true;
            tabIndex = 0;

            Media = new VisualElement();
            Media.AddToClassList(ussClass + "__media");
            Add(Media);

            var text = new VisualElement { pickingMode = PickingMode.Ignore };
            text.AddToClassList(ussClass + "__text");
            _title = FormUi.Text(ussClass + "__title");
            text.Add(_title);
            if (card)
            {
                _subtitle = FormUi.Text(ussClass + "__subtitle");
                text.Add(_subtitle);
                var badge = new VisualElement { pickingMode = PickingMode.Ignore };
                badge.AddToClassList(ussClass + "__badge");
                badge.Add(FormUi.CheckMark());
                Add(text);
                Add(badge);
            }
            else Add(text);

            this.AddManipulator(new Clickable(() => Activate()));
            RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Space && e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                Activate();
                e.StopPropagation();
            });
        }

        /// <summary>Slot for the icon or image (owned by the reconciler).</summary>
        public VisualElement Media { get; }

        public string Value { get; internal set; }

        public string TitleText => _title.text;

        public bool Selected
        {
            get => _selected;
            internal set
            {
                _selected = value;
                EnableInClassList("oui-selectable--selected", value);
            }
        }

        public bool Disabled
        {
            get => _disabled;
            internal set
            {
                _disabled = value;
                EnableInClassList("oui-selectable--disabled", value);
                focusable = !value;
            }
        }

        public event Action<SelectableItem> Activated;

        /// <summary>Toggles as a click would (ignored when disabled).</summary>
        public void Activate()
        {
            if (!_disabled) Activated?.Invoke(this);
        }

        internal void SetText(string title, string subtitle)
        {
            FormUi.SetText(_title, title);
            if (_subtitle == null) return;
            FormUi.SetText(_subtitle, subtitle);
            FormUi.Show(_subtitle, !string.IsNullOrEmpty(subtitle));
        }
    }

    /// <summary>
    /// Shared by Chips and OptionCards: single or multiple selection stored under <c>name</c> as a
    /// string (single) or a list of strings (multiple). <c>defaultValue</c> is stored once the stream
    /// ends if nothing is stored yet.
    /// </summary>
    public abstract class SelectionGroupComponent : FieldComponent
    {
        private readonly List<SelectableItem> _items = new List<SelectableItem>();
        private VisualElement _list;
        private bool _single;

        public IReadOnlyList<SelectableItem> Items => _items;

        protected override bool HasValueProp => false;

        protected abstract string DefaultType { get; }
        protected abstract string ItemType { get; }
        protected abstract string ItemUssClass { get; }
        protected abstract bool Cards { get; }

        /// <summary>The item prop that holds the icon or image.</summary>
        protected abstract string MediaProp { get; }

        protected VisualElement ListElement => _list;

        protected override void Build(VisualElement body)
        {
            _list = new VisualElement();
            _list.AddToClassList(ItemUssClass + "-group");
            body.Add(_list);
        }

        protected override void Apply(Props props, RenderContext ctx)
        {
            _single = (props.String("type", DefaultType) ?? DefaultType) == "single";
            var nodes = new List<ElementNode>();
            foreach (var n in FormUi.Items(props, "items", ItemType))
                if (!string.IsNullOrEmpty(new Props(n.Props).String("value"))) nodes.Add(n);

            while (_items.Count > nodes.Count)
            {
                var last = _items[_items.Count - 1];
                ctx.ClearChildren(last.Media);
                last.RemoveFromHierarchy();
                _items.RemoveAt(_items.Count - 1);
            }
            while (_items.Count < nodes.Count)
            {
                var item = new SelectableItem(ItemUssClass, Cards);
                item.Activated += Toggle;
                _items.Add(item);
                _list.Add(item);
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                var p = new Props(nodes[i].Props);
                var item = _items[i];
                item.Value = p.String("value");
                item.SetText(p.String(Cards ? "title" : "label") ?? item.Value, p.String("subtitle"));
                item.Disabled = p.Bool("disabled");
                var media = p.Raw(MediaProp) as ElementNode;
                ctx.RenderChildren(item.Media, media);
                item.Media.EnableInClassList(ItemUssClass + "__media--icon", media?.TypeName == "Icon");
                item.Media.EnableInClassList(ItemUssClass + "__media--image", media?.TypeName == "Image");
                FormUi.Show(item.Media, media != null);
            }

            var selection = Selection();
            foreach (var item in _items) item.Selected = selection.Contains(item.Value);
            FormUi.Show(FieldRoot, _items.Count > 0);
            AfterApply(props);
            ApplyDefault(StoredDefault(props.Raw("defaultValue")));
        }

        protected virtual void AfterApply(Props props) { }

        /// <summary>The selected values: stored, else the default (react-ui's normalizeSelection).</summary>
        public List<string> Selection()
        {
            var stored = StoredValue;
            if (stored != null) return FormUi.Strings(stored, _single);
            return FormUi.Strings(CurrentProps.Raw("defaultValue"), _single);
        }

        private object StoredDefault(object defaultValue)
        {
            var values = FormUi.Strings(defaultValue, _single);
            if (_single) return values.Count > 0 ? values[0] : null;
            if (defaultValue == null) return null;
            var list = new OuiList();
            foreach (var v in values) list.Add(v);
            return list;
        }

        protected override object ValidationValue
        {
            get
            {
                var s = Selection();
                if (s.Count == 0) return null;
                if (_single) return s[0];
                var list = new OuiList();
                foreach (var v in s) list.Add(v);
                return list;
            }
        }

        private void Toggle(SelectableItem item)
        {
            if (IsStreaming || item.Value == null) return;
            var selection = Selection();
            if (_single)
            {
                bool wasSelected = selection.Count > 0 && selection[0] == item.Value;
                Write(wasSelected ? "" : item.Value);
            }
            else
            {
                if (!selection.Remove(item.Value)) selection.Add(item.Value);
                var list = new OuiList();
                foreach (var v in selection) list.Add(v);
                Write(list);
            }
            var now = Selection();
            foreach (var i in _items) i.Selected = now.Contains(i.Value);
            ValidateIfRules();
        }
    }

    /// <summary><c>Chips(name, type?, items?, rules?, defaultValue?)</c> of <c>ChipItem(value, label, icon?, disabled?)</c>; multiple by default.</summary>
    public sealed class ChipsComponent : SelectionGroupComponent
    {
        protected override string ComponentType => "chips";
        protected override string DefaultType => "multiple";
        protected override string ItemType => "ChipItem";
        protected override string ItemUssClass => "oui-chip";
        protected override bool Cards => false;
        protected override string MediaProp => "icon";
    }

    /// <summary>
    /// <c>OptionCards(name, type?, items?, rules?, defaultValue?)</c> of
    /// <c>OptionCard(value, title, subtitle?, topContent?, disabled?)</c>; single by default. Cards lay
    /// out in up to three columns and collapse to two, then one, as the width shrinks.
    /// </summary>
    public sealed class OptionCardsComponent : SelectionGroupComponent
    {
        private int _columns = -1;
        private bool _layoutHooked;

        protected override string ComponentType => "optioncards";
        protected override string DefaultType => "single";
        protected override string ItemType => "OptionCard";
        protected override string ItemUssClass => "oui-option-card";
        protected override bool Cards => true;
        protected override string MediaProp => "topContent";

        /// <summary>Columns used by the last layout.</summary>
        public int Columns => _columns;

        protected override void AfterApply(Props props)
        {
            if (!_layoutHooked)
            {
                _layoutHooked = true;
                ListElement.RegisterCallback<GeometryChangedEvent>(_ => LayoutColumns());
            }
            LayoutColumns();
        }

        private void LayoutColumns()
        {
            int n = Items.Count;
            int cols = n <= 1 ? 1 : n == 2 || n == 4 ? 2 : 3;
            float width = ListElement.layout.width;
            if (!float.IsNaN(width) && width > 0)
            {
                if (width < 360) cols = 1;
                else if (width < 560) cols = Math.Min(cols, 2);
            }
            _columns = cols;
            // A little slack under 100/cols leaves room for the item margins; flex-grow fills the row.
            var basis = new StyleLength(Length.Percent(100f / cols - 3f));
            foreach (var item in Items)
                if (item.style.flexBasis != basis) item.style.flexBasis = basis;
        }
    }
}
