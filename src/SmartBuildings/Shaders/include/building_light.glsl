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

// And the buildings as seen from straight above, in depth: what is overhead of any point. Under
// a roof the sky does not light a room; what comes in at the windows and off the walls does.
layout(set = 1, binding = 6) uniform sampler2DShadow overheadMap;

// The light at one spot.
struct WallLight
{
    vec3 sun;       // straight from the sun's disc, on a surface facing it: what casts shadows
    vec3 sky;       // from everywhere else, on level ground
    vec3 indoors;   // what there is of it in a room: see INDOORS_...
    vec3 ground;    // what level ground out in the open gets of both: what the ground round about has to send back up
    float open;     // how open to the sky the spot is: 1 out of doors, 0 well under a roof
};

// ---- Under a roof ----
// The map holds only what roofs: slabs, and the undersides of stairs (wall_overhead.vert). It
// knows what is overhead of a point, not what stands beside it - a wall keeps the sky off a floor
// as surely as a roof does - so the sky is not let in sideways under a roof at all. A spot is
// under cover if roof is straight over it; a spot that is not, but is closed in by roof most of
// the way round - the floor at the bottom of a stair's well - sees a strip of sky, and gets that
// much of it. Where nothing is roofed, nothing here changes anything.
const float OVERHEAD_LIFT = 0.06;     // what is overhead begins this far above the spot (m) - below it, for an underside
const float OVERHEAD_CLEAR = 0.15;    // an upright face is judged by a spot this far out in front of it (m)
const float OVERHEAD_OWN = 0.05;      // 'straight over' is judged over a patch this far round the spot (m): the edge of a roof's light is about twice this soft
const float OVERHEAD_ROUND = 1.0;     // 'closed in' is judged on a ring this far round it (m)
const float CLOSED_IN_FROM = 0.5;     // roof over this share of the ring, or less, takes nothing off the sky: a house beside the spot is half ...
const float CLOSED_IN_BY = 0.9;       // ... and over this share, all of it
const float UNDER_ROUND = 0.4;        // an underside is under cover if roof goes on round it this far (m) ...
const float UNDER_FROM = 0.15;        // ... over more than this share of that ring ...
const float UNDER_BY = 0.4;           // ... and wholly so by this: the corner of a room

// Eight places on a ring.
const vec2 OVERHEAD_RING[8] = vec2[8](
    vec2(0.924, 0.383), vec2(0.383, 0.924), vec2(-0.383, 0.924), vec2(-0.924, 0.383),
    vec2(-0.924, -0.383), vec2(-0.383, -0.924), vec2(0.383, -0.924), vec2(0.924, -0.383));

// Whether nothing is over a point: 1 if so, 0 if something is (filtered: between the two at an edge).
float nothingOver(vec3 point)
{
    vec4 clip = frame.overheadToMap * vec4(point, 1.0);
    return texture(overheadMap, vec3(clip.xy * 0.5 + 0.5, clip.z));
}

// Share of a ring round a point that has something over it.
float roofRound(vec3 middle, float radius)
{
    float open = 0.0;
    for (int place = 0; place < 8; place++)
    {
        open += nothingOver(middle + vec3(OVERHEAD_RING[place].x, 0.0, OVERHEAD_RING[place].y) * radius);
    }

    return 1.0 - open / 8.0;
}

// How open to the sky a point of a surface is: 1 out of doors, 0 under a roof.
float openToSky(vec3 position, vec3 normal)
{
    if (frame.overhead.w <= 0.0 || distance(position.xz, frame.overhead.xy) > frame.overhead.z - 2.0 * OVERHEAD_ROUND)
    {
        return 1.0;
    }

    if (normal.y < -0.5)
    {
        // An underside has itself overhead; what matters is whether it is the underside of a roof.
        return 1.0 - smoothstep(UNDER_FROM, UNDER_BY, roofRound(position - vec3(0.0, OVERHEAD_LIFT, 0.0), UNDER_ROUND));
    }

    vec3 middle = position + vec3(normal.x, OVERHEAD_LIFT, normal.z) * vec3(OVERHEAD_CLEAR, 1.0, OVERHEAD_CLEAR);
    float own = 0.2 * (nothingOver(middle)
        + nothingOver(middle + vec3(OVERHEAD_OWN, 0.0, 0.0)) + nothingOver(middle - vec3(OVERHEAD_OWN, 0.0, 0.0))
        + nothingOver(middle + vec3(0.0, 0.0, OVERHEAD_OWN)) + nothingOver(middle - vec3(0.0, 0.0, OVERHEAD_OWN)));
    if (own <= 0.0)
    {
        return 0.0;
    }

    return own * (1.0 - smoothstep(CLOSED_IN_FROM, CLOSED_IN_BY, roofRound(middle, OVERHEAD_ROUND)));
}

// Indoors. What lights a room is the daylight that comes in at its openings and is passed about
// by its floor, walls and ceiling: a share of the sky's light, most of its blue lost on the way,
// and a smaller share of the sunlight that falls on the ground outside - a room is a little
// darker than the shade out of doors, under cloud or a clear sky alike.
const float INDOORS_SKY = 0.42;     // the share of the sky's light
const float INDOORS_SUN = 0.15;     // ... and of the sunlight on level ground
const float INDOORS_PALE = 0.7;     // how much of the sky's colour is lost
const float INDOORS_SHAPED = 0.2;   // it comes from no way in particular: a floor gets this much more of it than a wall, a ceiling this much less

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
    vec3 skyAndCloud = sky + sun * (1.0 - beam) * max(frame.sun.y, 0.0);
    vec3 indoors = mix(skyAndCloud, vec3(luminance(skyAndCloud)), INDOORS_PALE) * INDOORS_SKY + sun * (beam * max(frame.sun.y, 0.0) * INDOORS_SUN);
    vec3 onOpenGround = skyAndCloud + sun * (beam * max(frame.sun.y, 0.0));
    return WallLight(sun * beam * reaches, skyAndCloud, indoors, onOpenGround, openToSky(position, normal));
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

// How much of the ground a surface looks out on lies beyond whatever shades the surface itself.
const float GROUND_BEYOND = 0.7;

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
    // The ground a surface looks out on is mostly not where the surface stands: a wall in the
    // shade of its own eaves still faces a lawn in the sun. So what the ground sends back is
    // reckoned mostly from the light on open ground, and only partly from the light at the spot.
    vec3 atTheSpot = light.sun * max(frame.sun.y, 0.0) + light.sky;
    vec3 ground = mix(atTheSpot, light.ground, GROUND_BEYOND) * GROUND_RETURNS;
    vec3 outdoors = light.sky * skyFaced + ground * (0.5 - 0.5 * normal.y);
    if (light.open >= 1.0)
    {
        return outdoors;
    }

    return mix(light.indoors * (1.0 + INDOORS_SHAPED * normal.y), outdoors, light.open);
}

#endif
