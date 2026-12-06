using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartTrees.Rendering;

/// <summary>
/// The per-frame uniform block of every tree shader (set 0, binding 0). Mirrors
/// <c>Shaders/include/tree_frame.glsl</c> - keep both in sync, field for field.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TreeUniforms
{
    /// <summary>World to the camera's clip space.</summary>
    public Matrix4x4 ViewProjection;

    /// <summary>World to the clip space of the trees' shadow map.</summary>
    public Matrix4x4 ShadeViewProjection;

    /// <summary>xyz = camera position (m), w = angle one pixel covers (radians).</summary>
    public Vector4 Camera;

    /// <summary>xyz = unit vector towards the sun, w = 1 / shadow map size.</summary>
    public Vector4 Sun;

    /// <summary>xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side (1/m).</summary>
    public Vector4 GroundLight;

    /// <summary>xy = unit direction the wind blows towards, z = speed (m/s), w = gustiness.</summary>
    public Vector4 Wind;

    /// <summary>x = time (s), y = 1 to draw every part in a flat marker colour.</summary>
    public Vector4 Timing;
}

/// <summary>
/// Push constants of every tree shader: which tree a draw call is drawing, and which part of it.
/// Mirrors <c>TreeDraw</c> in <c>Shaders/include/tree_draw.glsl</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TreeDraw
{
    /// <summary>xyz = where the foot of the trunk is (m), w = the tree's turn about the vertical (radians).</summary>
    public Vector4 Placement;

    /// <summary>x = size relative to the species' own, y = height of the tree (m), z = how easily the wind bends it, w = a random number for this tree.</summary>
    public Vector4 Shape;

    /// <summary>Index of the first segment (bark) or twig (leaves) of the draw.</summary>
    public uint First;

    /// <summary>Bark: sides of each tube. Leaves: leaves drawn on each twig.</summary>
    public uint PerItem;

    /// <summary>Bark: the <see cref="Bark.BarkStyle"/>. Leaves: the <see cref="Leaves.LeafStyle"/>.</summary>
    public uint Style;

    /// <summary>Leaves: leaves a twig has when all are drawn.</summary>
    public uint Full;

    /// <summary>x = leaf length (m).</summary>
    public Vector4 Detail;
}
