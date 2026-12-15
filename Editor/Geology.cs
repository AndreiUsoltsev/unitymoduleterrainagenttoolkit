using System;
using UnityEngine;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    // A tile-wide drainage graph allows upstream catchments outside a local paint brush.
    internal sealed class Geology
    {
        readonly Surface surface;
        readonly int n;
        readonly float[] height, flow, concavity, steepness;
        readonly Vector3[] normals;
        readonly float dx, dz;

        public Geology(Surface surface)
        {
            this.surface = surface;
            var data = surface.Data;
            n = Math.Min(1025,data.heightmapResolution);
            dx = data.size.x/(n-1);
            dz = data.size.z/(n-1);
            int count = n*n;
            height = new float[count];
            flow = new float[count];
            normals = new Vector3[count];
            concavity = new float[count];
            steepness = new float[count];
            var order = new int[count];
            var downstream = new int[count];
            var map = n == data.heightmapResolution ? data.GetHeights(0,0,n,n) : null;
            for (int i = 0; i < count; i++)
            {
                int x = i%n, z = i/n;
                height[i] = map == null ? data.GetInterpolatedHeight(x/(n-1f),z/(n-1f)) : map[z,x]*data.size.y;
                order[i] = i;
                flow[i] = 1;
                downstream[i] = -1;
            }

            // Route D8 flow to the steepest lower neighbour using real X/Z distances.
            for (int i = 0; i < count; i++)
            {
                int x = i%n, z = i/n;
                float best = 0;
                for (int b = -1; b <= 1; b++)
                for (int a = -1; a <= 1; a++)
                {
                    if ((a == 0 && b == 0) || x+a < 0 || x+a >= n || z+b < 0 || z+b >= n) continue;
                    int j = i+b*n+a;
                    float slope = (height[i]-height[j])/Mathf.Sqrt(a*a*dx*dx+b*b*dz*dz);
                    if (slope > best) { best = slope; downstream[i] = j; }
                }
                int left = Math.Max(0,x-1), right = Math.Min(n-1,x+1);
                int down = Math.Max(0,z-1), up = Math.Min(n-1,z+1);
                float gx = (height[z*n+right]-height[z*n+left])/((right-left)*dx);
                float gz = (height[up*n+x]-height[down*n+x])/((up-down)*dz);
                normals[i] = new Vector3(-gx,1,-gz).normalized;
                steepness[i] = Mathf.Acos(normals[i].y)*Mathf.Rad2Deg;
                float laplace = 0;
                if (left < x && x < right) laplace += (height[i-1]+height[i+1]-2*height[i])/dx;
                if (down < z && z < up) laplace += (height[i-n]+height[i+n]-2*height[i])/dz;
                concavity[i] = Mathf.Clamp01(.5f+laplace);
            }
            Array.Sort(order,(a,b) => height[b].CompareTo(height[a]));
            foreach (int i in order)
                if (downstream[i] >= 0) flow[downstream[i]] += flow[i];
            float normalizer = Mathf.Log(1+n);
            for (int i = 0; i < count; i++) flow[i] = Mathf.Clamp01(Mathf.Log(flow[i])/normalizer);
        }

        public Func<Vector2,float> Channel(string name, float azimuth = 135, float elevation = 40)
        {
            if (elevation < 0 || elevation > 90) throw new ArgumentException("sunElevation must be 0..90.");
            if (name == "flow") return p => Read(flow,p);
            if (name == "concavity") return p => Read(concavity,p);
            if (name is not ("moisture" or "sunlight" or "rock" or "scree" or "moss" or "forest"))
                throw new ArgumentException("Unknown geology channel: " + name);
            var sun = Quaternion.Euler(-elevation,azimuth,0)*Vector3.forward;
            var values = new float[n*n];
            for (int i = 0; i < values.Length; i++)
            {
                float angle = steepness[i];
                float light = Mathf.Max(0,Vector3.Dot(normals[i],sun));
                float low = 1-height[i]/surface.Data.size.y;
                float rock = Mathf.SmoothStep(0,1,(angle-28)/28);
                float wet = Mathf.Clamp01(.32f*low+.42f*flow[i]+.28f*concavity[i]+.16f*(1-light)-.36f*rock);
                float soil = 1-Mathf.SmoothStep(0,1,(angle-18)/24);
                values[i] = name switch
                {
                    "sunlight" => light,
                    "moisture" => wet,
                    "rock" => rock,
                    "scree" => concavity[i]*Mathf.SmoothStep(0,1,angle/18)*(1-rock),
                    "moss" => wet*(1-.85f*light)*(1-.55f*rock),
                    "forest" => soil*Mathf.SmoothStep(0,1,(wet-.18f)/.38f)*(1-Mathf.SmoothStep(0,1,(wet-.83f)/.17f)),
                    _ => 0
                };
            }
            return p => Read(values,p);
        }

        float Read(float[] field, Vector2 p)
        {
            var uv = surface.UV(p)*(n-1);
            int x = Math.Min(n-2,(int)uv.x), z = Math.Min(n-2,(int)uv.y);
            int i = z*n+x;
            return Mathf.Lerp(Mathf.Lerp(field[i],field[i+1],uv.x-x),
                Mathf.Lerp(field[i+n],field[i+n+1],uv.x-x),uv.y-z);
        }
    }
}
