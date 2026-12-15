using System;
using UnityEngine;
using UnityEditor;
using System.Linq;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal static class TerrainAnalyzer
    {
        public static object Read(Surface s, Brush brush, Request r, Report report)
        {
            var d = s.Data;
            if (r.op == "info")
                return new { asset = AssetDatabase.GetAssetPath(d), originY = s.Origin.y,
                    width = d.size.x, height = d.size.y, length = d.size.z, d.heightmapResolution,
                    d.alphamapResolution, d.detailResolution, d.detailResolutionPerPatch,
                    d.alphamapLayers, d.treeInstanceCount, detailMode = d.detailScatterMode.ToString() };
            if (r.op == "get_prototypes")
                return new { layers = d.terrainLayers.Select(a => AssetDatabase.GetAssetPath(a)).ToArray(),
                    trees = d.treePrototypes.Select(t => AssetDatabase.GetAssetPath(t.prefab)).ToArray(),
                    details = d.detailPrototypes.Select(t => AssetDatabase.GetAssetPath(t.usePrototypeMesh ?
                        (UnityEngine.Object)t.prototype : t.prototypeTexture)).ToArray() };
            if (r.op == "sample")
            {
                var point = new Vector2(r.x,r.z);
                if (point.x < s.Bounds.xMin || point.x > s.Bounds.xMax || point.y < s.Bounds.yMin || point.y > s.Bounds.yMax) throw new ArgumentException("Point outside terrain.");
                var cell = s.Cell(point,d.alphamapResolution,s.Window(s.Bounds,d.alphamapResolution));
                var weights = d.alphamapLayers == 0 ? Array.Empty<float>() :
                    d.GetAlphamaps(cell.x,cell.y,1,1).Cast<float>().ToArray();
                return new { r.x, r.z, y = s.Height(point), slope = s.Slope(point), weights };
            }
            if (r.op == "validate") TerrainValidator.Check(s, report);
            int n = d.heightmapResolution;
            var w = s.Window(brush.Area, n, true);
            var heights = d.GetHeights(w.x,w.y,w.width,w.height);
            int count = 0, underwater = 0, usable = 0;
            var slopes = new int[4];
            double sum = 0;
            float low = float.MaxValue, high = float.MinValue;
            for (int z = 0; z < w.height; z++)
            for (int x = 0; x < w.width; x++)
            {
                var p = s.Point(w.x+x,w.y+z,n,true);
                if (brush.Weight(p) <= 0) continue;
                float h = s.Origin.y + heights[z,x] * d.size.y;
                float slope = s.Slope(p);
                low = Mathf.Min(low,h);
                high = Mathf.Max(high,h);
                slopes[slope < 10 ? 0 : slope < 25 ? 1 : slope < 45 ? 2 : 3]++;
                sum += h;
                count++;
                if (h < r.water) underwater++;
                else if (slope <= r.maxSlope && !d.IsHole(Math.Min(w.x+x,n-2), Math.Min(w.y+z,n-2))) usable++;
            }
            if (count == 0) throw new ArgumentException("Region contains no height samples.");
            double details = 0;
            int cells = 0;
            if (d.detailResolution > 0 && d.detailPrototypes.Length > 0)
            {
                int dn = d.detailResolution;
                var block = s.Window(brush.Area,dn);
                for (int i = 0; i < d.detailPrototypes.Length; i++)
                {
                    var values = d.GetDetailLayer(block.x,block.y,block.width,block.height,i);
                    for (int z = 0; z < block.height; z++)
                    for (int x = 0; x < block.width; x++)
                    {
                        if (brush.Weight(s.Point(block.x+x,block.y+z,dn)) <= 0) continue;
                        details += values[z,x];
                        if (i == 0) cells++;
                    }
                }
            }
            return new { count, min = low, max = high, mean = sum/count, slopeBins = slopes,
                trees = d.treeInstances.Count(t => brush.Weight(s.Position(t)) > 0),
                detailsPerCell = details / Math.Max(1,cells), waterFraction = (double)underwater/count,
                usableFraction = (double)usable/count, r.maxSlope };
        }
    }

    internal static class TerrainValidator
    {
        public static void Check(Surface s, Report report)
        {
            var d = s.Data;
            if (!AssetDatabase.Contains(d)) report.warnings.Add("TerrainData has no asset path.");
            if (d.terrainLayers.Length == 0) report.warnings.Add("No Terrain Layers assigned.");
            if (d.terrainLayers.Any(layer => !layer || !layer.diffuseTexture)) report.warnings.Add("Missing terrain layer or diffuse texture.");
            if (d.treePrototypes.Any(t => !t.prefab)) report.warnings.Add("Missing tree prefab.");
            if (d.detailPrototypes.Any(t => t.usePrototypeMesh ? !t.prototype : !t.prototypeTexture))
                report.warnings.Add("Missing detail prefab or texture.");
            int trees = d.treePrototypes.Length;
            int bad = d.treeInstances.Count(t => t.prototypeIndex < 0 || t.prototypeIndex >= trees ||
                t.position.x < 0 || t.position.x > 1 || t.position.z < 0 || t.position.z > 1);
            if (bad > 0) report.warnings.Add($"Invalid trees: {bad}");
            int n = d.alphamapResolution, layers = d.alphamapLayers;
            for (int row = 0; row < n && layers > 0; row += 32)
            {
                int rows = Math.Min(32,n-row);
                var a = d.GetAlphamaps(0,row,n,rows);
                for (int y = 0; y < rows; y++)
                for (int x = 0; x < n; x++)
                {
                    float sum = 0;
                    for (int i = 0; i < layers; i++) sum += a[y,x,i];
                    if (Mathf.Abs(sum-1) <= .01f) continue;
                    report.warnings.Add($"Unnormalized texture weights near cell {x},{row+y}.");
                    return;
                }
            }
        }
    }
}
