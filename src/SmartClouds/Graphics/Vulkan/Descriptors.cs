using Silk.NET.Vulkan;
using Buffer = Silk.NET.Vulkan.Buffer;

namespace SmartClouds.Graphics.Vulkan;

/// <summary>One binding of a descriptor set layout. Bindings are numbered in the order they are listed.</summary>
internal readonly record struct DescriptorBinding(DescriptorType Type, ShaderStageFlags Stages);

/// <summary>Helpers that turn the verbose descriptor API into one-liners.</summary>
internal static unsafe class Descriptors
{
    public static DescriptorSetLayout CreateLayout(VulkanContext ctx, params ReadOnlySpan<DescriptorBinding> bindings)
    {
        DescriptorSetLayoutBinding* native = stackalloc DescriptorSetLayoutBinding[bindings.Length];
        for (int i = 0; i < bindings.Length; i++)
        {
            native[i] = new DescriptorSetLayoutBinding
            {
                Binding = (uint)i,
                DescriptorType = bindings[i].Type,
                DescriptorCount = 1,
                StageFlags = bindings[i].Stages,
            };
        }

        DescriptorSetLayoutCreateInfo info = new()
        {
            SType = StructureType.DescriptorSetLayoutCreateInfo,
            BindingCount = (uint)bindings.Length,
            PBindings = native,
        };
        ctx.Vk.CreateDescriptorSetLayout(ctx.Device, &info, null, out DescriptorSetLayout layout).Check();
        return layout;
    }

    /// <summary>Allocates a set from the context's shared pool.</summary>
    public static DescriptorSet Allocate(VulkanContext ctx, DescriptorSetLayout layout)
    {
        DescriptorSetAllocateInfo info = new()
        {
            SType = StructureType.DescriptorSetAllocateInfo,
            DescriptorPool = ctx.DescriptorPool,
            DescriptorSetCount = 1,
            PSetLayouts = &layout,
        };
        ctx.Vk.AllocateDescriptorSets(ctx.Device, &info, out DescriptorSet set).Check();
        return set;
    }

    public static void Free(VulkanContext ctx, DescriptorSet set)
    {
        ctx.Vk.FreeDescriptorSets(ctx.Device, ctx.DescriptorPool, 1, &set).Check();
    }

    public static void WriteUniformBuffer(VulkanContext ctx, DescriptorSet set, uint binding, Buffer buffer, ulong size)
    {
        DescriptorBufferInfo bufferInfo = new() { Buffer = buffer, Offset = 0, Range = size };
        WriteDescriptorSet write = new()
        {
            SType = StructureType.WriteDescriptorSet,
            DstSet = set,
            DstBinding = binding,
            DescriptorCount = 1,
            DescriptorType = DescriptorType.UniformBuffer,
            PBufferInfo = &bufferInfo,
        };
        ctx.Vk.UpdateDescriptorSets(ctx.Device, 1, &write, 0, (CopyDescriptorSet*)null);
    }

    /// <summary>Binds a whole buffer as a storage buffer (an array shaders can read or write).</summary>
    public static void WriteStorageBuffer(VulkanContext ctx, DescriptorSet set, uint binding, GpuBuffer buffer)
    {
        DescriptorBufferInfo bufferInfo = new() { Buffer = buffer.Handle, Offset = 0, Range = buffer.Size };
        WriteDescriptorSet write = new()
        {
            SType = StructureType.WriteDescriptorSet,
            DstSet = set,
            DstBinding = binding,
            DescriptorCount = 1,
            DescriptorType = DescriptorType.StorageBuffer,
            PBufferInfo = &bufferInfo,
        };
        ctx.Vk.UpdateDescriptorSets(ctx.Device, 1, &write, 0, (CopyDescriptorSet*)null);
    }

    /// <summary>Binds a top-level acceleration structure for shaders to trace rays through.</summary>
    public static void WriteAccelerationStructure(VulkanContext ctx, DescriptorSet set, uint binding, AccelerationStructure structure)
    {
        AccelerationStructureKHR handle = structure.Handle;
        WriteDescriptorSetAccelerationStructureKHR structureInfo = new()
        {
            SType = StructureType.WriteDescriptorSetAccelerationStructureKhr,
            AccelerationStructureCount = 1,
            PAccelerationStructures = &handle,
        };
        WriteDescriptorSet write = new()
        {
            SType = StructureType.WriteDescriptorSet,
            PNext = &structureInfo,
            DstSet = set,
            DstBinding = binding,
            DescriptorCount = 1,
            DescriptorType = DescriptorType.AccelerationStructureKhr,
        };
        ctx.Vk.UpdateDescriptorSets(ctx.Device, 1, &write, 0, (CopyDescriptorSet*)null);
    }

    /// <summary>Binds an image for sampling. It must be in ShaderReadOnlyOptimal whenever a shader reads it.</summary>
    public static void WriteSampledImage(VulkanContext ctx, DescriptorSet set, uint binding, GpuImage image, Sampler sampler)
    {
        WriteImage(ctx, set, binding, DescriptorType.CombinedImageSampler, image.View, sampler, ImageLayout.ShaderReadOnlyOptimal);
    }

    /// <summary>Binds an image for compute-shader writes. It must be in General whenever a shader writes it.</summary>
    public static void WriteStorageImage(VulkanContext ctx, DescriptorSet set, uint binding, GpuImage image)
    {
        WriteImage(ctx, set, binding, DescriptorType.StorageImage, image.View, default, ImageLayout.General);
    }

    private static void WriteImage(
        VulkanContext ctx, DescriptorSet set, uint binding, DescriptorType type, ImageView view, Sampler sampler, ImageLayout layout)
    {
        DescriptorImageInfo imageInfo = new() { Sampler = sampler, ImageView = view, ImageLayout = layout };
        WriteDescriptorSet write = new()
        {
            SType = StructureType.WriteDescriptorSet,
            DstSet = set,
            DstBinding = binding,
            DescriptorCount = 1,
            DescriptorType = type,
            PImageInfo = &imageInfo,
        };
        ctx.Vk.UpdateDescriptorSets(ctx.Device, 1, &write, 0, (CopyDescriptorSet*)null);
    }
}
