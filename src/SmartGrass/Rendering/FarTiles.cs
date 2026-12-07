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
/// The ground there is cut into square tiles, each the larger the further it is from the camera - a
/// tile is cut in four while it is nearer than <see cref="Nearness"/> times its side - so that every one
/// takes up about as much of the view. Each is drawn from where the camera is, into a picture of its own
/// in one large image (the atlas): the lawn's own blades on it, with the lawn's own shadows and light, as
/// they would be drawn near. A picture is kept while the camera sees its tile from nearly the same way -
/// within <see cref="MostTurn"/> of the same direction, and nearly the same distance - and while the sun
/// has hardly moved; only then is it drawn again. So a far tile is drawn seldom, and the further off the
/// seldomer, and a frame draws only a few: those with no picture yet first, nearest first, then those
/// whose pictures are furthest out of date.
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
    /// A tile is cut in four while it would take up more than this many of the screen's pixels across
    /// (its side over its nearest distance, in pixels): so that a picture's texels are a little finer
    /// than the screen's, at any field of view.
    /// </summary>
    private const float MostPixelsAcross = PictureWidth / 1.25f;

    /// <summary>How far (m) the tiles reach; past them the ground is shaded as it was before (include/ground.glsl, groundFromAfar).</summary>
    public const float Farthest = 320f;

    /// <summary>A picture's texels: fitted to its tile, so seldom square.</summary>
    public const int PictureWidth = 256, PictureHeight = 128;

    private const int AtlasColumns = 16, AtlasRows = 32;

    /// <summary>How many pictures the atlas holds.</summary>
    public const int MostPictures = AtlasColumns * AtlasRows;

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

    /// <summary>
    /// About how many blades a frame draws into pictures (once for each picture, once for its shadows):
    /// a couple of milliseconds; and while tiles in view have no picture at all, more.
    /// </summary>
    private const long Budget = 1_500_000;
    private const long FillBudget = 5_000_000;

    /// <summary>How far in front of a tile (m), for every metre of the tallest plants over the middle of the canopy, its plants are looked through to its ground, from low down.</summary>
    private const float SeenThrough = 0.3f;

    /// <summary>
    /// The angle of a pixel (radians) the lawn's levels of detail were made for: a 70 degree view
    /// 1125 pixels high. Where a pixel covers less (a narrower view, more pixels), a picture is drawn
    /// in as much detail as the lawn near is drawn where its pixels are as fine (<see cref="DetailScale"/>).
    /// </summary>
    public const float ReferencePixel = 1.2451e-3f;

    /// <summary>
    /// The share of its distance a tile counts as at, for the detail it is drawn in, with pixels of this
    /// angle. (The environment variable SMARTCORE_FAR_DETAIL sets it instead: a small share draws the far
    /// tiles in nearly full detail, with their own lighting and shadows - a reference to measure the usual
    /// detail against. Slow to fill.)
    /// </summary>
    public static float DetailScale(float pixel) => DetailOverride ?? Math.Clamp(pixel / ReferencePixel, 0.05f, 4f);

    /// <summary>
    /// The furthest anything in a picture counts as, for the detail it is drawn in (m): the pictures are
    /// kept, so they are never thinned out further than the lawn near the camera is where it ends -
    /// thinner, the blades left shade one another too little, and the ground comes out paler and greener
    /// than it is (measured against pictures in full detail). (SMARTCORE_FAR_THINNEST sets it instead.)
    /// </summary>
    public static readonly float ThinnestAt =
        float.TryParse(Environment.GetEnvironmentVariable("SMARTCORE_FAR_THINNEST"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float thinnest)
            ? thinnest : GrassField.DrawDistance;

    /// <summary>True (SMARTCORE_FAR_FULL_SHADOWS) to draw every picture with shadows from the map all through, as a reference does.</summary>
    public static readonly bool FullShadows = Environment.GetEnvironmentVariable("SMARTCORE_FAR_FULL_SHADOWS") is { Length: > 0 };

    private static readonly float? DetailOverride =
        float.TryParse(Environment.GetEnvironmentVariable("SMARTCORE_FAR_DETAIL"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float given) ? given : null;

    /// <summary>The far tiles' shadow map's side (texels): it covers one tile at a time.</summary>
    public const uint ShadowMapSize = 1024;

    // ---- The GPU's side: mirrors include/far_tiles.glsl ----

    [StructLayout(LayoutKind.Sequential)]
    private struct GpuPicture
    {
        public Matrix4x4 ViewProjection;
        public Vector4 Place;
        public int Size, X, Z, Spare;
    }

    private const int TableInts = Sizes * TableSide * TableSide;

    private readonly VulkanContext _ctx;
    private readonly GpuBuffer[] _lists = new GpuBuffer[FrameLoop.SlotCount];
    private readonly SceneTargets _drawn;
    private readonly GpuImage _flat;
    private readonly GpuBuffer _blocks;
    private readonly DescriptorSetLayout _setLayout, _compressLayout;
    private readonly DescriptorSet _set, _compressSet;
    private readonly PipelineLayout _layout, _compressPipelineLayout;
    private readonly Pipeline _pipeline, _compressPipeline;

    /// <summary>
    /// All the pictures, side by side, compressed to BC6H (a sixth of the memory: 16 bytes for 16
    /// texels) where the GPU can sample that, as every desktop GPU can - and can be told not to, with
    /// the environment variable SMARTCORE_FAR_UNCOMPRESSED, to compare.
    /// </summary>
    public GpuImage Atlas { get; }

    /// <summary>True if the atlas is compressed.</summary>
    public bool Compressed { get; }

    /// <summary>Where a picture is drawn before it goes into the atlas.</summary>
    public SceneTargets Target => _drawn;

    /// <summary>The list of tiles and pictures for a frame slot (include/far_tiles.glsl, FarTileList).</summary>
    public GpuBuffer List(int frameSlot) => _lists[frameSlot];

    // ---- The tiles and their pictures ----

    private readonly record struct Key(int Size, int X, int Z)
    {
        public float Side => Smallest * (1 << Size);
        public Vector2 Min => new Vector2(X, Z) * Side;
        public Vector2 Max => new Vector2(X + 1, Z + 1) * Side;
        public Key Parent => new(Size + 1, X >> 1, Z >> 1);
    }

    private sealed class Picture
    {
        public Key Key;
        public int Slot;
        public Vector3 Eye;
        public Vector3 ToSun;
        public Matrix4x4 ViewProjection;
        public int LastShown;
    }

    /// <summary>A tile's ground: how high it lies (m), lowest and highest; or not known.</summary>
    private readonly record struct Ground(float Low, float High, bool Known);

    private readonly Dictionary<Key, Picture> _pictures = new();
    private readonly Picture?[] _bySlot = new Picture?[MostPictures];
    private readonly Stack<int> _freeSlots = new();
    private readonly Dictionary<Key, Ground> _ground = new();
    private readonly List<Key> _leaves = [];
    private readonly List<(Key Key, float Order)> _wanted = [];
    private int _frame;

    /// <summary>One picture to draw this frame: its tile, the camera it is drawn with, and the stretch of ground whose plants it can see.</summary>
    public readonly record struct Job(
        object Tile, Vector3 Eye, Vector3 Right, Vector3 Up, Vector3 Forward, Vector4 Frustum, Matrix4x4 ViewProjection,
        Vector2 RegionMin, Vector2 RegionMax);

    public FarTiles(VulkanContext ctx, SampleCountFlags samples)
    {
        _ctx = ctx;
        Compressed = ctx.SupportsBlockCompression && Environment.GetEnvironmentVariable("SMARTCORE_FAR_UNCOMPRESSED") is not { Length: > 0 };
        Atlas = new GpuImage(
            ctx, new Extent3D(AtlasColumns * PictureWidth, AtlasRows * PictureHeight, 1), Compressed ? Format.BC6HUfloatBlock : Format.R16G16B16A16Sfloat,
            ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit | ImageUsageFlags.TransferSrcBit);
        _drawn = new SceneTargets(ctx, new Extent2D(PictureWidth, PictureHeight), samples);
        _flat = new GpuImage(
            ctx, new Extent3D(PictureWidth, PictureHeight, 1), Format.R16G16B16A16Sfloat,
            ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit | ImageUsageFlags.TransferSrcBit);
        _blocks = new GpuBuffer(ctx, (ulong)(PictureWidth / 4 * (PictureHeight / 4) * 16), BufferUsageFlags.StorageBufferBit | BufferUsageFlags.TransferSrcBit, BufferMemory.GpuOnly);

        ulong bytes = (ulong)(TableInts * sizeof(int) + MostPictures * sizeof(GpuPicture));
        for (int slot = 0; slot < _lists.Length; slot++)
        {
            _lists[slot] = new GpuBuffer(ctx, bytes, BufferUsageFlags.StorageBufferBit);
            _lists[slot].Bytes.Clear();
        }

        for (int slot = MostPictures - 1; slot >= 0; slot--)
        {
            _freeSlots.Push(slot);
        }

        // (Nothing in the atlas is looked at before its picture is put there.)
        CommandBuffer cmd = ctx.BeginImmediate();
        Atlas.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _drawn.Color.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _flat.Transition(cmd, ImageLayout.General);
        ctx.SubmitImmediate(cmd);

        // A picture drawn: its samples averaged into one colour a pixel ...
        _setLayout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit));
        _set = Descriptors.Allocate(ctx, _setLayout);
        Descriptors.WriteSampledImage(ctx, _set, 0, _drawn.Color, ctx.Samplers.NearestClamp);
        Descriptors.WriteStorageImage(ctx, _set, 1, _flat);
        _layout = PipelineFactory.CreateLayout(ctx, ShaderStageFlags.ComputeBit, 4 * sizeof(int), _setLayout);
        _pipeline = PipelineFactory.CreateCompute(ctx, _layout, LawnShaders.Load("far_resolve.comp.spv"));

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

    /// <summary>True if any tile has a picture to show.</summary>
    public bool AnyShown { get; private set; }

    /// <summary>
    /// Works out this frame's tiles round the camera, and which of them are to be drawn again, the
    /// most wanted first: those in view with no picture, nearest first; then those whose pictures
    /// are the furthest out of date. The caller draws as many of <paramref name="jobs"/> as its budget
    /// allows (<see cref="BudgetNow"/>), calling <see cref="Drawn"/> after each.
    /// </summary>
    /// <param name="pixel">The angle one pixel of the screen covers (radians).</param>
    /// <param name="aroundView">A wider view than the camera's: the tiles in it but out of view are drawn too, when there is time to spare, ready for the camera turning.</param>
    public void Plan(Vector3 eye, in Matrix4x4 viewProjection, in Matrix4x4 aroundView, float pixel, Vector3 toSun, ILawnLand? land, List<Job> jobs)
    {
        _frame++;
        jobs.Clear();
        _leaves.Clear();
        _wanted.Clear();

        // The tiles in view, or nearly: cut in four, from the largest down, while near.
        var inView = new Frustum(in viewProjection);
        var frustum = new Frustum(in aroundView);
        _nearness = Math.Clamp(1f / (MostPixelsAcross * pixel), 2f, 64f);
        float top = Smallest * (1 << (Sizes - 1));
        Vector2 spot = new(eye.X, eye.Z);
        int x0 = (int)MathF.Floor((spot.X - Farthest) / top), x1 = (int)MathF.Floor((spot.X + Farthest) / top);
        int z0 = (int)MathF.Floor((spot.Y - Farthest) / top), z1 = (int)MathF.Floor((spot.Y + Farthest) / top);
        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Visit(new Key(Sizes - 1, x, z), spot, in frustum, land);
            }
        }

        bool anyMissing = false;
        foreach (Key key in _leaves)
        {
            Ground ground = GroundOf(key, land);
            if (!ground.Known)
            {
                continue;
            }

            Vector2 min = key.Min, max = key.Max;
            Vector3 middle = new(0.5f * (min.X + max.X), 0.5f * (ground.Low + ground.High), 0.5f * (min.Y + max.Y));
            float distance = Vector3.Distance(eye, middle);
            bool seen = inView.Sees(new Vector3(min.X, ground.Low - 1f, min.Y), new Vector3(max.X, ground.High + 1f, max.Y));
            if (!_pictures.TryGetValue(key, out Picture? picture))
            {
                // In view, nearest first; then those just out of it.
                anyMissing |= seen;
                _wanted.Add((key, (seen ? -2e6f : -1e6f) + distance));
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

    /// <summary>About how many blades may be drawn into pictures this frame (<see cref="FarTileLists.Instances"/>).</summary>
    public long BudgetNow { get; private set; }

    private float _nearness = 4f;

    private void Visit(Key key, Vector2 spot, in Frustum frustum, ILawnLand? land)
    {
        Vector2 min = key.Min, max = key.Max;
        Vector2 nearestPoint = Vector2.Clamp(spot, min, max);
        float nearest = Vector2.Distance(spot, nearestPoint);
        if (nearest > Farthest)
        {
            return;
        }

        Vector2 farthestPoint = new(MathF.Abs(spot.X - min.X) > MathF.Abs(spot.X - max.X) ? min.X : max.X, MathF.Abs(spot.Y - min.Y) > MathF.Abs(spot.Y - max.Y) ? min.Y : max.Y);
        if (Vector2.Distance(spot, farthestPoint) < Start)
        {
            return;   // all of it near enough to be drawn every frame
        }

        Ground ground = GroundOf(key, land);
        if (!ground.Known || !frustum.Sees(new Vector3(min.X, ground.Low - 1f, min.Y), new Vector3(max.X, ground.High + 1f, max.Y)))
        {
            return;   // out of view (or not known yet): nothing to draw
        }

        if (key.Size > 0 && nearest < _nearness * key.Side)
        {
            for (int n = 0; n < 4; n++)
            {
                Visit(new Key(key.Size - 1, 2 * key.X + (n & 1), 2 * key.Z + (n >> 1)), spot, in frustum, land);
            }

            return;
        }

        _leaves.Add(key);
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
        if (right.LengthSquared() < 1e-6f)
        {
            return null;   // straight down: not a far tile
        }

        right = Vector3.Normalize(right);
        Vector3 up = Vector3.Cross(right, forward);

        // What the picture must hold: the tile's ground, up to the middle of the tallest plants on it.
        float left = float.MaxValue, rightmost = float.MinValue, bottom = float.MaxValue, topmost = float.MinValue;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new(
                (corner & 1) == 0 ? min.X : max.X,
                (corner & 2) == 0 ? ground.Low - 0.05f : ground.High + 0.3f,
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
        Vector2 nearestPoint = Vector2.Clamp(flatEye, min, max);
        float flat = MathF.Max(Vector2.Distance(flatEye, nearestPoint), 0.5f);
        float slant = MathF.Max((eye.Y - ground.Low) / flat, 0.02f);
        float inFront = Math.Clamp(SeenThrough / slant, 0.5f, 1.5f * key.Side);
        Vector2 toEye = Vector2.Normalize(flatEye - 0.5f * (min + max));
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
        return new Job(key, eye, right, up, forward, frustum, view * projection, regionMin, regionMax);
    }

    private static float Angle(Vector3 a, Vector3 b)
    {
        float lengths = a.Length() * b.Length();
        return lengths > 1e-9f ? MathF.Acos(Math.Clamp(Vector3.Dot(a, b) / lengths, -1f, 1f)) : 0f;
    }

    /// <summary>
    /// After a job's picture has been drawn into <see cref="Target"/>: makes it one colour a pixel,
    /// compresses it, and puts it into the atlas, in the place its tile's last picture had, or a free
    /// one (the longest unseen picture gives up its place).
    /// </summary>
    public void Drawn(CommandBuffer cmd, in Job job, Vector3 toSun)
    {
        Key key = (Key)job.Tile;
        if (!_pictures.TryGetValue(key, out Picture? picture))
        {
            int slot = FreeSlot();
            if (slot < 0)
            {
                return;
            }

            picture = new Picture { Key = key, Slot = slot };
            _pictures[key] = picture;
            _bySlot[slot] = picture;
        }

        picture.Eye = job.Eye;
        picture.ToSun = toSun;
        picture.ViewProjection = job.ViewProjection;
        picture.LastShown = _frame;

        Vk vk = _ctx.Vk;

        // One colour a pixel.
        _drawn.Color.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _flat.Transition(cmd, ImageLayout.General);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _pipeline);
        DescriptorSet set = _set;
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _layout, 0, 1, &set, 0, (uint*)null);
        int* constants = stackalloc int[4];
        constants[0] = 0;
        constants[1] = 0;
        constants[2] = PictureWidth;
        constants[3] = PictureHeight;
        vk.CmdPushConstants(cmd, _layout, ShaderStageFlags.ComputeBit, 0, 4 * sizeof(int), constants);
        vk.CmdDispatch(cmd, PictureWidth / 8, PictureHeight / 8, 1);

        Offset3D place = new(picture.Slot % AtlasColumns * PictureWidth, picture.Slot / AtlasColumns * PictureHeight, 0);
        Extent3D size = new(PictureWidth, PictureHeight, 1);
        if (!Compressed)
        {
            _flat.Transition(cmd, ImageLayout.TransferSrcOptimal);
            ImageCopy copy = new()
            {
                SrcSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
                DstSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
                DstOffset = place,
                Extent = size,
            };
            Atlas.Transition(cmd, ImageLayout.TransferDstOptimal);
            vk.CmdCopyImage(cmd, _flat.Handle, ImageLayout.TransferSrcOptimal, Atlas.Handle, ImageLayout.TransferDstOptimal, 1, &copy);
            Atlas.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
            return;
        }

        // Compressed, block by block, into the buffer (once the last picture's blocks have been copied out of it) ...
        _flat.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        MemoryBarrier(cmd, PipelineStageFlags2.CopyBit, AccessFlags2.TransferReadBit, PipelineStageFlags2.ComputeShaderBit, AccessFlags2.ShaderWriteBit);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _compressPipeline);
        DescriptorSet compressSet = _compressSet;
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _compressPipelineLayout, 0, 1, &compressSet, 0, (uint*)null);
        int* blocks = stackalloc int[2];
        blocks[0] = PictureWidth / 4;
        blocks[1] = PictureHeight / 4;
        vk.CmdPushConstants(cmd, _compressPipelineLayout, ShaderStageFlags.ComputeBit, 0, 2 * sizeof(int), blocks);
        vk.CmdDispatch(cmd, (uint)(PictureWidth / 4 + 7) / 8, (uint)(PictureHeight / 4 + 7) / 8, 1);

        // ... and from there into the atlas. (Which the next picture's ground may look at, as it is drawn:
        // it is ready to be read again straight after.)
        MemoryBarrier(cmd, PipelineStageFlags2.ComputeShaderBit, AccessFlags2.ShaderWriteBit, PipelineStageFlags2.CopyBit, AccessFlags2.TransferReadBit);
        Atlas.Transition(cmd, ImageLayout.TransferDstOptimal);
        BufferImageCopy toAtlas = new()
        {
            ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
            ImageOffset = place,
            ImageExtent = size,
        };
        vk.CmdCopyBufferToImage(cmd, _blocks.Handle, Atlas.Handle, ImageLayout.TransferDstOptimal, 1, &toAtlas);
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

    private int FreeSlot()
    {
        if (_freeSlots.Count > 0)
        {
            return _freeSlots.Pop();
        }

        // The picture unseen the longest, unless it was seen this frame.
        Picture? oldest = null;
        foreach (Picture? picture in _bySlot)
        {
            if (picture is not null && picture.LastShown < _frame && (oldest is null || picture.LastShown < oldest.LastShown))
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
        return oldest.Slot;
    }

    /// <summary>
    /// After the frame's pictures: the atlas is ready to be read, and the frame slot's list says which
    /// picture shows each tile - its own, or while it has none, that of the tile it was cut from or of
    /// those cut from it.
    /// </summary>
    public void EndDrawing(CommandBuffer cmd, int frameSlot)
    {

        Span<byte> bytes = _lists[frameSlot].Bytes;
        Span<int> table = MemoryMarshal.Cast<byte, int>(bytes[..(TableInts * sizeof(int))]);
        Span<GpuPicture> gpu = MemoryMarshal.Cast<byte, GpuPicture>(bytes[(TableInts * sizeof(int))..]);
        table.Clear();
        AnyShown = false;
        foreach (Key key in _leaves)
        {
            if (_pictures.TryGetValue(key, out Picture? picture))
            {
                Put(table, picture);
                continue;
            }

            if (_pictures.TryGetValue(key.Parent, out Picture? parent))
            {
                Put(table, parent);
            }

            if (key.Size > 0)
            {
                for (int n = 0; n < 4; n++)
                {
                    if (_pictures.TryGetValue(new Key(key.Size - 1, 2 * key.X + (n & 1), 2 * key.Z + (n >> 1)), out Picture? child))
                    {
                        Put(table, child);
                    }
                }
            }
        }

        Vector2 atlas = new(AtlasColumns * PictureWidth, AtlasRows * PictureHeight);
        for (int slot = 0; slot < MostPictures; slot++)
        {
            Picture? picture = _bySlot[slot];
            if (picture is null)
            {
                gpu[slot].Size = -1;
                continue;
            }

            Vector2 first = new(slot % AtlasColumns * PictureWidth + 0.5f, slot / AtlasColumns * PictureHeight + 0.5f);
            gpu[slot] = new GpuPicture
            {
                ViewProjection = picture.ViewProjection,
                Place = new Vector4(first.X / atlas.X, first.Y / atlas.Y, (PictureWidth - 1) / atlas.X, (PictureHeight - 1) / atlas.Y),
                Size = picture.Key.Size, X = picture.Key.X, Z = picture.Key.Z,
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

    /// <summary>
    /// If the environment variable SMARTCORE_FAR_ATLAS names a file, writes the atlas there as a picture
    /// (each picture as the light it sends back for each of the light on level ground, as kept), with
    /// a list of which tile each is beside it - to look at what the far ground is shown from.
    /// </summary>
    public void WriteIfAsked()
    {
        if (Environment.GetEnvironmentVariable("SMARTCORE_FAR_ATLAS") is not { Length: > 0 } path || Compressed)
        {
            return;   // (only an uncompressed atlas: SMARTCORE_FAR_UNCOMPRESSED)
        }

        int width = AtlasColumns * PictureWidth, height = AtlasRows * PictureHeight;
        using var buffer = new GpuBuffer(_ctx, (ulong)(width * height * 8), BufferUsageFlags.TransferDstBit);
        CommandBuffer cmd = _ctx.BeginImmediate();
        Atlas.Transition(cmd, ImageLayout.TransferSrcOptimal);
        BufferImageCopy copy = new()
        {
            ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
            ImageExtent = new Extent3D((uint)width, (uint)height, 1),
        };
        _ctx.Vk.CmdCopyImageToBuffer(cmd, Atlas.Handle, ImageLayout.TransferSrcOptimal, buffer.Handle, 1, &copy);
        Atlas.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _ctx.SubmitImmediate(cmd);

        ReadOnlySpan<Half> texels = MemoryMarshal.Cast<byte, Half>(buffer.Bytes);
        byte[] rgba = new byte[width * height * 4];
        for (int n = 0; n < width * height; n++)
        {
            for (int c = 0; c < 3; c++)
            {
                rgba[4 * n + c] = (byte)Math.Clamp((int)(255f * MathF.Pow(Math.Max((float)texels[4 * n + c], 0f), 1f / 2.2f)), 0, 255);
            }

            rgba[4 * n + 3] = 255;
        }

        SmartEngine.PngWriter.WriteRgba(path, rgba, width, height);
        using var list = new StreamWriter(Path.ChangeExtension(path, ".txt"));
        foreach (Picture? picture in _bySlot)
        {
            if (picture is not null)
            {
                list.WriteLine($"{picture.Slot} size {picture.Key.Size} tile {picture.Key.X},{picture.Key.Z} eye {picture.Eye}");
            }
        }
    }

    public void Dispose()
    {
        WriteIfAsked();
        _ctx.Vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        _ctx.Vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, _setLayout, null);
        _ctx.Vk.DestroyPipeline(_ctx.Device, _compressPipeline, null);
        _ctx.Vk.DestroyPipelineLayout(_ctx.Device, _compressPipelineLayout, null);
        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, _compressLayout, null);
        _blocks.Dispose();
        _flat.Dispose();
        foreach (GpuBuffer list in _lists)
        {
            list.Dispose();
        }

        _drawn.Dispose();
        Atlas.Dispose();
    }
}
