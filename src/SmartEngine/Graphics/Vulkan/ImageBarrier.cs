using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>Image layout transitions for the handful of layouts the renderer uses.</summary>
public static unsafe class ImageBarrier
{
    public static void Transition(
        Vk vk, CommandBuffer cmd, Image image, ImageLayout from, ImageLayout to,
        ImageAspectFlags aspect = ImageAspectFlags.ColorBit, uint mipLevels = 1, uint layers = 1, uint firstMip = 0)
    {
        (PipelineStageFlags2 srcStage, AccessFlags2 srcAccess) = StageAndAccess(from);
        (PipelineStageFlags2 dstStage, AccessFlags2 dstAccess) = StageAndAccess(to);

        ImageMemoryBarrier2 barrier = new()
        {
            SType = StructureType.ImageMemoryBarrier2,
            SrcStageMask = srcStage,
            SrcAccessMask = srcAccess,
            DstStageMask = dstStage,
            DstAccessMask = dstAccess,
            OldLayout = from,
            NewLayout = to,
            SrcQueueFamilyIndex = Vk.QueueFamilyIgnored,
            DstQueueFamilyIndex = Vk.QueueFamilyIgnored,
            Image = image,
            SubresourceRange = new ImageSubresourceRange(aspect, firstMip, mipLevels, 0, layers),
        };

        DependencyInfo dependency = new()
        {
            SType = StructureType.DependencyInfo,
            ImageMemoryBarrierCount = 1,
            PImageMemoryBarriers = &barrier,
        };

        vk.CmdPipelineBarrier2(cmd, &dependency);
    }

    private static (PipelineStageFlags2 Stage, AccessFlags2 Access) StageAndAccess(ImageLayout layout) => layout switch
    {
        // Swapchain images: tie to the colour-output stage so the barrier waits for image acquisition.
        ImageLayout.Undefined => (PipelineStageFlags2.ColorAttachmentOutputBit, AccessFlags2.None),
        ImageLayout.PresentSrcKhr => (PipelineStageFlags2.ColorAttachmentOutputBit, AccessFlags2.None),
        ImageLayout.ColorAttachmentOptimal => (PipelineStageFlags2.ColorAttachmentOutputBit, AccessFlags2.ColorAttachmentWriteBit),
        ImageLayout.TransferSrcOptimal => (PipelineStageFlags2.TransferBit, AccessFlags2.TransferReadBit),
        ImageLayout.TransferDstOptimal => (PipelineStageFlags2.TransferBit, AccessFlags2.TransferWriteBit),

        // Depth buffers and shadow maps while they are being drawn.
        ImageLayout.DepthStencilAttachmentOptimal => (
            PipelineStageFlags2.EarlyFragmentTestsBit | PipelineStageFlags2.LateFragmentTestsBit,
            AccessFlags2.DepthStencilAttachmentReadBit | AccessFlags2.DepthStencilAttachmentWriteBit),

        // Sampled by vertex, fragment or compute shaders.
        ImageLayout.ShaderReadOnlyOptimal => (
            PipelineStageFlags2.VertexShaderBit | PipelineStageFlags2.FragmentShaderBit | PipelineStageFlags2.ComputeShaderBit,
            AccessFlags2.ShaderReadBit),

        // Written as a storage image by compute shaders.
        ImageLayout.General => (
            PipelineStageFlags2.ComputeShaderBit,
            AccessFlags2.ShaderReadBit | AccessFlags2.ShaderWriteBit),
        _ => throw new NotSupportedException($"No transition rule for layout {layout}."),
    };
}
