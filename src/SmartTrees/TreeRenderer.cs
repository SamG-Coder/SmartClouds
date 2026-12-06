using System.Numerics;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;
using SmartTrees.Bark;
using SmartTrees.Leaves;
using SmartTrees.Rendering;
using SmartTrees.Trees;

namespace SmartTrees;

/// <summary>
/// The light on the trees: two top-down maps that whoever draws the sky hands over each frame
/// (described in <c>Shaders/include/tree_light.glsl</c>). The trees know nothing else about the sky.
/// </summary>
/// <param name="SunOnGround">Sunlight arriving near the ground, cloud shadows included.</param>
/// <param name="SkyOnGround">Light arriving from the rest of the sky.</param>
/// <param name="Centre">World position (x, z) of the middle of the two maps, in metres.</param>
/// <param name="Size">Length of the maps' side in metres.</param>
public readonly record struct LightOnTrees(GpuImage SunOnGround, GpuImage SkyOnGround, Vector2 Centre, float Size);

/// <summary>The wind in the trees.</summary>
/// <param name="Direction">Unit vector the wind blows towards (x, z).</param>
/// <param name="Speed">Metres per second at the height of the crowns.</param>
/// <param name="Gustiness">How much it comes in gusts, 0 = steady to 1.</param>
public readonly record struct TreeWind(Vector2 Direction, float Speed, float Gustiness);

/// <summary>
/// Trees as a module. It adds the trees of a <see cref="Grove"/> to a scene another module has
/// started, and draws a shadow map of them (<see cref="Shade"/>) for whatever lies under them.
/// <para>The module has a main part and two sub-modules:</para>
/// <list type="bullet">
/// <item><c>Trees/</c> - what a tree is: its species, how it grows, where it stands, how it sways.</item>
/// <item><see cref="BarkRenderer"/> (<c>Bark/</c>) - the wood: trunk, limbs, branches, twigs.</item>
/// <item><see cref="LeafRenderer"/> (<c>Leaves/</c>) - the foliage: every leaf.</item>
/// </list>
/// This class keeps what the two share - the grown trees, the per-frame uniforms, the shadow map
/// and the list of trees in view - and has each of them draw its part of every tree.
/// </summary>
public sealed unsafe class TreeRenderer : IDisposable
{
    /// <summary>Trees further from the camera than this (m) are not drawn.</summary>
    private const float DrawDistance = 260f;

    private readonly VulkanContext _ctx;
    private readonly UniformBlock<TreeUniforms> _uniforms;
    private readonly TreeLibrary _library;
    private readonly TreeShade _shade;
    private readonly DescriptorSetLayout _lightLayout;
    private readonly DescriptorSet _lightSet;
    private readonly PipelineLayout _sceneLayout;
    private readonly PipelineLayout _shadeLayout;
    private readonly BarkRenderer _bark;
    private readonly LeafRenderer _leaves;

    private readonly List<PlacedTree> _nearby = [];
    private readonly List<(PlacedTree Tree, float Distance)> _inView = [];
    private readonly List<(PlacedTree Tree, float Distance)> _casting = [];
    private DescriptorSet _frameSet;

    private const ShaderStageFlags SceneStages = ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit;
    private const ShaderStageFlags ShadeStages = ShaderStageFlags.VertexBit;

    /// <summary>
    /// The trees' shadow map: depth as seen from the sun. Ready for sampling once
    /// <see cref="RecordShade"/> has been recorded for the frame; always the same image.
    /// </summary>
    public GpuImage Shade => _shade.Map;

    /// <summary>World to the clip space of <see cref="Shade"/>, for the frame last given to <see cref="RecordShade"/>.</summary>
    public Matrix4x4 ShadeViewProjection => _shade.ViewProjection;

