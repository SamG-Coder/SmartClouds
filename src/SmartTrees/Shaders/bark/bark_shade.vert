#version 460
#extension GL_GOOGLE_include_directive : require

// Draws the same wood as bark.vert, as seen from the sun, into the trees' shadow map (depth only).

#include "bark/bark_vertex.glsl"

void main()
{
    gl_Position = frame.shadeViewProjection * vec4(barkVertex(gl_InstanceIndex, gl_VertexIndex).position, 1.0);
}
