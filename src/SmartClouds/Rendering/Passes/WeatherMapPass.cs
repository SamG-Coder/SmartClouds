using Silk.NET.Vulkan;
using SmartClouds.Graphics.Vulkan;
using SmartClouds.Rendering.Resources;

namespace SmartClouds.Rendering.Passes;

/// <summary>
/// Compute pass that redraws the weather map every frame: a top-down texture saying where clouds
/// are and what kind (see <c>Shaders/weather.comp</c> for the channels). The cloud shader reads it
/// instead of evaluating the weather at every ray-march step.
/// </summary>
internal sealed unsafe class WeatherMapPass : IDisposable
{
    private const uint Size = 1024;
    private const uint GroupSize = 8; // must match local_size in weather.comp

    private readonly VulkanContext _ctx;
    private readonly DescriptorSetLayout _setLayout;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;
    private readonly DescriptorSet _set;

    /// <summary>The weather map. Ready for sampling once <see cref="Record"/> has been recorded for the frame.</summary>
    public GpuImage Map { get; }

    public WeatherMapPass(VulkanContext ctx, DescriptorSetLayout frameLayout, NoiseTextures noise)
    {
        _ctx = ctx;
        Map = new GpuImage(
            ctx, new Extent3D(Size, Size, 1), Format.R16G16B16A16Sfloat,
            ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit);

        _setLayout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit));
        _layout = PipelineFactory.CreateLayout(ctx, frameLayout, _setLayout);
        _pipeline = PipelineFactory.CreateCompute(ctx, _layout, ShaderLibrary.Load("weather.comp.spv"));

        _set = Descriptors.Allocate(ctx, _setLayout);
        Descriptors.WriteSampledImage(ctx, _set, 0, noise.Planar, ctx.Samplers.LinearRepeat);
        Descriptors.WriteStorageImage(ctx, _set, 1, Map);
    }

    public void Record(CommandBuffer cmd, DescriptorSet frameSet)
    {
        Vk vk = _ctx.Vk;
        DescriptorSet* sets = stackalloc DescriptorSet[] { frameSet, _set };

        Map.Transition(cmd, ImageLayout.General);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _layout, 0, 2, sets, 0, (uint*)null);
        vk.CmdDispatch(cmd, Size / GroupSize, Size / GroupSize, 1);
        Map.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _setLayout, null);
        Map.Dispose();
    }
}
