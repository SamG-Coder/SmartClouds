#ifndef SMARTBUILDINGS_FACES_GLSL
#define SMARTBUILDINGS_FACES_GLSL

// Everything that is drawn of a building is a flat face out of this list: four-cornered, or -
// with one corner cut off - three-cornered.
// Mirrors Structure/Face.cs - keep them in sync, field for field (std430, 96 bytes).
struct Face
{
    vec4 origin;   // xyz = the face's lower left corner as seen from outside (world, m); w = 0 for a face with all four of its
                   // corners, or 1 + the number of the one that is cut off (0 lower left, 1 lower right, 2 upper left, 3 upper right);
                   // OPEN_AIR more for a face that roofs nothing, level and wide though it is
    vec4 along;    // xyz = unit vector to the right along the face, w = the face's width (m)
    vec4 up;       // xyz = unit vector up the face, w = its height (m); the face looks out along cross(along, up)
    vec4 pattern;  // where the face lies in the pattern its units are laid in: xy = the pattern's coordinates at the lower
                   // left corner (m), z = +1 if the pattern runs to the right, -1 if to the left, w = what the laying needs
                   // besides (coursing.glsl)
    vec4 unit;     // x = length of a unit (m), y = its height, z = its width - the length of one laid end-on - w = width of a joint
    uint kind;     // which kind of material: KIND_...
    uint material; // which of that kind
    uint seed;     // start of the random numbers of the part the face belongs to
    uint bond;     // low byte: the pattern the units are laid in, BOND_...; next byte: which side of them shows, LAYING_... (coursing.glsl)
};

const uint KIND_BRICK = 0u;
const uint KIND_CONCRETE = 1u;
const uint KIND_PAINT = 2u;     // painted timber, or the painted lining of a wall: unit = the paint's colour and sheen, bond = the shape worked into the face
const uint KIND_METAL = 3u;     // bright metal: unit = its colour, bond = its shape
const uint KIND_TILE = 4u;      // a roof tile or a capping tile: not a flat face but a shaped piece, drawn by tile.vert (tile_shape.glsl)

const uint KIND_CARPET = 6u;    // carpet: unit.rgb = the colour of its yarn, pattern.w = 1 for its edge (carpet.glsl)

const uint KIND_GLASS = 5u;     // window glass: unit.x = how much of it its dust covers; drawn by glass.frag, over what is behind it

const int OPEN_AIR = 8;         // in origin.w: the face is out in the open air - the tiles of a roof, the lining under its eaves

layout(set = 1, binding = 0, std430) readonly buffer FaceList
{
    Face faces[];
};

// Which corner of a face one of its four corners is drawn at: itself - or, if it is the one cut
// off, the corner beside it, which leaves the three-cornered face the other three make.
int cornerOf(Face face, int corner)
{
    int cut = (int(face.origin.w + 0.5) & 7) - 1;
    return corner == cut ? corner ^ 1 : corner;
}

// Whether a face is marked as out in the open air.
bool inOpenAir(Face face)
{
    return (int(face.origin.w + 0.5) & OPEN_AIR) != 0;
}

#endif
