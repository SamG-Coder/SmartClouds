#ifndef SMARTROADS_ROAD_FRAME_GLSL
#define SMARTROADS_ROAD_FRAME_GLSL

// Per-frame data, set 0 / binding 0, available to every road shader.
// Mirrors Rendering/RoadUniforms.cs - keep them in sync, field for field (std140).
// World space is right-handed, +Y up, metres; the lawn is the plane y = 0.
// The road's own frame: x = across the road, y = up, z = along it (see road_coordinates.glsl).
layout(set = 0, binding = 0, std140) uniform RoadFrame
{
    mat4 viewProjection;  // world -> the camera's clip space
    vec4 camera;          // xyz = camera position (m), w = angle one pixel covers (radians)
    vec4 sun;             // xyz = unit vector towards the sun, in the road's frame
    vec4 groundLight;     // xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side
    vec4 centreLine;      // xy = a point on the road's centre line (m), zw = unit vector along the road
    vec4 section;         // x = half the width between the kerbs (m), y = width of a kerb, z = height of a kerb, w = crossfall
    vec4 edges;           // x = width of the channel at the foot of each kerb (m), y = how far the top of a kerb's face leans
                          // back from its foot (m), z = how much higher the asphalt's edge stands than the channel (m),
                          // w = the camera's position along the road (m)
    vec4 lines;           // x = distance of the middle of each painted line from the centre line (m), y = half the width of a
                          // line (m), z = how worn the lines are, 0 to 1
    vec4 surface;         // x = wear, y = bleeding, z = cracking, w = patching, each 0 to 1
    vec4 mesh;            // x = pieces the road is cut into along its length, y = how far it runs ahead of and behind the camera (m)
    vec4 path;            // the footpaths: x = distance of their near edge from the centre line (m), y = their width (m),
                          // z = how far they stand above the lawn's soil (m), w = length of a slab (m)
    vec4 edging;          // the rows of edging bricks: x = distance of their near edge from the centre line (m), y = width of
                          // the ground a row takes up (m), z = how far the bricks stand above the lawn's soil (m)
    vec4 brick;           // x = length of a brick (m), y = its width (m), z = room either side of the row for bricks out of line (m)
    mat4 shadeToMap;      // world -> the clip space of the map of the shade of solid things (shared/solid_shade.glsl)
    vec4 shade;           // x = 1 / that map's size in texels, y = metres a texel covers, z = how far it reaches (m), w = 0 if nothing casts shade
    vec4 shadeMiddle;     // xy = middle of the ground that map covers (m)
} frame;

#endif
