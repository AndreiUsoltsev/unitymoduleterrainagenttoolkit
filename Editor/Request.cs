using System;
using UnityEngine;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
[assembly: InternalsVisibleTo("TerrainAgentToolkit.Tests")]

namespace InteractiveSoftware.TerrainAgentToolkit
{
    // JSON input uses world XZ points. Missing regions deliberately mean the entire tile.
    #pragma warning disable CS0649
    internal class Region
    {
        public string shape = "circle";
        public float x, z, radius = 10, radiusZ, softness = .35f;
        public float[][] points;
    }

    internal class Mask
    {
        public string type, combine = "multiply", image, objectName;
        public Region region;
        public float min = float.MinValue, max = float.MaxValue, fade, strength = 1, scale = 25;
        public int layer, seed, prototype = -1;
        public string kind;
        public float sunAzimuth = 135, sunElevation = 40;
        public bool invert;
    }

    internal class Rule
    {
        public int layer;
        public float strength = 1;
        public Mask[] masks;
    }

    internal sealed class NoiseBand
    {
        public string mode = "fbm", blend = "add";
        public int octaves = 5, seed;
        public float scale = 100, amplitude = 10, bias, persistence = .5f, lacunarity = 2;
        public float warp, warpScale = 150;
        public Mask[] masks;
        public Region region;
    }

    internal sealed class Stratum
    {
        public string kind, habitat;
        public int prototype, count = 100, density = 3, seed;
        public float spacing = 4, minSize = .8f, maxSize = 1.2f, clearance = 1, groupScale, strength = 1;
        public Mask[] masks;
    }

    internal sealed class Request : Rule
    {
        public string target, op, name = "Terrain", transactionId, image, kind, previewMap = "heightmap";
        public bool preview, allowShared, island, cluster, overlay, save;
        public int resolution = 513, detailResolution = 512, pixels = 1024, seed = 42;
        public float x, y, z, width = 512, length = 512, height = 100;
        public Region region;
        public Request[] operations;
        public NoiseBand[] bands;
        public Stratum[] strata;
        public float baseHeight, talus = 32, rate = .32f;
        public int iterations = 8, droplets = 12000, lifetime = 45;
        public float inertia = .28f, evaporation = .045f, capacity = 4, deposition = .3f;
        public string channel = "moisture";
        public float transition = .2f, sharpness = 4, groupScale;
        public bool triplanar = true, heightBlend = true;
        public Rule[] rules;
        public string[] layers, trees, details;
        public float? water, min, max;
        public float amount = 5, level, scale = 40, fade, maxSlope = 15, eye = 1.7f, yaw, pitch;
        public int count = 100, prototype, replacement = -1, density = 4;
        public float spacing = 4, minSize = .8f, maxSize = 1.2f;
    }
    #pragma warning restore CS0649

    internal sealed class Report
    {
        public string status = "ok", terrainId, transactionId, error;
        public object area, stats, projection;
        public readonly List<object> stages = new();
        public readonly List<string> warnings = new();
        public readonly List<string> images = new();
    }
}
