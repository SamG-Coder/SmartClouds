using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartClouds.Rendering.Resources;

/// <summary>
/// The tiling noise textures every cloud is carved from. They are generated once at start-up by
/// compute shaders (a fraction of a second) and only sampled afterwards.
/// </summary>
internal sealed class NoiseTextures : IDisposable
{
    /// <summary>256³. R = Perlin-Worley (overall cloud shape), GBA = Worley at rising frequencies (billows).</summary>
    public GpuImage Shape { get; }

    /// <summary>128³. R = Perlin turbulence, GB = Worley cells; folds the smooth shapes into ragged, lumpy ones.</summary>
    public GpuImage Detail { get; }

    /// <summary>512². Assorted 2D noise for the weather map and the high cloud layer (see noise_planar.comp).</summary>
    public GpuImage Planar { get; }

    public NoiseTextures(VulkanContext ctx)
    {
        Shape = GeneratedImage.Create(ctx, CloudShaders.Load("noise_shape.comp.spv"), new Extent3D(256, 256, 256), groupSize: 4);
        Detail = GeneratedImage.Create(ctx, CloudShaders.Load("noise_detail.comp.spv"), new Extent3D(128, 128, 128), groupSize: 4);
        Planar = GeneratedImage.Create(ctx, CloudShaders.Load("noise_planar.comp.spv"), new Extent3D(512, 512, 1), groupSize: 8);
    }

    public void Dispose()
    {
        Shape.Dispose();
        Detail.Dispose();
        Planar.Dispose();
    }
}
