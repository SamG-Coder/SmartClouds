#ifndef SMARTBUILDINGS_BUILDING_LIGHT_GLSL
#define SMARTBUILDINGS_BUILDING_LIGHT_GLSL

#include "building_frame.glsl"
#include "building_common.glsl"
#include "shared/solid_shade.glsl"

// The sky over the buildings (set 1). They do not know how the sky is made; they are handed
// three pictures of it by whoever draws the sky:
//   skyImage     the sky as the camera sees it: radiance for every pixel of the screen
//   sunOnGround  top-down map of the sunlight arriving on the ground, cloud shadows included
//   skyOnGround  top-down map of the light arriving on the ground from the rest of the sky
// The two maps hold the radiance a white, matt card would have under that light - facing the sun
// for the first, lying level for the second - so a surface's radiance is its albedo times the
// map (times how squarely it faces the sun, for the first).
layout(set = 1, binding = 2) uniform sampler2D skyImage;
layout(set = 1, binding = 3) uniform sampler2D sunOnGround;
layout(set = 1, binding = 4) uniform sampler2D skyOnGround;

// And the shade of everything solid - these buildings among it - as the sun sees it.
layout(set = 1, binding = 5) uniform sampler2DShadow solidShadeMap;

// The light at one spot.
struct WallLight
{
    vec3 sun;  // straight from the sun's disc, on a surface facing it: what casts shadows
    vec3 sky;  // from everywhere else, on level ground
};

// What comes through a cloud does not come from the sun's disc any more but from all over the
// cloud: it lights a wall like more sky. How much of the sunlight is still a beam is judged from
// how it compares with the sky's light: under a clear sky it is several times as strong.
// (The same judgement the road makes, so that a wall and the street in front of it agree.)
const float SUN_HIDDEN = 0.6;  // sunlight this many times the skylight, or less, is all scattered
const float SUN_OUT = 2.5;     // ... and this many times or more, all beam

// The light at a point of a surface (world, m) whose normal is given: what the sky sends to the
// ground under it, less the sunlight that something solid keeps off.
WallLight wallLightAt(vec3 position, vec3 normal)
{
    vec2 uv = (position.xz - frame.groundLight.xy) * frame.groundLight.z + 0.5;
    vec3 sun = textureLod(sunOnGround, uv, 0.0).rgb;
    vec3 sky = textureLod(skyOnGround, uv, 0.0).rgb;

    float beam = smoothstep(SUN_HIDDEN, SUN_OUT, luminance(sun) / max(luminance(sky), 1e-5));
    float reaches = sunPastSolids(solidShadeMap, frame.shadeToMap, frame.shade, frame.shadeMiddle.xy, position, normal, dot(normal, frame.sun.xyz));
    return WallLight(sun * beam * reaches, sky + sun * (1.0 - beam) * max(frame.sun.y, 0.0));
}

// ---- Light from all round on a surface that is not level ----
const float SKY_LEAN = 0.6;  // the sky is brightest towards the sun, even through cloud: how far its light leans that way

// The ground sends some of the light it gets back up, and a wall faces as much ground as sky.
// What the ground is the buildings are not told: this is lawn, soil and paving taken together.
const vec3 GROUND_RETURNS = vec3(0.150, 0.140, 0.095);

// The sunlight the sky hands over is a little yellower at ground level than the camera's white
// balance assumes (the lawn's and the road's colours allow for the same); every colour of a
// building is multiplied by this last of all.
const vec3 LIGHT_CORRECTION = vec3(0.975, 0.990, 1.020);

// Share of light a rough, matt surface mirrors instead of scattering: of the sky, in all directions at once.
const float MIRRORED = 0.03;

// The light that reaches a surface from everywhere but the sun's disc, as the radiance of a
// white, matt card lying in it: from the sky, as much as the surface faces it, and from the
// sunlit ground, as much as it faces that.
// normal  of the surface (world)
vec3 lightFromAllRound(vec3 normal, WallLight light)
{
    vec3 skyFrom = normalize(vec3(frame.sun.x, 0.0, frame.sun.z) * SKY_LEAN + vec3(0.0, 1.0, 0.0));
    float skyFaced = (0.5 + 0.5 * dot(normal, skyFrom)) / (0.5 + 0.5 * skyFrom.y);
    vec3 ground = (light.sun * max(frame.sun.y, 0.0) + light.sky) * GROUND_RETURNS;
    return light.sky * skyFaced + ground * (0.5 - 0.5 * normal.y);
}

#endif
