using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>Images that a compute shader fills in once, at start-up, and that are only sampled afterwards (noise).</summary>
public static unsafe class GeneratedImage
{
    /// <summary>
    /// Creates an 8-bit RGBA image and runs one compute shader over it. The shader must declare the
    /// image as its only binding (set 0, binding 0, rgba8).
    /// </summary>
    /// <param name="computeSpirv">The compute shader (see <see cref="ShaderLibrary.Load"/>).</param>
    /// <param name="extent">Size of the image; a depth above 1 makes it a 3D image.</param>
    /// <param name="groupSize">The shader's local size in every dimension it uses.</param>
    public static GpuImage Create(VulkanContext ctx, ReadOnlySpan<byte> computeSpirv, Extent3D extent, uint groupSize)
    {
        Vk vk = ctx.Vk;
        var image = new GpuImage(ctx, extent, Format.R8G8B8A8Unorm, ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit);

        DescriptorSetLayout setLayout = Descriptors.CreateLayout(
            ctx, new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit));
        PipelineLayout layout = PipelineFactory.CreateLayout(ctx, setLayout);
        Pipeline pipeline = PipelineFactory.CreateCompute(ctx, layout, computeSpirv);
        DescriptorSet set = Descriptors.Allocate(ctx, setLayout);
        Descriptors.WriteStorageImage(ctx, set, 0, image);

        CommandBuffer cmd = ctx.BeginImmediate();
        image.Transition(cmd, ImageLayout.General);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, layout, 0, 1, &set, 0, (uint*)null);
        vk.CmdDispatch(cmd, extent.Width / groupSize, extent.Height / groupSize, Math.Max(extent.Depth / groupSize, 1));
        image.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        ctx.SubmitImmediate(cmd);

        Descriptors.Free(ctx, set);
        vk.DestroyPipeline(ctx.Device, pipeline, null);
        vk.DestroyPipelineLayout(ctx.Device, layout, null);
        vk.DestroyDescriptorSetLayout(ctx.Device, setLayout, null);
        return image;
    }
}
