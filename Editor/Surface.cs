using System;
using UnityEngine;
using System.Linq;
using System.Collections.Generic;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal sealed class Surface
    {
        Geology geology;
        public Geology Geology => geology ??= new Geology(this);
        public void InvalidateHeights() => geology = null;

        public readonly TerrainData Data;
        public readonly Vector3 Origin;
        public readonly Rect Bounds;
        public Surface(TerrainData data, Vector3 origin)
        {
            Data = data;
            Origin = origin;
            Bounds = new Rect(origin.x, origin.z, data.size.x, data.size.z);
        }

        public Vector2 UV(Vector2 p) => Rect.PointToNormalized(Bounds, p);
        public float Height(Vector2 p)
        {
            var uv = UV(p);
            return Origin.y + Data.GetInterpolatedHeight(uv.x, uv.y);
        }
        public float Slope(Vector2 p)
        {
            var uv = UV(p);
            return Data.GetSteepness(uv.x, uv.y);
        }
        public Vector2 Position(TreeInstance t) =>
            Rect.NormalizedToPoint(Bounds, new Vector2(t.position.x, t.position.z));
        public static object Describe(Rect b) => new { xMin = b.xMin, zMin = b.yMin, xMax = b.xMax, zMax = b.yMax };

        // Height samples lie on vertices. Splat and detail samples occupy cells.
        public RectInt Window(Rect area, int n, bool vertices = false)
        {
            if (n <= 0) throw new ArgumentException("Map has zero resolution.");
            int steps = vertices ? n - 1 : n;
            var a = Vector2Int.FloorToInt(UV(area.min) * steps);
            var b = Vector2Int.CeilToInt(UV(area.max) * steps) + Vector2Int.one;
            return new RectInt(a, Vector2Int.Min(b, new Vector2Int(n, n)) - a);
        }

        public Vector2 Point(int x, int z, int n, bool vertices = false)
        {
            var uv = vertices ? new Vector2(x, z) / (n - 1) : new Vector2(x + .5f, z + .5f) / n;
            return Rect.NormalizedToPoint(Bounds, uv);
        }

        public Vector2Int Cell(Vector2 p, int n, RectInt window)
        {
            var cell = Vector2Int.FloorToInt(UV(p) * n) - window.min;
            return Vector2Int.Max(Vector2Int.zero, Vector2Int.Min(cell, window.size - Vector2Int.one));
        }
    }

    internal sealed class Brush
    {
        public readonly Rect Area;
        readonly Region region;
        readonly Vector2 center;
        readonly Vector2[] points;
        readonly float rz;

        public Brush(Surface surface, Region r)
        {
            Area = surface.Bounds;
            region = r;
            if (r == null) return;
            if (!(r.radius > 0) || r.radiusZ < 0 || !(r.softness >= 0 && r.softness <= 1))
                throw new ArgumentException("Invalid brush radius or softness.");
            center = new Vector2(r.x, r.z);
            rz = r.shape == "circle" || r.radiusZ == 0 ? r.radius : r.radiusZ;
            var extent = new Vector2(r.radius, rz);
            Vector2 a = center - extent, b = center + extent;
            switch (r.shape)
            {
                case "circle": case "ellipse": case "rectangle": break;
                case "polygon": case "spline":
                    if (r.points == null || r.points.Length < (r.shape == "polygon" ? 3 : 2) ||
                        r.points.Any(pair => pair == null || pair.Length != 2))
                        throw new ArgumentException("Expected points as [[x,z], ...].");
                    points = r.points.Select(pair => new Vector2(pair[0], pair[1])).ToArray();
                    if (r.shape == "spline") points = Subdivide(points);
                    var pad = Vector2.one * (r.shape == "polygon" ? 0 : r.radius);
                    a = points.Aggregate(Vector2.Min) - pad;
                    b = points.Aggregate(Vector2.Max) + pad;
                    break;
                default: throw new ArgumentException("Unknown shape: " + r.shape);
            }
            a = Vector2.Max(a, Area.min);
            b = Vector2.Min(b, Area.max);
            if (!(b.x > a.x && b.y > a.y)) throw new ArgumentException("Empty region outside terrain.");
            Area = new Rect(a, b - a);
        }

        static Vector2[] Subdivide(Vector2[] p)
        {
            var result = new List<Vector2> { p[0] };
            for (int i = 1; i < p.Length; i++)
            {
                var a = p[Math.Max(i - 2, 0)];
                var b = p[i - 1];
                var c = p[i];
                var d = p[Math.Min(i + 1, p.Length - 1)];
                for (int j = 1; j <= 12; j++)
                {
                    float t = j / 12f;
                    result.Add(.5f * (2*b + (c-a)*t + (2*a-5*b+4*c-d)*t*t + (3*b-a-3*c+d)*t*t*t));
                }
            }
            return result.ToArray();
        }

        public float Weight(Vector2 p)
        {
            if (region == null) return 1;
            float edge;
            if (points == null)
            {
                var delta = p - center;
                delta.x /= region.radius;
                delta.y /= rz;
                edge = 1 - (region.shape == "rectangle" ?
                    Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y)) : delta.magnitude);
            }
            else
            {
                bool closed = region.shape == "polygon", inside = false;
                float distance = float.PositiveInfinity;
                for (int i = closed ? 0 : 1; i < points.Length; i++)
                {
                    var a = points[i == 0 ? points.Length - 1 : i - 1];
                    var b = points[i];
                    var ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(p-a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-10f));
                    distance = Mathf.Min(distance, (p-a-ab*t).sqrMagnitude);
                    if (closed && (a.y > p.y) != (b.y > p.y) && p.x < a.x + (p.y-a.y)*ab.x/ab.y)
                        inside = !inside;
                }
                float ratio = Mathf.Sqrt(distance) / region.radius;
                edge = closed ? (inside ? ratio : -1) : 1 - ratio;
            }
            if (edge < 0) return 0;
            return region.softness == 0 ? 1 : Mathf.SmoothStep(0, 1, edge / region.softness);
        }
    }
}
