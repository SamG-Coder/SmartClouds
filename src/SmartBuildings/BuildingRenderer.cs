using System.Numerics;
using Silk.NET.Vulkan;
using SmartBuildings.Rendering;
using SmartBuildings.Structure;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;

namespace SmartBuildings;

/// <summary>
/// The sky as the buildings need it: three images that whoever draws the sky hands over each frame
/// (described in <c>Shaders/include/building_light.glsl</c>). The buildings know nothing else about the sky.
/// </summary>
/// <param name="Image">The sky as the camera sees it: radiance for every pixel of the screen.</param>
/// <param name="SunOnGround">Top-down map of the sunlight arriving on the ground, cloud shadows included.</param>
/// <param name="SkyOnGround">Top-down map of the light arriving on the ground from the rest of the sky.</param>
/// <param name="LightCentre">World position (x, z) of the middle of the two maps, in metres.</param>
/// <param name="LightSize">Length of the maps' side in metres.</param>
public readonly record struct SkyOverBuildings(
    GpuImage Image, GpuImage SunOnGround, GpuImage SkyOnGround, Vector2 LightCentre, float LightSize);

/// <summary>
/// The buildings as a module: adds an <see cref="Estate"/> to a scene someone else has started.
/// <para>
/// Everything that is drawn is a flat, four-cornered face out of one list on the GPU, which
/// changes only when the estate does. A frame costs one small draw call for each building in
/// view, nearest first, and no work at all for the others; what makes a face a brick wall - every
/// brick, every joint - happens in the fragment shader, from where the pixel lies in the wall.
/// </para>
/// </summary>
public sealed unsafe class BuildingRenderer : IDisposable
{
    /// <summary>Vertices of a face: its four corners, as a strip.</summary>
    private const uint CornersOfAFace = 4;

    /// <summary>A building further from the shade map than this many times its height casts no shadow into it worth drawing.</summary>
    private const float ShadowLength = 6f;

    /// <summary>How much of what is behind it a piece hides while it is only shown, not built.</summary>
    private const float PreviewCover = 0.70f;

    private readonly VulkanContext _ctx;
    private readonly UniformBlock<BuildingUniforms> _uniforms;
    private readonly UniformBlock<BuildingUniforms> _previewUniforms;
    private readonly BuildingResources _resources;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;
    private readonly Pipeline _previewPipeline;
    private readonly PipelineLayout _shadeLayout;
    private readonly Pipeline _shadePipeline;

    private Estate _estate = Estate.Empty;
    private BrickworkTable _brickworks;
    private Estate? _preview;
    private BrickworkTable _previewBrickworks;
    private float[] _distance = [];
    private int[] _order = [];

    /// <param name="samples">Samples per pixel of the scene the buildings will be drawn into.</param>
    /// <param name="shadeMap">The map of the shade of solid things (<see cref="SolidShadows.Map"/>), which the buildings both draw into and are shaded by.</param>
    public BuildingRenderer(VulkanContext ctx, SampleCountFlags samples, in SkyOverBuildings sky, GpuImage shadeMap)
    {
        _ctx = ctx;
        _uniforms = new UniformBlock<BuildingUniforms>(ctx);
        _previewUniforms = new UniformBlock<BuildingUniforms>(ctx);
        _resources = new BuildingResources(ctx, in sky, shadeMap);
        _layout = PipelineFactory.CreateLayout(ctx, _uniforms.Layout, _resources.Layout);
        GraphicsPipelineOptions inScene = new()
        {
            Topology = PrimitiveTopology.TriangleStrip,
            ColorFormat = SceneTargets.ColorFormat,
            DepthFormat = SceneTargets.DepthFormat,
            Samples = samples,
        };
        byte[] vertex = BuildingShaders.Load("wall.vert.spv");
        byte[] fragment = BuildingShaders.Load("wall.frag.spv");
        _pipeline = PipelineFactory.CreateGraphics(ctx, _layout, vertex, fragment, inScene);

        // The same again, laid over what is there instead of replacing it: for a piece that is only shown.
        _previewPipeline = PipelineFactory.CreateGraphics(ctx, _layout, vertex, fragment, inScene with { AlphaBlend = true });

        // The same faces as the sun sees them, in depth only: for the shade map.
        _shadeLayout = PipelineFactory.CreateLayout(
            ctx, ShaderStageFlags.VertexBit, (uint)sizeof(Matrix4x4), _uniforms.Layout, _resources.Layout);
        _shadePipeline = PipelineFactory.CreateGraphics(
            ctx, _shadeLayout, BuildingShaders.Load("wall_shadow.vert.spv"), fragmentSpirv: default,
            new GraphicsPipelineOptions
            {
                Topology = PrimitiveTopology.TriangleStrip,
                DepthFormat = SolidShadows.DepthFormat,
                DepthBiasSlope = SolidShadows.DepthBiasSlope,
            });
    }

