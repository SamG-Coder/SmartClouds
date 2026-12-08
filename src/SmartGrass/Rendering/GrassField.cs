using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;
using SmartGrass.Lawn;

namespace SmartGrass.Rendering;

/// <summary>A run of consecutive tiles in the tile list.</summary>
/// <param name="Span">Tiles of lawn along a side of each entry: 1, or more far off (GrassField.CollectFarTile).</param>
internal readonly record struct TileRun(uint First, uint Count, uint Span = 1);

/// <summary>
/// Where the lists one far tile's picture is drawn from are: the tiles it sees and those that cast shadows
/// into it, a run per group and level; the box round the shadow casters (empty if none); and whether it
/// has shadows from a shadow map at all (not while the sun is down).
/// </summary>
internal readonly record struct FarTileLists(TileRun[] View, TileRun[] ShadowCasters, Vector3 ShadowBoundsMin, Vector3 ShadowBoundsMax, bool Shadows)
{
    /// <summary>About how many blades drawing them makes, once for the picture and once for its shadows: what they cost.</summary>
    public long Instances()
    {
        long sum = 0;
        foreach (GrassLayer layer in GrassLayer.All)
        {
            GrassLayer fading = layer.Fading(Fades.GrassToTheEnd);
            for (int level = 0; level < GrassField.Levels; level++)
            {
                if (GrassField.LevelStart(level) >= fading.FadeEnd)
                {
                    continue;
                }

                int at = (int)layer.Group * GrassField.Levels + level;
                sum += layer.Instances(level, View[at].Count, View[at].Span) + layer.Instances(level, ShadowCasters[at].Count, ShadowCasters[at].Span);
            }
        }

        return sum;
    }
}

/// <summary>
/// The kinds of thing that grow or lie on the ground, as far as which tiles to draw them on goes:
/// each has a list of its own, of the tiles where what covers the ground has any of it, so that a
/// kind costs nothing where there is none.
/// </summary>
internal enum TileGroup
{
    /// <summary>Grass, the dead grass lying in it, and weeds: wherever there is lawn.</summary>
    Lawn,

    /// <summary>Fallen leaves.</summary>
    Leaves,

    /// <summary>Bark mulch.</summary>
    Mulch,

    /// <summary>Creeping groundcover.</summary>
    Creepers,

    /// <summary>Gravel and stones.</summary>
    Stones,
}

/// <summary>
/// Decides which parts of the lawn are drawn. The lawn is endless and exists only as a recipe
/// (see <c>Shaders/include/plants.glsl</c>); the ground is cut into square tiles, and every frame
/// this class lists the tiles the camera can see, sorted into levels of detail by distance, and
/// the tiles that can cast a shadow into view. The GPU makes every blade on a listed tile.
/// </summary>
internal sealed class GrassField : IDisposable
{
    /// <summary>Side of a tile in metres.</summary>
    public const float TileSize = 0.4f;

    /// <summary>Number of levels of detail. Each has half the blades of the one before.</summary>
    public const int Levels = 10;

    /// <summary>The levels the lawn is drawn with near the camera; the rest are only for the far tiles' pictures (FarTiles).</summary>
    public const int NearLevels = 4;

    /// <summary>
    /// Distance from the camera (m) at which each level of detail ends. The fourth is where the lawn
    /// near the camera stops being drawn as blades; past it they are drawn only into the far tiles'
    /// pictures, and the last goes on as far as those do.
    /// </summary>
    private static readonly float[] LevelEnd = [4f, 8f, ThinningStart, DrawDistance, 40f, 80f, 160f, 320f, 640f, 1280f];

    /// <summary>From this level on, only one cell in two by two is drawn (GrassLayer.StrideAt): the same blades, a quarter as many.</summary>
    private const int FirstSparseLevel = 7;

    /// <summary>... and from this one, one in four by four.</summary>
    private const int FirstSparserLevel = 9;

