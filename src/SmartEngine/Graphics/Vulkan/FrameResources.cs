using Silk.NET.Vulkan;
using Semaphore = Silk.NET.Vulkan.Semaphore;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// Objects owned by one "frame in flight": the CPU records frame N+1 while the GPU still
/// draws frame N, so each gets its own command buffer and sync objects.
/// </summary>
public sealed unsafe class FrameResources : IDisposable
{
    private readonly VulkanContext _ctx;
    private CommandBuffer _commandBuffer;
    private Semaphore _imageAvailable;
    private Fence _inFlight;

    public CommandBuffer CommandBuffer => _commandBuffer;

    /// <summary>Signalled when the acquired swapchain image is ready to be rendered to.</summary>
    public Semaphore ImageAvailable => _imageAvailable;

    /// <summary>Signalled when the GPU has finished this frame's commands.</summary>
    public Fence InFlight => _inFlight;

    public FrameResources(VulkanContext ctx)
    {
        _ctx = ctx;
        Vk vk = ctx.Vk;

        CommandBufferAllocateInfo allocInfo = new()
        {
            SType = StructureType.CommandBufferAllocateInfo,
            CommandPool = ctx.CommandPool,
            Level = CommandBufferLevel.Primary,
            CommandBufferCount = 1,
        };
        vk.AllocateCommandBuffers(ctx.Device, &allocInfo, out _commandBuffer).Check();

        SemaphoreCreateInfo semaphoreInfo = new() { SType = StructureType.SemaphoreCreateInfo };
        vk.CreateSemaphore(ctx.Device, &semaphoreInfo, null, out _imageAvailable).Check();

        // Start signalled so the first frame does not wait forever.
        FenceCreateInfo fenceInfo = new() { SType = StructureType.FenceCreateInfo, Flags = FenceCreateFlags.SignaledBit };
        vk.CreateFence(ctx.Device, &fenceInfo, null, out _inFlight).Check();
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyFence(_ctx.Device, _inFlight, null);
        vk.DestroySemaphore(_ctx.Device, _imageAvailable, null);
        // The command buffer is freed with its pool.
    }
}
