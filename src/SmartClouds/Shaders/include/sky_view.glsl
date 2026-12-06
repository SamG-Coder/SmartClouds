#ifndef SMARTCLOUDS_SKY_VIEW_GLSL
#define SMARTCLOUDS_SKY_VIEW_GLSL

#include "common.glsl"

// Mapping between a world-space direction and a texel of the sky-view lookup table.
//   u = compass heading, all the way round
//   v = elevation, squared so that most texels sit near the horizon, where the sky changes fastest
// skyview.frag writes the table with skyViewDirection(); clouds.frag reads it with skyViewUv().

vec3 skyViewDirection(vec2 uv)
{
    float azimuth = uv.x * 2.0 * PI;
    float v = uv.y * 2.0 - 1.0;
    float elevation = sign(v) * v * v * (0.5 * PI);

    float horizontal = cos(elevation);
    return vec3(sin(azimuth) * horizontal, sin(elevation), -cos(azimuth) * horizontal);
}

vec2 skyViewUv(vec3 direction)
{
    float elevation = asin(clamp(direction.y, -1.0, 1.0));
    float v = sign(elevation) * sqrt(abs(elevation) / (0.5 * PI));
    float azimuth = atan(direction.x, -direction.z);

    return vec2(fract(azimuth / (2.0 * PI)), v * 0.5 + 0.5);
}

#endif
