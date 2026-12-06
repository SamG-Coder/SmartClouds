#ifndef SMARTROADS_ROAD_LIGHT_GLSL
#define SMARTROADS_ROAD_LIGHT_GLSL

#include "road_frame.glsl"
#include "road_common.glsl"
#include "shared/solid_shade.glsl"

// The sky over the road (set 1, with the grain texture). The road does not know how the sky is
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

// And the shade of whatever solid stands near the road - walls, houses - as the sun sees it.
layout(set = 1, binding = 4) uniform sampler2DShadow solidShadeMap;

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

// The light at a point of the street (world, m): what the sky sends there, less the sunlight
// that something solid keeps off. (The street is taken to lie level for that.)
RoadLight roadLightAt(vec3 position)
{
    vec2 uv = (position.xz - frame.groundLight.xy) * frame.groundLight.z + 0.5;
    vec3 sun = textureLod(sunOnGround, uv, 0.0).rgb;
    vec3 sky = textureLod(skyOnGround, uv, 0.0).rgb;

    float beam = smoothstep(SUN_HIDDEN, SUN_OUT, luminance(sun) / max(luminance(sky), 1e-5));
    float reaches = sunPastSolids(solidShadeMap, frame.shadeToMap, frame.shade, frame.shadeMiddle.xy, position, vec3(0.0, 1.0, 0.0), frame.sun.y);
    return RoadLight(sun * beam * reaches, sky + sun * (1.0 - beam) * max(frame.sun.y, 0.0));
}

// True if any sunlight arrives as a beam.
bool sunIsOut(RoadLight light)
{
    return light.sun.r + light.sun.g + light.sun.b > 0.0;
}

// ---- Skylight on a tilted surface ----
const float SKY_LEAN = 0.6;  // the sky is brightest towards the sun, even through cloud: how far its light leans that way

// How much skylight a surface with this normal (in the road's frame) takes, relative to level ground.
float skyFacing(vec3 normal)
{
    vec3 skyFrom = normalize(vec3(frame.sun.x, 0.0, frame.sun.z) * SKY_LEAN + vec3(0.0, 1.0, 0.0));
    return (0.5 + 0.5 * dot(normal, skyFrom)) / (0.5 + 0.5 * skyFrom.y);
}

// ---- What a surface mirrors ----
const float REFLECTANCE = 0.04;         // share of light mirrored at head-on incidence: much the same for rock, bitumen and concrete
const float SKY_MIRRORED_ROUGH = 0.75;  // a rough surface mirrors the sky too, in all directions at once: this much of what a smooth one does
const float SHINE_ROUGH = 8.0;          // a highlight this broad or broader counts as rough ...
const float SHINE_SMOOTH = 200.0;       // ... and one this tight as smooth
const float GRAZING_LIMIT = 0.25;       // highlights do not grow without bound as the view flattens: this stands in for the roughness that hides them

// The light a surface mirrors towards the camera: the sun as a highlight, and the sky.
// normal, view  in the road's frame
// shine         how tight a highlight the surface makes (Blinn-Phong exponent)
// sunlit        share of the sun's beam that reaches the point
// skySeen       share of the sky the point sees
vec3 mirroredLight(vec3 normal, vec3 view, float shine, RoadLight light, float sunlit, float skySeen)
{
    // The tiny offset keeps the halfway vector defined when the camera looks straight down the sun's ray.
    vec3 halfway = normalize(frame.sun.xyz + view + vec3(0.0, 1e-4, 0.0));
    float towardsCamera = max(dot(normal, view), 0.0);
    float highlight = (shine + 2.0) / 8.0 * pow(max(dot(normal, halfway), 0.0), shine);
    float mirrored = REFLECTANCE + (1.0 - REFLECTANCE) * pow(1.0 - towardsCamera, 5.0);
    float smoothness = smoothstep(SHINE_ROUGH, SHINE_SMOOTH, shine);
    return light.sun * sunlit * REFLECTANCE * highlight / max(towardsCamera, GRAZING_LIMIT)
         + light.sky * skySeen * mirrored * mix(SKY_MIRRORED_ROUGH, 1.0, smoothness);
}

#endif
