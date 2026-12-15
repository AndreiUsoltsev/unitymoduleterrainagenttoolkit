using System;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Collections.Generic;
using System.Linq;
using Object = UnityEngine.Object;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal static class TerrainTransaction
    {
        static string lastId;
        static Terrain lastTerrain;
        static string Label(string id) => "Terrain Agent " + id;

        static Terrain[] Loaded() => Resources.FindObjectsOfTypeAll<Terrain>()
            .Where(t => t.gameObject.scene.IsValid() && t.gameObject.scene.isLoaded &&
                !EditorSceneManager.IsPreviewScene(t.gameObject.scene)).ToArray();

        internal static string Id(Terrain terrain)
        {
#if UNITY_6000_3_OR_NEWER
            return terrain.GetEntityId().ToString();
#else
            return terrain.GetInstanceID().ToString();
#endif
        }

        public static void Execute(Request r, Report report)
        {
            var loaded = Loaded();
            if (r.op != "batch" && r.op != "create" && r.operations != null)
                throw new ArgumentException("Only create and batch accept operations.");
            if (r.op is "batch" or "create" && (r.region != null || r.masks != null))
                throw new ArgumentException("Specify region and masks on each operation.");
            if (r.op == "list")
            {
                report.stats = loaded.Select(t => new { id = Id(t), t.name, scene = t.gameObject.scene.path,
                    asset = AssetDatabase.GetAssetPath(t.terrainData) }).ToArray();
                return;
            }
            if (r.op == "undo")
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || !lastTerrain || lastId == null ||
                    lastId != r.transactionId || Undo.GetCurrentGroupName() != Label(lastId))
                    throw new InvalidOperationException("No matching top Undo entry. Use the Unity Undo History window.");
                report.terrainId = Id(lastTerrain);
                report.transactionId = lastId;
                Undo.PerformUndo();
                lastId = null;
                return;
            }
            bool create = r.op == "create";
            Terrain t = null;
            if (!create)
            {
                var matches = loaded.Where(o => Id(o) == r.target || o.name == r.target).ToArray();
                if (matches.Length != 1) throw new ArgumentException("Specify a unique target from terrain list.");
                t = matches[0];
                if (!t.terrainData) throw new ArgumentException("Missing TerrainData.");
                report.terrainId = Id(t);
                if (t.transform.rotation != Quaternion.identity || t.transform.lossyScale != Vector3.one)
                    throw new ArgumentException("Terrain must use identity rotation and unit scale.");
                bool shared = loaded.Any(other => other != t && other.terrainData == t.terrainData);
                if (shared) report.warnings.Add("TerrainData is shared by loaded terrains.");
                if (r.op is "capture_region" or "analyze_region" && r.region == null)
                    throw new ArgumentException("Specify a region.");
                var surface = new Surface(t.terrainData,t.transform.position);
                var brush = new Brush(surface,r.region);
                report.area = Surface.Describe(brush.Area);
                switch (r.op)
                {
                    case "info": case "analyze": case "analyze_region": case "sample":
                    case "validate": case "get_prototypes":
                        report.stats = TerrainAnalyzer.Read(surface,brush,r,report);
                        return;
                }
                if (r.op.StartsWith("capture_",StringComparison.Ordinal))
                {
                    TerrainVisualizer.Capture(surface,brush,r,r.op.Substring(8),report);
                    return;
                }
                if (r.op == "set_material")
                {
                    if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
                    string token = Guid.NewGuid().ToString("N");
                    TerrainMaterial.Apply(t,r,report,Label(token));
                    if (!r.preview)
                    {
                        lastTerrain = t;
                        report.transactionId = lastId = token;
                    }
                    return;
                }
                if (shared && !r.allowShared && !r.preview) throw new ArgumentException("Shared TerrainData. Review before setting allowShared.");
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
            if (!create && t.materialTemplate && t.materialTemplate.shader.name == TerrainMaterial.ShaderName)
            {
                var append = r.op == "batch" ? (r.operations ?? Array.Empty<Request>())
                    .Where(step => step?.op == "add_prototypes").Sum(step => step.layers?.Length ?? 0)
                    : r.op == "add_prototypes" ? r.layers?.Length ?? 0 : 0;
                if (append > 0 && t.terrainData.terrainLayers.Length + append > 4)
                    throw new ArgumentException("Switch the Terrain Geology material before adding a fifth layer.");
            }
            if (r.op == "save")
            {
                if (r.preview) throw new ArgumentException("save does not support preview.");
                Save(t.terrainData);
                return;
            }
            if (r.op == "batch" && !(r.operations?.Length > 0)) throw new ArgumentException("Missing operations.");
            if (create && (r.width <= 0 || r.height <= 0 || r.length <= 0 || r.resolution < 33 || r.resolution > 4097 ||
                !Mathf.IsPowerOfTwo(r.resolution-1) || r.detailResolution < 8 || r.detailResolution > 4048 ||
                r.detailResolution % 8 != 0 || string.IsNullOrWhiteSpace(r.name)))
                throw new ArgumentException("Check name, dimensions, resolution (2^n+1) and detailResolution (multiple of 8).");

            var origin = create ? new Vector3(r.x,r.y,r.z) : t.transform.position;
            var data = create ? new TerrainData() : r.preview ? Object.Instantiate(t.terrainData) : t.terrainData;
            string id = Guid.NewGuid().ToString("N");
            int group = -1;
            string asset = null;
            try
            {
                if (create)
                {
                    data.heightmapResolution = r.resolution;
                    data.alphamapResolution = r.resolution-1;
                    data.SetDetailResolution(r.detailResolution,8);
                    data.size = new Vector3(r.width,r.height,r.length);
                }
                var surface = new Surface(data,origin);
                if (!r.preview)
                {
                    Undo.IncrementCurrentGroup();
                    group = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName(Label(id));
                    if (!create)
                    {
                        Undo.RegisterCompleteObjectUndo(data,Label(id));
                        foreach (var map in data.alphamapTextures) Undo.RegisterCompleteObjectUndo(map,Label(id));
                    }
                }
                var changes = new List<object>();
                var steps = r.op is "batch" or "create" ? r.operations ?? Array.Empty<Request>() : new[] { r };
                Rect? affected = null;
                if (create) AddPrototypes(data,r);
                foreach (var step in steps)
                {
                    if (step != r && (step.target != null || step.preview || step.save || step.operations != null))
                        throw new ArgumentException("target, preview, operations and save belong at the top level.");
                    var brush = new Brush(surface,step.region);
                    int changed = Edit(surface,brush,step,report);
                    var a = brush.Area;
                    if (affected.HasValue)
                    {
                        var min = Vector2.Min(affected.Value.min,a.min);
                        affected = new Rect(min,Vector2.Max(affected.Value.max,a.max)-min);
                    }
                    else affected = a;
                    changes.Add(new { step.op, changed, area = Surface.Describe(a) });
                }
                // The PNG and its world-space metadata must describe the same rectangle.
                var extent = create ? surface.Bounds : affected ?? surface.Bounds;
                report.area = Surface.Describe(extent);
                if (r.preview)
                {
                    report.status = "preview";
                    TerrainVisualizer.Capture(surface,new Brush(surface,r.region),r,r.previewMap,report,extent);
                }
                else
                {
                    if (create)
                    {
                        asset = AssetDatabase.GenerateUniqueAssetPath("Assets/TerrainData.asset");
                        AssetDatabase.CreateAsset(data,asset);
                        if (!AssetDatabase.Contains(data)) throw new InvalidOperationException("Failed to create TerrainData.");
                        var go = Terrain.CreateTerrainGameObject(data);
                        Undo.RegisterCreatedObjectUndo(go,Label(id));
                        go.name = r.name;
                        go.transform.position = origin;
                        t = go.GetComponent<Terrain>();
                        report.terrainId = Id(t);
                        report.warnings.Add("Undo removes the scene object but keeps the new TerrainData asset.");
                    }
                    t.Flush();
                    EditorUtility.SetDirty(data);
                    if (r.save || create) Save(data);
                    Undo.SetCurrentGroupName(Label(id));
                    Undo.CollapseUndoOperations(group);
                    lastTerrain = t;
                    report.transactionId = lastId = id;
                }
                report.stats = new { changes, asset = AssetDatabase.GetAssetPath(data), data.treeInstanceCount };
            }
            catch
            {
                if (group >= 0) Undo.RevertAllDownToGroup(group);
                if (asset != null && AssetDatabase.GetAssetPath(data) == asset) AssetDatabase.DeleteAsset(asset);
                throw;
            }
            finally
            {
                if (group >= 0) Undo.IncrementCurrentGroup();
                if ((r.preview || create) && data && !AssetDatabase.Contains(data)) Object.DestroyImmediate(data);
            }
        }

        static void Save(TerrainData data)
        {
            if (!AssetDatabase.Contains(data)) throw new InvalidOperationException("No TerrainData asset to save.");
            AssetDatabase.SaveAssetIfDirty(data);
        }

        static int Edit(Surface surface, Brush brush, Request r, Report report)
        {
            if (!(r.strength >= 0 && r.strength <= 1)) throw new ArgumentException("strength must be 0..1.");
            switch (r.op)
            {
                case "generate_multilevel": return ReliefGenerator.Apply(surface,brush,r,report);
                case "thermal_erosion": case "hydraulic_erosion": return Erosion.Apply(surface,brush,r,report);
                case "scatter_hierarchy": return HierarchicalScatter.Apply(surface,brush,r,report);
                case "add_prototypes":
                    if (r.region != null || r.masks != null) throw new ArgumentException("Prototypes apply to the entire terrain.");
                    return AddPrototypes(surface.Data,r);
                case "paint_texture": case "paint_by_height": case "paint_by_slope":
                case "paint_by_mask": case "paint_rules": case "clear_texture":
                    return TerrainPainter.Apply(surface,brush,r);
                case "thin_vegetation":
                    if (r.strength >= 1) throw new ArgumentException("Specify thinning strength below 1.");
                    goto case "remove_vegetation";
                case "remove_vegetation": case "replace_vegetation": case "scatter_grass":
                case "scatter_details": case "scatter_trees": case "resnap_trees":
                    return VegetationSystem.Apply(surface,brush,r,report);
                case "raise": case "lower": case "smooth": case "noise": case "erode":
                case "create_path": case "create_hill": case "create_valley": case "flatten":
                case "generate": case "import_heightmap":
                    return TerrainSculptor.Apply(surface,brush,r);
                default: throw new ArgumentException("Unknown edit operation: " + r.op);
            }
        }

        static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new ArgumentException("Missing " + typeof(T).Name + ": " + path);
            return asset;
        }

        static int AddPrototypes(TerrainData data, Request r)
        {
            if (r.layers?.Length > 0)
                data.terrainLayers = data.terrainLayers.Concat(r.layers.Select(Load<TerrainLayer>)).ToArray();
            if (r.trees?.Length > 0)
                data.treePrototypes = data.treePrototypes.Concat(r.trees.Select(path =>
                    new TreePrototype { prefab = Load<GameObject>(path) })).ToArray();
            if (r.details?.Length > 0)
                data.detailPrototypes = data.detailPrototypes.Concat(r.details.Select(path =>
                {
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    return tex ? new DetailPrototype { prototypeTexture = tex, renderMode = DetailRenderMode.GrassBillboard }
                        : new DetailPrototype { prototype = Load<GameObject>(path), usePrototypeMesh = true,
                            renderMode = DetailRenderMode.VertexLit, useInstancing = true };
                })).ToArray();
            return (r.layers?.Length ?? 0) + (r.trees?.Length ?? 0) + (r.details?.Length ?? 0);
        }
    }
}
