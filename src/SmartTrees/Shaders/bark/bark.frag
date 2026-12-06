#version 460
#extension GL_GOOGLE_include_directive : require

// Lights the wood of a tree.

#include "include/tree_light.glsl"
#include "include/tree_draw.glsl"

layout(location = 0) in vec3 inPosition;
layout(location = 1) in vec3 inNormal;
layout(location = 2) in vec3 inAxis;
layout(location = 3) in vec2 inAround;
layout(location = 4) in vec3 inBranch;  // x = radius (m), y = branch order, z = share of the sky seen

layout(location = 0) out vec4 outColour;

void main()
{
    if (marking())
    {
        outColour = vec4(MARK_WOOD, 1.0);
        return;
    }

    vec3 normal = normalize(inNormal);
    vec3 albedo = vec3(0.16, 0.13, 0.10);

    TreeLight light = treeLightAt(inPosition, inBranch.z, 0.04);
    vec3 colour = albedo * (light.sun * max(dot(normal, frame.sun.xyz), 0.0) + treeAmbient(light, normal));
    outColour = vec4(colour, 1.0);
}
