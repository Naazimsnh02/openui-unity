using System.Collections.Generic;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// RadarChart: a polygon grid with one spoke per label, one translucent polygon per series.
    /// Series grow out from the center and morph when values change.
    /// </summary>
    public sealed class RadarChartElement : ChartElement
    {
        private const int GridLevels = 5;

        private readonly CategoricalData _data = new CategoricalData();
        private readonly List<ChartAnimator> _values = new List<ChartAnimator>();
        private readonly ChartAnimator _max;
        private readonly LabelPool _axisLabels;
        private readonly List<Vector2> _poly = new List<Vector2>();
        private bool _maxSeeded;

        public RadarChartElement() : base("oui-chart--radar")
        {
            _max = CreateAnimator(0.5f);
            _max.SetCount(1);
            _max.Seed(0, 1f);
            _axisLabels = new LabelPool(Plot, "oui-chart__radar-label");
            SetPlotHeight(300f);
        }

        public CategoricalData Data => _data;
        public override bool HasData => _data.HasData;
        public float DisplayedValue(int series, int index) => series < _values.Count ? _values[series][index] : 0f;

        protected override void Apply(Props props)
        {
            _data.Read(props);
            int seriesCount = _data.SeriesCount, n = _data.CategoryCount;
            while (_values.Count < seriesCount) _values.Add(CreateAnimator(0.6f));
            double max = 0;
            for (int s = 0; s < seriesCount; s++)
            {
                var anim = _values[s];
                anim.SetCount(n, 0f);
                for (int i = 0; i < n; i++)
                {
                    double v = _data.Series(s).Value(i);
                    float t = double.IsNaN(v) ? 0f : Mathf.Max(0f, (float)v);
                    anim.SetTarget(i, t);
                    if (t > max) max = t;
                }
                Commit(anim);
            }
            for (int s = seriesCount; s < _values.Count; s++) _values[s].SetCount(0);

            float niceMax = (float)NiceScale.Create(0, max, GridLevels).Max;
            if (max > 0 && !_maxSeeded)
            {
                _max.Seed(0, niceMax);
                _maxSeeded = true;
            }
            else if (max > 0)
            {
                _max.SetTarget(0, niceMax);
                Commit(_max);
            }

            _axisLabels.SetCount(n);
            for (int i = 0; i < n; i++) _axisLabels.SetText(i, _data.Labels[i]);
            Legend.SetCount(seriesCount);
            for (int s = 0; s < seriesCount; s++) Legend.SetItem(s, _data.Series(s).Name, s);
        }

        private void Geometry(Rect rect, out Vector2 c, out float radius)
        {
            c = rect.center;
            radius = Mathf.Max(10f, Mathf.Min(rect.width * 0.5f - 80f, rect.height * 0.5f - 22f));
        }

        private float AxisAngle(int i, int n) => (-90f + 360f * i / Mathf.Max(1, n)) * Mathf.Deg2Rad;

        private Vector2 PointAt(Vector2 c, float radius, int i, int n, float fraction)
        {
            float a = AxisAngle(i, n);
            return c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius * fraction);
        }

        protected override void LayoutLabels()
        {
            if (!TryGetPlotRect(out var rect)) return;
            Geometry(rect, out var c, out float radius);
            int n = _axisLabels.Count;
            const float width = 110f;
            for (int i = 0; i < n; i++)
            {
                var pt = PointAt(c, radius + 10f, i, n, 1f);
                float cos = Mathf.Cos(AxisAngle(i, n));
                var label = _axisLabels[i];
                bool center = Mathf.Abs(cos) < 0.2f;
                label.EnableInClassList("oui-chart__radar-label--center", center);
                label.EnableInClassList("oui-chart__radar-label--end", !center && cos < 0);
                float left = center ? pt.x - width * 0.5f : cos < 0 ? pt.x - width : pt.x;
                float sin = Mathf.Sin(AxisAngle(i, n));
                float top = pt.y - 8f + (center ? sin * 8f : 0f);
                _axisLabels.Place(i, left, top, width);
            }
        }

        protected override void Paint(Painter2D p, Rect rect)
        {
            Geometry(rect, out var c, out float radius);
            int n = _data.CategoryCount;
            if (n == 0) return;

            // Grid polygons and spokes.
            p.strokeColor = Palette.Grid;
            p.lineWidth = 1f;
            for (int level = 1; level <= GridLevels; level++)
            {
                float f = level / (float)GridLevels;
                p.BeginPath();
                p.MoveTo(PointAt(c, radius, 0, n, f));
                for (int i = 1; i < n; i++) p.LineTo(PointAt(c, radius, i, n, f));
                p.ClosePath();
                p.Stroke();
            }
            for (int i = 0; i < n; i++) StrokeLine(p, c, PointAt(c, radius, i, n, 1f), Palette.Grid);

            float max = Mathf.Max(0.0001f, _max[0]);
            for (int s = 0; s < _data.SeriesCount; s++)
            {
                var color = Palette.Series(s);
                _poly.Clear();
                for (int i = 0; i < n; i++) _poly.Add(PointAt(c, radius, i, n, Mathf.Clamp01(_values[s][i] / max)));
                if (n >= 3)
                {
                    p.fillColor = ChartPalette.WithAlpha(color, 0.16f);
                    p.BeginPath();
                    p.MoveTo(_poly[0]);
                    for (int i = 1; i < n; i++) p.LineTo(_poly[i]);
                    p.ClosePath();
                    p.Fill();
                }
                p.strokeColor = color;
                p.lineWidth = 2f;
                p.BeginPath();
                p.MoveTo(_poly[0]);
                for (int i = 1; i < n; i++) p.LineTo(_poly[i]);
                if (n >= 3) p.ClosePath();
                p.Stroke();
                if (HoverIndex >= 0 && HoverIndex < n)
                {
                    FillCircle(p, _poly[HoverIndex], 5f, Palette.Surface);
                    FillCircle(p, _poly[HoverIndex], 3.5f, color);
                }
            }
        }

        protected override int HitTest(Vector2 local)
        {
            int n = _data.CategoryCount;
            if (n == 0 || !TryGetPlotRect(out var rect)) return -1;
            Geometry(rect, out var c, out float radius);
            var d = local - c;
            if (d.magnitude > radius + 24f) return -1;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            float rel = Mathf.Repeat(angle + 90f + 180f / n, 360f);
            return Mathf.Clamp(Mathf.FloorToInt(rel / (360f / n)), 0, n - 1);
        }

        protected override bool FillTooltip(int index, ChartTooltip tooltip, ref Vector2 anchor)
        {
            if (index >= _data.CategoryCount) return false;
            tooltip.Begin(_data.Labels[index]);
            for (int s = 0; s < _data.SeriesCount; s++)
                tooltip.AddRow(Palette.Series(s), _data.Series(s).Name, ChartFormat.Display(_data.Series(s).Value(index)));
            return true;
        }
    }
}
