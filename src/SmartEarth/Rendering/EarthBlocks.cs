using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEarth.Ground;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;

namespace SmartEarth.Rendering;

/// <summary>
/// Decides what of the worked ground is drawn, and how finely. The ground is drawn in square
/// blocks, every one the same grid of <see cref="Quads"/> by <see cref="Quads"/> quads whatever
/// its size: a block right at the camera's feet is 20 cm across and its quads a few millimetres,
/// one far off is a whole square of the ground's grid. Each frame this lists the blocks the
/// camera can see that have anything in them - a hole in a lawn costs a hole's worth of blocks,
/// not a lawn's - and, apart from those, coarse blocks for the shade the ground casts.
/// <para>
/// Where a block borders a coarser one its vertices slide onto the coarser grid before they get
/// there (<c>Shaders/earth.vert</c>), so there are no cracks between sizes. That works because of
/// how the sizes are chosen: a block is cut in four when the camera is within the range of the
/// next finer size, and the ranges are far enough apart (<see cref="Range"/>).
/// </para>
/// </summary>
internal sealed class EarthBlocks : IDisposable
{
    /// <summary>Quads along the side of a block. BLOCK_QUADS in <c>Shaders/include/earth_blocks.glsl</c>.</summary>
    public const int Quads = 32;

    /// <summary>Vertices a block is drawn with: a strip to each row of quads, its first and last vertex doubled to join the rows.</summary>
    public const uint VerticesPerBlock = Quads * (2 * Quads + 4);

    /// <summary>How many sizes of block there are: the smallest is one part of a square (<see cref="Earth.BlockSamples"/> points), each next twice that.</summary>
    public const int Levels = 5;

    /// <summary>
    /// Distance from the camera (m) within which blocks of each size but the largest are used: a
    /// block larger than that is cut in four if it comes nearer. RANGE in <c>Shaders/include/earth_blocks.glsl</c>.
    /// </summary>
    public static readonly float[] Range = [2.4f, 6f, 15f, 37.5f];

    /// <summary>The size of block used for the shade the ground casts: as fine as the grid of the ground itself.</summary>
    private const int ShadeLevel = 3;

    /// <summary>How far from the camera the ground still casts shade (m), and how little relief (m) casts none worth drawing.</summary>
    private const float ShadeReach = 45f, ShadeRelief = 0.012f;

    private const int Capacity = 8192;

    /// <summary>One entry of the list. Mirrors <c>Block</c> in <c>Shaders/include/earth_blocks.glsl</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Block
    {
        /// <summary>The corner with the least x and z (m).</summary>
        public float X, Z;

        /// <summary>Length of its side (m).</summary>
        public float Size;

        /// <summary>Which size it is, from 0 for the smallest.</summary>
        public float Level;
    }

    private readonly GpuBuffer[] _buffers = new GpuBuffer[FrameLoop.SlotCount];
    private readonly List<Block>[] _view = [[], [], [], [], []];   // the blocks the camera sees, a list to each size
    private readonly List<Block> _shade = [];
    private readonly (uint First, uint Count)[] _sized = new (uint, uint)[Levels];

    /// <summary>The blocks the camera sees: the first of them in the list, and how many. They are in order of size, the smallest first.</summary>
    public (uint First, uint Count) View { get; private set; }

    /// <summary>Those of the blocks the camera sees that are of one size (0 for the smallest).</summary>
    public (uint First, uint Count) Sized(int level) => _sized[level];

    /// <summary>The blocks that cast shade.</summary>
    public (uint First, uint Count) Shade { get; private set; }

    public unsafe EarthBlocks(VulkanContext ctx)
    {
        for (int slot = 0; slot < _buffers.Length; slot++)
        {
            _buffers[slot] = new GpuBuffer(ctx, (ulong)(Capacity * sizeof(Block)), BufferUsageFlags.StorageBufferBit);
        }
    }

    /// <summary>The list of one frame slot (a storage buffer for the vertex shaders).</summary>
    public GpuBuffer List(int frameSlot) => _buffers[frameSlot];

    /// <summary>Empties the lists: nothing of the ground is drawn this frame.</summary>
    public void Clear()
    {
        View = default;
        Shade = default;
        Array.Clear(_sized);
    }

    /// <summary>The lowest and highest the land goes under each square of the ground that has been asked (m): the land does not change.</summary>
    private readonly Dictionary<(int X, int Z), (float Low, float High)> _land = [];

    /// <summary>Lists the blocks for a camera and writes them to the frame slot's buffer.</summary>
    /// <param name="map">The picture of the ground as the GPU has it: only the squares in it are drawn.</param>
    /// <param name="under">The land the earth lies on (Earth.Under), or null for level ground at 0.</param>
    /// <param name="eyeAbove">How high the camera is over the ground under it: the measure of distance the shaders use as well.</param>
    public void Select(int frameSlot, EarthMap map, Vector3 eye, in Matrix4x4 viewProjection, Func<Vector2, float>? under, float eyeAbove)
    {
        foreach (List<Block> blocks in _view)
        {
            blocks.Clear();
        }

        _shade.Clear();
        var frustum = new Frustum(in viewProjection);
        Vector2 spot = new(eye.X, eye.Z);
        foreach (EarthMap.Square square in map.Squares)
        {
            (float landLow, float landHigh) = LandUnder(square.Chunk, under);
            var node = new Node(
                square.Chunk.Worked, square.Chunk.X * Earth.BlocksAcross, square.Chunk.Z * Earth.BlocksAcross,
                square.Low + landLow - 0.05f, square.High + landHigh + 0.08f);
            Visit(in node, 0, 0, Levels - 1, eye with { Y = eyeAbove }, in frustum);
            if (square.High - square.Low > ShadeRelief)
            {
                CastShade(in node, spot);
            }
        }

        // Into the buffer in order of size, so that whoever draws something on blocks of one size only finds them together.
        Span<Block> list = MemoryMarshal.Cast<byte, Block>(_buffers[frameSlot].Bytes);
        int written = 0;
        for (int level = 0; level < Levels; level++)
        {
            int count = Math.Min(_view[level].Count, Capacity - written);
            CollectionsMarshal.AsSpan(_view[level])[..count].CopyTo(list[written..]);
            _sized[level] = ((uint)written, (uint)count);
            written += count;
        }

        int shade = Math.Min(_shade.Count, Capacity - written);
        CollectionsMarshal.AsSpan(_shade)[..shade].CopyTo(list[written..]);
        View = (0, (uint)written);
        Shade = ((uint)written, (uint)shade);
    }

