using Silk.NET.Vulkan;
using SmartClouds.Graphics.Vulkan;

namespace SmartClouds.Rendering.Resources;

/// <summary>
/// The tiling noise textures every cloud is carved from. They are generated once at start-up by
/// compute shaders (a fraction of a second) and only sampled afterwards.
/// </summary>
internal sealed unsafe class NoiseTextures : IDisposable
{
    /// <summary>256³. R = Perlin-Worley (overall cloud shape), GBA = Worley at rising frequencies (billows).</summary>
    public GpuImage Shape { get; }

    /// <summary>128³. R = Perlin turbulence, GB = Worley cells; folds the smooth shapes into ragged, lumpy ones.</summary>
    public GpuImage Detail { get; }

    /// <summary>512². Assorted 2D noise for the weather map and the high cloud layer (see noise_planar.comp).</summary>
    public GpuImage Planar { get; }

    public NoiseTextures(VulkanContext ctx)
    {
        Shape = Generate(ctx, "noise_shape.comp.spv", new Extent3D(256, 256, 256), groupSize: 4);
        Detail = Generate(ctx, "noise_detail.comp.spv", new Extent3D(128, 128, 128), groupSize: 4);
        Planar = Generate(ctx, "noise_planar.comp.spv", new Extent3D(512, 512, 1), groupSize: 8);
    }

    /// <summary>Runs one compute shader over a new image. <paramref name="groupSize"/> must match the shader's local size.</summary>
    private static GpuImage Generate(VulkanContext ctx, string shader, Extent3D extent, uint groupSize)
    {
        Vk vk = ctx.Vk;
        var image = new GpuImage(ctx, extent, Format.R8G8B8A8Unorm, ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit);

        DescriptorSetLayout setLayout = Descriptors.CreateLayout(
            ctx, new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit));
        PipelineLayout layout = PipelineFactory.CreateLayout(ctx, setLayout);
        Pipeline pipeline = PipelineFactory.CreateCompute(ctx, layout, ShaderLibrary.Load(shader));
        DescriptorSet set = Descriptors.Allocate(ctx, setLayout);
        Descriptors.WriteStorageImage(ctx, set, 0, image);

        CommandBuffer cmd = ctx.BeginImmediate();
        image.Transition(cmd, ImageLayout.General);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, layout, 0, 1, &set, 0, (uint*)null);
        vk.CmdDispatch(cmd, extent.Width / groupSize, extent.Height / groupSize, Math.Max(extent.Depth / groupSize, 1));
        image.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        ctx.SubmitImmediate(cmd);

        Descriptors.Free(ctx, set);
        vk.DestroyPipeline(ctx.Device, pipeline, null);
        vk.DestroyPipelineLayout(ctx.Device, layout, null);
        vk.DestroyDescriptorSetLayout(ctx.Device, setLayout, null);
        return image;
    }

    public void Dispose()
    {
        Shape.Dispose();
        Detail.Dispose();
        Planar.Dispose();
    }
}
