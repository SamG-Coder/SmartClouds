#version 460
#extension GL_GOOGLE_include_directive : require

// Draws the same leaves as leaf.vert, as seen from the sun, into the trees' shadow map (depth only).

#include "leaves/leaf_vertex.glsl"

void main()
{
    gl_Position = frame.shadeViewProjection * vec4(leafVertex(gl_InstanceIndex, gl_VertexIndex).position, 1.0);
}
