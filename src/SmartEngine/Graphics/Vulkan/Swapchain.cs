using Silk.NET.Vulkan;
using Semaphore = Silk.NET.Vulkan.Semaphore;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// The window's swapchain plus the per-image objects that must be rebuilt with it:
/// image views and the "render finished" semaphores handed to the presentation engine.
/// </summary>
public sealed unsafe class Swapchain : IDisposable
{
    private readonly VulkanContext _ctx;
    private bool _vsync;
    private readonly bool _plainFormat;

    /// <summary>True if presenting waits for the display's refresh. A change is taken up the next time the swapchain is recreated.</summary>
    public bool VSync
    {
        get => _vsync;
        set => _vsync = value;
    }
    private SwapchainKHR _handle;

    public SwapchainKHR Handle => _handle;
    public Format Format { get; private set; }
    public Extent2D Extent { get; private set; }
    public Image[] Images { get; private set; } = [];
    public ImageView[] ImageViews { get; private set; } = [];

    /// <summary>One per swapchain image: signalled when rendering to that image has finished.</summary>
    public Semaphore[] RenderFinished { get; private set; } = [];

    /// <summary>True if images can be copied back to the CPU (screenshots).</summary>
    public bool CanReadBack { get; private set; }

    /// <param name="plainFormat">
    /// True for an 8-bit format the presentation engine takes as it is (UNORM), not one written as sRGB:
    /// the picture is then drawn elsewhere, in sRGB, and copied in (NVIDIA's frame generation takes no other).
    /// </param>
    public Swapchain(VulkanContext ctx, uint width, uint height, bool vsync, bool plainFormat = false)
    {
        _ctx = ctx;
        _vsync = vsync;
        _plainFormat = plainFormat;
        if (!Recreate(width, height))
        {
            throw new InvalidOperationException("Cannot create a swapchain for a zero-sized window.");
        }
    }

    /// <summary>
    /// (Re)builds the swapchain for the current surface size. The device must be idle.
    /// </summary>
    /// <returns>False if the surface currently has no area (minimised); the old swapchain is kept.</returns>
    public bool Recreate(uint width, uint height)
    {
        Vk vk = _ctx.Vk;

        _ctx.KhrSurface.GetPhysicalDeviceSurfaceCapabilities(_ctx.PhysicalDevice, _ctx.Surface, out SurfaceCapabilitiesKHR caps).Check();

        Extent2D extent = caps.CurrentExtent.Width != uint.MaxValue
            ? caps.CurrentExtent
            : new Extent2D(
                Math.Clamp(width, caps.MinImageExtent.Width, caps.MaxImageExtent.Width),
                Math.Clamp(height, caps.MinImageExtent.Height, caps.MaxImageExtent.Height));

        if (extent.Width == 0 || extent.Height == 0)
        {
            return false;
        }

        SurfaceFormatKHR surfaceFormat = ChooseSurfaceFormat();
        PresentModeKHR presentMode = ChoosePresentMode();

        uint imageCount = caps.MinImageCount + 1;
        if (caps.MaxImageCount > 0 && imageCount > caps.MaxImageCount)
        {
            imageCount = caps.MaxImageCount;
        }

        ImageUsageFlags usage = ImageUsageFlags.ColorAttachmentBit;
        CanReadBack = (caps.SupportedUsageFlags & ImageUsageFlags.TransferSrcBit) != 0;
        if (CanReadBack)
        {
            usage |= ImageUsageFlags.TransferSrcBit;
        }

        uint* families = stackalloc uint[] { _ctx.GraphicsFamily, _ctx.PresentFamily };
        bool shared = _ctx.GraphicsFamily != _ctx.PresentFamily;
        SwapchainKHR old = _handle;

        SwapchainCreateInfoKHR createInfo = new()
        {
            SType = StructureType.SwapchainCreateInfoKhr,
            Surface = _ctx.Surface,
            MinImageCount = imageCount,
            ImageFormat = surfaceFormat.Format,
            ImageColorSpace = surfaceFormat.ColorSpace,
            ImageExtent = extent,
            ImageArrayLayers = 1,
            ImageUsage = usage,
            ImageSharingMode = shared ? SharingMode.Concurrent : SharingMode.Exclusive,
            QueueFamilyIndexCount = shared ? 2u : 0u,
            PQueueFamilyIndices = shared ? families : null,
            PreTransform = caps.CurrentTransform,
            CompositeAlpha = CompositeAlphaFlagsKHR.OpaqueBitKhr,
            PresentMode = presentMode,
            Clipped = true,
            OldSwapchain = old,
        };

        _ctx.KhrSwapchain.CreateSwapchain(_ctx.Device, &createInfo, null, out SwapchainKHR created).Check();

        DestroyPerImageObjects();
        if (old.Handle != 0)
        {
            _ctx.KhrSwapchain.DestroySwapchain(_ctx.Device, old, null);
        }

        _handle = created;
        Format = surfaceFormat.Format;
        Extent = extent;

        uint actualCount = 0;
        _ctx.KhrSwapchain.GetSwapchainImages(_ctx.Device, _handle, &actualCount, (Image*)null).Check();
        Images = new Image[actualCount];
        fixed (Image* images = Images)
        {
            _ctx.KhrSwapchain.GetSwapchainImages(_ctx.Device, _handle, &actualCount, images).Check();
        }

        ImageViews = new ImageView[actualCount];
        RenderFinished = new Semaphore[actualCount];
        SemaphoreCreateInfo semaphoreInfo = new() { SType = StructureType.SemaphoreCreateInfo };

        for (int i = 0; i < actualCount; i++)
        {
            ImageViewCreateInfo viewInfo = new()
            {
                SType = StructureType.ImageViewCreateInfo,
                Image = Images[i],
                ViewType = ImageViewType.Type2D,
                Format = Format,
                SubresourceRange = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, 0, 1),
            };
            vk.CreateImageView(_ctx.Device, &viewInfo, null, out ImageViews[i]).Check();
            vk.CreateSemaphore(_ctx.Device, &semaphoreInfo, null, out RenderFinished[i]).Check();
        }

