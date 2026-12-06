using Silk.NET.Vulkan;
using Semaphore = Silk.NET.Vulkan.Semaphore;

namespace SmartClouds.Graphics.Vulkan;

/// <summary>
/// Objects owned by one "frame in flight": the CPU records frame N+1 while the GPU still
/// draws frame N, so each gets its own command buffer, sync objects and uniform buffer.
/// </summary>
internal sealed unsafe class FrameResources : IDisposable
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

    public GpuBuffer Uniforms { get; }

    /// <summary>Descriptor set pointing at <see cref="Uniforms"/>; assigned by the renderer.</summary>
    public DescriptorSet DescriptorSet { get; set; }

    public FrameResources(VulkanContext ctx, ulong uniformSize)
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

        Uniforms = new GpuBuffer(ctx, uniformSize, BufferUsageFlags.UniformBufferBit);
    }

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        Uniforms.Dispose();
        vk.DestroyFence(_ctx.Device, _inFlight, null);
        vk.DestroySemaphore(_ctx.Device, _imageAvailable, null);
        // The command buffer is freed with its pool.
    }
}
