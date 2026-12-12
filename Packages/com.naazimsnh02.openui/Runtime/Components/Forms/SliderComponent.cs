using System;
using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>
    /// A track with one or two thumbs (a value or a range), snapping to a step, with optional tick
    /// marks. Pointer drags move the nearest thumb; arrows, Page Up/Down, Home and End work when focused.
    /// </summary>
    public sealed class RangeSliderElement : VisualElement
    {
        public const string UssClassName = "oui-slider";

        private readonly VisualElement _track;
        private readonly VisualElement _fill;
        private readonly VisualElement _ticks;
        private readonly List<VisualElement> _thumbs = new List<VisualElement>();
        private double[] _values = { 0 };
        private int _active;
        private int _pointerId = -1;
        private int _tickCount = -1;

        public RangeSliderElement()
        {
            AddToClassList(UssClassName);
            focusable = true;
            tabIndex = 0;
            _track = new VisualElement { pickingMode = PickingMode.Ignore };
            _track.AddToClassList("oui-slider__track");
            _ticks = new VisualElement { pickingMode = PickingMode.Ignore };
            _ticks.AddToClassList("oui-slider__ticks");
            _fill = new VisualElement { pickingMode = PickingMode.Ignore };
            _fill.AddToClassList("oui-slider__fill");
            _track.Add(_ticks);
            _track.Add(_fill);
            Add(_track);

            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
            RegisterCallback<KeyDownEvent>(OnKey);
            RegisterCallback<GeometryChangedEvent>(_ => Layout());
        }

        public double Min { get; private set; }
        public double Max { get; private set; } = 100;
        public double Step { get; private set; } = 1;
        public bool Discrete { get; private set; }

        public IReadOnlyList<double> Values => _values;

        /// <summary>Raised when the user moves a thumb; the flag is true when the gesture ends (commit).</summary>
        public event Action<double[], bool> ValuesChanged;

        /// <summary>Sets range, step and tick display. Values are re-clamped without raising events.</summary>
        public void Configure(double min, double max, double step, bool discrete)
        {
            if (double.IsNaN(min) || double.IsInfinity(min)) min = 0;
            if (double.IsNaN(max) || double.IsInfinity(max) || max <= min) max = min + 1;
            if (double.IsNaN(step) || step <= 0) step = 0;
            Min = min;
            Max = max;
            Step = step;
            Discrete = discrete;
            int ticks = discrete && step > 0 ? (int)Math.Round((max - min) / step) + 1 : 0;
            if (ticks > 41) ticks = 0;
            if (ticks != _tickCount)
            {
                _tickCount = ticks;
                _ticks.Clear();
                for (int i = 0; i < ticks; i++)
                {
                    var t = new VisualElement { pickingMode = PickingMode.Ignore };
                    t.AddToClassList("oui-slider__tick");
                    _ticks.Add(t);
                }
            }
            SetValuesWithoutNotify(_values);
        }

        /// <summary>Shows values (1 or 2) without raising <see cref="ValuesChanged"/>.</summary>
        public void SetValuesWithoutNotify(IReadOnlyList<double> values)
        {
            int count = values != null && values.Count >= 2 ? 2 : 1;
            var next = new double[count];
            for (int i = 0; i < count; i++) next[i] = Snap(values != null && values.Count > i ? values[i] : Min);
            if (count == 2 && next[0] > next[1]) (next[0], next[1]) = (next[1], next[0]);
            _values = next;
            while (_thumbs.Count < count)
            {
                var thumb = new VisualElement { pickingMode = PickingMode.Ignore };
                thumb.AddToClassList("oui-slider__thumb");
                _thumbs.Add(thumb);
                _track.Add(thumb);
            }
            while (_thumbs.Count > count)
            {
                _thumbs[_thumbs.Count - 1].RemoveFromHierarchy();
                _thumbs.RemoveAt(_thumbs.Count - 1);
            }
            if (_active >= count) _active = 0;
            Layout();
        }

        /// <summary>Moves one thumb as a user would and raises <see cref="ValuesChanged"/>.</summary>
        public void SetValue(int thumb, double value, bool commit = true)
        {
            thumb = Mathf.Clamp(thumb, 0, _values.Length - 1);
            var v = Snap(value);
            if (_values.Length == 2)
            {
                if (thumb == 0) v = Math.Min(v, _values[1]);
                else v = Math.Max(v, _values[0]);
            }
            bool changed = v != _values[thumb];
            _values[thumb] = v;
            Layout();
            if (changed || commit) ValuesChanged?.Invoke((double[])_values.Clone(), commit);
        }

        private double Snap(double v)
        {
            if (double.IsNaN(v)) v = Min;
            v = Math.Max(Min, Math.Min(Max, v));
            if (Step > 0)
            {
                v = Min + Math.Round((v - Min) / Step) * Step;
                v = Math.Max(Min, Math.Min(Max, v));
                v = Math.Round(v, 10);
            }
            return v;
        }

        private float Fraction(double v) => (float)((v - Min) / (Max - Min));

        private void Layout()
        {
            float lo = _values.Length == 2 ? Fraction(_values[0]) : 0f;
            float hi = _values.Length == 2 ? Fraction(_values[1]) : Fraction(_values[0]);
            _fill.style.left = Length.Percent(lo * 100f);
            _fill.style.width = Length.Percent(Mathf.Max(0f, hi - lo) * 100f);
            for (int i = 0; i < _thumbs.Count; i++)
            {
                _thumbs[i].style.left = Length.Percent(Fraction(_values[i]) * 100f);
                _thumbs[i].EnableInClassList("oui-slider__thumb--active", i == _active && focusController?.focusedElement == this);
            }
            for (int i = 0; i < _ticks.childCount && _tickCount > 1; i++)
            {
                float f = (float)i / (_tickCount - 1);
                var tick = _ticks[i];
                tick.style.left = Length.Percent(f * 100f);
                tick.EnableInClassList("oui-slider__tick--on", f >= lo - 1e-4f && f <= hi + 1e-4f);
            }
        }

        private double ValueAt(float localX)
        {
            float w = _track.layout.width;
            if (float.IsNaN(w) || w <= 0) return Min;
            float x = localX - _track.layout.x;
            return Min + (Max - Min) * Mathf.Clamp01(x / w);
        }

        private void OnPointerDown(PointerDownEvent e)
        {
            if (!enabledInHierarchy || e.button != 0) return;
            var v = ValueAt(e.localPosition.x);
            _active = 0;
            if (_values.Length == 2)
            {
                double d0 = Math.Abs(v - _values[0]), d1 = Math.Abs(v - _values[1]);
                _active = d1 < d0 || (d1 == d0 && v > _values[1]) ? 1 : 0;
            }
            _pointerId = e.pointerId;
            this.CapturePointer(e.pointerId);
            Focus();
            SetValue(_active, v, false);
            e.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent e)
        {
            if (_pointerId != e.pointerId || !this.HasPointerCapture(e.pointerId)) return;
            SetValue(_active, ValueAt(e.localPosition.x), false);
        }

        private void OnPointerUp(PointerUpEvent e)
        {
            if (_pointerId != e.pointerId) return;
            this.ReleasePointer(e.pointerId);
            EndDrag();
        }

        private void EndDrag()
        {
            if (_pointerId < 0) return;
            _pointerId = -1;
            ValuesChanged?.Invoke((double[])_values.Clone(), true);
        }

        private void OnKey(KeyDownEvent e)
        {
            double step = Step > 0 ? Step : (Max - Min) / 100.0;
            double v = _values[_active];
            switch (e.keyCode)
            {
                case KeyCode.LeftArrow:
                case KeyCode.DownArrow: v -= step; break;
                case KeyCode.RightArrow:
                case KeyCode.UpArrow: v += step; break;
                case KeyCode.PageDown: v -= step * 10; break;
                case KeyCode.PageUp: v += step * 10; break;
                case KeyCode.Home: v = Min; break;
                case KeyCode.End: v = Max; break;
                default: return;
            }
            SetValue(_active, v, true);
            e.StopPropagation();
        }
    }

    /// <summary>
    /// <c>Slider(name, variant, min, max, step?, defaultValue?, label?, rules?, value?)</c>. One value in
    /// <c>defaultValue</c> draws one thumb, two draw a range. The value is stored as a list of numbers.
    /// </summary>
    public sealed class SliderComponent : FieldComponent
    {
        private Label _label;
        private Label _valueText;
        private Label _minText;
        private Label _maxText;
        private RangeSliderElement _slider;

        protected override string ComponentType => "slider";

        public RangeSliderElement Slider => _slider;

        public string ValueText => _valueText.text;

        protected override void Build(VisualElement body)
        {
            var header = new VisualElement();
            header.AddToClassList("oui-slider-block__header");
            _label = FormUi.Text("oui-slider-block__label");
            _valueText = FormUi.Text("oui-slider-block__value");
            header.Add(_label);
            header.Add(_valueText);
            body.Add(header);

            _slider = new RangeSliderElement();
            _slider.ValuesChanged += OnChanged;
            body.Add(_slider);

            var scale = new VisualElement();
            scale.AddToClassList("oui-slider-block__scale");
            _minText = FormUi.Text("oui-slider-block__bound");
            _maxText = FormUi.Text("oui-slider-block__bound");
            scale.Add(_minText);
            scale.Add(_maxText);
            body.Add(scale);
        }

        protected override void Apply(Props props, RenderContext ctx)
        {
            double min = props.Number("min", 0);
            double max = props.Number("max", Math.Max(min + 1, 100));
            bool discrete = props.String("variant", "continuous") == "discrete";
            double step = props.Number("step") ?? (max - min >= 1 ? 1 : 0);
            _slider.Configure(min, max, step, discrete);

            FormUi.SetText(_label, props.String("label") ?? Name);
            FormUi.Show(_label, _label.text.Length > 0);
            FormUi.SetText(_minText, props.String("min", ""));
            FormUi.SetText(_maxText, props.String("max", ""));

            var values = EffectiveValues(props, min);
            _slider.SetValuesWithoutNotify(values);
            ShowValues();
            // react-ui shows value ?? defaultValue and stores nothing until the user commits.
        }

        private List<double> EffectiveValues(Props props, double min)
        {
            var stored = FormUi.Numbers(StoredValue);
            if (stored.Count > 0) return stored;
            var def = FormUi.Numbers(props.Raw("defaultValue"));
            if (def.Count > 0) return def;
            return new List<double> { min };
        }

        private void ShowValues()
        {
            var v = _slider.Values;
            FormUi.SetText(_valueText, v.Count == 2
                ? Props.FormatNumber(v[0]) + " – " + Props.FormatNumber(v[1])
                : Props.FormatNumber(v[0]));
        }

        /// <summary>
        /// Dragging only redraws; the value is written on commit (react-ui's onValueCommit), so a drag
        /// does not re-evaluate the tree or re-run queries that read a bound $var on every move.
        /// </summary>
        private void OnChanged(double[] values, bool commit)
        {
            if (IsStreaming) return;
            ShowValues();
            if (!commit) return;
            Write(ToList(values));
            ValidateIfRules();
        }

        private static OuiList ToList(IReadOnlyList<double> values)
        {
            var list = new OuiList();
            foreach (var v in values) list.Add(v);
            return list;
        }
    }
}