    /// <summary>
    /// Only one cell in stride x stride is drawn at a level. Far out the blades go on halving with every
    /// doubling of distance, as near: a level's share of its slots falls from 1 to a half across it
    /// (<see cref="KeepAt"/>); the level after a sparse one starts at a half (the same blades), and the
    /// next, a quarter as many cells, at 1 - and so on, with nothing to see where one gives way to another.
    /// </summary>
    public static uint StrideAt(int level) => level >= FirstSparserLevel ? 4u : level >= FirstSparseLevel ? 2u : 1u;

    /// <summary>Distance from the camera (m) at which shadows start to fade, and at which there are none.</summary>
    public const float ShadowFadeStart = DrawDistance - 2f;
    public const float ShadowEnd = DrawDistance;

    /// <summary>Distance (m) at which the ground starts to take over the colour of the thinning blades.</summary>
    public const float ThinningStart = 12f;

    /// <summary>Distance (m) beyond which no blades are drawn.</summary>
    public const float DrawDistance = 20f;

    /// <summary>Distance from the camera (m) within which every blade is drawn, exactly as it is.</summary>
    private const float FullDetailDistance = 2.5f;

    /// <summary>Distance from the camera (m) at which a level of detail starts.</summary>
    public static float LevelStart(int level) => level == 0 ? 0f : LevelEnd[level - 1];

    /// <summary>Tallest thing that grows on the lawn (m); bounds what a tile can contain.</summary>
    public const float MaxPlantHeight = 0.35f;

    /// <summary>... and on land, where the grass may grow as long as <see cref="LawnCover.TallestGrass"/>.</summary>
    private const float MaxPlantHeightOnLand = 0.5f;

    /// <summary>How far plants reach beyond the tile they are rooted in (m).</summary>
    private const float Overhang = 0.15f;

    /// <summary>Longest shadow that is followed back to the plant casting it (m).</summary>
    private const float MaxShadowLength = 2.5f;

    private const int Capacity = 32768;

    /// <summary>
    /// How far everything is drawn, and how many tiles there may be, when the lawn is drawn in full
    /// detail: every blade, strand, leaf and stone at its full number out to this distance, with no
    /// stand-in colours - a reference to measure the stand-ins against. Slow: for stills, with a
    /// narrow view of the ground being measured.
    /// </summary>
    public const float FullDetailReach = 300f;

    /// <summary>How far full detail reaches here (m).</summary>
    private readonly float _fullReach;
    private const int FullDetailCapacity = 1 << 20;

    /// <summary>True if everything is drawn at full detail out to <see cref="FullDetailReach"/>.</summary>
    public bool FullDetail { get; }

    /// <summary>One entry of the tile list. Mirrors <c>Tile</c> in <c>Shaders/include/layer.glsl</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Tile
    {
        public int X;
        public int Z;

        /// <summary>Share of its level's blade slots that are drawn.</summary>
        public float Keep;

        /// <summary>The ground under it, taken as flat: its height at the tile's corner (m), and its rise for a metre along x and along z.</summary>
        public float Height;
        public float SlopeX;
        public float SlopeZ;

        /// <summary>What covers the ground there, packed (Lawn/LawnLand.cs, LawnCover).</summary>
        public PackedCover Cover;
    }

    private readonly GpuBuffer[] _buffers = new GpuBuffer[FrameLoop.SlotCount];
    /// <summary>How many lists of tiles there are: one for each <see cref="TileGroup"/>.</summary>
    public const int Groups = 5;

    /// <summary>How far from the camera each group is drawn (m): no further than the last of its kind fades out (GrassLayer).</summary>
    private static readonly float[] GroupDistance = [DrawDistance, 22f, 10f, 18f, 20f];

    /// <summary>... and in a far tile's picture, where the grass goes on as far as the picture does.</summary>
    private static readonly float[] FarGroupDistance = [float.MaxValue, 22f, 10f, 18f, 20f];

    private const int FarCapacity = 1 << 19;

