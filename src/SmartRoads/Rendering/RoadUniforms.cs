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

    /// <summary>xyz = unit vector towards the sun.</summary>
    public Vector4 Sun;

    /// <summary>xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side (1/m).</summary>
    public Vector4 GroundLight;

    /// <summary>xy = a point on the road's centre line (m), zw = unit vector along the road.</summary>
    public Vector4 CentreLine;

    /// <summary>x = half the width between the kerbs (m), y = width of a kerb (m), z = height of a kerb (m), w = crossfall.</summary>
    public Vector4 Section;

    /// <summary>
    /// x = distance of the painted lines from the kerbs (m), y = width of a line (m), z = the camera's position along the road (m),
    /// w = width of the channel at the foot of each kerb (m).
    /// </summary>
    public Vector4 Lines;

    /// <summary>x = wear, y = bleeding, z = cracking, w = patching, each 0 to 1.</summary>
    public Vector4 Surface;

    /// <summary>x = wear of the painted lines, 0 to 1.</summary>
    public Vector4 Marking;
}
