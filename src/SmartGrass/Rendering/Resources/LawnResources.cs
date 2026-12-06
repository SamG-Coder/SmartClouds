using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartGrass.Rendering.Resources;

/// <summary>
/// Descriptor set 1, shared by every pass that draws the lawn: the lawn map, the noise texture and
/// the list of tiles to draw (see <c>Shaders/include/lawn.glsl</c> and <c>layer.glsl</c>).
/// There is one set per frame slot, because each slot has its own tile list.
/// </summary>
internal sealed class LawnResources : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly DescriptorSet[] _sets = new DescriptorSet[FrameLoop.SlotCount];

    public DescriptorSetLayout Layout { get; }

    public LawnResources(VulkanContext ctx, GpuImage lawnMap, GpuImage noise, GrassField field)
    {
        _ctx = ctx;

        const ShaderStageFlags drawing = ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit;
        Layout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, drawing),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, drawing),
            new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.VertexBit));

        for (int slot = 0; slot < _sets.Length; slot++)
        {
            DescriptorSet set = Descriptors.Allocate(ctx, Layout);
            Descriptors.WriteSampledImage(ctx, set, 0, lawnMap, ctx.Samplers.LinearRepeat);
            Descriptors.WriteSampledImage(ctx, set, 1, noise, ctx.Samplers.LinearRepeat);
            Descriptors.WriteStorageBuffer(ctx, set, 2, field.TileList(slot));
            _sets[slot] = set;
        }
    }

    public DescriptorSet Set(int frameSlot) => _sets[frameSlot];

    public unsafe void Dispose()
    {
        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, Layout, null);
    }
}
