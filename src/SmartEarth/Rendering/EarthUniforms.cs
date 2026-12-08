using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SmartEarth.Rendering;

/// <summary>
/// The per-frame uniform block of the earth's shaders (set 0, binding 0). Mirrors
/// <c>Shaders/include/earth_frame.glsl</c> - keep both in sync, field for field.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct EarthUniforms
{
    /// <summary>World to the camera's clip space.</summary>
    public Matrix4x4 ViewProjection;

    /// <summary>xyz = camera position (m), w = angle one pixel covers (radians).</summary>
    public Vector4 Camera;

    /// <summary>xyz = unit vector towards the sun.</summary>
    public Vector4 Sun;

    /// <summary>xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side (1/m).</summary>
    public Vector4 GroundLight;

    /// <summary>x = how far from the camera the picture of the ground is to be believed (m).</summary>
    public Vector4 Map;

    /// <summary>World to the clip space of the map of the shade of solid things.</summary>
    public Matrix4x4 ShadeToMap;

    /// <summary>x = 1 / that map's size in texels, y = metres a texel covers, z = how far it reaches (m), w = 0 if nothing casts shade.</summary>
    public Vector4 Shade;

    /// <summary>xy = middle of the ground that map covers (m).</summary>
    public Vector4 ShadeMiddle;

    /// <summary>x = 1 on land (IEarthLand), y = samples along a side of its squares, z = how many squares, w = the height of the ground under the camera (m).</summary>
    public Vector4 Land;

    /// <summary>Each square of the land: xy = its first sample's place in the grid at its spacing, z = the spacing (m), w = 1 if it holds anything.</summary>
    public LandWindows LandLevels;

    /// <summary>The most squares of land the earth can be handed (include/earth_frame.glsl, landLevels).</summary>
    public const int MostLandLevels = 16;
}

[InlineArray(EarthUniforms.MostLandLevels)]
internal struct LandWindows
{
    private Vector4 _first;
}
