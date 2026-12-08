using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartEarth.Rendering;

/// <summary>
/// Descriptor set 1 of the earth's shaders: the picture of the worked ground, the list of blocks
/// to draw, the three pictures of the sky the earth is handed (see <see cref="SkyOverEarth"/>) and
/// the map of the shade of solid things, and the heights of the land the earth lies on. There is one
/// set per frame slot, because each slot has its own list of blocks.
/// </summary>
internal sealed unsafe class EarthResources : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly DescriptorSet[] _sets = new DescriptorSet[FrameLoop.SlotCount];

    public DescriptorSetLayout Layout { get; }

    /// <param name="shadeMap">The map of the shade of solid things (<see cref="SolidShadows.Map"/>).</param>
    /// <param name="landHeights">The land's heights (IEarthLand.Heights): what the earth lies on (include/earth_land.glsl).</param>
    public EarthResources(VulkanContext ctx, EarthMap map, EarthBlocks blocks, in SkyOverEarth sky, GpuImage shadeMap, GpuImage landHeights)
    {
        _ctx = ctx;
        var sampled = new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit);
        Layout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit),
            new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.VertexBit),
            sampled, sampled, sampled, sampled,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit));

        for (int slot = 0; slot < _sets.Length; slot++)
        {
            DescriptorSet set = Descriptors.Allocate(ctx, Layout);
            Descriptors.WriteSampledImage(ctx, set, 0, map.Image, ctx.Samplers.LinearRepeat);
            Descriptors.WriteStorageBuffer(ctx, set, 1, blocks.List(slot));
            Descriptors.WriteSampledImage(ctx, set, 5, shadeMap, ctx.Samplers.ShadowCompare);
            Descriptors.WriteSampledImage(ctx, set, 6, landHeights, ctx.Samplers.NearestClamp);
            _sets[slot] = set;
        }

        SetSky(in sky);
    }

    public DescriptorSet Set(int frameSlot) => _sets[frameSlot];

    /// <summary>Points the sets at the sky's images again after any of them was recreated. The device must be idle.</summary>
    public void SetSky(in SkyOverEarth sky)
    {
        foreach (DescriptorSet set in _sets)
        {
            Descriptors.WriteSampledImage(_ctx, set, 2, sky.Image, _ctx.Samplers.LinearClamp);
            Descriptors.WriteSampledImage(_ctx, set, 3, sky.SunOnGround, _ctx.Samplers.LinearClamp);
            Descriptors.WriteSampledImage(_ctx, set, 4, sky.SkyOnGround, _ctx.Samplers.LinearClamp);
        }
    }

    public void Dispose() => _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, Layout, null);
}
