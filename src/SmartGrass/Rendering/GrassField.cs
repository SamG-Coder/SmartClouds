using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;
using SmartGrass.Lawn;

namespace SmartGrass.Rendering;

/// <summary>A run of consecutive tiles in the tile list.</summary>
internal readonly record struct TileRun(uint First, uint Count);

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
    public const int Levels = 4;

    /// <summary>Distance from the camera (m) at which each level of detail ends. The last is where the lawn stops being drawn as blades.</summary>
    private static readonly float[] LevelEnd = [4f, 8f, ThinningStart, DrawDistance];

    /// <summary>Distance from the camera (m) at which shadows start to fade, and at which there are none.</summary>
    public const float ShadowFadeStart = 7f;
    public const float ShadowEnd = 9f;

    /// <summary>Distance (m) at which the ground starts to take over the colour of the thinning blades.</summary>
    public const float ThinningStart = 16f;

    /// <summary>Distance (m) beyond which no blades are drawn.</summary>
    public const float DrawDistance = 32f;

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

    /// <summary>One entry of the tile list. Mirrors <c>Tile</c> in <c>Shaders/include/layer.glsl</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Tile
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

    public unsafe GrassField(VulkanContext ctx)
    {
        for (int i = 0; i < _buffers.Length; i++)
        {
            _buffers[i] = new GpuBuffer(ctx, (ulong)(Capacity * sizeof(Tile)), BufferUsageFlags.StorageBufferBit);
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

        int range = (int)MathF.Ceiling(DrawDistance / TileSize);
        int centreX = (int)MathF.Floor(eye.X / TileSize);
        int centreZ = (int)MathF.Floor(eye.Z / TileSize);

        for (int z = centreZ - range; z <= centreZ + range; z++)
        {
            for (int x = centreX - range; x <= centreX + range; x++)
            {
                // Level lawn, or the ground under the tile, taken as flat; the tile's box reaches from
                // its lowest corner to the tallest plant over its highest.
                float flatAway = Vector2.Distance(new Vector2(eye.X, eye.Z), new Vector2((x + 0.5f) * TileSize, (z + 0.5f) * TileSize));
                if (flatAway >= DrawDistance)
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
                if (distance >= DrawDistance || IsPaved(paved, patches, new Vector2(min.X, min.Z), new Vector2(max.X, max.Z)))
                {
                    continue;
                }

                int level = LevelAt(distance);
                Tile tile = new()
                {
                    X = x, Z = z, Keep = KeepAt(distance, level),
                    Height = ground.Height, SlopeX = ground.Slope.X, SlopeZ = ground.Slope.Y,
                    Cover = ground.Cover,
                };

                if (frustum.Sees(min, max))
                {
                    AddTo(_view, tile, level, distance);
                }

                // A tile casts a shadow into view if the box swept by its shadow is in view.
                if (sunUp && distance < ShadowEnd + shadowLength)
                {
                    Vector3 sweptMin = min + new Vector3(Math.Min(shadowReach.X, 0f), 0f, Math.Min(shadowReach.Y, 0f));
                    Vector3 sweptMax = max + new Vector3(Math.Max(shadowReach.X, 0f), 0f, Math.Max(shadowReach.Y, 0f));
                    if (frustum.Sees(sweptMin, sweptMax))
                    {
                        AddTo(_shadow, tile, level, distance);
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

    private static int LevelAt(float distance)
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
        return 1f - 0.5f * t * t * (3f - 2f * t);
    }

    private unsafe void Upload(int frameSlot)
    {
        Span<Tile> tiles = MemoryMarshal.Cast<byte, Tile>(_buffers[frameSlot].Bytes);
        int count = 0;

        // Nearest levels first, so that if the list ever overflows it is the far lawn that is cut.
        count = Write(tiles, count, _view, _viewRuns);
        Write(tiles, count, _shadow, _shadowRuns);
    }

    private static int Write(Span<Tile> tiles, int count, List<Tile>[] lists, TileRun[] runs)
    {
        for (int level = 0; level < Levels; level++)
        {
            for (int group = 0; group < Groups; group++)
            {
                List<Tile> list = lists[group * Levels + level];
                int fitting = Math.Min(list.Count, tiles.Length - count);
                CollectionsMarshal.AsSpan(list)[..fitting].CopyTo(tiles[count..]);
                runs[group * Levels + level] = new TileRun((uint)count, (uint)fitting);
                count += fitting;
            }
        }

        return count;
    }

    /// <summary>Puts a tile on the list of every group that has something on it, and is drawn as far.</summary>
    private static void AddTo(List<Tile>[] lists, in Tile tile, int level, float distance)
    {
        for (int group = 0; group < Groups; group++)
        {
            if (distance < GroupDistance[group] && Holds((TileGroup)group, tile.Cover))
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
