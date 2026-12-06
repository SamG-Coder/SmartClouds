using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartTrees.Trees;

/// <summary>
/// One ring of a branch: where the branch is at this point, how thick, which way it grows.
/// Consecutive rings are joined into tubes by the bark sub-module. Mirrors <c>Node</c> in
/// <c>Shaders/include/tree_data.glsl</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NodeData
{
    /// <summary>xyz = position in the tree's own space, root at the origin (m); w = radius (m).</summary>
    public Vector4 Position;

    /// <summary>xyz = unit direction the branch grows in here; w = distance along the branch from its base (m).</summary>
    public Vector4 Axis;

    /// <summary>xyz = unit vector across the branch, carried along it without twisting; w = branch order (0 = trunk).</summary>
    public Vector4 Side;

    /// <summary>
    /// x = how far the trunk's sway carries this point (0 at the ground, 1 at the top);
    /// y = how far its own branch's sway carries it (0 on the trunk, 1 at the most slender tip);
    /// z = phase of the branch's sway, 0 to 1; w = share of the sky this point sees through the crown.
    /// </summary>
    public Vector4 Sway;
}

/// <summary>A piece of branch between two rings. Mirrors <c>Segment</c> in <c>tree_data.glsl</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SegmentData
{
    public uint NodeA;
    public uint NodeB;
}

/// <summary>
/// A twig: the thin shoot that carries leaves. The leaves sub-module puts the leaves on it.
/// Mirrors <c>Twig</c> in <c>tree_data.glsl</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TwigData
{
    /// <summary>xyz = where it leaves its branch, in the tree's own space (m); w = length (m).</summary>
    public Vector4 Base;

    /// <summary>xyz = unit direction; w = 1 for a living twig, 0 for a dead one.</summary>
    public Vector4 Direction;

    /// <summary>As <see cref="NodeData.Sway"/>, for the twig as a whole.</summary>
    public Vector4 Sway;

    /// <summary>x = a random number, 0 to 1, that makes this twig's leaves its own; y = leaves grow from this fraction of its length on.</summary>
    public Vector4 Seed;
}

/// <summary>
/// One grown tree, as plain data: rings and the segments between them (thick ones and thin ones
/// apart, because they are drawn with different numbers of sides), and twigs.
/// </summary>
internal sealed class TreeSkeleton
{
    /// <summary>Branches at least this thick (m) count as thick.</summary>
    public const float ThickRadius = 0.025f;

    public required TreeSpecies Species { get; init; }
    public required NodeData[] Nodes { get; init; }
    public required SegmentData[] ThickSegments { get; init; }
    public required SegmentData[] ThinSegments { get; init; }
    public required TwigData[] Twigs { get; init; }

    /// <summary>Height of the tree (m).</summary>
    public required float Height { get; init; }

    /// <summary>How far the crown reaches sideways from the foot of the trunk (m).</summary>
    public required float Reach { get; init; }
}
