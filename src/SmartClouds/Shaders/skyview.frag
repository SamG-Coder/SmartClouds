#version 460
#extension GL_GOOGLE_include_directive : require

// Fills the sky-view lookup table: the clear-sky radiance for every direction, as seen from the
// camera's altitude. See include/sky_view.glsl for how texels map to directions.

#include "include/frame.glsl"
#include "include/atmosphere.glsl"
#include "include/sky_view.glsl"

layout(location = 0) in vec2 inUv;
layout(location = 0) out vec4 outRadiance;

void main()
{
    vec3 origin = vec3(0.0, PLANET_RADIUS + max(frame.cameraPosition.y, 1.0), 0.0);
    vec3 direction = skyViewDirection(inUv);

    outRadiance = vec4(skyRadiance(origin, direction, frame.sunDirection.xyz, frame.sunIlluminance.rgb), 1.0);
}
