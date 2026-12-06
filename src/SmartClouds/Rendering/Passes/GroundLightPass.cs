using System.Numerics;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartClouds.Rendering.Resources;

namespace SmartClouds.Rendering.Passes;

/// <summary>
/// Compute pass that works out, for a square of ground around the camera, how much sunlight and
/// skylight arrives through the clouds (see <c>Shaders/ground_light.comp</c>). Whatever is drawn
/// on the ground is lit from these two maps, which is how cloud shadows cross it.
/// </summary>
internal sealed unsafe class GroundLightPass : IDisposable
{
    /// <summary>Length in metres of the side of the square of ground the maps cover.</summary>
    public const float AreaSize = 12000f;

    private const uint Size = 512;
    private const uint GroupSize = 8; // must match local_size in ground_light.comp

    private readonly VulkanContext _ctx;
    private readonly CloudResources _resources;
    private readonly DescriptorSetLayout _setLayout;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;
    private readonly DescriptorSet _set;

    /// <summary>Sunlight arriving on the ground. Ready for sampling once <see cref="Record"/> has been recorded for the frame.</summary>
    public GpuImage Sun { get; }

    /// <summary>Skylight arriving on the ground. Ready when <see cref="Sun"/> is.</summary>
    public GpuImage Sky { get; }

    public GroundLightPass(VulkanContext ctx, DescriptorSetLayout frameLayout, CloudResources resources)
    {
        _ctx = ctx;
        _resources = resources;

        const ImageUsageFlags usage = ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit;
        Sun = new GpuImage(ctx, new Extent3D(Size, Size, 1), Format.R16G16B16A16Sfloat, usage);
        Sky = new GpuImage(ctx, new Extent3D(Size, Size, 1), Format.R16G16B16A16Sfloat, usage);

        _setLayout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit));
        _layout = PipelineFactory.CreateLayout(ctx, frameLayout, resources.Layout, _setLayout);
        _pipeline = PipelineFactory.CreateCompute(ctx, _layout, CloudShaders.Load("ground_light.comp.spv"));

        _set = Descriptors.Allocate(ctx, _setLayout);
        Descriptors.WriteStorageImage(ctx, _set, 0, Sun);
        Descriptors.WriteStorageImage(ctx, _set, 1, Sky);
    }

    /// <summary>
    /// Where to centre the maps for a camera: under it, moved to the nearest texel so that the maps
    /// slide by whole texels and the shadows in them do not shimmer as the camera moves.
    /// </summary>
    public static Vector2 CentreFor(Vector3 cameraPosition)
    {
        const float texel = AreaSize / Size;
        return new Vector2(MathF.Round(cameraPosition.X / texel), MathF.Round(cameraPosition.Z / texel)) * texel;
    }

    public void Record(CommandBuffer cmd, DescriptorSet frameSet)
    {
        Vk vk = _ctx.Vk;
        DescriptorSet* sets = stackalloc DescriptorSet[] { frameSet, _resources.Set, _set };

        Sun.Transition(cmd, ImageLayout.General);
        Sky.Transition(cmd, ImageLayout.General);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _layout, 0, 3, sets, 0, (uint*)null);
        vk.CmdDispatch(cmd, Size / GroupSize, Size / GroupSize, 1);
        Sun.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        Sky.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _setLayout, null);
        Sun.Dispose();
        Sky.Dispose();
    }
}
