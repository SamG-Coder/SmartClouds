using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartGrass.Rendering.Resources;

/// <summary>
/// Descriptor set 1, shared by every pass that draws the lawn: the lawn map, the noise texture,
/// the list of tiles to draw (see <c>Shaders/include/lawn.glsl</c> and <c>layer.glsl</c>) and the
/// picture of the ground that has been worked (<c>worked.glsl</c>).
/// There is one set per frame slot, because each slot has its own tile list.
/// </summary>
internal sealed class LawnResources : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly DescriptorSet[] _sets = new DescriptorSet[FrameLoop.SlotCount];

    public DescriptorSetLayout Layout { get; }

    /// <param name="workedGround">The picture of the ground that has been worked (see <see cref="Lawn.WorkedGround"/>).</param>
    /// <param name="far">The far tiles: their list for each frame slot, and the atlas of their pictures (include/far_tiles.glsl).</param>
    public LawnResources(VulkanContext ctx, GpuImage lawnMap, GpuImage noise, GrassField field, GpuImage workedGround, GpuImage landHeights, GpuImage landCovers, GpuImage swatches, FarTiles far)
    {
        _ctx = ctx;

        const ShaderStageFlags drawing = ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit;
        Layout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, drawing),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, drawing),
            new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.VertexBit),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, drawing),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, drawing),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, drawing),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, drawing),
            new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.FragmentBit),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit));

        for (int slot = 0; slot < _sets.Length; slot++)
        {
            DescriptorSet set = Descriptors.Allocate(ctx, Layout);
            Descriptors.WriteSampledImage(ctx, set, 0, lawnMap, ctx.Samplers.LinearRepeat);
            Descriptors.WriteSampledImage(ctx, set, 1, noise, ctx.Samplers.LinearRepeat);
            Descriptors.WriteStorageBuffer(ctx, set, 2, field.TileList(slot));
            Descriptors.WriteSampledImage(ctx, set, 3, workedGround, ctx.Samplers.LinearRepeat);
            Descriptors.WriteSampledImage(ctx, set, 4, landHeights, ctx.Samplers.NearestClamp);
            Descriptors.WriteSampledImage(ctx, set, 5, landCovers, ctx.Samplers.NearestClamp);
            Descriptors.WriteSampledImage(ctx, set, 6, swatches, ctx.Samplers.MipmappedRepeat);
            Descriptors.WriteStorageBuffer(ctx, set, 7, far.List(slot));
            Descriptors.WriteSampledImage(ctx, set, 8, far.Atlas, ctx.Samplers.LinearClamp);
            Descriptors.WriteSampledImage(ctx, set, 9, far.DepthAtlas, ctx.Samplers.NearestClamp);
            _sets[slot] = set;
        }
    }

    public DescriptorSet Set(int frameSlot) => _sets[frameSlot];

    public unsafe void Dispose()
    {
        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, Layout, null);
    }
}
