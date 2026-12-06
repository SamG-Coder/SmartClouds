using System.Numerics;
using Silk.NET.Maths;
using Silk.NET.Vulkan;
using Silk.NET.Windowing;
using SmartClouds.Core;
using SmartClouds.Graphics.Vulkan;
using SmartClouds.Rendering.Passes;
using SmartClouds.Rendering.Resources;
using Semaphore = Silk.NET.Vulkan.Semaphore;

namespace SmartClouds.Rendering;

/// <summary>
/// Drives one frame: acquire a swapchain image, record the passes, submit, present.
/// Owns the Vulkan context and everything built on top of it.
/// <para>Passes, in order:</para>
/// <list type="number">
/// <item><see cref="WeatherMapPass"/> - where the clouds are.</item>
/// <item><see cref="SkyViewPass"/> - what the clear sky looks like.</item>
/// <item>A cloud integrator draws the main cloud layer into a <see cref="CloudTargets"/> image:
/// <see cref="CloudMarchPass"/> (fast) or <see cref="CloudPathTracePass"/> (path traced, which first
/// needs this frame's <see cref="CloudBoxScene"/>).</item>
/// <item><see cref="CompositePass"/> - sky + clouds + glare, tone mapped, into the swapchain.</item>
/// </list>
/// </summary>
internal sealed unsafe class Renderer : IDisposable
{
    private const int FramesInFlight = 2;

    /// <summary>
    /// The path tracer draws the cloud layer at 1/N of the window's width and height, and the
    /// composite pass stretches it back. Clouds are soft, so little is lost, and it is N² times
    /// cheaper; sub-pixel jitter and averaging over frames win back most of the difference.
    /// </summary>
    private const uint PathTraceDownscale = 2;

    private readonly IWindow _window;
    private readonly VulkanContext _ctx;
    private readonly Swapchain _swapchain;
    private readonly FrameResources[] _frames = new FrameResources[FramesInFlight];
    private readonly ImageReadback _readback;
    private readonly TemporalAccumulation _accumulation = new();

    private readonly DescriptorSetLayout _frameLayout;
    private readonly NoiseTextures _noise;
    private readonly WeatherMapPass _weatherPass;
    private readonly SkyViewPass _skyViewPass;
    private readonly CloudResources _cloudResources;
    private readonly CloudTargets _cloudTargets;
    private readonly CloudMarchPass _marchPass;
    private readonly CompositePass _compositePass;

    // Only on GPUs with ray-tracing support.
    private readonly CloudBoxScene? _boxScene;
    private readonly CloudPathTracePass? _pathTracePass;

    private RenderQuality _lastQuality;
    private int _frameIndex;
    private bool _swapchainDirty;

    public string DeviceName => _ctx.DeviceName;

    /// <summary>Whether <see cref="RenderQuality.PathTraced"/> is available on this GPU.</summary>
    public bool SupportsPathTracing => _pathTracePass is not null;

    /// <param name="allowRayTracing">False to run without hardware ray tracing even if the GPU has it.</param>
    public Renderer(IWindow window, bool vsync, bool validation, bool allowRayTracing = true)
    {
        _window = window;

        if (window.VkSurface is null)
        {
            throw new PlatformNotSupportedException("The window was not created with Vulkan support.");
        }

        _ctx = new VulkanContext(window.VkSurface, validation, allowRayTracing);

        Vector2D<int> size = window.FramebufferSize;
        _swapchain = new Swapchain(_ctx, (uint)size.X, (uint)size.Y, vsync);
        _readback = new ImageReadback(_ctx);

        // Set 0, shared by every pass: the per-frame uniform block.
        _frameLayout = Descriptors.CreateLayout(
            _ctx,
            new DescriptorBinding(
                DescriptorType.UniformBuffer,
                ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit | ShaderStageFlags.ComputeBit));
        CreateFrames();

        _noise = new NoiseTextures(_ctx);
        _weatherPass = new WeatherMapPass(_ctx, _frameLayout, _noise);
        _skyViewPass = new SkyViewPass(_ctx, _frameLayout);

        _cloudResources = new CloudResources(_ctx, _noise, _weatherPass.Map, _skyViewPass.Lut);
        _cloudTargets = new CloudTargets(_ctx, _swapchain.Extent);
        _marchPass = new CloudMarchPass(_ctx, _frameLayout, _cloudResources);
        _compositePass = new CompositePass(_ctx, _frameLayout, _cloudResources, _cloudTargets, _swapchain.Format);

        if (_ctx.SupportsRayQuery)
        {
            _boxScene = new CloudBoxScene(_ctx, _frameLayout, _weatherPass.Map);
            _pathTracePass = new CloudPathTracePass(_ctx, _frameLayout, _cloudResources, _boxScene, _cloudTargets);
        }
    }

    /// <summary>Call when the window's framebuffer size changed; the swapchain is rebuilt on the next frame.</summary>
    public void NotifyResized() => _swapchainDirty = true;

