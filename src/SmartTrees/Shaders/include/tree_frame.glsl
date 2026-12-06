#ifndef SMARTTREES_TREE_FRAME_GLSL
#define SMARTTREES_TREE_FRAME_GLSL

// Per-frame data, set 0 / binding 0, available to every tree shader.
// Mirrors Rendering/TreeUniforms.cs - keep them in sync, field for field (std140).
// World space is right-handed, +Y up, metres; the ground is the plane y = 0.
layout(set = 0, binding = 0, std140) uniform TreeFrame
{
    mat4 viewProjection;       // world -> the camera's clip space
    mat4 shadeViewProjection;  // world -> the clip space of the trees' shadow map
    vec4 camera;               // xyz = camera position (m), w = angle one pixel covers (radians)
    vec4 sun;                  // xyz = unit vector towards the sun, w = 1 / shadow map size
    vec4 groundLight;          // xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side
    vec4 wind;                 // xy = unit direction the wind blows towards, z = speed (m/s), w = gustiness
    vec4 timing;               // x = time (s), y = 1 to draw every part in a flat marker colour (see MARK_ below)
} frame;

// Marker colours: what each part of a tree is drawn in when a render is made to be measured
// (tools/compare_tree.py tells the parts apart by them). Light, not screen colour.
const vec3 MARK_WOOD = vec3(4.0, 0.0, 4.0);
const vec3 MARK_LEAF = vec3(0.0, 4.0, 0.0);
const vec3 MARK_DEAD = vec3(4.0, 4.0, 0.0);

bool marking() { return frame.timing.y > 0.5; }

#endif
