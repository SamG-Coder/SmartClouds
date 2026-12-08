using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// A 2D or 3D image with its memory and a view of the whole image (3D when depth is greater than 1).
/// Colour or depth, decided by the format. Tracks its own layout so callers only say which layout
/// they need next.
/// </summary>
public sealed unsafe class GpuImage : IDisposable
{
    private readonly VulkanContext _ctx;
    private Image _handle;
    private ImageView _view;
    private DeviceMemory _memory;

    public Image Handle => _handle;
    public ImageView View => _view;
    public Format Format { get; }
    public Extent3D Extent { get; }

    /// <summary>Samples per pixel; more than one makes it a multisampled render target.</summary>
    public SampleCountFlags Samples { get; }

    /// <summary>Depth for depth formats, colour for everything else.</summary>
    public ImageAspectFlags Aspect { get; }

    /// <summary>Layout the image will be in once the commands recorded so far have executed.</summary>
    public ImageLayout Layout { get; private set; } = ImageLayout.Undefined;

    /// <summary>How many mip levels it has (each half the size of the one before), and how many layers.</summary>
    public uint MipLevels { get; }
    public uint Layers { get; }

    /// <summary>What it was made to be used for.</summary>
    public ImageUsageFlags Usage { get; }

    /// <param name="mipLevels">Mip levels; 1 for none.</param>
    /// <param name="layers">Layers: more than 1 makes it an array of 2D images, viewed as one.</param>
    public GpuImage(
        VulkanContext ctx, Extent3D extent, Format format, ImageUsageFlags usage,
        SampleCountFlags samples = SampleCountFlags.Count1Bit, uint mipLevels = 1, uint layers = 1)
    {
        Usage = usage;
        MipLevels = mipLevels;
        Layers = layers;
        _ctx = ctx;
        Extent = extent;
        Format = format;
        Samples = samples;
        Aspect = format is Format.D32Sfloat or Format.D16Unorm ? ImageAspectFlags.DepthBit : ImageAspectFlags.ColorBit;
        Vk vk = ctx.Vk;
        bool volume = extent.Depth > 1;

        ImageCreateInfo imageInfo = new()
        {
            SType = StructureType.ImageCreateInfo,
            ImageType = volume ? ImageType.Type3D : ImageType.Type2D,
            Format = format,
            Extent = extent,
            MipLevels = mipLevels,
            ArrayLayers = layers,
            Samples = samples,
            Tiling = ImageTiling.Optimal,
            Usage = usage,
            SharingMode = SharingMode.Exclusive,
            InitialLayout = ImageLayout.Undefined,
        };
        vk.CreateImage(ctx.Device, &imageInfo, null, out _handle).Check();

        vk.GetImageMemoryRequirements(ctx.Device, _handle, out MemoryRequirements requirements);
        MemoryAllocateInfo allocInfo = new()
        {
            SType = StructureType.MemoryAllocateInfo,
            AllocationSize = requirements.Size,
            MemoryTypeIndex = ctx.FindMemoryType(requirements.MemoryTypeBits, MemoryPropertyFlags.DeviceLocalBit),
        };
        vk.AllocateMemory(ctx.Device, &allocInfo, null, out _memory).Check();
        vk.BindImageMemory(ctx.Device, _handle, _memory, 0).Check();

        ImageViewCreateInfo viewInfo = new()
        {
            SType = StructureType.ImageViewCreateInfo,
            Image = _handle,
            ViewType = volume ? ImageViewType.Type3D : layers > 1 ? ImageViewType.Type2DArray : ImageViewType.Type2D,
            Format = format,
            SubresourceRange = new ImageSubresourceRange(Aspect, 0, mipLevels, 0, layers),
        };
        vk.CreateImageView(ctx.Device, &viewInfo, null, out _view).Check();
    }

    /// <summary>Says what layout the whole image is in, after barriers recorded by hand (mip by mip).</summary>
    public void AssumeLayout(ImageLayout layout) => Layout = layout;

    /// <summary>
    /// Fills mip levels 1 and on of every layer from level 0, each from the one before, halving it
    /// with a linear filter. Leaves the whole image ready to be sampled.
    /// </summary>
    public void GenerateMips(CommandBuffer cmd)
    {
        Vk vk = _ctx.Vk;
        Transition(cmd, ImageLayout.TransferDstOptimal);
        int width = (int)Extent.Width, height = (int)Extent.Height;
        for (uint level = 1; level < MipLevels; level++)
        {
            ImageBarrier.Transition(vk, cmd, _handle, ImageLayout.TransferDstOptimal, ImageLayout.TransferSrcOptimal, Aspect, 1, Layers, level - 1);
            int nextWidth = Math.Max(width / 2, 1), nextHeight = Math.Max(height / 2, 1);
            ImageBlit blit = new()
            {
                SrcSubresource = new ImageSubresourceLayers(Aspect, level - 1, 0, Layers),
                DstSubresource = new ImageSubresourceLayers(Aspect, level, 0, Layers),
            };
            blit.SrcOffsets[1] = new Offset3D(width, height, 1);
            blit.DstOffsets[1] = new Offset3D(nextWidth, nextHeight, 1);
            vk.CmdBlitImage(cmd, _handle, ImageLayout.TransferSrcOptimal, _handle, ImageLayout.TransferDstOptimal, 1, &blit, Filter.Linear);
            ImageBarrier.Transition(vk, cmd, _handle, ImageLayout.TransferSrcOptimal, ImageLayout.ShaderReadOnlyOptimal, Aspect, 1, Layers, level - 1);
            (width, height) = (nextWidth, nextHeight);
        }

        ImageBarrier.Transition(vk, cmd, _handle, ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal, Aspect, 1, Layers, MipLevels - 1);
        Layout = ImageLayout.ShaderReadOnlyOptimal;
    }

    /// <summary>Records a transition to <paramref name="layout"/> if the image is not already in it.</summary>
    public void Transition(CommandBuffer cmd, ImageLayout layout)
    {
        if (Layout == layout)
        {
            return;
        }

        ImageBarrier.Transition(_ctx.Vk, cmd, _handle, Layout, layout, Aspect, MipLevels, Layers);
        Layout = layout;
    }

    public void Dispose()
    {
        if (_handle.Handle == 0)
        {
            return;
        }

        Vk vk = _ctx.Vk;
        vk.DestroyImageView(_ctx.Device, _view, null);
        vk.DestroyImage(_ctx.Device, _handle, null);
        vk.FreeMemory(_ctx.Device, _memory, null);
        _handle = default;
    }
}
