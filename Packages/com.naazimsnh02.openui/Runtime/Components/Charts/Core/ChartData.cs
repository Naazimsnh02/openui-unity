using System.Collections.Generic;
using System.Globalization;
using OpenUI.Lang;
using OpenUI.UIToolkit;

namespace OpenUI.Components.Charts
{
    /// <summary>One <c>Series(category, values)</c>. Missing and null values are NaN (a gap).</summary>
    public sealed class SeriesData
    {
        public string Name = "";
        public readonly List<double> Values = new List<double>();

        public double Value(int index) => index >= 0 && index < Values.Count ? Values[index] : double.NaN;
    }

    /// <summary>
    /// Data of a 2D chart: category labels and series, read from <c>labels</c> and <c>series</c>
    /// props. Accepts <c>Series</c> elements, and the tabular form upstream also accepts
    /// (<c>labels</c> = column names, <c>series</c> = rows whose first cell is the category).
    /// Objects are reused across reads.
    /// </summary>
    public sealed class CategoricalData
    {
        public readonly List<string> Labels = new List<string>();
        private readonly List<SeriesData> _series = new List<SeriesData>();

        public int SeriesCount { get; private set; }
        public int CategoryCount => Labels.Count;
        public bool HasData => Labels.Count > 0 && SeriesCount > 0;

        public SeriesData Series(int index) => _series[index];

        public void Read(Props props)
        {
            Labels.Clear();
            SeriesCount = 0;
            var labels = props.List("labels");
            var series = props.List("series");

            if (series.Count > 0 && series[0] is OuiList)
            {
                // Tabular: labels are column names (first is the category column), series are rows.
                for (int c = 1; c < labels.Count; c++) Next().Name = ChartValues.Text(labels[c]);
                foreach (var rowObj in series)
                {
                    if (!(rowObj is OuiList row) || row.Count == 0) continue;
                    Labels.Add(ChartValues.Text(row[0]));
                    for (int s = 0; s < SeriesCount; s++)
                        _series[s].Values.Add(s + 1 < row.Count ? ChartValues.Number(row[s + 1]) : double.NaN);
                }
                return;
            }

            foreach (var l in labels) Labels.Add(ChartValues.Text(l));
            foreach (var node in props.Elements("series"))
            {
                var sp = new Props(node.Props);
                var s = Next();
                s.Name = sp.String("category", "");
                foreach (var v in sp.List("values")) s.Values.Add(ChartValues.Number(v));
            }
        }

        private SeriesData Next()
        {
            if (SeriesCount == _series.Count) _series.Add(new SeriesData());
            var s = _series[SeriesCount++];
            s.Name = "";
            s.Values.Clear();
            return s;
        }
    }

    /// <summary>
    /// Data of a 1D chart: <c>labels</c> and <c>values</c>, or (upstream's legacy form) a list of
    /// <c>Slice(category, value)</c> elements in <c>labels</c>. A value still missing while the
    /// answer streams counts as 0, so its slice sweeps in when it arrives.
    /// </summary>
    public sealed class SliceData
    {
        public readonly List<string> Labels = new List<string>();
        public readonly List<double> Values = new List<double>();

        public int Count => Labels.Count;
        public bool HasData => Labels.Count > 0;

        public double Total
        {
            get
            {
                double t = 0;
                foreach (var v in Values) if (v > 0) t += v;
                return t;
            }
        }

        public void Read(Props props)
        {
            Labels.Clear();
            Values.Clear();
            var slices = props.Elements("labels");
            if (slices.Count > 0)
            {
                foreach (var node in slices)
                {
                    var sp = new Props(node.Props);
                    Labels.Add(sp.String("category", ""));
                    Values.Add(Clean(ChartValues.Number(sp.Raw("value"))));
                }
                return;
            }
            var labels = props.List("labels");
            var values = props.List("values");
            for (int i = 0; i < labels.Count; i++)
            {
                Labels.Add(ChartValues.Text(labels[i]));
                Values.Add(i < values.Count ? Clean(ChartValues.Number(values[i])) : 0);
            }
        }

        private static double Clean(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0 : v;
    }

    public struct ScatterPoint
    {
        public double X, Y, Z;
        public bool HasZ;
    }

    public sealed class ScatterSeriesData
    {
        public string Name = "";
        public readonly List<ScatterPoint> Points = new List<ScatterPoint>();
    }

    /// <summary>
    /// Data of a scatter chart from <c>datasets: ScatterSeries[]</c>, each with <c>points: Point[]</c>.
    /// A point is skipped until both x and y arrive; a bad z only drops the bubble size.
    /// </summary>
    public sealed class ScatterData
    {
        private readonly List<ScatterSeriesData> _series = new List<ScatterSeriesData>();

        public int SeriesCount { get; private set; }
        public ScatterSeriesData Series(int index) => _series[index];

        public bool HasData
        {
            get
            {
                for (int i = 0; i < SeriesCount; i++) if (_series[i].Points.Count > 0) return true;
                return false;
            }
        }

        public void Read(Props props)
        {
            SeriesCount = 0;
            foreach (var node in props.Elements("datasets"))
            {
                if (SeriesCount == _series.Count) _series.Add(new ScatterSeriesData());
                var s = _series[SeriesCount++];
                s.Points.Clear();
                var sp = new Props(node.Props);
                s.Name = sp.String("name", "");
                foreach (var pn in sp.Elements("points"))
                {
                    var pp = new Props(pn.Props);
                    double x = ChartValues.Number(pp.Raw("x"));
                    double y = ChartValues.Number(pp.Raw("y"));
                    if (double.IsNaN(x) || double.IsNaN(y)) continue;
                    double z = ChartValues.Number(pp.Raw("z"));
                    s.Points.Add(new ScatterPoint { X = x, Y = y, Z = double.IsNaN(z) ? 0 : z, HasZ = !double.IsNaN(z) });
                }
            }
        }
    }

    /// <summary>Lenient conversions for chart data that may still be streaming in.</summary>
    public static class ChartValues
    {
        /// <summary>
        /// Values beyond this magnitude are treated as missing: geometry is built in float, and
        /// anything near float.MaxValue overflows to Infinity/NaN in the scale math.
        /// </summary>
        public const double MaxMagnitude = 1e30;

        /// <summary>
        /// A finite number, or NaN for null, missing, text, non-finite or out-of-range
        /// (|v| &gt; <see cref="MaxMagnitude"/>) values. Booleans plot as 1 and 0.
        /// </summary>
        public static double Number(object v)
        {
            double d;
            switch (v)
            {
                case double x: d = x; break;
                case float f: d = f; break;
                case int i: d = i; break;
                case long l: d = l; break;
                case decimal m: d = (double)m; break;
                case bool b: d = b ? 1 : 0; break;
                case string s:
                    if (!double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return double.NaN;
                    break;
                default: return double.NaN;
            }
            return double.IsNaN(d) || double.IsInfinity(d) || System.Math.Abs(d) > MaxMagnitude ? double.NaN : d;
        }

        /// <summary>Label text; numbers print the way JavaScript prints them.</summary>
        public static string Text(object v)
        {
            switch (v)
            {
                case null: return "";
                case string s: return s;
                case double d: return Props.FormatNumber(d);
                case float f: return Props.FormatNumber(f);
                case int i: return i.ToString(CultureInfo.InvariantCulture);
                case long l: return l.ToString(CultureInfo.InvariantCulture);
                case bool b: return b ? "true" : "false";
                case decimal m: return Props.FormatNumber((double)m);
                default: return System.Convert.ToString(v, CultureInfo.InvariantCulture);
            }
        }
    }
}
