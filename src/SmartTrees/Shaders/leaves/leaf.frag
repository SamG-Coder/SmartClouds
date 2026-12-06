#version 460
#extension GL_GOOGLE_include_directive : require

// Lights one leaf.

#include "include/tree_light.glsl"
#include "include/tree_draw.glsl"

layout(location = 0) in vec3 inPosition;
layout(location = 1) in vec3 inNormal;
layout(location = 2) in vec3 inAcross;
layout(location = 3) in vec2 inBlade;
layout(location = 4) in vec3 inLeaf;  // x = share of the sky seen, y = 1 alive / 0 dead, z = a random number for the leaf

layout(location = 0) out vec4 outColour;

const uint LEAF_NARROW = 1u;

void main()
{
    if (marking())
    {
        outColour = vec4(mix(MARK_DEAD, MARK_LEAF, step(0.5, inLeaf.y)), 1.0);
        return;
    }

    vec3 toCamera = normalize(frame.camera.xyz - inPosition);
    vec3 normal = normalize(inNormal);
    if (dot(normal, toCamera) < 0.0)
    {
        normal = -normal;
    }

    bool narrow = draw.style == LEAF_NARROW;
    vec3 living = narrow ? vec3(0.16, 0.24, 0.07) : vec3(0.035, 0.085, 0.022);
    vec3 albedo = mix(vec3(0.20, 0.14, 0.09), living * mix(0.8, 1.2, inLeaf.z), inLeaf.y);

    TreeLight light = treeLightAt(inPosition, inLeaf.x, 0.06);
    float facing = dot(normal, frame.sun.xyz);
    vec3 through = albedo * albedo / max(luminance(albedo), 1e-3);

    vec3 colour = albedo * light.sun * max(facing, 0.0)
                + through * light.sun * max(-facing, 0.0) * 0.5
                + albedo * treeAmbient(light, normal);
    outColour = vec4(colour, 1.0);
}
