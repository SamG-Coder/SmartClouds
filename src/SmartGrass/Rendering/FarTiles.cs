using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;
using SmartGrass.Lawn;

namespace SmartGrass.Rendering;

/// <summary>
/// The ground past where the lawn's blades are drawn every frame, drawn by the same passes, blade by
/// blade, into pictures that are kept (include/far_tiles.glsl shows them).
/// <para>
/// The ground there is cut into square tiles, each the larger the further it is from the camera, so
/// that every one takes up about as much of the view (<see cref="MostPixelsAcross"/>). Each is drawn
/// from where the camera is, into a picture of its own: the lawn's own blades on it, lit and shaded as
/// the lawn near is at the same size on the screen. The picture is compressed and kept in one large
/// image, the atlas, and shown warped to where the camera is now, until the camera sees its tile from
/// a way that is no longer nearly the same - further round than <see cref="MostTurn"/>, nearer or
/// further by <see cref="MostNearer"/> - or the sun has moved (<see cref="MostSunMove"/>); only then is
/// it drawn again. So a far tile is drawn seldom, the further off the seldomer, and a frame draws only
/// a few: those in view with no picture first, nearest first; then those whose pictures are furthest
/// out of date; then, with time to spare, those just out of view, ready for the camera turning.
/// </para>
/// <para>
/// A picture never takes another's place at once: it fades in over <see cref="FadeSeconds"/> from what
/// was shown there before - its tile's last picture, or the picture of the larger tile it was cut from,
/// or of the smaller ones it was made from, or the ground shaded without any (include/ground.glsl).
/// While a larger tile's picture is not drawn yet, the smaller ones it is made from stay.
/// </para>
/// </summary>
internal sealed unsafe class FarTiles : IDisposable
{
    /// <summary>Distance (m) from which the ground is shown from the pictures: where the lawn drawn every frame ends.</summary>
    public const float Start = GrassField.DrawDistance;

    /// <summary>The side of the smallest tile (m); each size is twice the one before.</summary>
    public const float Smallest = 1f;

    /// <summary>How many sizes of tile there are (include/far_tiles.glsl, FAR_SIZES).</summary>
    public const int Sizes = 8;

    /// <summary>Cells along a side of each size's table of tiles (include/far_tiles.glsl, FAR_TABLE).</summary>
    public const int TableSide = 64;

    /// <summary>
    /// How far (m) the tiles reach, from the eye: as far as the camera sees anything drawn (Camera.FarPlane),
    /// so that the ground shaded without pictures, which never quite matches them, is seen only past where
    /// everything is drawn, and over a tile while its picture is not drawn yet. Towards it they fade into that.
    /// </summary>
    public const float Farthest = 2000f;

    /// <summary>A picture's texels: fitted to its tile, so seldom square.</summary>
    public const int PictureWidth = 256, PictureHeight = 128;

    /// <summary>
    /// A tile is cut in four while it would take up more than this many of the screen's pixels across
    /// (its side over its nearest distance, in pixels): so that a picture's texels are a little finer
    /// than the screen's, at any field of view.
    /// </summary>
    private const float MostPixelsAcross = PictureWidth / 1.25f;

    /// <summary>
    /// The most pictures the atlas holds (include/far_tiles.glsl: farPictures): enough that the tiles
    /// all round the camera, near and far, and those of places it has just come from, are kept, and
    /// turning round or going back draws few again. Compressed, 4096 take 128 MB, and their depths 256 MB;
    /// half as many if the GPU cannot keep them compressed, and fewer if its images cannot be so large.
    /// </summary>
    public const int MostPictures = 4096;

    /// <summary>Pictures side by side in the atlas: rows of them below (each picture 256 x 128 texels).</summary>
    private const int MostColumns = 32;

    /// <summary>The most pictures drawn in one frame.</summary>
    public const int MostPerFrame = 24;

    /// <summary>
    /// A picture is drawn again once the camera sees its tile from further round than this (radians):
    /// the blades in it stand where the ground behind them is (the picture is put on the ground), and
    /// seen from a little to one side they would stand a little to one side of that.
    /// </summary>
    private const float MostTurn = 2f * MathF.PI / 180f;

    /// <summary>... or once it is this many times nearer or further than it was (its texels are then too coarse, or too fine).</summary>
    private const float MostNearer = 1.25f;

    /// <summary>... or once the sun has moved this far (radians).</summary>
    private const float MostSunMove = 1f * MathF.PI / 180f;

    /// <summary>How long a picture takes to fade in over what was shown there before (s).</summary>
    public const float FadeSeconds = 0.4f;

    /// <summary>
    /// About how many blades a frame draws into pictures (<see cref="FarTileLists.Instances"/>): a
    /// couple of milliseconds; and while tiles in view have no picture at all, more.
    /// </summary>
    private const long Budget = 1_500_000;
    private const long FillBudget = 5_000_000;

    /// <summary>The tallest anything grows on a far tile (m): GrassField's on land, with a little over.</summary>
    public const float TallestPlants = 0.6f;

    /// <summary>How far in front of a tile (m), for every metre the eye is above it, its plants are looked through to its ground: those in front stand in front of it.</summary>
    private const float SeenThrough = 0.3f;

