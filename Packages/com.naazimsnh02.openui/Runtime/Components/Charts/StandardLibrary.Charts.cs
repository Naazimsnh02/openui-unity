using OpenUI.Components.Charts;
using OpenUI.UIToolkit;

namespace OpenUI.Components
{
    public static partial class StandardLibrary
    {
        /// <summary>The 13 chart components: 9 charts drawn with Painter2D and 4 data items.</summary>
        static partial void RegisterCharts(ComponentRegistry registry)
        {
            registry.Register("BarChart", () => new ChartComponent(() => new CartesianChartElement(CartesianKind.Bar)));
            registry.Register("HorizontalBarChart", () => new ChartComponent(() => new CartesianChartElement(CartesianKind.HorizontalBar)));
            registry.Register("LineChart", () => new ChartComponent(() => new CartesianChartElement(CartesianKind.Line)));
            registry.Register("AreaChart", () => new ChartComponent(() => new CartesianChartElement(CartesianKind.Area)));
            registry.Register("RadarChart", () => new ChartComponent(() => new RadarChartElement()));
            registry.Register("PieChart", () => new ChartComponent(() => new PieChartElement()));
            registry.Register("RadialChart", () => new ChartComponent(() => new RadialChartElement()));
            registry.Register("SingleStackedBarChart", () => new ChartComponent(() => new SingleStackedBarElement()));
            registry.Register("ScatterChart", () => new ChartComponent(() => new ScatterChartElement()));

            registry.Register("Series", () => new ChartDataItemComponent());
            registry.Register("Slice", () => new ChartDataItemComponent());
            registry.Register("ScatterSeries", () => new ChartDataItemComponent());
            registry.Register("Point", () => new ChartDataItemComponent());
        }
    }
}
