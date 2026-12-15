using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Pipeline.Commands;

namespace InteractiveSoftware.TerrainAgentToolkit
{
    internal static class TerrainCommandRegistry
    {
        const string Config = "JSON request. Use target from terrain list. See SKILL.md for region, masks and preview.";

        [CliCommand("terrain", "generate_multilevel", "Compose world-space fBm and warped ridges in ordered elevation bands.", Effect = CommandEffect.Destructive)]
        static ExitCode GenerateMultilevel(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "generate_multilevel", config);

        [CliCommand("terrain", "thermal_erosion", "Relax slopes beyond a talus angle, conserving material.", Effect = CommandEffect.Destructive)]
        static ExitCode ThermalErosion(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "thermal_erosion", config);

        [CliCommand("terrain", "hydraulic_erosion", "Trace seeded water droplets and transport sediment.", Effect = CommandEffect.Destructive)]
        static ExitCode HydraulicErosion(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "hydraulic_erosion", config);

        [CliCommand("terrain", "capture_geology", "Map drainage, exposure and habitat suitability.", Effect = CommandEffect.Additive)]
        static ExitCode CaptureGeology(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "capture_geology", config);

        [CliCommand("terrain", "set_material", "Assign a URP terrain material with microheight blending and triplanar mapping.", Effect = CommandEffect.Destructive)]
        static ExitCode SetMaterial(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "set_material", config);

        [CliCommand("terrain", "scatter_hierarchy", "Place vegetation strata in order with proximity and habitat constraints.", Effect = CommandEffect.Destructive)]
        static ExitCode ScatterHierarchy(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "scatter_hierarchy", config);