    // Each list is a group's tiles at one level of detail: list g * Levels + level.
    private readonly List<Tile>[] _view = new List<Tile>[Groups * Levels];
    private readonly List<Tile>[] _shadow = new List<Tile>[Groups * Levels];
    private readonly TileRun[] _viewRuns = new TileRun[Groups * Levels];
    private readonly TileRun[] _shadowRuns = new TileRun[Groups * Levels];

    /// <summary>Tiles in view, one run per level of detail.</summary>
    public ReadOnlySpan<TileRun> View => _viewRuns;

    /// <summary>Tiles that may cast a shadow into view, one run per level of detail.</summary>
    public ReadOnlySpan<TileRun> ShadowCasters => _shadowRuns;

    /// <summary>The box around all shadow casters; empty (min above max) if there are none.</summary>
    public Vector3 ShadowBoundsMin { get; private set; }

    /// <inheritdoc cref="ShadowBoundsMin"/>
    public Vector3 ShadowBoundsMax { get; private set; }

    /// <param name="forFarTiles">True for the lists the far tiles' pictures are drawn from (<see cref="CollectFarTile"/>, <see cref="PlaceFarTile"/>), one after another in one buffer.</param>
    public unsafe GrassField(VulkanContext ctx, bool fullDetail = false, float fullReach = FullDetailReach, bool forFarTiles = false)
    {
        FullDetail = fullDetail;
        _fullReach = fullReach;
        int capacity = forFarTiles ? FarCapacity : fullDetail ? FullDetailCapacity : Capacity;
        for (int i = 0; i < _buffers.Length; i++)
        {
            _buffers[i] = new GpuBuffer(ctx, (ulong)(capacity * sizeof(Tile)), BufferUsageFlags.StorageBufferBit);
        }

        for (int i = 0; i < _view.Length; i++)
        {
            _view[i] = [];
            _shadow[i] = [];
        }
    }

    /// <summary>The tile list of one frame slot (a storage buffer for the vertex shaders).</summary>
    public GpuBuffer TileList(int frameSlot) => _buffers[frameSlot];

    /// <summary>Empties the tile lists: nothing of the lawn is drawn this frame.</summary>
    public void Clear()
    {
        Array.Clear(_viewRuns);
        Array.Clear(_shadowRuns);
        ShadowBoundsMin = new Vector3(float.MaxValue);
        ShadowBoundsMax = new Vector3(float.MinValue);
    }

