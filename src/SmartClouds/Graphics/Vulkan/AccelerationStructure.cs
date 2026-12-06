using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;

namespace SmartClouds.Graphics.Vulkan;

/// <summary>
/// A ray-tracing acceleration structure: the search tree the GPU's ray-tracing hardware walks to
/// find what a ray hits. Two kinds are used here:
/// <list type="bullet">
/// <item><b>Bottom level</b>, built over axis-aligned boxes (not triangles).</item>
/// <item><b>Top level</b>, built over instances: placed copies of a bottom-level structure.</item>
/// </list>
/// The structure is rebuilt from its input buffer every time <see cref="RecordBuild"/> is recorded,
/// so the input can change from frame to frame. Requires <see cref="VulkanContext.SupportsRayQuery"/>.
/// </summary>
internal sealed unsafe class AccelerationStructure : IDisposable
{
    /// <summary>Bytes per box in a box buffer: six floats (min x, y, z, then max x, y, z).</summary>
    public const uint BoxStride = 24;

    private readonly VulkanContext _ctx;
    private readonly KhrAccelerationStructure _api;
    private readonly AccelerationStructureTypeKHR _type;
    private readonly AccelerationStructureGeometryKHR _geometry;
    private readonly uint _primitiveCount;
    private readonly GpuBuffer _storage;
    private readonly GpuBuffer _scratch;
    private readonly ulong _scratchAddress;
    private AccelerationStructureKHR _handle;

    public AccelerationStructureKHR Handle => _handle;

    /// <summary>GPU address of the structure; this is how a top-level instance refers to a bottom-level structure.</summary>
    public ulong DeviceAddress { get; }

    /// <summary>
    /// A bottom-level structure over <paramref name="boxCount"/> boxes stored back to back in
    /// <paramref name="boxes"/> (<see cref="BoxStride"/> bytes each). A box whose first float is NaN is skipped.
    /// </summary>
    public static AccelerationStructure ForBoxes(VulkanContext ctx, GpuBuffer boxes, uint boxCount)
    {
        AccelerationStructureGeometryKHR geometry = new()
        {
            SType = StructureType.AccelerationStructureGeometryKhr,
            GeometryType = GeometryTypeKHR.AabbsKhr,

            // Each box is reported to the shader exactly once, without an "any hit" stage in between.
            Flags = GeometryFlagsKHR.OpaqueBitKhr | GeometryFlagsKHR.NoDuplicateAnyHitInvocationBitKhr,
        };
        geometry.Geometry.Aabbs = new AccelerationStructureGeometryAabbsDataKHR
        {
            SType = StructureType.AccelerationStructureGeometryAabbsDataKhr,
            Data = new DeviceOrHostAddressConstKHR { DeviceAddress = boxes.DeviceAddress },
            Stride = BoxStride,
        };

        return new AccelerationStructure(ctx, AccelerationStructureTypeKHR.BottomLevelKhr, geometry, boxCount);
    }

    /// <summary>
    /// A top-level structure over <paramref name="instanceCount"/> instances stored back to back in
    /// <paramref name="instances"/> (see <see cref="AccelerationStructureInstance"/>).
    /// </summary>
    public static AccelerationStructure ForInstances(VulkanContext ctx, GpuBuffer instances, uint instanceCount)
    {
        AccelerationStructureGeometryKHR geometry = new()
        {
            SType = StructureType.AccelerationStructureGeometryKhr,
            GeometryType = GeometryTypeKHR.InstancesKhr,
        };
        geometry.Geometry.Instances = new AccelerationStructureGeometryInstancesDataKHR
        {
            SType = StructureType.AccelerationStructureGeometryInstancesDataKhr,
            ArrayOfPointers = false,
            Data = new DeviceOrHostAddressConstKHR { DeviceAddress = instances.DeviceAddress },
        };

        return new AccelerationStructure(ctx, AccelerationStructureTypeKHR.TopLevelKhr, geometry, instanceCount);
    }

