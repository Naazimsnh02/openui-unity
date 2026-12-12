using System.Collections.Generic;
using UnityEngine;

namespace NeonOutpost
{
    /// <summary>Procedural low-poly meshes. Faces are flat-shaded (vertices are not shared).</summary>
    public static class MeshFactory
    {
        private sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int> T = new List<int>();

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector2 ua = default, Vector2 ub = default, Vector2 uc = default)
            {
                var n = Vector3.Cross(b - a, c - a).normalized;
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(c);
                N.Add(n); N.Add(n); N.Add(n);
                UV.Add(ua); UV.Add(ub); UV.Add(uc);
                T.Add(i); T.Add(i + 1); T.Add(i + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Tri(a, b, c, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1));
                Tri(a, c, d, new Vector2(0, 0), new Vector2(1, 1), new Vector2(1, 0));
            }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name };
                if (V.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(V);
                m.SetNormals(N);
                m.SetUVs(0, UV);
                m.SetTriangles(T, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        /// <summary>An N-sided prism standing on y = 0, flat top at <paramref name="height"/>.</summary>
        public static Mesh Prism(int sides, float radius, float height, float topScale = 1f)
        {
            var b = new Builder();
            float offset = Mathf.PI / sides;
            for (int i = 0; i < sides; i++)
            {
                float a0 = offset + i * Mathf.PI * 2f / sides, a1 = offset + (i + 1) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * radius;
                var p1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * radius;
                var q0 = p0 * topScale + Vector3.up * height;
                var q1 = p1 * topScale + Vector3.up * height;
                b.Quad(p0, q0, q1, p1);
                b.Tri(Vector3.up * height, q1, q0);
                b.Tri(Vector3.zero, p0, p1);
            }
            return b.Build("Prism" + sides);
        }

        /// <summary>A flat ring (annulus) of the given thickness, centred on y = 0.</summary>
        public static Mesh Ring(float inner, float outer, float thickness, int segments = 32)
        {
            var b = new Builder();
            float h = thickness * 0.5f;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
                var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0));
                var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Vector3 i0 = d0 * inner, i1 = d1 * inner, o0 = d0 * outer, o1 = d1 * outer;
                var up = Vector3.up * h;
                b.Quad(i0 + up, i1 + up, o1 + up, o0 + up);
                b.Quad(i0 - up, o0 - up, o1 - up, i1 - up);
                b.Quad(o0 - up, o0 + up, o1 + up, o1 - up);
                b.Quad(i0 - up, i1 - up, i1 + up, i0 + up);
            }
            return b.Build("Ring");
        }

        /// <summary>
        /// An open cone with its apex at the origin, opening along -Y: a light shaft.
        /// uv.y is 0 at the apex and 1 at the rim, which the Additive shader's length fade uses.
        /// </summary>
        public static Mesh Cone(float radius, float length, int segments = 24, float apexRadius = 0.05f)
        {
            var m = new Mesh { name = "Cone" };
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v.Add(d * apexRadius);
                v.Add(d * radius + Vector3.down * length);
                var normal = (d * length + Vector3.up * (radius - apexRadius)).normalized;
                n.Add(normal); n.Add(normal);
                uv.Add(new Vector2((float)i / segments, 0));
                uv.Add(new Vector2((float)i / segments, 1));
            }
            for (int i = 0; i < segments; i++)
            {
                int k = i * 2;
                t.Add(k); t.Add(k + 2); t.Add(k + 1);
                t.Add(k + 1); t.Add(k + 2); t.Add(k + 3);
            }
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A smooth hemisphere (dome) of radius 1 on y = 0, normals outward.</summary>
        public static Mesh Dome(int segments = 64, int rings = 24)
        {
            var m = new Mesh { name = "Dome" };
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float lat = r * Mathf.PI * 0.5f / rings;
                for (int s = 0; s <= segments; s++)
                {
                    float lon = s * Mathf.PI * 2f / segments;
                    v.Add(new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon)));
                    uv.Add(new Vector2((float)s / segments, (float)r / rings));
                }
            }
            int row = segments + 1;
            for (int r = 0; r < rings; r++)
            for (int s = 0; s < segments; s++)
            {
                int a = r * row + s, b = a + row;
                t.Add(a); t.Add(b); t.Add(a + 1);
                t.Add(a + 1); t.Add(b); t.Add(b + 1);
            }
            m.SetVertices(v);
            m.SetNormals(v);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A jagged ring of low-poly mountains around the origin, for the horizon.</summary>
        public static Mesh MountainRing(float radius, float depth, float minHeight, float maxHeight, int peaks, int seed)
        {
            var b = new Builder();
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var front = new Vector3[peaks];
            var back = new Vector3[peaks];
            for (int i = 0; i < peaks; i++)
            {
                float a = i * Mathf.PI * 2f / peaks + (R() - 0.5f) * 0.02f;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float h = Mathf.Lerp(minHeight, maxHeight, Mathf.Pow(R(), 1.6f));
                if (i % 2 == 1) h *= 0.55f;
                front[i] = d * (radius + (R() - 0.5f) * depth * 0.6f) + Vector3.up * h;
                back[i] = d * (radius + depth) + Vector3.up * h * 0.6f;
            }
            for (int i = 0; i < peaks; i++)
            {
                int j = (i + 1) % peaks;
                var f0 = front[i]; var f1 = front[j];
                var g0 = new Vector3(f0.x, -4f, f0.z) * 0.97f; g0.y = -4f;
                var g1 = new Vector3(f1.x, -4f, f1.z) * 0.97f; g1.y = -4f;
                // Faces point inward and up: the ring is seen from its centre.
                b.Tri(g0, f1, f0);
                b.Tri(g0, g1, f1);
                b.Tri(f0, back[j], back[i]);
                b.Tri(f0, f1, back[j]);
            }
            return b.Build("Mountains");
        }
    }
}