    /// <summary>Renders and presents one frame.</summary>
    /// <param name="scene">The sky to draw.</param>
    /// <param name="cloudMotion">How far the clouds moved since the previous frame, in metres.</param>
    /// <param name="quality">Which cloud integrator to use. Falls back to fast if path tracing is not supported.</param>
    /// <param name="screenshotPath">If set, the frame is also saved to this PNG file.</param>
    /// <returns>False if nothing was drawn (swapchain had to be rebuilt, or the window has no area).</returns>
    public bool DrawFrame(in SceneUniforms scene, Vector3 cloudMotion, RenderQuality quality, string? screenshotPath = null)
    {
        Vk vk = _ctx.Vk;

        if (_swapchainDirty && !RecreateSwapchain())
        {
            return false;
        }

        FrameResources frame = _frames[_frameIndex];
        Fence inFlight = frame.InFlight;
        vk.WaitForFences(_ctx.Device, 1, &inFlight, true, ulong.MaxValue).Check();

        uint imageIndex = 0;
        Result acquired = _ctx.KhrSwapchain.AcquireNextImage(
            _ctx.Device, _swapchain.Handle, ulong.MaxValue, frame.ImageAvailable, default, &imageIndex);

        if (acquired == Result.ErrorOutOfDateKhr)
        {
            _swapchainDirty = true;
            return false;
        }

        if (acquired != Result.SuboptimalKhr)
        {
            acquired.Check();
        }

        vk.ResetFences(_ctx.Device, 1, &inFlight).Check();

        bool capture = screenshotPath is not null && _swapchain.CanReadBack;
        if (screenshotPath is not null && !capture)
        {
            Log.Warn("Screenshots are not supported: the swapchain images cannot be read back on this device.");
        }

        if (capture)
        {
            _readback.Prepare(_swapchain.Extent);
        }

        if (!SupportsPathTracing)
        {
            quality = RenderQuality.Fast;
        }

        if (quality != _lastQuality)
        {
            // The integrators draw at different resolutions, and one's image must not be blended into the other's.
            _ctx.WaitIdle();
            _lastQuality = quality;
            ResizeCloudTargets();
        }

        FrameUniforms uniforms = new() { Scene = scene, Temporal = _accumulation.Next(in scene, cloudMotion) };
        frame.Uniforms.Write(in uniforms);

        _cloudTargets.Advance();
        Record(frame, imageIndex, quality, capture);
        Submit(frame, imageIndex);

        if (capture)
        {
            vk.WaitForFences(_ctx.Device, 1, &inFlight, true, ulong.MaxValue).Check();
            SaveScreenshot(screenshotPath!);
        }

        Present(imageIndex);

        _frameIndex = (_frameIndex + 1) % FramesInFlight;
        return true;
    }

    private void Record(FrameResources frame, uint imageIndex, RenderQuality quality, bool capture)
    {
        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet frameSet = frame.DescriptorSet;
        Image swapchainImage = _swapchain.Images[imageIndex];

        vk.ResetCommandBuffer(cmd, 0).Check();
        CommandBufferBeginInfo beginInfo = new()
        {
            SType = StructureType.CommandBufferBeginInfo,
            Flags = CommandBufferUsageFlags.OneTimeSubmitBit,
        };
        vk.BeginCommandBuffer(cmd, &beginInfo).Check();

        // Inputs of the cloud passes.
        _weatherPass.Record(cmd, frameSet);
        _skyViewPass.Record(cmd, frameSet);

        bool pathTraced = quality == RenderQuality.PathTraced && _boxScene is not null && _pathTracePass is not null;
        if (pathTraced)
        {
            _boxScene!.Record(cmd, frameSet);

            // The previous frame's image is read as history (on the very first frame it is empty and ignored).
            _cloudTargets[_cloudTargets.HistoryIndex].Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        }

        // The main cloud layer, into this frame's cloud target.
        GpuImage cloudTarget = _cloudTargets.Current;
        cloudTarget.Transition(cmd, ImageLayout.ColorAttachmentOptimal);
        ColorTarget.Begin(vk, cmd, cloudTarget.View, _cloudTargets.Extent);
        if (pathTraced)
        {
            _pathTracePass!.Record(cmd, frameSet, _cloudTargets.CurrentIndex);
        }
        else
        {
            _marchPass.Record(cmd, frameSet);
        }

        ColorTarget.End(vk, cmd);
        cloudTarget.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);

        // Final image, into the swapchain.
        ImageBarrier.Transition(vk, cmd, swapchainImage, ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal);
        ColorTarget.Begin(vk, cmd, _swapchain.ImageViews[imageIndex], _swapchain.Extent);
        _compositePass.Record(cmd, frameSet, _cloudTargets.CurrentIndex);
        ColorTarget.End(vk, cmd);

        if (capture)
        {
            ImageBarrier.Transition(vk, cmd, swapchainImage, ImageLayout.ColorAttachmentOptimal, ImageLayout.TransferSrcOptimal);
            _readback.RecordCopy(cmd, swapchainImage, _swapchain.Extent);
            ImageBarrier.Transition(vk, cmd, swapchainImage, ImageLayout.TransferSrcOptimal, ImageLayout.PresentSrcKhr);
        }
        else
        {
            ImageBarrier.Transition(vk, cmd, swapchainImage, ImageLayout.ColorAttachmentOptimal, ImageLayout.PresentSrcKhr);
        }

