using System;
using UnityEngine;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    // Work in metres. A closed brush boundary never exchanges material with excluded cells.
    internal sealed class Erosion
    {
        readonly float[,] h, mobility;
        readonly int width, height;
        readonly float dx, dz, ceiling;
        double transported, deposited;

        Erosion(Surface s, RectInt w, Brush brush, Request r)
        {
            width = w.width;
            height = w.height;
            int n = s.Data.heightmapResolution;
            dx = s.Data.size.x/(n-1);
            dz = s.Data.size.z/(n-1);
            ceiling = s.Data.size.y;
            h = s.Data.GetHeights(w.x,w.y,width,height);
            mobility = new float[height,width];
            using var masks = new MaskSystem(s,brush.Area,r.masks);
            for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
            {
                var p = s.Point(w.x+x,w.y+z,n,true);
                h[z,x] *= ceiling;
                mobility[z,x] = brush.Weight(p)*masks.Evaluate(p)*r.strength;
            }
        }

        public static int Apply(Surface s, Brush brush, Request r, Report report)
        {
            bool thermal = r.op == "thermal_erosion";
            if (!(r.rate > 0 && r.rate <= 1)) throw new ArgumentException("rate must be in (0,1].");
            if (thermal && (r.iterations is < 1 or > 256 || r.talus < 0 || r.talus >= 90))
                throw new ArgumentException("Expected 1..256 iterations and a talus angle in [0,90).");
            if (!thermal && (r.droplets is < 1 or > 2000000 || r.lifetime is < 1 or > 256 ||
                r.evaporation < 0 || r.evaporation >= 1 || r.inertia < 0 || r.inertia >= 1 ||
                r.capacity <= 0 || r.deposition <= 0 || r.deposition > 1))
                throw new ArgumentException("Invalid droplet count, lifetime, inertia, evaporation, capacity or deposition.");

            var w = s.Window(brush.Area,s.Data.heightmapResolution,true);
            var sim = new Erosion(s,w,brush,r);
            if (thermal) sim.Thermal(r);
            else sim.Hydraulic(r);
            var result = s.Data.GetHeights(w.x,w.y,w.width,w.height);
            int changed = 0;
            for (int z = 0; z < w.height; z++)
            for (int x = 0; x < w.width; x++)
            {
                if (sim.mobility[z,x] <= 0) continue;
                float next = Mathf.Clamp01(sim.h[z,x]/sim.ceiling);
                if (!float.IsFinite(next)) throw new InvalidOperationException("Erosion produced a non-finite value.");
                if (Mathf.Abs(next-result[z,x]) < 1e-7f) continue;
                result[z,x] = next;
                changed++;
            }
            double area = sim.dx*sim.dz;
            report.stages.Add(new { r.op, transportedM3 = sim.transported*area, depositedM3 = sim.deposited*area,
                residualM3 = (sim.transported-sim.deposited)*area });
            if (changed > 0)
            {
                s.Data.SetHeightsDelayLOD(w.x,w.y,result);
                s.Data.SyncHeightmap();
                s.InvalidateHeights();
            }
            return changed;
        }

        void Thermal(Request r)
        {
            float slope = Mathf.Tan(r.talus*Mathf.Deg2Rad);
            float diagonal = Mathf.Sqrt(dx*dx+dz*dz);
            var delta = new float[height,width];
            // Visit each pair once. Symmetric flux and a separate delta avoid scan-order bias.
            void Transfer(int x, int z, int u, int v, float distance)
            {
                if (u < 0 || u >= width || v >= height) return;
                float gap = h[z,x]-h[v,u];
                float excess = Mathf.Abs(gap)-distance*slope;
                if (excess <= 0) return;
                float flow = Mathf.Sign(gap)*excess*r.rate*.125f*Mathf.Min(mobility[z,x],mobility[v,u]);
                delta[z,x] -= flow;
                delta[v,u] += flow;
                transported += Mathf.Abs(flow);
            }
            for (int i = 0; i < r.iterations; i++)
            {
                Array.Clear(delta,0,delta.Length);
                for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    if (mobility[z,x] <= 0) continue;
                    Transfer(x,z,x+1,z,dx);
                    Transfer(x,z,x,z+1,dz);
                    Transfer(x,z,x+1,z+1,diagonal);
                    Transfer(x,z,x-1,z+1,diagonal);
                }
                for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++) h[z,x] += delta[z,x];
            }
            deposited = transported;
        }

        float Sample(Vector2 p, out Vector2 gradient, out float mask)
        {
            int x = (int)p.x, z = (int)p.y;
            float a = p.x-x, b = p.y-z;
            float nw = h[z,x], ne = h[z,x+1], sw = h[z+1,x], se = h[z+1,x+1];
            gradient = new Vector2(Mathf.Lerp(ne-nw,se-sw,b)/dx,Mathf.Lerp(sw-nw,se-ne,a)/dz);
            mask = Mathf.Lerp(Mathf.Lerp(mobility[z,x],mobility[z,x+1],a),
                              Mathf.Lerp(mobility[z+1,x],mobility[z+1,x+1],a),b);
            return Mathf.Lerp(Mathf.Lerp(nw,ne,a),Mathf.Lerp(sw,se,a),b);
        }

        float Exchange(Vector2 p, float amount)
        {
            int x = (int)p.x, z = (int)p.y;
            float a = p.x-x, b = p.y-z;
            // Redistribute a deposit across the eligible corners at a mask boundary.
            if (amount > 0)
            {
                float eligible = 0;
                for (int j = 0; j < 2; j++)
                for (int i = 0; i < 2; i++)
                    if (mobility[z+j,x+i] > 0) eligible += (i == 0 ? 1-a : a)*(j == 0 ? 1-b : b);
                if (eligible <= 0) return 0;
                amount /= eligible;
            }
            float total = 0;
            for (int j = 0; j < 2; j++)
            for (int i = 0; i < 2; i++)
            {
                float k = (i == 0 ? 1-a : a)*(j == 0 ? 1-b : b);
                if (mobility[z+j,x+i] <= 0) continue;
                float old = h[z+j,x+i];
                float change = Mathf.Clamp(amount*k*(amount < 0 ? mobility[z+j,x+i] : 1),-old,ceiling-old);
                h[z+j,x+i] = old+change;
                total += change;
            }
            if (total < 0) transported -= total;
            else deposited += total;
            return total;
        }

        void Hydraulic(Request r)
        {
            var rng = new System.Random(r.seed);
            float step = Mathf.Min(dx,dz);
            for (int i = 0; i < r.droplets && width > 1 && height > 1; i++)
            {
                var p = new Vector2((float)rng.NextDouble()*(width-1),(float)rng.NextDouble()*(height-1));
                if (p.x >= width-1 || p.y >= height-1) continue;
                Vector2 direction = Vector2.zero;
                float sediment = 0, speed = 1, water = 1;
                for (int life = 0; life < r.lifetime && water > .01f; life++)
                {
                    float current = Sample(p,out var gradient,out float mask);
                    if (mask <= 0) break;
                    direction = (direction*r.inertia-gradient*(1-r.inertia)).normalized;
                    if (direction == Vector2.zero) break;
                    var next = p+new Vector2(direction.x*step/dx,direction.y*step/dz);
                    if (next.x < 0 || next.y < 0 || next.x >= width-1 || next.y >= height-1) break;
                    float drop = current-Sample(next,out _,out float nextMask);
                    if (nextMask <= 0) break;
                    float capacity = Mathf.Max(0,drop)*speed*water*r.capacity;
                    float amount = drop < 0 ? Mathf.Min(sediment,-drop) :
                        sediment > capacity ? (sediment-capacity)*r.deposition :
                        -Mathf.Min(drop,(capacity-sediment)*r.rate);
                    sediment = Mathf.Max(0,sediment-Exchange(p,amount));
                    speed = Mathf.Sqrt(Mathf.Max(0,speed*speed+2*9.81f*drop));
                    water *= 1-r.evaporation;
                    p = next;
                    if (speed <= .001f) break;
                }
                // Settle remaining sediment at the last valid position.
                if (sediment > 0) Exchange(p,sediment);
            }
        }
    }
}
