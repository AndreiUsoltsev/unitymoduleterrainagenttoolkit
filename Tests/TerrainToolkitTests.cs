using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace InteractiveSoftware.TerrainAgentToolkit.Tests
{
    public partial class TerrainToolkitTests
    {
        Terrain terrain;
        TerrainData data;
        Surface surface;
        TerrainLayer[] layers;
        Texture2D texture;
        Region patch;
        int undoGroup;

        [SetUp]
        public void SetUp()
        {
            Undo.IncrementCurrentGroup();
            undoGroup = Undo.GetCurrentGroup();
            data = new TerrainData { heightmapResolution = 33, alphamapResolution = 32, size = new Vector3(64,20,32) };
            data.SetDetailResolution(32,8);
            terrain = Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();
            terrain.name = "ToolkitTest-" + Guid.NewGuid().ToString("N");
            terrain.transform.position = new Vector3(-32,10,40);
            surface = new Surface(data,terrain.transform.position);
            patch = new Region { x = 0, z = 56, radius = 5, softness = 0 };
        }

        [TearDown]
        public void TearDown()
        {
            Undo.RevertAllDownToGroup(undoGroup);
            Object.DestroyImmediate(terrain.gameObject);
            Object.DestroyImmediate(data);
            if (layers != null) foreach (var layer in layers) Object.DestroyImmediate(layer);
            if (texture) Object.DestroyImmediate(texture);
        }

        Report Run(Request r)
        {
            r.target = TerrainTransaction.Id(terrain);
            var report = new Report();
            TerrainTransaction.Execute(r,report);
            return report;
        }

        void PreparePaint()
        {
            layers = new[] {new TerrainLayer(),new TerrainLayer(),new TerrainLayer()};
            data.terrainLayers = layers;
            var alpha = new float[32,32,3];
            for (int z = 0; z < 32; z++)
            for (int x = 0; x < 32; x++) alpha[z,x,0] = 1;
            data.SetAlphamaps(0,0,alpha);
        }

        [Test]
        public void CoordinatesRespectTranslationAndAspectRatio()
        {
            Assert.AreEqual(new Vector2(32,72),surface.Point(32,32,33,true));
            Assert.AreEqual(new Vector2(.25f,.75f),surface.UV(new Vector2(-16,64)));
            Assert.AreEqual(new Vector2(-31,40.5f),surface.Point(0,0,32));
            Assert.AreEqual(new Vector2Int(31,31),surface.Cell(new Vector2(32,72),32,surface.Window(surface.Bounds,32)));
        }

        [Test]
        public void MasksCombineWorldHeightFadeAndInvertedRegion()
        {
            using var mask = new MaskSystem(surface,surface.Bounds,new[]
            {
                new Mask { type = "height", min = 11, fade = 2 },
                new Mask { type = "region", region = patch, invert = true }
            });
            Assert.AreEqual(0,mask.Evaluate(new Vector2(0,56)));
            Assert.AreEqual(.5f,mask.Evaluate(new Vector2(20,56)),.001f);
        }

        [TestCase("circle")]
        [TestCase("rectangle")]
        [TestCase("ellipse")]
        [TestCase("polygon")]
        [TestCase("spline")]
        public void BrushesStayLocal(string shape)
        {
            patch.shape = shape;
            patch.points = new[] { new[] {-5f,52f},new[] {0f,60f},new[] {5f,52f} };
            Run(new Request { op = "raise", region = patch, amount = 4 });
            Assert.AreEqual(14,surface.Height(new Vector2(0,56)),.003f);
            Assert.AreEqual(10,surface.Height(new Vector2(-24,56)),.003f);
        }

        [Test]
        public void SeedIsRepeatableAndChangesOutput()
        {
            float[,] Generate(int seed)
            {
                Run(new Request { op = "generate", seed = seed, island = true });
                return data.GetHeights(0,0,33,33);
            }
            var first = Generate(44);
            CollectionAssert.AreEqual(first,Generate(44));
            CollectionAssert.AreNotEqual(first,Generate(45));
        }

        [Test]
        public void PaintPreservesWeightsAndOutsideCells()
        {
            PreparePaint();
            Run(new Request { op = "paint_by_height", layer = 2, min = 9, max = 11, region = patch, strength = .6f });
            var a = data.GetAlphamaps(0,0,32,32);
            Assert.AreEqual(.6f,a[16,16,2],.01f);
            Assert.AreEqual(1,a[16,16,0]+a[16,16,2],.01f);
            Assert.AreEqual(1,a[0,0,0],.01f);
            Run(new Request { op = "clear_texture", layer = 2, region = patch });
            Assert.AreEqual(1,data.GetAlphamaps(16,16,1,1)[0,0,0],.01f);
        }

        [Test]
        public void PreviewReturnsPngWithoutChangingOriginal()
        {
            PreparePaint();
            var preview = Run(new Request { op = "batch", preview = true, pixels = 64, operations = new[]
            {
                new Request { op = "raise", amount = 4 },
                new Request { op = "paint_texture", layer = 1 }
            }});
            try
            {
                Assert.AreEqual("preview",preview.status);
                Assert.IsTrue(File.Exists(preview.images.Single()));
                Assert.AreEqual(0,data.GetHeight(16,16),.001f);
                Assert.AreEqual(1,data.GetAlphamaps(16,16,1,1)[0,0,0],.01f);
            }
            finally { foreach (var file in preview.images) File.Delete(file); }
        }

        [Test]
        public void ExistingTerrainPreviewMatchesLocalEditAndUndoRestoresRelief()
        {
            // Simulate hand-authored terrain, independent of the toolkit's create command.
            var slope = new float[33,33];
            for (int z = 0; z < 33; z++)
            for (int x = 0; x < 33; x++) slope[z,x] = .2f + x*.008f + z*.003f;
            slope[16,24] = .85f;
            data.SetHeights(0,0,slope);
            var original = data.GetHeights(0,0,33,33);
            var edit = new Request
            {
                op = "smooth", target = terrain.name, preview = true, pixels = 65,
                region = new Region { x = 16, z = 56, radius = 6, softness = .5f }
            };
            var preview = new Report();
            TerrainTransaction.Execute(edit,preview);
            var png = new Texture2D(2,2);
            try
            {
                CollectionAssert.AreEqual(original,data.GetHeights(0,0,33,33));
                var projection = JObject.FromObject(preview.projection);
                Assert.AreEqual(12f/64,projection.Value<float>("metersPerPixelX"),.0001f);
                Assert.AreEqual(12f/64,projection.Value<float>("metersPerPixelZ"),.0001f);
                Assert.IsTrue(png.LoadImage(File.ReadAllBytes(preview.images.Single())));
                edit.preview = false;
                var applied = new Report();
                TerrainTransaction.Execute(edit,applied);
                Assert.AreSame(data,terrain.terrainData);
                var after = data.GetHeights(0,0,33,33);
                Assert.Less(after[16,24],original[16,24]-.1f);
                Assert.AreEqual(after[16,24],png.GetPixel(32,32).r,.01f);
                for (int z = 0; z < 33; z++)
                for (int x = 0; x < 33; x++)
                    if ((x-24)*(x-24)*4+(z-16)*(z-16) > 36)
                        Assert.AreEqual(original[z,x],after[z,x]);
                Run(new Request { op = "undo", transactionId = applied.transactionId });
                CollectionAssert.AreEqual(original,data.GetHeights(0,0,33,33));
            }
            finally
            {
                Object.DestroyImmediate(png);
                foreach (var path in preview.images) File.Delete(path);
            }
        }

        [Test]
        public void BatchPreviewFramesUnionOfClippedRegions()
        {
            var result = Run(new Request { op = "batch", preview = true, pixels = 65, operations = new[]
            {
                new Request { op = "raise", region = new Region { x = -30, z = 48, radius = 6 } },
                new Request { op = "noise", region = new Region { x = -14, z = 56, radius = 4 } }
            }});
            try
            {
                var projection = JObject.FromObject(result.projection);
                Assert.AreEqual(22f/64,projection.Value<float>("metersPerPixelX"),.0001f);
                Assert.AreEqual(18f/64,projection.Value<float>("metersPerPixelZ"),.0001f);
                Assert.AreEqual(0,data.GetHeight(1,8));
            }
            finally { foreach (var path in result.images) File.Delete(path); }
        }

        [Test]
        public void BatchRollsBackOnFailure()
        {
            PreparePaint();
            Assert.Throws<ArgumentException>(() => Run(new Request { op = "batch", operations = new[]
            {
                new Request { op = "raise" }, new Request { op = "paint_texture", layer = 2 },
                new Request { op = "paint_texture", layer = 99 }
            }}));
            Assert.AreEqual(0,data.GetHeight(16,16),.001f);
            Assert.AreEqual(1,data.GetAlphamaps(16,16,1,1)[0,0,0],.01f);
        }

        [Test]
        public void UndoRestoresWholeBatch()
        {
            var result = Run(new Request { op = "batch", operations = new[]
            {
                new Request { op = "raise", amount = 4 }, new Request { op = "lower", amount = 1 }
            }});
            Assert.AreEqual(3,data.GetHeight(16,16),.003f);
            Run(new Request { op = "undo", transactionId = result.transactionId });
            Assert.AreEqual(0,data.GetHeight(16,16),.001f);
        }

        [Test]
        public void GuardRejectsSharedDataAndUnrelatedUndo()
        {
            var other = Terrain.CreateTerrainGameObject(data);
            try { Assert.Throws<ArgumentException>(() => Run(new Request { op = "raise" })); }
            finally { Object.DestroyImmediate(other); }
            var result = Run(new Request { op = "raise" });
            Undo.RegisterCompleteObjectUndo(terrain,"Unrelated");
            Undo.IncrementCurrentGroup();
            Assert.Throws<InvalidOperationException>(() => Run(new Request { op = "undo", transactionId = result.transactionId }));
            Assert.AreEqual(5,data.GetHeight(16,16),.003f);
        }

        [Test]
        public void CreatedTerrainPersistsAndTreesMaintainSpacing()
        {
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/TerrainToolkitTestTree.prefab");
            var tree = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var report = new Report();
            Terrain created = null;
            string asset = null;
            try
            {
                var lod = tree.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(.01f, new[] { tree.GetComponent<Renderer>() }) });
                lod.RecalculateBounds();
                PrefabUtility.SaveAsPrefabAsset(tree,path);
                string name = "TestTerrain-" + Guid.NewGuid().ToString("N");
                TerrainTransaction.Execute(new Request
                {
                    op = "create", name = name, resolution = 33, width = 64, length = 64, height = 10,
                    detailResolution = 32, trees = new[] {path},
                    operations = new[]
                    {
                        new Request { op = "generate" },
                        new Request { op = "scatter_trees", count = 25, spacing = 5, seed = 12 }
                    }
                },report);
                created = GameObject.Find(name).GetComponent<Terrain>();
                var d = created.terrainData;
                asset = AssetDatabase.GetAssetPath(d);
                Assert.IsTrue(AssetDatabase.Contains(d));
                Assert.AreEqual(25,d.treeInstanceCount);
                var tile = new Surface(d,Vector3.zero);
                var points = d.treeInstances.Select(tile.Position).ToArray();
                for (int i = 0; i < points.Length; i++)
                for (int j = 0; j < i; j++) Assert.GreaterOrEqual(Vector2.Distance(points[i],points[j]),4.999f);
                TerrainTransaction.Execute(new Request { op = "remove_vegetation", target = report.terrainId,
                    region = new Region { x = points[0].x, z = points[0].y, radius = 2 } },new Report());
                Assert.AreEqual(24,d.treeInstanceCount);
            }
            finally
            {
                Undo.RevertAllDownToGroup(undoGroup);
                if (created) Object.DestroyImmediate(created.gameObject);
                if (!string.IsNullOrEmpty(asset)) AssetDatabase.DeleteAsset(asset);
                // Let other packages finish delayed prefab import callbacks first.
                string guid = AssetDatabase.AssetPathToGUID(path);
                EditorApplication.delayCall += () =>
                {
                    if (!string.IsNullOrEmpty(guid) && AssetDatabase.AssetPathToGUID(path) == guid)
                        AssetDatabase.DeleteAsset(path);
                };
                Object.DestroyImmediate(tree);
            }
        }

        [TestCase("top")]
        [TestCase("ground")]
        [TestCase("perspective")]
        [TestCase("region")]
        [TestCase("slopemap")]
        [TestCase("textures")]
        [TestCase("mask")]
        [TestCase("vegetation")]
        public void CapturesReturnProjectionAndReleaseCameras(string mode)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null &&
                mode is "top" or "ground" or "perspective" or "region") Assert.Ignore("Needs graphics device.");
            PreparePaint();
            int cameras = Resources.FindObjectsOfTypeAll<Camera>().Length;
            var result = Run(new Request { op = "capture_" + mode, x = 0, z = 55, pixels = 64, region = patch });
            try
            {
                Assert.NotNull(result.projection);
                Assert.Greater(new FileInfo(result.images.Single()).Length,64);
                Assert.AreEqual(cameras,Resources.FindObjectsOfTypeAll<Camera>().Length);
            }
            finally { foreach (var file in result.images) File.Delete(file); }
        }

        [Test]
        public void CombinedMasksAndOrderedRulesFilterSlopesAndTextures()
        {
            PreparePaint();
            Run(new Request { op = "paint_rules", rules = new[]
            {
                new Rule { layer = 1, strength = .5f, masks = new[] {new Mask { type = "slope", max = 10 }} },
                new Rule { layer = 2, strength = .5f, masks = new[] {new Mask { type = "water", min = 5 }} }
            }});
            Run(new Request { op = "raise", amount = 3, masks = new[]
            {
                new Mask { type = "texture", layer = 2, min = .4f },
                new Mask { type = "distance", region = new Region {x = 0, z = 56, radius = 0}, max = 3 }
            }});
            Assert.AreEqual(3,data.GetHeight(16,16),.003f);
            Assert.AreEqual(0,data.GetHeight(16,25),.003f);
        }

        [Test]
        public void ImportFlipsNeitherZAxisNorRegion()
        {
            texture = new Texture2D(2,2);
            texture.SetPixels(new[] {Color.black,Color.black,Color.white,Color.white});
            texture.Apply();
            string path = Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N")+".png");
            try
            {
                File.WriteAllBytes(path,texture.EncodeToPNG());
                Run(new Request { op = "import_heightmap", image = path, region = patch });
                // The two image rows are 10 m apart. Linear interpolation gives a 2:1 incline.
                for (int z = 11; z <= 21; z++)
                    Assert.AreEqual((z-11)*2f,data.GetHeight(16,z),.003f,"row " + z);
                Assert.AreEqual(0,data.GetHeight(16,25),.003f);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void DetailsRespectRegionAndReplacement()
        {
            texture = new Texture2D(4,4);
            data.detailPrototypes = new[] {new DetailPrototype {prototypeTexture = texture},
                new DetailPrototype {prototypeTexture = texture}};
            Run(new Request { op = "scatter_grass", density = 3 });
            Run(new Request { op = "replace_vegetation", kind = "details", replacement = 1, region = patch });
            Assert.AreEqual(3,data.GetDetailLayer(0,0,32,32,0)[0,0]);
            Assert.AreEqual(3,data.GetDetailLayer(0,0,32,32,1)[16,16]);
            Assert.AreEqual(0,data.GetDetailLayer(0,0,32,32,0)[16,16]);
        }
    }
}
