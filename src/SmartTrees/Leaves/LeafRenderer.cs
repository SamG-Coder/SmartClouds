using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartTrees.Rendering;

namespace SmartTrees.Leaves;

/// <summary>
/// The leaves sub-module: draws every leaf of a tree. Leaves are not stored; the vertex shader
/// grows them on the twigs of the skeleton (see <c>Shaders/leaves/leaf_vertex.glsl</c>). What a
/// kind of leaf looks like is written in <c>Shaders/leaves/</c>.
/// </summary>
internal sealed unsafe class LeafRenderer : IDisposable
{
    /// <summary>Vertices of one leaf: two at each of three cuts along it and one at the tip (LEAF_CUTS in leaf_vertex.glsl).</summary>
    private const uint LeafVertices = 7;

    /// <summary>Within this distance (m) a tree has all its leaves; further away it has fewer, each drawn larger.</summary>
    private const float FullLeavesRange = 22f;

    /// <summary>The fewest leaves a distant tree keeps, as a share of all of them.</summary>
    private const float FewestLeaves = 0.10f;

    private readonly VulkanContext _ctx;
    private readonly Pipeline _scene;
    private readonly Pipeline _shade;

    /// <param name="sceneLayout">Pipeline layout shared by everything that draws trees into the scene.</param>
    /// <param name="shadeLayout">Pipeline layout shared by everything that draws trees into their shadow map.</param>
    public LeafRenderer(VulkanContext ctx, PipelineLayout sceneLayout, PipelineLayout shadeLayout, SampleCountFlags samples)
    {
        _ctx = ctx;
        _scene = PipelineFactory.CreateGraphics(
            ctx, sceneLayout, TreeShaders.Load("leaf.vert.spv"), TreeShaders.Load("leaf.frag.spv"),
            new GraphicsPipelineOptions
            {
                Topology = PrimitiveTopology.TriangleStrip,
                ColorFormat = SceneTargets.ColorFormat,
                DepthFormat = SceneTargets.DepthFormat,
                Samples = samples,
            });
        _shade = PipelineFactory.CreateGraphics(
            ctx, shadeLayout, TreeShaders.Load("leaf_shade.vert.spv"), fragmentSpirv: default,
            new GraphicsPipelineOptions
            {
                Topology = PrimitiveTopology.TriangleStrip,
                DepthFormat = TreeShade.DepthFormat,
                DepthBiasSlope = 1.5f,
            });
    }

    /// <summary>Makes this sub-module's pipeline the current one, for the scene or for the shadow map.</summary>
    public void Bind(CommandBuffer cmd, bool shade) =>
        _ctx.Vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, shade ? _shade : _scene);

    /// <summary>Draws the leaves of one tree with the pipeline bound by <see cref="Bind"/>.</summary>
    /// <param name="draw">The tree; its part-specific fields are filled in here.</param>
    /// <param name="distance">Distance from the camera to the tree (m).</param>
    public void Draw(CommandBuffer cmd, PipelineLayout layout, ShaderStageFlags stages, in TreeModel model, TreeDraw draw, float distance)
    {
        if (model.Twigs == 0)
        {
            return;
        }

        uint full = (uint)model.Species.LeavesPerTwig;
        float share = Math.Clamp(FullLeavesRange / MathF.Max(distance, 1e-3f), FewestLeaves, 1f);

        draw.Style = (uint)model.Species.Leaf;
        draw.First = model.FirstTwig;
        draw.Full = full;
        draw.PerItem = Math.Max((uint)MathF.Ceiling(full * share), 1);
        draw.Detail = new System.Numerics.Vector4(model.Species.LeafLength, model.Species.LeafWidth, 0f, 0f);

        _ctx.Vk.CmdPushConstants(cmd, layout, stages, 0, (uint)sizeof(TreeDraw), &draw);
        _ctx.Vk.CmdDraw(cmd, LeafVertices, model.Twigs * draw.PerItem, 0, 0);
    }

    public void Dispose()
    {
        _ctx.Vk.DestroyPipeline(_ctx.Device, _scene, null);
        _ctx.Vk.DestroyPipeline(_ctx.Device, _shade, null);
    }
}
