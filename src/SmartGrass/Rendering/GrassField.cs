using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartGrass.Rendering;

/// <summary>A run of consecutive tiles in the tile list.</summary>
internal readonly record struct TileRun(uint First, uint Count);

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

        public float Unused;
    }

    private readonly GpuBuffer[] _buffers = new GpuBuffer[FrameLoop.SlotCount];
    private readonly List<Tile>[] _view = new List<Tile>[Levels];
    private readonly List<Tile>[] _shadow = new List<Tile>[Levels];
    private readonly TileRun[] _viewRuns = new TileRun[Levels];
    private readonly TileRun[] _shadowRuns = new TileRun[Levels];
    private readonly Plane[] _frustum = new Plane[6];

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

        for (int i = 0; i < Levels; i++)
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
    public void Update(int frameSlot, Vector3 eye, in Matrix4x4 viewProjection, Vector3 toSun)
    {
        foreach (List<Tile> list in _view) list.Clear();
        foreach (List<Tile> list in _shadow) list.Clear();
        ExtractFrustum(in viewProjection);

        // A plant's shadow lands up to this far from it, on the side away from the sun.
        bool sunUp = toSun.Y > 0.02f;
        Vector2 awayFromSun = new Vector2(-toSun.X, -toSun.Z);
        float shadowLength = sunUp ? Math.Min(MaxPlantHeight * awayFromSun.Length() / toSun.Y, MaxShadowLength) : 0f;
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
                Vector3 min = new(x * TileSize - Overhang, 0f, z * TileSize - Overhang);
                Vector3 max = new((x + 1) * TileSize + Overhang, MaxPlantHeight, (z + 1) * TileSize + Overhang);
                float distance = Vector3.Distance(eye, new Vector3((x + 0.5f) * TileSize, 0f, (z + 0.5f) * TileSize));
                if (distance >= DrawDistance)
                {
                    continue;
                }

                int level = LevelAt(distance);
                Tile tile = new() { X = x, Z = z, Keep = KeepAt(distance, level) };

                if (InFrustum(min, max))
                {
                    _view[level].Add(tile);
                }

                // A tile casts a shadow into view if the box swept by its shadow is in view.
                if (sunUp && distance < ShadowEnd + shadowLength)
                {
                    Vector3 sweptMin = min + new Vector3(Math.Min(shadowReach.X, 0f), 0f, Math.Min(shadowReach.Y, 0f));
                    Vector3 sweptMax = max + new Vector3(Math.Max(shadowReach.X, 0f), 0f, Math.Max(shadowReach.Y, 0f));
                    if (InFrustum(sweptMin, sweptMax))
                    {
                        _shadow[level].Add(tile);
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

    private static int Write(Span<Tile> tiles, int count, List<Tile>[] levels, TileRun[] runs)
    {
        for (int level = 0; level < Levels; level++)
        {
            List<Tile> list = levels[level];
            int fitting = Math.Min(list.Count, tiles.Length - count);
            CollectionsMarshal.AsSpan(list)[..fitting].CopyTo(tiles[count..]);
            runs[level] = new TileRun((uint)count, (uint)fitting);
            count += fitting;
        }

        return count;
    }

    /// <summary>
    /// The six planes of the view volume, facing inwards. With row vectors, clip = v * M, so each
    /// clip coordinate is a dot product with a column of M, and "inside" is -w &lt;= x, y &lt;= w and 0 &lt;= z &lt;= w.
    /// </summary>
    private void ExtractFrustum(in Matrix4x4 m)
    {
        Vector4 x = new(m.M11, m.M21, m.M31, m.M41);
        Vector4 y = new(m.M12, m.M22, m.M32, m.M42);
        Vector4 z = new(m.M13, m.M23, m.M33, m.M43);
        Vector4 w = new(m.M14, m.M24, m.M34, m.M44);

        _frustum[0] = new Plane(w + x);
        _frustum[1] = new Plane(w - x);
        _frustum[2] = new Plane(w + y);
        _frustum[3] = new Plane(w - y);
        _frustum[4] = new Plane(z);
        _frustum[5] = new Plane(w - z);
    }

    /// <summary>False only if the box is entirely outside one of the planes (a few boxes just outside a corner pass).</summary>
    private bool InFrustum(Vector3 min, Vector3 max)
    {
        foreach (Plane plane in _frustum)
        {
            // The corner of the box furthest along the plane's normal.
            Vector3 corner = new(
                plane.Normal.X >= 0f ? max.X : min.X,
                plane.Normal.Y >= 0f ? max.Y : min.Y,
                plane.Normal.Z >= 0f ? max.Z : min.Z);
            if (Vector3.Dot(plane.Normal, corner) + plane.D < 0f)
            {
                return false;
            }
        }

        return true;
    }

    public void Dispose()
    {
        foreach (GpuBuffer buffer in _buffers)
        {
            buffer.Dispose();
        }
    }
}
