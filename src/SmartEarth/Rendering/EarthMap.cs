using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEarth.Ground;
using SmartEngine.Graphics.Vulkan;

namespace SmartEarth.Rendering;

/// <summary>
/// The worked ground round the camera as a picture the shaders can look things up in: for every
/// point of the grid (<see cref="Earth.Spacing"/> apart) how far the surface has gone up or down,
/// how much lawn is left, how loose the earth lies and which earth shows.
/// <para>
/// The picture is <see cref="Texels"/> points a side and wraps: the point with grid numbers
/// (i, j) is always the texel (i, j) modulo the size, so nothing moves in it as the camera walks,
/// and what comes into reach on one side takes the place of what went out on the other. Only the
/// squares of the grid that changed, or came into reach, are sent to the GPU, and only when they
/// do: a frame in which the ground was not worked and the camera stayed over the same square
/// costs nothing here at all.
/// </para>
/// </summary>
internal sealed unsafe class EarthMap : IDisposable
{
    /// <summary>Points along the side of the picture.</summary>
    public const int Texels = 2048;

    /// <summary>Squares of the grid along its side.</summary>
    public const int ChunksAcross = Texels / Earth.ChunkSamples;

    /// <summary>Metres the picture covers before it repeats.</summary>
    public const float Side = Texels * Earth.Spacing;

    /// <summary>
    /// How far from the camera the picture can be believed (m): a little less than the nearest it
    /// can come to the edge of the squares that are kept.
    /// </summary>
    public const float Reach = (ChunksAcross / 2 - 1) * Earth.ChunkSize - 2f;

    /// <summary>R = height (m), G = lawn left, B = how loose, A = how gravelly.</summary>
    private const Format TexelFormat = Format.R16G16B16A16Sfloat;

    private const int ChunkBytes = Earth.ChunkSamples * Earth.ChunkSamples * 4 * sizeof(ushort);

    /// <summary>Squares sent in one frame at most; the rest wait for the next (and show as untouched lawn till then).</summary>
    private const int MostAtOnce = 128;

    private readonly VulkanContext _ctx;
    private readonly GpuBuffer[] _staging = new GpuBuffer[FrameLoop.SlotCount];
    private readonly Held[] _held = new Held[ChunksAcross * ChunksAcross];
    private readonly BufferImageCopy[] _regions = new BufferImageCopy[ChunksAcross * ChunksAcross];
    private readonly List<(float Away, int Place, Earth.Chunk Chunk)> _wanted = [];
    private readonly List<Square> _squares = [];
    private Earth? _earth;
    private (int X, int Z) _first = (int.MinValue, int.MinValue);
    private bool _upToDate;

    /// <summary>What one place in the picture holds.</summary>
    private struct Held
    {
        /// <summary>The square that is there; null while the place holds untouched lawn.</summary>
        public Earth.Chunk? Chunk;

        /// <summary>True if the square has changed since it was sent.</summary>
        public bool Stale;

        /// <summary>The lowest and highest the ground goes in the square (m).</summary>
        public float Low, High;
    }

    /// <summary>A square of the ground that is in the picture as it now is, and so can be drawn.</summary>
    /// <param name="Low">The lowest its ground goes (m).</param>
    /// <param name="High">The highest.</param>
    public readonly record struct Square(Earth.Chunk Chunk, float Low, float High);

    /// <summary>The picture. Sample it with <see cref="SamplerSet.LinearRepeat"/>.</summary>
    public GpuImage Image { get; }

    /// <summary>The squares of worked ground within reach of the camera that the picture holds this frame.</summary>
    public ReadOnlySpan<Square> Squares => CollectionsMarshal.AsSpan(_squares);

