using System;
using UnityEngine;
using System.Linq;
using System.IO;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal static class TerrainVisualizer
    {
        public static void Capture(Surface s, Brush brush, Request r, string mode, Report report, Rect? previewArea = null)
        {
            if (r.pixels < 64 || r.pixels > 4096) throw new ArgumentException("pixels must be 64..4096.");
            var area = previewArea ?? brush.Area;
            bool view = mode is "top" or "region" or "ground" or "perspective";
            if (previewArea.HasValue && view) throw new ArgumentException("Preview supports data maps only.");
            int width = r.pixels;
            int height = mode is "top" or "region" ? Mathf.Clamp(Mathf.RoundToInt(width*area.height/area.width),1,4096) : width;
            var image = new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                if (view) Render(s,area,r,mode,image,report);
                else Map(s,brush,area,r,mode,image,report);
                string folder = Path.GetFullPath("Library/TerrainAgentToolkit");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, mode + "-" + Guid.NewGuid().ToString("N") + ".png");
                File.WriteAllBytes(path,image.EncodeToPNG());
                report.images.Add(path);
            }
            finally { UnityEngine.Object.DestroyImmediate(image); }
        }

        static void Map(Surface s, Brush brush, Rect area, Request r, string mode, Texture2D image, Report report)
        {
            int n = image.width;
            var d = s.Data;
            using var masks = new MaskSystem(s, area, mode == "vegetation" ?
                new[] {new Mask { type = "vegetation" }} : r.masks);
            Func<Vector2,Color> color;
            switch (mode)
            {
                case "geology":
                    var channel = s.Geology.Channel(r.channel);
                    report.stages.Add(new { r.channel, low = "#142335", high = "#FFDC83" });
                    color = p =>
                    {
                        float v = channel(p);
                        var middle = new Color(.09f,.59f,.54f);
                        return v < .5f ? Color.Lerp(new Color32(20,35,53,255),middle,v*2)
                            : Color.Lerp(middle,new Color32(255,220,131,255),v*2-1);
                    };
                    break;
                case "heightmap": color = p => Color.white * ((s.Height(p)-s.Origin.y)/d.size.y); break;
                case "slopemap": color = p => Color.Lerp(new Color(.07f,.22f,.24f),new Color(1,.48f,.18f),s.Slope(p)/60); break;
                case "mask": color = p => Color.white * (masks.Evaluate(p)*brush.Weight(p)); break;
                case "vegetation": color = p => Color.Lerp(new Color(.1f,.12f,.09f),new Color(.44f,.83f,.24f),masks.Evaluate(p)); break;
                case "textures":
                    int resolution = d.alphamapResolution;
                    int layers = d.alphamapLayers;
                    if (layers == 0) throw new ArgumentException("No terrain layers.");
                    var w = s.Window(area,resolution);
                    var weights = d.GetAlphamaps(w.x,w.y,w.width,w.height);
                    var palette = Enumerable.Range(0,layers).Select(i => Color.HSVToRGB(i*.618034f % 1,.68f,.9f)).ToArray();
                    color = p =>
                    {
                        var c = s.Cell(p,resolution,w);
                        var rgb = Color.black;
                        for (int i = 0; i < layers; i++) rgb += palette[i] * weights[c.y,c.x,i];
                        return rgb;
                    };
                    break;
                default: throw new ArgumentException("Unknown map type: " + mode);
            }
            var pixels = new Color32[n*n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var uv = new Vector2(x,y)/(n-1);
                var p = Rect.NormalizedToPoint(area,uv);
                var rgb = color(p);
                if (r.overlay)
                {
                    if ((x*10) % (n-1) < 10 || (y*10) % (n-1) < 10)
                        rgb = Color.Lerp(rgb, rgb.grayscale > .5f ? Color.black : Color.white,.38f);
                    if (x == 0 || y == 0 || x == n-1 || y == n-1) rgb = Color.cyan;
                    // North arrow and a scale bar spanning one grid interval.
                    int dx = x-n/16, dy = n-1-n/32-y;
                    if ((dy >= 0 && dy <= n/12 && (Math.Abs(dx) <= 1 ||
                        dy < n/32 && Math.Abs(Math.Abs(dx)-dy) <= 1)) ||
                        (y >= n/24 && y <= n/24+2 && x >= n/24 && x <= n/24+(n-1)/10)) rgb = Color.yellow;
                }
                pixels[y*n+x] = rgb;
            }
            if (r.overlay && n >= 256) Labels(pixels,n,area);
            image.SetPixels32(pixels);
            image.Apply();
            report.projection = new { type = "xz", width = n, height = n, north = "+Z", origin = "top-left",
                metersPerPixelX = area.width/(n-1), metersPerPixelZ = area.height/(n-1),
                gridMetersX = area.width/10, gridMetersZ = area.height/10, terrain = Surface.Describe(s.Bounds) };
        }

        // Tiny monospaced glyphs keep overlays independent of fonts and Editor DPI.
        static void Labels(Color32[] pixels, int n, Rect area)
        {
            const string symbols = "0123456789-.NSEWM";
            string[] glyphs =
            {
                "75557","26227","71747","71717","55711","74717","74757","71111","75757","75717",
                "00700","00002","57555","74717","74647","55575","57755"
            };
            int scale = Mathf.Clamp(n/256,1,6);
            void Label(int x, int y, string text)
            {
                int width = text.Length*4*scale;
                x = Mathf.Clamp(x-width/2,2,n-width-3);
                y = Mathf.Clamp(y,2,n-5*scale-3);
                for (int j = -1; j <= 5*scale; j++)
                for (int i = -1; i <= width; i++)
                {
                    int index = (j+y)*n+x+i;
                    bool ink = false;
                    if (i >= 0 && i < width && j >= 0 && j < 5*scale)
                    {
                        int column = i/scale;
                        int k = symbols.IndexOf(text[column/4]);
                        if (k >= 0 && column%4 < 3)
                            ink = ((glyphs[k][4-j/scale]-'0') & (4 >> (column%4))) != 0;
                    }
                    pixels[index] = ink ? Color.white : Color.Lerp(pixels[index],Color.black,.72f);
                }
            }
            Label(n/2,n-8*scale,"N");
            Label(n/2,3*scale,"S");
            Label(6*scale,n/2,"W");
            Label(n-6*scale,n/2,"E");
            Label(n/10,n/24+5,(area.width/10).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"M");
            for (int i = 2; i < 10; i += 2)
            {
                Label(n*i/10,4,Mathf.RoundToInt(area.xMin+area.width*i/10).ToString());
                Label(4,n*i/10,Mathf.RoundToInt(area.yMin+area.height*i/10).ToString());
            }
        }

        static void Render(Surface s, Rect area, Request r, string mode, Texture2D image, Report report)
        {
            var obj = UnityEditor.EditorUtility.CreateGameObjectWithHideFlags("Terrain capture", HideFlags.HideAndDontSave, typeof(Camera));
            var previous = RenderTexture.active;
            RenderTexture rt = null;
            try
            {
                var camera = obj.GetComponent<Camera>();
                camera.enabled = false;
                rt = RenderTexture.GetTemporary(image.width,image.height,24);
                camera.targetTexture = rt;
                camera.nearClipPlane = .05f;
                camera.farClipPlane = s.Data.size.magnitude * 4 + 100;
                camera.fieldOfView = 60;
                var center = new Vector3(area.center.x, s.Height(area.center), area.center.y);
                if (mode == "ground")
                {
                    var p = new Vector2(r.x,r.z);
                    if (!s.Bounds.Contains(p)) throw new ArgumentException("Ground camera outside terrain.");
                    obj.transform.SetPositionAndRotation(new Vector3(p.x,s.Height(p)+r.eye,p.y),Quaternion.Euler(r.pitch,r.yaw,0));
                }
                else if (mode == "perspective")
                {
                    var rotation = Quaternion.Euler(r.pitch == 0 ? 35 : r.pitch,r.yaw,0);
                    obj.transform.SetPositionAndRotation(center - rotation * Vector3.forward * area.size.magnitude,rotation);
                }
                else
                {
                    camera.orthographic = true;
                    camera.orthographicSize = area.height/2;
                    camera.aspect = area.width/area.height;
                    center.y = s.Origin.y + s.Data.size.y + 10;
                    obj.transform.SetPositionAndRotation(center,Quaternion.Euler(90,0,0));
                }
                camera.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                image.Apply();
                var vp = camera.projectionMatrix * camera.worldToCameraMatrix;
                report.projection = new { type = camera.orthographic ? "orthographic" : "perspective",
                    image.width, image.height, camera.nearClipPlane, camera.farClipPlane,
                    worldToClipRowMajor = Enumerable.Range(0,16).Select(i => vp[i/4,i%4]).ToArray() };
                camera.targetTexture = null;
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(obj);
                if (rt) RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