    /// <summary>
    /// The buildings that are drawn. Setting another estate sends its faces to the GPU, which first
    /// waits for the frames it is still drawing: do it between frames, and not every frame.
    /// </summary>
    public Estate Estate
    {
        get => _estate;
        set
        {
            if (ReferenceEquals(value, _estate))
            {
                return;
            }

            _ctx.WaitIdle();
            _resources.SetFaces(value.Faces);
            _estate = value;
            _brickworks = BrickworkTable.Of(value);
            _distance = new float[value.Lots.Length];
            _order = new int[value.Lots.Length];
        }
    }

    /// <summary>Points the buildings at the sky's images again after they were recreated (a resize). The device must be idle.</summary>
    public void SetSky(in SkyOverBuildings sky) => _resources.SetSky(in sky);

    /// <summary>
    /// Draws the buildings into the map of the shade of solid things. Call between
    /// <see cref="SolidShadows.Begin"/> and <see cref="SolidShadows.End"/>.
    /// </summary>
    /// <returns>True if anything was drawn.</returns>
    public bool RecordShade(in Frame frame, in SolidShade shade)
    {
        ReadOnlySpan<Lot> lots = _estate.Lots;
        if (lots.IsEmpty || !shade.Cast)
        {
            return false;
        }

        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet resources = _resources.Set;
        Matrix4x4 worldToMap = shade.WorldToMap;
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _shadePipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _shadeLayout, 1, 1, &resources, 0, (uint*)null);
        vk.CmdPushConstants(cmd, _shadeLayout, ShaderStageFlags.VertexBit, 0, (uint)sizeof(Matrix4x4), &worldToMap);

        // Every building near enough to the ground the map covers for its shadow to fall on it.
        bool any = false;
        foreach (ref readonly Lot lot in lots)
        {
            Vector2 nearest = Vector2.Clamp(shade.Centre, new Vector2(lot.Min.X, lot.Min.Z), new Vector2(lot.Max.X, lot.Max.Z));
            if (Vector2.Distance(nearest, shade.Centre) < shade.Reach + ShadowLength * lot.Max.Y)
            {
                vk.CmdDraw(cmd, CornersOfAFace, (uint)lot.FaceCount, 0, (uint)lot.FirstFace);
                any = true;
            }
        }

