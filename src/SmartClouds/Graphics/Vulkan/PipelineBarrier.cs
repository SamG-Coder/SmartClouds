using Silk.NET.Vulkan;

namespace SmartClouds.Graphics.Vulkan;

/// <summary>
/// Ordering constraints between GPU work that shares buffers or acceleration structures: "everything
/// written by A must be finished before B reads it". (Images use <see cref="ImageBarrier"/> instead.)
/// </summary>
internal static unsafe class PipelineBarrier
{
    /// <summary>A compute shader's buffer writes must finish before they are used to build an acceleration structure or read by a fragment shader.</summary>
    public static void ComputeOutputToBuildAndShading(Vk vk, CommandBuffer cmd) => Record(
        vk, cmd,
        PipelineStageFlags2.ComputeShaderBit, AccessFlags2.ShaderWriteBit,
        PipelineStageFlags2.AccelerationStructureBuildBitKhr | PipelineStageFlags2.FragmentShaderBit, AccessFlags2.ShaderReadBit);

    /// <summary>One acceleration structure build must finish before the next build reads its result.</summary>
    public static void BuildToBuild(Vk vk, CommandBuffer cmd) => Record(
        vk, cmd,
        PipelineStageFlags2.AccelerationStructureBuildBitKhr, AccessFlags2.AccelerationStructureWriteBitKhr,
        PipelineStageFlags2.AccelerationStructureBuildBitKhr, AccessFlags2.AccelerationStructureReadBitKhr);

    /// <summary>An acceleration structure build must finish before fragment shaders trace rays through it.</summary>
    public static void BuildToShading(Vk vk, CommandBuffer cmd) => Record(
        vk, cmd,
        PipelineStageFlags2.AccelerationStructureBuildBitKhr, AccessFlags2.AccelerationStructureWriteBitKhr,
        PipelineStageFlags2.FragmentShaderBit, AccessFlags2.AccelerationStructureReadBitKhr);

    private static void Record(
        Vk vk, CommandBuffer cmd,
        PipelineStageFlags2 srcStage, AccessFlags2 srcAccess, PipelineStageFlags2 dstStage, AccessFlags2 dstAccess)
    {
        MemoryBarrier2 barrier = new()
        {
            SType = StructureType.MemoryBarrier2,
            SrcStageMask = srcStage,
            SrcAccessMask = srcAccess,
            DstStageMask = dstStage,
            DstAccessMask = dstAccess,
        };
        DependencyInfo dependency = new()
        {
            SType = StructureType.DependencyInfo,
            MemoryBarrierCount = 1,
            PMemoryBarriers = &barrier,
        };
        vk.CmdPipelineBarrier2(cmd, &dependency);
    }
}
