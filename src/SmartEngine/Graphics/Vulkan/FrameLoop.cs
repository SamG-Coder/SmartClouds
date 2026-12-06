using Silk.NET.Vulkan;
using Semaphore = Silk.NET.Vulkan.Semaphore;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>One frame between <see cref="FrameLoop.TryBegin"/> and <see cref="FrameLoop.End"/>.</summary>
public readonly struct Frame
{
    /// <summary>Record the frame's passes here. Already begun.</summary>
    public CommandBuffer CommandBuffer { get; init; }

    /// <summary>
    /// The swapchain image to finish the frame in. It starts in an undefined layout and must be in
    /// ColorAttachmentOptimal when the frame ends.
    /// </summary>
    public Image SwapchainImage { get; init; }

    /// <inheritdoc cref="SwapchainImage"/>
    public ImageView SwapchainView { get; init; }

    /// <summary>
    /// Which of the <see cref="FrameLoop.SlotCount"/> frames in flight this is. Anything the CPU
    /// rewrites every frame needs one copy per slot, because the GPU may still be reading the other
    /// (see <see cref="UniformBlock{T}"/>).
    /// </summary>
    public int Slot { get; init; }

    internal uint ImageIndex { get; init; }
    internal string? ScreenshotPath { get; init; }
}

/// <summary>
/// The part of drawing a frame that is the same whatever is drawn: wait for a free frame slot,
/// acquire a swapchain image, hand out a command buffer, then submit, present and (on request)
/// save the image as a PNG.
/// </summary>
public sealed unsafe class FrameLoop : IDisposable
{
    /// <summary>Frames the CPU may record ahead of the GPU.</summary>
    public const int SlotCount = 2;

    private readonly VulkanContext _ctx;
    private readonly Swapchain _swapchain;
    private readonly FrameResources[] _slots = new FrameResources[SlotCount];
    private readonly ImageReadback _readback;
    private int _slot;

    public FrameLoop(VulkanContext ctx, Swapchain swapchain)
    {
        _ctx = ctx;
        _swapchain = swapchain;
        _readback = new ImageReadback(ctx);

        for (int i = 0; i < SlotCount; i++)
        {
            _slots[i] = new FrameResources(ctx);
        }
    }

    /// <summary>Starts a frame.</summary>
    /// <param name="screenshotPath">If set, the finished frame is also saved to this PNG file.</param>
    /// <returns>False if the swapchain no longer matches the window and must be rebuilt first; nothing was started.</returns>
    public bool TryBegin(string? screenshotPath, out Frame frame)
    {
        Vk vk = _ctx.Vk;
        FrameResources slot = _slots[_slot];
        Fence inFlight = slot.InFlight;
        vk.WaitForFences(_ctx.Device, 1, &inFlight, true, ulong.MaxValue).Check();

        uint imageIndex = 0;
        Result acquired = _ctx.KhrSwapchain.AcquireNextImage(
            _ctx.Device, _swapchain.Handle, ulong.MaxValue, slot.ImageAvailable, default, &imageIndex);

        if (acquired == Result.ErrorOutOfDateKhr)
        {
            frame = default;
            return false;
        }

        if (acquired != Result.SuboptimalKhr)
        {
            acquired.Check();
        }

        vk.ResetFences(_ctx.Device, 1, &inFlight).Check();

        if (screenshotPath is not null && !_swapchain.CanReadBack)
        {
            Log.Warn("Screenshots are not supported: the swapchain images cannot be read back on this device.");
            screenshotPath = null;
        }

        if (screenshotPath is not null)
        {
            _readback.Prepare(_swapchain.Extent);
        }

        CommandBuffer cmd = slot.CommandBuffer;
        vk.ResetCommandBuffer(cmd, 0).Check();
        CommandBufferBeginInfo beginInfo = new()
        {
            SType = StructureType.CommandBufferBeginInfo,
            Flags = CommandBufferUsageFlags.OneTimeSubmitBit,
        };
        vk.BeginCommandBuffer(cmd, &beginInfo).Check();

        frame = new Frame
        {
            CommandBuffer = cmd,
            SwapchainImage = _swapchain.Images[imageIndex],
            SwapchainView = _swapchain.ImageViews[imageIndex],
            Slot = _slot,
            ImageIndex = imageIndex,
            ScreenshotPath = screenshotPath,
        };
        return true;
    }

    /// <summary>Submits and presents a frame whose swapchain image has been rendered and is in ColorAttachmentOptimal.</summary>
    /// <returns>False if the swapchain must be rebuilt before the next frame.</returns>
    public bool End(in Frame frame)
    {
        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        FrameResources slot = _slots[frame.Slot];
        bool capture = frame.ScreenshotPath is not null;

        if (capture)
        {
            ImageBarrier.Transition(vk, cmd, frame.SwapchainImage, ImageLayout.ColorAttachmentOptimal, ImageLayout.TransferSrcOptimal);
            _readback.RecordCopy(cmd, frame.SwapchainImage, _swapchain.Extent);
            ImageBarrier.Transition(vk, cmd, frame.SwapchainImage, ImageLayout.TransferSrcOptimal, ImageLayout.PresentSrcKhr);
        }
        else
        {
            ImageBarrier.Transition(vk, cmd, frame.SwapchainImage, ImageLayout.ColorAttachmentOptimal, ImageLayout.PresentSrcKhr);
        }

        vk.EndCommandBuffer(cmd).Check();
        Submit(slot, frame.ImageIndex);

        if (capture)
        {
            Fence inFlight = slot.InFlight;
            vk.WaitForFences(_ctx.Device, 1, &inFlight, true, ulong.MaxValue).Check();
            SaveScreenshot(frame.ScreenshotPath!);
        }

        _slot = (_slot + 1) % SlotCount;
        return Present(frame.ImageIndex);
    }

    private void Submit(FrameResources slot, uint imageIndex)
    {
        CommandBuffer cmd = slot.CommandBuffer;
        Semaphore imageAvailable = slot.ImageAvailable;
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

        _ctx.Vk.QueueSubmit(_ctx.GraphicsQueue, 1, &submitInfo, slot.InFlight).Check();
    }

    private bool Present(uint imageIndex)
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
            return false;
        }

        presented.Check();
        return true;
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

    public void Dispose()
    {
        _readback.Dispose();
        foreach (FrameResources slot in _slots)
        {
            slot.Dispose();
        }
    }
}
