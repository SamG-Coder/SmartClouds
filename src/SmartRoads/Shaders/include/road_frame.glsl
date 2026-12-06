#ifndef SMARTROADS_ROAD_FRAME_GLSL
#define SMARTROADS_ROAD_FRAME_GLSL

// Per-frame data, set 0 / binding 0, available to every road shader.
// Mirrors Rendering/RoadUniforms.cs - keep them in sync, field for field (std140).
// World space is right-handed, +Y up, metres; the lawn is the plane y = 0.
layout(set = 0, binding = 0, std140) uniform RoadFrame
{
    mat4 viewProjection;  // world -> the camera's clip space
    vec4 camera;          // xyz = camera position (m), w = angle one pixel covers (radians)
    vec4 sun;             // xyz = unit vector towards the sun
    vec4 groundLight;     // xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side
    vec4 centreLine;      // xy = a point on the road's centre line (m), zw = unit vector along the road
    vec4 section;         // x = half the width between the kerbs (m), y = width of a kerb, z = height of a kerb, w = crossfall
    vec4 lines;           // x = distance of the painted lines from the kerbs (m), y = width of a line, z = the camera's position along the road (m),
                          // w = width of the channel at the foot of each kerb (m)
    vec4 surface;         // x = wear, y = bleeding, z = cracking, w = patching, each 0 to 1
    vec4 marking;         // x = wear of the painted lines, 0 to 1
} frame;

const vec3 UP_AXIS = vec3(0.0, 1.0, 0.0);

// ---- Road coordinates ----
// Everything about the road is worked out in its own coordinates: x = metres across it from the
// centre line, y = metres along it. In the shaders' local 3D frame x is across, y up, z along.

// Unit vectors across and along the road, in the world.
vec3 roadAcross() { return vec3(-frame.centreLine.w, 0.0, frame.centreLine.z); }
vec3 roadAlong() { return vec3(frame.centreLine.z, 0.0, frame.centreLine.w); }

// How much higher the edge of the asphalt stands than the channel beside it (m), and how far the
// top of a kerb's face leans back from its foot (m).
const float CHANNEL_LIP = 0.012;
const float KERB_NOSE = 0.035;

// A world direction in the road's local frame, and back.
vec3 toRoad(vec3 v) { return vec3(dot(v, roadAcross()), v.y, dot(v, roadAlong())); }
vec3 fromRoad(vec3 v) { return roadAcross() * v.x + UP_AXIS * v.y + roadAlong() * v.z; }

#endif
