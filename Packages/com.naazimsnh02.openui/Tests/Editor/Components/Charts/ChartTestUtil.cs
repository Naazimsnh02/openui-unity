using OpenUI.Components;
using OpenUI.Components.Charts;
using OpenUI.Lang;
using UnityEngine.UIElements;

namespace OpenUI.UIToolkit.Tests.Charts
{
    /// <summary>Hand-built element trees and lookups for chart tests.</summary>
    internal static class ChartTestUtil
    {
        public static OuiObject Obj(params (string, object)[] props)
        {
            var o = new OuiObject();
            foreach (var (k, v) in props) o[k] = v;
            return o;
        }

        public static OuiList List(params object[] items) => new OuiList(items ?? new object[] { null });

        public static ElementNode El(string type, params (string, object)[] props) =>
            new ElementNode { TypeName = type, Props = Obj(props) };

        public static ElementNode Named(string id, string type, params (string, object)[] props) =>
            new ElementNode { TypeName = type, StatementId = id, ComponentId = id, Props = Obj(props) };

        public static ElementNode Series(string name, params object[] values) =>
            El("Series", ("category", name), ("values", List(values)));

        public static ElementNode Slice(string name, double value) =>
            El("Slice", ("category", name), ("value", value));

        public static ElementNode Point(double x, object y, object z = null) =>
            z == null ? El("Point", ("x", x), ("y", y)) : El("Point", ("x", x), ("y", y), ("z", z));

        public static ElementNode ScatterSeries(string name, params ElementNode[] points) =>
            El("ScatterSeries", ("name", name), ("points", List(points)));

        public static OpenUIView View()
        {
            return new OpenUIView
            {
                Components = StandardLibrary.CreateRegistry(),
                ShowDiagnostics = false,
                AnimateEntries = false,
            };
        }

        public static ChartComponent Component(OpenUIView view, string id) => view.Tree.Find(id) as ChartComponent;

        public static T Chart<T>(OpenUIView view, string id) where T : ChartElement =>
            (Component(view, id)?.Chart) as T;
    }
}