    /// <param name="samples">Samples per pixel of the scene the trees will be drawn into.</param>
    /// <param name="light">The light maps; the same images have to be passed to every <see cref="RecordShade"/>.</param>
    public TreeRenderer(VulkanContext ctx, SampleCountFlags samples, in LightOnTrees light)
    {
        _ctx = ctx;
        _uniforms = new UniformBlock<TreeUniforms>(ctx);
        _library = new TreeLibrary(ctx);
        _shade = new TreeShade(ctx);

        // Set 2 of the shaders that light a tree: the light maps and the shadow map.
        var sampled = new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit);
        _lightLayout = Descriptors.CreateLayout(ctx, sampled, sampled, sampled);
        _lightSet = Descriptors.Allocate(ctx, _lightLayout);
        Descriptors.WriteSampledImage(ctx, _lightSet, 0, light.SunOnGround, ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(ctx, _lightSet, 1, light.SkyOnGround, ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(ctx, _lightSet, 2, _shade.Map, ctx.Samplers.ShadowCompare);

        // One layout per target for both sub-modules, so the descriptor sets stay bound from one to the other.
        _sceneLayout = PipelineFactory.CreateLayout(
            ctx, SceneStages, (uint)sizeof(TreeDraw), _uniforms.Layout, _library.Layout, _lightLayout);
        _shadeLayout = PipelineFactory.CreateLayout(
            ctx, ShadeStages, (uint)sizeof(TreeDraw), _uniforms.Layout, _library.Layout);

        _bark = new BarkRenderer(ctx, _sceneLayout, _shadeLayout, samples);
        _leaves = new LeafRenderer(ctx, _sceneLayout, _shadeLayout, samples);
    }

    /// <summary>
    /// Decides which trees are drawn this frame and draws their shadow map. Call it before whatever
    /// reads <see cref="Shade"/> is recorded.
    /// </summary>
    /// <param name="targets">The scene the trees will be drawn into (for its shape).</param>
    /// <param name="grove">Where trees stand.</param>
    /// <param name="time">Time in seconds; drives the swaying.</param>
    public void RecordShade(
        in Frame frame, SceneTargets targets, Camera camera, Sun sun, Grove grove, in TreeWind wind, float time,
        in LightOnTrees light)
    {
        Extent2D extent = targets.Extent;
        float aspect = (float)extent.Width / extent.Height;
        Matrix4x4 viewProjection = camera.ViewProjection(aspect);
        Vector3 toSun = sun.Direction;

        ListTrees(grove, camera.Position, in viewProjection);
        float reach = 0f;
        foreach ((PlacedTree tree, _) in _casting)
        {
            reach = MathF.Max(reach, _library.Model(in tree).Reach * tree.Scale);
        }

        bool sunUp = _shade.Fit(camera.Position, toSun, reach, _library.TallestTree * 1.2f);

        TreeUniforms uniforms = new()
        {
            ViewProjection = viewProjection,
            ShadeViewProjection = _shade.ViewProjection,
            Camera = new Vector4(camera.Position, 2f * MathF.Tan(camera.FovY * 0.5f) / extent.Height),
            Sun = new Vector4(toSun, 1f / TreeShade.MapSize),
            GroundLight = new Vector4(light.Centre, 1f / light.Size, 0f),
            Wind = new Vector4(wind.Direction, wind.Speed, wind.Gustiness),
            Timing = new Vector4(time, Marked ? 1f : 0f, 0f, 0f),
        };
        _frameSet = _uniforms.Write(frame.Slot, in uniforms);

        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet* sets = stackalloc DescriptorSet[] { _frameSet, _library.Set };

        _shade.Map.Transition(cmd, ImageLayout.DepthStencilAttachmentOptimal);
        SceneTarget.Begin(vk, cmd, new Extent2D(TreeShade.MapSize, TreeShade.MapSize), color: null, _shade.Map, clear: true, keepDepth: true);
        if (sunUp && _casting.Count > 0)
        {
            vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _shadeLayout, 0, 2, sets, 0, (uint*)null);
            DrawTrees(cmd, _casting, _shadeLayout, ShadeStages, shade: true);
        }

        SceneTarget.End(vk, cmd);
        _shade.Map.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
    }

