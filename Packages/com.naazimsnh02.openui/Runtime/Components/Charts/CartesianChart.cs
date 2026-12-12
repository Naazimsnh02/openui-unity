using System.Collections.Generic;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Charts
{
    public enum CartesianKind
    {
        Bar,
        HorizontalBar,
        Line,
        Area,
    }

    /// <summary>
    /// BarChart, HorizontalBarChart, LineChart and AreaChart: categories on one axis, a nice
    /// linear value scale on the other, gridlines, axis titles, legend and a hover tooltip.
    /// Bars grow from the baseline, lines and areas extend to the right as points arrive, and the
    /// value axis rescales smoothly when a new maximum streams in.
    /// </summary>
    public sealed class CartesianChartElement : ChartElement
    {
        private const float BarRadius = 4f;
        private const float DefaultHeight = 260f;
        /// <summary>At most this many category labels exist; denser axes label every k-th category.</summary>
        public const int MaxCategoryLabels = 64;
        /// <summary>HorizontalBarChart grows a row per category up to this plot height.</summary>
        public const float MaxHorizontalHeight = 1600f;

        private readonly CartesianKind _kind;
        private readonly CategoricalData _data = new CategoricalData();
        private readonly List<ChartAnimator> _values = new List<ChartAnimator>();
        private readonly ChartAnimator _domain;
        private readonly ChartAnimator _reveal;
        private readonly LabelPool _valueLabels;
        private readonly LabelPool _categoryLabels;
        private readonly Label _categoryTitle;
        private readonly Label _valueTitle;

        private NiceScale _scale = NiceScale.Create(0, 1, 5);
        private bool _domainHasData;
        private bool _stacked;
        private CurveType _curve = CurveType.Natural;
        private float _lastPlotWidth = 480f;

        // Geometry of the last layout pass (plot-local).
        private Rect _inner;
        private float _band;
        private int _labelInterval = 1;
        private bool _wrapLabels;
        private float _widestLabel;

        // Paint buffers, reused every frame.
        private readonly List<Vector2> _points = new List<Vector2>();
        private readonly List<Vector2> _poly = new List<Vector2>();
        private readonly List<Vector2> _clip = new List<Vector2>();
        private readonly List<Vector2> _lowerPoints = new List<Vector2>();
        private readonly List<Vector2> _lowerPoly = new List<Vector2>();
        private readonly List<Vector2> _lowerClip = new List<Vector2>();
        private float[] _stackBase = new float[16];

        public CartesianChartElement(CartesianKind kind)
            : base("oui-chart--" + kind.ToString().ToLowerInvariant())
        {
            _kind = kind;
            _domain = CreateAnimator(0.5f);
            _domain.SetCount(2);
            _domain.Seed(0, 0);
            _domain.Seed(1, 1);
            _reveal = CreateAnimator(0.8f);
            _valueLabels = new LabelPool(Plot, "oui-chart__value-label");
            _categoryLabels = new LabelPool(Plot, IsHorizontal ? "oui-chart__category-label--side" : "oui-chart__category-label");
            _categoryTitle = Axis.CreateTitle(Plot, IsHorizontal ? "oui-chart__axis-title--y" : "oui-chart__axis-title--x");
            _valueTitle = Axis.CreateTitle(Plot, IsHorizontal ? "oui-chart__axis-title--x" : "oui-chart__axis-title--y");
            SetPlotHeight(DefaultHeight);
        }

        public CartesianKind Kind => _kind;
        public CategoricalData Data => _data;
        public bool Stacked => _stacked;
        public CurveType Curve => _curve;
        public NiceScale Scale => _scale;

        /// <summary>Category label elements currently in use (bounded by <see cref="MaxCategoryLabels"/>).</summary>
        public int CategoryLabelCount => _categoryLabels.Count;

        public override bool HasData => _data.HasData;

        private bool IsHorizontal => _kind == CartesianKind.HorizontalBar;
        private bool IsBar => _kind == CartesianKind.Bar || _kind == CartesianKind.HorizontalBar;

        /// <summary>The value drawn now for series <paramref name="series"/> at category <paramref name="index"/>.</summary>
        public float DisplayedValue(int series, int index) =>
            series >= 0 && series < _values.Count ? _values[series][index] : 0f;

        /// <summary>The animated domain [min, max] of the value axis.</summary>
        public Vector2 DisplayedDomain => new Vector2(_domain[0], _domain[1]);

        /// <summary>How far each line is drawn, in category units.</summary>
        public float DisplayedReveal(int series) => _reveal[series];

        protected override void Apply(Props props)
        {
            _data.Read(props);
            var variant = props.String("variant");
            if (IsBar)
            {
                _stacked = variant == "stacked";
            }
            else
            {
                _curve = variant == "linear" ? CurveType.Linear : variant == "step" ? CurveType.Step : CurveType.Natural;
                _stacked = _kind == CartesianKind.Area && _data.SeriesCount > 1;
            }

            Axis.SetTitle(_categoryTitle, props.String("xLabel"));
            Axis.SetTitle(_valueTitle, props.String("yLabel"));

            int seriesCount = _data.SeriesCount, n = _data.CategoryCount;
            while (_values.Count < seriesCount) _values.Add(CreateAnimator(0.55f));
            int oldReveal = _reveal.Count;
            _reveal.SetCount(seriesCount, 0f);

            for (int s = 0; s < seriesCount; s++)
            {
                var series = _data.Series(s);
                var anim = _values[s];
                int old = anim.Count;
                // Points past the last one drawn so far are new, even if their slot existed as a gap.
                float prevLast = s < oldReveal ? _reveal.Target(s) : -1f;
                anim.SetCount(n, 0f);
                int last = -1;
                for (int i = 0; i < n; i++)
                {
                    double v = series.Value(i);
                    bool present = !double.IsNaN(v);
                    if (present) last = i;
                    if (IsBar || _stacked)
                    {
                        anim.SetTarget(i, present ? (float)v : 0f);
                    }
                    else if (present)
                    {
                        // Lines extend through the reveal; a new point appears in place.
                        if (i >= old || i > prevLast) anim.Seed(i, (float)v);
                        else anim.SetTarget(i, (float)v);
                    }
                    else if ((i >= old || i > prevLast) && i > 0)
                    {
                        anim.Seed(i, anim[i - 1]);
                    }
                }
                Commit(anim);
                if (!IsBar)
                {
                    if (s >= oldReveal && !AnimationsEnabled) _reveal.Seed(s, last);
                    _reveal.SetTarget(s, Mathf.Max(0, last));
                }
            }
            if (!IsBar) Commit(_reveal);
            for (int s = seriesCount; s < _values.Count; s++) _values[s].SetCount(0);

            if (IsHorizontal)
            {
                int rowsPerCategory = _stacked ? 1 : Mathf.Max(1, seriesCount);
                float row = Mathf.Max(30f, rowsPerCategory * 14f + 12f);
                float height = Mathf.Max(140f, n * row + 34f + (string.IsNullOrEmpty(_valueTitle.text) ? 0 : 18f));
                SetPlotHeight(Mathf.Min(height, MaxHorizontalHeight));
            }
            else
            {
                var h = props.Number("height");
                SetPlotHeight(h.HasValue && h.Value >= 80 && h.Value <= 2000 ? (float)h.Value : DefaultHeight);
            }

            RecomputeScale();

            // Category labels are pooled by visible slot in LayoutLabels (never one per category).
            _widestLabel = 0;
            foreach (var l in _data.Labels) _widestLabel = Mathf.Max(_widestLabel, ChartFormat.EstimateWidth(l));

            Legend.SetCount(seriesCount);
            for (int s = 0; s < seriesCount; s++) Legend.SetItem(s, _data.Series(s).Name, s);
        }

        protected override void OnPlotResized()
        {
            if (TryGetPlotRect(out var r) && Mathf.Abs(r.width - _lastPlotWidth) > 1f)
            {
                _lastPlotWidth = r.width;
                if (IsHorizontal) RecomputeScale();
            }
        }

        private void RecomputeScale()
        {
            int seriesCount = _data.SeriesCount, n = _data.CategoryCount;
            double lo = double.MaxValue, hi = double.MinValue;
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                double pos = 0, neg = 0;
                for (int s = 0; s < seriesCount; s++)
                {
                    double v = _data.Series(s).Value(i);
                    if (double.IsNaN(v)) continue;
                    any = true;
                    if (_stacked)
                    {
                        if (v >= 0) pos += v;
                        else neg += v;
                    }
                    else
                    {
                        if (v < lo) lo = v;
                        if (v > hi) hi = v;
                    }
                }
                if (_stacked)
                {
                    if (neg < lo) lo = neg;
                    if (pos > hi) hi = pos;
                }
            }
            if (!any)
            {
                lo = 0;
                hi = 0;
            }

            float plotLength = IsHorizontal
                ? _lastPlotWidth * 0.6f
                : (Plot.style.height.value.value > 0 ? Plot.style.height.value.value : DefaultHeight) - 40f;
            int ticks = IsHorizontal
                ? Mathf.Clamp(Mathf.FloorToInt(plotLength / 70f), 2, 8)
                : Mathf.Clamp(Mathf.FloorToInt(plotLength / Axis.MinTickSpacing), 2, 10);
            _scale = NiceScale.Create(lo, hi, ticks);

            if (any && !_domainHasData)
            {
                // First real data: the axis appears at its scale and the marks grow into it.
                _domain.Seed(0, (float)_scale.Min);
                _domain.Seed(1, (float)_scale.Max);
                _domainHasData = true;
            }
            else
            {
                _domain.SetTarget(0, (float)_scale.Min);
                _domain.SetTarget(1, (float)_scale.Max);
                Commit(_domain);
            }

            int count = _scale.TickCount;
            _valueLabels.SetCount(count);
            for (int t = 0; t < count; t++) _valueLabels.SetText(t, ChartFormat.Tick(_scale.Tick(t)));
        }

        // ---- Layout ---------------------------------------------------------------------------

        private void ComputeGeometry(Rect rect)
        {
            int n = Mathf.Max(1, _data.CategoryCount);
            float valueAxisWidth = Mathf.Max(16f, Axis.MaxTickWidth(_scale)) + Axis.LabelGap;
            bool hasCategoryTitle = _categoryTitle.style.display == DisplayStyle.Flex;
            bool hasValueTitle = _valueTitle.style.display == DisplayStyle.Flex;

            if (IsHorizontal)
            {
                float maxLabel = _widestLabel;
                float catWidth = Mathf.Clamp(maxLabel + 4f, 24f, Mathf.Min(220f, rect.width * 0.38f));
                float left = rect.xMin + (hasCategoryTitle ? 20f : 0f) + catWidth + Axis.LabelGap;
                float right = rect.xMax - 14f;
                float top = rect.yMin + 4f;
                float bottom = rect.yMax - Axis.LabelHeight - 6f - (hasValueTitle ? 18f : 0f);
                _inner = Rect.MinMaxRect(left, top, Mathf.Max(left + 1, right), Mathf.Max(top + 1, bottom));
                _band = _inner.height / n;
                _labelInterval = Mathf.Max(1, Mathf.CeilToInt(Axis.LabelHeight / Mathf.Max(0.01f, _band)));
                _labelInterval = Mathf.Max(_labelInterval, Mathf.CeilToInt(n / (float)MaxCategoryLabels));
                _wrapLabels = false;
                return;
            }

            float l0 = rect.xMin + (hasValueTitle ? 20f : 0f) + valueAxisWidth;
            float r0 = rect.xMax - 8f;
            float band = Mathf.Max(1f, (r0 - l0) / n);
            float widest = _widestLabel;
            _labelInterval = 1;
            _wrapLabels = false;
            if (widest + 6f > band)
            {
                if (widest <= band * 1.9f && band >= 36f) _wrapLabels = true;
                else _labelInterval = Mathf.Max(1, Mathf.CeilToInt((Mathf.Min(widest, 110f) + 10f) / band));
            }
            _labelInterval = Mathf.Max(_labelInterval, Mathf.CeilToInt(n / (float)MaxCategoryLabels));
            if (_labelInterval > 1) _wrapLabels = false;
            float labelRow = _wrapLabels ? 30f : Axis.LabelHeight;
            float t0 = rect.yMin + 10f;
            float b0 = rect.yMax - labelRow - 6f - (hasCategoryTitle ? 18f : 0f);
            _inner = Rect.MinMaxRect(l0, t0, Mathf.Max(l0 + 1, r0), Mathf.Max(t0 + 1, b0));
            _band = _inner.width / n;
        }

        private float ValueToPx(float v)
        {
            float lo = _domain[0], hi = _domain[1];
            return IsHorizontal
                ? NiceScale.Map(v, lo, hi, _inner.xMin, _inner.xMax)
                : NiceScale.Map(v, lo, hi, _inner.yMax, _inner.yMin);
        }

        private float CategoryCenter(int i) =>
            IsHorizontal ? _inner.yMin + _band * (i + 0.5f) : _inner.xMin + _band * (i + 0.5f);

        protected override void LayoutLabels()
        {
            if (!TryGetPlotRect(out var rect)) return;
            ComputeGeometry(rect);

            int ticks = _valueLabels.Count;
            for (int t = 0; t < ticks; t++)
            {
                float px = ValueToPx((float)_scale.Tick(t));
                if (IsHorizontal)
                {
                    bool visible = px >= _inner.xMin - 1 && px <= _inner.xMax + 1;
                    _valueLabels.Place(t, px - 30f, _inner.yMax + 6f, 60f, visible);
                }
                else
                {
                    bool visible = px >= _inner.yMin - 1 && px <= _inner.yMax + 1;
                    float w = _inner.xMin - Axis.LabelGap - rect.xMin;
                    _valueLabels.Place(t, rect.xMin, px - Axis.LabelHeight * 0.5f, Mathf.Max(8f, w), visible);
                    _valueLabels[t].EnableInClassList("oui-chart__value-label--right", true);
                }
            }

            // One pooled label per shown category (every _labelInterval-th), capped by MaxCategoryLabels.
            int n = _data.CategoryCount;
            int interval = Mathf.Max(1, _labelInterval);
            int shown = n == 0 ? 0 : (n - 1) / interval + 1;
            _categoryLabels.SetCount(shown);
            for (int k = 0; k < shown; k++)
            {
                int i = k * interval;
                _categoryLabels.SetText(k, _data.Labels[i]);
                float c = CategoryCenter(i);
                if (IsHorizontal)
                {
                    float w = _inner.xMin - Axis.LabelGap - (rect.xMin + (_categoryTitle.style.display == DisplayStyle.Flex ? 20f : 0f));
                    _categoryLabels.Place(k, _inner.xMin - Axis.LabelGap - w, c - Axis.LabelHeight * 0.5f, Mathf.Max(8f, w));
                }
                else
                {
                    float w = Mathf.Max(20f, _band * interval - 4f);
                    _categoryLabels.Place(k, c - w * 0.5f, _inner.yMax + 6f, w);
                    _categoryLabels[k].EnableInClassList("oui-chart__category-label--wrap", _wrapLabels);
                }
            }

            if (IsHorizontal)
            {
                PlaceVerticalTitle(_categoryTitle, rect);
                Axis.Place(_valueTitle, _inner.xMin, rect.yMax - 16f, _inner.width);
            }
            else
            {
                PlaceVerticalTitle(_valueTitle, rect);
                Axis.Place(_categoryTitle, _inner.xMin, rect.yMax - 16f, _inner.width);
            }
        }

        private void PlaceVerticalTitle(Label title, Rect rect)
        {
            float length = Mathf.Max(20f, _inner.height);
            Axis.Place(title, rect.xMin + 8f - length * 0.5f, _inner.center.y - 8f, length);
        }

        // ---- Paint ----------------------------------------------------------------------------

        protected override void Paint(Painter2D p, Rect rect)
        {
            ComputeGeometry(rect);
            DrawGrid(p);
            int n = _data.CategoryCount;
            if (n == 0) return;
            if (HoverIndex >= 0 && HoverIndex < n && IsBar)
            {
                float c0 = CategoryCenter(HoverIndex) - _band * 0.5f;
                var band = IsHorizontal
                    ? new Rect(_inner.xMin, c0, _inner.width, _band)
                    : new Rect(c0, _inner.yMin, _band, _inner.height);
                FillRect(p, band, Palette.Hover);
            }
            switch (_kind)
            {
                case CartesianKind.Bar:
                case CartesianKind.HorizontalBar:
                    DrawBars(p);
                    break;
                case CartesianKind.Line:
                    DrawCrosshair(p);
                    DrawLines(p);
                    DrawHoverDots(p);
                    break;
                case CartesianKind.Area:
                    DrawCrosshair(p);
                    DrawAreas(p);
                    DrawHoverDots(p);
                    break;
            }
        }

        private void DrawGrid(Painter2D p)
        {
            int ticks = _scale.TickCount;
            for (int t = 0; t < ticks; t++)
            {
                float px = Mathf.Round(ValueToPx((float)_scale.Tick(t))) + 0.5f;
                if (IsHorizontal)
                {
                    if (px < _inner.xMin - 1 || px > _inner.xMax + 1) continue;
                    StrokeLine(p, new Vector2(px, _inner.yMin), new Vector2(px, _inner.yMax), Palette.Grid);
                }
                else
                {
                    if (px < _inner.yMin - 1 || px > _inner.yMax + 1) continue;
                    StrokeLine(p, new Vector2(_inner.xMin, px), new Vector2(_inner.xMax, px), Palette.Grid);
                }
            }
        }

        private void DrawBars(Painter2D p)
        {
            int seriesCount = _data.SeriesCount, n = _data.CategoryCount;
            if (seriesCount == 0) return;
            float group = _band * (seriesCount > 1 && !_stacked ? 0.78f : 0.62f);
            float zero = ValueToPx(0f);
            bool vertical = !IsHorizontal;

            if (_stacked)
            {
                float barW = Mathf.Min(group, 64f);
                for (int i = 0; i < n; i++)
                {
                    float c = CategoryCenter(i);
                    int topPos = -1, topNeg = -1;
                    for (int s = 0; s < seriesCount; s++)
                    {
                        float v = _values[s][i];
                        if (v > 0.0001f) topPos = s;
                        else if (v < -0.0001f) topNeg = s;
                    }
                    float pos = 0, neg = 0;
                    for (int s = 0; s < seriesCount; s++)
                    {
                        float v = _values[s][i];
                        if (Mathf.Abs(v) <= 0.0001f) continue;
                        float from = v > 0 ? pos : neg;
                        float to = from + v;
                        if (v > 0) pos = to;
                        else neg = to;
                        bool top = s == (v > 0 ? topPos : topNeg);
                        float a = ValueToPx(from), b = ValueToPx(to);
                        if (!top) b -= Mathf.Sign(b - a) * Mathf.Min(1f, Mathf.Abs(b - a) * 0.5f); // 1px seam
                        FillBar(p, c - barW * 0.5f, c + barW * 0.5f, a, b, top ? BarRadius : 0f, vertical, Palette.Series(s));
                    }
                }
                return;
            }

            const float gap = 3f;
            float barSize = Mathf.Min((group - gap * (seriesCount - 1)) / seriesCount, 48f);
            barSize = Mathf.Max(1f, barSize);
            float total = barSize * seriesCount + gap * (seriesCount - 1);
            for (int i = 0; i < n; i++)
            {
                float start = CategoryCenter(i) - total * 0.5f;
                for (int s = 0; s < seriesCount; s++)
                {
                    float x0 = start + s * (barSize + gap);
                    float v = _values[s][i];
                    float end = ValueToPx(v);
                    if (Mathf.Abs(end - zero) < 0.25f) continue;
                    FillBar(p, x0, x0 + barSize, zero, end, BarRadius, vertical, Palette.Series(s));
                }
            }
        }

        private void DrawCrosshair(Painter2D p)
        {
            if (HoverIndex < 0 || HoverIndex >= _data.CategoryCount) return;
            float x = Mathf.Round(CategoryCenter(HoverIndex)) + 0.5f;
            StrokeLine(p, new Vector2(x, _inner.yMin), new Vector2(x, _inner.yMax), Palette.Crosshair);
        }

        private float RevealX(int s) => _inner.xMin + _band * (0.5f + _reveal[s]) + 0.5f;

        private void DrawLines(Painter2D p)
        {
            int n = _data.CategoryCount;
            for (int s = 0; s < _data.SeriesCount; s++)
            {
                var series = _data.Series(s);
                var color = Palette.Series(s);
                float revealX = RevealX(s);
                int i = 0;
                while (i < n)
                {
                    while (i < n && double.IsNaN(series.Value(i))) i++;
                    _points.Clear();
                    while (i < n && !double.IsNaN(series.Value(i)))
                    {
                        _points.Add(new Vector2(CategoryCenter(i), ValueToPx(_values[s][i])));
                        i++;
                    }
                    if (_points.Count == 0) break;
                    if (_points[0].x > revealX) break;
                    if (_points.Count == 1)
                    {
                        FillCircle(p, _points[0], 3f, color);
                        continue;
                    }
                    _poly.Clear();
                    Curves.Flatten(_points, _curve, _poly);
                    _clip.Clear();
                    Curves.ClipX(_poly, revealX, _clip);
                    StrokePolyline(p, _clip, color, 2f);
                }
            }
        }

        private void DrawAreas(Painter2D p)
        {
            int n = _data.CategoryCount;
            int seriesCount = _data.SeriesCount;
            if (_stackBase.Length < n) _stackBase = new float[Mathf.NextPowerOfTwo(n)];
            for (int i = 0; i < n; i++) _stackBase[i] = 0f;
            float zero = ValueToPx(0f);

            for (int s = 0; s < seriesCount; s++)
            {
                var series = _data.Series(s);
                var color = Palette.Series(s);
                var fill = ChartPalette.WithAlpha(color, 0.22f);
                float revealX = RevealX(s);

                if (_stacked)
                {
                    _points.Clear();
                    _lowerPoints.Clear();
                    for (int i = 0; i < n; i++)
                    {
                        float x = CategoryCenter(i);
                        float lower = _stackBase[i];
                        float upper = lower + _values[s][i];
                        _lowerPoints.Add(new Vector2(x, ValueToPx(lower)));
                        _points.Add(new Vector2(x, ValueToPx(upper)));
                        _stackBase[i] = upper;
                    }
                    DrawAreaBand(p, revealX, fill, color, true);
                    continue;
                }

                int k = 0;
                while (k < n)
                {
                    while (k < n && double.IsNaN(series.Value(k))) k++;
                    _points.Clear();
                    _lowerPoints.Clear();
                    while (k < n && !double.IsNaN(series.Value(k)))
                    {
                        float x = CategoryCenter(k);
                        _points.Add(new Vector2(x, ValueToPx(_values[s][k])));
                        _lowerPoints.Add(new Vector2(x, zero));
                        k++;
                    }
                    if (_points.Count == 0 || _points[0].x > revealX) break;
                    if (_points.Count == 1)
                    {
                        FillCircle(p, _points[0], 3f, color);
                        continue;
                    }
                    DrawAreaBand(p, revealX, fill, color, false);
                }
            }
        }

        private void DrawAreaBand(Painter2D p, float revealX, Color fill, Color stroke, bool curvedLower)
        {
            _poly.Clear();
            Curves.Flatten(_points, _curve, _poly);
            _clip.Clear();
            Curves.ClipX(_poly, revealX, _clip);
            if (_clip.Count < 2) return;

            _lowerPoly.Clear();
            Curves.Flatten(_lowerPoints, curvedLower ? _curve : CurveType.Linear, _lowerPoly);
            _lowerClip.Clear();
            Curves.ClipX(_lowerPoly, revealX, _lowerClip);

            p.fillColor = fill;
            p.BeginPath();
            p.MoveTo(_clip[0]);
            for (int i = 1; i < _clip.Count; i++) p.LineTo(_clip[i]);
            for (int i = _lowerClip.Count - 1; i >= 0; i--) p.LineTo(_lowerClip[i]);
            p.ClosePath();
            p.Fill();
            StrokePolyline(p, _clip, stroke, 2f);
        }

        private void DrawHoverDots(Painter2D p)
        {
            int i = HoverIndex;
            if (i < 0 || i >= _data.CategoryCount) return;
            float x = CategoryCenter(i);
            float stack = 0f;
            for (int s = 0; s < _data.SeriesCount; s++)
            {
                if (s < _reveal.Count && _reveal[s] < i - 0.01f) continue;
                double raw = _data.Series(s).Value(i);
                float v = _values[s][i];
                if (_stacked)
                {
                    stack += v;
                    v = stack;
                }
                else if (double.IsNaN(raw)) continue;
                var c = new Vector2(x, ValueToPx(v));
                FillCircle(p, c, 5f, Palette.Surface);
                FillCircle(p, c, 3.5f, Palette.Series(s));
            }
        }

        private static void StrokePolyline(Painter2D p, List<Vector2> pts, Color color, float width)
        {
            if (pts.Count < 2) return;
            p.strokeColor = color;
            p.lineWidth = width;
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.MoveTo(pts[0]);
            for (int i = 1; i < pts.Count; i++) p.LineTo(pts[i]);
            p.Stroke();
            p.lineCap = LineCap.Butt;
        }

        // ---- Hover ----------------------------------------------------------------------------

        protected override int HitTest(Vector2 local)
        {
            int n = _data.CategoryCount;
            if (n == 0 || _band <= 0) return -1;
            if (local.x < _inner.xMin || local.x > _inner.xMax || local.y < _inner.yMin || local.y > _inner.yMax) return -1;
            float offset = IsHorizontal ? local.y - _inner.yMin : local.x - _inner.xMin;
            return Mathf.Clamp(Mathf.FloorToInt(offset / _band), 0, n - 1);
        }

        protected override bool FillTooltip(int index, ChartTooltip tooltip, ref Vector2 anchor)
        {
            if (index >= _data.CategoryCount) return false;
            tooltip.Begin(_data.Labels[index]);
            for (int s = 0; s < _data.SeriesCount; s++)
            {
                var series = _data.Series(s);
                tooltip.AddRow(Palette.Series(s), series.Name, ChartFormat.Display(series.Value(index)));
            }
            if (IsHorizontal) anchor = new Vector2(anchor.x, CategoryCenter(index));
            else anchor = new Vector2(CategoryCenter(index) + _band * 0.25f, anchor.y);
            return true;
        }
    }
}
