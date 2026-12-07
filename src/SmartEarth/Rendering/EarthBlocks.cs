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
    private readonly List<Block> _view = [];
    private readonly List<Block> _shade = [];

    /// <summary>The blocks the camera sees: the first of them in the list, and how many. They are in order of size, the smallest first.</summary>
    public (uint First, uint Count) View { get; private set; }

    private readonly (uint First, uint Count)[] _sized = new (uint, uint)[Levels];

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

    /// <summary>Lists the blocks for a camera and writes them to the frame slot's buffer.</summary>
    /// <param name="map">The picture of the ground as the GPU has it: only what is in it is drawn.</param>
    public void Select(int frameSlot, Earth earth, EarthMap map, Vector3 eye, in Matrix4x4 viewProjection)
    {
        _view.Clear();
        _shade.Clear();
        if (map.Any)
        {
            var frustum = new Frustum(in viewProjection);
            Vector2 spot = new(eye.X, eye.Z);
            (int firstX, int firstZ) = EarthMap.FirstChunk(spot);
            for (int z = firstZ; z < firstZ + EarthMap.ChunksAcross; z++)
            {
                for (int x = firstX; x < firstX + EarthMap.ChunksAcross; x++)
                {
                    if (!earth.TryGetChunk((x, z), out Earth.Chunk chunk) || !map.Holds((x, z), out float low, out float high))
                    {
                        continue;
                    }

                    var node = new Node(chunk.Worked, x * Earth.BlocksAcross, z * Earth.BlocksAcross, low - 0.05f, high + 0.08f);
                    Visit(in node, 0, 0, Levels - 1, eye, in frustum);
                    if (high - low > ShadeRelief)
                    {
                        CastShade(in node, spot);
                    }
                }
            }
        }

        // In order of size, so that whoever draws something on blocks of one size only finds them together.
        _view.Sort(static (one, other) => one.Level.CompareTo(other.Level));
        int view = Math.Min(_view.Count, Capacity), shade = Math.Min(_shade.Count, Capacity - view);
        Array.Clear(_sized);
        for (int n = 0; n < view; n++)
        {
            int level = (int)_view[n].Level;
            _sized[level] = (_sized[level].Count == 0 ? (uint)n : _sized[level].First, _sized[level].Count + 1);
        }

        Span<Block> list = MemoryMarshal.Cast<byte, Block>(_buffers[frameSlot].Bytes);
        CollectionsMarshal.AsSpan(_view)[..view].CopyTo(list);
        CollectionsMarshal.AsSpan(_shade)[..shade].CopyTo(list[view..]);
        View = (0, (uint)view);
        Shade = ((uint)view, (uint)shade);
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

    /// <summary>Lists a part of a square for the camera, as one block or as the four it is cut into.</summary>
    /// <param name="x">Where the part starts in the square, in smallest blocks.</param>
    /// <param name="level">The size of the part.</param>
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

        // How near the camera comes to it, taking the ground as level: the measure the vertex shader uses as well.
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

        _view.Add(new Block { X = corner.X, Z = corner.Y, Size = size, Level = level });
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
