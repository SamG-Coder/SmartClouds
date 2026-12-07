#ifndef SMARTGRASS_SHADOW_GLSL
#define SMARTGRASS_SHADOW_GLSL

#include "frame.glsl"
#include "common.glsl"
#include "shared/solid_shade.glsl"

// The sun's shadow map (set 2, fragment shaders only): the lawn's depth as seen from the sun,
// drawn by the shadow pass. Sampling it with a depth returns how much of the sun gets there.
layout(set = 2, binding = 0) uniform sampler2DShadow shadowMap;

// And the shade of whatever solid stands on or by the lawn - walls, houses - as the sun sees it:
// not the lawn's to draw, but handed to it.
layout(set = 2, binding = 1) uniform sampler2DShadow solidShadeMap;

// Share of the sunlight that reaches the ground far from the camera, where there is no shadow
// map, under a high sun. What is high in the canopy is lit; what is near the ground mostly is
// not, and less so the lower the sun, as shadows grow long.
const float FAR_SUN_LOW = 0.45;

// Fraction of the sun's light that reaches 'position', 0 to 1.
// 'heightInCanopy': 0 on the ground, 1 at the top of the plants around the point.
float sunVisibility(vec3 position, float heightInCanopy)
{
    vec4 clip = frame.sunViewProjection * vec4(position, 1.0);
    vec3 coordinate = vec3(clip.xy * 0.5 + 0.5, min(clip.z, 1.0));

    // The sun is half a degree wide, so the shadow of a blade a few centimetres up is sharp to
    // well under a millimetre. Four filtered lookups half a texel apart soften the edge by about
    // one texel, which hides the map's grid and no more.
    float texel = frame.shadow.x;
    float lit = texture(shadowMap, coordinate + vec3(-0.5, -0.5, 0.0) * texel)
              + texture(shadowMap, coordinate + vec3(0.5, -0.5, 0.0) * texel)
              + texture(shadowMap, coordinate + vec3(-0.5, 0.5, 0.0) * texel)
              + texture(shadowMap, coordinate + vec3(0.5, 0.5, 0.0) * texel);
    lit *= 0.25;

    // The map only reaches so far; beyond it, fade to what a point at this height gets on average.
    // (In a far tile's picture, where it looks that far on the screen: see frame.capture.w.)
    float away = distance(position, frame.cameraPosition.xyz);
    away = frame.capture.x > 0.5 ? min(away * frame.capture.w, frame.farTiles.x) : away;
    float fade = smoothstep(frame.shadow.y, frame.shadow.z, away);
    float low = FAR_SUN_LOW * smoothstep(0.0, 0.7, frame.sunDirection.y);
    float pastPlants = mix(lit, mix(low, 1.0, saturate(heightInCanopy)), fade);

    // ... and past whatever solid stands in the sun's way.
    return pastPlants * sunPastSolids(solidShadeMap, frame.shadeToMap, frame.shade, frame.shadeMiddle.xy, position, vec3(0.0, 1.0, 0.0), frame.sunDirection.y);
}

#endif
