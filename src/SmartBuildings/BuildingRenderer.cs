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
/// Everything that is drawn is a flat, four-cornered face out of one list on the GPU. A frame
/// costs one small draw call for each building in view, nearest first, and no work at all for the
/// others; what makes a face a brick wall - every brick, every joint - happens in the fragment
/// shader, from where the pixel lies in the wall.
/// </para>
/// <para>
/// When the estate changes, the faces of the buildings it still has stay where they are in that
/// list; only a new building's are written, into room no frame is reading, and nothing waits.
/// A piece put down in a town costs the sending of its own corner of it.
/// </para>
/// </summary>
public sealed unsafe class BuildingRenderer : IDisposable
{
    /// <summary>Vertices of a face: its four corners, as a strip.</summary>
    private const uint CornersOfAFace = 4;

    /// <summary>
    /// Vertices of a shaped piece - a roof tile: so many strips across it and rows along it, two
    /// three-cornered pieces to each (PIECE_ACROSS and PIECE_ROWS in <c>Shaders/include/tile_shape.glsl</c>).
    /// </summary>
    private const uint CornersOfAPiece = 24 * 4 * 6;

    /// <summary>A building further from the shade map than this many times its height casts no shadow into it worth drawing.</summary>
    private const float ShadowLength = 6f;

    /// <summary>How much of what is behind it a piece hides while it is only shown, not built.</summary>
    private const float PreviewCover = 0.70f;

    /// <summary>How much nearer than it is such a piece is drawn, in the smallest steps of depth there are: about a millimetre a few metres away.</summary>
    private const float PreviewNearer = -60f;

    /// <summary>
    /// How far from the camera a building's shaped pieces are still drawn (m). Beyond it a roof is
    /// the deck under its tiles, which is their colour: a tile is a few centimetres of relief, and
    /// at this distance less than a pixel of it.
    /// </summary>
    private const float PieceReach = 140f;

    /// <summary>How far from the camera the map of what is overhead reaches (m). A texel is twice this over the map's size: 6 cm.</summary>
    private const float OverheadReach = 64f;

    /// <summary>The height the buildings are looked down on from for that map (m): above anything built.</summary>
    private const float OverheadFrom = 400f;

    private readonly VulkanContext _ctx;
    private readonly UniformBlock<BuildingUniforms> _uniforms;
    private readonly UniformBlock<BuildingUniforms> _previewUniforms;
    private readonly BuildingResources _resources;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;
    private readonly Pipeline _previewPipeline;
    private readonly Pipeline _piecePipeline;
    private readonly Pipeline _piecePreviewPipeline;
    private readonly Pipeline _glassPipeline;
    private readonly PipelineLayout _shadeLayout;
    private readonly Pipeline _shadePipeline;
    private readonly Pipeline _overheadPipeline;

    /// <summary>Faces the list on the GPU has room for to begin with.</summary>
    private const int FirstRoom = 4096;

