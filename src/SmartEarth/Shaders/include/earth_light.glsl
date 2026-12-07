#ifndef SMARTEARTH_EARTH_LIGHT_GLSL
#define SMARTEARTH_EARTH_LIGHT_GLSL

#include "earth_frame.glsl"
#include "earth_noise.glsl"
#include "shared/solid_shade.glsl"

// The sky over the earth (set 1). The earth does not know how the sky is made; it is handed
// three pictures of it by whoever draws the sky:
//   skyImage     the sky as the camera sees it: radiance for every pixel of the screen
//   sunOnGround  top-down map of the sunlight arriving on the ground, cloud shadows included
//   skyOnGround  top-down map of the light arriving on the ground from the rest of the sky
// The two maps hold the radiance a white, matt card would have under that light - facing the sun
// for the first, lying level for the second.
layout(set = 1, binding = 2) uniform sampler2D skyImage;
layout(set = 1, binding = 3) uniform sampler2D sunOnGround;
layout(set = 1, binding = 4) uniform sampler2D skyOnGround;

// And the shade of whatever solid stands near - walls, houses, and the heaps and holes of the
// earth itself - as the sun sees it.
layout(set = 1, binding = 5) uniform sampler2DShadow solidShadeMap;

// The light at one spot.
struct EarthLight
{
    vec3 sun;  // straight from the sun's disc, on a surface facing it
    vec3 sky;  // from everywhere else, on level ground
};

// What comes through a cloud does not come from the sun's disc any more but from all over the
// cloud: it lights the ground like more sky. (The same numbers as the road's.)
const float SUN_HIDDEN = 0.6;
const float SUN_OUT = 2.5;

// The light at a point of the ground: what the sky sends there, less the sunlight that
// something solid keeps off. 'normal' is the ground's own there, without its crumbs.
EarthLight earthLightAt(vec3 position, vec3 normal)
{
    vec2 uv = (position.xz - frame.groundLight.xy) * frame.groundLight.z + 0.5;
    vec3 sun = textureLod(sunOnGround, uv, 0.0).rgb;
    vec3 sky = textureLod(skyOnGround, uv, 0.0).rgb;

    float beam = smoothstep(SUN_HIDDEN, SUN_OUT, luminance(sun) / max(luminance(sky), 1e-5));
    float reaches = sunPastSolids(
        solidShadeMap, frame.shadeToMap, frame.shade, frame.shadeMiddle.xy, position, normal, dot(normal, frame.sun.xyz));
    return EarthLight(sun * beam * reaches, sky + sun * (1.0 - beam) * max(frame.sun.y, 0.0));
}

// How much skylight a surface with this normal takes, relative to level ground: the sky is
// brightest towards the sun, even through cloud.
const float SKY_LEAN = 0.6;

float skyFacing(vec3 normal)
{
    vec3 skyFrom = normalize(vec3(frame.sun.x, 0.0, frame.sun.z) * SKY_LEAN + vec3(0.0, 1.0, 0.0));
    return (0.5 + 0.5 * dot(normal, skyFrom)) / (0.5 + 0.5 * skyFrom.y);
}

#endif
