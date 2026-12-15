using System;
using UnityEngine;
using System.Collections.Generic;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal static class HierarchicalScatter
    {
        public static int Apply(Surface surface, Brush brush, Request r, Report report)
        {
            if (r.strata == null || r.strata.Length is < 1 or > 32)
                throw new ArgumentException("Expected 1..32 ordered strata.");
            int total = 0;
            for (int i = 0; i < r.strata.Length; i++)
            {
                var stage = r.strata[i];
                if (stage == null || stage.kind is not ("trees" or "details") || stage.strength < 0 ||
                    stage.strength > 1 || stage.clearance < 0 || stage.groupScale < 0)
                    throw new ArgumentException($"Invalid stratum {i}. Specify kind, strength and non-negative distances.");
                var masks = new List<Mask>(stage.masks ?? Array.Empty<Mask>());
                if (!string.IsNullOrEmpty(stage.habitat))
                {
                    if (stage.habitat is not ("moisture" or "sunlight" or "moss" or "forest" or "scree" or "rock"))
                        throw new ArgumentException("Unknown habitat: " + stage.habitat);
                    masks.Add(new Mask { type = stage.habitat });
                }
                if (stage.clearance > 0) masks.Add(new Mask { type = "proximity", min = stage.clearance });
                if (r.water.HasValue) masks.Add(new Mask { type = "water", min = r.water.Value });
                // Rebuild occupancy after each write. Earlier strata and pre-existing objects both count.
                var scatter = new Request
                {
                    op = stage.kind == "trees" ? "scatter_trees" : "scatter_details",
                    seed = unchecked(r.seed+stage.seed+104729*i), prototype = stage.prototype,
                    strength = stage.strength*r.strength, spacing = stage.spacing, count = stage.count,
                    minSize = stage.minSize, maxSize = stage.maxSize, density = stage.density,
                    masks = masks.ToArray(), groupScale = stage.groupScale
                };
                using var common = new MaskSystem(surface,brush.Area,r.masks);
                int changed = VegetationSystem.Apply(surface,brush,scatter,report,common);
                report.stages.Add(new { stratum = i, stage.kind, stage.prototype, stage.habitat, scatter.seed, changed });
                total += changed;
            }
            return total;
        }

        // Only distances up to the last transition matter. A cell of that size gives
        // an exact bounded nearest-neighbour query with at most nine buckets.
        public static Func<Vector2,float> Proximity(Surface s, Rect area, Mask mask)
        {
            if (mask.kind is not (null or "trees" or "details") || mask.prototype < -1 ||
                (mask.prototype >= 0 && mask.kind == null))
                throw new ArgumentException("Set kind to trees or details when filtering proximity by prototype.");
            float reach = (mask.max == float.MaxValue ? mask.min : mask.max)+mask.fade;
            if (!(reach > 0) || !float.IsFinite(reach))
                throw new ArgumentException("proximity requires a positive min or max distance.");
            var d = s.Data;
            if (mask.prototype >= 0 && mask.prototype >= (mask.kind == "trees" ? d.treePrototypes.Length : d.detailPrototypes.Length))
                throw new ArgumentException("Proximity prototype does not exist.");
            Vector2 lo = Vector2.Max(area.min-Vector2.one*reach,s.Bounds.min);
            Vector2 hi = Vector2.Min(area.max+Vector2.one*reach,s.Bounds.max);
            var grid = new Dictionary<Vector2Int,List<Vector2>>();
            Vector2Int Key(Vector2 p) => Vector2Int.FloorToInt((p-lo)/reach);
            void Add(Vector2 p)
            {
                var cell = Key(p);
                if (!grid.TryGetValue(cell,out var bucket)) grid[cell] = bucket = new List<Vector2>();
                bucket.Add(p);
            }
            if (mask.kind != "details")
            {
                foreach (var t in d.treeInstances)
                {
                    if (mask.prototype != -1 && t.prototypeIndex != mask.prototype) continue;
                    var p = s.Position(t);
                    if (p.x >= lo.x && p.x <= hi.x && p.y >= lo.y && p.y <= hi.y) Add(p);
                }
            }
            if (mask.kind != "trees" && d.detailResolution > 0 && d.detailPrototypes.Length > 0)
            {
                int n = d.detailResolution;
                var w = s.Window(new Rect(lo,hi-lo),n);
                var seen = new bool[w.height,w.width];
                int layers = d.detailPrototypes.Length;
                for (int i = 0; i < layers; i++)
                {
                    if (mask.prototype != -1 && mask.prototype != i) continue;
                    var cells = d.GetDetailLayer(w.x,w.y,w.width,w.height,i);
                    for (int z = 0; z < w.height; z++)
                    for (int x = 0; x < w.width; x++)
                    {
                        if (seen[z,x] || cells[z,x] <= 0) continue;
                        Add(s.Point(w.x+x,w.y+z,n));
                        seen[z,x] = true;
                    }
                }
            }
            return p =>
            {
                float best = float.PositiveInfinity;
                var cell = Key(p);
                for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                {
                    if (!grid.TryGetValue(cell+new Vector2Int(x,z),out var bucket)) continue;
                    foreach (var other in bucket)
                    {
                        best = Mathf.Min(best,(p-other).sqrMagnitude);
                        if (best == 0) return 0;
                    }
                }
                return best <= reach*reach ? Mathf.Sqrt(best) : float.MaxValue;
            };
        }
    }
}
