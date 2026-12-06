#version 460
#extension GL_GOOGLE_include_directive : require

// Draws the leaves of one tree for the camera. There is no vertex buffer; see leaf_vertex.glsl.

#include "leaves/leaf_vertex.glsl"

layout(location = 0) out vec3 outPosition;
layout(location = 1) out vec3 outNormal;
layout(location = 2) out vec3 outAcross;
layout(location = 3) out vec2 outBlade;
layout(location = 4) out vec3 outLeaf;  // x = share of the sky seen, y = 1 alive / 0 dead, z = a random number for the leaf

void main()
{
    LeafVertex vertex = leafVertex(gl_InstanceIndex, gl_VertexIndex);

    gl_Position = frame.viewProjection * vec4(vertex.position, 1.0);
    outPosition = vertex.position;
    outNormal = vertex.normal;
    outAcross = vertex.across;
    outBlade = vertex.blade;
    outLeaf = vec3(vertex.skySeen, vertex.alive, vertex.tint);
}
