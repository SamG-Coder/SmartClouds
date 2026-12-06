using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartGrass.Rendering.Resources;

/// <summary>
/// The images the lawn is drawn into before it reaches the screen: a multisampled colour image in
/// floating point (blades are often narrower than a pixel, and sunlit straw is far brighter than
/// shade) and the depth buffer that goes with it. The present pass turns the colour image into
/// the picture on screen.
/// </summary>
internal sealed class SceneTargets : IDisposable
{
    public const Format ColorFormat = Format.R16G16B16A16Sfloat;
    public const Format DepthFormat = Format.D32Sfloat;

    private readonly VulkanContext _ctx;

    public SampleCountFlags Samples { get; }
    public Extent2D Extent { get; private set; }
    public GpuImage Color { get; private set; }
    public GpuImage Depth { get; private set; }

    public SceneTargets(VulkanContext ctx, Extent2D extent, SampleCountFlags samples)
    {
        _ctx = ctx;
        Samples = samples;
        Extent = extent;
        (Color, Depth) = Create(extent);
    }

    /// <summary>Recreates the images at a new size. The device must be idle.</summary>
    public void Resize(Extent2D extent)
    {
        Color.Dispose();
        Depth.Dispose();
        Extent = extent;
        (Color, Depth) = Create(extent);
    }

    private (GpuImage Color, GpuImage Depth) Create(Extent2D extent)
    {
        Extent3D size = new(extent.Width, extent.Height, 1);
        return (
            new GpuImage(_ctx, size, ColorFormat, ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.SampledBit, Samples),
            new GpuImage(_ctx, size, DepthFormat, ImageUsageFlags.DepthStencilAttachmentBit, Samples));
    }

    public void Dispose()
    {
        Color.Dispose();
        Depth.Dispose();
    }
}
