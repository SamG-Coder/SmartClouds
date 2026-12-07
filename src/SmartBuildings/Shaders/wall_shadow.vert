#version 460
#extension GL_GOOGLE_include_directive : require

// The faces of the buildings once more, as the sun sees them and in depth only: into the map of
// the shade of solid things (SmartEngine, SolidShadows). Every face is drawn, whichever way it
// looks: a wall keeps the sun off what is behind it with whichever of its sides the sun strikes.

#include "include/faces.glsl"

layout(push_constant) uniform ShadePass
{
    mat4 worldToMap;   // world -> the shade map's clip space
} pass;

void main()
{
    Face face = faces[gl_InstanceIndex];
    int corner = cornerOf(face, gl_VertexIndex);
    vec2 spot = vec2(corner & 1, corner >> 1) * vec2(face.along.w, face.up.w);
    gl_Position = pass.worldToMap * vec4(face.origin.xyz + face.along.xyz * spot.x + face.up.xyz * spot.y, 1.0);
}