        return true;
    }

    /// <summary>The sRGB format with the same bytes as an 8-bit one (as it is, if it is sRGB already).</summary>
    public static Format SrgbOf(Format format) => format switch
    {
        Format.B8G8R8A8Unorm => Format.B8G8R8A8Srgb,
        Format.R8G8B8A8Unorm => Format.R8G8B8A8Srgb,
        _ => format,
    };

    /// <summary>Prefers an 8-bit sRGB format so shaders can output linear colour (or the plain one with the same bytes, if asked).</summary>
    private SurfaceFormatKHR ChooseSurfaceFormat()
    {
        uint count = 0;
        _ctx.KhrSurface.GetPhysicalDeviceSurfaceFormats(_ctx.PhysicalDevice, _ctx.Surface, &count, (SurfaceFormatKHR*)null).Check();
        var formats = new SurfaceFormatKHR[count];
        fixed (SurfaceFormatKHR* p = formats)
        {
            _ctx.KhrSurface.GetPhysicalDeviceSurfaceFormats(_ctx.PhysicalDevice, _ctx.Surface, &count, p).Check();
        }

        foreach (SurfaceFormatKHR candidate in formats)
        {
            bool srgb = _plainFormat
                ? candidate.Format is Format.B8G8R8A8Unorm or Format.R8G8B8A8Unorm
                : candidate.Format is Format.B8G8R8A8Srgb or Format.R8G8B8A8Srgb;
            if (srgb && candidate.ColorSpace == ColorSpaceKHR.SpaceSrgbNonlinearKhr)
            {
                return candidate;
            }
        }

        return formats[0];
    }

    private PresentModeKHR ChoosePresentMode()
    {
        if (_vsync)
        {
            return PresentModeKHR.FifoKhr; // always available
        }

        uint count = 0;
        _ctx.KhrSurface.GetPhysicalDeviceSurfacePresentModes(_ctx.PhysicalDevice, _ctx.Surface, &count, (PresentModeKHR*)null).Check();
        PresentModeKHR* modes = stackalloc PresentModeKHR[(int)count];
        _ctx.KhrSurface.GetPhysicalDeviceSurfacePresentModes(_ctx.PhysicalDevice, _ctx.Surface, &count, modes).Check();

        PresentModeKHR best = PresentModeKHR.FifoKhr;
        for (uint i = 0; i < count; i++)
        {
            if (modes[i] == PresentModeKHR.MailboxKhr)
            {
                return PresentModeKHR.MailboxKhr; // uncapped, no tearing
            }

            if (modes[i] == PresentModeKHR.ImmediateKhr)
            {
                best = PresentModeKHR.ImmediateKhr;
            }
        }

        return best;
    }

    private void DestroyPerImageObjects()
    {
        Vk vk = _ctx.Vk;
        foreach (ImageView view in ImageViews)
        {
            vk.DestroyImageView(_ctx.Device, view, null);
        }

        foreach (Semaphore semaphore in RenderFinished)
        {
            vk.DestroySemaphore(_ctx.Device, semaphore, null);
        }

        ImageViews = [];
        RenderFinished = [];
        Images = [];
    }

    public void Dispose()
    {
        DestroyPerImageObjects();
        if (_handle.Handle != 0)
        {
            _ctx.KhrSwapchain.DestroySwapchain(_ctx.Device, _handle, null);
            _handle = default;
        }
    }
}
