using System.Collections.Generic;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// ScatterChart: one color per <c>ScatterSeries</c>, nice x and y scales with gridlines both
    /// ways, optional bubble size from <c>z</c>. New points pop in; axes rescale smoothly.
    /// </summary>
    public sealed class ScatterChartElement : ChartElement
    {
        private const float DotRadius = 5f;
        private const float MinBubble = 4f;
        private const float MaxBubble = 18f;

        private readonly ScatterData _data = new ScatterData();
        private readonly List<ChartAnimator> _grow = new List<ChartAnimator>();
        private readonly ChartAnimator _domain;
        private readonly LabelPool _xLabels;
        private readonly LabelPool _yLabels;
        private readonly Label _xTitle;
        private readonly Label _yTitle;
        private NiceScale _x = NiceScale.Create(0, 1, 5);
        private NiceScale _y = NiceScale.Create(0, 1, 5);
        private bool _domainSeeded;
        private double _zMax;
        private float _lastWidth = 480f;
        private Rect _inner;

        public ScatterChartElement() : base("oui-chart--scatter")
        {
            _domain = CreateAnimator(0.5f);
            _domain.SetCount(4);
            _domain.Seed(1, 1f);
            _domain.Seed(3, 1f);
            _xLabels = new LabelPool(Plot, "oui-chart__category-label");
            _yLabels = new LabelPool(Plot, "oui-chart__value-label");
            _xTitle = Axis.CreateTitle(Plot, "oui-chart__axis-title--x");
            _yTitle = Axis.CreateTitle(Plot, "oui-chart__axis-title--y");
            SetPlotHeight(280f);
        }

        public ScatterData Data => _data;
        public NiceScale XScale => _x;
        public NiceScale YScale => _y;
        public override bool HasData => _data.HasData;

        /// <summary>Size factor (0 to 1) of a point as drawn now.</summary>
        public float DisplayedGrowth(int series, int point) => series < _grow.Count ? _grow[series][point] : 0f;

        protected override void Apply(Props props)
        {
            _data.Read(props);
            Axis.SetTitle(_xTitle, props.String("xLabel"));
            Axis.SetTitle(_yTitle, props.String("yLabel"));

            int seriesCount = _data.SeriesCount;
            while (_grow.Count < seriesCount) _grow.Add(CreateAnimator(0.45f));
            double xLo = double.MaxValue, xHi = double.MinValue, yLo = double.MaxValue, yHi = double.MinValue;
            bool any = false;
            _zMax = 0;
            for (int s = 0; s < seriesCount; s++)
            {
                var pts = _data.Series(s).Points;
                _grow[s].SetCount(pts.Count, 0f);
                for (int i = 0; i < pts.Count; i++)
                {
                    _grow[s].SetTarget(i, 1f);
                    var pt = pts[i];
                    any = true;
                    if (pt.X < xLo) xLo = pt.X;
                    if (pt.X > xHi) xHi = pt.X;
                    if (pt.Y < yLo) yLo = pt.Y;
                    if (pt.Y > yHi) yHi = pt.Y;
                    if (pt.HasZ && pt.Z > _zMax) _zMax = pt.Z;
                }
                Commit(_grow[s]);
            }
            for (int s = seriesCount; s < _grow.Count; s++) _grow[s].SetCount(0);
            if (!any)
            {
                xLo = xHi = yLo = yHi = 0;
            }

            int xTicks = Mathf.Clamp(Mathf.FloorToInt(_lastWidth / 90f), 2, 8);
            _x = NiceScale.Create(xLo, xHi, xTicks);
            _y = NiceScale.Create(yLo, yHi, 6);
            if (any && !_domainSeeded)
            {
                _domainSeeded = true;
                _domain.Seed(0, (float)_x.Min);
                _domain.Seed(1, (float)_x.Max);
                _domain.Seed(2, (float)_y.Min);
                _domain.Seed(3, (float)_y.Max);
            }
            else
            {
                _domain.SetTarget(0, (float)_x.Min);
                _domain.SetTarget(1, (float)_x.Max);
                _domain.SetTarget(2, (float)_y.Min);
                _domain.SetTarget(3, (float)_y.Max);
                Commit(_domain);
            }

            _xLabels.SetCount(_x.TickCount);
            for (int t = 0; t < _x.TickCount; t++) _xLabels.SetText(t, ChartFormat.Tick(_x.Tick(t)));
            _yLabels.SetCount(_y.TickCount);
            for (int t = 0; t < _y.TickCount; t++) _yLabels.SetText(t, ChartFormat.Tick(_y.Tick(t)));

            Legend.SetCount(seriesCount);
            for (int s = 0; s < seriesCount; s++) Legend.SetItem(s, _data.Series(s).Name, s);
        }

        protected override void OnPlotResized()
        {
            if (TryGetPlotRect(out var r)) _lastWidth = r.width;
        }

        private void ComputeGeometry(Rect rect)
        {
            float yAxis = Mathf.Max(16f, Axis.MaxTickWidth(_y)) + Axis.LabelGap;
            bool yTitle = _yTitle.style.display == DisplayStyle.Flex;
            bool xTitle = _xTitle.style.display == DisplayStyle.Flex;
            float left = rect.xMin + (yTitle ? 20f : 0f) + yAxis;
            float right = rect.xMax - 16f;
            float top = rect.yMin + 10f;
            float bottom = rect.yMax - Axis.LabelHeight - 6f - (xTitle ? 18f : 0f);
            _inner = Rect.MinMaxRect(left, top, Mathf.Max(left + 1, right), Mathf.Max(top + 1, bottom));
        }

        private float X(double v) => NiceScale.Map(v, _domain[0], _domain[1], _inner.xMin, _inner.xMax);
        private float Y(double v) => NiceScale.Map(v, _domain[2], _domain[3], _inner.yMax, _inner.yMin);

        private float Radius(in ScatterPoint pt)
        {
            if (_zMax <= 0 || !pt.HasZ) return DotRadius;
            return MinBubble + (MaxBubble - MinBubble) * Mathf.Sqrt(Mathf.Clamp01((float)(pt.Z / _zMax)));
        }

        protected override void LayoutLabels()
        {
            if (!TryGetPlotRect(out var rect)) return;
            ComputeGeometry(rect);
            for (int t = 0; t < _xLabels.Count; t++)
            {
                float px = X(_x.Tick(t));
                _xLabels.Place(t, px - 30f, _inner.yMax + 6f, 60f, px >= _inner.xMin - 1 && px <= _inner.xMax + 1);
            }
            for (int t = 0; t < _yLabels.Count; t++)
            {
                float py = Y(_y.Tick(t));
                float w = Mathf.Max(8f, _inner.xMin - Axis.LabelGap - rect.xMin);
                _yLabels.Place(t, rect.xMin, py - Axis.LabelHeight * 0.5f, w, py >= _inner.yMin - 1 && py <= _inner.yMax + 1);
                _yLabels[t].EnableInClassList("oui-chart__value-label--right", true);
            }
            float length = Mathf.Max(20f, _inner.height);
            Axis.Place(_yTitle, rect.xMin + 8f - length * 0.5f, _inner.center.y - 8f, length);
            Axis.Place(_xTitle, _inner.xMin, rect.yMax - 16f, _inner.width);
        }

        protected override void Paint(Painter2D p, Rect rect)
        {
            ComputeGeometry(rect);
            for (int t = 0; t < _y.TickCount; t++)
            {
                float py = Mathf.Round(Y(_y.Tick(t))) + 0.5f;
                if (py < _inner.yMin - 1 || py > _inner.yMax + 1) continue;
                StrokeLine(p, new Vector2(_inner.xMin, py), new Vector2(_inner.xMax, py), Palette.Grid);
            }
            for (int t = 0; t < _x.TickCount; t++)
            {
                float px = Mathf.Round(X(_x.Tick(t))) + 0.5f;
                if (px < _inner.xMin - 1 || px > _inner.xMax + 1) continue;
                StrokeLine(p, new Vector2(px, _inner.yMin), new Vector2(px, _inner.yMax), Palette.Grid);
            }

            int offset = 0;
            for (int s = 0; s < _data.SeriesCount; offset += _data.Series(s).Points.Count, s++)
            {
                var pts = _data.Series(s).Points;
                var color = Palette.Series(s);
                var fill = ChartPalette.WithAlpha(color, 0.72f);
                for (int i = 0; i < pts.Count; i++)
                {
                    var pt = pts[i];
                    float r = Radius(pt) * _grow[s][i];
                    var c = new Vector2(X(pt.X), Y(pt.Y));
                    bool hovered = HoverIndex == offset + i;
                    if (hovered) FillCircle(p, c, r + 3f, ChartPalette.WithAlpha(color, 0.3f));
                    FillCircle(p, c, r, fill);
                    if (r > 1f)
                    {
                        p.strokeColor = color;
                        p.lineWidth = 1.25f;
                        p.BeginPath();
                        p.Arc(c, r, Angle.Degrees(0), Angle.Degrees(360));
                        p.ClosePath();
                        p.Stroke();
                    }
                }
            }
        }

        /// <summary>
        /// Hover index of a point: its position in the concatenation of all series (no packed
        /// bit fields, so series of any length round-trip).
        /// </summary>
        public int EncodePoint(int series, int point)
        {
            int offset = 0;
            for (int s = 0; s < series && s < _data.SeriesCount; s++) offset += _data.Series(s).Points.Count;
            return offset + point;
        }

        /// <summary>Inverse of <see cref="EncodePoint"/>; false when the index is out of range.</summary>
        public bool TryDecodePoint(int index, out int series, out int point)
        {
            series = point = -1;
            if (index < 0) return false;
            for (int s = 0; s < _data.SeriesCount; s++)
            {
                int count = _data.Series(s).Points.Count;
                if (index < count)
                {
                    series = s;
                    point = index;
                    return true;
                }
                index -= count;
            }
            return false;
        }

        protected override int HitTest(Vector2 local)
        {
            int best = -1;
            float bestD = float.MaxValue;
            int offset = 0;
            for (int s = 0; s < _data.SeriesCount; offset += _data.Series(s).Points.Count, s++)
            {
                var pts = _data.Series(s).Points;
                for (int i = 0; i < pts.Count; i++)
                {
                    var pt = pts[i];
                    float d = (new Vector2(X(pt.X), Y(pt.Y)) - local).magnitude;
                    float reach = Mathf.Max(Radius(pt) + 4f, 10f);
                    if (d <= reach && d < bestD)
                    {
                        bestD = d;
                        best = offset + i;
                    }
                }
            }
            return best;
        }

        protected override bool FillTooltip(int index, ChartTooltip tooltip, ref Vector2 anchor)
        {
            if (!TryDecodePoint(index, out int s, out int i)) return false;
            var series = _data.Series(s);
            var pt = series.Points[i];
            var color = Palette.Series(s);
            tooltip.Begin(series.Name);
            tooltip.AddRow(color, string.IsNullOrEmpty(_xTitle.text) ? "x" : _xTitle.text, ChartFormat.Display(pt.X));
            tooltip.AddRow(color, string.IsNullOrEmpty(_yTitle.text) ? "y" : _yTitle.text, ChartFormat.Display(pt.Y));
            if (pt.HasZ) tooltip.AddRow(color, "z", ChartFormat.Display(pt.Z));
            anchor = new Vector2(X(pt.X), Y(pt.Y));
            return true;
        }
    }
}
