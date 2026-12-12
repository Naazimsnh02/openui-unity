using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// PieChart: pie or donut, circular or semicircular, with a legend of values and shares and a
    /// donut total in the middle. Slices sweep in on first draw; when values change the angles
    /// re-flow smoothly from what is on screen.
    /// </summary>
    public sealed class PieChartElement : ChartElement
    {
        private const float DonutInner = 0.62f;
        private const float HoverGrow = 5f;

        private readonly SliceData _data = new SliceData();
        private readonly ChartAnimator _values;
        private readonly ChartAnimator _sweep;
        private readonly Label _centerValue;
        private readonly Label _centerCaption;
        private bool _donut;
        private bool _semi;
        private bool _swept;

        public PieChartElement() : base("oui-chart--pie")
        {
            _values = CreateAnimator(0.6f);
            _sweep = CreateAnimator(0.8f);
            _sweep.SetCount(1);
            _centerValue = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
            _centerValue.AddToClassList("oui-chart__center-value");
            _centerCaption = new Label("Total") { pickingMode = PickingMode.Ignore, enableRichText = false };
            _centerCaption.AddToClassList("oui-chart__center-caption");
            Plot.Add(_centerValue);
            Plot.Add(_centerCaption);
            RegisterCallback<GeometryChangedEvent>(e => SetLegendSide(e.newRect.width >= 440f));
            SetPlotHeight(240f);
        }

        public SliceData Data => _data;
        public bool Donut => _donut;
        public bool SemiCircular => _semi;
        public override bool HasData => _data.HasData;

        public float DisplayedValue(int index) => _values[index];
        public float DisplayedSweep => _sweep[0];

        protected override void Apply(Props props)
        {
            _data.Read(props);
            _donut = props.String("variant") == "donut";
            _semi = props.String("appearance") == "semiCircular";
            SetPlotHeight(_semi ? 170f : 240f);

            int n = _data.Count;
            _values.SetCount(n, 0f);
            for (int i = 0; i < n; i++) _values.SetTarget(i, Mathf.Max(0f, (float)_data.Values[i]));
            Commit(_values);

            if (!_swept && _data.Total > 0)
            {
                _swept = true;
                _sweep.Seed(0, AnimationsEnabled ? 0f : 1f);
                _sweep.SetTarget(0, 1f);
                Commit(_sweep);
            }
            else if (!_swept)
            {
                _sweep.Seed(0, 1f); // empty ring while waiting for values
            }

            double total = _data.Total;
            Legend.SetCount(n);
            for (int i = 0; i < n; i++)
            {
                double v = _data.Values[i];
                // Negative values draw no slice (Total counts positives only), so their share is 0 %.
                Legend.SetItem(i, _data.Labels[i], i, ChartFormat.Display(v), total > 0 ? ChartFormat.Percent(System.Math.Max(0, v) / total) : null);
            }

            bool center = _donut && total > 0;
            _centerValue.style.display = center ? DisplayStyle.Flex : DisplayStyle.None;
            _centerCaption.style.display = center ? DisplayStyle.Flex : DisplayStyle.None;
            if (center) _centerValue.text = ChartFormat.Display(total);
        }

        private void Geometry(Rect rect, out Vector2 c, out float radius, out float inner)
        {
            if (_semi)
            {
                c = new Vector2(rect.center.x, rect.yMax - 8f);
                radius = Mathf.Max(4f, Mathf.Min(rect.width * 0.5f, rect.height - 8f) - 10f);
            }
            else
            {
                c = rect.center;
                radius = Mathf.Max(4f, Mathf.Min(rect.width, rect.height) * 0.5f - 8f);
            }
            inner = _donut ? radius * DonutInner : 0f;
        }

        private float StartAngle => _semi ? 180f : -90f;
        private float Span => _semi ? 180f : 360f;

        protected override void LayoutLabels()
        {
            if (!TryGetPlotRect(out var rect)) return;
            Geometry(rect, out var c, out _, out var inner);
            float w = Mathf.Max(40f, inner * 1.6f);
            float valueTop = _semi ? c.y - 34f : c.y - 18f;
            Axis.Place(_centerValue, c.x - w * 0.5f, valueTop, w);
            Axis.Place(_centerCaption, c.x - w * 0.5f, valueTop + 24f, w);
        }

        protected override void Paint(Painter2D p, Rect rect)
        {
            Geometry(rect, out var c, out float radius, out float inner);
            int n = _data.Count;
            float sum = 0;
            for (int i = 0; i < n; i++) sum += Mathf.Max(0, _values[i]);
            float start = StartAngle;
            if (sum <= 0.0001f)
            {
                FillSector(p, c, _donut ? inner : 0f, radius, start, start + Span, Palette.Track);
                return;
            }

            float span = Span * Mathf.Clamp01(_sweep[0]);
            float a = start;
            for (int i = 0; i < n; i++)
            {
                float ang = Mathf.Max(0, _values[i]) / sum * span;
                float outer = radius + (i == HoverIndex ? HoverGrow : 0f);
                FillSector(p, c, inner, outer, a, a + ang, Palette.Series(i));
                a += ang;
            }

            // Hairline seams between slices in the surface color.
            if (n > 1)
            {
                a = start;
                p.strokeColor = Palette.Surface;
                p.lineWidth = 2f;
                for (int i = 0; i < n; i++)
                {
                    float ang = Mathf.Max(0, _values[i]) / sum * span;
                    if (ang > 0.01f || i == 0) DrawSeam(p, c, inner, radius + HoverGrow + 1f, a);
                    a += ang;
                }
                if (span >= 359.9f || _semi) DrawSeam(p, c, inner, radius + HoverGrow + 1f, a);
            }
        }

        private static void DrawSeam(Painter2D p, Vector2 c, float inner, float outer, float angle)
        {
            float rad = angle * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            p.BeginPath();
            p.MoveTo(c + dir * Mathf.Max(0, inner - 1f));
            p.LineTo(c + dir * outer);
            p.Stroke();
        }

        protected override int HitTest(Vector2 local)
        {
            if (!TryGetPlotRect(out var rect) || _data.Count == 0) return -1;
            Geometry(rect, out var c, out float radius, out float inner);
            var d = local - c;
            float dist = d.magnitude;
            if (dist < inner || dist > radius + HoverGrow) return -1;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            float rel = Mathf.Repeat(angle - StartAngle, 360f);
            float span = Span * Mathf.Clamp01(_sweep[0]);
            if (rel > span) return -1;
            float sum = 0;
            for (int i = 0; i < _data.Count; i++) sum += Mathf.Max(0, _values[i]);
            if (sum <= 0) return -1;
            float a = 0;
            for (int i = 0; i < _data.Count; i++)
            {
                a += Mathf.Max(0, _values[i]) / sum * span;
                if (rel <= a) return i;
            }
            return -1;
        }

        protected override bool FillTooltip(int index, ChartTooltip tooltip, ref Vector2 anchor)
        {
            if (index >= _data.Count) return false;
            double total = _data.Total;
            double v = _data.Values[index];
            tooltip.Begin(null);
            tooltip.AddRow(Palette.Series(index), _data.Labels[index], ChartFormat.Display(v));
            if (total > 0) tooltip.AddRow(new Color(0, 0, 0, 0), "Share", ChartFormat.Percent(System.Math.Max(0, v) / total));
            return true;
        }

        protected override void OnHoverChanged() => Legend.Highlight(HoverIndex);
    }

    /// <summary>
    /// RadialChart: one concentric ring per label (first outermost) over a faint track, each swept
    /// in proportion to the largest value, as react-ui does. Rings sweep in and re-flow on change.
    /// </summary>
    public sealed class RadialChartElement : ChartElement
    {
        private readonly SliceData _data = new SliceData();
        private readonly ChartAnimator _values;
        private readonly ChartAnimator _max;
        private bool _maxSeeded;

        public RadialChartElement() : base("oui-chart--radial")
        {
            _values = CreateAnimator(0.7f);
            _max = CreateAnimator(0.5f);
            _max.SetCount(1);
            _max.Seed(0, 1f);
            RegisterCallback<GeometryChangedEvent>(e => SetLegendSide(e.newRect.width >= 440f));
            SetPlotHeight(240f);
        }

        public SliceData Data => _data;
        public override bool HasData => _data.HasData;
        public float DisplayedValue(int index) => _values[index];

        protected override void Apply(Props props)
        {
            _data.Read(props);
            int n = _data.Count;
            _values.SetCount(n, 0f);
            float max = 0f;
            for (int i = 0; i < n; i++)
            {
                float v = Mathf.Max(0f, (float)_data.Values[i]);
                _values.SetTarget(i, v);
                max = Mathf.Max(max, v);
            }
            Commit(_values);
            if (max > 0 && !_maxSeeded)
            {
                _max.Seed(0, max);
                _maxSeeded = true;
            }
            else if (max > 0)
            {
                _max.SetTarget(0, max);
                Commit(_max);
            }
            Legend.SetCount(n);
            for (int i = 0; i < n; i++) Legend.SetItem(i, _data.Labels[i], i, ChartFormat.Display(_data.Values[i]));
        }

        private void Ring(Rect rect, int i, out Vector2 c, out float mid, out float width)
        {
            c = rect.center;
            float radius = Mathf.Max(8f, Mathf.Min(rect.width, rect.height) * 0.5f - 10f);
            int n = Mathf.Max(1, _data.Count);
            float pitch = Mathf.Min((radius * 0.72f) / n, 30f);
            width = Mathf.Max(2f, pitch - 5f);
            mid = radius - width * 0.5f - i * pitch;
        }

        protected override void Paint(Painter2D p, Rect rect)
        {
            float max = Mathf.Max(0.0001f, _max[0]);
            for (int i = 0; i < _data.Count; i++)
            {
                Ring(rect, i, out var c, out float mid, out float width);
                if (mid <= width * 0.5f) break;
                StrokeArc(p, c, mid, -90f, 269.99f, width, Palette.Track);
                float frac = Mathf.Clamp01(_values[i] / max);
                if (frac <= 0.001f) continue;
                var color = Palette.Series(i);
                if (HoverIndex >= 0 && HoverIndex != i) color = ChartPalette.WithAlpha(color, 0.45f);
                StrokeArc(p, c, mid, -90f, -90f + 359.99f * frac, width, color);
            }
        }

        protected override int HitTest(Vector2 local)
        {
            if (!TryGetPlotRect(out var rect)) return -1;
            for (int i = 0; i < _data.Count; i++)
            {
                Ring(rect, i, out var c, out float mid, out float width);
                float d = (local - c).magnitude;
                if (Mathf.Abs(d - mid) <= width * 0.5f + 2f) return i;
            }
            return -1;
        }

        protected override bool FillTooltip(int index, ChartTooltip tooltip, ref Vector2 anchor)
        {
            if (index >= _data.Count) return false;
            tooltip.Begin(null);
            tooltip.AddRow(Palette.Series(index), _data.Labels[index], ChartFormat.Display(_data.Values[index]));
            return true;
        }

        protected override void OnHoverChanged() => Legend.Highlight(HoverIndex);
    }

    /// <summary>
    /// SingleStackedBarChart: one horizontal bar split into rounded segments with a legend of
    /// values and shares. Fills in from the left on first draw; segments re-flow on change.
    /// </summary>
    public sealed class SingleStackedBarElement : ChartElement
    {
        private const float BarHeight = 22f;
        private const float Gap = 2f;

        private readonly SliceData _data = new SliceData();
        private readonly ChartAnimator _values;
        private readonly ChartAnimator _sweep;
        private bool _swept;

        public SingleStackedBarElement() : base("oui-chart--stacked-bar")
        {
            _values = CreateAnimator(0.6f);
            _sweep = CreateAnimator(0.8f);
            _sweep.SetCount(1);
            _sweep.Seed(0, 1f);
            SetPlotHeight(BarHeight + 8f);
        }

        public SliceData Data => _data;
        public override bool HasData => _data.HasData;
        public float DisplayedValue(int index) => _values[index];

        protected override void Apply(Props props)
        {
            _data.Read(props);
            int n = _data.Count;
            _values.SetCount(n, 0f);
            for (int i = 0; i < n; i++) _values.SetTarget(i, Mathf.Max(0f, (float)_data.Values[i]));
            Commit(_values);
            double total = _data.Total;
            if (!_swept && total > 0)
            {
                _swept = true;
                _sweep.Seed(0, AnimationsEnabled ? 0f : 1f);
                _sweep.SetTarget(0, 1f);
                Commit(_sweep);
            }
            Legend.SetCount(n);
            for (int i = 0; i < n; i++)
            {
                double v = _data.Values[i];
                // Negative values draw no slice (Total counts positives only), so their share is 0 %.
                Legend.SetItem(i, _data.Labels[i], i, ChartFormat.Display(v), total > 0 ? ChartFormat.Percent(System.Math.Max(0, v) / total) : null);
            }
        }

        private Rect BarRect(Rect rect) => new Rect(rect.xMin, rect.center.y - BarHeight * 0.5f, rect.width, BarHeight);

        protected override void Paint(Painter2D p, Rect rect)
        {
            var bar = BarRect(rect);
            FillRoundedRect(p, bar, 6f, Palette.Track);
            float sum = 0;
            for (int i = 0; i < _data.Count; i++) sum += _values[i];
            if (sum <= 0.0001f) return;
            float width = bar.width * Mathf.Clamp01(_sweep[0]);
            float x = bar.xMin;
            for (int i = 0; i < _data.Count; i++)
            {
                float w = _values[i] / sum * width;
                if (w > 0.5f)
                {
                    var seg = new Rect(x, bar.yMin, Mathf.Max(0.5f, w - (i < _data.Count - 1 ? Gap : 0f)), bar.height);
                    var color = Palette.Series(i);
                    if (HoverIndex >= 0 && HoverIndex != i) color = ChartPalette.WithAlpha(color, 0.45f);
                    FillRoundedRect(p, seg, 6f, color);
                }
                x += w;
            }
        }

        protected override int HitTest(Vector2 local)
        {
            if (!TryGetPlotRect(out var rect)) return -1;
            var bar = BarRect(rect);
            if (local.y < bar.yMin - 4 || local.y > bar.yMax + 4) return -1;
            float sum = 0;
            for (int i = 0; i < _data.Count; i++) sum += _values[i];
            if (sum <= 0) return -1;
            float x = bar.xMin;
            for (int i = 0; i < _data.Count; i++)
            {
                x += _values[i] / sum * bar.width * Mathf.Clamp01(_sweep[0]);
                if (local.x <= x) return i;
            }
            return -1;
        }

        protected override bool FillTooltip(int index, ChartTooltip tooltip, ref Vector2 anchor)
        {
            if (index >= _data.Count) return false;
            double total = _data.Total;
            double v = _data.Values[index];
            tooltip.Begin(null);
            tooltip.AddRow(Palette.Series(index), _data.Labels[index], ChartFormat.Display(v));
            if (total > 0) tooltip.AddRow(new Color(0, 0, 0, 0), "Share", ChartFormat.Percent(System.Math.Max(0, v) / total));
            return true;
        }

        protected override void OnHoverChanged() => Legend.Highlight(HoverIndex);
    }
}
