using System.Numerics;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;
using SmartRoads.Rendering;
using SmartRoads.Road;

namespace SmartRoads;

/// <summary>
/// The sky as the road needs it: three images that whoever draws the sky hands over each frame
/// (described in <c>Shaders/include/road_light.glsl</c>). The road knows nothing else about the sky.
/// </summary>
/// <param name="Image">The sky as the camera sees it: radiance for every pixel of the screen.</param>
/// <param name="SunOnGround">Top-down map of the sunlight arriving on the ground, cloud shadows included.</param>
/// <param name="SkyOnGround">Top-down map of the light arriving on the ground from the rest of the sky.</param>
/// <param name="LightCentre">World position (x, z) of the middle of the two maps, in metres.</param>
/// <param name="LightSize">Length of the maps' side in metres.</param>
public readonly record struct SkyOverRoad(
    GpuImage Image, GpuImage SunOnGround, GpuImage SkyOnGround, Vector2 LightCentre, float LightSize);

/// <summary>
/// The road as a module: adds a street to a scene someone else has started. It draws the shape
/// of the street - road, channels, kerbs, footpaths, rows of edging bricks - as a few flat strips, and everything that makes it a road in
/// the fragment shader: every chip, the bitumen between them, tar, paint, concrete, every brick.
/// <para>
/// There is nothing to prepare each frame and nothing stored: a stone depends only on where it
/// lies, so the same road is there whenever the camera comes back.
/// </para>
/// </summary>
public sealed unsafe class RoadRenderer : IDisposable
{
    /// <summary>Points of the road's cross-section (ROAD_ACROSS in road.vert); a strip of the mesh has two vertices at each.</summary>
    private const uint PointsAcross = 9;

    /// <summary>Vertices across one of the flat strips beside the road (a footpath, a row of bricks): two at each edge.</summary>
    private const uint StripVertices = 4;

    /// <summary>Pieces the road is cut into along its length: short ones near the camera, long ones far away.</summary>
    private const uint PiecesAlong = 64;

    /// <summary>How far the mesh runs ahead of and behind the camera (m): a little further than the camera can see.</summary>
    private const float Reach = Camera.FarPlane * 1.1f;

    private readonly VulkanContext _ctx;
    private readonly UniformBlock<RoadUniforms> _uniforms;
    private readonly RoadResources _resources;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;

    /// <param name="samples">Samples per pixel of the scene the road will be drawn into.</param>
    /// <param name="shadeMap">The map of the shade of solid things (<see cref="SolidShadows.Map"/>): what keeps the sun off the road.</param>
    public RoadRenderer(VulkanContext ctx, SampleCountFlags samples, in SkyOverRoad sky, GpuImage shadeMap)
    {
        _ctx = ctx;
        _uniforms = new UniformBlock<RoadUniforms>(ctx);
        _resources = new RoadResources(ctx, in sky, shadeMap);
        _layout = PipelineFactory.CreateLayout(ctx, _uniforms.Layout, _resources.Layout);
        _pipeline = PipelineFactory.CreateGraphics(
            ctx, _layout, RoadShaders.Load("road.vert.spv"), RoadShaders.Load("road.frag.spv"),
            new GraphicsPipelineOptions
            {
                Topology = PrimitiveTopology.TriangleStrip,
                ColorFormat = SceneTargets.ColorFormat,
                DepthFormat = SceneTargets.DepthFormat,
                Samples = samples,
            });
    }

    /// <summary>Points the road at the sky's images again after they were recreated (a resize). The device must be idle.</summary>
    public void SetSky(in SkyOverRoad sky) => _resources.SetSky(in sky);

    /// <summary>
    /// Adds the road to a scene that has been started (cleared, and with the ground around the
    /// road in it) in the same frame.
    /// </summary>
    /// <param name="layout">Where the road runs.</param>
    /// <param name="surface">The state of its surface.</param>
    /// <param name="sky">This frame's sky. Its images must be the ones last given to the constructor or <see cref="SetSky"/>.</param>
    /// <param name="shade">This frame's shade of solid things.</param>
    /// <param name="othersFollow">True if something else is drawn into the scene after the road, and needs its depth.</param>
    public void Record(
        in Frame frame, SceneTargets targets, Camera camera, Sun sun, RoadLayout layout, RoadSettings surface, in SkyOverRoad sky,
        in SolidShade shade, bool othersFollow = false)
    {
        Extent2D extent = targets.Extent;
        float aspect = (float)extent.Width / extent.Height;
        Vector2 fromRoad = new Vector2(camera.Position.X, camera.Position.Z) - layout.Point;

        // The sun in the road's own frame: x across the road, y up, z along it.
        Vector3 toSun = sun.Direction;
        Vector2 along = layout.Along;
        Vector3 sunOnRoad = new(-toSun.X * along.Y + toSun.Z * along.X, toSun.Y, toSun.X * along.X + toSun.Z * along.Y);

        RoadUniforms uniforms = new()
        {
            ViewProjection = camera.ViewProjection(aspect),
            Camera = new Vector4(camera.Position, 2f * MathF.Tan(camera.FovY * 0.5f) / extent.Height),
            Sun = new Vector4(sunOnRoad, 0f),
            GroundLight = new Vector4(sky.LightCentre, 1f / sky.LightSize, 0f),
            CentreLine = new Vector4(layout.Point, layout.Along.X, layout.Along.Y),
            Section = new Vector4(layout.Width * 0.5f, layout.KerbWidth, layout.KerbHeight, layout.Crossfall),
            Edges = new Vector4(layout.ChannelWidth, RoadLayout.KerbLean, RoadLayout.ChannelLip, Vector2.Dot(fromRoad, layout.Along)),
            Lines = new Vector4(layout.Width * 0.5f - layout.LineOffset, layout.LineWidth * 0.5f, surface.LineWear, 0f),
            Surface = new Vector4(surface.Wear, surface.Bleeding, surface.Cracking, surface.Patching),
            Mesh = new Vector4(PiecesAlong, Reach, 0f, 0f),
            Path = new Vector4(layout.PathStart, layout.PathWidth, RoadLayout.PathHeight, RoadLayout.SlabLength),
            Edging = new Vector4(layout.EdgingStart, RoadLayout.EdgingWidth, RoadLayout.BrickHeight, 0f),
            Brick = new Vector4(RoadLayout.BrickLength, RoadLayout.BrickWidth, RoadLayout.BrickPlay, 0f),
            ShadeToMap = shade.WorldToMap,
            Shade = shade.Settings,
            ShadeMiddle = shade.Middle,
        };

        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet* sets = stackalloc DescriptorSet[] { _uniforms.Write(frame.Slot, in uniforms), _resources.Set };

        SceneTarget.Begin(vk, cmd, extent, targets.Color, targets.Depth, clear: false, keepDepth: othersFollow);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 2, sets, 0, (uint*)null);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);

        // The road with its kerbs, then the flat strips beside it: a footpath and a row of bricks
        // on either side. Which is which the vertex shader tells from the number of the first vertex.
        vk.CmdDraw(cmd, PointsAcross * 2, PiecesAlong, 0, 0);
        uint firstVertex = PointsAcross * 2;
        for (int strip = 0; strip < 4; strip++, firstVertex += StripVertices)
        {
            bool wanted = strip < 2 ? layout.HasPaths : layout.HasEdging;
            if (wanted)
            {
                vk.CmdDraw(cmd, StripVertices, PiecesAlong, firstVertex, 0);
            }
        }

        SceneTarget.End(vk, cmd);
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        _resources.Dispose();
        _uniforms.Dispose();
    }
}
