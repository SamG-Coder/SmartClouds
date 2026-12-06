#ifndef SMARTCLOUDS_CLOUD_FRAME_INPUTS_GLSL
#define SMARTCLOUDS_CLOUD_FRAME_INPUTS_GLSL

#include "frame.glsl"
#include "atmosphere.glsl"
#include "cloud_lighting.glsl"

// Fragment-shader side of clouds.vert: the per-frame constants it computes, and the camera ray
// for the current pixel. Shared by every fragment shader that is drawn with clouds.vert.

layout(location = 0) in vec2 inUv;
layout(location = 1) flat in vec3 inSunLight;
layout(location = 2) flat in vec3 inSkyAmbient;
layout(location = 3) flat in vec3 inGroundAmbient;
layout(location = 4) flat in vec3 inVisibleSun;

CloudLight frameCloudLight()
{
    return CloudLight(frame.sunDirection.xyz, inSunLight, inSkyAmbient, inGroundAmbient);
}

// World-space direction of the camera ray through a screen position (0,0 = top-left).
vec3 viewDirection(vec2 uv)
{
    // Screen-space y points down in Vulkan, so flip it for the world-space up vector.
    vec2 ndc = uv * 2.0 - 1.0;
    return normalize(frame.cameraForward.xyz
                   + ndc.x * frame.cameraRight.w * frame.cameraRight.xyz
                   - ndc.y * frame.cameraUp.w * frame.cameraUp.xyz);
}

// The camera's position relative to the planet centre, which sits directly below it.
vec3 cameraPlanetPosition()
{
    return vec3(0.0, PLANET_RADIUS + max(frame.cameraPosition.y, 1.0), 0.0);
}

#endif