    private AccelerationStructure(
        VulkanContext ctx, AccelerationStructureTypeKHR type, AccelerationStructureGeometryKHR geometry, uint primitiveCount)
    {
        _ctx = ctx;
        _api = ctx.AccelerationStructures
            ?? throw new NotSupportedException("This GPU or driver does not support ray-tracing acceleration structures.");
        _type = type;
        _geometry = geometry;
        _primitiveCount = primitiveCount;

        // Ask the driver how much room the structure and its temporary build memory need.
        AccelerationStructureGeometryKHR localGeometry = geometry;
        AccelerationStructureBuildGeometryInfoKHR buildInfo = BuildInfo(&localGeometry);
        AccelerationStructureBuildSizesInfoKHR sizes = new() { SType = StructureType.AccelerationStructureBuildSizesInfoKhr };
        _api.GetAccelerationStructureBuildSizes(
            ctx.Device, AccelerationStructureBuildTypeKHR.DeviceKhr, &buildInfo, &primitiveCount, &sizes);

        _storage = new GpuBuffer(
            ctx, sizes.AccelerationStructureSize,
            BufferUsageFlags.AccelerationStructureStorageBitKhr | BufferUsageFlags.ShaderDeviceAddressBit,
            BufferMemory.GpuOnly);

        // The scratch address must be aligned, so allocate a little extra and round up.
        ulong alignment = Math.Max(ctx.AccelerationScratchAlignment, 1);
        _scratch = new GpuBuffer(
            ctx, sizes.BuildScratchSize + alignment,
            BufferUsageFlags.StorageBufferBit | BufferUsageFlags.ShaderDeviceAddressBit,
            BufferMemory.GpuOnly);
        _scratchAddress = (_scratch.DeviceAddress + alignment - 1) / alignment * alignment;

        AccelerationStructureCreateInfoKHR createInfo = new()
        {
            SType = StructureType.AccelerationStructureCreateInfoKhr,
            Buffer = _storage.Handle,
            Size = sizes.AccelerationStructureSize,
            Type = type,
        };
        _api.CreateAccelerationStructure(ctx.Device, &createInfo, null, out _handle).Check();

        AccelerationStructureDeviceAddressInfoKHR addressInfo = new()
        {
            SType = StructureType.AccelerationStructureDeviceAddressInfoKhr,
            AccelerationStructure = _handle,
        };
        DeviceAddress = _api.GetAccelerationStructureDeviceAddress(ctx.Device, &addressInfo);
    }

    /// <summary>
    /// Records a full rebuild from the current contents of the input buffer. The caller must make
    /// sure (with barriers) that the input has been written before, and that nothing reads the
    /// structure until the build has finished.
    /// </summary>
    public void RecordBuild(CommandBuffer cmd)
    {
        AccelerationStructureGeometryKHR geometry = _geometry;
        AccelerationStructureBuildGeometryInfoKHR buildInfo = BuildInfo(&geometry);
        buildInfo.DstAccelerationStructure = _handle;
        buildInfo.ScratchData = new DeviceOrHostAddressKHR { DeviceAddress = _scratchAddress };

        AccelerationStructureBuildRangeInfoKHR range = new() { PrimitiveCount = _primitiveCount };
        AccelerationStructureBuildRangeInfoKHR* ranges = &range;
        _api.CmdBuildAccelerationStructures(cmd, 1, &buildInfo, &ranges);
    }

    private AccelerationStructureBuildGeometryInfoKHR BuildInfo(AccelerationStructureGeometryKHR* geometry) => new()
    {
        SType = StructureType.AccelerationStructureBuildGeometryInfoKhr,
        Type = _type,

        // Rebuilt every frame, so favour a quick build over the last few percent of tracing speed.
        Flags = BuildAccelerationStructureFlagsKHR.PreferFastBuildBitKhr,
        Mode = BuildAccelerationStructureModeKHR.BuildKhr,
        GeometryCount = 1,
        PGeometries = geometry,
    };

    public void Dispose()
    {
        if (_handle.Handle == 0)
        {
            return;
        }

        _api.DestroyAccelerationStructure(_ctx.Device, _handle, null);
        _handle = default;
        _storage.Dispose();
        _scratch.Dispose();
    }
}
