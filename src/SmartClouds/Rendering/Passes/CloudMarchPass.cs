using Silk.NET.Vulkan;
using SmartClouds.Graphics.Vulkan;
using SmartClouds.Rendering.Resources;

namespace SmartClouds.Rendering.Passes;

/// <summary>
/// The fast cloud integrator (<see cref="RenderQuality.Fast"/>): draws the main cloud layer into a
/// cloud target with one ray-march per pixel. All the work happens in <c>Shaders/cloud_march.frag</c>.
/// </summary>
internal sealed unsafe class CloudMarchPass : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly CloudResources _resources;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;

    /// <param name="frameLayout">Layout of descriptor set 0 (per-frame uniforms).</param>
    public CloudMarchPass(VulkanContext ctx, DescriptorSetLayout frameLayout, CloudResources resources)
    {
        _ctx = ctx;
        _resources = resources;
        _layout = PipelineFactory.CreateLayout(ctx, frameLayout, resources.Layout);
        _pipeline = PipelineFactory.CreateFullscreen(
            ctx, _layout, ShaderLibrary.Load("clouds.vert.spv"), ShaderLibrary.Load("cloud_march.frag.spv"),
            CloudTargets.ImageFormat);
    }

    /// <summary>Records the draw. Must be called while rendering into a cloud target (see <see cref="ColorTarget"/>).</summary>
    public void Record(CommandBuffer cmd, DescriptorSet frameSet)
    {
        Vk vk = _ctx.Vk;
        DescriptorSet* sets = stackalloc DescriptorSet[] { frameSet, _resources.Set };

        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 2, sets, 0, (uint*)null);
        vk.CmdDraw(cmd, 3, 1, 0, 0);
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
    }
}
