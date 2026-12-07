using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>Images whose texels come from the program itself - a baked font, say - and are only sampled afterwards.</summary>
public static unsafe class UploadedImage
{
    /// <summary>Creates an image and fills it from memory, once.</summary>
    /// <param name="texels">The texels, row by row, in the image's own format.</param>
    public static GpuImage Create(VulkanContext ctx, ReadOnlySpan<byte> texels, uint width, uint height, Format format)
    {
        Vk vk = ctx.Vk;
        var extent = new Extent3D(width, height, 1);
        var image = new GpuImage(ctx, extent, format, ImageUsageFlags.TransferDstBit | ImageUsageFlags.SampledBit);

        using var staging = new GpuBuffer(ctx, (ulong)texels.Length, BufferUsageFlags.TransferSrcBit);
        texels.CopyTo(staging.Bytes);

        CommandBuffer cmd = ctx.BeginImmediate();
        image.Transition(cmd, ImageLayout.TransferDstOptimal);
        BufferImageCopy region = new()
        {
            ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1),
            ImageExtent = extent,
        };
        vk.CmdCopyBufferToImage(cmd, staging.Handle, image.Handle, ImageLayout.TransferDstOptimal, 1, &region);
        image.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        ctx.SubmitImmediate(cmd);
        return image;
    }
}
