using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace InteractiveSoftware.TerrainAgentToolkit.Tests
{
    public partial class TerrainToolkitTests
    {
        float[,] Heights() => data.GetHeights(0,0,33,33);

        [Test]
        public void WarpingAndBandsChangeLandformReproducibly()
        {
            float[,] Generate(float warp, int octaves, int seed = 12)
            {
                Run(new Request { op = "generate_multilevel", seed = seed, bands = new[]
                {
                    new NoiseBand { scale = 23, amplitude = 10, warp = warp, octaves = octaves },
                    new NoiseBand { scale = 17, mode = "ridge", amplitude = 6, seed = 20 }
                }});
                return Heights();
            }
            var reference = Generate(14,4);
            CollectionAssert.AreEqual(reference,Generate(14,4));
            CollectionAssert.AreNotEqual(reference,Generate(0,4));
            CollectionAssert.AreNotEqual(reference,Generate(14,1));
            CollectionAssert.AreNotEqual(reference,Generate(14,4,42));
        }

        [Test]
        public void NestedRegionControlsOnlyOneBand()
        {
            Run(new Request { op = "generate_multilevel", baseHeight = 2,
                bands = new[] {new NoiseBand { amplitude = 0, bias = 4, region = patch }} });
            Assert.AreEqual(6,data.GetHeight(16,16),.002f);
            Assert.AreEqual(2,data.GetHeight(0,0),.002f);
        }

        [TestCase("hydraulic_erosion")]
        [TestCase("thermal_erosion")]
        public void ErosionMovesSedimentDeterministicallyAndStaysInsideBrush(string operation)
        {
            var slope = new float[33,33];
            for (int z = 0; z < 33; z++)
            for (int x = 0; x < 33; x++) slope[z,x] = z/40f;
            float[,] Simulate()
            {
                data.SetHeights(0,0,slope);
                Run(new Request { op = operation, talus = 8, iterations = 5, seed = 23, droplets = 120,
                    region = new Region { shape = "rectangle", x = 0, z = 56, radius = 11, softness = 0 } });
                return Heights();
            }
            var h = Simulate();
            CollectionAssert.AreEqual(h,Simulate());
            Assert.IsTrue(h.Cast<float>().All(v => v >= 0 && v <= 1));
            Assert.AreEqual(slope[0,0],h[0,0],.0001f);
            Assert.AreEqual(slope[20,5],h[20,5],.0001f);
            Assert.IsTrue(h.Cast<float>().Zip(slope.Cast<float>(),(a,b) => a-b).Any(v => v > .001f));
            Assert.IsTrue(h.Cast<float>().Zip(slope.Cast<float>(),(a,b) => a-b).Any(v => v < -.001f));
        }

        [Test]
        public void ThermalFluxConservesMassAndRespectsTalus()
        {
            var pile = new float[33,33];
            pile[16,16] = .8f;
            data.SetHeights(0,0,pile);
            Run(new Request { op = "thermal_erosion", talus = 89 });
            Assert.AreEqual(.8f,Heights()[16,16],.0001f);
            Run(new Request { op = "thermal_erosion", talus = 30 });
            var after = Heights();
            Assert.Less(after[16,16],.8f);
            Assert.Greater(after[16,17],0);
            Assert.AreEqual(.8f,after.Cast<float>().Sum(),.001f);
        }

        [Test]
        public void DrainageFlowsIntoValleyAndSlopeOrientationAffectsSunlight()
        {
            var valley = new float[33,33];
            for (int z = 0; z < 33; z++)
            for (int x = 0; x < 33; x++) valley[z,x] = .04f*Math.Abs(x-16)+.005f*z;
            data.SetHeights(0,0,valley);
            var g = surface.Geology;
            var center = new Vector2(0,56);
            var west = new Vector2(-30,56);
            var east = new Vector2(30,56);
            foreach (string channel in new[] {"flow","moisture","concavity","moss"})
                Assert.Greater(g.Channel(channel)(center),g.Channel(channel)(west),channel);
            var sun = g.Channel("sunlight",90,35);
            Assert.Greater(sun(west),sun(east));
            foreach (string channel in new[] {"scree","forest","rock"})
                Assert.That(g.Channel(channel)(center),Is.InRange(0f,1f));
        }

        [Test]
        public void GeologyRebuildsAfterHeightChangeInSameBatch()
        {
            PreparePaint();
            Run(new Request { op = "batch", operations = new[]
            {
                new Request { op = "paint_by_mask", masks = new[] { new Mask { type = "rock" } }, layer = 1 },
                new Request { op = "raise", amount = 14, region = patch },
                new Request { op = "paint_by_mask", masks = new[] { new Mask { type = "rock" } }, layer = 2 }
            }});
            var a = data.GetAlphamaps(0,0,32,32);
            Assert.IsTrue(Enumerable.Range(0,32).Any(z => a[z,16,2] > .2f));
            Assert.AreEqual(0,a[0,0,2]);
        }

        [Test]
        public void LaterStrataRespectPriorOccupancyAndHabitat()
        {
            texture = new Texture2D(4,4);
            data.detailPrototypes = new[] { new DetailPrototype {prototypeTexture = texture},
                new DetailPrototype {prototypeTexture = texture} };
            var stages = new[]
            {
                new Stratum { kind = "details", density = 3, masks = new[] {new Mask { type = "region", region = patch }} },
                new Stratum { kind = "details", prototype = 1, density = 8, clearance = 1.5f, habitat = "sunlight",
                    masks = new[] { new Mask {type = "proximity", kind = "details", prototype = 0, max = 6} } }
            };
            var result = Run(new Request { op = "scatter_hierarchy", strata = stages });
            Assert.AreEqual(2,result.stages.Count);
            var first = data.GetDetailLayer(0,0,32,32,0);
            var second = data.GetDetailLayer(0,0,32,32,1);
            Assert.Greater(first[16,16],0);
            Assert.AreEqual(0,second[16,16]);
            Assert.AreEqual(0,second[0,0]);
            Assert.Greater(second.Cast<int>().Sum(),0);
            Run(new Request { op = "undo", transactionId = result.transactionId });
            Assert.AreEqual(0,data.GetDetailLayer(0,0,32,32,0).Cast<int>().Sum());
            Assert.AreEqual(0,data.GetDetailLayer(0,0,32,32,1).Cast<int>().Sum());
        }

        [Test]
        public void MaterialRendersMaskHeightAndRestoresOriginal()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.GetType().Name != "UniversalRenderPipelineAsset")
                Assert.Ignore("Needs URP and graphics.");
            var old = terrain.materialTemplate;
            var oldDistance = terrain.basemapDistance;
            var sun = new GameObject("Test sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(90,0,0);
            sun.intensity = 1.5f;
            Texture2D Solid(Color c)
            {
                var tex = new Texture2D(4,4,TextureFormat.RGBA32,false,true);
                tex.SetPixels(Enumerable.Repeat(c,16).ToArray());
                tex.Apply();
                return tex;
            }
            Color Center()
            {
                var result = Run(new Request { op = "capture_top", pixels = 64 });
                var png = new Texture2D(2,2);
                try
                {
                    png.LoadImage(File.ReadAllBytes(result.images.Single()));
                    return png.GetPixel(png.width/2,png.height/2);
                }
                finally
                {
                    File.Delete(result.images.Single());
                    Object.DestroyImmediate(png);
                }
            }
            var red = Solid(Color.red);
            var green = Solid(Color.green);
            var high = Solid(new Color(0,1,1,0));
            var low = Solid(new Color(0,1,0,0));
            string path = null;
            bool async = ShaderUtil.allowAsyncCompilation;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                layers = new[] {new TerrainLayer {diffuseTexture = red, maskMapTexture = high},
                    new TerrainLayer {diffuseTexture = green, maskMapTexture = low}};
                data.terrainLayers = layers;
                var alpha = new float[32,32,2];
                for (int z = 0; z < 32; z++)
                for (int x = 0; x < 32; x++) alpha[z,x,0] = alpha[z,x,1] = .5f;
                data.SetAlphamaps(0,0,alpha);
                Run(new Request { op = "set_material", preview = true });
                Assert.AreEqual(old,terrain.materialTemplate);
                var result = Run(new Request { op = "set_material", transition = .1f });
                var mat = terrain.materialTemplate;
                path = AssetDatabase.GetAssetPath(mat);
                Assert.AreEqual(TerrainMaterial.ShaderName,mat.shader.name);
                Assert.IsTrue(AssetDatabase.Contains(mat));
                var rock = Center();
                mat.SetFloat("_MicroHeight",0);
                var mixed = Center();
                Assert.IsFalse(ShaderUtil.ShaderHasError(mat.shader));
                Assert.Greater(rock.r,rock.g+.05f,$"high layer {rock} mixed {mixed}");
                Assert.Greater(mixed.g,rock.g+.03f,$"high layer {rock} mixed {mixed}");
                Run(new Request { op = "undo", transactionId = result.transactionId });
                Assert.AreEqual(old,terrain.materialTemplate);
                Assert.AreEqual(oldDistance,terrain.basemapDistance,.01f);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                if (!string.IsNullOrEmpty(path)) AssetDatabase.DeleteAsset(path);
                Object.DestroyImmediate(sun.gameObject);
                foreach (var tex in new[] {red,green,high,low}) Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void TriplanarUsesVerticalAxisOnSteepCliff()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.GetType().Name != "UniversalRenderPipelineAsset")
                Assert.Ignore("Needs URP and graphics.");
            texture = new Texture2D(16,16,TextureFormat.RGBA32,false,true);
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++) texture.SetPixel(x,z,z >= 4 && z < 12 ? Color.red : Color.green);
            texture.Apply();
            layers = new[] {new TerrainLayer {diffuseTexture = texture, tileSize = new Vector2(8,8)}};
            data.terrainLayers = layers;
            var ramp = Heights();
            var alpha = new float[32,32,1];
            for (int z = 0; z < 33; z++)
            for (int x = 0; x < 33; x++)
            {
                ramp[z,x] = Mathf.Clamp01(.5f+(z-16)*.2f);
                if (x < 32 && z < 32) alpha[z,x,0] = 1;
            }
            data.SetAlphamaps(0,0,alpha);
            data.SetHeights(0,0,ramp);
            terrain.heightmapPixelError = 1;
            var light = new GameObject("Cliff test light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(30,0,0);
            light.intensity = 2;
            var material = new Material(Shader.Find(TerrainMaterial.ShaderName));
            bool async = ShaderUtil.allowAsyncCompilation;
            Color Sample(float triplanar)
            {
                material.SetFloat("_Triplanar",triplanar);
                var result = Run(new Request { op = "capture_top", pixels = 512 });
                var png = new Texture2D(2,2);
                try
                {
                    png.LoadImage(File.ReadAllBytes(result.images.Single()));
                    return png.GetPixel(png.width/2,png.height/2);
                }
                finally
                {
                    File.Delete(result.images.Single());
                    Object.DestroyImmediate(png);
                }
            }
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                terrain.materialTemplate = material;
                material.SetVector("_TerrainSize",data.size);
                var top = Sample(0);
                var cliff = Sample(1);
                Assert.Greater(top.g,top.r+.05f,$"XZ {top} vs cliff {cliff}");
                Assert.Greater(cliff.r,cliff.g+.05f,$"XZ {top} vs cliff {cliff}");
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(light.gameObject);
            }
        }

        [Test]
        public void InvalidStageRevertsGeneration()
        {
            Assert.Throws<ArgumentException>(() => Run(new Request { op = "batch", operations = new[]
            {
                new Request { op = "generate_multilevel" },
                new Request { op = "hydraulic_erosion", evaporation = 2 }
            }}));
            Assert.AreEqual(0,Heights().Cast<float>().Sum());
        }
    }
}
