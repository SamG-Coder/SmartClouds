#ifndef SMARTTREES_TREE_LIGHT_GLSL
#define SMARTTREES_TREE_LIGHT_GLSL

#include "tree_frame.glsl"
#include "tree_common.glsl"

// The light on a tree (set 2, fragment shaders only). Three pictures:
//   sunOnGround  top-down map of the sunlight arriving near the ground, cloud shadows included
//   skyOnGround  top-down map of the light arriving from the rest of the sky
//   shadeMap     the trees' own shadow map (Rendering/TreeShade.cs)
// The first two come from whoever draws the sky. They hold the radiance a white, matt card would
// have under that light - facing the sun for the first, lying level for the second.
layout(set = 2, binding = 0) uniform sampler2D sunOnGround;
layout(set = 2, binding = 1) uniform sampler2D skyOnGround;
layout(set = 2, binding = 2) uniform sampler2DShadow shadeMap;

// What the ground under a tree throws back up at it, as a share of the light falling on the
// ground: a lawn, greenish and not very bright.
const vec3 GROUND_BOUNCE = vec3(0.10, 0.12, 0.05);

// The light at one point of a tree.
struct TreeLight
{
    vec3 sun;     // on a surface facing the sun; black in shade
    vec3 sky;     // from the open sky, on a surface facing up
    vec3 ground;  // from the ground below, on a surface facing down
};

// Share of the sun that reaches 'position' past the trees, 0 to 1. 'offset' (m) moves the lookup
// towards the sun, so that a surface does not shade itself.
float treeShade(vec3 position, float offset)
{
    vec4 clip = frame.shadeViewProjection * vec4(position + frame.sun.xyz * offset, 1.0);
    vec3 coordinate = vec3(clip.xy * 0.5 + 0.5, min(clip.z, 1.0));
    float texel = frame.sun.w;

    float lit = 0.0;
    for (int y = -1; y <= 1; y++)
    for (int x = -1; x <= 1; x++)
    {
        lit += texture(shadeMap, coordinate + vec3(vec2(x, y) * texel, 0.0));
    }

    return lit / 9.0;
}

// 'skySeen': share of the sky the point sees through the crown (Node.sway.w, Twig.sway.w).
TreeLight treeLightAt(vec3 position, float skySeen, float shadeOffset)
{
    vec2 uv = (position.xz - frame.groundLight.xy) * frame.groundLight.z + 0.5;
    vec3 sun = textureLod(sunOnGround, uv, 0.0).rgb;
    vec3 sky = textureLod(skyOnGround, uv, 0.0).rgb;

    // The ground under the tree is lit by what the crown lets through, which is less the less
    // sky a point low in the crown can see.
    vec3 onGround = sun * max(frame.sun.y, 0.0) * (0.35 + 0.65 * skySeen) + sky;

    return TreeLight(sun * treeShade(position, shadeOffset), sky * skySeen, onGround * GROUND_BOUNCE);
}

// Sky and ground light on a matt surface with the given normal.
vec3 treeAmbient(TreeLight light, vec3 normal)
{
    return light.sky * (0.5 + 0.5 * normal.y) + light.ground * (0.5 - 0.5 * normal.y);
}

#endif
