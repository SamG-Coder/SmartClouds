using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartGrass.Rendering.Resources;

/// <summary>
/// Descriptor set 3 of the shaders that light the lawn: the four pictures of the sky it is
/// handed (see <see cref="SkyOverLawn"/> and <c>Shaders/include/daylight.glsl</c>).
/// </summary>
internal sealed unsafe class SkyInputs : IDisposable
{
    private readonly VulkanContext _ctx;

    public DescriptorSetLayout Layout { get; }
    public DescriptorSet Set { get; }

    public SkyInputs(VulkanContext ctx, in SkyOverLawn sky)
    {
        _ctx = ctx;

        var sampled = new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit);
        Layout = Descriptors.CreateLayout(ctx, sampled, sampled, sampled, sampled);
        Set = Descriptors.Allocate(ctx, Layout);
        Update(in sky);
    }

    /// <summary>Points the set at the sky's images again after any of them was recreated. The device must be idle.</summary>
    public void Update(in SkyOverLawn sky)
    {
        Descriptors.WriteSampledImage(_ctx, Set, 0, sky.Image, _ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(_ctx, Set, 1, sky.SunOnGround, _ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(_ctx, Set, 2, sky.SkyOnGround, _ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(_ctx, Set, 3, sky.ClearSky, _ctx.Samplers.LinearRepeatUClampV);
    }

    public void Dispose() => _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, Layout, null);
}
