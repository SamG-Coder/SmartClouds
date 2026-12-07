using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartWorld.Land;

namespace SmartWorld.Rendering;

/// <summary>
/// The land round the camera (<see cref="LandAround"/>) as two images on the GPU, for whoever
/// draws the ground and what grows on it. The squares lie side by side, finest first, each
/// <see cref="LandAround.Side"/> texels square and wrapped round as the land's are:
/// <list type="bullet">
/// <item><see cref="Heights"/> (two 32-bit floats a texel): the ground's height (m) and how deep water stands on it (m).</item>
/// <item><see cref="Covers"/> (four 32-bit whole numbers a texel): what covers the ground, packed as <see cref="Biomes.GroundCover.Pack"/> packs it.</item>
/// </list>
/// Read them texel by texel (texelFetch): a block that has just come in is in them from the frame
/// whose <see cref="LandAround.Window"/> first says so.
/// </summary>
public sealed unsafe class LandImages : IDisposable
{
    private const int HeightBytes = LandAround.BlockSide * LandAround.BlockSide * 8;
    private const int CoverBytes = LandAround.BlockSide * LandAround.BlockSide * 16;
    private const int BlockBytes = HeightBytes + CoverBytes;

    private readonly VulkanContext _ctx;
    private readonly GpuBuffer[] _staging = new GpuBuffer[FrameLoop.SlotCount];
    private readonly BufferImageCopy[] _heightRegions = new BufferImageCopy[LandAround.MostPerFrame];
    private readonly BufferImageCopy[] _coverRegions = new BufferImageCopy[LandAround.MostPerFrame];

    public GpuImage Heights { get; }

    public GpuImage Covers { get; }

    /// <summary>Makes the images, and puts into them everything the land holds now.</summary>
    public LandImages(VulkanContext ctx, LandAround land)
    {
        _ctx = ctx;
        var extent = new Extent3D((uint)(LandAround.Side * land.Levels), LandAround.Side, 1);
        const ImageUsageFlags usage = ImageUsageFlags.TransferDstBit | ImageUsageFlags.SampledBit;
        Heights = new GpuImage(ctx, extent, Format.R32G32Sfloat, usage);
        Covers = new GpuImage(ctx, extent, Format.R32G32B32A32Uint, usage);
        for (int slot = 0; slot < _staging.Length; slot++)
        {
            _staging[slot] = new GpuBuffer(ctx, (ulong)(LandAround.MostPerFrame * BlockBytes), BufferUsageFlags.TransferSrcBit);
        }

        // Everything at once, through a buffer of its own: the land is whole from the first frame.
        IReadOnlyList<LandAround.Arrived> all = land.Arrivals;
        using var start = new GpuBuffer(ctx, (ulong)(Math.Max(all.Count, 1) * BlockBytes), BufferUsageFlags.TransferSrcBit);
        var heightRegions = new BufferImageCopy[all.Count];
        var coverRegions = new BufferImageCopy[all.Count];
        Write(all, start.Bytes, heightRegions, coverRegions, all.Count);
        CommandBuffer cmd = ctx.BeginImmediate();
        Copy(cmd, start, heightRegions, coverRegions, all.Count);
        ctx.SubmitImmediate(cmd);
    }

    /// <summary>Copies in the blocks that have come into the land this frame (call after <see cref="LandAround.Update"/>).</summary>
    public void Update(in Frame frame, LandAround land)
    {
        IReadOnlyList<LandAround.Arrived> arrived = land.Arrivals;
        if (arrived.Count == 0)
        {
            return;
        }

        int count = Math.Min(arrived.Count, LandAround.MostPerFrame);
        Write(arrived, _staging[frame.Slot].Bytes, _heightRegions, _coverRegions, count);
        Copy(frame.CommandBuffer, _staging[frame.Slot], _heightRegions, _coverRegions, count);
    }

    /// <summary>Lays the blocks out in a buffer, heights first then covers, and says where each goes.</summary>
    private static void Write(IReadOnlyList<LandAround.Arrived> blocks, Span<byte> into, BufferImageCopy[] heights, BufferImageCopy[] covers, int count)
    {
        for (int n = 0; n < count; n++)
        {
            LandAround.Arrived arrived = blocks[n];
            int heightAt = n * BlockBytes, coverAt = heightAt + HeightBytes;
            Span<float> heightTexels = MemoryMarshal.Cast<byte, float>(into.Slice(heightAt, HeightBytes));
            Span<Biomes.GroundCover.Packed> coverTexels = MemoryMarshal.Cast<byte, Biomes.GroundCover.Packed>(into.Slice(coverAt, CoverBytes));
            LandAround.Block block = arrived.Block;
            for (int at = 0; at < block.Ground.Length; at++)
            {
                (heightTexels[2 * at], heightTexels[2 * at + 1]) = (block.Ground[at], block.Depth[at]);
                coverTexels[at] = block.Cover[at];
            }

            var offset = new Offset3D(
                arrived.Level * LandAround.Side + arrived.PlaceX * LandAround.BlockSide, arrived.PlaceZ * LandAround.BlockSide, 0);
            var size = new Extent3D(LandAround.BlockSide, LandAround.BlockSide, 1);
            var layers = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1);
            heights[n] = new BufferImageCopy { BufferOffset = (ulong)heightAt, ImageSubresource = layers, ImageOffset = offset, ImageExtent = size };
            covers[n] = new BufferImageCopy { BufferOffset = (ulong)coverAt, ImageSubresource = layers, ImageOffset = offset, ImageExtent = size };
        }
    }

    private void Copy(CommandBuffer cmd, GpuBuffer from, BufferImageCopy[] heights, BufferImageCopy[] covers, int count)
    {
        Vk vk = _ctx.Vk;
        Heights.Transition(cmd, ImageLayout.TransferDstOptimal);
        Covers.Transition(cmd, ImageLayout.TransferDstOptimal);
        fixed (BufferImageCopy* first = heights)
        {
            vk.CmdCopyBufferToImage(cmd, from.Handle, Heights.Handle, ImageLayout.TransferDstOptimal, (uint)count, first);
        }

        fixed (BufferImageCopy* first = covers)
        {
            vk.CmdCopyBufferToImage(cmd, from.Handle, Covers.Handle, ImageLayout.TransferDstOptimal, (uint)count, first);
        }

        Heights.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        Covers.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
    }

    public void Dispose()
    {
        foreach (GpuBuffer buffer in _staging)
        {
            buffer.Dispose();
        }

        Heights.Dispose();
        Covers.Dispose();
    }
}
