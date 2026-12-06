using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartClouds.Graphics.Vulkan;

namespace SmartClouds.Rendering.Resources;

/// <summary>
/// The clouds as the ray-tracing hardware sees them: boxes around the cloudy parts of the sky.
/// <para>
/// Every frame a compute shader (<c>Shaders/cloud_boxes.comp</c>) writes one box per cell of a grid
/// laid over the weather map, and the boxes are rebuilt into an acceleration structure. The
/// weather map repeats, so the structure holds one copy of the grid (the bottom level) placed many
/// times side by side (the top level) to cover the sky out to the horizon.
/// </para>
/// <para>
/// The path tracer traces rays through it to learn where along a ray there can be cloud at all;
/// see <c>Shaders/include/cloud_boxes.glsl</c>. Requires <see cref="VulkanContext.SupportsRayQuery"/>.
/// </para>
/// </summary>
internal sealed unsafe class CloudBoxScene : IDisposable
{
    private const uint GridSize = 256; // must match GRID in cloud_boxes.comp
    private const uint GroupSize = 8;  // must match local_size in cloud_boxes.comp
    private const uint BoxCount = GridSize * GridSize;

    /// <summary>
    /// Copies of the weather tile placed in each direction around the central one. Rays start in
    /// the central tile (the shader wraps them into it), so this is how far they can see.
    /// </summary>
    private const int TileRadius = 4;
    private const uint InstanceCount = (2 * TileRadius + 1) * (2 * TileRadius + 1);

    private readonly VulkanContext _ctx;
    private readonly GpuBuffer _instances;
    private readonly AccelerationStructure _bottomLevel;
    private readonly DescriptorSetLayout _setLayout;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;
    private readonly DescriptorSet _set;

    /// <summary>The boxes, <see cref="AccelerationStructure.BoxStride"/> bytes each. Shaders read a box's bounds from here.</summary>
    public GpuBuffer Boxes { get; }

    /// <summary>The structure to trace rays through.</summary>
    public AccelerationStructure TopLevel { get; }

    /// <param name="frameLayout">Layout of descriptor set 0 (per-frame uniforms).</param>
    public CloudBoxScene(VulkanContext ctx, DescriptorSetLayout frameLayout, GpuImage weatherMap)
    {
        _ctx = ctx;

        Boxes = new GpuBuffer(
            ctx, BoxCount * AccelerationStructure.BoxStride,
            BufferUsageFlags.StorageBufferBit
            | BufferUsageFlags.AccelerationStructureBuildInputReadOnlyBitKhr
            | BufferUsageFlags.ShaderDeviceAddressBit,
            BufferMemory.GpuOnly);
        _bottomLevel = AccelerationStructure.ForBoxes(ctx, Boxes, BoxCount);

        _instances = CreateInstances(ctx, _bottomLevel.DeviceAddress);
        TopLevel = AccelerationStructure.ForInstances(ctx, _instances, InstanceCount);

        _setLayout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.ComputeBit));
        _layout = PipelineFactory.CreateLayout(ctx, frameLayout, _setLayout);
        _pipeline = PipelineFactory.CreateCompute(ctx, _layout, ShaderLibrary.Load("cloud_boxes.comp.spv"));

        _set = Descriptors.Allocate(ctx, _setLayout);
        Descriptors.WriteSampledImage(ctx, _set, 0, weatherMap, ctx.Samplers.LinearRepeat);
        Descriptors.WriteStorageBuffer(ctx, _set, 1, Boxes);
    }

    /// <summary>
    /// Records this frame's boxes and the rebuild of both levels. The weather map must already have
    /// been drawn for the frame. Afterwards fragment shaders may trace rays through <see cref="TopLevel"/>.
    /// </summary>
    public void Record(CommandBuffer cmd, DescriptorSet frameSet)
    {
        Vk vk = _ctx.Vk;
        DescriptorSet* sets = stackalloc DescriptorSet[] { frameSet, _set };

        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _layout, 0, 2, sets, 0, (uint*)null);
        vk.CmdDispatch(cmd, GridSize / GroupSize, GridSize / GroupSize, 1);

        PipelineBarrier.ComputeOutputToBuildAndShading(vk, cmd);
        _bottomLevel.RecordBuild(cmd);

        // The top level only stores where the copies are, but it must be rebuilt whenever what they point at changes.
        PipelineBarrier.BuildToBuild(vk, cmd);
        TopLevel.RecordBuild(cmd);

        PipelineBarrier.BuildToShading(vk, cmd);
    }

    /// <summary>
    /// One instance per copy of the weather tile. Boxes are in units of the tile, so copies sit at
    /// whole-number offsets and never need updating.
    /// </summary>
    private static GpuBuffer CreateInstances(VulkanContext ctx, ulong bottomLevelAddress)
    {
        var instances = new GpuBuffer(
            ctx, InstanceCount * (ulong)sizeof(AccelerationStructureInstance),
            BufferUsageFlags.AccelerationStructureBuildInputReadOnlyBitKhr | BufferUsageFlags.ShaderDeviceAddressBit);

        Span<AccelerationStructureInstance> data = MemoryMarshal.Cast<byte, AccelerationStructureInstance>(instances.Bytes);
        int index = 0;
        for (int z = -TileRadius; z <= TileRadius; z++)
        {
            for (int x = -TileRadius; x <= TileRadius; x++)
            {
                data[index++] = AccelerationStructureInstance.Translated(bottomLevelAddress, x, 0f, z);
            }
        }

        return instances;
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _setLayout, null);
        TopLevel.Dispose();
        _bottomLevel.Dispose();
        _instances.Dispose();
        Boxes.Dispose();
    }
}
