using Silk.NET.Vulkan;
using SmartClouds.Graphics.Vulkan;
using SmartClouds.Rendering.Resources;

namespace SmartClouds.Rendering.Passes;

/// <summary>
/// The path-traced cloud integrator (<see cref="RenderQuality.PathTraced"/>): follows light through
/// many bounces inside the clouds, tracing rays through the <see cref="CloudBoxScene"/> to skip
/// empty sky, and averages the result over frames. All the work happens in
/// <c>Shaders/cloud_pathtrace.frag</c>. Requires <see cref="VulkanContext.SupportsRayQuery"/>.
/// </summary>
internal sealed unsafe class CloudPathTracePass : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly CloudResources _resources;
    private readonly CloudBoxScene _boxes;
    private readonly DescriptorSetLayout _setLayout;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;
    private readonly DescriptorSet[] _sets = new DescriptorSet[CloudTargets.Count];

    /// <param name="frameLayout">Layout of descriptor set 0 (per-frame uniforms).</param>
    public CloudPathTracePass(
        VulkanContext ctx, DescriptorSetLayout frameLayout, CloudResources resources, CloudBoxScene boxes, CloudTargets targets)
    {
        _ctx = ctx;
        _resources = resources;
        _boxes = boxes;

        // Set 2: the box scene (see cloud_boxes.glsl) and the history image (see cloud_history.glsl).
        // One set per cloud target: when drawing into one, the other holds the history.
        _setLayout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.AccelerationStructureKhr, ShaderStageFlags.FragmentBit),
            new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.FragmentBit),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit));
        _layout = PipelineFactory.CreateLayout(ctx, frameLayout, resources.Layout, _setLayout);

        for (int i = 0; i < _sets.Length; i++)
        {
            _sets[i] = Descriptors.Allocate(ctx, _setLayout);
            Descriptors.WriteAccelerationStructure(ctx, _sets[i], 0, boxes.TopLevel);
            Descriptors.WriteStorageBuffer(ctx, _sets[i], 1, boxes.Boxes);
        }

        SetTargets(targets);

        _pipeline = PipelineFactory.CreateFullscreen(
            ctx, _layout, ShaderLibrary.Load("clouds.vert.spv"), ShaderLibrary.Load("cloud_pathtrace.frag.spv"),
            CloudTargets.ImageFormat);
    }

    /// <summary>Points the pass at (re)created cloud targets. The device must be idle.</summary>
    public void SetTargets(CloudTargets targets)
    {
        for (int i = 0; i < _sets.Length; i++)
        {
            int history = 1 - i;
            Descriptors.WriteSampledImage(_ctx, _sets[i], 2, targets[history], _ctx.Samplers.LinearClamp);
        }
    }

    /// <summary>
    /// Records the draw. Must be called while rendering into cloud target <paramref name="targetIndex"/>
    /// (see <see cref="ColorTarget"/>), after <see cref="CloudBoxScene.Record"/> for the same frame,
    /// with the other cloud target readable as the history.
    /// </summary>
    public void Record(CommandBuffer cmd, DescriptorSet frameSet, int targetIndex)
    {
        Vk vk = _ctx.Vk;
        DescriptorSet* sets = stackalloc DescriptorSet[] { frameSet, _resources.Set, _sets[targetIndex] };

        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 3, sets, 0, (uint*)null);
        vk.CmdDraw(cmd, 3, 1, 0, 0);
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _setLayout, null);
    }
}
