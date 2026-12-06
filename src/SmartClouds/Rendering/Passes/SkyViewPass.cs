using Silk.NET.Vulkan;
using SmartClouds.Graphics.Vulkan;

namespace SmartClouds.Rendering.Passes;

/// <summary>
/// Renders the clear-sky colour for every direction into a small panoramic lookup table
/// (<c>Shaders/skyview.frag</c>). The atmosphere is smooth, so a tiny texture is enough, and the
/// expensive scattering integral runs for ~37k texels instead of every screen pixel. It is redrawn
/// each frame because the sun moves.
/// </summary>
internal sealed unsafe class SkyViewPass : IDisposable
{
    private const uint Width = 256;
    private const uint Height = 144;

    private readonly VulkanContext _ctx;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;

    /// <summary>The sky lookup table (HDR). Ready for sampling once <see cref="Record"/> has been recorded for the frame.</summary>
    public GpuImage Lut { get; }

    public SkyViewPass(VulkanContext ctx, DescriptorSetLayout frameLayout)
    {
        _ctx = ctx;
        Lut = new GpuImage(
            ctx, new Extent3D(Width, Height, 1), Format.R16G16B16A16Sfloat,
            ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.SampledBit);

        _layout = PipelineFactory.CreateLayout(ctx, frameLayout);
        _pipeline = PipelineFactory.CreateFullscreen(
            ctx, _layout, ShaderLibrary.Load("fullscreen.vert.spv"), ShaderLibrary.Load("skyview.frag.spv"), Lut.Format);
    }

    public void Record(CommandBuffer cmd, DescriptorSet frameSet)
    {
        Vk vk = _ctx.Vk;

        Lut.Transition(cmd, ImageLayout.ColorAttachmentOptimal);
        ColorTarget.Begin(vk, cmd, Lut.View, new Extent2D(Width, Height));
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 1, &frameSet, 0, (uint*)null);
        vk.CmdDraw(cmd, 3, 1, 0, 0);
        ColorTarget.End(vk, cmd);
        Lut.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        Lut.Dispose();
    }
}
