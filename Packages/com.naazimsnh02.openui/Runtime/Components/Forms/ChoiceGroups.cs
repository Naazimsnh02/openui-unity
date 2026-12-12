using System;
using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    public enum ChoiceKind
    {
        Checkbox,
        Radio,
        Switch,
    }

    /// <summary>
    /// One option row: an indicator (checkbox, radio or switch), a label and a description. Click,
    /// Space or Enter toggles it. Built once and updated in place.
    /// </summary>
    public sealed class ChoiceRow : VisualElement
    {
        public const string UssClassName = "oui-choice";

        private readonly Label _label;
        private readonly Label _description;
        private bool _checked;

        public ChoiceRow(ChoiceKind kind)
        {
            Kind = kind;
            AddToClassList(UssClassName);
            AddToClassList(UssClassName + "--" + kind.ToString().ToLowerInvariant());
            focusable = true;
            tabIndex = 0;

            var indicator = new VisualElement { pickingMode = PickingMode.Ignore };
            indicator.AddToClassList("oui-choice__indicator");
            var inner = kind == ChoiceKind.Checkbox ? FormUi.CheckMark() : new VisualElement { pickingMode = PickingMode.Ignore };
            inner.AddToClassList("oui-choice__mark");
            indicator.Add(inner);

            var text = new VisualElement { pickingMode = PickingMode.Ignore };
            text.AddToClassList("oui-choice__text");
            _label = FormUi.Text("oui-choice__label");
            _description = FormUi.Text("oui-choice__description");
            text.Add(_label);
            text.Add(_description);

            if (kind == ChoiceKind.Switch)
            {
                Add(text);
                Add(indicator);
            }
            else
            {
                Add(indicator);
                Add(text);
            }

            this.AddManipulator(new Clickable(() => Clicked?.Invoke(this)));
            RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Space && e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                Clicked?.Invoke(this);
                e.StopPropagation();
            });
        }

        public ChoiceKind Kind { get; }

        /// <summary>Item key: the item's <c>name</c> (checkbox, switch) or <c>value</c> (radio).</summary>
        public string Key { get; internal set; }

        public string LabelText => _label.text;

        public bool Checked
        {
            get => _checked;
            set
            {
                _checked = value;
                EnableInClassList("oui-choice--checked", value);
            }
        }

        /// <summary>Raised when the user activates the row.</summary>
        public event Action<ChoiceRow> Clicked;

        /// <summary>Activates the row as a click would.</summary>
        public void Click() => Clicked?.Invoke(this);

        internal void SetText(string label, string description)
        {
            FormUi.SetText(_label, label);
            FormUi.SetText(_description, description);
            FormUi.Show(_label, !string.IsNullOrEmpty(label));
            FormUi.Show(_description, !string.IsNullOrEmpty(description));
        }
    }

    /// <summary>Shared row management: rows grow and shrink to the items, and are reused in place.</summary>
    public abstract class ChoiceGroupComponent : FieldComponent
    {
        private readonly List<ChoiceRow> _rows = new List<ChoiceRow>();
        private VisualElement _list;

        public IReadOnlyList<ChoiceRow> Rows => _rows;

        protected abstract ChoiceKind Kind { get; }

        protected override void Build(VisualElement body)
        {
            _list = new VisualElement();
            _list.AddToClassList("oui-choice-group");
            body.Add(_list);
        }

        protected VisualElement List => _list;

        /// <summary>Makes the row count match <paramref name="count"/>.</summary>
        protected void EnsureRows(int count)
        {
            while (_rows.Count < count)
            {
                var row = new ChoiceRow(Kind);
                row.Clicked += r => OnRowClicked(r);
                _rows.Add(row);
                _list.Add(row);
            }
            while (_rows.Count > count)
            {
                _rows[_rows.Count - 1].RemoveFromHierarchy();
                _rows.RemoveAt(_rows.Count - 1);
            }
            for (int i = 0; i < _rows.Count; i++) _rows[i].EnableInClassList("oui-choice--last", i == _rows.Count - 1);
            FormUi.Show(FieldRoot, count > 0);
        }

        protected abstract void OnRowClicked(ChoiceRow row);
    }

    /// <summary>
    /// Shared by CheckBoxGroup and SwitchGroup: the value is a map of item name to checked, read from
    /// state with each item's <c>defaultChecked</c> as the fallback.
    /// </summary>
    public abstract class ToggleGroupComponent : ChoiceGroupComponent
    {
        private readonly List<(string name, bool defaultChecked)> _items = new List<(string, bool)>();

        protected override void Apply(Props props, RenderContext ctx)
        {
            _items.Clear();
            var nodes = FormUi.Items(props, "items", ItemType);
            EnsureRows(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                var p = new Props(nodes[i].Props);
                var name = p.String("name") ?? "";
                _items.Add((name, p.Bool("defaultChecked")));
                var row = Rows[i];
                row.Key = name;
                row.SetText(p.String("label"), p.String("description"));
            }
            var aggregate = Aggregate();
            // Display only: react-ui stores nothing for defaultChecked until the user toggles.
            for (int i = 0; i < Rows.Count; i++) Rows[i].Checked = aggregate[_items[i].name] is bool b && b;
        }

        protected abstract string ItemType { get; }

        /// <summary>Item name to checked, for every drawn item.</summary>
        protected OuiObject Aggregate()
        {
            var stored = StoredValue as OuiObject;
            var result = new OuiObject();
            foreach (var (name, def) in _items)
            {
                if (name.Length == 0) continue;
                result[name] = stored != null && stored[name] is bool b ? b : def;
            }
            return result;
        }

        protected override void OnRowClicked(ChoiceRow row)
        {
            if (IsStreaming || string.IsNullOrEmpty(row.Key)) return;
            var next = Aggregate();
            bool value = !(next[row.Key] is bool b && b);
            next[row.Key] = value;
            Write(next);
            row.Checked = value;
            ValidateIfRules();
        }
    }

    /// <summary><c>CheckBoxGroup(name, items, rules?, value?)</c> of <c>CheckBoxItem(label, description, name, defaultChecked?)</c>.</summary>
    public sealed class CheckBoxGroupComponent : ToggleGroupComponent
    {
        protected override string ComponentType => "checkboxgroup";
        protected override ChoiceKind Kind => ChoiceKind.Checkbox;
        protected override string ItemType => "CheckBoxItem";
    }

    /// <summary><c>SwitchGroup(name, items, variant?, value?)</c> of <c>SwitchItem(label?, description?, name, defaultChecked?)</c>; variants clear, card, sunk.</summary>
    public sealed class SwitchGroupComponent : ToggleGroupComponent
    {
        private string _variant;

        protected override string ComponentType => "switchgroup";
        protected override ChoiceKind Kind => ChoiceKind.Switch;
        protected override string ItemType => "SwitchItem";

        protected override void Apply(Props props, RenderContext ctx)
        {
            var variant = props.String("variant", "clear") ?? "clear";
            if (variant != _variant)
            {
                if (_variant != null) List.RemoveFromClassList("oui-switch-group--" + _variant);
                _variant = variant;
                List.AddToClassList("oui-switch-group--" + variant);
            }
            List.AddToClassList("oui-switch-group");
            base.Apply(props, ctx);
        }
    }

    /// <summary><c>RadioGroup(name, items, defaultValue?, rules?, value?)</c> of <c>RadioItem(label, description, value)</c>.</summary>
    public sealed class RadioGroupComponent : ChoiceGroupComponent
    {
        protected override string ComponentType => "radiogroup";
        protected override ChoiceKind Kind => ChoiceKind.Radio;

        protected override void Apply(Props props, RenderContext ctx)
        {
            var nodes = FormUi.Items(props, "items", "RadioItem");
            EnsureRows(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                var p = new Props(nodes[i].Props);
                Rows[i].Key = p.String("value") ?? "";
                Rows[i].SetText(p.String("label"), p.String("description"));
            }
            var current = Effective;
            // Display only: react-ui shows value ?? defaultValue and stores nothing until a click.
            foreach (var row in Rows) row.Checked = row.Key.Length > 0 && row.Key == current;
        }

        /// <summary>The stored value, else the default (a radio group cannot be cleared by the user).</summary>
        private string Effective => StoredValue as string ?? CurrentProps.String("defaultValue");

        protected override void OnRowClicked(ChoiceRow row)
        {
            if (IsStreaming || string.IsNullOrEmpty(row.Key)) return;
            Write(row.Key);
            foreach (var r in Rows) r.Checked = r == row;
            ValidateIfRules();
        }
    }
}
