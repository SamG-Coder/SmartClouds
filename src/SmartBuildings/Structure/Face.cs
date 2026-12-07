using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartBuildings.Structure;

/// <summary>The kinds of material there are. The number is what the shaders switch on (<c>Shaders/wall.frag</c>).</summary>
internal enum MaterialKind : uint
{
    Brick = 0,
    Concrete = 1,

    /// <summary>Paint, on timber or on a wall's lining (<see cref="Finishes.Paint"/>).</summary>
    Paint = 2,

    /// <summary>Bright metal (<see cref="Finishes.Metal"/>).</summary>
    Metal = 3,

    /// <summary>Roof tiles (<see cref="Roofing.RoofTiles"/>).</summary>
    Tile = 4,

    /// <summary>Window glass (<see cref="Finishes.Glass"/>).</summary>
    Glass = 5,

    /// <summary>Carpet (<see cref="Finishes.Carpet"/>).</summary>
    Carpet = 6,
}

/// <summary>Which side of its units a face shows.</summary>
internal enum Laying
{
    /// <summary>Their faces, course upon course: the side of a wall.</summary>
    Courses,

    /// <summary>
    /// Their beds, seen from above or below: the top of a wall, a sill, the underside of the wall over an opening.
    /// The units are those of one course of the wall, so every joint meets the joint in the wall's side.
    /// </summary>
    Beds,

    /// <summary>The top of a solid block (a pier): the units of its top course as they lie round its four sides and inside them.</summary>
    BlockTop,
}

/// <summary>
/// One flat face of a building, as the shaders are handed it: four-cornered, or - with one corner
/// cut off - three-cornered. Everything that is drawn is a list of these. Mirrors <c>Shaders/include/faces.glsl</c> - keep both in sync, field
/// for field (std430, 96 bytes).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Face
{
    /// <summary>
    /// xyz = the face's lower left corner as seen from outside (world, m). w = 0 for a face with all
    /// four corners, or 1 + the number of the corner that is cut off (0 lower left, 1 lower right,
    /// 2 upper left, 3 upper right): the face is then the three-cornered one the other three make.
    /// 8 more for a face that is out in the open air however level and wide it is - the tiles of a
    /// roof, the lining under its eaves: it is not what makes a room of what is under it.
    /// </summary>
    public Vector4 Origin;

    /// <summary>xyz = unit vector to the right along the face, w = the face's width (m).</summary>
    public Vector4 Along;

    /// <summary>xyz = unit vector up the face, w = the face's height (m). The face looks out along Along x Up.</summary>
    public Vector4 Up;

    /// <summary>
    /// Where the face lies in the pattern its units are laid in. xy = the pattern's coordinates at the lower left
    /// corner (m): a unit of course 0 begins at 0, 0. z = +1 if the pattern runs to the right, -1 if to the left
    /// (the far side of a wall shows the same units, the other way round). w depends on the <see cref="Laying"/>:
    /// for beds, the height in the pattern of the course whose beds show (m); for the top of a block, which of its
    /// four sides begin their top course with a whole unit (bit 0 = the front, then round with the block on the left).
    /// (For the top of a concrete slab: 1 if the ground comes up to its edges, 0 if not.)
    /// </summary>
    public Vector4 Pattern;

    /// <summary>x = length of a unit (m), y = its height, z = its width - the length of one laid end-on - w = width of a joint.</summary>
    public Vector4 Unit;

    /// <summary>Which kind of material (<see cref="MaterialKind"/>).</summary>
    public uint Kind;

    /// <summary>Which of that kind: its number in the kind's table.</summary>
    public uint Material;

    /// <summary>Start of the random numbers of the part the face belongs to: no two walls get the same bricks.</summary>
    public uint Seed;

    /// <summary>Low byte: the pattern the units are laid in (<see cref="Structure.Bond"/>). Next byte: which side of them shows (<see cref="Laying"/>).</summary>
    public uint Bond;
}