    /// <summary>Rebuilds the tile lists for a camera and writes them to the frame slot's buffer.</summary>
    /// <param name="toSun">Unit vector towards the sun; shadows are skipped when it is below the horizon.</param>
    /// <param name="paved">The strips of ground that are not lawn; tiles wholly on one are left out.</param>
    /// <param name="land">The land the lawn grows on, or null for level lawn that is the same everywhere.</param>
    /// <param name="flatCover">What covers level lawn (<see cref="LawnCover.Of"/>); with land, the land says.</param>
    public void Update(
        int frameSlot, Vector3 eye, in Matrix4x4 viewProjection, Vector3 toSun, ReadOnlySpan<PavedStrip> paved,
        ReadOnlySpan<PavedPatch> patches, ILawnLand? land, PackedCover flatCover)
    {
        foreach (List<Tile> list in _view) list.Clear();
        foreach (List<Tile> list in _shadow) list.Clear();
        var frustum = new Frustum(in viewProjection);

        // A plant's shadow lands up to this far from it, on the side away from the sun.
        bool sunUp = toSun.Y > 0.02f;
        Vector2 awayFromSun = new Vector2(-toSun.X, -toSun.Z);
        float tallest = land is null ? MaxPlantHeight : MaxPlantHeightOnLand;
        float shadowLength = sunUp ? Math.Min(tallest * awayFromSun.Length() / toSun.Y, MaxShadowLength) : 0f;
        Vector2 shadowReach = awayFromSun.LengthSquared() > 1e-8f ? Vector2.Normalize(awayFromSun) * shadowLength : Vector2.Zero;

        Vector3 boundsMin = new(float.MaxValue);
        Vector3 boundsMax = new(float.MinValue);

        float reach = FullDetail ? _fullReach : DrawDistance;
        int range = (int)MathF.Ceiling(reach / TileSize);
        int centreX = (int)MathF.Floor(eye.X / TileSize);
        int centreZ = (int)MathF.Floor(eye.Z / TileSize);

        for (int z = centreZ - range; z <= centreZ + range; z++)
        {
            for (int x = centreX - range; x <= centreX + range; x++)
            {
                // Level lawn, or the ground under the tile, taken as flat; the tile's box reaches from
                // its lowest corner to the tallest plant over its highest.
                float flatAway = Vector2.Distance(new Vector2(eye.X, eye.Z), new Vector2((x + 0.5f) * TileSize, (z + 0.5f) * TileSize));
                if (flatAway >= reach)
                {
                    continue;
                }

                TileGround ground = new(0f, Vector2.Zero, flatCover, false);
                if (land is not null && (!land.TryTile(x, z, out ground) || ground.Bare))
                {
                    continue;
                }

                float rise = TileSize * (MathF.Abs(ground.Slope.X) + MathF.Abs(ground.Slope.Y));
                float middle = ground.Height + 0.5f * TileSize * (ground.Slope.X + ground.Slope.Y);
                Vector3 min = new(x * TileSize - Overhang, middle - 0.5f * rise - Overhang * rise / TileSize, z * TileSize - Overhang);
                Vector3 max = new((x + 1) * TileSize + Overhang, middle + 0.5f * rise + Overhang * rise / TileSize + tallest, (z + 1) * TileSize + Overhang);
                float distance = Vector3.Distance(eye, new Vector3((x + 0.5f) * TileSize, middle, (z + 0.5f) * TileSize));
                if (distance >= reach || IsPaved(paved, patches, new Vector2(min.X, min.Z), new Vector2(max.X, max.Z)))
                {
                    continue;
                }

                int level = FullDetail ? 0 : LevelAt(distance);
                Tile tile = new()
                {
                    X = x, Z = z, Keep = FullDetail ? 1f : KeepAt(distance, level),
                    Height = ground.Height, SlopeX = ground.Slope.X, SlopeZ = ground.Slope.Y,
                    Cover = ground.Cover,
                };

                if (frustum.Sees(min, max))
                {
                    AddTo(_view, tile, level, FullDetail ? 0f : distance);
                }

                // A tile casts a shadow into view if the box swept by its shadow is in view.
                if (sunUp && distance < (FullDetail ? reach : ShadowEnd + shadowLength))
                {
                    Vector3 sweptMin = min + new Vector3(Math.Min(shadowReach.X, 0f), 0f, Math.Min(shadowReach.Y, 0f));
                    Vector3 sweptMax = max + new Vector3(Math.Max(shadowReach.X, 0f), 0f, Math.Max(shadowReach.Y, 0f));
                    if (frustum.Sees(sweptMin, sweptMax))
                    {
                        AddTo(_shadow, tile, level, FullDetail ? 0f : distance);
                        boundsMin = Vector3.Min(boundsMin, min);
                        boundsMax = Vector3.Max(boundsMax, max);
                    }
                }
            }
        }

        ShadowBoundsMin = boundsMin;
        ShadowBoundsMax = boundsMax;
        Upload(frameSlot);
    }

    // ---- The far tiles' pictures ----

    private int _farSlot = -1;
    private int _farCount;

    /// <summary>Starts this frame's lists for the far tiles' pictures: they follow one another in the frame slot's buffer.</summary>
    public void BeginFarTiles(int frameSlot)
    {
        _farSlot = frameSlot;
        _farCount = 0;
    }

    /// <summary>
    /// The tiles of lawn one far tile's picture is drawn from (<see cref="CollectFarTile"/>), before they
    /// are put in the frame's list (<see cref="PlaceFarTile"/>): kept and used again, one for each
    /// picture being worked out at once.
    /// </summary>
    internal sealed class FarListing
    {
        public readonly List<Tile>[] View = new List<Tile>[Groups * Levels];
        public readonly List<Tile>[] Shadow = new List<Tile>[Groups * Levels];
        public Vector3 BoundsMin, BoundsMax;
        public bool Shadows;

