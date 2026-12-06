#version 460
#extension GL_GOOGLE_include_directive : require

// Draws the wood of one tree for the camera: trunk, limbs, branches and twigs, as tubes.
// There is no vertex buffer; see bark_vertex.glsl.

#include "bark/bark_vertex.glsl"

layout(location = 0) out vec3 outPosition;
layout(location = 1) out vec3 outNormal;
layout(location = 2) out vec3 outAxis;
layout(location = 3) out vec2 outAround;
layout(location = 4) out vec3 outBranch;  // x = radius (m), y = branch order, z = share of the sky seen

void main()
{
    BarkVertex vertex = barkVertex(gl_InstanceIndex, gl_VertexIndex);

    gl_Position = frame.viewProjection * vec4(vertex.position, 1.0);
    outPosition = vertex.position;
    outNormal = vertex.normal;
    outAxis = vertex.axis;
    outAround = vertex.around;
    outBranch = vec3(vertex.radius, vertex.order, vertex.skySeen);
}
