using Silk.NET.Vulkan;
using SmartClouds.Graphics.Vulkan;

namespace SmartClouds.Rendering.Resources;

/// <summary>
/// The off-screen images the main cloud layer is rendered into (format described in
/// <c>Shaders/include/cloud_output.glsl</c>). There are two, used alternately: each frame is drawn
/// into one while the other still holds the previous frame, which the path tracer averages with.
/// </summary>
internal sealed class CloudTargets : IDisposable
{
    /// <summary>HDR, because cloud next to the sun is far brighter than white.</summary>
    public const Format ImageFormat = Format.R16G16B16A16Sfloat;

    public const int Count = 2;

    private readonly VulkanContext _ctx;
    private readonly GpuImage[] _images = new GpuImage[Count];

    public Extent2D Extent { get; private set; }

    /// <summary>Index of the image this frame is drawn into.</summary>
    public int CurrentIndex { get; private set; }

    /// <summary>Index of the image holding the previous frame.</summary>
    public int HistoryIndex => 1 - CurrentIndex;

    public GpuImage Current => _images[CurrentIndex];

    public GpuImage this[int index] => _images[index];

    public CloudTargets(VulkanContext ctx, Extent2D extent)
    {
        _ctx = ctx;
        Create(extent);
    }

    /// <summary>Call once per frame, before drawing: the previous frame's image becomes the history.</summary>
    public void Advance() => CurrentIndex = HistoryIndex;

    /// <summary>Recreates the images at a new size. The device must be idle; both images lose their contents.</summary>
    public void Resize(Extent2D extent)
    {
        DisposeImages();
        Create(extent);
    }

    private void Create(Extent2D extent)
    {
        Extent = extent;
        for (int i = 0; i < Count; i++)
        {
            _images[i] = new GpuImage(
                _ctx, new Extent3D(extent.Width, extent.Height, 1), ImageFormat,
                ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.SampledBit);
        }
    }

    private void DisposeImages()
    {
        foreach (GpuImage image in _images)
        {
            image.Dispose();
        }
    }

    public void Dispose() => DisposeImages();
}
