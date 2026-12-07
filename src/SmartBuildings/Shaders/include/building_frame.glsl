#ifndef SMARTBUILDINGS_BUILDING_FRAME_GLSL
#define SMARTBUILDINGS_BUILDING_FRAME_GLSL

// One kind of brickwork (Brick/Brickwork.cs, Rendering/BuildingUniforms.cs).
struct Brickwork
{
    vec4 clay;       // rgb = colour of an ordinary brick's face, w = how far the mortar lies behind the face of the wall along the middle of a joint (m)
    vec4 mortar;     // rgb = colour of the mortar
    vec4 character;  // x = variety from brick to brick, y = share of bricks the kiln has discoloured, z = weathering, each 0 to 1
    vec4 flash;      // rgb = what the commonest mark of the fire does to a brick's colour (a multiplier)
    vec4 headers;    // rgb = the colour of bricks laid end-on next to the others (a multiplier)
};

// The most kinds of brickwork in use at once (MaterialTable.MostBrickworks).
const int BRICKWORKS = 8;

// Per-frame data, set 0 / binding 0, available to every shader of the buildings.
// Mirrors Rendering/BuildingUniforms.cs - keep them in sync, field for field (std140).
// World space is right-handed, +X east, +Y up, -Z north, metres; the ground is the plane y = 0.
layout(set = 0, binding = 0, std140) uniform BuildingFrame
{
    mat4 viewProjection;  // world -> the camera's clip space
    vec4 camera;          // xyz = camera position (m), w = angle one pixel covers (radians)
    vec4 sun;             // xyz = unit vector towards the sun
    vec4 groundLight;     // xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side
    mat4 shadeToMap;      // world -> the clip space of the map of the shade of solid things (shared/solid_shade.glsl)
    vec4 shade;           // x = 1 / that map's size in texels, y = metres a texel covers, z = how far it reaches (m), w = 0 if nothing casts shade
    vec4 shadeMiddle;     // xy = middle of the ground that map covers (m)
    vec4 cover;           // x = how much of what is behind them the faces hide: 1 for what is built, less for a piece shown before it is
    mat4 overheadToMap;   // world -> the clip space of the map of what is overhead (building_light.glsl)
    vec4 overhead;        // xy = middle of the ground that map covers (m), z = how far from it the map reaches (m), w = 0 if there is no such map
    Brickwork brickworks[BRICKWORKS];
} frame;

#endif