        return any;
    }

    /// <summary>Adds the buildings to a scene that has been started (cleared, and with the ground in it) in the same frame.</summary>
    /// <param name="sky">This frame's sky. Its images must be the ones last given to the constructor or <see cref="SetSky"/>.</param>
    /// <param name="shade">This frame's shade of solid things.</param>
    /// <param name="preview">
    /// Something that is not built, to show as it would be if it were - a piece about to be put
    /// down - or null. It is drawn over the buildings, half seen through; it casts no shade and
    /// is not in anyone's way. It may be another every frame at no cost: nothing waits for it.
    /// </param>
    /// <param name="othersFollow">True if something else is drawn into the scene after the buildings, and needs its depth.</param>
    public void Record(
        in Frame frame, SceneTargets targets, Camera camera, Sun sun, in SkyOverBuildings sky, in SolidShade shade,
        Estate? preview = null, bool othersFollow = false)
    {
        Extent2D extent = targets.Extent;
        Matrix4x4 viewProjection = camera.ViewProjection((float)extent.Width / extent.Height);
        int inView = BuildingsInView(camera.Position, in viewProjection);
        if (preview is { FaceCount: 0 })
        {
            preview = null;
        }

        if (inView == 0 && preview is null)
        {
            return;
        }

        BuildingUniforms uniforms = new()
        {
            ViewProjection = viewProjection,
            Camera = new Vector4(camera.Position, 2f * MathF.Tan(camera.FovY * 0.5f) / extent.Height),
            Sun = new Vector4(sun.Direction, 0f),
            GroundLight = new Vector4(sky.LightCentre, 1f / sky.LightSize, 0f),
            ShadeToMap = shade.WorldToMap,
            Shade = shade.Settings,
            ShadeMiddle = shade.Middle,
            Cover = new Vector4(1f, 0f, 0f, 0f),
            Brickworks = _brickworks,
        };

        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet* sets = stackalloc DescriptorSet[] { _uniforms.Write(frame.Slot, in uniforms), _resources.Set };

        SceneTarget.Begin(vk, cmd, extent, targets.Color, targets.Depth, clear: false, keepDepth: othersFollow);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 2, sets, 0, (uint*)null);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);

        // One instance for each face: the vertex shader finds the face by the instance's number.
        ReadOnlySpan<Lot> lots = _estate.Lots;
        for (int i = 0; i < inView; i++)
        {
            Lot lot = lots[_order[i]];
            vk.CmdDraw(cmd, CornersOfAFace, (uint)lot.FaceCount, 0, (uint)lot.FirstFace);
        }

        if (preview is not null)
        {
            // Its own faces and its own kinds of brick, and the same frame otherwise.
            if (!ReferenceEquals(preview, _preview))
            {
                _preview = preview;
                _previewBrickworks = BrickworkTable.Of(preview);
            }

            uniforms.Cover = new Vector4(PreviewCover, 0f, 0f, 0f);
            uniforms.Brickworks = _previewBrickworks;
            sets[0] = _previewUniforms.Write(frame.Slot, in uniforms);
            sets[1] = _resources.SetPreview(frame.Slot, preview.Faces);
            vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 2, sets, 0, (uint*)null);
            vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _previewPipeline);
            vk.CmdDraw(cmd, CornersOfAFace, (uint)preview.FaceCount, 0, 0);
        }

        SceneTarget.End(vk, cmd);
    }

    /// <summary>
    /// Puts the buildings the camera can see into <see cref="_order"/>, nearest first - what is
    /// drawn first hides what is behind it before that costs anything - and returns how many there are.
    /// </summary>
    private int BuildingsInView(Vector3 eye, in Matrix4x4 viewProjection)
    {
        var frustum = new Frustum(in viewProjection);
        ReadOnlySpan<Lot> lots = _estate.Lots;
        int inView = 0;
        for (int i = 0; i < lots.Length; i++)
        {
            Lot lot = lots[i];
            if (frustum.Sees(lot.Min, lot.Max))
            {
                _order[inView] = i;
                _distance[inView] = Vector3.DistanceSquared(eye, Vector3.Clamp(eye, lot.Min, lot.Max));
                inView++;
            }
        }

        _distance.AsSpan(0, inView).Sort(_order.AsSpan(0, inView));
        return inView;
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _shadePipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _shadeLayout, null);
        vk.DestroyPipeline(_ctx.Device, _previewPipeline, null);
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        _resources.Dispose();
        _previewUniforms.Dispose();
        _uniforms.Dispose();
    }
}