        /// <summary>Tiles of lawn along a side of each entry (a power of two): see <see cref="CollectFarTile"/>.</summary>
        public uint Span = 1;

        public FarListing()
        {
            for (int i = 0; i < View.Length; i++)
            {
                View[i] = [];
                Shadow[i] = [];
            }
        }

        public void Clear()
        {
            foreach (List<Tile> list in View) list.Clear();
            foreach (List<Tile> list in Shadow) list.Clear();
            BoundsMin = new Vector3(float.MaxValue);
            BoundsMax = new Vector3(float.MinValue);
        }
    }

    /// <summary>
    /// Works out the tiles of lawn one far tile's picture is drawn from: every tile in a stretch of
    /// ground (the far tile and the strip in front of it whose plants stand in front of its ground) that
    /// the picture's camera sees, at the level of detail its distance from the camera calls for, with
    /// the grass and weeds going on to the end; and every tile that casts a shadow into it. Touches
    /// nothing of the field's: several are worked out at once, on as many threads.
    /// <para>
    /// Far off, an entry stands for a block of <paramref name="span"/> x <paramref name="span"/> tiles of
    /// lawn, on one plane of ground and one cover - the land itself is known no finer there - and the
    /// GPU makes the same blades in it, cell by cell, as it would on each tile of it (include/layer.glsl):
    /// the same picture for a fraction of the processor's work.
    /// </para>
    /// </summary>
    /// <param name="detailScale">The share of its distance each tile counts as at, for its level of detail (FarTiles.DetailScale).</param>
    public static void CollectFarTile(
        FarListing into, Vector3 eye, in Matrix4x4 viewProjection, float detailScale, Vector3 toSun, ILawnLand? land, PackedCover flatCover,
        Vector2 regionMin, Vector2 regionMax, uint span, PavedStrip[] paved, PavedPatch[] patches)
    {
        into.Clear();
        into.Span = span;
        var frustum = new Frustum(in viewProjection);

        bool sunUp = toSun.Y > 0.02f;
        Vector2 awayFromSun = new Vector2(-toSun.X, -toSun.Z);
        float tallest = land is null ? MaxPlantHeight : MaxPlantHeightOnLand;
        float shadowLength = sunUp ? Math.Min(tallest * awayFromSun.Length() / toSun.Y, MaxShadowLength) : 0f;
        Vector2 shadowReach = awayFromSun.LengthSquared() > 1e-8f ? Vector2.Normalize(awayFromSun) * shadowLength : Vector2.Zero;

        // Shadows from its own map all through, as the lawn near has them - while the sun is up.
        bool shadows = sunUp;
        into.Shadows = shadows;

        // What casts a shadow into the stretch stands up to a shadow's length sunwards of it.
        Vector2 castersMin = shadows ? Vector2.Min(regionMin, regionMin - shadowReach) : regionMin;
        Vector2 castersMax = shadows ? Vector2.Max(regionMax, regionMax - shadowReach) : regionMax;
        Vector3 boundsMin = new(float.MaxValue), boundsMax = new(float.MinValue);

        int step = (int)span;
        float block = TileSize * step;
        int x0 = (int)MathF.Floor(castersMin.X / block) * step, x1 = (int)MathF.Floor(castersMax.X / block) * step;
        int z0 = (int)MathF.Floor(castersMin.Y / block) * step, z1 = (int)MathF.Floor(castersMax.Y / block) * step;
        for (int z = z0; z <= z1; z += step)
        {
            for (int x = x0; x <= x1; x += step)
            {
                TileGround ground = new(0f, Vector2.Zero, flatCover, false);
                if (land is not null && (!land.TryTile(x, z, out ground) || ground.Bare))
                {
                    continue;
                }

                // A block's ground: the plane through its corner and the corners a block along x and along z.
                Vector2 slope = ground.Slope;
                if (land is not null && step > 1
                    && land.TryTile(x + step, z, out TileGround alongX) && land.TryTile(x, z + step, out TileGround alongZ))
                {
                    slope = new Vector2(alongX.Height - ground.Height, alongZ.Height - ground.Height) / block;
                }

                float rise = block * (MathF.Abs(slope.X) + MathF.Abs(slope.Y));
                float middle = ground.Height + 0.5f * block * (slope.X + slope.Y);
                Vector3 min = new(x * TileSize - Overhang, middle - 0.5f * rise - Overhang * rise / block, z * TileSize - Overhang);
                Vector3 max = new((x + step) * TileSize + Overhang, middle + 0.5f * rise + Overhang * rise / block + tallest, (z + step) * TileSize + Overhang);
                if (IsPaved(paved, patches, new Vector2(min.X, min.Z), new Vector2(max.X, max.Z)))
                {
                    continue;
                }

                // (As far as it looks on the screen: the picture's detail is the lawn near's at the same size of pixel.)
                float distance = detailScale * Vector3.Distance(eye, new Vector3((x + 0.5f * step) * TileSize, middle, (z + 0.5f * step) * TileSize));
                int level = LevelAt(distance);
                Tile tile = new()
                {
                    X = x, Z = z, Keep = KeepAt(distance, level),
                    Height = ground.Height, SlopeX = slope.X, SlopeZ = slope.Y,
                    Cover = ground.Cover,
                };

                bool inStretch = max.X > regionMin.X && min.X < regionMax.X && max.Z > regionMin.Y && min.Z < regionMax.Y;
                if (inStretch && frustum.Sees(min, max))
                {
                    AddTo(into.View, tile, level, distance, FarGroupDistance);
                }

                if (shadows)
                {
                    Vector3 sweptMin = min + new Vector3(Math.Min(shadowReach.X, 0f), 0f, Math.Min(shadowReach.Y, 0f));
                    Vector3 sweptMax = max + new Vector3(Math.Max(shadowReach.X, 0f), 0f, Math.Max(shadowReach.Y, 0f));
                    bool shadesStretch = sweptMax.X > regionMin.X && sweptMin.X < regionMax.X && sweptMax.Z > regionMin.Y && sweptMin.Z < regionMax.Y;
                    if (shadesStretch && frustum.Sees(sweptMin, sweptMax))
                    {
                        AddTo(into.Shadow, tile, level, distance, FarGroupDistance);
                        boundsMin = Vector3.Min(boundsMin, min);
                        boundsMax = Vector3.Max(boundsMax, max);
                    }
                }
            }
        }

        into.BoundsMin = boundsMin;
        into.BoundsMax = boundsMax;
    }

