using System;
using System.Globalization;

namespace OpenUI.Components.Charts
{
    /// <summary>
    /// A linear axis domain with "nice" round ticks (1, 2, 2.5, 5 x 10^k), like d3's
    /// <c>scale.nice()</c>. Immutable; compute a new one when the data changes.
    /// </summary>
    public readonly struct NiceScale
    {
        public readonly double Min;
        public readonly double Max;
        public readonly double Step;

        public NiceScale(double min, double max, double step)
        {
            Min = min;
            Max = max;
            Step = step;
        }

        /// <summary>Number of ticks from <see cref="Min"/> to <see cref="Max"/> inclusive.</summary>
        public int TickCount => Step > 0 ? (int)Math.Round((Max - Min) / Step) + 1 : 1;

        /// <summary>The i-th tick, rounded so 0.1 + 0.2 prints as 0.3.</summary>
        public double Tick(int i) => RoundToStep(Min + i * Step, Step);

        /// <summary>
        /// A domain covering [<paramref name="lo"/>, <paramref name="hi"/>] with about
        /// <paramref name="targetTicks"/> ticks. With <paramref name="includeZero"/> the domain
        /// always contains 0 (bar and area baselines). Empty or degenerate input gives [0, 1].
        /// </summary>
        public static NiceScale Create(double lo, double hi, int targetTicks, bool includeZero = true)
        {
            if (double.IsNaN(lo) || double.IsInfinity(lo) || double.IsNaN(hi) || double.IsInfinity(hi) || lo > hi)
            {
                lo = 0;
                hi = 0;
            }
            if (includeZero)
            {
                lo = Math.Min(lo, 0);
                hi = Math.Max(hi, 0);
            }
            if (hi - lo <= 0)
            {
                if (hi == 0) hi = 1;
                else
                {
                    // One distinct value: pad around it.
                    double pad = Math.Abs(hi) * 0.5;
                    lo = includeZero && lo >= 0 ? 0 : lo - pad;
                    hi += pad;
                }
            }
            targetTicks = Math.Max(2, targetTicks);
            double step = NiceStep((hi - lo) / (targetTicks - 1));
            double min = Math.Floor(lo / step + 1e-9) * step;
            double max = Math.Ceiling(hi / step - 1e-9) * step;
            if (max <= min) max = min + step;
            return new NiceScale(RoundToStep(min, step), RoundToStep(max, step), step);
        }

        /// <summary>The smallest of 1, 2, 2.5, 5, 10 x 10^k that is at least <paramref name="rough"/>.</summary>
        public static double NiceStep(double rough)
        {
            if (!(rough > 0) || double.IsInfinity(rough)) return 1;
            double mag = Math.Pow(10, Math.Floor(Math.Log10(rough)));
            double norm = rough / mag;
            double nice = norm <= 1.0000001 ? 1 : norm <= 2.0000001 ? 2 : norm <= 2.5000001 ? 2.5 : norm <= 5.0000001 ? 5 : 10;
            return nice * mag;
        }

        /// <summary>Maps <paramref name="value"/> from [min, max] to [from, to] (to may be less than from).</summary>
        public static float Map(double value, double min, double max, float from, float to)
        {
            double span = max - min;
            if (span == 0) return from;
            return (float)(from + (value - min) / span * (to - from));
        }

        private static double RoundToStep(double v, double step)
        {
            if (step <= 0) return v;
            int decimals = Math.Max(0, Math.Min(12, (int)Math.Ceiling(-Math.Log10(step)) + 2));
            double r = Math.Round(v, decimals);
            return r == 0 ? 0 : r; // no "-0"
        }
    }

    /// <summary>Number text for charts. Invariant culture throughout.</summary>
    public static class ChartFormat
    {
        /// <summary>Compact axis tick text: 1.5K, 2M, 0.25, -40.</summary>
        public static string Tick(double v)
        {
            double a = Math.Abs(v);
            if (a >= 1e12) return Trim(v / 1e12) + "T";
            if (a >= 1e9) return Trim(v / 1e9) + "B";
            if (a >= 1e6) return Trim(v / 1e6) + "M";
            if (a >= 1e3) return Trim(v / 1e3) + "K";
            return Trim(v);
        }

        /// <summary>A model-provided value for tooltips and legends, printed the way JavaScript prints it.</summary>
        public static string Value(double v) =>
            double.IsNaN(v) ? "–" : OpenUI.UIToolkit.Props.FormatNumber(v);

        /// <summary>
        /// A value for display (donut total, legends, tooltips), as react-ui's tooltipNumberFormatter
        /// with en-US <c>toLocaleString</c>: below 100,000 grouped with up to three decimals
        /// ("48,310", "1,234.568"); from 100,000 compact, floored to one decimal ("123.4K", "2M").
        /// Invariant of the machine culture.
        /// </summary>
        public static string Display(double v)
        {
            if (double.IsNaN(v)) return "–";
            if (double.IsInfinity(v)) return v > 0 ? "∞" : "-∞";
            string sign = v < 0 ? "-" : "";
            double a = Math.Abs(v);
            if (a < 100000)
            {
                var s = Math.Round(a, 3, MidpointRounding.AwayFromZero).ToString("#,##0.###", CultureInfo.InvariantCulture);
                return s == "0" ? "0" : sign + s;
            }
            string[] units = { "", "K", "M", "B", "T" };
            int unit = 0;
            while (a >= 1000 && unit < units.Length - 1)
            {
                a /= 1000;
                unit++;
            }
            double floored = Math.Floor(a * 10 + 1e-9) / 10;
            return sign + floored.ToString("0.#", CultureInfo.InvariantCulture) + units[unit];
        }

        /// <summary>A share of a total as "42%" or "4.2%".</summary>
        public static string Percent(double fraction)
        {
            if (double.IsNaN(fraction) || double.IsInfinity(fraction)) return "–";
            double p = fraction * 100;
            return (Math.Abs(p) < 10 ? p.ToString("0.#", CultureInfo.InvariantCulture) : p.ToString("0", CultureInfo.InvariantCulture)) + "%";
        }

        private static string Trim(double v)
        {
            var s = v.ToString(Math.Abs(v) < 1 ? "0.####" : "0.##", CultureInfo.InvariantCulture);
            return s == "-0" ? "0" : s;
        }

        /// <summary>Approximate rendered width of axis text at the chart's small font size (11px).</summary>
        public static float EstimateWidth(string text, float fontSize = 11f)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            float w = 0;
            foreach (char c in text)
            {
                if (c == ' ' || c == '.' || c == ',' || c == '\'' || c == 'i' || c == 'l' || c == 'I' || c == '|') w += 0.3f;
                else if (char.IsUpper(c) || c == 'm' || c == 'w' || c == 'M' || c == 'W') w += 0.68f;
                else if (char.IsDigit(c)) w += 0.64f; // tabular digits are wider than average lowercase
                else w += 0.56f;
            }
            return w * fontSize;
        }
    }
}