        vk.EndCommandBuffer(cmd).Check();
    }

    private void Submit(FrameResources frame, uint imageIndex)
    {
        CommandBuffer cmd = frame.CommandBuffer;
        Semaphore imageAvailable = frame.ImageAvailable;
        Semaphore renderFinished = _swapchain.RenderFinished[imageIndex];
        PipelineStageFlags waitStage = PipelineStageFlags.ColorAttachmentOutputBit;

        SubmitInfo submitInfo = new()
        {
            SType = StructureType.SubmitInfo,
            WaitSemaphoreCount = 1,
            PWaitSemaphores = &imageAvailable,
            PWaitDstStageMask = &waitStage,
            CommandBufferCount = 1,
            PCommandBuffers = &cmd,
            SignalSemaphoreCount = 1,
            PSignalSemaphores = &renderFinished,
        };

        _ctx.Vk.QueueSubmit(_ctx.GraphicsQueue, 1, &submitInfo, frame.InFlight).Check();
    }

    private void Present(uint imageIndex)
    {
        Semaphore renderFinished = _swapchain.RenderFinished[imageIndex];
        SwapchainKHR swapchain = _swapchain.Handle;

        PresentInfoKHR presentInfo = new()
        {
            SType = StructureType.PresentInfoKhr,
            WaitSemaphoreCount = 1,
            PWaitSemaphores = &renderFinished,
            SwapchainCount = 1,
            PSwapchains = &swapchain,
            PImageIndices = &imageIndex,
        };

        Result presented = _ctx.KhrSwapchain.QueuePresent(_ctx.PresentQueue, &presentInfo);
        if (presented is Result.ErrorOutOfDateKhr or Result.SuboptimalKhr)
        {
            _swapchainDirty = true;
        }
        else
        {
            presented.Check();
        }
    }

    private bool RecreateSwapchain()
    {
        Vector2D<int> size = _window.FramebufferSize;
        if (size.X <= 0 || size.Y <= 0)
        {
            return false;
        }

        _ctx.WaitIdle();

        Format previousFormat = _swapchain.Format;
        if (!_swapchain.Recreate((uint)size.X, (uint)size.Y))
        {
            return false;
        }

        if (_swapchain.Format != previousFormat)
        {
            _compositePass.SetColorFormat(_swapchain.Format);
        }

        ResizeCloudTargets();

        _swapchainDirty = false;
        return true;
    }

    /// <summary>
    /// Recreates the cloud targets for the current window size and quality. Whatever they had
    /// accumulated is gone. The device must be idle.
    /// </summary>
    private void ResizeCloudTargets()
    {
        Extent2D extent = _swapchain.Extent;
        if (_lastQuality == RenderQuality.PathTraced)
        {
            extent = new Extent2D(
                Math.Max(extent.Width / PathTraceDownscale, 1), Math.Max(extent.Height / PathTraceDownscale, 1));
        }

        _cloudTargets.Resize(extent);
        _compositePass.SetTargets(_cloudTargets);
        _pathTracePass?.SetTargets(_cloudTargets);
        _accumulation.Invalidate();
    }

    private void SaveScreenshot(string path)
    {
        Extent2D extent = _swapchain.Extent;
        Span<byte> pixels = _readback.Pixels(extent);

        if (_swapchain.Format is Format.B8G8R8A8Srgb or Format.B8G8R8A8Unorm)
        {
            for (int i = 0; i < pixels.Length; i += 4)
            {
                (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]); // BGRA -> RGBA
            }
        }

        PngWriter.WriteRgba(path, pixels, (int)extent.Width, (int)extent.Height);
        Log.Info($"Saved screenshot: {Path.GetFullPath(path)}");
    }

    /// <summary>One uniform buffer and descriptor set per frame in flight.</summary>
    private void CreateFrames()
    {
        ulong uniformSize = (ulong)sizeof(FrameUniforms);
        for (int i = 0; i < FramesInFlight; i++)
        {
            var frame = new FrameResources(_ctx, uniformSize);
            frame.DescriptorSet = Descriptors.Allocate(_ctx, _frameLayout);
            Descriptors.WriteUniformBuffer(_ctx, frame.DescriptorSet, 0, frame.Uniforms.Handle, uniformSize);
            _frames[i] = frame;
        }
    }

    public void Dispose()
    {
        _ctx.WaitIdle();

        _pathTracePass?.Dispose();
        _boxScene?.Dispose();
        _compositePass.Dispose();
        _marchPass.Dispose();
        _cloudTargets.Dispose();
        _cloudResources.Dispose();
        _skyViewPass.Dispose();
        _weatherPass.Dispose();
        _noise.Dispose();
        _readback.Dispose();
        foreach (FrameResources frame in _frames)
        {
            frame.Dispose();
        }

        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, _frameLayout, null);
        _swapchain.Dispose();
        _ctx.Dispose();
    }
}
