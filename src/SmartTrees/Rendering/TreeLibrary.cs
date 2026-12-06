using Silk.NET.Vulkan;
using SmartEngine;
using SmartEngine.Graphics.Vulkan;
using SmartTrees.Trees;

namespace SmartTrees.Rendering;

/// <summary>Where one grown tree's data sits in the library's buffers, and how big the tree is.</summary>
internal readonly record struct TreeModel(
    TreeSpecies Species,
    uint FirstThickSegment, uint ThickSegments,
    uint FirstThinSegment, uint ThinSegments,
    uint FirstTwig, uint Twigs,
    float Height, float Reach);

/// <summary>
/// Every individual tree there is: a few of each species, grown once at start-up and kept on the
/// GPU as three arrays (rings, segments, twigs; see <c>Shaders/include/tree_data.glsl</c>). Each
/// tree that stands in the grove is one of these, turned and scaled.
/// </summary>
internal sealed class TreeLibrary : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly GpuBuffer _nodes;
    private readonly GpuBuffer _segments;
    private readonly GpuBuffer _twigs;
    private readonly TreeModel[] _models;

    /// <summary>Layout of descriptor set 1 of the tree vertex shaders.</summary>
    public DescriptorSetLayout Layout { get; }
    public DescriptorSet Set { get; }

    public TreeLibrary(VulkanContext ctx)
    {
        _ctx = ctx;

        var nodes = new List<NodeData>();
        var segments = new List<SegmentData>();
        var twigs = new List<TwigData>();
        _models = new TreeModel[TreeSpecies.All.Count * Grove.Variants];

        for (int species = 0; species < TreeSpecies.All.Count; species++)
        {
            for (int variant = 0; variant < Grove.Variants; variant++)
            {
                TreeSkeleton tree = TreeGrower.Grow(TreeSpecies.All[species], seed: species * 100 + variant + 1);
                uint nodeBase = (uint)nodes.Count;
                nodes.AddRange(tree.Nodes);

                uint firstThick = (uint)segments.Count;
                Append(tree.ThickSegments);
                uint firstThin = (uint)segments.Count;
                Append(tree.ThinSegments);

                _models[species * Grove.Variants + variant] = new TreeModel(
                    tree.Species,
                    firstThick, (uint)tree.ThickSegments.Length,
                    firstThin, (uint)tree.ThinSegments.Length,
                    (uint)twigs.Count, (uint)tree.Twigs.Length,
                    tree.Height, tree.Reach);
                twigs.AddRange(tree.Twigs);

                Log.Info(
                    $"Trees: {tree.Species.Name} {variant + 1}: {tree.Height:F1} m tall, {tree.Reach * 2f:F1} m across, "
                    + $"{tree.Twigs.Length:N0} twigs, {(long)tree.Twigs.Length * tree.Species.LeavesPerTwig:N0} leaves");

                void Append(SegmentData[] source)
                {
                    foreach (SegmentData segment in source)
                    {
                        segments.Add(new SegmentData { NodeA = segment.NodeA + nodeBase, NodeB = segment.NodeB + nodeBase });
                    }
                }
            }
        }

        Log.Info($"Trees: {_models.Length} grown, {nodes.Count:N0} rings, {segments.Count:N0} branch pieces, {twigs.Count:N0} twigs");

        const BufferUsageFlags usage = BufferUsageFlags.StorageBufferBit;
        _nodes = GpuBuffer.CreateFilled<NodeData>(ctx, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(nodes), usage);
        _segments = GpuBuffer.CreateFilled<SegmentData>(ctx, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(segments), usage);
        _twigs = GpuBuffer.CreateFilled<TwigData>(ctx, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(twigs), usage);

        var storage = new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.VertexBit);
        Layout = Descriptors.CreateLayout(ctx, storage, storage, storage);
        Set = Descriptors.Allocate(ctx, Layout);
        Descriptors.WriteStorageBuffer(ctx, Set, 0, _nodes);
        Descriptors.WriteStorageBuffer(ctx, Set, 1, _segments);
        Descriptors.WriteStorageBuffer(ctx, Set, 2, _twigs);
    }

    /// <summary>The grown tree a placed tree is a copy of.</summary>
    public TreeModel Model(in PlacedTree tree) => _models[tree.Species * Grove.Variants + tree.Variant];

    /// <summary>Height of the tallest tree in the library (m).</summary>
    public float TallestTree => _models.Max(m => m.Height);

    public unsafe void Dispose()
    {
        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, Layout, null);
        _nodes.Dispose();
        _segments.Dispose();
        _twigs.Dispose();
    }
}
