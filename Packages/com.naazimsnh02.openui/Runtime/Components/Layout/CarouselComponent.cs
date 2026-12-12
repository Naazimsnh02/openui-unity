using System.Collections.Generic;
using OpenUI.Lang;
using OpenUI.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components
{
    /// <summary>
    /// <c>Carousel(children: Component[][], variant?)</c>: a horizontal strip of fixed-width slides
    /// with previous/next buttons that glide one slide at a time. Each slide is its own slot, so
    /// slides stream in without disturbing the ones already shown.
    /// </summary>
    [OpenUIComponent("Carousel")]
    public sealed class CarouselComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-carousel";
        public const string ScrollUssClassName = UssClassName + "__scroll";
        public const string SlideUssClassName = UssClassName + "__slide";
        public const string SlideContentUssClassName = UssClassName + "__slide-content";
        public const string NavUssClassName = UssClassName + "__nav";
        public const string PrevUssClassName = NavUssClassName + "--prev";
        public const string NextUssClassName = NavUssClassName + "--next";

        private const float SlideStep = 292f; // slide width 280 + gap 12; refined from layout when available
        private const long GlideMs = 260;

        private readonly List<VisualElement> _slides = new List<VisualElement>();
        private readonly List<VisualElement> _slideContents = new List<VisualElement>();
        private ScrollView _scroll;
        private Button _prev;
        private Button _next;
        private IVisualElementScheduledItem _glide;

        public int SlideCount => _slides.Count;
        public VisualElement SlideAt(int i) => _slideContents[i];
        public ScrollView ScrollView => _scroll;
        public Button PrevButton => _prev;
        public Button NextButton => _next;

        protected override VisualElement Create(RenderContext ctx)
        {
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            OpenUITheme.AddStyleSheet(root, "OpenUI/layout");
            _scroll = new ScrollView(ScrollViewMode.Horizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
                mouseWheelScrollSize = 60,
            };
            _scroll.AddToClassList(ScrollUssClassName);
            root.Add(_scroll);

            _prev = new Button(() => Step(-1)) { text = "‹", tooltip = "Previous" };
            _prev.AddToClassList(NavUssClassName);
            _prev.AddToClassList(PrevUssClassName);
            _next = new Button(() => Step(1)) { text = "›", tooltip = "Next" };
            _next.AddToClassList(NavUssClassName);
            _next.AddToClassList(NextUssClassName);
            root.Add(_prev);
            root.Add(_next);

            _scroll.horizontalScroller.valueChanged += _ => UpdateNav();
            _scroll.RegisterCallback<GeometryChangedEvent>(_ => UpdateNav());
            _scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => UpdateNav());
            UpdateNav();
            return root;
        }

        protected override void Update(Props props, RenderContext ctx)
        {
            Root.EnableInClassList(UssClassName + "--sunk", props.String("variant") == "sunk");
            Root.EnableInClassList(UssClassName + "--card", props.String("variant") != "sunk");

            var slides = props.List("children");
            int count = 0;
            for (int i = 0; i < slides.Count; i++)
            {
                var value = slides[i];
                if (value == null) continue;
                if (count >= _slides.Count)
                {
                    var slide = new VisualElement();
                    slide.AddToClassList(SlideUssClassName);
                    var content = new VisualElement();
                    content.AddToClassList(SlideContentUssClassName);
                    content.AddToClassList(LayoutUtil.FlexClass);
                    content.AddToClassList(LayoutUtil.FlexClass + "--column");
                    content.AddToClassList("oui-gap-m");
                    slide.Add(content);
                    _slides.Add(slide);
                    _slideContents.Add(content);
                    _scroll.Add(slide);
                }
                ctx.RenderChildren(_slideContents[count], value);
                count++;
            }
            for (int k = _slides.Count - 1; k >= count; k--)
            {
                ctx.ClearChildren(_slideContents[k]);
                _slides[k].RemoveFromHierarchy();
                _slides.RemoveAt(k);
                _slideContents.RemoveAt(k);
            }
            UpdateNav();
        }

        /// <summary>Glides one slide left (-1) or right (+1).</summary>
        public void Step(int direction)
        {
            float step = SlideStep;
            if (_slides.Count > 1 && !float.IsNaN(_slides[1].layout.x) && _slides[1].layout.x > _slides[0].layout.x)
                step = _slides[1].layout.x - _slides[0].layout.x;
            float max = Mathf.Max(0, _scroll.horizontalScroller.highValue);
            float from = _scroll.scrollOffset.x;
            float target = Mathf.Clamp(Mathf.Round((from + direction * step) / step) * step, 0, max);
            if (max <= 0) target = Mathf.Max(0, from + direction * step);
            GlideTo(target);
        }

        private void GlideTo(float target)
        {
            _glide?.Pause();
            float from = _scroll.scrollOffset.x;
            long start = System.Environment.TickCount;
            if (_scroll.panel == null)
            {
                _scroll.scrollOffset = new Vector2(target, _scroll.scrollOffset.y);
                return;
            }
            _glide = _scroll.schedule.Execute(() =>
            {
                float t = Mathf.Clamp01((System.Environment.TickCount - start) / (float)GlideMs);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                _scroll.scrollOffset = new Vector2(Mathf.Lerp(from, target, eased), _scroll.scrollOffset.y);
                if (t >= 1f) _glide?.Pause();
            }).Every(16);
        }

        private void UpdateNav()
        {
            if (_scroll == null) return;
            float max = _scroll.horizontalScroller.highValue;
            float x = _scroll.scrollOffset.x;
            bool laidOut = !float.IsNaN(_scroll.layout.width) && _scroll.layout.width > 0;
            bool canPrev = laidOut && x > 1f;
            bool canNext = laidOut ? max - x > 1f : _slides.Count > 1;
            _prev.EnableInClassList(NavUssClassName + "--hidden", !canPrev);
            _next.EnableInClassList(NavUssClassName + "--hidden", !canNext);
            Root?.EnableInClassList(UssClassName + "--fade-left", canPrev);
            Root?.EnableInClassList(UssClassName + "--fade-right", canNext);
        }
    }
}