    /// <summary>
    /// The angle of a pixel (radians) the lawn's levels of detail were made for: a 70 degree view
    /// 1125 pixels high. Where a pixel covers less (a narrower view, more pixels), a picture is drawn
    /// in as much detail as the lawn near is drawn where its pixels are as fine (<see cref="DetailScale"/>).
    /// </summary>
    public const float ReferencePixel = 1.2451e-3f;

    /// <summary>Samples per pixel a picture is drawn with: no more than four - its texels are already finer than the screen's pixels (measured: no different to the eye, and no cheaper with fewer).</summary>
    public static SampleCountFlags Samples(SampleCountFlags scene) => (SampleCountFlags)Math.Min((int)scene, 4);

    /// <summary>The far tiles' shadow map's side (texels): it covers one tile at a time.</summary>
    public const uint ShadowMapSize = 2048;

    /// <summary>
    /// The share of its distance a tile counts as at, for the detail it is drawn in - how thinned out its
    /// blades are, and how they are lit and shaded - with pixels of this angle: a picture is drawn as the
    /// lawn near would be drawn where it looks as far. (Thinned and lit so, far out, it matches pictures
    /// drawn in nearly full detail to within 3 in 255, measured.) The environment variable
    /// SMARTCORE_FAR_DETAIL sets the share instead: a small one draws them in nearly full detail - a
    /// reference to measure them against. Slow to fill.
    /// </summary>
    public static float DetailScale(float pixel) => Reference ? 0.08f : DetailOverride ?? Math.Clamp(pixel / ReferencePixel, 0.05f, 4f);

    /// <summary>
    /// True (the environment variable SMARTCORE_FAR_REFERENCE) to draw every far tile as the lawn near
    /// would be drawn live if it were there: every blade at nearly its full number, every shadow from
    /// a shadow map - the reference the far tiles are measured against. Slow to fill.
    /// </summary>
    public static readonly bool Reference = Environment.GetEnvironmentVariable("SMARTCORE_FAR_REFERENCE") is { Length: > 0 };


    private static readonly float? DetailOverride =
        float.TryParse(Environment.GetEnvironmentVariable("SMARTCORE_FAR_DETAIL"), NumberStyles.Float, CultureInfo.InvariantCulture, out float given) ? given : null;

    // ---- The GPU's side: mirrors include/far_tiles.glsl ----

    [StructLayout(LayoutKind.Sequential)]
    private struct GpuPicture
    {
        public Matrix4x4 ViewProjection;
        public Vector4 Place;
        public int Size, X, Z, Spare;
        public int From0, From1, From2, From3;
        public Vector4 Fade;
        public Vector4 Eye;       // xyz = where it was drawn from, w = its near distance along its view (m)
        public Vector4 Forward;   // xyz = the way it looked, w = its far distance
    }

    private const int TableInts = Sizes * TableSide * TableSide;

    // ---- The tiles and their pictures ----

    /// <summary>A tile: its size, and where it is in whole tiles of that size.</summary>
    internal readonly record struct Key(int Size, int X, int Z)
    {
        public float Side => Smallest * (1 << Size);
        public Vector2 Min => new Vector2(X, Z) * Side;
        public Vector2 Max => new Vector2(X + 1, Z + 1) * Side;
        public Key Parent => new(Size + 1, X >> 1, Z >> 1);

        /// <summary>One of the four it is cut into: 0 to 3, x first.</summary>
        public Key Child(int n) => new(Size - 1, 2 * X + (n & 1), 2 * Z + (n >> 1));
    }

    private sealed class Picture
    {
        public Key Key;
        public int Slot;
        public Vector3 Eye;
        public Vector3 Forward;
        public float Near, Far;
        public Vector3 ToSun;
        public Matrix4x4 ViewProjection;
        public int LastShown;

        /// <summary>When it started fading in (s), and what it fades in from, a quarter of its tile at a time: a picture's slot, or -1 for the ground without one.</summary>
        public double FadeStart;
        public readonly int[] From = [-1, -1, -1, -1];
    }

    /// <summary>A tile's ground: how high it lies (m), lowest and highest; or not known.</summary>
    private readonly record struct Ground(float Low, float High, bool Known);

    /// <summary>
    /// One picture to draw this frame: its tile; the camera it is drawn with - where from, which way, how
    /// far off its middle and how wide and high its view is (as tangents: x, y half the width and height,
    /// z, w the middle, to the right and up), its near and far distance along its view (m); and the
    /// stretch of ground whose plants it can see.
    /// </summary>
    /// <param name="Span">Tiles of lawn along a side of each entry its lawn is listed in (GrassField.CollectFarTile).</param>
    public readonly record struct Job(
        Key Tile, Vector3 Eye, Vector3 Right, Vector3 Up, Vector3 Forward, Vector4 Frustum, float Near, float Far, Matrix4x4 ViewProjection,
        Vector2 RegionMin, Vector2 RegionMax, uint Span);

    /// <summary>
    /// How many metres across from the camera the lawn is listed a block of tiles at a time, for each
    /// tile of lawn along the block's side: the land round the camera is known in squares whose samples
    /// lie further apart the further out they reach - at d metres, about d / 128 apart - so a block no
    /// wider than that loses nothing of it (GrassField.CollectFarTile).
    /// </summary>
    private const float AcrossPerSpan = 51.2f;

    /// <summary>The widest block of tiles of lawn listed as one (a power of two).</summary>
    private const int MostSpan = 32;

