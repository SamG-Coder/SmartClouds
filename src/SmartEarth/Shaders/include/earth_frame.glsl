#ifndef SMARTEARTH_EARTH_FRAME_GLSL
#define SMARTEARTH_EARTH_FRAME_GLSL

// Per-frame data, set 0 / binding 0, available to every earth shader.
// Mirrors Rendering/EarthUniforms.cs - keep them in sync, field for field (std140).
// World space is right-handed, +Y up, metres; level lawn is the plane y = 0, and land is where its heights say (earth_land.glsl).
layout(set = 0, binding = 0, std140) uniform EarthFrame
{
    mat4 viewProjection;  // world -> the camera's clip space
    vec4 camera;          // xyz = camera position (m), w = angle one pixel covers (radians)
    vec4 sun;             // xyz = unit vector towards the sun
    vec4 groundLight;     // xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side
    vec4 map;             // x = how far from the camera the picture of the ground is to be believed (m)
    mat4 shadeToMap;      // world -> the clip space of the map of the shade of solid things (shared/solid_shade.glsl)
    vec4 shade;           // x = 1 / that map's size in texels, y = metres a texel covers, z = how far it reaches (m), w = 0 if nothing casts shade
    vec4 shadeMiddle;     // xy = middle of the ground that map covers (m)
    vec4 land;            // x = 1 on land (earth_land.glsl), y = samples along a side of its squares, z = how many squares,
                          // w = the height of the ground under the camera (m)
    vec4 landLevels[16];  // each square: xy = its first sample's place in the grid at its spacing, z = the spacing (m), w = 1 if it holds anything
} frame;

#endif
