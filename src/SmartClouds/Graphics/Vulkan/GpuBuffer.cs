using Silk.NET.Vulkan;
using Buffer = Silk.NET.Vulkan.Buffer;

namespace SmartClouds.Graphics.Vulkan;

/// <summary>Where a <see cref="GpuBuffer"/>'s memory lives.</summary>
internal enum BufferMemory
{
    /// <summary>Host-visible and kept mapped: the CPU writes or reads it directly (uniforms, read-back).</summary>
    CpuMapped,

    /// <summary>Device-local: only the GPU touches it (data produced by compute shaders, acceleration structures).</summary>
    GpuOnly,
}

/// <summary>A buffer with its own memory allocation.</summary>
internal sealed unsafe class GpuBuffer : IDisposable
{
    private readonly VulkanContext _ctx;
    private Buffer _handle;
    private DeviceMemory _memory;
    private void* _mapped;

    public Buffer Handle => _handle;
    public ulong Size { get; }

    /// <summary>
    /// GPU address of the buffer, for APIs that take addresses instead of handles (acceleration
    /// structure builds). 0 unless the buffer was created with <see cref="BufferUsageFlags.ShaderDeviceAddressBit"/>.
    /// </summary>
    public ulong DeviceAddress { get; }

    public GpuBuffer(VulkanContext ctx, ulong size, BufferUsageFlags usage, BufferMemory memory = BufferMemory.CpuMapped)
    {
        _ctx = ctx;
        Size = size;
        Vk vk = ctx.Vk;
        bool addressable = (usage & BufferUsageFlags.ShaderDeviceAddressBit) != 0;

        BufferCreateInfo bufferInfo = new()
        {
            SType = StructureType.BufferCreateInfo,
            Size = size,
            Usage = usage,
            SharingMode = SharingMode.Exclusive,
        };
        vk.CreateBuffer(ctx.Device, &bufferInfo, null, out _handle).Check();

        vk.GetBufferMemoryRequirements(ctx.Device, _handle, out MemoryRequirements requirements);
        MemoryPropertyFlags properties = memory == BufferMemory.CpuMapped
            ? MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit
            : MemoryPropertyFlags.DeviceLocalBit;

        // Memory behind an addressable buffer has to be allocated with the matching flag.
        MemoryAllocateFlagsInfo flagsInfo = new()
        {
            SType = StructureType.MemoryAllocateFlagsInfo,
            Flags = MemoryAllocateFlags.DeviceAddressBit,
        };
        MemoryAllocateInfo allocInfo = new()
        {
            SType = StructureType.MemoryAllocateInfo,
            PNext = addressable ? &flagsInfo : null,
            AllocationSize = requirements.Size,
            MemoryTypeIndex = ctx.FindMemoryType(requirements.MemoryTypeBits, properties),
        };
        vk.AllocateMemory(ctx.Device, &allocInfo, null, out _memory).Check();
        vk.BindBufferMemory(ctx.Device, _handle, _memory, 0).Check();

        if (memory == BufferMemory.CpuMapped)
        {
            void* mapped;
            vk.MapMemory(ctx.Device, _memory, 0, size, 0, &mapped).Check();
            _mapped = mapped;
        }

        if (addressable)
        {
            BufferDeviceAddressInfo addressInfo = new() { SType = StructureType.BufferDeviceAddressInfo, Buffer = _handle };
            DeviceAddress = vk.GetBufferDeviceAddress(ctx.Device, &addressInfo);
        }
    }

    /// <summary>The mapped contents (CPU-mapped buffers only). Only valid while the buffer is alive.</summary>
    public Span<byte> Bytes => _mapped != null
        ? new Span<byte>(_mapped, checked((int)Size))
        : throw new InvalidOperationException("This buffer lives on the GPU only and cannot be accessed from the CPU.");

    /// <summary>Copies a value to the start of a CPU-mapped buffer.</summary>
    public void Write<T>(in T value) where T : unmanaged
    {
        if ((ulong)sizeof(T) > Size)
        {
            throw new ArgumentException($"{typeof(T).Name} does not fit in a {Size}-byte buffer.");
        }

        if (_mapped == null)
        {
            throw new InvalidOperationException("This buffer lives on the GPU only and cannot be written from the CPU.");
        }

        *(T*)_mapped = value;
    }

    public void Dispose()
    {
        if (_handle.Handle == 0)
        {
            return;
        }

        Vk vk = _ctx.Vk;
        if (_mapped != null)
        {
            vk.UnmapMemory(_ctx.Device, _memory);
            _mapped = null;
        }

        vk.DestroyBuffer(_ctx.Device, _handle, null);
        vk.FreeMemory(_ctx.Device, _memory, null);
        _handle = default;
    }
}
