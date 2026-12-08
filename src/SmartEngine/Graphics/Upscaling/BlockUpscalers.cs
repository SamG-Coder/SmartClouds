using System.Numerics;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartEngine.Graphics.Upscaling;

/// <summary>
/// The scene drawn at the picture's own size: each pixel on screen is the average of its own
/// samples (the camera's last step does it). No upscaling at all.
/// </summary>
public sealed class NativeUpscaler : IUpscaler
{
    public string Id => "native";
    public string Name => "Native";
    public string Description => "The scene drawn at the window's size, anti-aliased by its samples.";
    public string? Unavailable => null;
    public UpscalerNeeds Needs => UpscalerNeeds.None;
    public GpuImage? Output => null;

    public Extent2D RenderSize(Extent2D output) => output;
    public Vector2 Jitter(long frame) => Vector2.Zero;
    public void Resize(SceneTargets scene, Extent2D output) { }
    public void Release() { }
    public bool Record(CommandBuffer cmd, in UpscalerFrame frame) => false;
    public void Dispose() { }
}

/// <summary>
/// The scene drawn a whole number of times larger each way than the picture, and each pixel on
/// screen the average of every sample of the block it covers - as a camera's pixel takes in all
/// the light falling on it: grass finer than a pixel comes out smooth, as in a photograph. Slow:
/// the work grows with the square of the factor.
/// </summary>
public sealed class SupersampleUpscaler(int factor) : IUpscaler
{
    /// <summary>How many times larger each way the scene is drawn.</summary>
    public int Factor { get; } = Math.Clamp(factor, 2, 4);

    public string Id => $"supersample-{Factor}x";
    public string Name => $"Supersample {Factor}x";
    public string Description => $"The scene drawn {Factor} times larger each way and averaged down, like a camera: smooth grass, about {Factor * Factor} times the work.";
    public string? Unavailable => null;
    public UpscalerNeeds Needs => UpscalerNeeds.None;
    public GpuImage? Output => null;

    public Extent2D RenderSize(Extent2D output) => new(output.Width * (uint)Factor, output.Height * (uint)Factor);
    public Vector2 Jitter(long frame) => Vector2.Zero;
    public void Resize(SceneTargets scene, Extent2D output) { }
    public void Release() { }
    public bool Record(CommandBuffer cmd, in UpscalerFrame frame) => false;
    public void Dispose() { }
}
