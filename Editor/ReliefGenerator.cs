using System;
using UnityEngine;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal static class ReliefGenerator
    {
        static NoiseBand[] Defaults(Rect area, float height)
        {
            float span = Mathf.Min(area.width,area.height);
            return new[]
            {
                new NoiseBand { scale = span*.63f, amplitude = height*.48f, bias = height*.15f,
                    warp = span*.13f, warpScale = span*.44f, octaves = 4 },
                new NoiseBand { mode = "ridge", seed = 113, scale = span*.29f, amplitude = height*.42f,
                    warp = span*.06f, warpScale = span*.24f, octaves = 5 },
                new NoiseBand { mode = "signed", seed = 792, scale = span*.044f, amplitude = height*.065f, octaves = 3 }
            };
        }

        // Rotate the sampling axes between octaves to break alignment with the noise lattice.
        static float Fractal(Vector2 p, float scale, int seed, int octaves, float persistence,
            float lacunarity, bool ridge, float cell)
        {
            float sum = 0, weight = 1, total = 0;
            for (int i = 0; i < octaves; i++)
            {
                if (i > 0 && scale < 2*cell) break;
                float sample = Mathf.Clamp01(MaskSystem.Noise(p,scale,unchecked(seed + i*7919)));
                if (ridge)
                {
                    float crest = 1 - Mathf.Abs(2*sample-1);
                    sample = crest*crest;
                }
                sum += weight*sample;
                total += weight;
                p = new Vector2(.8f*p.x-.6f*p.y,.6f*p.x+.8f*p.y);
                weight *= persistence;
                scale /= lacunarity;
            }
            return sum/total;
        }

        static float Sample(Vector2 p, NoiseBand band, int seed, float cell)
        {
            seed = unchecked(seed + band.seed);
            if (band.warp != 0)
            {
                float Offset(int salt) => Fractal(p,band.warpScale,seed ^ salt,3,.5f,2,false,cell)*2-1;
                p += new Vector2(Offset(42017),Offset(23069))*band.warp;
            }
            float f = Fractal(p,band.scale,seed,band.octaves,band.persistence,band.lacunarity,band.mode == "ridge",cell);
            return band.bias + band.amplitude*(band.mode == "signed" ? 2*f-1 : f);
        }

        public static int Apply(Surface s, Brush brush, Request r, Report report)
        {
            var data = s.Data;
            int n = data.heightmapResolution;
            var w = s.Window(brush.Area,n,true);
            var bands = r.bands ?? Defaults(brush.Area,data.size.y);
            if (bands.Length is < 1 or > 32) throw new ArgumentException("Expected 1..32 bands.");
            float cell = Mathf.Max(data.size.x,data.size.z)/(n-1);
            var meters = new float[w.height,w.width];
            for (int z = 0; z < w.height; z++)
            for (int x = 0; x < w.width; x++) meters[z,x] = r.baseHeight;

            foreach (var b in bands)
            {
                if (b == null || b.scale < .001f || b.warpScale < .001f || b.octaves is < 1 or > 12 ||
                    b.persistence < 0 || b.persistence > 1 || b.lacunarity < 1 || b.lacunarity > 4 ||
                    b.mode is not ("fbm" or "ridge" or "signed") || b.blend is not ("add" or "max" or "min" or "replace"))
                    throw new ArgumentException("Invalid noise band. Check scale, octaves, mode and blend.");
                using var mask = new MaskSystem(s,brush.Area,b.masks);
                var local = new Brush(s,b.region);
                double contribution = 0;
                for (int z = 0; z < w.height; z++)
                for (int x = 0; x < w.width; x++)
                {
                    var p = s.Point(w.x+x,w.y+z,n,true);
                    float k = local.Weight(p)*mask.Evaluate(p);
                    if (k <= 0) continue;
                    float old = meters[z,x], v = Sample(p,b,r.seed,cell);
                    float target = b.blend switch
                    {
                        "max" => Mathf.Max(old,v), "min" => Mathf.Min(old,v), "replace" => v, _ => old+v
                    };
                    meters[z,x] = Mathf.Lerp(old,target,k);
                    contribution += Math.Abs(meters[z,x]-old);
                }
                report.stages.Add(new { b.mode, b.blend, b.scale, b.warp, meanDeltaMeters = contribution/meters.Length });
            }

            var heights = data.GetHeights(w.x,w.y,w.width,w.height);
            using var masks = new MaskSystem(s,brush.Area,r.masks);
            int changed = 0, clipped = 0;
            for (int z = 0; z < w.height; z++)
            for (int x = 0; x < w.width; x++)
            {
                var p = s.Point(w.x+x,w.y+z,n,true);
                float weight = brush.Weight(p)*masks.Evaluate(p)*r.strength;
                if (weight <= 0) continue;
                float v = meters[z,x]/data.size.y;
                if (r.island)
                {
                    float radius = (2*Rect.PointToNormalized(brush.Area,p)-Vector2.one).magnitude;
                    float coast = MaskSystem.Noise(p,Mathf.Min(brush.Area.width,brush.Area.height)*.21f,r.seed);
                    v *= Mathf.SmoothStep(0,1,(1-radius)*2.1f+(coast-.5f)*.7f);
                }
                if (!float.IsFinite(v)) throw new ArgumentException("Noise parameters exceed the finite height range.");
                if (v < 0 || v > 1) clipped++;
                float next = Mathf.Lerp(heights[z,x],Mathf.Clamp01(v),weight);
                if (heights[z,x] != next) changed++;
                heights[z,x] = next;
            }
            if (clipped > 0) report.warnings.Add($"Clipped {clipped} height samples to the terrain height range.");
            if (changed > 0)
            {
                data.SetHeightsDelayLOD(w.x,w.y,heights);
                data.SyncHeightmap();
                s.InvalidateHeights();
            }
            return changed;
        }
    }
}
