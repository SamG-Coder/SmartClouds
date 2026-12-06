#ifndef SMARTROADS_ROAD_LIGHT_GLSL
#define SMARTROADS_ROAD_LIGHT_GLSL

#include "road_frame.glsl"
#include "road_common.glsl"

// The sky over the road (set 1, with the noise texture). The road does not know how the sky is
// made; it is handed three pictures of it by whoever draws the sky:
//   skyImage     the sky as the camera sees it: radiance for every pixel of the screen
//   sunOnGround  top-down map of the sunlight arriving on the ground, cloud shadows included
//   skyOnGround  top-down map of the light arriving on the ground from the rest of the sky
// The two maps hold the radiance a white, matt card would have under that light - facing the sun
// for the first, lying level for the second - so a surface's radiance is its albedo times the
// map (times how squarely it faces the sun, for the first).
layout(set = 1, binding = 1) uniform sampler2D skyImage;
layout(set = 1, binding = 2) uniform sampler2D sunOnGround;
layout(set = 1, binding = 3) uniform sampler2D skyOnGround;

// The light at one spot on the road.
struct RoadLight
{
    vec3 sun;  // straight from the sun's disc, on a surface facing it: what casts shadows and makes glints
    vec3 sky;  // from everywhere else, on level ground
};

// What comes through a cloud does not come from the sun's disc any more but from all over the
// cloud: it lights the road like more sky. How much of the sunlight is still a beam is judged
// from how it compares with the sky's light: under a clear sky it is several times as strong.
const float SUN_HIDDEN = 0.6;  // sunlight this many times the skylight, or less, is all scattered
const float SUN_OUT = 2.5;     // ... and this many times or more, all beam

// 'xz' in world metres.
RoadLight roadLightAt(vec2 xz)
{
    vec2 uv = (xz - frame.groundLight.xy) * frame.groundLight.z + 0.5;
    vec3 sun = textureLod(sunOnGround, uv, 0.0).rgb;
    vec3 sky = textureLod(skyOnGround, uv, 0.0).rgb;

    float beam = smoothstep(SUN_HIDDEN, SUN_OUT, luminance(sun) / max(luminance(sky), 1e-5));
    return RoadLight(sun * beam, sky + sun * (1.0 - beam) * max(frame.sun.y, 0.0));
}

#endif
