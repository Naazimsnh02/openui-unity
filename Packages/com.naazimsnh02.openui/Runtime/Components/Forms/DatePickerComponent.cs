using System;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>
    /// <c>DatePicker(name, mode?, rules?, value?)</c>: a trigger that opens a <see cref="CalendarPopup"/>.
    /// Single mode stores <c>"yyyy-MM-dd"</c>; range mode stores <c>{from, to}</c> (both ISO dates).
    /// </summary>
    public sealed class DatePickerComponent : FieldComponent
    {
        private VisualElement _trigger;
        private Label _valueText;
        private PopupLayer _popup;
        private bool _range;

        protected override string ComponentType => "datepicker";

        public VisualElement Trigger => _trigger;

        public string DisplayText => _valueText.text;

        public bool IsOpen => _popup != null && _popup.IsOpen;

        /// <summary>The calendar while open, else null.</summary>
        public CalendarPopup Calendar { get; private set; }

        protected override void Build(VisualElement body)
        {
            _trigger = new VisualElement { focusable = true, tabIndex = 0 };
            _trigger.AddToClassList("oui-select__trigger");
            _trigger.AddToClassList("oui-datepicker__trigger");
            _trigger.Add(FormUi.CalendarGlyph());
            _valueText = FormUi.Text("oui-select__value");
            _trigger.Add(_valueText);
            _trigger.Add(FormUi.Chevron("down"));
            _trigger.AddManipulator(new Clickable(Toggle));
            _trigger.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter && e.keyCode != KeyCode.Space && e.keyCode != KeyCode.DownArrow) return;
                Open();
                e.StopPropagation();
            });
            _trigger.RegisterCallback<FocusInEvent>(_ => ClearError());
            body.Add(_trigger);
        }

        protected override void Apply(Props props, RenderContext ctx)
        {
            _range = props.String("mode", "single") == "range";
            string text;
            if (_range)
            {
                var (from, to) = CalendarPopup.ParseRange(StoredValue);
                text = CalendarPopup.DisplayRange(from, to);
            }
            else
            {
                var d = CalendarPopup.ParseDate(StoredValue);
                text = d.HasValue ? CalendarPopup.Display(d.Value) : null;
            }
            bool placeholder = text == null;
            FormUi.SetText(_valueText, placeholder ? (_range ? "Pick a date range" : "Pick a date") : text);
            _valueText.EnableInClassList("oui-select__value--placeholder", placeholder);
            if (ctx.IsStreaming && IsOpen) _popup.Close();
        }

        public void Open()
        {
            if (IsStreaming || IsOpen) return;
            DateTime? start, end = null;
            if (_range) (start, end) = CalendarPopup.ParseRange(StoredValue);
            else start = CalendarPopup.ParseDate(StoredValue);
            var calendar = new CalendarPopup(_range, start, end);
            calendar.Picked += OnPicked;
            _popup = PopupLayer.Open(_trigger, calendar, () =>
            {
                _popup = null;
                Calendar = null;
                _trigger.RemoveFromClassList("oui-select__trigger--open");
            });
            if (_popup == null) return;
            Calendar = calendar;
            _trigger.AddToClassList("oui-select__trigger--open");
            calendar.schedule.Execute(() => calendar.Focus());
        }

        /// <summary>Stores a single date as the user would by picking it.</summary>
        public void PickDate(DateTime date) => OnPicked(date, null, true);

        /// <summary>Stores a range as the user would by picking both ends.</summary>
        public void PickRange(DateTime from, DateTime to) => OnPicked(from <= to ? from : to, from <= to ? to : from, true);

        private void Toggle()
        {
            if (IsOpen) _popup.Close();
            else Open();
        }

        private void OnPicked(DateTime? start, DateTime? end, bool complete)
        {
            if (IsStreaming || start == null) return;
            if (_range)
            {
                var value = new OuiObject { ["from"] = CalendarPopup.Format(start.Value) };
                if (end.HasValue) value["to"] = CalendarPopup.Format(end.Value);
                Write(value);
            }
            else Write(CalendarPopup.Format(start.Value));
            if (complete)
            {
                ValidateIfRules();
                if (IsOpen)
                {
                    _popup.Close();
                    _trigger.Focus();
                }
            }
            Apply(CurrentProps, Ctx);
        }

        protected override void OnUnmount()
        {
            base.OnUnmount();
            _popup?.Close();
        }
    }
}
