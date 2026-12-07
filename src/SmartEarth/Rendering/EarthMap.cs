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
/// squares of the grid that changed, or came into reach, are sent to the GPU, and only when they do.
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
    private readonly List<(float Away, int Place, (int X, int Z) Chunk)> _wanted = [];
    private Earth? _earth;

    /// <summary>What one place in the picture holds.</summary>
    private struct Held
    {
        /// <summary>The square that is there; meaningless while <see cref="Blank"/>.</summary>
        public (int X, int Z) Chunk;

        /// <summary>True if the place holds untouched lawn and no square.</summary>
        public bool Blank;

        /// <summary>True if the square has changed since it was sent.</summary>
        public bool Stale;

        /// <summary>The lowest and highest the ground goes in the square (m).</summary>
        public float Low, High;
    }

    /// <summary>The picture. Sample it with <see cref="SamplerSet.LinearRepeat"/>.</summary>
    public GpuImage Image { get; }

    /// <summary>True if any worked ground is within reach of the camera this frame.</summary>
    public bool Any { get; private set; }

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

        Array.Fill(_held, new Held { Blank = true });
    }

    /// <summary>The place in the picture that a square of the grid goes to.</summary>
    private static int PlaceOf((int X, int Z) chunk) =>
        (chunk.X & (ChunksAcross - 1)) + (chunk.Z & (ChunksAcross - 1)) * ChunksAcross;

    /// <summary>The first of the squares that are kept, each way, for a camera standing at a spot.</summary>
    public static (int X, int Z) FirstChunk(Vector2 eye) => (
        (int)MathF.Floor(eye.X / Earth.ChunkSize) - ChunksAcross / 2,
        (int)MathF.Floor(eye.Y / Earth.ChunkSize) - ChunksAcross / 2);

    /// <summary>True if a square is in the picture as it now is, and so can be drawn; with the lowest and highest its ground goes (m).</summary>
    public bool Holds((int X, int Z) chunk, out float low, out float high)
    {
        ref Held held = ref _held[PlaceOf(chunk)];
        (low, high) = (held.Low, held.High);
        return !held.Blank && !held.Stale && held.Chunk == chunk;
    }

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
                _held[place].Stale = !_held[place].Blank;
            }
        }

        foreach ((int X, int Z) changed in earth.TakeChanged())
        {
            ref Held held = ref _held[PlaceOf(changed)];
            if (!held.Blank && held.Chunk == changed)
            {
                held.Stale = true;
            }
        }

        // What each place ought to hold: the one square of those within reach that falls on it.
        (int firstX, int firstZ) = FirstChunk(eye);
        _wanted.Clear();
        int regions = 0;
        Any = false;
        for (int z = firstZ; z < firstZ + ChunksAcross; z++)
        {
            for (int x = firstX; x < firstX + ChunksAcross; x++)
            {
                int place = PlaceOf((x, z));
                ref Held held = ref _held[place];
                if (earth.TryGetChunk((x, z), out _))
                {
                    Any = true;
                    if (held.Blank || held.Stale || held.Chunk != (x, z))
                    {
                        float away = Vector2.DistanceSquared(eye, new Vector2(x + 0.5f, z + 0.5f) * Earth.ChunkSize);
                        _wanted.Add((away, place, (x, z)));
                    }
                }
                else if (!held.Blank)
                {
                    held = new Held { Blank = true };
                    _regions[regions++] = Region(place, bufferOffset: 0);
                }
            }
        }

        if (_wanted.Count == 0 && regions == 0)
        {
            return;
        }

        // The nearest first, as many as there is room for; a place whose square has to wait shows untouched lawn meanwhile.
        _wanted.Sort((one, other) => one.Away.CompareTo(other.Away));
        Span<byte> staging = _staging[frame.Slot].Bytes;
        for (int n = 0; n < _wanted.Count; n++)
        {
            (_, int place, (int X, int Z) chunk) = _wanted[n];
            ref Held held = ref _held[place];
            if (n >= MostAtOnce)
            {
                if (!held.Blank)
                {
                    held = new Held { Blank = true };
                    _regions[regions++] = Region(place, bufferOffset: 0);
                }

                continue;
            }

            earth.TryGetChunk(chunk, out Earth.Chunk data);
            int offset = (n + 1) * ChunkBytes;
            (float low, float high) = Write(data, MemoryMarshal.Cast<byte, ushort>(staging.Slice(offset, ChunkBytes)));
            held = new Held { Chunk = chunk, Low = low, High = high };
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
        float low = 0f, high = 0f;
        for (int at = 0; at < chunk.Height.Length; at++)
        {
            float height = chunk.Height[at];
            low = MathF.Min(low, height);
            high = MathF.Max(high, height);
            texels[4 * at] = BitConverter.HalfToUInt16Bits((Half)height);
            texels[4 * at + 1] = Shares[chunk.Cover[at]];
            texels[4 * at + 2] = Shares[chunk.Loose[at]];
            texels[4 * at + 3] = Shares[chunk.Gravel[at]];
        }

        return (low, high);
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
