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

    /// <param name="solidShadeMap">The map of the shade of solid things, which is sampled together with the lawn's own.</param>
    public ShadowPass(VulkanContext ctx, DescriptorSetLayout frameLayout, LawnResources lawn, GpuImage solidShadeMap)
    {
        _ctx = ctx;
        Map = new GpuImage(
            ctx, new Extent3D(SunShadow.MapSize, SunShadow.MapSize, 1), DepthFormat,
            ImageUsageFlags.DepthStencilAttachmentBit | ImageUsageFlags.SampledBit);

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
    public void Record(CommandBuffer cmd, DescriptorSet frameSet, DescriptorSet lawnSet, GrassField field, float texelSize)
    {
        Vk vk = _ctx.Vk;
        DescriptorSet* sets = stackalloc DescriptorSet[] { frameSet, lawnSet };

        Map.Transition(cmd, ImageLayout.DepthStencilAttachmentOptimal);
        SceneTarget.Begin(vk, cmd, new Extent2D(SunShadow.MapSize, SunShadow.MapSize), color: null, Map, clear: true, keepDepth: true);

        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 2, sets, 0, (uint*)null);
        GrassLayer.DrawAll(vk, cmd, _layout, field.ShadowCasters, minWidth: texelSize);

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
