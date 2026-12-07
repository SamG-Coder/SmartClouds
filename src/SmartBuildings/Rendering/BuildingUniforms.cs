using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SmartBuildings.Brick;
using SmartBuildings.Structure;

namespace SmartBuildings.Rendering;

/// <summary>
/// The per-frame uniform block of the buildings' shaders (set 0, binding 0). Mirrors
/// <c>Shaders/include/building_frame.glsl</c> - keep both in sync, field for field.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BuildingUniforms
{
    /// <summary>World to the camera's clip space.</summary>
    public Matrix4x4 ViewProjection;

    /// <summary>xyz = camera position (m), w = angle one pixel covers (radians).</summary>
    public Vector4 Camera;

    /// <summary>xyz = unit vector towards the sun.</summary>
    public Vector4 Sun;

    /// <summary>xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side (1/m).</summary>
    public Vector4 GroundLight;

    /// <summary>World to the clip space of the map of the shade of solid things.</summary>
    public Matrix4x4 ShadeToMap;

    /// <summary>x = 1 / that map's size in texels, y = metres a texel covers, z = how far it reaches (m), w = 0 if nothing casts shade.</summary>
    public Vector4 Shade;

    /// <summary>xy = middle of the ground that map covers (m).</summary>
    public Vector4 ShadeMiddle;

    /// <summary>x = how much of what is behind them the faces hide: 1 for what is built, less for a piece shown before it is.</summary>
    public Vector4 Cover;

    /// <summary>World to the clip space of the map of what is overhead: the buildings seen from straight above, in depth.</summary>
    public Matrix4x4 OverheadToMap;

    /// <summary>xy = middle of the ground that map covers (m), z = how far from it the map reaches (m), w = 0 if there is no such map.</summary>
    public Vector4 Overhead;

    /// <summary>The kinds of brickwork in use; a face says which is its own.</summary>
    public BrickworkTable Brickworks;
}

/// <summary>One kind of brickwork as the shaders are handed it (see <see cref="Brickwork"/>).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BrickworkData
{
    /// <summary>rgb = colour of an ordinary brick's face, w = how far the mortar lies behind the face of the wall along the middle of a joint (m).</summary>
    public Vector4 Clay;

    /// <summary>rgb = colour of the mortar.</summary>
    public Vector4 Mortar;

    /// <summary>x = variety from brick to brick, y = share of bricks the kiln has discoloured, z = weathering, each 0 to 1.</summary>
    public Vector4 Character;

    /// <summary>rgb = what the commonest mark of the fire does to a brick's colour (a multiplier).</summary>
    public Vector4 Flash;

    /// <summary>rgb = the colour of bricks laid end-on next to the others (a multiplier).</summary>
    public Vector4 Headers;

    public BrickworkData(Brickwork brickwork)
    {
        Clay = new Vector4(brickwork.Clay, brickwork.JointDepth);
        Mortar = new Vector4(brickwork.Mortar, 0f);
        Character = new Vector4(brickwork.Variety, brickwork.Flashed, brickwork.Weathering, 0f);
        Flash = new Vector4(brickwork.Flash, 0f);
        Headers = new Vector4(brickwork.HeaderTint, 0f);
    }
}

/// <summary>One <see cref="BrickworkData"/> for each kind of brickwork that can be in use at once: a fixed-size array for the uniform block.</summary>
[InlineArray(MaterialTable.MostBrickworks)]
internal struct BrickworkTable
{
    private BrickworkData _first;

    /// <summary>The kinds of brickwork an estate is built of, in the order its faces number them.</summary>
    public static BrickworkTable Of(Estate estate)
    {
        BrickworkTable table = default;
        IReadOnlyList<Brickwork> brickworks = estate.Materials.Brickworks;
        for (int i = 0; i < brickworks.Count; i++)
        {
            table[i] = new BrickworkData(brickworks[i]);
        }

        return table;
    }
}
