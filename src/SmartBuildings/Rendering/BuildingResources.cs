using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartBuildings.Structure;
using SmartEngine.Graphics.Vulkan;

namespace SmartBuildings.Rendering;

/// <summary>
/// Descriptor set 1 of the buildings' shaders: the list of faces to draw, the texture that gives
/// surfaces their grain, the three pictures of the sky the buildings are handed, the map of
/// the shade of solid things and the map of what is overhead (see <see cref="SkyOverBuildings"/>, <c>Shaders/include/faces.glsl</c>,
/// <c>building_noise.glsl</c> and <c>building_light.glsl</c>).
/// <para>
/// There is the set of what is built - its list of faces has room to spare, and is written a
/// building at a time (<see cref="Reserve"/>, <see cref="Write"/>) - and beside it one set for each
/// frame in flight with a small list of faces of its own: for the piece that is shown before it
/// is built, which can be another every frame (<see cref="SetPreview"/>).
/// </para>
/// </summary>
internal sealed unsafe class BuildingResources : IDisposable
{
    private const uint GrainSize = 1024;

    /// <summary>Width and height in texels of the map of what is overhead.</summary>
    public const uint OverheadSize = 2048;

    private readonly VulkanContext _ctx;
    private readonly GpuImage _grain;
    private readonly DescriptorSet[] _previewSets = new DescriptorSet[FrameLoop.SlotCount];
    private readonly GpuBuffer[] _previewFaces = new GpuBuffer[FrameLoop.SlotCount];
    private GpuBuffer _faces;

    public DescriptorSetLayout Layout { get; }

    /// <summary>
    /// The map of what is overhead: the buildings as seen from straight above, in depth only,
    /// drawn afresh each frame round the camera. A point with something over it is under a roof.
    /// </summary>
    public GpuImage Overhead { get; }

    /// <summary>The set of what is built.</summary>
    public DescriptorSet Set { get; }

    /// <param name="shadeMap">The map of the shade of solid things (<see cref="SolidShadows.Map"/>).</param>
    public BuildingResources(VulkanContext ctx, in SkyOverBuildings sky, GpuImage shadeMap)
    {
        _ctx = ctx;
        _grain = GeneratedImage.Create(
            ctx, BuildingShaders.Load("wall_grain.comp.spv"), new Extent3D(GrainSize, GrainSize, 1), groupSize: 8);

        var faces = new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit);
        var sampled = new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit);
        Layout = Descriptors.CreateLayout(ctx, faces, sampled, sampled, sampled, sampled, sampled, sampled);
        Overhead = new GpuImage(
            ctx, new Extent3D(OverheadSize, OverheadSize, 1), SolidShadows.DepthFormat,
            ImageUsageFlags.DepthStencilAttachmentBit | ImageUsageFlags.SampledBit);
        Set = Descriptors.Allocate(ctx, Layout);
        _faces = CreateFaceBuffer([]);
        Descriptors.WriteStorageBuffer(ctx, Set, 0, _faces);
        WriteLasting(Set, shadeMap);

        for (int slot = 0; slot < FrameLoop.SlotCount; slot++)
        {
            _previewSets[slot] = Descriptors.Allocate(ctx, Layout);
            _previewFaces[slot] = CreateFaceBuffer([]);
            Descriptors.WriteStorageBuffer(ctx, _previewSets[slot], 0, _previewFaces[slot]);
            WriteLasting(_previewSets[slot], shadeMap);
        }

        SetSky(in sky);
    }

    /// <summary>
    /// Hands this frame's set the faces of what is shown before it is built, and returns that set.
    /// Nothing waits: the frame slot's last frame is over by the time another is begun in it.
    /// </summary>
    public DescriptorSet SetPreview(int frameSlot, ReadOnlySpan<Face> faces)
    {
        ref GpuBuffer buffer = ref _previewFaces[frameSlot];
        if (buffer.Size < (ulong)(faces.Length * sizeof(Face)))
        {
            buffer.Dispose();
            buffer = CreateFaceBuffer(faces);
            Descriptors.WriteStorageBuffer(_ctx, _previewSets[frameSlot], 0, buffer);
        }
        else
        {
            faces.CopyTo(MemoryMarshal.Cast<byte, Face>(buffer.Bytes));
        }

        return _previewSets[frameSlot];
    }

    /// <summary>How many faces the list of what is built has room for.</summary>
    public int Capacity => (int)(_faces.Size / (ulong)sizeof(Face));

    /// <summary>Makes room for so many faces in the list of what is built, keeping the faces that are there. The device must be idle.</summary>
    public void Reserve(int faces)
    {
        if (faces <= Capacity)
        {
            return;
        }

        var larger = new GpuBuffer(_ctx, (ulong)faces * (ulong)sizeof(Face), BufferUsageFlags.StorageBufferBit);
        _faces.Bytes.CopyTo(larger.Bytes);
        _faces.Dispose();
        _faces = larger;
        Descriptors.WriteStorageBuffer(_ctx, Set, 0, _faces);
    }

    /// <summary>
    /// Writes faces into the list of what is built, from a place in it on. Nothing waits: the
    /// place must be one that no frame still being drawn reads.
    /// </summary>
    public void Write(int first, ReadOnlySpan<Face> faces) =>
        faces.CopyTo(MemoryMarshal.Cast<byte, Face>(_faces.Bytes)[first..]);

    /// <summary>Points the set at the sky's images again after any of them was recreated. The device must be idle.</summary>
    public void SetSky(in SkyOverBuildings sky)
    {
        WriteSky(Set, in sky);
        foreach (DescriptorSet set in _previewSets)
        {
            WriteSky(set, in sky);
        }
    }

    private void WriteSky(DescriptorSet set, in SkyOverBuildings sky)
    {
        Descriptors.WriteSampledImage(_ctx, set, 2, sky.Image, _ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(_ctx, set, 3, sky.SunOnGround, _ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(_ctx, set, 4, sky.SkyOnGround, _ctx.Samplers.LinearClamp);
    }

    /// <summary>What a set points at for as long as it lives: the grain and the shade map.</summary>
    private void WriteLasting(DescriptorSet set, GpuImage shadeMap)
    {
        Descriptors.WriteSampledImage(_ctx, set, 1, _grain, _ctx.Samplers.LinearRepeat);
        Descriptors.WriteSampledImage(_ctx, set, 5, shadeMap, _ctx.Samplers.ShadowCompare);
        Descriptors.WriteSampledImage(_ctx, set, 6, Overhead, _ctx.Samplers.ShadowCompare);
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
        foreach (GpuBuffer faces in _previewFaces)
        {
            faces.Dispose();
        }

        _grain.Dispose();
        Overhead.Dispose();
    }
}
