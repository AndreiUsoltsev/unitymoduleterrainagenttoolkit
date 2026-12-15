using System;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal static class VegetationSystem
    {
        public static int Apply(Surface s, Brush brush, Request r, Report report, MaskSystem common = null)
        {
            using var masks = new MaskSystem(s, brush.Area, r.masks);
            float Weight(Vector2 p)
            {
                float weight = brush.Weight(p)*r.strength;
                if (weight <= 0) return 0;
                if (r.groupScale > 0)
                    weight *= Mathf.SmoothStep(0,1,(MaskSystem.Noise(p,r.groupScale,r.seed)-.38f)*4.5f);
                return weight*masks.Evaluate(p)*(common?.Evaluate(p) ?? 1);
            }
            var rng = new System.Random(r.seed);
            if (r.op == "scatter_trees") return Scatter(s, brush.Area, r, Weight, rng, report);
            if (r.op == "scatter_grass" || r.op == "scatter_details") r.kind = "details";
            if (r.op == "resnap_trees") r.kind = "trees";
            if (r.kind != null && r.kind != "trees" && r.kind != "details")
                throw new ArgumentException("kind must be trees or details.");
            if (r.op == "replace_vegetation" && r.kind == null)
                throw new ArgumentException("Specify kind for replacement.");
            int changed = 0;
            if (r.kind != "details") changed += EditTrees(s, r, Weight, rng);
            if (r.kind != "trees") changed += Details(s, brush.Area, r, Weight, rng);
            return changed;
        }

        // Poisson disc by dart throwing, including existing trees in the spacing test.
        static int Scatter(Surface s, Rect area, Request r, Func<Vector2,float> weight,
            System.Random rng, Report report)
        {
            if (r.prototype < 0 || r.prototype >= s.Data.treePrototypes.Length ||
                r.minSize <= 0 || r.maxSize < r.minSize || r.spacing <= 0 || r.count < 1 || r.count > 250000)
                throw new ArgumentException("Check tree prototype, count, spacing and sizes.");
            var trees = s.Data.treeInstances.ToList();
            var grid = new Dictionary<Vector2Int,List<Vector2>>();
            Vector2Int Key(Vector2 p) => Vector2Int.FloorToInt((p - area.min) / r.spacing);
            void Add(Vector2 p)
            {
                var cell = Key(p);
                if (!grid.TryGetValue(cell, out var bucket)) grid[cell] = bucket = new List<Vector2>();
                bucket.Add(p);
            }
            bool Free(Vector2 p)
            {
                var cell = Key(p);
                for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                    if (grid.TryGetValue(cell + new Vector2Int(x,z), out var bucket))
                        foreach (var other in bucket)
                            if ((p-other).sqrMagnitude < r.spacing*r.spacing) return false;
                return true;
            }
            foreach (var tree in trees) Add(s.Position(tree));
            int placed = 0;
            float Random01() => (float)rng.NextDouble();
            for (int attempt = 0; attempt < r.count * 40 && placed < r.count; attempt++)
            {
                var p = Rect.NormalizedToPoint(area, new Vector2(Random01(), Random01()));
                float chance = weight(p);
                if (r.cluster) chance *= Mathf.SmoothStep(0, 1, (MaskSystem.Noise(p, r.spacing*7, r.seed)-.4f)*5);
                if (Random01() >= chance || !Free(p)) continue;
                var uv = s.UV(p);
                float size = Mathf.Lerp(r.minSize, r.maxSize, Random01());
                trees.Add(new TreeInstance
                {
                    prototypeIndex = r.prototype, position = new Vector3(uv.x, (s.Height(p)-s.Origin.y)/s.Data.size.y, uv.y),
                    rotation = Random01() * 2 * Mathf.PI, widthScale = size, heightScale = size,
                    color = Color.white, lightmapColor = Color.white
                });
                Add(p);
                placed++;
            }
            if (placed < r.count) report.warnings.Add("Spacing, masks or attempt limit reduced tree count.");
            if (placed > 0) s.Data.SetTreeInstances(trees.ToArray(), false);
            return placed;
        }

        static int EditTrees(Surface s, Request r, Func<Vector2,float> weight, System.Random rng)
        {
            var list = new List<TreeInstance>();
            int changed = 0;
            bool replace = r.op == "replace_vegetation";
            if (replace) CheckReplacement(r, s.Data.treePrototypes.Length);
            foreach (var instance in s.Data.treeInstances)
            {
                var t = instance;
                var p = s.Position(t);
                if ((!replace || t.prototypeIndex == r.prototype) && rng.NextDouble() < weight(p))
                {
                    changed++;
                    if (replace) t.prototypeIndex = r.replacement;
                    else if (r.op == "resnap_trees") t.position.y = (s.Height(p) - s.Origin.y) / s.Data.size.y;
                    else continue;
                }
                list.Add(t);
            }
            if (changed > 0) s.Data.SetTreeInstances(list.ToArray(), false);
            return changed;
        }

        static void CheckReplacement(Request r, int n)
        {
            if (r.prototype < 0 || r.prototype >= n || r.replacement < 0 ||
                r.replacement >= n || r.replacement == r.prototype)
                throw new ArgumentException("Specify two distinct valid prototype indices.");
        }

        static int Details(Surface s, Rect area, Request r, Func<Vector2,float> weight, System.Random rng)
        {
            var d = s.Data;
            int n = d.detailResolution, layers = d.detailPrototypes.Length;
            bool scatter = r.op.StartsWith("scatter_"), replace = r.op == "replace_vegetation";
            if (replace) CheckReplacement(r, layers);
            if (scatter && (r.prototype < 0 || r.prototype >= layers || r.density < 1))
                throw new ArgumentException("Invalid detail prototype or density.");
            if (layers == 0) return 0;
            var w = s.Window(area,n);
            int[,] Read(int i) => d.GetDetailLayer(w.x,w.y,w.width,w.height,i);
            var dest = replace ? Read(r.replacement) : null;
            int total = 0;
            int limit = d.maxDetailScatterPerRes;
            for (int layer = 0; layer < layers; layer++)
            {
                if ((scatter || replace) && layer != r.prototype) continue;
                var values = Read(layer);
                int changed = 0;
                for (int z = 0; z < w.height; z++)
                for (int x = 0; x < w.width; x++)
                {
                    float factor = weight(s.Point(w.x+x, w.y+z, n));
                    if (factor <= 0) continue;
                    int old = values[z,x];
                    int units = (int)Math.Floor((scatter ? Math.Min(limit,r.density) : old) * factor + rng.NextDouble());
                    if (replace)
                    {
                        units = Math.Min(units, limit - dest[z,x]);
                        dest[z,x] += units;
                    }
                    values[z,x] = scatter ? Math.Min(limit,old+units) : old-units;
                    if (old != values[z,x]) changed++;
                }
                if (changed > 0) d.SetDetailLayer(w.x,w.y,layer,values);
                total += changed;
            }
            if (replace && total > 0) d.SetDetailLayer(w.x,w.y,r.replacement,dest);
            return total;
        }
    }
}
