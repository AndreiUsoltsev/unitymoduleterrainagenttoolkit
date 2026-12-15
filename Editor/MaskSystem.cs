using System;
using UnityEngine;
using System.Collections.Generic;
using System.IO;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal sealed class MaskSystem : IDisposable
    {
        readonly Surface surface;
        readonly Rect area;
        readonly List<Texture2D> images = new();
        readonly List<Func<Vector2, float>> sources = new();
        readonly Mask[] masks;

        public MaskSystem(Surface s, Rect area, Mask[] masks)
        {
            surface = s;
            this.area = area;
            this.masks = masks ?? Array.Empty<Mask>();
            try
            {
                foreach (var m in this.masks)
                {
                    if (m.min > m.max || m.fade < 0 || m.strength < 0 || m.strength > 1 || m.scale <= 0)
                        throw new ArgumentException("Invalid mask range, strength, fade or scale.");
                    sources.Add(Source(m));
                }
            }
            catch { Dispose(); throw; }
        }

        public float Evaluate(Vector2 p)
        {
            float weight = 1;
            for (int i = 0; i < masks.Length; i++)
            {
                var m = masks[i];
                float value = sources[i](p);
                bool ranged = m.min != float.MinValue || m.max != float.MaxValue;
                float distance = Mathf.Min(value - m.min, m.max - value);
                float factor = !ranged ? Mathf.Clamp01(value) : distance >= 0 ? 1 :
                    m.fade == 0 ? 0 : Mathf.SmoothStep(0, 1, 1 + distance / m.fade);
                factor = (m.invert ? 1 - factor : factor) * m.strength;
                weight = m.combine switch
                {
                    "multiply" => weight * factor,
                    "max" => i == 0 ? factor : Mathf.Max(weight, factor),
                    "subtract" => Mathf.Max(0, weight - factor),
                    "min" => Mathf.Min(weight, factor),
                    _ => throw new ArgumentException("Unknown mask combine mode.")
                };
            }
            return weight;
        }

        Func<Vector2, float> Source(Mask m)
        {
            var data = surface.Data;
            switch (m.type)
            {
                case "flow": case "concavity": case "moisture": case "sunlight":
                case "rock": case "moss": case "scree": case "forest":
                    return surface.Geology.Channel(m.type,m.sunAzimuth,m.sunElevation);
                case "proximity": return HierarchicalScatter.Proximity(surface,area,m);
                case "height": case "water": case "slope": case "distance":
                    if (m.min == float.MinValue && m.max == float.MaxValue)
                        throw new ArgumentException(m.type + " requires min or max.");
                    if (m.type == "slope") return surface.Slope;
                    if (m.type != "distance") return surface.Height;
                    var point = new Vector2(m.region?.x ?? 0, m.region?.z ?? 0);
                    if (!string.IsNullOrEmpty(m.objectName))
                    {
                        var obj = GameObject.Find(m.objectName);
                        if (!obj) throw new ArgumentException("Object not found: " + m.objectName);
                        point = new Vector2(obj.transform.position.x, obj.transform.position.z);
                    }
                    else if (m.region == null) throw new ArgumentException("Distance needs region or objectName.");
                    return p => Mathf.Max(0, Vector2.Distance(p, point) - (m.region?.radius ?? 0));
                case "noise": return p => Noise(p, m.scale, m.seed);
                case "region": return new Brush(surface, m.region ?? throw new ArgumentException("Missing region.")).Weight;
                case "image": return ReadImage(m.image);
                case "texture":
                    int n = data.alphamapResolution;
                    var w = surface.Window(area, n);
                    if (m.layer < 0 || m.layer >= data.alphamapLayers) throw new ArgumentException("Invalid texture layer.");
                    var alpha = data.GetAlphamaps(w.x, w.y, w.width, w.height);
                    return p => { var c = surface.Cell(p, n, w); return alpha[c.y, c.x, m.layer]; };
                case "vegetation": return Vegetation();
                default: throw new ArgumentException("Unknown mask: " + m.type);
            }
        }

        Func<Vector2, float> Vegetation()
        {
            var d = surface.Data;
            int n = d.detailResolution > 0 ? d.detailResolution : d.heightmapResolution - 1;
            var w = surface.Window(area, n);
            var density = new int[w.height, w.width];
            for (int i = 0; i < d.detailPrototypes.Length && d.detailResolution > 0; i++)
            {
                var values = d.GetDetailLayer(w.x, w.y, w.width, w.height, i);
                for (int z = 0; z < w.height; z++)
                    for (int x = 0; x < w.width; x++) density[z,x] += values[z,x];
            }
            foreach (var t in d.treeInstances)
            {
                var p = surface.Position(t);
                if (p.x < area.xMin || p.x > area.xMax || p.y < area.yMin || p.y > area.yMax) continue;
                var c = surface.Cell(p, n, w);
                density[c.y, c.x]++;
            }
            return p => { var c = surface.Cell(p, n, w); return density[c.y, c.x]; };
        }

        public static float Noise(Vector2 p, float scale, int seed) =>
            Mathf.PerlinNoise(p.x / scale + (seed & 65535) * .137f, p.y / scale + (seed >> 16) * .193f + .37f);

        public Func<Vector2, float> ReadImage(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) throw new ArgumentException("Image not found: " + path);
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp };
            images.Add(image);
            if (!image.LoadImage(File.ReadAllBytes(path))) throw new ArgumentException("Expected PNG or JPG.");
            // GetPixelBilinear maps UVs by the full texture dimensions. Align both
            // end vertices with the first and last samples for heightmap round-trips.
            var last = new Vector2((image.width-1f)/image.width, (image.height-1f)/image.height);
            return p =>
            {
                var uv = Rect.PointToNormalized(area, p);
                return image.GetPixelBilinear(uv.x*last.x, uv.y*last.y).grayscale;
            };
        }

        public void Dispose()
        {
            foreach (var image in images) UnityEngine.Object.DestroyImmediate(image);
        }
    }
}
