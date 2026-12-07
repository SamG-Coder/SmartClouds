using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// The images a 3D scene is drawn into before it reaches the screen: a multisampled colour image
/// in floating point (blades and leaves are often narrower than a pixel, and what the sun lights
/// is far brighter than shade) and the depth buffer that goes with it. Every renderer that puts
/// something into the scene draws into these, one after the other (see <see cref="SceneTarget"/>);
/// a last pass turns the colour image into the picture on screen.
/// </summary>
public sealed class SceneTargets : IDisposable
{
    public const Format ColorFormat = Format.R16G16B16A16Sfloat;
    public const Format DepthFormat = Format.D32Sfloat;

    private readonly VulkanContext _ctx;

    public SampleCountFlags Samples { get; }
    public Extent2D Extent { get; private set; }
    public GpuImage Color { get; private set; }
    public GpuImage Depth { get; private set; }

    private readonly bool _sampledDepth;

    /// <param name="sampledDepth">True if shaders read the depth afterwards (it must then be kept: see <see cref="SceneTarget.Begin"/>).</param>
    public SceneTargets(VulkanContext ctx, Extent2D extent, SampleCountFlags samples, bool sampledDepth = false)
    {
        _ctx = ctx;
        _sampledDepth = sampledDepth;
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
            new GpuImage(_ctx, size, DepthFormat, ImageUsageFlags.DepthStencilAttachmentBit | (_sampledDepth ? ImageUsageFlags.SampledBit : 0), Samples));
    }

    public void Dispose()
    {
        Color.Dispose();
        Depth.Dispose();
    }
}
