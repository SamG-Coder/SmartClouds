using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartClouds.Rendering.Resources;

/// <summary>
/// Descriptor set 1 of every cloud shader: the textures they all read. The binding order mirrors
/// <c>Shaders/include/cloud_resources.glsl</c>.
/// </summary>
internal sealed unsafe class CloudResources : IDisposable
{
    private readonly VulkanContext _ctx;

    public DescriptorSetLayout Layout { get; }
    public DescriptorSet Set { get; }

    public CloudResources(VulkanContext ctx, NoiseTextures noise, GpuImage weatherMap, GpuImage skyView)
    {
        _ctx = ctx;

        var sampled = new DescriptorBinding(
            DescriptorType.CombinedImageSampler,
            ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit | ShaderStageFlags.ComputeBit);
        Layout = Descriptors.CreateLayout(ctx, sampled, sampled, sampled, sampled, sampled);

        Set = Descriptors.Allocate(ctx, Layout);
        Descriptors.WriteSampledImage(ctx, Set, 0, noise.Shape, ctx.Samplers.LinearRepeat);
        Descriptors.WriteSampledImage(ctx, Set, 1, noise.Detail, ctx.Samplers.LinearRepeat);
        Descriptors.WriteSampledImage(ctx, Set, 2, noise.Planar, ctx.Samplers.LinearRepeat);
        Descriptors.WriteSampledImage(ctx, Set, 3, weatherMap, ctx.Samplers.LinearRepeat);
        Descriptors.WriteSampledImage(ctx, Set, 4, skyView, ctx.Samplers.LinearRepeatUClampV);
    }

    public void Dispose() => _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, Layout, null);
}