    private readonly VulkanContext _ctx;
    private readonly GpuBuffer[] _lists = new GpuBuffer[FrameLoop.SlotCount];
    private readonly SceneTargets _drawn;
    private readonly GpuImage _flat;
    private readonly GpuBuffer _blocks, _depths;
    private readonly DescriptorSetLayout _resolveLayout, _compressLayout;
    private readonly DescriptorSet _resolveSet, _compressSet;
    private readonly PipelineLayout _resolvePipelineLayout, _compressPipelineLayout;
    private readonly Pipeline _resolvePipeline, _compressPipeline;

    private readonly Dictionary<Key, Picture> _pictures = new();
    private readonly Picture?[] _bySlot;
    private readonly Stack<int> _freeSlots = new();
    private readonly List<(int Slot, double Until)> _retiring = [];
    private readonly List<Picture> _fading = [];
    private readonly Dictionary<Key, Ground> _ground = new();
    private readonly List<(Key Key, bool Quiet)> _leaves = [];
    private readonly List<(Key Key, float Order)> _wanted = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly int _columns;

    // What of each place in the atlas the GPU's lists hold: a place's version goes up whenever what is
    // there changes, and each frame slot's list is written again only where it holds an older one
    // (or while the picture there fades in).
    private readonly int[] _slotVersion;
    private readonly bool[] _inFade;
    private readonly int[][] _written = new int[FrameLoop.SlotCount][];
    private float _nearness = 4f;
    private int _frame;
    private double _now;

    /// <summary>All the pictures, side by side: compressed to BC6H (16 bytes for 16 texels) where the GPU can sample that, as every desktop GPU can.</summary>
    public GpuImage Atlas { get; }

    /// <summary>... and how far off the first thing each of their pixels shows is, as a share of each one's near to far distance (16 bits).</summary>
    public GpuImage DepthAtlas { get; }

    /// <summary>True if the atlas is compressed.</summary>
    public bool Compressed { get; }

    /// <summary>How many pictures the atlas holds.</summary>
    public int Capacity { get; }

    /// <summary>Where a picture is drawn before it goes into the atlas.</summary>
    public SceneTargets Target => _drawn;

    /// <summary>The list of tiles and pictures for a frame slot (include/far_tiles.glsl, FarTileList).</summary>
    public GpuBuffer List(int frameSlot) => _lists[frameSlot];

    /// <summary>True if any tile has a picture to show.</summary>
    public bool AnyShown { get; private set; }

    /// <summary>How many tiles there were round the camera this frame (in view or nearly), how many of them were in view, and how many pictures are kept.</summary>
    public (int Tiles, int InView, int Kept) Counts => (_leaves.Count, _seenCount, _pictures.Count);

    private int _seenCount;

    /// <summary>True if this frame some tile in view had no picture of its own yet.</summary>
    public bool AnyMissing { get; private set; }

    /// <summary>About how many blades may be drawn into pictures this frame (<see cref="FarTileLists.Instances"/>).</summary>
    public long BudgetNow { get; private set; }

