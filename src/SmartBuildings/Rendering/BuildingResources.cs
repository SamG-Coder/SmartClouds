using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartBuildings.Structure;
using SmartEngine.Graphics.Vulkan;

namespace SmartBuildings.Rendering;

/// <summary>
/// Descriptor set 1 of the buildings' shaders: the list of faces to draw, the texture that gives
/// surfaces their grain, the three pictures of the sky the buildings are handed, and the map of
/// the shade of solid things (see <see cref="SkyOverBuildings"/>, <c>Shaders/include/faces.glsl</c>,
/// <c>building_noise.glsl</c> and <c>building_light.glsl</c>).
/// </summary>
internal sealed unsafe class BuildingResources : IDisposable
{
    private const uint GrainSize = 1024;

    private readonly VulkanContext _ctx;
    private readonly GpuImage _grain;
    private GpuBuffer _faces;

    public DescriptorSetLayout Layout { get; }
    public DescriptorSet Set { get; }

    /// <param name="shadeMap">The map of the shade of solid things (<see cref="SolidShadows.Map"/>).</param>
    public BuildingResources(VulkanContext ctx, in SkyOverBuildings sky, GpuImage shadeMap)
    {
        _ctx = ctx;
        _grain = GeneratedImage.Create(
            ctx, BuildingShaders.Load("wall_grain.comp.spv"), new Extent3D(GrainSize, GrainSize, 1), groupSize: 8);

        var faces = new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit);
        var sampled = new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit);
        Layout = Descriptors.CreateLayout(ctx, faces, sampled, sampled, sampled, sampled, sampled);
        Set = Descriptors.Allocate(ctx, Layout);
        Descriptors.WriteSampledImage(ctx, Set, 1, _grain, ctx.Samplers.LinearRepeat);
        Descriptors.WriteSampledImage(ctx, Set, 5, shadeMap, ctx.Samplers.ShadowCompare);
        SetSky(in sky);

        _faces = CreateFaceBuffer([]);
        Descriptors.WriteStorageBuffer(ctx, Set, 0, _faces);
    }

    /// <summary>Replaces the list of faces. The device must be idle.</summary>
    public void SetFaces(ReadOnlySpan<Face> faces)
    {
        _faces.Dispose();
        _faces = CreateFaceBuffer(faces);
        Descriptors.WriteStorageBuffer(_ctx, Set, 0, _faces);
    }

    /// <summary>Points the set at the sky's images again after any of them was recreated. The device must be idle.</summary>
    public void SetSky(in SkyOverBuildings sky)
    {
        Descriptors.WriteSampledImage(_ctx, Set, 2, sky.Image, _ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(_ctx, Set, 3, sky.SunOnGround, _ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(_ctx, Set, 4, sky.SkyOnGround, _ctx.Samplers.LinearClamp);
    }

    private GpuBuffer CreateFaceBuffer(ReadOnlySpan<Face> faces)
    {
        // Never empty: a buffer has to have a size, and the set has to point at something.
        int count = Math.Max(faces.Length, 1);
        var buffer = new GpuBuffer(_ctx, (ulong)(count * sizeof(Face)), BufferUsageFlags.StorageBufferBit);
        faces.CopyTo(MemoryMarshal.Cast<byte, Face>(buffer.Bytes));
        return buffer;
    }

    public void Dispose()
    {
        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, Layout, null);
        _faces.Dispose();
        _grain.Dispose();
    }
}