    /// <summary>A building as the list on the GPU has it: told by itself and by what its faces followed from.</summary>
    private readonly record struct Kept(Building Of, MaterialTable Materials, int Seed)
    {
        public bool Equals(Kept other) => ReferenceEquals(Of, other.Of) && ReferenceEquals(Materials, other.Materials) && Seed == other.Seed;

        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Of) ^ Seed;
    }

    private readonly Dictionary<Kept, (int First, int Count)> _kept = [];   // where each building's faces are in that list
    private readonly List<(int First, int Count)> _room = [];               // what is free in it, in order
    private readonly List<(int First, int Count, long Since)> _leaving = []; // what was given up, and at which frame: free once no frame reads it
    private int[] _firstOnGpu = [];   // for each lot of the estate, where its faces begin in the list
    private long _frames;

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
        _resources.Reserve(FirstRoom);
        _room.Add((0, _resources.Capacity));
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

        // The same again, laid over what is there instead of replacing it: for a piece that is only
        // shown. It is drawn a hair nearer than it is, so that where it lies in the very plane of
        // something built - the end of a wall it would join, the edge of a slab - it is the piece that shows.
        _previewPipeline = PipelineFactory.CreateGraphics(
            ctx, _layout, vertex, fragment,
            inScene with { AlphaBlend = true, DepthBiasConstant = PreviewNearer, DepthBiasSlope = -1f });

        // What is not flat - roof tiles - is drawn from the same list by shaders that make a small mesh of each piece.
        byte[] pieceVertex = BuildingShaders.Load("tile.vert.spv");
        byte[] pieceFragment = BuildingShaders.Load("tile.frag.spv");
        GraphicsPipelineOptions pieces = inScene with { Topology = PrimitiveTopology.TriangleList };
        _piecePipeline = PipelineFactory.CreateGraphics(ctx, _layout, pieceVertex, pieceFragment, pieces);
        _piecePreviewPipeline = PipelineFactory.CreateGraphics(
            ctx, _layout, pieceVertex, pieceFragment, pieces with { AlphaBlend = true, DepthBiasConstant = PreviewNearer, DepthBiasSlope = -1f });

        // Glass: flat faces again, laid over what is behind them - last of all, when everything they could be in front of is there.
        _glassPipeline = PipelineFactory.CreateGraphics(ctx, _layout, vertex, BuildingShaders.Load("glass.frag.spv"), inScene with { AlphaBlend = true });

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

        // And what roofs, from straight above, in depth only: for the map of what is overhead.
        _overheadPipeline = PipelineFactory.CreateGraphics(
            ctx, _shadeLayout, BuildingShaders.Load("wall_overhead.vert.spv"), fragmentSpirv: default,
            new GraphicsPipelineOptions { Topology = PrimitiveTopology.TriangleStrip, DepthFormat = SolidShadows.DepthFormat });
    }

    /// <summary>
    /// The buildings that are drawn. Setting another estate sends the GPU the faces of the
    /// buildings it has not got; those of the buildings it had already stay as they are. Nothing
    /// waits, unless the list has to be made longer.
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

            GiveBackRoom();

            // The buildings there were that the new estate has too keep their places.
            ReadOnlySpan<Lot> lots = value.Lots;
            var kept = new Dictionary<Kept, (int First, int Count)>(lots.Length);
            _firstOnGpu = new int[lots.Length];
            for (int i = 0; i < lots.Length; i++)
            {
                var key = new Kept(lots[i].Of, value.Materials, lots[i].Seed);
                if (kept.TryGetValue(key, out (int First, int Count) place) || (_kept.Remove(key, out place) && place.Count == lots[i].FaceCount))
                {
                    kept[key] = place;
                    _firstOnGpu[i] = place.First;
                }
                else
                {
                    _firstOnGpu[i] = -1;
                }
            }

            // What is left of the old ones goes, when the frames that may still draw it are done.
            foreach ((int first, int count) in _kept.Values)
            {
                _leaving.Add((first, count, _frames));
            }

            _kept.Clear();
            foreach ((Kept key, (int First, int Count) place) in kept)
            {
                _kept[key] = place;
            }

            // The new ones are written into room nothing reads.
            for (int i = 0; i < lots.Length; i++)
            {
                if (_firstOnGpu[i] < 0)
                {
                    int first = TakeRoom(lots[i].FaceCount);
                    _resources.Write(first, lots[i].Faces);
                    _kept[new Kept(lots[i].Of, value.Materials, lots[i].Seed)] = (first, lots[i].FaceCount);
                    _firstOnGpu[i] = first;
                }
            }

            _estate = value;
            _brickworks = BrickworkTable.Of(value);
            _distance = new float[lots.Length];
            _order = new int[lots.Length];
        }
    }

    /// <summary>Finds room for so many faces in the list on the GPU, making the list longer if there is none.</summary>
    private int TakeRoom(int faces)
    {
        for (int i = 0; i < _room.Count; i++)
        {
            (int first, int count) = _room[i];
            if (count >= faces)
            {
                if (count == faces)
                {
                    _room.RemoveAt(i);
                }
                else
                {
                    _room[i] = (first + faces, count - faces);
                }

                return first;
            }
        }

        // No room: a longer list. That has to wait for the frames being drawn - after which
        // everything that was given up is free at once.
        _ctx.WaitIdle();
        int had = _resources.Capacity;
        _resources.Reserve(Math.Max(had * 2, had + faces));
        FreeRoom(had, _resources.Capacity - had);
        foreach ((int first, int count, _) in _leaving)
        {
            FreeRoom(first, count);
        }

        _leaving.Clear();
        return TakeRoom(faces);
    }

    /// <summary>Makes free the room that was given up long enough ago for no frame to be reading it.</summary>
    private void GiveBackRoom()
    {
        int done = 0;
        while (done < _leaving.Count && _frames - _leaving[done].Since > FrameLoop.SlotCount)
        {
            FreeRoom(_leaving[done].First, _leaving[done].Count);
            done++;
        }

        _leaving.RemoveRange(0, done);
    }

    /// <summary>Puts a stretch of the list back among the free ones, joined to its neighbours.</summary>
    private void FreeRoom(int first, int count)
    {
        int at = 0;
        while (at < _room.Count && _room[at].First < first)
        {
            at++;
        }

        _room.Insert(at, (first, count));
        if (at + 1 < _room.Count && _room[at].First + _room[at].Count == _room[at + 1].First)
        {
            _room[at] = (_room[at].First, _room[at].Count + _room[at + 1].Count);
            _room.RemoveAt(at + 1);
        }

        if (at > 0 && _room[at - 1].First + _room[at - 1].Count == _room[at].First)
        {
            _room[at - 1] = (_room[at - 1].First, _room[at - 1].Count + _room[at].Count);
            _room.RemoveAt(at);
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
        for (int i = 0; i < lots.Length; i++)
        {
            Lot lot = lots[i];
            Vector2 nearest = Vector2.Clamp(shade.Centre, new Vector2(lot.Min.X, lot.Min.Z), new Vector2(lot.Max.X, lot.Max.Z));
            if (Vector2.Distance(nearest, shade.Centre) < shade.Reach + ShadowLength * lot.Max.Y && lot.FlatCount > 0)
            {
                // (Its flat faces only: a roof's tiles lie on a deck that is flat, and that casts the roof's shade.)
                vk.CmdDraw(cmd, CornersOfAFace, (uint)lot.FlatCount, 0, (uint)_firstOnGpu[i]);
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
        _frames++;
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

        (Matrix4x4 overheadToMap, Vector4 overhead) = RecordOverhead(in frame, camera);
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
            OverheadToMap = overheadToMap,
            Overhead = overhead,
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
        bool anyPieces = false, anyGlass = false;
        for (int i = 0; i < inView; i++)
        {
            Lot lot = lots[_order[i]];
            anyPieces |= lot.Pieces > 0;
            anyGlass |= lot.Glass > 0;
            if (lot.FlatCount > 0)
            {
                vk.CmdDraw(cmd, CornersOfAFace, (uint)lot.FlatCount, 0, (uint)_firstOnGpu[_order[i]]);
            }
        }

        if (anyPieces)
        {
            // The shaped pieces, which come after a building's flat faces in the list.
            vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _piecePipeline);
            for (int i = 0; i < inView; i++)
            {
                Lot lot = lots[_order[i]];
                if (lot.Pieces > 0 && _distance[i] < PieceReach * PieceReach)
                {
                    vk.CmdDraw(cmd, CornersOfAPiece, (uint)lot.Pieces, 0, (uint)(_firstOnGpu[_order[i]] + lot.FlatCount + lot.Glass));
                }
            }
        }

        if (anyGlass)
        {
            // The glass, the furthest first: each pane over whatever is behind it, other panes included.
            vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _glassPipeline);
            for (int i = inView - 1; i >= 0; i--)
            {
                Lot lot = lots[_order[i]];
                if (lot.Glass > 0)
                {
                    vk.CmdDraw(cmd, CornersOfAFace, (uint)lot.Glass, 0, (uint)(_firstOnGpu[_order[i]] + lot.FlatCount));
                }
            }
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
            sets[1] = _resources.SetPreview(frame.Slot, preview.Lots[0].Faces);
            vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 2, sets, 0, (uint*)null);
            Lot shown = preview.Lots[0];
            if (shown.FlatCount > 0)
            {
                vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _previewPipeline);
                vk.CmdDraw(cmd, CornersOfAFace, (uint)shown.FlatCount, 0, 0);
            }

            if (shown.Pieces > 0)
            {
                vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _piecePreviewPipeline);
                vk.CmdDraw(cmd, CornersOfAPiece, (uint)shown.Pieces, 0, (uint)(shown.FlatCount + shown.Glass));
            }

            if (shown.Glass > 0)
            {
                vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _glassPipeline);
                vk.CmdDraw(cmd, CornersOfAFace, (uint)shown.Glass, 0, (uint)shown.FlatCount);
            }
        }

        SceneTarget.End(vk, cmd);
    }

    /// <summary>
    /// Draws what roofs the buildings round the camera - their slabs, the undersides of their
    /// stairs - as seen from straight above, in depth only, into the map of what is overhead
    /// (<c>Shaders/wall_overhead.vert</c>, <c>include/building_light.glsl</c>): under a roof a room
    /// is not lit by the sky. Call before the scene is begun.
    /// </summary>
    /// <returns>World to the map's clip space, and the numbers the shaders want with it.</returns>
    private (Matrix4x4 ToMap, Vector4 Settings) RecordOverhead(in Frame frame, Camera camera)
    {
        // A square of ground round the camera, moved in whole texels so that the edges of roofs do not crawl.
        float texel = 2f * OverheadReach / BuildingResources.OverheadSize;
        Vector2 centre = new(MathF.Floor(camera.Position.X / texel) * texel, MathF.Floor(camera.Position.Z / texel) * texel);
        // (From as far over the camera as it looks down past it: on land the buildings stand where the land does.)
        float from = camera.Position.Y + OverheadFrom;
        Matrix4x4 view = Matrix4x4.CreateLookAt(new Vector3(centre.X, from, centre.Y), new Vector3(centre.X, from - 1f, centre.Y), -Vector3.UnitZ);
        Matrix4x4 worldToMap = view * Matrix4x4.CreateOrthographic(2f * OverheadReach, 2f * OverheadReach, 1f, 2f * OverheadFrom);

        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        GpuImage map = _resources.Overhead;
        map.Transition(cmd, ImageLayout.DepthStencilAttachmentOptimal);
        SceneTarget.Begin(vk, cmd, new Extent2D(BuildingResources.OverheadSize, BuildingResources.OverheadSize), color: null, map, clear: true, keepDepth: true);

        DescriptorSet resources = _resources.Set;
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _overheadPipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _shadeLayout, 1, 1, &resources, 0, (uint*)null);
        vk.CmdPushConstants(cmd, _shadeLayout, ShaderStageFlags.VertexBit, 0, (uint)sizeof(Matrix4x4), &worldToMap);
        ReadOnlySpan<Lot> lots = _estate.Lots;
        for (int i = 0; i < lots.Length; i++)
        {
            Lot lot = lots[i];
            if (lot.Max.X > centre.X - OverheadReach && lot.Min.X < centre.X + OverheadReach
                && lot.Max.Z > centre.Y - OverheadReach && lot.Min.Z < centre.Y + OverheadReach && lot.FlatCount > 0)
            {
                vk.CmdDraw(cmd, CornersOfAFace, (uint)lot.FlatCount, 0, (uint)_firstOnGpu[i]);
            }
        }

        SceneTarget.End(vk, cmd);
        map.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        return (worldToMap, new Vector4(centre, OverheadReach, 1f));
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
        vk.DestroyPipeline(_ctx.Device, _overheadPipeline, null);
        vk.DestroyPipeline(_ctx.Device, _shadePipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _shadeLayout, null);
        vk.DestroyPipeline(_ctx.Device, _glassPipeline, null);
        vk.DestroyPipeline(_ctx.Device, _piecePreviewPipeline, null);
        vk.DestroyPipeline(_ctx.Device, _piecePipeline, null);
        vk.DestroyPipeline(_ctx.Device, _previewPipeline, null);
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        _resources.Dispose();
        _previewUniforms.Dispose();
        _uniforms.Dispose();
    }
}
