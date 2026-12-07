using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartGrass.Rendering.Resources;

namespace SmartGrass.Rendering.Passes;

/// <summary>
/// Draws every blade that can cast a shadow into view once more, as seen from the sun and depth
/// only, into the shadow map. The scene pass then asks the map whether the sun reaches a point.
/// </summary>
internal sealed unsafe class ShadowPass : IDisposable
{
    private const Format DepthFormat = Format.D32Sfloat;

    /// <summary>
    /// Pushes the stored depth back by this much per unit of slope, so that a surface does not
    /// shadow itself where the map's texels cut across it.
    /// </summary>
    private const float DepthBiasSlope = 1.5f;

    private readonly VulkanContext _ctx;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;
    private readonly DescriptorSet _sampleSet;

    /// <summary>The shadow map: depth of the lawn as seen from the sun.</summary>
    public GpuImage Map { get; }

    /// <summary>Layout of set 2 in the passes that read the map (see <c>Shaders/include/shadow.glsl</c>).</summary>
    public DescriptorSetLayout SampleLayout { get; }

    /// <summary>The set that goes with <see cref="SampleLayout"/>.</summary>
    public DescriptorSet SampleSet => _sampleSet;

    /// <summary>The map's side in texels.</summary>
    public uint MapSize { get; }

    /// <param name="solidShadeMap">The map of the shade of solid things, which is sampled together with the lawn's own.</param>
    /// <param name="mapSize">The map's side in texels.</param>
    public ShadowPass(VulkanContext ctx, DescriptorSetLayout frameLayout, LawnResources lawn, GpuImage solidShadeMap, uint mapSize = SunShadow.MapSize)
    {
        _ctx = ctx;
        MapSize = mapSize;
        Map = new GpuImage(
            ctx, new Extent3D(mapSize, mapSize, 1), DepthFormat,
            ImageUsageFlags.DepthStencilAttachmentBit | ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit);

        // Until shadows are first drawn into it, it is read as all lit (a far tile's picture may be
        // drawn with none, and still has it bound).
        CommandBuffer cmd = ctx.BeginImmediate();
        Map.Transition(cmd, ImageLayout.TransferDstOptimal);
        ClearDepthStencilValue far = new(1f, 0);
        ImageSubresourceRange all = new(ImageAspectFlags.DepthBit, 0, 1, 0, 1);
        ctx.Vk.CmdClearDepthStencilImage(cmd, Map.Handle, ImageLayout.TransferDstOptimal, &far, 1, &all);
        Map.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        ctx.SubmitImmediate(cmd);

        _layout = PipelineFactory.CreateLayout(
            ctx, ShaderStageFlags.VertexBit, (uint)sizeof(LayerConstants), frameLayout, lawn.Layout);
        _pipeline = PipelineFactory.CreateGraphics(
            ctx, _layout, LawnShaders.Load("grass_shadow.vert.spv"), fragmentSpirv: default,
            new GraphicsPipelineOptions
            {
                Topology = PrimitiveTopology.TriangleStrip,
                DepthFormat = DepthFormat,
                DepthBiasSlope = DepthBiasSlope,
            });

        var sampled = new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit);
        SampleLayout = Descriptors.CreateLayout(ctx, sampled, sampled);
        _sampleSet = Descriptors.Allocate(ctx, SampleLayout);
        Descriptors.WriteSampledImage(ctx, _sampleSet, 0, Map, ctx.Samplers.ShadowCompare);
        Descriptors.WriteSampledImage(ctx, _sampleSet, 1, solidShadeMap, ctx.Samplers.ShadowCompare);
    }

    /// <param name="texelSize">Metres one texel of the map covers this frame.</param>
    /// <param name="casters">The tiles that cast shadows, a run per group and level.</param>
    public void Record(CommandBuffer cmd, DescriptorSet frameSet, DescriptorSet lawnSet, ReadOnlySpan<TileRun> casters, Fades fades, float texelSize, GpuTimer? timer = null)
    {
        Vk vk = _ctx.Vk;
        DescriptorSet* sets = stackalloc DescriptorSet[] { frameSet, lawnSet };

        Map.Transition(cmd, ImageLayout.DepthStencilAttachmentOptimal);
        SceneTarget.Begin(vk, cmd, new Extent2D(MapSize, MapSize), color: null, Map, clear: true, keepDepth: true);

        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 2, sets, 0, (uint*)null);
        GrassLayer.DrawAll(vk, cmd, _layout, casters, minWidth: texelSize, timer, timer is null ? "" : "shadow ", fades);

        SceneTarget.End(vk, cmd);
        Map.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, SampleLayout, null);
        Map.Dispose();
    }
}
