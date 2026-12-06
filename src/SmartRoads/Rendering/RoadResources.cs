using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartRoads.Rendering;

/// <summary>
/// Descriptor set 1 of the road's fragment shader: the texture that gives the road its grain
/// (detail finer than a chip), the map of the shade of solid things, and the three pictures of the sky the road is handed (see
/// <see cref="SkyOverRoad"/>, <c>Shaders/include/road_noise.glsl</c> and <c>road_light.glsl</c>).
/// </summary>
internal sealed unsafe class RoadResources : IDisposable
{
    private const uint GrainSize = 1024;

    private readonly VulkanContext _ctx;
    private readonly GpuImage _grain;

    public DescriptorSetLayout Layout { get; }
    public DescriptorSet Set { get; }

    /// <param name="shadeMap">The map of the shade of solid things (<see cref="SolidShadows.Map"/>).</param>
    public RoadResources(VulkanContext ctx, in SkyOverRoad sky, GpuImage shadeMap)
    {
        _ctx = ctx;
        _grain = GeneratedImage.Create(
            ctx, RoadShaders.Load("road_noise.comp.spv"), new Extent3D(GrainSize, GrainSize, 1), groupSize: 8);

        var sampled = new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit);
        Layout = Descriptors.CreateLayout(ctx, sampled, sampled, sampled, sampled, sampled);
        Set = Descriptors.Allocate(ctx, Layout);
        Descriptors.WriteSampledImage(ctx, Set, 0, _grain, ctx.Samplers.LinearRepeat);
        Descriptors.WriteSampledImage(ctx, Set, 4, shadeMap, ctx.Samplers.ShadowCompare);
        SetSky(in sky);
    }

    /// <summary>Points the set at the sky's images again after any of them was recreated. The device must be idle.</summary>
    public void SetSky(in SkyOverRoad sky)
    {
        Descriptors.WriteSampledImage(_ctx, Set, 1, sky.Image, _ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(_ctx, Set, 2, sky.SunOnGround, _ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(_ctx, Set, 3, sky.SkyOnGround, _ctx.Samplers.LinearClamp);
    }

    public void Dispose()
    {
        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, Layout, null);
        _grain.Dispose();
    }
}
