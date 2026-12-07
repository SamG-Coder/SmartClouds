using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartGrass.Rendering.Resources;

namespace SmartGrass.Rendering.Passes;

/// <summary>
/// Starts the scene as the camera sees it in the <see cref="SceneTargets"/>: first the backdrop
/// (the ground and, wherever it is not, the picture of the sky), then every blade on the tiles in
/// view. Whatever else stands on the lawn is drawn into the same targets afterwards.
/// </summary>
internal sealed unsafe class ScenePass : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _backdrop;
    private readonly Pipeline _grass;

    public ScenePass(
        VulkanContext ctx, DescriptorSetLayout frameLayout, LawnResources lawn, DescriptorSetLayout shadowLayout,
        DescriptorSetLayout skyLayout, SampleCountFlags samples)
    {
        _ctx = ctx;

        // One layout for both pipelines, so the descriptor sets stay bound from one to the next.
        _layout = PipelineFactory.CreateLayout(
            ctx, ShaderStageFlags.VertexBit, (uint)sizeof(LayerConstants),
            frameLayout, lawn.Layout, shadowLayout, skyLayout);

        GraphicsPipelineOptions targets = new()
        {
            ColorFormat = SceneTargets.ColorFormat,
            DepthFormat = SceneTargets.DepthFormat,
            Samples = samples,
        };

        _backdrop = PipelineFactory.CreateGraphics(
            ctx, _layout, ShaderLibrary.FullscreenVertex, LawnShaders.Load("backdrop.frag.spv"), targets);

        // Blades thinner than a pixel are faded through alpha to coverage instead of flickering.
        _grass = PipelineFactory.CreateGraphics(
            ctx, _layout, LawnShaders.Load("grass.vert.spv"), LawnShaders.Load("grass.frag.spv"),
            targets with { Topology = PrimitiveTopology.TriangleStrip, AlphaToCoverage = true });
    }

    /// <param name="othersFollow">True if something else is drawn into the scene after the lawn, and needs its depth.</param>
    public void Record(
        CommandBuffer cmd, DescriptorSet frameSet, DescriptorSet lawnSet, DescriptorSet shadowSet, DescriptorSet skySet,
        SceneTargets targets, ReadOnlySpan<TileRun> runs, Fades fades, bool othersFollow, GpuTimer? timer = null)
    {
        Vk vk = _ctx.Vk;
        DescriptorSet* sets = stackalloc DescriptorSet[] { frameSet, lawnSet, shadowSet, skySet };

        targets.Color.Transition(cmd, ImageLayout.ColorAttachmentOptimal);
        targets.Depth.Transition(cmd, ImageLayout.DepthStencilAttachmentOptimal);
        SceneTarget.Begin(vk, cmd, targets.Extent, targets.Color, targets.Depth, clear: true, keepDepth: othersFollow);

        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 4, sets, 0, (uint*)null);

        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _backdrop);
        vk.CmdDraw(cmd, 3, 1, 0, 0);
        timer?.Mark(cmd, "ground");

        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _grass);
        GrassLayer.DrawAll(vk, cmd, _layout, runs, minWidth: 0f, timer, fades: fades);

        SceneTarget.End(vk, cmd);
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _grass, null);
        vk.DestroyPipeline(_ctx.Device, _backdrop, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
    }
}