    /// <summary>
    /// Puts a far tile's tiles of lawn (<see cref="CollectFarTile"/>) in this frame's list, after those
    /// already put there, and returns where they are. False if the buffer is full.
    /// </summary>
    public bool PlaceFarTile(FarListing listing, out FarTileLists lists)
    {
        var viewRuns = new TileRun[Groups * Levels];
        var shadowRuns = new TileRun[Groups * Levels];
        Span<Tile> tiles = MemoryMarshal.Cast<byte, Tile>(_buffers[_farSlot].Bytes);
        int needed = 0;
        foreach (List<Tile> list in listing.View) needed += list.Count;
        foreach (List<Tile> list in listing.Shadow) needed += list.Count;
        if (_farCount + needed > tiles.Length)
        {
            lists = default;
            return false;
        }

        _farCount = Write(tiles, _farCount, listing.View, viewRuns, listing.Span);
        _farCount = Write(tiles, _farCount, listing.Shadow, shadowRuns, listing.Span);
        lists = new FarTileLists(viewRuns, shadowRuns, listing.BoundsMin, listing.BoundsMax, listing.Shadows);
        return true;
    }

    /// <summary>The level of detail a tile this far from the camera (m) is drawn at.</summary>
    public static int LevelAt(float distance)
    {
        int level = 0;
        while (level < Levels - 1 && distance >= LevelEnd[level])
        {
            level++;
        }

        return level;
    }