    public EarthMap(VulkanContext ctx)
    {
        _ctx = ctx;
        Image = new GpuImage(
            ctx, new Extent3D(Texels, Texels, 1), TexelFormat, ImageUsageFlags.TransferDstBit | ImageUsageFlags.SampledBit);
        for (int slot = 0; slot < _staging.Length; slot++)
        {
            _staging[slot] = new GpuBuffer(ctx, (ulong)((MostAtOnce + 1) * ChunkBytes), BufferUsageFlags.TransferSrcBit);

            // The first square's worth of every staging buffer is untouched lawn, for places that lose their square.
            Span<ushort> blank = MemoryMarshal.Cast<byte, ushort>(_staging[slot].Bytes[..ChunkBytes]);
            ushort one = BitConverter.HalfToUInt16Bits((Half)1f);
            for (int at = 0; at < blank.Length; at += 4)
            {
                (blank[at], blank[at + 1], blank[at + 2], blank[at + 3]) = (0, one, 0, 0);
            }
        }

        // Untouched lawn everywhere to begin with.
        Vk vk = ctx.Vk;
        CommandBuffer cmd = ctx.BeginImmediate();
        Image.Transition(cmd, ImageLayout.TransferDstOptimal);
        ClearColorValue untouched = new(0f, 1f, 0f, 0f);
        ImageSubresourceRange whole = new(ImageAspectFlags.ColorBit, 0, 1, 0, 1);
        vk.CmdClearColorImage(cmd, Image.Handle, ImageLayout.TransferDstOptimal, &untouched, 1, &whole);
        Image.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        ctx.SubmitImmediate(cmd);
    }

    /// <summary>The place in the picture that a square of the grid goes to.</summary>
    private static int PlaceOf(int x, int z) => (x & (ChunksAcross - 1)) + (z & (ChunksAcross - 1)) * ChunksAcross;

    /// <summary>The first of the squares that are kept, each way, for a camera standing at a spot.</summary>
    private static (int X, int Z) FirstChunk(Vector2 eye) => (
        (int)MathF.Floor(eye.X / Earth.ChunkSize) - ChunksAcross / 2,
        (int)MathF.Floor(eye.Y / Earth.ChunkSize) - ChunksAcross / 2);

