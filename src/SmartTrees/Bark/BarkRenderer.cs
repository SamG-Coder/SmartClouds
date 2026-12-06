using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartTrees.Rendering;

namespace SmartTrees.Bark;

/// <summary>
/// The bark sub-module: draws the wood of a tree - trunk, limbs, branches, twigs - as tubes
/// between the rings of its skeleton, and gives them their surface. What a kind of bark looks
/// like is written in <c>Shaders/bark/</c>.
/// </summary>
internal sealed unsafe class BarkRenderer : IDisposable
{
    /// <summary>Sides of the tubes of thick branches and of thin ones.</summary>
    private const uint ThickSides = 20;
    private const uint ThinSides = 5;

    /// <summary>Beyond this distance (m) branches too thin to count as thick are left out: they are narrower than a pixel.</summary>
    private const float ThinBranchRange = 70f;

    private readonly VulkanContext _ctx;
    private readonly Pipeline _scene;
    private readonly Pipeline _shade;

    /// <param name="sceneLayout">Pipeline layout shared by everything that draws trees into the scene.</param>
    /// <param name="shadeLayout">Pipeline layout shared by everything that draws trees into their shadow map.</param>
    public BarkRenderer(VulkanContext ctx, PipelineLayout sceneLayout, PipelineLayout shadeLayout, SampleCountFlags samples)
    {
        _ctx = ctx;
        _scene = PipelineFactory.CreateGraphics(
            ctx, sceneLayout, TreeShaders.Load("bark.vert.spv"), TreeShaders.Load("bark.frag.spv"),
            new GraphicsPipelineOptions
            {
                Topology = PrimitiveTopology.TriangleStrip,
                ColorFormat = SceneTargets.ColorFormat,
                DepthFormat = SceneTargets.DepthFormat,
                Samples = samples,
            });
        _shade = PipelineFactory.CreateGraphics(
            ctx, shadeLayout, TreeShaders.Load("bark_shade.vert.spv"), fragmentSpirv: default,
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

    /// <summary>Draws the wood of one tree with the pipeline bound by <see cref="Bind"/>.</summary>
    /// <param name="draw">The tree; its part-specific fields are filled in here.</param>
    /// <param name="distance">Distance from the camera to the tree (m).</param>
    public void Draw(CommandBuffer cmd, PipelineLayout layout, ShaderStageFlags stages, in TreeModel model, TreeDraw draw, float distance)
    {
        draw.Style = (uint)model.Species.Bark;
        DrawTubes(cmd, layout, stages, ref draw, model.FirstThickSegment, model.ThickSegments, ThickSides);
        if (distance < ThinBranchRange)
        {
            DrawTubes(cmd, layout, stages, ref draw, model.FirstThinSegment, model.ThinSegments, ThinSides);
        }
    }

    private void DrawTubes(
        CommandBuffer cmd, PipelineLayout layout, ShaderStageFlags stages, ref TreeDraw draw, uint first, uint count, uint sides)
    {
        if (count == 0)
        {
            return;
        }

        draw.First = first;
        draw.PerItem = sides;
        fixed (TreeDraw* constants = &draw)
        {
            _ctx.Vk.CmdPushConstants(cmd, layout, stages, 0, (uint)sizeof(TreeDraw), constants);
        }

        // A tube is a strip that zigzags between its two rings once around and closes on itself.
        _ctx.Vk.CmdDraw(cmd, 2 * (sides + 1), count, 0, 0);
    }

    public void Dispose()
    {
        _ctx.Vk.DestroyPipeline(_ctx.Device, _scene, null);
        _ctx.Vk.DestroyPipeline(_ctx.Device, _shade, null);
    }
}
