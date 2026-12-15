using System;
using UnityEngine;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal static class TerrainSculptor
    {
        public static int Apply(Surface s, Brush brush, Request r)
        {
            var d = s.Data;
            if (r.scale <= 0 || r.amount < 0) throw new ArgumentException("Expected scale > 0 and amount >= 0.");
            if (r.op == "create_path" && r.region?.shape != "spline")
                throw new ArgumentException("create_path requires a spline region.");
            using var masks = new MaskSystem(s, brush.Area, r.masks);
            var image = r.op == "import_heightmap" ? masks.ReadImage(r.image) : null;
            int n = d.heightmapResolution;
            var w = s.Window(brush.Area, n, true);
            var a = Vector2Int.Max(w.min - Vector2Int.one, Vector2Int.zero);
            var b = Vector2Int.Min(w.max + Vector2Int.one, new Vector2Int(n, n));
            var source = d.GetHeights(a.x, a.y, b.x - a.x, b.y - a.y);
            var heights = new float[w.height, w.width];
            float delta = r.amount / d.size.y, level = (r.level - s.Origin.y) / d.size.y;
            int changed = 0;
            for (int z = 0; z < w.height; z++)
            for (int x = 0; x < w.width; x++)
            {
                int i = x + w.x - a.x, j = z + w.y - a.y;
                float old = source[j,i];
                heights[z,x] = old;
                var p = s.Point(w.x+x, w.y+z, n, true);
                float weight = brush.Weight(p) * r.strength;
                if (weight <= 0) continue;
                weight *= masks.Evaluate(p);
                float profile = 1;
                if (r.op is "create_hill" or "create_valley")
                {
                    var offset = Rect.PointToNormalized(brush.Area, p) * 2 - Vector2.one;
                    profile = Mathf.SmoothStep(1,0,offset.magnitude);
                }
                float target = r.op switch
                {
                    "raise" or "create_hill" => old + delta * profile,
                    "lower" or "create_valley" => old - delta * profile,
                    "flatten" => level,
                    "smooth" or "create_path" => Filter(source, i, j, false, 0),
                    "erode" => Filter(source, i, j, true, delta),
                    "noise" => old + (MaskSystem.Noise(p, r.scale, r.seed) * 2 - 1) * delta,
                    "generate" => Generate(p, brush.Area, r),
                    "import_heightmap" => image(p),
                    _ => throw new ArgumentException("Unknown sculpt operation: " + r.op)
                };
                heights[z,x] = Mathf.Clamp01(Mathf.Lerp(old, target, weight));
                if (old != heights[z,x]) changed++;
            }
            if (changed > 0)
            {
                d.SetHeightsDelayLOD(w.x, w.y, heights);
                d.SyncHeightmap();
                s.InvalidateHeights();
            }
            return changed;
        }

        // One thermal relaxation step. Only differences above the talus threshold transfer soil.
        static float Filter(float[,] source, int x, int z, bool erosion, float threshold)
        {
            float center = source[z,x], delta = 0;
            for (int j = Math.Max(0, z-1); j <= Math.Min(z+1, source.GetLength(0)-1); j++)
            for (int i = Math.Max(0, x-1); i <= Math.Min(x+1, source.GetLength(1)-1); i++)
            {
                float diff = source[j,i] - center;
                delta += erosion ? .5f * Mathf.Sign(diff) * Mathf.Max(0, Mathf.Abs(diff)-threshold) : diff;
            }
            return center + delta / 9;
        }

        static float Generate(Vector2 p, Rect bounds, Request r)
        {
            float frequency = r.scale, amplitude = .52f, value = 0;
            for (int i = 0; i < 5; i++)
            {
                value += amplitude * MaskSystem.Noise(p, frequency, r.seed + i * 571);
                frequency *= .49f;
                amplitude *= .5f;
            }
            if (!r.island) return value;
            float radius = (2 * Rect.PointToNormalized(bounds, p) - Vector2.one).magnitude;
            return value * Mathf.SmoothStep(0, 1, (1 - radius) * 1.65f + (value - .5f) * .55f);
        }
    }
}
