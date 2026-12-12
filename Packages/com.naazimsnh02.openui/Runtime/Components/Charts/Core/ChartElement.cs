using System.Collections.Generic;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// Base of every chart: a plot drawn with <see cref="Painter2D"/> in
    /// <c>generateVisualContent</c>, axis labels and legend items as child <see cref="Label"/>s,
    /// a hover <see cref="ChartTooltip"/> and theme colors from <see cref="ChartPalette"/>.
    /// <para>
    /// Streaming: <see cref="SetProps"/> runs on every chunk. It only reads data, retargets
    /// <see cref="ChartAnimator"/>s and updates label text; the plot repaints via
    /// <c>MarkDirtyRepaint</c>. Animations step on the element's scheduler, so new values grow
    /// from what is on screen (bars grow, lines extend, slices sweep), however often data changes.
    /// </para>
    /// </summary>
    public abstract class ChartElement : VisualElement
    {
        public const string UssClassName = "oui-chart";
        public const string LegendSideClassName = "oui-chart--legend-side";

        /// <summary>Global switch, e.g. for screenshots. When false, values jump to their targets.</summary>
        public static bool AnimationsEnabled = true;

        protected readonly ChartPalette Palette = new ChartPalette();
        protected readonly VisualElement Body;
        protected readonly VisualElement Plot;
        protected readonly ChartLegend Legend;
        protected readonly ChartTooltip Tooltip;

        private readonly Label _empty;
        private readonly List<ChartAnimator> _animators = new List<ChartAnimator>();
        private IVisualElementScheduledItem _tick;
        private Vector2 _pointer;
        private bool _pointerInside;

        protected ChartElement(string modifierClassName)
        {
            AddToClassList(UssClassName);
            if (!string.IsNullOrEmpty(modifierClassName)) AddToClassList(modifierClassName);
            OpenUITheme.AddStyleSheet(this, "OpenUI/charts");

            Body = new VisualElement { name = "chart-body" };
            Body.AddToClassList(UssClassName + "__body");
            Add(Body);

            Plot = new VisualElement { name = "chart-plot" };
            Plot.AddToClassList(UssClassName + "__plot");
            Plot.generateVisualContent += OnGenerateVisualContent;
            Body.Add(Plot);

            Legend = new ChartLegend();
            Legend.SetCount(0);
            Body.Add(Legend);

            _empty = new Label("No data available") { pickingMode = PickingMode.Ignore };
            _empty.AddToClassList(UssClassName + "__empty");
            _empty.style.display = DisplayStyle.None;
            Plot.Add(_empty);

            Tooltip = new ChartTooltip();
            Add(Tooltip);

            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyle);
            RegisterCallback<AttachToPanelEvent>(_ => StartLoop());
            Plot.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                OnPlotResized();
                LayoutLabels();
                Plot.MarkDirtyRepaint();
            });
            Plot.RegisterCallback<PointerMoveEvent>(e =>
            {
                _pointerInside = true;
                _pointer = Plot.WorldToLocal(e.position);
                RefreshHover();
            });
            Plot.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                _pointerInside = false;
                SetHover(-1);
            });
        }

        /// <summary>True while the answer that drew this chart is still arriving.</summary>
        public bool IsStreaming { get; private set; }

        /// <summary>Index of the hovered category, slice or point; -1 when none.</summary>
        public int HoverIndex { get; private set; } = -1;

        /// <summary>True while any value is still moving toward its target.</summary>
        public bool IsAnimating
        {
            get
            {
                foreach (var a in _animators) if (a.IsAnimating) return true;
                return false;
            }
        }

        /// <summary>Whether the chart has anything to draw.</summary>
        public abstract bool HasData { get; }

        /// <summary>The legend (for tests and host styling).</summary>
        public ChartLegend LegendElement => Legend;

        /// <summary>The tooltip (for tests and host styling).</summary>
        public ChartTooltip TooltipElement => Tooltip;

        /// <summary>The plot surface (for tests and host styling).</summary>
        public VisualElement PlotElement => Plot;

        /// <summary>Reads props and retargets the animation. Cheap; called on every streamed chunk.</summary>
        public void SetProps(Props props, bool isStreaming)
        {
            IsStreaming = isStreaming;
            Apply(props);
            bool empty = !HasData && !isStreaming;
            var display = empty ? DisplayStyle.Flex : DisplayStyle.None;
            if (_empty.style.display != display) _empty.style.display = display;
            Legend.Recolor(Palette);
            LayoutLabels();
            Plot.MarkDirtyRepaint();
            if (_pointerInside) RefreshHover();
            StartLoop();
        }

        /// <summary>Advances animations by <paramref name="seconds"/>; the scheduler calls this every frame.</summary>
        public void Advance(float seconds)
        {
            bool any = false;
            foreach (var a in _animators) any |= a.Step(seconds);
            LayoutLabels();
            Plot.MarkDirtyRepaint();
            if (_pointerInside) RefreshHover();
            if (!any) _tick?.Pause();
        }

        /// <summary>Jumps every animation to its target.</summary>
        public void FinishAnimations()
        {
            foreach (var a in _animators) a.Finish();
            LayoutLabels();
            Plot.MarkDirtyRepaint();
        }

        /// <summary>Stops the frame loop (the element is being unmounted).</summary>
        public void Stop()
        {
            _tick?.Pause();
            Tooltip.Hide();
        }

        /// <summary>Extracts data from props and sets animation targets.</summary>
        protected abstract void Apply(Props props);

        /// <summary>Draws the plot. <paramref name="rect"/> is the plot's content rect.</summary>
        protected abstract void Paint(Painter2D p, Rect rect);

        /// <summary>Positions label children for the current plot size and animated values.</summary>
        protected virtual void LayoutLabels() { }

        protected virtual void OnPlotResized() { }

        /// <summary>The hovered item at a plot-local position, or -1.</summary>
        protected virtual int HitTest(Vector2 local) => -1;

        /// <summary>Fills the tooltip for <paramref name="index"/> and returns its anchor in plot coordinates.</summary>
        protected virtual bool FillTooltip(int index, ChartTooltip tooltip, ref Vector2 anchor) => false;

        /// <summary>Hover changed: e.g. highlight a legend item.</summary>
        protected virtual void OnHoverChanged() { }

        protected ChartAnimator CreateAnimator(float duration = 0.55f)
        {
            var a = new ChartAnimator(duration);
            _animators.Add(a);
            return a;
        }

        /// <summary>Commits a retarget pass, animated unless animations are off.</summary>
        protected static void Commit(ChartAnimator a) => a.Commit(AnimationsEnabled);

        /// <summary>The plot content rect, or false while it has no size yet.</summary>
        protected bool TryGetPlotRect(out Rect rect)
        {
            rect = Plot.contentRect;
            return rect.width > 1 && rect.height > 1 && !float.IsNaN(rect.width) && !float.IsNaN(rect.height);
        }

        protected void SetPlotHeight(float height)
        {
            var h = new StyleLength(height);
            if (Plot.style.height != h) Plot.style.height = h;
        }

        protected void SetLegendSide(bool side) => EnableInClassList(LegendSideClassName, side);

        private void OnGenerateVisualContent(MeshGenerationContext mgc)
        {
            if (!TryGetPlotRect(out var rect)) return;
            var p = mgc.painter2D;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Butt;
            Paint(p, rect);
        }

        private void OnCustomStyle(CustomStyleResolvedEvent e)
        {
            if (!Palette.Resolve(e.customStyle)) return;
            Legend.Recolor(Palette);
            Plot.MarkDirtyRepaint();
        }

        private void StartLoop()
        {
            if (!IsAnimating || panel == null) return;
            if (_tick == null) _tick = schedule.Execute(OnTick).Every(16);
            else _tick.Resume();
        }

        private void OnTick(TimerState ts)
        {
            float dt = Mathf.Clamp(ts.deltaTime / 1000f, 0.001f, 0.1f);
            Advance(dt);
        }

        private void RefreshHover()
        {
            SetHover(HitTest(_pointer));
        }

        private void SetHover(int index)
        {
            if (index != HoverIndex)
            {
                HoverIndex = index;
                OnHoverChanged();
                Plot.MarkDirtyRepaint();
            }
            if (index < 0)
            {
                Tooltip.Hide();
                return;
            }
            var anchor = _pointer;
            if (!FillTooltip(index, Tooltip, ref anchor))
            {
                Tooltip.Hide();
                return;
            }
            var inChart = Plot.ChangeCoordinatesTo(this, anchor);
            Tooltip.ShowAt(inChart, new Rect(0, 0, layout.width, layout.height));
        }

        /// <summary>Test seam: hovers a plot-local position as a pointer would.</summary>
        public void SimulateHover(Vector2 plotLocal)
        {
            _pointerInside = true;
            _pointer = plotLocal;
            RefreshHover();
        }

        // ---- Painter helpers ----------------------------------------------------------------

        /// <summary>
        /// A bar from <paramref name="baseline"/> to <paramref name="end"/> along one axis with the
        /// far end rounded. Vertical bars: x0..x1 across, baseline/end are y. Horizontal: swapped.
        /// </summary>
        protected static void FillBar(Painter2D p, float x0, float x1, float baseline, float end, float radius, bool vertical, Color color)
        {
            var outline = s_barOutline;
            BarOutline(outline, x0, x1, baseline, end, radius);
            if (outline.Count < 3) return;
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(Pt(outline[0].x, outline[0].y, vertical));
            for (int i = 1; i < outline.Count; i++) p.LineTo(Pt(outline[i].x, outline[i].y, vertical));
            p.ClosePath();
            p.Fill();
        }

        private static readonly List<Vector2> s_barOutline = new List<Vector2>();
        private const int CornerSteps = 5;

        /// <summary>
        /// The outline of a bar from <paramref name="baseline"/> to <paramref name="end"/> across
        /// [<paramref name="x0"/>, <paramref name="x1"/>] (x: across the bar, y: along the value axis),
        /// rounded at the <paramref name="end"/> corners. Corners are short polylines rather than
        /// <c>ArcTo</c>, and the radius is reduced so that no edge has zero length: a bar shorter or
        /// narrower than its corners (while it grows in, or a small value) is a plain rectangle, so the
        /// fill never produces slivers or stray anti-aliased pixels. Empty when there is nothing to draw.
        /// </summary>
        public static void BarOutline(List<Vector2> points, float x0, float x1, float baseline, float end, float radius)
        {
            points.Clear();
            float len = Mathf.Abs(end - baseline);
            if (len < 0.25f || x1 - x0 < 0.25f) return;
            float dir = Mathf.Sign(end - baseline);
            float r = Mathf.Min(radius, (x1 - x0) * 0.5f - 0.25f, len - 0.25f);
            points.Add(new Vector2(x0, baseline));
            if (r < 0.75f)
            {
                points.Add(new Vector2(x0, end));
                points.Add(new Vector2(x1, end));
                points.Add(new Vector2(x1, baseline));
                return;
            }
            points.Add(new Vector2(x0, end - dir * r));
            Corner(points, new Vector2(x0 + r, end - dir * r), new Vector2(0f, dir), new Vector2(1f, 0f), r);
            Corner(points, new Vector2(x1 - r, end - dir * r), new Vector2(1f, 0f), new Vector2(0f, -dir), r);
            points.Add(new Vector2(x1, baseline));
        }

        /// <summary>Quarter circle around <paramref name="center"/> from <c>center - v*r</c> to <c>center + u*r</c> (u: incoming direction, v: outgoing).</summary>
        private static void Corner(List<Vector2> points, Vector2 center, Vector2 u, Vector2 v, float r)
        {
            for (int k = 0; k <= CornerSteps; k++)
            {
                if (k == 0 && points.Count > 0 && (points[points.Count - 1] - (center - v * r)).sqrMagnitude < 0.0001f) continue;
                float t = k * (Mathf.PI * 0.5f) / CornerSteps;
                points.Add(center + r * (-v * Mathf.Cos(t) + u * Mathf.Sin(t)));
            }
        }

        private static Vector2 Pt(float a, float b, bool vertical) => vertical ? new Vector2(a, b) : new Vector2(b, a);

        protected static void FillRect(Painter2D p, Rect r, Color color)
        {
            if (r.width <= 0 || r.height <= 0) return;
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
            p.Fill();
        }

        /// <summary>A rectangle with all four corners rounded.</summary>
        protected static void FillRoundedRect(Painter2D p, Rect r, float radius, Color color)
        {
            if (r.width < 0.25f || r.height < 0.25f) return;
            float rad = Mathf.Min(radius, r.width * 0.5f, r.height * 0.5f);
            if (rad < 0.5f)
            {
                FillRect(p, r, color);
                return;
            }
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin + rad, r.yMin));
            p.LineTo(new Vector2(r.xMax - rad, r.yMin));
            p.ArcTo(new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMin + rad), rad);
            p.LineTo(new Vector2(r.xMax, r.yMax - rad));
            p.ArcTo(new Vector2(r.xMax, r.yMax), new Vector2(r.xMax - rad, r.yMax), rad);
            p.LineTo(new Vector2(r.xMin + rad, r.yMax));
            p.ArcTo(new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMax - rad), rad);
            p.LineTo(new Vector2(r.xMin, r.yMin + rad));
            p.ArcTo(new Vector2(r.xMin, r.yMin), new Vector2(r.xMin + rad, r.yMin), rad);
            p.ClosePath();
            p.Fill();
        }

        protected static void StrokeLine(Painter2D p, Vector2 a, Vector2 b, Color color, float width = 1f)
        {
            p.strokeColor = color;
            p.lineWidth = width;
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }

        protected static void FillCircle(Painter2D p, Vector2 c, float r, Color color)
        {
            if (r <= 0.1f) return;
            p.fillColor = color;
            p.BeginPath();
            p.Arc(c, r, Angle.Degrees(0), Angle.Degrees(360));
            p.ClosePath();
            p.Fill();
        }

        /// <summary>A ring or pie sector between two angles (degrees, 0 = 3 o'clock, clockwise).</summary>
        protected static void FillSector(Painter2D p, Vector2 c, float inner, float outer, float a0, float a1, Color color)
        {
            if (a1 - a0 < 0.05f || outer <= 0) return;
            p.fillColor = color;
            p.BeginPath();
            if (inner <= 0.5f)
            {
                p.MoveTo(c);
                p.Arc(c, outer, Angle.Degrees(a0), Angle.Degrees(a1));
            }
            else
            {
                p.Arc(c, outer, Angle.Degrees(a0), Angle.Degrees(a1));
                p.Arc(c, inner, Angle.Degrees(a1), Angle.Degrees(a0), ArcDirection.CounterClockwise);
            }
            p.ClosePath();
            p.Fill();
        }

        /// <summary>A rounded-cap arc band, for radial bars and tracks.</summary>
        protected static void StrokeArc(Painter2D p, Vector2 c, float radius, float a0, float a1, float width, Color color)
        {
            if (a1 - a0 < 0.05f || radius <= 0) return;
            p.strokeColor = color;
            p.lineWidth = width;
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.Arc(c, radius, Angle.Degrees(a0), Angle.Degrees(a1));
            p.Stroke();
            p.lineCap = LineCap.Butt;
        }
    }
}
