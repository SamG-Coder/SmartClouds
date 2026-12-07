using System.Numerics;
using Silk.NET.Vulkan;
using SmartEarth.Ground;
using SmartEarth.Rendering;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;

namespace SmartEarth;

/// <summary>
/// The sky as the earth needs it: three images that whoever draws the sky hands over each frame
/// (described in <c>Shaders/include/earth_light.glsl</c>). The earth knows nothing else about the sky.
/// </summary>
/// <param name="Image">The sky as the camera sees it: radiance for every pixel of the screen.</param>
/// <param name="SunOnGround">Top-down map of the sunlight arriving on the ground, cloud shadows included.</param>
/// <param name="SkyOnGround">Top-down map of the light arriving on the ground from the rest of the sky.</param>
/// <param name="LightCentre">World position (x, z) of the middle of the two maps, in metres.</param>
/// <param name="LightSize">Length of the maps' side in metres.</param>
public readonly record struct SkyOverEarth(
    GpuImage Image, GpuImage SunOnGround, GpuImage SkyOnGround, Vector2 LightCentre, float LightSize);

/// <summary>
/// The earth as a module: draws the ground that has been worked (<see cref="Earth"/>) - holes,
/// heaps, raked beds - into a scene the lawn has started, and keeps the picture of that ground
/// which tells the lawn where it is gone.
/// <para>Each frame, in order:</para>
/// <list type="number">
/// <item><see cref="Prepare"/> - before anything is drawn: sends the GPU whatever ground changed or came into reach, and lists what is in view.</item>
/// <item><see cref="RecordShade"/> - the ground as the sun sees it, into the map of the shade of solid things.</item>
/// <item><see cref="Record"/> - the ground into the scene, after the lawn.</item>
/// </list>
/// Nothing of the look of earth is stored: the mesh is a grid lifted to the ground's height, and
/// every crumb, clod, root and stone is made in the shaders from where it lies.
/// </summary>
public sealed unsafe class EarthRenderer : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly UniformBlock<EarthUniforms> _uniforms;
    private readonly EarthMap _map;
    private readonly EarthBlocks _blocks;
    private readonly EarthResources _resources;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;
    private readonly Pipeline _lumpPipeline;
    private readonly Pipeline _shadePipeline;

    /// <summary>
    /// The clods and stones that stand on the ground as lumps of their own (<c>Shaders/earth_lumps.vert</c>):
    /// how many cells of their grid, and of the big ones', run along the side of the smallest block
    /// (SMALLEST_BLOCK over LUMP, and over BIG_LUMP, in <c>Shaders/include/earth_soil.glsl</c>).
    /// </summary>
    private const int LumpsAcross = 24, BigLumpsAcross = 8;

    /// <summary>Vertices of a lump of 8 flat faces, and of one of 32.</summary>
    private const uint CoarseLump = 24, FineLump = 96;

    /// <summary>
    /// The picture of the worked ground, for whoever grows the lawn: R = height of the surface above
    /// the level lawn (m), G = how much lawn is left (1 untouched, 0 bare), for points
    /// <see cref="Earth.Spacing"/> apart. It wraps every <see cref="MapSide"/> metres: the point at
    /// (x, z) is at x / MapSide + half a texel, likewise z. Sample it with <see cref="SamplerSet.LinearRepeat"/>.
    /// </summary>
    public GpuImage Map => _map.Image;

    /// <summary>Metres of ground the picture covers before it repeats.</summary>
    public const float MapSide = EarthMap.Side;

    /// <summary>Points along the side of the picture.</summary>
    public const int MapTexels = EarthMap.Texels;

    /// <summary>
    /// How far from the camera the picture is to be believed this frame (m): beyond that, and
    /// everywhere if this is 0, the ground is as it was. Set by <see cref="Prepare"/>.
    /// </summary>
    public float MapReach { get; private set; }

    /// <summary>How long the processor spent in the last <see cref="Prepare"/>: bringing the picture up to date and listing the blocks.</summary>
    public TimeSpan PrepareTime { get; private set; }

    /// <summary>How many blocks of ground were drawn for the camera in the last frame.</summary>
    public int BlocksDrawn => (int)_blocks.View.Count;

    /// <param name="samples">Samples per pixel of the scene the earth will be drawn into.</param>
    /// <param name="shadeMap">The map of the shade of solid things (<see cref="SolidShadows.Map"/>).</param>
    public EarthRenderer(VulkanContext ctx, SampleCountFlags samples, in SkyOverEarth sky, GpuImage shadeMap)
    {
        _ctx = ctx;
        _uniforms = new UniformBlock<EarthUniforms>(ctx);
        _map = new EarthMap(ctx);
        _blocks = new EarthBlocks(ctx);
        _resources = new EarthResources(ctx, _map, _blocks, in sky, shadeMap);

        // One layout for both pipelines; the shade pass has the matrix of the sun's view as push constants.
        _layout = PipelineFactory.CreateLayout(
            ctx, ShaderStageFlags.VertexBit, (uint)sizeof(Matrix4x4), _uniforms.Layout, _resources.Layout);

        // Where lawn is left, earth shows through it by alpha to coverage: a ragged edge and no hard line.
        _pipeline = PipelineFactory.CreateGraphics(
            ctx, _layout, EarthShaders.Load("earth.vert.spv"), EarthShaders.Load("earth.frag.spv"),
            new GraphicsPipelineOptions
            {
                Topology = PrimitiveTopology.TriangleStrip,
                ColorFormat = SceneTargets.ColorFormat,
                DepthFormat = SceneTargets.DepthFormat,
                Samples = samples,
                AlphaToCoverage = true,
            });

        // The clods and stones that stand on it: solid lumps, three vertices to a face.
        _lumpPipeline = PipelineFactory.CreateGraphics(
            ctx, _layout, EarthShaders.Load("earth_lumps.vert.spv"), EarthShaders.Load("earth_lumps.frag.spv"),
            new GraphicsPipelineOptions
            {
                ColorFormat = SceneTargets.ColorFormat,
                DepthFormat = SceneTargets.DepthFormat,
                Samples = samples,
            });

        _shadePipeline = PipelineFactory.CreateGraphics(
            ctx, _layout, EarthShaders.Load("earth_shade.vert.spv"), fragmentSpirv: default,
            new GraphicsPipelineOptions
            {
                Topology = PrimitiveTopology.TriangleStrip,
                DepthFormat = SolidShadows.DepthFormat,
                DepthBiasSlope = SolidShadows.DepthBiasSlope,
            });
    }

    /// <summary>Points the earth at the sky's images again after they were recreated (a resize). The device must be idle.</summary>
    public void SetSky(in SkyOverEarth sky) => _resources.SetSky(in sky);

    /// <summary>
    /// Brings the GPU's picture of the ground up to date and decides what of it is drawn. Call
    /// once a frame before any pass is begun: it records into the frame's command buffer.
    /// </summary>
    /// <param name="earth">The ground, or null for ground nobody has touched.</param>
    /// <param name="aspect">Width of the picture over its height.</param>
    public void Prepare(in Frame frame, Earth? earth, Camera camera, float aspect)
    {
        if (earth is null || earth.ChunkCount == 0)
        {
            MapReach = 0f;
            PrepareTime = default;
            _blocks.Clear();
            return;
        }

        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        _map.Update(in frame, earth, new Vector2(camera.Position.X, camera.Position.Z));
        MapReach = _map.Squares.Length > 0 ? EarthMap.Reach : 0f;
        Matrix4x4 viewProjection = camera.ViewProjection(aspect);
        _blocks.Select(frame.Slot, _map, camera.Position, in viewProjection);
        PrepareTime = System.Diagnostics.Stopwatch.GetElapsedTime(began);

        // What the shade pass needs of the uniforms; Record writes them all.
        EarthUniforms uniforms = new()
        {
            ViewProjection = viewProjection,
            Camera = new Vector4(camera.Position, 0f),
            Map = new Vector4(MapReach, 0f, 0f, 0f),
        };
        _uniforms.Write(frame.Slot, in uniforms);
    }

    /// <summary>
    /// Draws the worked ground into the map of the shade of solid things. Call between
    /// <see cref="SolidShadows.Begin"/> and <see cref="SolidShadows.End"/>, after <see cref="Prepare"/>.
    /// </summary>
    /// <returns>True if anything was drawn.</returns>
    public bool RecordShade(in Frame frame, in SolidShade shade)
    {
        (uint first, uint count) = _blocks.Shade;
        if (count == 0 || !shade.Cast)
        {
            return false;
        }

        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        Matrix4x4 worldToMap = shade.WorldToMap;
        DescriptorSet* sets = stackalloc DescriptorSet[] { _uniforms.Set(frame.Slot), _resources.Set(frame.Slot) };
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _shadePipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 2, sets, 0, (uint*)null);
        vk.CmdPushConstants(cmd, _layout, ShaderStageFlags.VertexBit, 0, (uint)sizeof(Matrix4x4), &worldToMap);
        vk.CmdDraw(cmd, EarthBlocks.VerticesPerBlock, count, 0, first);
        return true;
    }

    /// <summary>
    /// Adds the worked ground to a scene that has been started in the same frame (by the lawn,
    /// which leaves its own ground out wherever <see cref="Map"/> says the lawn is not whole).
    /// </summary>
    /// <param name="sky">This frame's sky. Its images must be the ones last given to the constructor or <see cref="SetSky"/>.</param>
    /// <param name="shade">This frame's shade of solid things.</param>
    /// <param name="othersFollow">True if something else is drawn into the scene after the earth, and needs its depth.</param>
    public void Record(
        in Frame frame, SceneTargets targets, Camera camera, Sun sun, in SkyOverEarth sky, in SolidShade shade, bool othersFollow = false)
    {
        (uint first, uint count) = _blocks.View;
        if (count == 0)
        {
            return;
        }

        Extent2D extent = targets.Extent;
        float aspect = (float)extent.Width / extent.Height;
        EarthUniforms uniforms = new()
        {
            ViewProjection = camera.ViewProjection(aspect),
            Camera = new Vector4(camera.Position, 2f * MathF.Tan(camera.FovY * 0.5f) / extent.Height),
            Sun = new Vector4(sun.Direction, 0f),
            GroundLight = new Vector4(sky.LightCentre, 1f / sky.LightSize, 0f),
            Map = new Vector4(MapReach, 0f, 0f, 0f),
            ShadeToMap = shade.WorldToMap,
            Shade = shade.Settings,
            ShadeMiddle = shade.Middle,
        };

        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet* sets = stackalloc DescriptorSet[] { _uniforms.Write(frame.Slot, in uniforms), _resources.Set(frame.Slot) };

        SceneTarget.Begin(vk, cmd, extent, targets.Color, targets.Depth, clear: false, keepDepth: othersFollow);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 2, sets, 0, (uint*)null);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);
        vk.CmdDraw(cmd, EarthBlocks.VerticesPerBlock, count, 0, first);

        // On the ground near the camera, its clods and stones: on the smallest blocks every one,
        // on the next size only the big ones, and those with fewer faces.
        (uint nearest, uint nearestCount) = _blocks.Sized(0);
        (uint next, uint nextCount) = _blocks.Sized(1);
        if (nearestCount + nextCount > 0)
        {
            vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _lumpPipeline);
            DrawLumps(cmd, LumpsAcross, big: false, nearest, nearestCount, CoarseLump);
            DrawLumps(cmd, BigLumpsAcross, big: true, nearest, nearestCount, FineLump);
            DrawLumps(cmd, 2 * BigLumpsAcross, big: true, next, nextCount, CoarseLump);
        }

        SceneTarget.End(vk, cmd);
    }

    /// <summary>Draws the lumps of one kind on the blocks of one size: a lump to every cell of their grid, which the vertex shader leaves out if the cell has none.</summary>
    /// <param name="across">Cells of the lumps' grid along the side of a block of this size.</param>
    private void DrawLumps(CommandBuffer cmd, int across, bool big, uint firstBlock, uint blocks, uint vertices)
    {
        if (blocks == 0)
        {
            return;
        }

        Vector4 pass = new(across, big ? 1f : 0f, firstBlock, vertices == FineLump ? 1f : 0f);
        _ctx.Vk.CmdPushConstants(cmd, _layout, ShaderStageFlags.VertexBit, 0, (uint)sizeof(Vector4), &pass);
        _ctx.Vk.CmdDraw(cmd, vertices, blocks * (uint)(across * across), 0, 0);
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _lumpPipeline, null);
        vk.DestroyPipeline(_ctx.Device, _shadePipeline, null);
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        _resources.Dispose();
        _blocks.Dispose();
        _map.Dispose();
        _uniforms.Dispose();
    }
}
