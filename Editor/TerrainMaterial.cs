using System;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using System.Linq;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal static class TerrainMaterial
    {
        internal const string ShaderName = "Interactive Software/Terrain Geology";

        public static void Apply(Terrain terrain, Request r, Report report, string label)
        {
            if (r.region != null || r.masks != null) throw new ArgumentException("The material applies to the whole Terrain.");
            if (!GraphicsSettings.currentRenderPipeline ||
                GraphicsSettings.currentRenderPipeline.GetType().Name != "UniversalRenderPipelineAsset")
                throw new InvalidOperationException("The geology material requires URP.");
            var d = terrain.terrainData;
            var layers = d.terrainLayers;
            if (layers.Length is < 1 or > 4 || layers.Any(l => !l || !l.diffuseTexture))
                throw new ArgumentException("Use one to four Terrain Layers with diffuse textures.");
            if (r.transition < .001f || r.transition > 1 || r.sharpness < 1 || r.sharpness > 16)
                throw new ArgumentException("Expected transition 0.001..1 and sharpness 1..16.");
            var shader = Shader.Find(ShaderName);
            if (!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Terrain Geology shader unavailable. Check shader compilation.");
            if (r.heightBlend && layers.Any(l => !l.maskMapTexture))
                report.warnings.Add("Missing mask maps use neutral microheight 0.5. Supply linear mask maps with height in blue.");
            var material = new Material(shader);
            string path = null;
            int group = -1;
            try
            {
                material.SetFloat("_Triplanar",r.triplanar ? 1 : 0);
                material.SetFloat("_MicroHeight",r.heightBlend ? 1 : 0);
                material.SetFloat("_Sharpness",r.sharpness);
                material.SetFloat("_Transition",r.transition);
                material.SetVector("_TerrainSize",d.size);
                if (r.preview)
                {
                    report.status = "preview";
                    report.warnings.Add("Material preview validates settings only. Capture the applied material with capture_ground.");
                }
                else
                {
                    path = AssetDatabase.GenerateUniqueAssetPath("Assets/TerrainGeology.mat");
                    AssetDatabase.CreateAsset(material,path);
                    if (!AssetDatabase.Contains(material)) throw new InvalidOperationException("Material was not created.");
                    Undo.IncrementCurrentGroup();
                    group = Undo.GetCurrentGroup();
                    Undo.RegisterCompleteObjectUndo(terrain,label);
                    terrain.materialTemplate = material;
                    terrain.basemapDistance = Mathf.Max(terrain.basemapDistance,d.size.magnitude*2);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(terrain);
                    terrain.Flush();
                    Undo.SetCurrentGroupName(label);
                    Undo.CollapseUndoOperations(group);
                    report.warnings.Add("Save the scene to retain the material. Undo restores the previous assignment and keeps the .mat.");
                }
                report.stats = new { shader = ShaderName, material = path, r.triplanar, r.heightBlend, r.transition, r.sharpness };
            }
            catch
            {
                if (group >= 0) Undo.RevertAllDownToGroup(group);
                if (path != null && AssetDatabase.GetAssetPath(material) == path) AssetDatabase.DeleteAsset(path);
                throw;
            }
            finally
            {
                if (group >= 0) Undo.IncrementCurrentGroup();
                if (material && !AssetDatabase.Contains(material)) UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }
}
