using System;
using OpenUI.UIToolkit;
using UnityEngine.UIElements;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// Renderer for every chart: creates its <see cref="ChartElement"/> once and forwards each
    /// props change to <see cref="ChartElement.SetProps"/>, which updates it in place.
    /// </summary>
    public sealed class ChartComponent : OpenUIComponent
    {
        private readonly Func<ChartElement> _factory;

        public ChartComponent(Func<ChartElement> factory)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        public ChartElement Chart { get; private set; }

        protected override VisualElement Create(RenderContext ctx) => Chart = _factory();

        protected override void Update(Props props, RenderContext ctx) => Chart.SetProps(props, ctx.IsStreaming);

        protected override void OnUnmount() => Chart?.Stop();
    }

    /// <summary>
    /// <c>Series</c>, <c>Slice</c>, <c>ScatterSeries</c> and <c>Point</c> are data read by their
    /// parent chart. Placed on their own (e.g. in a Stack) they draw nothing, like react-ui.
    /// </summary>
    public sealed class ChartDataItemComponent : OpenUIComponent
    {
        public const string UssClassName = "oui-chart-data-item";

        protected override VisualElement Create(RenderContext ctx)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList(UssClassName);
            e.style.display = DisplayStyle.None;
            return e;
        }

        protected override void Update(Props props, RenderContext ctx) { }
    }
}