    /// <summary>True to draw the trees without their leaves: the wood alone, as in winter.</summary>
    public bool Bare { get; set; }

    /// <summary>
    /// True to draw the trees in flat marker colours (wood magenta, leaves green, dead twigs yellow)
    /// in place of their own: a render made to be measured against a photograph, not to be looked at.
    /// </summary>
    public bool Marked { get; set; }

    /// <summary>
    /// Adds the trees to a scene that has been started (cleared, and with the ground in it) in the
    /// same frame, after <see cref="RecordShade"/>.
    /// </summary>
    public void Record(in Frame frame, SceneTargets targets)
    {
        if (_inView.Count == 0)
        {
            return;
        }

        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet* sets = stackalloc DescriptorSet[] { _frameSet, _library.Set, _lightSet };

        SceneTarget.Begin(vk, cmd, targets.Extent, targets.Color, targets.Depth, clear: false, keepDepth: false);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _sceneLayout, 0, 3, sets, 0, (uint*)null);
        DrawTrees(cmd, _inView, _sceneLayout, SceneStages, shade: false);
        SceneTarget.End(vk, cmd);
    }

    /// <summary>Has each sub-module draw its part of every tree in a list.</summary>
    private void DrawTrees(
        CommandBuffer cmd, List<(PlacedTree Tree, float Distance)> trees, PipelineLayout layout, ShaderStageFlags stages, bool shade)
    {
        _bark.Bind(cmd, shade);
        foreach ((PlacedTree tree, float distance) in trees)
        {
            TreeModel model = _library.Model(in tree);
            _bark.Draw(cmd, layout, stages, in model, DrawOf(in tree, in model), distance);
        }

        if (Bare)
        {
            return;
        }

        _leaves.Bind(cmd, shade);
        foreach ((PlacedTree tree, float distance) in trees)
        {
            TreeModel model = _library.Model(in tree);
            _leaves.Draw(cmd, layout, stages, in model, DrawOf(in tree, in model), distance);
        }
    }

    private static TreeDraw DrawOf(in PlacedTree tree, in TreeModel model) => new()
    {
        Placement = new Vector4(tree.Position, tree.Turn),
        Shape = new Vector4(tree.Scale, model.Height * tree.Scale, model.Species.Flexibility, Fraction(tree.Position.X * 0.37f + tree.Position.Z * 0.61f)),
    };

    private static float Fraction(float value) => value - MathF.Floor(value);

    /// <summary>Sorts the grove's trees near the camera into those in view and those close enough to cast a shadow.</summary>
    private void ListTrees(Grove grove, Vector3 eye, in Matrix4x4 viewProjection)
    {
        _inView.Clear();
        _casting.Clear();
        grove.Collect(eye, DrawDistance, _nearby);

        var frustum = new Frustum(in viewProjection);
        foreach (PlacedTree tree in _nearby)
        {
            TreeModel model = _library.Model(in tree);
            float height = model.Height * tree.Scale;
            float radius = MathF.Max(model.Reach * tree.Scale, height * 0.5f) + 1f;
            Vector3 middle = tree.Position + new Vector3(0f, height * 0.5f, 0f);
            float distance = Vector3.Distance(eye, middle);

            if (frustum.Sees(middle, radius))
            {
                _inView.Add((tree, distance));
            }

            if (Vector2.Distance(new Vector2(eye.X, eye.Z), new Vector2(tree.Position.X, tree.Position.Z)) < TreeShade.Range)
            {
                _casting.Add((tree, distance));
            }
        }

        // Nearest first: what is in front hides what is behind before it is shaded.
        _inView.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
    }

    public void Dispose()
    {
        _leaves.Dispose();
        _bark.Dispose();
        _ctx.Vk.DestroyPipelineLayout(_ctx.Device, _sceneLayout, null);
        _ctx.Vk.DestroyPipelineLayout(_ctx.Device, _shadeLayout, null);
        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, _lightLayout, null);
        _shade.Dispose();
        _library.Dispose();
        _uniforms.Dispose();
    }
}
