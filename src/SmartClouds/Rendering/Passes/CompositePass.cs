using Silk.NET.Vulkan;
using SmartClouds.Graphics.Vulkan;
using SmartClouds.Rendering.Resources;

namespace SmartClouds.Rendering.Passes;

/// <summary>
/// The final image: sky, sun, high clouds, the main cloud layer from a cloud target, sun glare and
/// tone mapping, drawn with one full-screen triangle. All the work happens in <c>Shaders/composite.frag</c>.
/// </summary>
internal sealed unsafe class CompositePass : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly CloudResources _resources;
    private readonly DescriptorSetLayout _setLayout;
    private readonly PipelineLayout _layout;
    private readonly DescriptorSet[] _sets = new DescriptorSet[CloudTargets.Count];
    private Pipeline _pipeline;

    /// <param name="frameLayout">Layout of descriptor set 0 (per-frame uniforms).</param>
    /// <param name="colorFormat">Format of the colour attachment the pass draws into.</param>
    public CompositePass(
        VulkanContext ctx, DescriptorSetLayout frameLayout, CloudResources resources, CloudTargets targets, Format colorFormat)
    {
        _ctx = ctx;
        _resources = resources;

        // Set 2: the cloud layer to composite. One set per cloud target, since they alternate.
        _setLayout = Descriptors.CreateLayout(
            ctx, new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit));
        _layout = PipelineFactory.CreateLayout(ctx, frameLayout, resources.Layout, _setLayout);

        for (int i = 0; i < _sets.Length; i++)
        {
            _sets[i] = Descriptors.Allocate(ctx, _setLayout);
        }

        SetTargets(targets);
        _pipeline = CreatePipeline(colorFormat);
    }

    /// <summary>Points the pass at (re)created cloud targets. The device must be idle.</summary>
    public void SetTargets(CloudTargets targets)
    {
        for (int i = 0; i < _sets.Length; i++)
        {
            Descriptors.WriteSampledImage(_ctx, _sets[i], 0, targets[i], _ctx.Samplers.LinearClamp);
        }
    }

    /// <summary>Rebuilds the pipeline for a different attachment format (e.g. the window moved to another monitor).</summary>
    public void SetColorFormat(Format colorFormat)
    {
        _ctx.Vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        _pipeline = CreatePipeline(colorFormat);
    }

    /// <summary>Records the draw. Must be called while rendering into the final target (see <see cref="ColorTarget"/>).</summary>
    /// <param name="cloudTargetIndex">Which cloud target holds this frame's cloud layer.</param>
    public void Record(CommandBuffer cmd, DescriptorSet frameSet, int cloudTargetIndex)
    {
        Vk vk = _ctx.Vk;
        DescriptorSet* sets = stackalloc DescriptorSet[] { frameSet, _resources.Set, _sets[cloudTargetIndex] };

        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 3, sets, 0, (uint*)null);
        vk.CmdDraw(cmd, 3, 1, 0, 0);
    }

    private Pipeline CreatePipeline(Format colorFormat) => PipelineFactory.CreateFullscreen(
        _ctx, _layout, ShaderLibrary.Load("clouds.vert.spv"), ShaderLibrary.Load("composite.frag.spv"), colorFormat);

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _setLayout, null);
    }
}