    /// <summary>A square of the ground's grid while it is being cut into blocks.</summary>
    /// <param name="Worked">Which of its smallest blocks have anything in them, a row to each number.</param>
    /// <param name="FirstX">The number of its first smallest block along x, counted over the whole ground.</param>
    /// <param name="FirstZ">... and along z.</param>
    /// <param name="Low">The lowest its ground goes (m), with room to spare.</param>
    /// <param name="High">The highest.</param>
    private readonly record struct Node(ushort[] Worked, int FirstX, int FirstZ, float Low, float High)
    {
        /// <summary>Side of the smallest block (m).</summary>
        public const float Smallest = Earth.BlockSamples * Earth.Spacing;

        /// <summary>True if any of the smallest blocks in a part of the square has anything in it.</summary>
        public bool AnyIn(int x, int z, int across)
        {
            int columns = ((1 << across) - 1) << x;
            for (int row = z; row < z + across; row++)
            {
                if ((Worked[row] & columns) != 0)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The lowest and highest the land goes under a square of the ground (m), with a little to spare: 0 on level ground.</summary>
    private (float Low, float High) LandUnder(Earth.Chunk chunk, Func<Vector2, float>? under)
    {
        if (under is null)
        {
            return (0f, 0f);
        }

        if (_land.TryGetValue((chunk.X, chunk.Z), out (float Low, float High) known))
        {
            return known;
        }

        const int Across = 6;
        float low = float.MaxValue, high = float.MinValue;
        for (int b = 0; b <= Across; b++)
        {
            for (int a = 0; a <= Across; a++)
            {
                float height = under(new Vector2(chunk.X + (float)a / Across, chunk.Z + (float)b / Across) * Earth.ChunkSize);
                (low, high) = (MathF.Min(low, height), MathF.Max(high, height));
            }
        }

        // (Between the samples it may go a little further.)
        float more = 0.1f + 0.2f * (high - low);
        return _land[(chunk.X, chunk.Z)] = (low - more, high + more);
    }

    /// <summary>Lists a part of a square for the camera, as one block or as the four it is cut into.</summary>
    /// <param name="x">Where the part starts in the square, in smallest blocks.</param>
    /// <param name="level">The size of the part.</param>
    /// <param name="eye">The camera, its height taken over the ground under it (the measure of distance).</param>
    private void Visit(in Node node, int x, int z, int level, Vector3 eye, in Frustum frustum)
    {
        int across = 1 << level;
        if (!node.AnyIn(x, z, across))
        {
            return;
        }

        float size = across * Node.Smallest;
        Vector2 corner = new((node.FirstX + x) * Node.Smallest, (node.FirstZ + z) * Node.Smallest);
        if (!frustum.Sees(new Vector3(corner.X, node.Low, corner.Y), new Vector3(corner.X + size, node.High, corner.Y + size)))
        {
            return;
        }

        // How near the camera comes to it, taking the ground as level at the height under the camera: the measure the vertex shader uses as well.
        float nearX = Math.Clamp(eye.X, corner.X, corner.X + size) - eye.X, nearZ = Math.Clamp(eye.Z, corner.Y, corner.Y + size) - eye.Z;
        float away = MathF.Sqrt(nearX * nearX + nearZ * nearZ + eye.Y * eye.Y);
        if (level > 0 && away < Range[level - 1])
        {
            int half = across / 2;
            Visit(in node, x, z, level - 1, eye, in frustum);
            Visit(in node, x + half, z, level - 1, eye, in frustum);
            Visit(in node, x, z + half, level - 1, eye, in frustum);
            Visit(in node, x + half, z + half, level - 1, eye, in frustum);
            return;
        }

        _view[level].Add(new Block { X = corner.X, Z = corner.Y, Size = size, Level = level });
    }

    /// <summary>Lists what of a square casts shade: its parts of one size, wherever the camera looks.</summary>
    private void CastShade(in Node node, Vector2 spot)
    {
        int across = 1 << ShadeLevel;
        float size = across * Node.Smallest;
        for (int z = 0; z < Earth.BlocksAcross; z += across)
        {
            for (int x = 0; x < Earth.BlocksAcross; x += across)
            {
                Vector2 corner = new((node.FirstX + x) * Node.Smallest, (node.FirstZ + z) * Node.Smallest);
                if (node.AnyIn(x, z, across) && Vector2.Distance(corner + new Vector2(0.5f * size), spot) < ShadeReach)
                {
                    _shade.Add(new Block { X = corner.X, Z = corner.Y, Size = size, Level = ShadeLevel });
                }
            }
        }
    }

    public void Dispose()
    {
        foreach (GpuBuffer buffer in _buffers)
        {
            buffer.Dispose();
        }
    }
}