        static ExitCode Run(CommandContext cmd, string op, string config)
        {
            var result = new Report();
            try
            {
                var json = JObject.Parse(config, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                foreach (var token in json.Descendants())
                {
                    if (token.Type == JTokenType.Float && !float.IsFinite(token.Value<float>()))
                        throw new ArgumentException("Coordinates and parameters must be finite.");
                }
                var request = json.ToObject<Request>(JsonSerializer.Create(new JsonSerializerSettings
                {
                    MissingMemberHandling = MissingMemberHandling.Error,
                    MaxDepth = 24
                })) ?? throw new ArgumentException("Expected a JSON object.");
                request.op = op;
                TerrainTransaction.Execute(request, result);
            }
            catch (Exception ex)
            {
                result.status = "error";
                result.error = ex.Message;
                cmd.Log.Error(ex.Message);
                cmd.Result.Write(result);
                return ex is ArgumentException or JsonException ? ExitCode.InvalidUsage : ExitCode.Failed;
            }
            cmd.Result.Write(result);
            return ExitCode.Success;
        }

        [CliCommand("terrain", "list", "List terrains in loaded scenes.", Effect = CommandEffect.ReadOnly)]
        static ExitCode List(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "list", config);

        [CliCommand("terrain", "info", "Read terrain size and resolutions.", Effect = CommandEffect.ReadOnly)]
        static ExitCode Info(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "info", config);

        [CliCommand("terrain", "analyze", "Summarize heights, slopes, water and vegetation.", Effect = CommandEffect.ReadOnly)]
        static ExitCode Analyze(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "analyze", config);

        [CliCommand("terrain", "sample", "Sample world x,z.", Effect = CommandEffect.ReadOnly)]
        static ExitCode Sample(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "sample", config);

        [CliCommand("terrain", "analyze_region", "Summarize one brush region.", Effect = CommandEffect.ReadOnly)]
        static ExitCode AnalyzeRegion(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "analyze_region", config);

        [CliCommand("terrain", "get_prototypes", "List indexed layers, trees and details.", Effect = CommandEffect.ReadOnly)]
        static ExitCode GetPrototypes(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "get_prototypes", config);

        [CliCommand("terrain", "validate", "Check prototypes and splat weights.", Effect = CommandEffect.ReadOnly)]
        static ExitCode Validate(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "validate", config);

        [CliCommand("terrain", "create", "Create a terrain and a unique TerrainData asset.", Effect = CommandEffect.Additive)]
        static ExitCode Create(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "create", config);

        [CliCommand("terrain", "capture_top", "Render from above.", Effect = CommandEffect.Additive)]
        static ExitCode CaptureTop(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "capture_top", config);

        [CliCommand("terrain", "capture_perspective", "Render an oblique view.", Effect = CommandEffect.Additive)]
        static ExitCode CapturePerspective(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "capture_perspective", config);

        [CliCommand("terrain", "capture_ground", "Render from player height.", Effect = CommandEffect.Additive)]
        static ExitCode CaptureGround(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "capture_ground", config);

        [CliCommand("terrain", "capture_heightmap", "Export normalized elevations.", Effect = CommandEffect.Additive)]
        static ExitCode CaptureHeightmap(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "capture_heightmap", config);

        [CliCommand("terrain", "capture_slopemap", "Export slope colors.", Effect = CommandEffect.Additive)]
        static ExitCode CaptureSlopemap(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "capture_slopemap", config);

        [CliCommand("terrain", "capture_vegetation", "Export vegetation occupancy.", Effect = CommandEffect.Additive)]
        static ExitCode CaptureVegetation(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "capture_vegetation", config);

        [CliCommand("terrain", "capture_textures", "Export layer weights in false color.", Effect = CommandEffect.Additive)]
        static ExitCode CaptureTextures(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "capture_textures", config);

        [CliCommand("terrain", "capture_region", "Render a region from above.", Effect = CommandEffect.Additive)]
        static ExitCode CaptureRegion(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "capture_region", config);

        [CliCommand("terrain", "capture_mask", "Export evaluated masks.", Effect = CommandEffect.Additive)]
        static ExitCode CaptureMask(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "capture_mask", config);

        [CliCommand("terrain", "raise", "Raise by amount in meters.", Effect = CommandEffect.Destructive)]
        static ExitCode Raise(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "raise", config);

        [CliCommand("terrain", "lower", "Lower by amount in meters.", Effect = CommandEffect.Destructive)]
        static ExitCode Lower(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "lower", config);

        [CliCommand("terrain", "flatten", "Blend towards world level.", Effect = CommandEffect.Destructive)]
        static ExitCode Flatten(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "flatten", config);

        [CliCommand("terrain", "smooth", "Smooth heights.", Effect = CommandEffect.Destructive)]
        static ExitCode Smooth(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "smooth", config);

        [CliCommand("terrain", "noise", "Add seeded noise.", Effect = CommandEffect.Destructive)]
        static ExitCode Noise(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "noise", config);

        [CliCommand("terrain", "erode", "Apply thermal erosion.", Effect = CommandEffect.Destructive)]
        static ExitCode Erode(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "erode", config);

        [CliCommand("terrain", "create_hill", "Raise with brush falloff.", Effect = CommandEffect.Destructive)]
        static ExitCode CreateHill(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "create_hill", config);

        [CliCommand("terrain", "create_valley", "Lower with brush falloff.", Effect = CommandEffect.Destructive)]
        static ExitCode CreateValley(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "create_valley", config);

        [CliCommand("terrain", "create_path", "Smooth along a spline.", Effect = CommandEffect.Destructive)]
        static ExitCode CreatePath(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "create_path", config);

        [CliCommand("terrain", "import_heightmap", "Load a grayscale image.", Effect = CommandEffect.Destructive)]
        static ExitCode ImportHeightmap(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "import_heightmap", config);

        [CliCommand("terrain", "generate", "Generate seeded fractal terrain.", Effect = CommandEffect.Destructive)]
        static ExitCode Generate(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "generate", config);

        [CliCommand("terrain", "paint_texture", "Blend towards layer.", Effect = CommandEffect.Destructive)]
        static ExitCode PaintTexture(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "paint_texture", config);

        [CliCommand("terrain", "paint_by_height", "Blend within height range.", Effect = CommandEffect.Destructive)]
        static ExitCode PaintByHeight(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "paint_by_height", config);

        [CliCommand("terrain", "paint_by_slope", "Blend within slope range.", Effect = CommandEffect.Destructive)]
        static ExitCode PaintBySlope(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "paint_by_slope", config);

        [CliCommand("terrain", "paint_by_mask", "Blend by masks.", Effect = CommandEffect.Destructive)]
        static ExitCode PaintByMask(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "paint_by_mask", config);

        [CliCommand("terrain", "paint_rules", "Apply ordered layer rules.", Effect = CommandEffect.Destructive)]
        static ExitCode PaintRules(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "paint_rules", config);

        [CliCommand("terrain", "clear_texture", "Redistribute one layer.", Effect = CommandEffect.Destructive)]
        static ExitCode ClearTexture(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "clear_texture", config);

        [CliCommand("terrain", "scatter_trees", "Scatter spaced trees.", Effect = CommandEffect.Destructive)]
        static ExitCode ScatterTrees(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "scatter_trees", config);

        [CliCommand("terrain", "scatter_grass", "Add grass density.", Effect = CommandEffect.Destructive)]
        static ExitCode ScatterGrass(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "scatter_grass", config);

        [CliCommand("terrain", "scatter_details", "Add detail density.", Effect = CommandEffect.Destructive)]
        static ExitCode ScatterDetails(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "scatter_details", config);

        [CliCommand("terrain", "thin_vegetation", "Reduce vegetation by strength.", Effect = CommandEffect.Destructive)]
        static ExitCode ThinVegetation(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "thin_vegetation", config);

        [CliCommand("terrain", "remove_vegetation", "Remove vegetation.", Effect = CommandEffect.Destructive)]
        static ExitCode RemoveVegetation(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "remove_vegetation", config);

        [CliCommand("terrain", "replace_vegetation", "Swap prototype indices.", Effect = CommandEffect.Destructive)]
        static ExitCode ReplaceVegetation(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "replace_vegetation", config);

        [CliCommand("terrain", "resnap_trees", "Align trees to ground.", Effect = CommandEffect.Destructive)]
        static ExitCode ResnapTrees(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "resnap_trees", config);

        [CliCommand("terrain", "add_prototypes", "Append layers, tree prefabs and detail assets.", Effect = CommandEffect.Destructive)]
        static ExitCode AddPrototypes(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "add_prototypes", config);

        [CliCommand("terrain", "batch", "Apply operations in one undo group.", Effect = CommandEffect.Destructive)]
        static ExitCode Batch(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "batch", config);

        [CliCommand("terrain", "undo", "Undo the latest named terrain edit.", Effect = CommandEffect.Destructive)]
        static ExitCode Undo(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "undo", config);

        [CliCommand("terrain", "save", "Save TerrainData only.", Effect = CommandEffect.Destructive)]
        static ExitCode Save(CommandContext cmd, [CliArg("config", Config)] string config = "{}") =>
            Run(cmd, "save", config);
    }
}