    /// <summary>
    /// Share of a level's blades that are drawn at a distance. It falls from 1 to one half across
    /// each level, which is exactly what the next level starts with, so the lawn thins out
    /// gradually instead of in steps. (Each kind of plant also fades out towards the end of its
    /// own range; see <see cref="GrassLayer"/>.)
    /// </summary>
    private static float KeepAt(float distance, int level)
    {
        float start = level == 0 ? FullDetailDistance : LevelStart(level);
        float t = Math.Clamp((distance - start) / (LevelEnd[level] - start), 0f, 1f);
        float keep = 1f - 0.5f * t * t * (3f - 2f * t);

        // (A level drawn with the same cells as the one before carries on from where that one ended: a half.)
        return level > 0 && StrideAt(level) == StrideAt(level - 1) && level >= FirstSparseLevel + 1 ? 0.5f * keep : keep;
    }

    private unsafe void Upload(int frameSlot)
    {
        Span<Tile> tiles = MemoryMarshal.Cast<byte, Tile>(_buffers[frameSlot].Bytes);
        int count = 0;

        // Nearest levels first, so that if the list ever overflows it is the far lawn that is cut.
        count = Write(tiles, count, _view, _viewRuns);
        Write(tiles, count, _shadow, _shadowRuns);
    }

    private static int Write(Span<Tile> tiles, int count, List<Tile>[] lists, TileRun[] runs, uint span = 1)
    {
        for (int level = 0; level < Levels; level++)
        {
            for (int group = 0; group < Groups; group++)
            {
                List<Tile> list = lists[group * Levels + level];
                int fitting = Math.Min(list.Count, tiles.Length - count);
                CollectionsMarshal.AsSpan(list)[..fitting].CopyTo(tiles[count..]);
                runs[group * Levels + level] = new TileRun((uint)count, (uint)fitting, span);
                count += fitting;
            }
        }

        return count;
    }

    /// <summary>Puts a tile on the list of every group that has something on it, and is drawn as far.</summary>
    private static void AddTo(List<Tile>[] lists, in Tile tile, int level, float distance, float[]? groupDistance = null)
    {
        groupDistance ??= GroupDistance;
        for (int group = 0; group < Groups; group++)
        {
            if (distance < groupDistance[group] && Holds((TileGroup)group, tile.Cover))
            {
                lists[group * Levels + level].Add(tile);
            }
        }
    }

    /// <summary>True if what covers a tile's ground has anything of a group.</summary>
    private static bool Holds(TileGroup group, in PackedCover cover) => group switch
    {
        TileGroup.Lawn => LawnCover.Get(cover, LawnCover.GrassCover) != 0 || LawnCover.Get(cover, LawnCover.GrassPatchiness) != 0
            || LawnCover.Get(cover, LawnCover.Tussocks) != 0 || LawnCover.Get(cover, LawnCover.Thatch) != 0 || LawnCover.Get(cover, LawnCover.Weeds) != 0,
        TileGroup.Leaves => LawnCover.Get(cover, LawnCover.Leaves) != 0,
        TileGroup.Mulch => LawnCover.Get(cover, LawnCover.Mulch) != 0,
        TileGroup.Creepers => LawnCover.Get(cover, LawnCover.Creepers) != 0,
        _ => LawnCover.Get(cover, LawnCover.Gravel) != 0 || LawnCover.Get(cover, LawnCover.Stones) != 0,
    };

    /// <summary>True if a whole rectangle of ground lies on one of the strips or one of the patches.</summary>
    private static bool IsPaved(ReadOnlySpan<PavedStrip> paved, ReadOnlySpan<PavedPatch> patches, Vector2 min, Vector2 max)
    {
        foreach (PavedStrip strip in paved)
        {
            if (strip.Covers(min, max))
            {
                return true;
            }
        }

        foreach (PavedPatch patch in patches)
        {
            if (patch.Covers(min, max))
            {
                return true;
            }
        }

        return false;
    }

    public void Dispose()
    {
        foreach (GpuBuffer buffer in _buffers)
        {
            buffer.Dispose();
        }
    }
}