    public FarTiles(VulkanContext ctx, SampleCountFlags samples)
    {
        _ctx = ctx;
        Compressed = ctx.SupportsBlockCompression;
        int largest = (int)Math.Min(ctx.MaxImageDimension2D, 16384u);
        _columns = Math.Min(MostColumns, largest / PictureWidth);
        int rows = Math.Min((Compressed ? MostPictures : MostPictures / 2) / _columns, largest / PictureHeight);
        Capacity = _columns * rows;
        _bySlot = new Picture?[Capacity];
        _slotVersion = new int[Capacity];
        _inFade = new bool[Capacity];
        for (int slot = 0; slot < _written.Length; slot++)
        {
            _written[slot] = new int[Capacity];
            Array.Fill(_written[slot], -1);
        }

        Atlas = new GpuImage(
            ctx, new Extent3D((uint)(_columns * PictureWidth), (uint)(rows * PictureHeight), 1), Compressed ? Format.BC6HUfloatBlock : Format.R16G16B16A16Sfloat,
            ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit);
        DepthAtlas = new GpuImage(
            ctx, new Extent3D((uint)(_columns * PictureWidth), (uint)(rows * PictureHeight), 1), Format.R16Unorm,
            ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit);
        _drawn = new SceneTargets(ctx, new Extent2D(PictureWidth, PictureHeight), samples, sampledDepth: true);
        _flat = new GpuImage(
            ctx, new Extent3D(PictureWidth, PictureHeight, 1), Format.R16G16B16A16Sfloat,
            ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit | ImageUsageFlags.TransferSrcBit);
        _blocks = new GpuBuffer(ctx, (ulong)(PictureWidth / 4 * (PictureHeight / 4) * 16), BufferUsageFlags.StorageBufferBit | BufferUsageFlags.TransferSrcBit, BufferMemory.GpuOnly);
        _depths = new GpuBuffer(ctx, (ulong)(PictureWidth * PictureHeight * 2), BufferUsageFlags.StorageBufferBit | BufferUsageFlags.TransferSrcBit, BufferMemory.GpuOnly);

        ulong bytes = (ulong)(TableInts * sizeof(int) + Capacity * sizeof(GpuPicture));
        for (int slot = 0; slot < _lists.Length; slot++)
        {
            _lists[slot] = new GpuBuffer(ctx, bytes, BufferUsageFlags.StorageBufferBit);
            _lists[slot].Bytes.Clear();
        }

        for (int slot = Capacity - 1; slot >= 0; slot--)
        {
            _freeSlots.Push(slot);
        }

        // (Nothing in the atlas is looked at before its picture is put there.)
        CommandBuffer cmd = ctx.BeginImmediate();
        Atlas.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        DepthAtlas.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _drawn.Color.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _drawn.Depth.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _flat.Transition(cmd, ImageLayout.General);
        ctx.SubmitImmediate(cmd);

        // A picture drawn: its samples averaged into one colour a pixel, and how far off each pixel's first thing is ...
        _resolveLayout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.ComputeBit));
        _resolveSet = Descriptors.Allocate(ctx, _resolveLayout);
        Descriptors.WriteSampledImage(ctx, _resolveSet, 0, _drawn.Color, ctx.Samplers.NearestClamp);
        Descriptors.WriteSampledImage(ctx, _resolveSet, 1, _drawn.Depth, ctx.Samplers.NearestClamp);
        Descriptors.WriteStorageImage(ctx, _resolveSet, 2, _flat);
        Descriptors.WriteStorageBuffer(ctx, _resolveSet, 3, _depths);
        _resolvePipelineLayout = PipelineFactory.CreateLayout(ctx, ShaderStageFlags.ComputeBit, 4 * sizeof(int), _resolveLayout);
        _resolvePipeline = PipelineFactory.CreateCompute(ctx, _resolvePipelineLayout, LawnShaders.Load("far_resolve.comp.spv"));

        // ... and those compressed, block by block.
        _compressLayout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.ComputeBit));
        _compressSet = Descriptors.Allocate(ctx, _compressLayout);
        Descriptors.WriteSampledImage(ctx, _compressSet, 0, _flat, ctx.Samplers.NearestClamp);
        Descriptors.WriteStorageBuffer(ctx, _compressSet, 1, _blocks);
        _compressPipelineLayout = PipelineFactory.CreateLayout(ctx, ShaderStageFlags.ComputeBit, 2 * sizeof(int), _compressLayout);
        _compressPipeline = PipelineFactory.CreateCompute(ctx, _compressPipelineLayout, LawnShaders.Load("far_compress.comp.spv"));
    }

    // ---- Planning: which tiles there are, and which to draw ----

    /// <summary>
    /// Works out this frame's tiles round the camera, and which of them are to be drawn, the most
    /// wanted first. The caller draws as many of <paramref name="jobs"/> as <see cref="BudgetNow"/>
    /// allows, calling <see cref="Drawn"/> after each, then <see cref="EndDrawing"/>.
    /// </summary>
    /// <param name="aroundView">A wider view than the camera's: the tiles in it but out of view are drawn too, when there is time to spare.</param>
    /// <param name="pixel">The angle one pixel of the screen covers (radians).</param>
    public void Plan(Vector3 eye, in Matrix4x4 viewProjection, in Matrix4x4 aroundView, float pixel, Vector3 toSun, ILawnLand? land, List<Job> jobs)
    {
        _frame++;
        _now = _clock.Elapsed.TotalSeconds;
        jobs.Clear();
        _leaves.Clear();
        _wanted.Clear();
        Settle();

        // The tiles in view, or nearly: cut in four, from the largest down, while near.
        var inView = new Frustum(in viewProjection);
        var around = new Frustum(in aroundView);
        _nearness = Math.Clamp(1f / (MostPixelsAcross * pixel), 2f, 64f);
        float top = Smallest * (1 << (Sizes - 1));
        Vector2 spot = new(eye.X, eye.Z);
        int x0 = (int)MathF.Floor((spot.X - Farthest) / top), x1 = (int)MathF.Floor((spot.X + Farthest) / top);
        int z0 = (int)MathF.Floor((spot.Y - Farthest) / top), z1 = (int)MathF.Floor((spot.Y + Farthest) / top);
        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Visit(new Key(Sizes - 1, x, z), eye, in around, land, quiet: false);
            }
        }

        bool anyMissing = false;
        _seenCount = 0;
        foreach ((Key key, bool quiet) in _leaves)
        {
            Ground ground = GroundOf(key, land);
            Vector2 min = key.Min, max = key.Max;
            Vector3 middle = new(0.5f * (min.X + max.X), 0.5f * (ground.Low + ground.High), 0.5f * (min.Y + max.Y));
            float distance = Vector3.Distance(eye, middle);
            bool seen = inView.Sees(new Vector3(min.X, ground.Low - 1f, min.Y), new Vector3(max.X, ground.High + 1f, max.Y));
            _seenCount += seen ? 1 : 0;
            if (!_pictures.TryGetValue(key, out Picture? picture))
            {
                // In view, nearest first; then those just out of it. (Not one the larger tile it is part of is being made from.)
                if (!quiet)
                {
                    anyMissing |= seen;
                    _wanted.Add((key, (seen ? -2e6f : -1e6f) + distance));
                }

                continue;
            }

            if (seen)
            {
                picture.LastShown = _frame;
            }

            // How far out of date it is: 1 is as far as it may be.
            float turn = Angle(middle - picture.Eye, middle - eye) / MostTurn;
            float nearer = MathF.Abs(MathF.Log(distance / MathF.Max(Vector3.Distance(picture.Eye, middle), 1e-3f))) / MathF.Log(MostNearer);
            float sun = Angle(picture.ToSun, toSun) / MostSunMove;
            float stale = MathF.Max(turn, MathF.Max(nearer, sun));
            if (stale > 1f && seen)
            {
                _wanted.Add((key, -stale));
            }
        }

        BudgetNow = anyMissing ? FillBudget : Budget;
        AnyMissing = anyMissing;
        _wanted.Sort((a, b) => a.Order.CompareTo(b.Order));
        foreach ((Key key, _) in _wanted)
        {
            if (jobs.Count >= MostPerFrame)
            {
                break;
            }

            if (MakeJob(key, GroundOf(key, land), eye) is Job job)
            {
                jobs.Add(job);
            }
        }
    }

    /// <summary>Lets go of the places of pictures that have been faded out of, and forgets fades that are over.</summary>
    private void Settle()
    {
        for (int n = _retiring.Count - 1; n >= 0; n--)
        {
            if (_retiring[n].Until <= _now)
            {
                int slot = _retiring[n].Slot;
                _bySlot[slot] = null;
                _slotVersion[slot]++;
                _freeSlots.Push(slot);
                _retiring.RemoveAt(n);
            }
        }

        for (int n = _fading.Count - 1; n >= 0; n--)
        {
            Picture picture = _fading[n];
            if (_now - picture.FadeStart >= FadeSeconds || _bySlot[picture.Slot] != picture)
            {
                // (Written once more, faded in all the way.)
                _inFade[picture.Slot] = false;
                _slotVersion[picture.Slot]++;
                _fading.RemoveAt(n);
            }
        }
    }

    /// <summary>
    /// Adds a tile, or the tiles it is cut into, to this frame's: cut while near - its nearest point,
    /// ground and plants, to the eye, wherever the eye is (high over it as well as across) - and while a
    /// tile that is no longer to be cut has no picture but the smaller ones do, those stay until it has one.
    /// </summary>
    /// <param name="quiet">True if it is one of those staying: it is shown, but no picture is drawn for it.</param>
    private void Visit(Key key, Vector3 eye, in Frustum around, ILawnLand? land, bool quiet)
    {
        Vector2 min = key.Min, max = key.Max;
        Vector2 spot = new(eye.X, eye.Z);
        if (Vector2.Distance(spot, Vector2.Clamp(spot, min, max)) > Farthest)
        {
            return;   // (beyond the tiles' reach even across: not worth knowing its ground)
        }

        Ground ground = GroundOf(key, land);
        if (!ground.Known)
        {
            return;   // not known yet: asked again next frame
        }

        // The box its ground and plants are in, and how near and how far from the eye that is.
        Vector3 low = new(min.X, ground.Low, min.Y), high = new(max.X, ground.High + TallestPlants, max.Y);
        float nearest = Vector3.Distance(eye, Vector3.Clamp(eye, low, high));
        if (nearest > Farthest)
        {
            return;
        }

        Vector3 apart = Vector3.Max(Vector3.Abs(eye - low), Vector3.Abs(eye - high));
        if (apart.Length() < Start)
        {
            return;   // all of it near enough to be drawn every frame
        }

        if (!around.Sees(low - Vector3.UnitY, high + Vector3.UnitY))
        {
            return;   // out of view: nothing to draw
        }

        bool cut = key.Size > 0 && nearest < _nearness * key.Side;
        bool waiting = key.Size > 0 && !cut && !_pictures.ContainsKey(key) && AnyChildPicture(key);
        if (!cut && !waiting)
        {
            _leaves.Add((key, quiet));
            return;
        }

        if (waiting && !quiet)
        {
            // It is wanted all the same, as if in view without a picture: its own replaces those it is made from.
            _wanted.Add((key, -2e6f + nearest));
        }

        for (int n = 0; n < 4; n++)
        {
            Visit(key.Child(n), eye, in around, land, quiet || waiting);
        }
    }

    private bool AnyChildPicture(Key key)
    {
        for (int n = 0; n < 4; n++)
        {
            if (_pictures.ContainsKey(key.Child(n)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>How high a tile's ground lies, from a few samples of the land over it (kept: the land does not change).</summary>
    private Ground GroundOf(Key key, ILawnLand? land)
    {
        if (land is null)
        {
            return new Ground(0f, 0f, true);
        }

        if (_ground.TryGetValue(key, out Ground known))
        {
            return known;
        }

        int samples = Math.Clamp((int)(key.Side / 8f) + 2, 3, 9);
        float low = float.MaxValue, high = float.MinValue;
        Vector2 min = key.Min;
        for (int j = 0; j < samples; j++)
        {
            for (int i = 0; i < samples; i++)
            {
                Vector2 at = min + new Vector2(i, j) * (key.Side / (samples - 1));
                int tx = (int)MathF.Floor(at.X / GrassField.TileSize), tz = (int)MathF.Floor(at.Y / GrassField.TileSize);
                if (!land.TryTile(tx, tz, out TileGround ground))
                {
                    return new Ground(0f, 0f, false);   // not known yet: asked again next frame
                }

                float height = ground.Height + ground.Slope.X * (at.X - tx * GrassField.TileSize) + ground.Slope.Y * (at.Y - tz * GrassField.TileSize);
                low = MathF.Min(low, height);
                high = MathF.Max(high, height);
            }
        }

        // (Between the samples the ground may rise or fall a little further.)
        float between = 0.15f * (high - low) + 0.05f * key.Side / (samples - 1);
        Ground made = new(low - between, high + between, true);
        _ground[key] = made;
        return made;
    }

    /// <summary>The camera a tile's picture is drawn with: from the eye, its view fitted round the tile.</summary>
    private static Job? MakeJob(Key key, Ground ground, Vector3 eye)
    {
        Vector2 min = key.Min, max = key.Max;
        Vector3 middle = new(0.5f * (min.X + max.X), 0.5f * (ground.Low + ground.High), 0.5f * (min.Y + max.Y));
        Vector3 forward = Vector3.Normalize(middle - eye);
        Vector3 right = Vector3.Cross(forward, Vector3.UnitY);

        // (Straight down on it from high over it: any level way will do for the picture's right.)
        right = right.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(right);
        Vector3 up = Vector3.Cross(right, forward);

        // What the picture must hold: the tile's ground, and the tallest plants on it.
        float left = float.MaxValue, rightmost = float.MinValue, bottom = float.MaxValue, topmost = float.MinValue;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new(
                (corner & 1) == 0 ? min.X : max.X,
                (corner & 2) == 0 ? ground.Low - 0.05f : ground.High + TallestPlants,
                (corner & 4) == 0 ? min.Y : max.Y);
            Vector3 offset = point - eye;
            float along = Vector3.Dot(offset, forward);
            if (along < 0.2f)
            {
                return null;
            }

            float x = Vector3.Dot(offset, right) / along, y = Vector3.Dot(offset, up) / along;
            left = MathF.Min(left, x);
            rightmost = MathF.Max(rightmost, x);
            bottom = MathF.Min(bottom, y);
            topmost = MathF.Max(topmost, y);
        }

        // (A texel's margin all round, so that the ground at the tile's very edge is inside.)
        float padX = (rightmost - left) * 1.5f / PictureWidth, padY = (topmost - bottom) * 1.5f / PictureHeight;
        left -= padX;
        rightmost += padX;
        bottom -= padY;
        topmost += padY;

        // The plants in front of the tile stand in front of its ground: low down, those as far in front as
        // the tallest are seen over the slant from the eye.
        Vector2 flatEye = new(eye.X, eye.Z);
        float flat = MathF.Max(Vector2.Distance(flatEye, Vector2.Clamp(flatEye, min, max)), 0.5f);
        float slant = MathF.Max((eye.Y - ground.Low) / flat, 0.02f);
        float inFront = Math.Clamp(SeenThrough / slant, 0.5f, 1.5f * key.Side);
        Vector2 across = flatEye - 0.5f * (min + max);
        Vector2 toEye = across.LengthSquared() > 1e-6f ? Vector2.Normalize(across) : Vector2.Zero;   // (none: straight over it)
        Vector2 regionMin = Vector2.Min(min, min + toEye * inFront) - new Vector2(0.5f);
        Vector2 regionMax = Vector2.Max(max, max + toEye * inFront) + new Vector2(0.5f);

        // Near and far: round all of that.
        float near = float.MaxValue, far = 0f;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new(
                (corner & 1) == 0 ? regionMin.X : regionMax.X,
                (corner & 2) == 0 ? ground.Low - 0.5f : ground.High + 1f,
                (corner & 4) == 0 ? regionMin.Y : regionMax.Y);
            float along = Vector3.Dot(point - eye, forward);
            near = MathF.Min(near, along);
            far = MathF.Max(far, along);
        }

        near = MathF.Max(near * 0.9f, 0.1f);
        far = far * 1.1f + 1f;

        Matrix4x4 view = Matrix4x4.CreateLookAt(eye, eye + forward, up);
        Matrix4x4 projection = Matrix4x4.CreatePerspectiveOffCenter(left * near, rightmost * near, bottom * near, topmost * near, near, far);
        projection.M22 = -projection.M22;   // Vulkan's clip space has +Y pointing down
        projection.M32 = -projection.M32;
        Vector4 frustum = new(0.5f * (rightmost - left), 0.5f * (topmost - bottom), 0.5f * (left + rightmost), 0.5f * (bottom + topmost));
        uint span = (uint)Math.Clamp((int)BitOperations.RoundUpToPowerOf2((uint)(flat / AcrossPerSpan) + 1) / 2, 1, MostSpan);
        return new Job(key, eye, right, up, forward, frustum, near, far, view * projection, regionMin, regionMax, span);
    }

    private static float Angle(Vector3 a, Vector3 b)
    {
        float lengths = a.Length() * b.Length();
        return lengths > 1e-9f ? MathF.Acos(Math.Clamp(Vector3.Dot(a, b) / lengths, -1f, 1f)) : 0f;
    }

    // ---- Keeping the pictures ----

    /// <summary>
    /// After a job's picture has been drawn into <see cref="Target"/>: makes it one colour a pixel,
    /// compresses it, and puts it into a place of its own in the atlas, to fade in over whatever its
    /// tile showed before (its last picture keeps its place until then).
    /// </summary>
    public void Drawn(CommandBuffer cmd, in Job job, Vector3 toSun)
    {
        Key key = job.Tile;
        int slot = FreeSlot();
        if (slot < 0)
        {
            return;
        }

        var picture = new Picture
        {
            Key = key, Slot = slot, Eye = job.Eye, Forward = job.Forward, Near = job.Near, Far = job.Far, ToSun = toSun,
            ViewProjection = job.ViewProjection, LastShown = _frame, FadeStart = _now,
        };
        ShownBefore(key, picture.From);
        if (_pictures.TryGetValue(key, out Picture? last))
        {
            _retiring.Add((last.Slot, _now + FadeSeconds + 0.1));
        }

        _pictures[key] = picture;
        _bySlot[slot] = picture;
        _slotVersion[slot]++;
        _inFade[slot] = true;
        _fading.Add(picture);
        Store(cmd, slot, job.Near, job.Far);
    }

    /// <summary>What a tile showed, a quarter at a time: its own picture; else the larger tile's it was cut from; else the smaller ones' it is made from, where there are any.</summary>
    private void ShownBefore(Key key, int[] from)
    {
        if (_pictures.TryGetValue(key, out Picture? own))
        {
            Array.Fill(from, own.Slot);
            return;
        }

        for (Key larger = key.Parent; larger.Size < Sizes; larger = larger.Parent)
        {
            if (_pictures.TryGetValue(larger, out Picture? covering))
            {
                Array.Fill(from, covering.Slot);
                return;
            }
        }

        for (int n = 0; n < 4; n++)
        {
            from[n] = key.Size > 0 && _pictures.TryGetValue(key.Child(n), out Picture? part) ? part.Slot : -1;
        }
    }

    /// <summary>A free place in the atlas: one never used or let go of, else the place of the picture unseen the longest (not one seen this frame, nor one faded from now).</summary>
    private int FreeSlot()
    {
        if (_freeSlots.Count > 0)
        {
            return _freeSlots.Pop();
        }

        Picture? oldest = null;
        foreach (Picture picture in _pictures.Values)
        {
            if (picture.LastShown < _frame && (oldest is null || picture.LastShown < oldest.LastShown) && !FadedFrom(picture.Slot))
            {
                oldest = picture;
            }
        }

        if (oldest is null)
        {
            return -1;
        }

        _pictures.Remove(oldest.Key);
        _bySlot[oldest.Slot] = null;
        _slotVersion[oldest.Slot]++;
        return oldest.Slot;
    }

    private bool FadedFrom(int slot)
    {
        foreach (Picture picture in _fading)
        {
            if (Array.IndexOf(picture.From, slot) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Records putting the picture just drawn into its place in the atlases: averaged to one colour a
    /// pixel, compressed, copied; and how far off each pixel's first thing is, copied beside it.
    /// </summary>
    private void Store(CommandBuffer cmd, int slot, float near, float far)
    {
        Vk vk = _ctx.Vk;
        _drawn.Color.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _drawn.Depth.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _flat.Transition(cmd, ImageLayout.General);

        // (Once the last picture's depths and blocks have been copied out of their buffers.)
        MemoryBarrier(cmd, PipelineStageFlags2.CopyBit, AccessFlags2.TransferReadBit, PipelineStageFlags2.ComputeShaderBit, AccessFlags2.ShaderWriteBit);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _resolvePipeline);
        DescriptorSet resolveSet = _resolveSet;
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _resolvePipelineLayout, 0, 1, &resolveSet, 0, (uint*)null);
        int* constants = stackalloc int[4] { PictureWidth, PictureHeight, BitConverter.SingleToInt32Bits(near), BitConverter.SingleToInt32Bits(far) };
        vk.CmdPushConstants(cmd, _resolvePipelineLayout, ShaderStageFlags.ComputeBit, 0, 4 * sizeof(int), constants);
        vk.CmdDispatch(cmd, PictureWidth / 16, PictureHeight / 8, 1);

        Offset3D place = new(slot % _columns * PictureWidth, slot / _columns * PictureHeight, 0);
        Extent3D extent = new(PictureWidth, PictureHeight, 1);

        // The depths, beside it.
        MemoryBarrier(cmd, PipelineStageFlags2.ComputeShaderBit, AccessFlags2.ShaderWriteBit, PipelineStageFlags2.CopyBit, AccessFlags2.TransferReadBit);
        DepthAtlas.Transition(cmd, ImageLayout.TransferDstOptimal);
        BufferImageCopy depthCopy = new()
        {
            ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
            ImageOffset = place,
            ImageExtent = extent,
        };
        vk.CmdCopyBufferToImage(cmd, _depths.Handle, DepthAtlas.Handle, ImageLayout.TransferDstOptimal, 1, &depthCopy);
        DepthAtlas.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        if (Compressed)
        {
            // The colours into blocks, in the buffer ...
            _flat.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
            vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _compressPipeline);
            DescriptorSet compressSet = _compressSet;
            vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _compressPipelineLayout, 0, 1, &compressSet, 0, (uint*)null);
            int* blocks = stackalloc int[2] { PictureWidth / 4, PictureHeight / 4 };
            vk.CmdPushConstants(cmd, _compressPipelineLayout, ShaderStageFlags.ComputeBit, 0, 2 * sizeof(int), blocks);
            vk.CmdDispatch(cmd, (uint)(PictureWidth / 4 + 7) / 8, (uint)(PictureHeight / 4 + 7) / 8, 1);
            MemoryBarrier(cmd, PipelineStageFlags2.ComputeShaderBit, AccessFlags2.ShaderWriteBit, PipelineStageFlags2.CopyBit, AccessFlags2.TransferReadBit);
        }
        else
        {
            _flat.Transition(cmd, ImageLayout.TransferSrcOptimal);
        }

        // ... and into the atlas - which the next picture's ground may look at as it is drawn, so it is
        // ready to be read again straight after.
        Atlas.Transition(cmd, ImageLayout.TransferDstOptimal);
        if (Compressed)
        {
            BufferImageCopy copy = new()
            {
                ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
                ImageOffset = place,
                ImageExtent = extent,
            };
            vk.CmdCopyBufferToImage(cmd, _blocks.Handle, Atlas.Handle, ImageLayout.TransferDstOptimal, 1, &copy);
        }
        else
        {
            ImageCopy copy = new()
            {
                SrcSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
                DstSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
                DstOffset = place,
                Extent = extent,
            };
            vk.CmdCopyImage(cmd, _flat.Handle, ImageLayout.TransferSrcOptimal, Atlas.Handle, ImageLayout.TransferDstOptimal, 1, &copy);
        }

        Atlas.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
    }

    private void MemoryBarrier(CommandBuffer cmd, PipelineStageFlags2 srcStage, AccessFlags2 srcAccess, PipelineStageFlags2 dstStage, AccessFlags2 dstAccess)
    {
        MemoryBarrier2 barrier = new()
        {
            SType = StructureType.MemoryBarrier2,
            SrcStageMask = srcStage,
            SrcAccessMask = srcAccess,
            DstStageMask = dstStage,
            DstAccessMask = dstAccess,
        };
        DependencyInfo dependency = new() { SType = StructureType.DependencyInfo, MemoryBarrierCount = 1, PMemoryBarriers = &barrier };
        _ctx.Vk.CmdPipelineBarrier2(cmd, &dependency);
    }

    // ---- Telling the GPU ----

    /// <summary>
    /// After the frame's pictures: writes the frame slot's list - which picture shows each tile (its own;
    /// while it has none, the larger tile's it was cut from, or the smaller ones' it is made from), and
    /// for every picture where it is in the atlas and how far it has faded in, from what.
    /// </summary>
    public void EndDrawing(int frameSlot)
    {
        Span<byte> bytes = _lists[frameSlot].Bytes;
        Span<int> table = MemoryMarshal.Cast<byte, int>(bytes[..(TableInts * sizeof(int))]);
        Span<GpuPicture> gpu = MemoryMarshal.Cast<byte, GpuPicture>(bytes[(TableInts * sizeof(int))..]);
        table.Clear();
        AnyShown = false;
        foreach ((Key key, _) in _leaves)
        {
            if (_pictures.TryGetValue(key, out Picture? own))
            {
                Put(table, own);
                continue;
            }

            bool covered = false;
            for (Key larger = key.Parent; larger.Size < Sizes && !covered; larger = larger.Parent)
            {
                if (_pictures.TryGetValue(larger, out Picture? covering))
                {
                    Put(table, covering);
                    covered = true;
                }
            }

            for (int n = 0; n < 4 && !covered && key.Size > 0; n++)
            {
                if (_pictures.TryGetValue(key.Child(n), out Picture? part))
                {
                    Put(table, part);
                }
            }
        }

        // The pictures: only where this slot's list holds an older one, or one fading in.
        float atlasWidth = _columns * PictureWidth, atlasHeight = Capacity / _columns * PictureHeight;
        int[] written = _written[frameSlot];
        for (int slot = 0; slot < Capacity; slot++)
        {
            if (written[slot] == _slotVersion[slot] && !_inFade[slot])
            {
                continue;
            }

            written[slot] = _slotVersion[slot];
            Picture? picture = _bySlot[slot];
            if (picture is null)
            {
                gpu[slot].Size = -1;
                continue;
            }

            gpu[slot] = new GpuPicture
            {
                ViewProjection = picture.ViewProjection,
                Place = new Vector4(
                    (slot % _columns * PictureWidth + 0.5f) / atlasWidth, (slot / _columns * PictureHeight + 0.5f) / atlasHeight,
                    (PictureWidth - 1) / atlasWidth, (PictureHeight - 1) / atlasHeight),
                Size = picture.Key.Size, X = picture.Key.X, Z = picture.Key.Z,
                From0 = picture.From[0] + 1, From1 = picture.From[1] + 1, From2 = picture.From[2] + 1, From3 = picture.From[3] + 1,
                Fade = new Vector4(Math.Clamp((float)((_now - picture.FadeStart) / FadeSeconds), 0f, 1f), 0f, 0f, 0f),
                Eye = new Vector4(picture.Eye, picture.Near),
                Forward = new Vector4(picture.Forward, picture.Far),
            };
        }
    }

    private void Put(Span<int> table, Picture picture)
    {
        Key key = picture.Key;
        int cell = (key.Size * TableSide + (key.Z & (TableSide - 1))) * TableSide + (key.X & (TableSide - 1));
        if (table[cell] == 0)
        {
            table[cell] = picture.Slot + 1;
            AnyShown = true;
        }
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _resolvePipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _resolvePipelineLayout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _resolveLayout, null);
        vk.DestroyPipeline(_ctx.Device, _compressPipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _compressPipelineLayout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _compressLayout, null);
        _blocks.Dispose();
        _depths.Dispose();
        _flat.Dispose();
        foreach (GpuBuffer list in _lists)
        {
            list.Dispose();
        }

        _drawn.Dispose();
        DepthAtlas.Dispose();
        Atlas.Dispose();
    }
}
