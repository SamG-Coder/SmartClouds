using Silk.NET.Vulkan;

namespace SmartClouds.Graphics.Vulkan;

/// <summary>Copies a rendered image back to CPU memory (screenshots).</summary>
internal sealed unsafe class ImageReadback : IDisposable
{
    private readonly VulkanContext _ctx;
    private GpuBuffer? _buffer;

    public ImageReadback(VulkanContext ctx)
    {
        _ctx = ctx;
    }

    /// <summary>Makes sure the staging buffer can hold a 4-bytes-per-pixel image of this size. Call outside command recording.</summary>
    public void Prepare(Extent2D extent)
    {
        ulong required = (ulong)extent.Width * extent.Height * 4;
        if (_buffer is not null && _buffer.Size >= required)
        {
            return;
        }

        if (_buffer is not null)
        {
            _ctx.WaitIdle();
            _buffer.Dispose();
        }

        _buffer = new GpuBuffer(_ctx, required, BufferUsageFlags.TransferDstBit);
    }

    /// <summary>Records the copy. The image must be in <see cref="ImageLayout.TransferSrcOptimal"/>.</summary>
    public void RecordCopy(CommandBuffer cmd, Image image, Extent2D extent)
    {
        BufferImageCopy region = new()
        {
            ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
            ImageExtent = new Extent3D(extent.Width, extent.Height, 1),
        };

        _ctx.Vk.CmdCopyImageToBuffer(cmd, image, ImageLayout.TransferSrcOptimal, _buffer!.Handle, 1, &region);
    }

    /// <summary>The copied pixels, tightly packed. Only valid once the frame that recorded the copy has finished on the GPU.</summary>
    public Span<byte> Pixels(Extent2D extent) => _buffer!.Bytes[..checked((int)(extent.Width * extent.Height * 4))];

    public void Dispose() => _buffer?.Dispose();
}