    /// <summary>
    /// Brings the picture up to date with the ground round the camera. Records into the frame's
    /// command buffer, outside any pass, before anything that looks at the picture.
    /// </summary>
    public void Update(in Frame frame, Earth earth, Vector2 eye)
    {
        if (!ReferenceEquals(earth, _earth))
        {
            // Other ground altogether: nothing that is held is to be believed.
            _earth = earth;
            earth.TakeChanged();
            for (int place = 0; place < _held.Length; place++)
            {
                _held[place].Stale = _held[place].Chunk is not null;
            }

            _upToDate = false;
        }

        // The squares that have changed: if the picture holds one, it holds it as it was.
        foreach (Earth.Chunk changed in earth.TakeChanged())
        {
            ref Held held = ref _held[PlaceOf(changed.X, changed.Z)];
            held.Stale |= ReferenceEquals(held.Chunk, changed);
            _upToDate = false;
        }

        (int firstX, int firstZ) = FirstChunk(eye);
        if (_upToDate && (firstX, firstZ) == _first)
        {
            return;   // nothing has changed and nothing has come into reach: the picture is as it should be
        }

        // What each place ought to hold: the one square of those within reach that falls on it.
        _first = (firstX, firstZ);
        _wanted.Clear();
        _squares.Clear();
        int regions = 0;
        for (int z = firstZ; z < firstZ + ChunksAcross; z++)
        {
            for (int x = firstX; x < firstX + ChunksAcross; x++)
            {
                int place = PlaceOf(x, z);
                ref Held held = ref _held[place];
                if (earth.TryGetChunk((x, z), out Earth.Chunk chunk))
                {
                    if (held.Stale || !ReferenceEquals(held.Chunk, chunk))
                    {
                        float away = Vector2.DistanceSquared(eye, new Vector2(x + 0.5f, z + 0.5f) * Earth.ChunkSize);
                        _wanted.Add((away, place, chunk));
                    }
                    else
                    {
                        _squares.Add(new Square(chunk, held.Low, held.High));
                    }
                }
                else if (held.Chunk is not null)
                {
                    held = default;
                    _regions[regions++] = Region(place, bufferOffset: 0);
                }
            }
        }

        _upToDate = _wanted.Count <= MostAtOnce;
        if (_wanted.Count == 0 && regions == 0)
        {
            return;
        }

        // The nearest first, as many as there is room for; a place whose square has to wait shows untouched lawn meanwhile.
        if (_wanted.Count > MostAtOnce)
        {
            _wanted.Sort(static (one, other) => one.Away.CompareTo(other.Away));
        }

        Span<byte> staging = _staging[frame.Slot].Bytes;
        for (int n = 0; n < _wanted.Count; n++)
        {
            (_, int place, Earth.Chunk chunk) = _wanted[n];
            ref Held held = ref _held[place];
            if (n >= MostAtOnce)
            {
                if (held.Chunk is not null)
                {
                    held = default;
                    _regions[regions++] = Region(place, bufferOffset: 0);
                }

                continue;
            }

            int offset = (n + 1) * ChunkBytes;
            (float low, float high) = Write(chunk, MemoryMarshal.Cast<byte, ushort>(staging.Slice(offset, ChunkBytes)));
            held = new Held { Chunk = chunk, Low = low, High = high };
            _squares.Add(new Square(chunk, low, high));
            _regions[regions++] = Region(place, (ulong)offset);
        }

        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        Image.Transition(cmd, ImageLayout.TransferDstOptimal);
        fixed (BufferImageCopy* first = _regions)
        {
            vk.CmdCopyBufferToImage(cmd, _staging[frame.Slot].Handle, Image.Handle, ImageLayout.TransferDstOptimal, (uint)regions, first);
        }

        Image.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
    }

    /// <summary>One square's worth of the staging buffer, to the place in the picture it belongs.</summary>
    private static BufferImageCopy Region(int place, ulong bufferOffset) => new()
    {
        BufferOffset = bufferOffset,
        ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
        ImageOffset = new Offset3D(place % ChunksAcross * Earth.ChunkSamples, place / ChunksAcross * Earth.ChunkSamples, 0),
        ImageExtent = new Extent3D(Earth.ChunkSamples, Earth.ChunkSamples, 1),
    };

    /// <summary>Writes a square out as texels, and says how low and how high its ground goes.</summary>
    private static (float Low, float High) Write(Earth.Chunk chunk, Span<ushort> texels)
    {
        short low = 0, high = 0, last = 0;
        ushort lastTexel = 0;   // (most of a square is level, and its neighbours are much alike: a height is seldom worked out twice running)
        for (int at = 0; at < chunk.Height.Length; at++)
        {
            short height = chunk.Height[at];
            if (height != last)
            {
                last = height;
                lastTexel = BitConverter.HalfToUInt16Bits((Half)(height * Earth.HeightUnit));
                low = Math.Min(low, height);
                high = Math.Max(high, height);
            }

            texels[4 * at] = lastTexel;
            texels[4 * at + 1] = Shares[chunk.Cover[at]];
            texels[4 * at + 2] = Shares[chunk.Loose[at]];
            texels[4 * at + 3] = Shares[chunk.Gravel[at]];
        }

        return (low * Earth.HeightUnit, high * Earth.HeightUnit);
    }

    /// <summary>The shares 0 to 1 a byte can hold, as the texels have them.</summary>
    private static readonly ushort[] Shares = [.. Enumerable.Range(0, 256).Select(share => BitConverter.HalfToUInt16Bits((Half)(share / 255f)))];

    public void Dispose()
    {
        foreach (GpuBuffer buffer in _staging)
        {
            buffer.Dispose();
        }

        Image.Dispose();
    }
}
