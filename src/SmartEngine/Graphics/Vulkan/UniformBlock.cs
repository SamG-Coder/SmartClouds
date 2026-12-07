using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// A block of per-frame shader uniforms: one <typeparamref name="T"/> that the CPU rewrites every
/// frame and every shader of a renderer reads as its descriptor set 0. There is one copy per frame
/// slot (see <see cref="FrameLoop"/>), because the GPU may still be reading last frame's.
/// </summary>
/// <typeparam name="T">The block's layout; it must match the shaders' declaration field for field.</typeparam>
public sealed unsafe class UniformBlock<T> : IDisposable
    where T : unmanaged
{
    private readonly VulkanContext _ctx;
    private readonly GpuBuffer[] _buffers = new GpuBuffer[FrameLoop.SlotCount];
    private readonly DescriptorSet[] _sets = new DescriptorSet[FrameLoop.SlotCount];

    /// <summary>Layout of the descriptor set that holds the block (one uniform buffer, visible to every stage).</summary>
    public DescriptorSetLayout Layout { get; }

    public UniformBlock(VulkanContext ctx)
    {
        _ctx = ctx;
        Layout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(
                DescriptorType.UniformBuffer,
                ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit | ShaderStageFlags.ComputeBit));

        ulong size = (ulong)sizeof(T);
        for (int slot = 0; slot < FrameLoop.SlotCount; slot++)
        {
            _buffers[slot] = new GpuBuffer(ctx, size, BufferUsageFlags.UniformBufferBit);
            _sets[slot] = Descriptors.Allocate(ctx, Layout);
            Descriptors.WriteUniformBuffer(ctx, _sets[slot], 0, _buffers[slot].Handle, size);
        }
    }

    /// <summary>The descriptor set of a frame slot, for a pass that binds it before the frame's values are all known (they are read when the GPU runs the pass).</summary>
    public DescriptorSet Set(int frameSlot) => _sets[frameSlot];

    /// <summary>Writes this frame's values and returns the descriptor set to bind for the frame.</summary>
    public DescriptorSet Write(int frameSlot, in T value)
    {
        _buffers[frameSlot].Write(in value);
        return _sets[frameSlot];
    }

    public void Dispose()
    {
        foreach (GpuBuffer buffer in _buffers)
        {
            buffer.Dispose();
        }

        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, Layout, null);
    }
}
