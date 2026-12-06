using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartRoads.Rendering;

/// <summary>
/// The per-frame uniform block of the road's shaders (set 0, binding 0). Mirrors
/// <c>Shaders/include/road_frame.glsl</c> - keep both in sync, field for field.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RoadUniforms
{
    /// <summary>World to the camera's clip space.</summary>
    public Matrix4x4 ViewProjection;

    /// <summary>xyz = camera position (m), w = angle one pixel covers (radians).</summary>
    public Vector4 Camera;

    /// <summary>xyz = unit vector towards the sun, in the road's frame (x across, y up, z along).</summary>
    public Vector4 Sun;

    /// <summary>xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side (1/m).</summary>
    public Vector4 GroundLight;

    /// <summary>xy = a point on the road's centre line (m), zw = unit vector along the road.</summary>
    public Vector4 CentreLine;

    /// <summary>x = half the width between the kerbs (m), y = width of a kerb (m), z = height of a kerb (m), w = crossfall.</summary>
    public Vector4 Section;

    /// <summary>
    /// x = width of the channel at the foot of each kerb (m), y = how far the top of a kerb's face leans back from its
    /// foot (m), z = how much higher the asphalt's edge stands than the channel (m), w = the camera's position along the road (m).
    /// </summary>
    public Vector4 Edges;

    /// <summary>
    /// x = distance of the middle of each painted line from the centre line (m), y = half the width of a line (m),
    /// z = how worn the lines are, 0 to 1.
    /// </summary>
    public Vector4 Lines;

    /// <summary>x = wear, y = bleeding, z = cracking, w = patching, each 0 to 1.</summary>
    public Vector4 Surface;

    /// <summary>x = pieces the road is cut into along its length, y = how far it runs ahead of and behind the camera (m).</summary>
    public Vector4 Mesh;

    /// <summary>
    /// The footpaths: x = distance of their near edge from the centre line (m), y = their width (m), z = how far they
    /// stand above the lawn's soil (m), w = length of a slab (m).
    /// </summary>
    public Vector4 Path;

    /// <summary>
    /// The rows of edging bricks: x = distance of their near edge from the centre line (m), y = width of the ground a
    /// row takes up (m), z = how far the bricks stand above the lawn's soil (m).
    /// </summary>
    public Vector4 Edging;

    /// <summary>x = length of a brick (m), y = its width (m), z = room either side of the row for bricks out of line (m).</summary>
    public Vector4 Brick;

    /// <summary>World to the clip space of the map of the shade of solid things.</summary>
    public Matrix4x4 ShadeToMap;

    /// <summary>x = 1 / that map's size in texels, y = metres a texel covers, z = how far it reaches (m), w = 0 if nothing casts shade.</summary>
    public Vector4 Shade;

    /// <summary>xy = middle of the ground that map covers (m).</summary>
    public Vector4 ShadeMiddle;
}
