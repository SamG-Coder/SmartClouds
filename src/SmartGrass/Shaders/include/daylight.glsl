#ifndef SMARTGRASS_DAYLIGHT_GLSL
#define SMARTGRASS_DAYLIGHT_GLSL

#include "frame.glsl"
#include "common.glsl"

// The sky over the lawn (set 3, fragment shaders only). The lawn does not know how the sky is
// made; it is handed three pictures of it by whoever draws the sky:
//   skyImage     the sky as the camera sees it: radiance for every pixel of the screen
//   sunOnGround  top-down map of the sunlight arriving on the ground, cloud shadows included
//   skyOnGround  top-down map of the light arriving on the ground from the rest of the sky
// The two maps hold the radiance a white, matt card would have under that light - facing the sun
// for the first, lying level for the second - so a surface's radiance is its albedo times the
// map (times how squarely it faces the sun, for the first).
layout(set = 3, binding = 0) uniform sampler2D skyImage;
layout(set = 3, binding = 1) uniform sampler2D sunOnGround;
layout(set = 3, binding = 2) uniform sampler2D skyOnGround;

// And the sky without its clouds, by direction: heading across, elevation down (squared, so that most
// of it is near the horizon) - as the sky's own table (SmartClouds, include/sky_view.glsl). What far
// land fades into through the air: its clouds are behind the land, not in front of it.
layout(set = 3, binding = 3) uniform sampler2D clearSky;

vec3 clearSkyIn(vec3 direction)
{
    float elevation = asin(clamp(direction.y, -1.0, 1.0));
    float v = sign(elevation) * sqrt(abs(elevation) / (0.5 * PI));
    float heading = atan(direction.x, -direction.z);
    return textureLod(clearSky, vec2(fract(heading / (2.0 * PI)), v * 0.5 + 0.5), 0.0).rgb;
}

// The light at one spot on the lawn.
struct Daylight
{
    vec3 sun;  // on a surface facing the sun; black in a cloud's shadow
    vec3 sky;  // on level ground, from the whole sky
};

// 'xz' in metres.
Daylight daylightAt(vec2 xz)
{
    vec2 uv = (xz - frame.groundLight.xy) * frame.groundLight.z + 0.5;
    return Daylight(textureLod(sunOnGround, uv, 0.0).rgb, textureLod(skyOnGround, uv, 0.0).rgb);
}

// Everything that arrives on a level patch of the lawn.
vec3 lightOnLevelGround(Daylight light)
{
    return light.sun * max(frame.sunDirection.y, 0.0) + light.sky;
}

#endif
