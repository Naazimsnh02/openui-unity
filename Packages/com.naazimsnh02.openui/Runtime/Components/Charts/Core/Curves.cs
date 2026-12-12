using System.Collections.Generic;
using UnityEngine;

namespace OpenUI.Components.Charts
{
    /// <summary>Line interpolation of LineChart and AreaChart (<c>variant</c>).</summary>
    public enum CurveType
    {
        /// <summary>Straight segments.</summary>
        Linear,
        /// <summary>Smooth monotone cubic (never overshoots the data).</summary>
        Natural,
        /// <summary>Steps at the midpoint between categories.</summary>
        Step,
    }

    /// <summary>
    /// Turns data points into a flat polyline, so partial reveals ("the line extends"), stacked
    /// area boundaries and painting all work on the same vertices. Reuses the caller's lists.
    /// </summary>
    public static class Curves
    {
        private const int BezierSteps = 12;
        private static float[] _tangents = new float[32];

        private static readonly List<Vector2> _dense = new List<Vector2>();

        /// <summary>
        /// Appends the curve through <paramref name="points"/> (x ascending) to <paramref name="output"/>.
        /// Dense data (more points than horizontal pixels) is drawn linear, decimated to the first,
        /// min, max and last point of each pixel column: same picture, bounded vertex count.
        /// </summary>
        public static void Flatten(List<Vector2> points, CurveType type, List<Vector2> output)
        {
            int n = points.Count;
            if (n == 0) return;
            if (n > 2 && IsDense(points))
            {
                Decimate(points, _dense);
                output.AddRange(_dense);
                _dense.Clear();
                return;
            }
            output.Add(points[0]);
            if (n == 1) return;
            switch (type)
            {
                case CurveType.Linear:
                    for (int i = 1; i < n; i++) output.Add(points[i]);
                    break;
                case CurveType.Step:
                    for (int i = 1; i < n; i++)
                    {
                        float mid = (points[i - 1].x + points[i].x) * 0.5f;
                        output.Add(new Vector2(mid, points[i - 1].y));
                        output.Add(new Vector2(mid, points[i].y));
                        output.Add(points[i]);
                    }
                    break;
                default:
                    MonotoneTangents(points);
                    for (int i = 0; i < n - 1; i++)
                    {
                        var p0 = points[i];
                        var p1 = points[i + 1];
                        float dx = (p1.x - p0.x) / 3f;
                        var c0 = new Vector2(p0.x + dx, p0.y + dx * _tangents[i]);
                        var c1 = new Vector2(p1.x - dx, p1.y - dx * _tangents[i + 1]);
                        for (int k = 1; k <= BezierSteps; k++)
                        {
                            float t = k / (float)BezierSteps;
                            float u = 1 - t;
                            output.Add(u * u * u * p0 + 3 * u * u * t * c0 + 3 * u * t * t * c1 + t * t * t * p1);
                        }
                    }
                    break;
            }
        }

        /// <summary>True when there are more points than pixel columns between the first and last x.</summary>
        public static bool IsDense(List<Vector2> points)
        {
            int n = points.Count;
            if (n < 3) return false;
            float span = points[n - 1].x - points[0].x;
            return n > Mathf.Max(1f, span) + 1f;
        }

        /// <summary>Min/max per pixel column (keeping x order), so spikes survive decimation.</summary>
        public static void Decimate(List<Vector2> points, List<Vector2> output)
        {
            int n = points.Count;
            int i = 0;
            while (i < n)
            {
                int column = Mathf.FloorToInt(points[i].x);
                int start = i, minAt = i, maxAt = i;
                i++;
                while (i < n && Mathf.FloorToInt(points[i].x) == column)
                {
                    if (points[i].y < points[minAt].y) minAt = i;
                    if (points[i].y > points[maxAt].y) maxAt = i;
                    i++;
                }
                int end = i - 1;
                output.Add(points[start]);
                int a = Mathf.Min(minAt, maxAt), b = Mathf.Max(minAt, maxAt);
                if (a != start && a != end) output.Add(points[a]);
                if (b != a && b != start && b != end) output.Add(points[b]);
                if (end != start) output.Add(points[end]);
            }
        }

        /// <summary>
        /// Copies the part of <paramref name="poly"/> with x &lt;= <paramref name="maxX"/> into
        /// <paramref name="output"/>, ending exactly at maxX.
        /// </summary>
        public static void ClipX(List<Vector2> poly, float maxX, List<Vector2> output)
        {
            for (int i = 0; i < poly.Count; i++)
            {
                var p = poly[i];
                if (p.x <= maxX + 0.01f)
                {
                    output.Add(p);
                    continue;
                }
                if (i > 0)
                {
                    var a = poly[i - 1];
                    float span = p.x - a.x;
                    float t = span > 1e-4f ? (maxX - a.x) / span : 1f;
                    output.Add(Vector2.Lerp(a, p, Mathf.Clamp01(t)));
                }
                break;
            }
        }

        // Fritsch-Carlson tangents, as d3's curveMonotoneX.
        private static void MonotoneTangents(List<Vector2> pts)
        {
            int n = pts.Count;
            if (_tangents.Length < n) _tangents = new float[Mathf.NextPowerOfTwo(n)];
            for (int i = 1; i < n - 1; i++)
            {
                float h0 = pts[i].x - pts[i - 1].x, h1 = pts[i + 1].x - pts[i].x;
                float s0 = h0 != 0 ? (pts[i].y - pts[i - 1].y) / h0 : 0;
                float s1 = h1 != 0 ? (pts[i + 1].y - pts[i].y) / h1 : 0;
                float p = (s0 * h1 + s1 * h0) / (h0 + h1);
                _tangents[i] = (Mathf.Sign(s0) + Mathf.Sign(s1)) * Mathf.Min(Mathf.Abs(s0), Mathf.Abs(s1), 0.5f * Mathf.Abs(p));
                if (s0 == 0 || s1 == 0) _tangents[i] = 0;
            }
            float hs = pts[1].x - pts[0].x;
            float sFirst = hs != 0 ? (pts[1].y - pts[0].y) / hs : 0;
            float he = pts[n - 1].x - pts[n - 2].x;
            float sLast = he != 0 ? (pts[n - 1].y - pts[n - 2].y) / he : 0;
            if (n == 2)
            {
                _tangents[0] = sFirst;
                _tangents[1] = sLast;
                return;
            }
            _tangents[0] = (3 * sFirst - _tangents[1]) / 2;
            _tangents[n - 1] = (3 * sLast - _tangents[n - 2]) / 2;
        }
    }
}
