using System;
using UnityEngine;
using System.Linq;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal static class TerrainPainter
    {
        public static int Apply(Surface s, Brush brush, Request r)
        {
            var d = s.Data;
            int n = d.alphamapResolution, layers = d.alphamapLayers;
            var w = s.Window(brush.Area, n);
            bool clear = r.op == "clear_texture";
            if (layers == 0 || (clear && layers < 2)) throw new ArgumentException("Insufficient terrain layers.");
            var rules = r.op == "paint_rules" ? r.rules : new Rule[] { r };
            if (rules == null || rules.Length == 0) throw new ArgumentException("Missing rules.");
            if (r.op == "paint_by_mask" && !(r.masks?.Length > 0)) throw new ArgumentException("Missing masks.");
            if (r.op == "paint_by_height" || r.op == "paint_by_slope")
            {
                var range = new Mask { type = r.op.Substring(9), min = r.min ?? float.MinValue,
                    max = r.max ?? float.MaxValue, fade = r.fade };
                r.masks = (r.masks ?? Array.Empty<Mask>()).Append(range).ToArray();
            }

            var alpha = d.GetAlphamaps(w.x, w.y, w.width, w.height);
            var touched = new bool[w.height, w.width];
            int changed = 0;
            using var common = new MaskSystem(s, brush.Area, r.op == "paint_rules" ? r.masks : null);
            foreach (var rule in rules)
            {
                if (rule.layer < 0 || rule.layer >= layers || rule.strength < 0 || rule.strength > 1)
                    throw new ArgumentException("Invalid layer or strength.");
                using var mask = new MaskSystem(s, brush.Area, rule.masks);
                for (int z = 0; z < w.height; z++)
                for (int x = 0; x < w.width; x++)
                {
                    var p = s.Point(w.x+x, w.y+z, n);
                    float weight = brush.Weight(p) * rule.strength * common.Evaluate(p) * mask.Evaluate(p);
                    if (r.op == "paint_rules") weight *= r.strength;
                    if (weight <= 0) continue;
                    float old = alpha[z,x,rule.layer];
                    float next = Mathf.Lerp(old, clear ? 0 : 1, weight);
                    if (Mathf.Approximately(old, next)) continue;
                    float sum = 0;
                    for (int i = 0; i < layers; i++) if (i != rule.layer) sum += alpha[z,x,i];
                    for (int i = 0; i < layers; i++)
                    {
                        if (i == rule.layer) alpha[z,x,i] = next;
                        else if (sum > 0) alpha[z,x,i] *= (1 - next) / sum;
                        else alpha[z,x,i] = i == (rule.layer == 0 ? 1 : 0) ? 1 - next : 0;
                    }
                    if (!touched[z,x]) changed++;
                    touched[z,x] = true;
                }
            }
            if (changed > 0) d.SetAlphamaps(w.x, w.y, alpha);
            return changed;
        }
    }
}
