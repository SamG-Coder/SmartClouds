using Silk.NET.Vulkan;

namespace SmartClouds.Graphics.Vulkan;

/// <summary>
/// A 2D or 3D image with its memory and a view of the whole image (3D when depth is greater than 1).
/// Tracks its own layout so callers only say which layout they need next.
/// </summary>
internal sealed unsafe class GpuImage : IDisposable
{
    private readonly VulkanContext _ctx;
    private Image _handle;
    private ImageView _view;
    private DeviceMemory _memory;

    public Image Handle => _handle;
    public ImageView View => _view;
    public Format Format { get; }
    public Extent3D Extent { get; }

    /// <summary>Layout the image will be in once the commands recorded so far have executed.</summary>
    public ImageLayout Layout { get; private set; } = ImageLayout.Undefined;

    public GpuImage(VulkanContext ctx, Extent3D extent, Format format, ImageUsageFlags usage)
    {
        _ctx = ctx;
        Extent = extent;
        Format = format;
        Vk vk = ctx.Vk;
        bool volume = extent.Depth > 1;

        ImageCreateInfo imageInfo = new()
        {
            SType = StructureType.ImageCreateInfo,
            ImageType = volume ? ImageType.Type3D : ImageType.Type2D,
            Format = format,
            Extent = extent,
            MipLevels = 1,
            ArrayLayers = 1,
            Samples = SampleCountFlags.Count1Bit,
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
            ViewType = volume ? ImageViewType.Type3D : ImageViewType.Type2D,
            Format = format,
            SubresourceRange = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, 0, 1),
        };
        vk.CreateImageView(ctx.Device, &viewInfo, null, out _view).Check();
    }

    /// <summary>Records a transition to <paramref name="layout"/> if the image is not already in it.</summary>
    public void Transition(CommandBuffer cmd, ImageLayout layout)
    {
        if (Layout == layout)
        {
            return;
        }

        ImageBarrier.Transition(_ctx.Vk, cmd, _handle, Layout, layout);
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
