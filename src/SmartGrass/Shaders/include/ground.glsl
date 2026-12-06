#ifndef SMARTGRASS_GROUND_GLSL
#define SMARTGRASS_GROUND_GLSL

#include "plants.glsl"
#include "shadow.glsl"
#include "ambient.glsl"

// The soil under the lawn, and - far from the camera, where no blades are drawn any more - the
// lawn itself as one flat colour.

// Sizes (m) at which the noise texture repeats when it is used for the soil's relief: gentle
// lumps a hand wide, scattered clods and stones the size of a fingertip, crumbs, and grit.
const float LUMP_TILE = 1.9;
const float CLOD_TILE = 0.62;
const float CRUMB_TILE = 0.45;
const float GRIT_TILE = 0.11;

// How tall the relief is compared with how wide: larger makes the sun pick out every crumb.
const float RELIEF = 0.30;

// Size (m) at which the noise repeats when it scatters chaff over the soil, and the range of the
// noise that counts as a crumb of it.
const float CHAFF_TILE = 0.16;
const float CHAFF_FROM = 0.56;
const float CHAFF_FULL = 0.72;

// How much of a crumb of chaff is chaff rather than the soil it is trodden into.
const float CHAFF_COVER = 0.55;

// Distances (m) between which the soil's fine relief fades out. Further away it is smaller than
// a pixel and would only sparkle.
const float RELIEF_FADE_START = 3.0;
const float RELIEF_FADE_END = 12.0;

// How far up the plants the soil counts as being for its light (see ambient.glsl): on open
// ground it sees the whole sky, under a full mat of thatch or right under a tuft next to none.
const float OPEN_UNDER_THATCH = 0.15;
const float OPEN_UNDER_TUFT = 0.25;

// ---- The lawn from too far away to draw its strands and blades ----
// These numbers were measured from the strands and blades themselves, by rendering the lawn up
// close from above and from the side, so that the flat colours take over without a seam.
// Each is the brightness of something compared with a flat sheet of its colour, seen from along
// the ground and from straight above.

// A mat of thatch: strands shade the strands under them, and from the side one looks into the
// shaded gaps between them.
const float MAT_SHADE_ALONG = 0.16;
const float MAT_SHADE_ABOVE = 0.45;

// Plants: blades shade one another and stand at an angle to the sun, and from the side their
// shaded flanks are all one sees.
const float PLANT_SHADE_ALONG = 0.25;
const float PLANT_SHADE_ABOVE = 0.41;

// Share of the sunlight that reaches the ground between plants that are too far away to have
// shadows (see shadow.glsl); the same number as FAR_SUN_LOW there, counting skylight in.
const float FAR_GROUND_LIGHT = 0.65;

// Share of a low sun's light that a lawn full of upright blades still catches, when level
// ground would catch almost none.
const float LOW_SUN_CATCH = 0.18;

// How well the plants hide the ground behind them: the share hidden is
// 1 - exp(-PLANT_SCREEN * cover / steepness), where steepness is 1 looking straight down and
// falls to 0 looking along the ground. From the side one sees nothing but plants.
const float PLANT_SCREEN = 0.75;

// Distances (m) between which the lawn map's patches blur into the lawn's average. Further
// away than this they are smaller than a pixel, and the map's repeats would show as stripes.
const float PATCH_BLUR_START = 30.0;
const float PATCH_BLUR_END = 140.0;

// Size (m) of the broad regions that keep the distant lawn from being one flat colour.
const float FAR_REGION = 380.0;

// Height of the soil's relief at a point, 0 to 1.
float soilRelief(vec2 xz)
{
    float lumps = textureLod(noiseMap, xz / LUMP_TILE, 0.0).g;
    float crumbs = textureLod(noiseMap, xz.yx / CRUMB_TILE + 0.53, 0.0).a;
    float grit = textureLod(noiseMap, xz / GRIT_TILE + 0.67, 0.0).a;

    // Only the tops of the cell pattern: separate clods, not the web of creases between cells.
    float clods = smoothstep(0.72, 0.95, textureLod(noiseMap, xz / CLOD_TILE + 0.31, 0.0).b);
    return lumps * 0.25 + crumbs * 0.35 + grit * 0.20 + clods * 0.20;
}

// How much of the sky the soil sees past the tufts standing around a point, 0 to 1.
float skyPastTufts(vec2 xz)
{
    float cellSize = frame.growth.w;
    ivec2 cell = ivec2(floor(xz / cellSize));

    float open = 1.0;
    for (int dy = -1; dy <= 1; dy++)
    for (int dx = -1; dx <= 1; dx++)
    {
        Tuft tuft = tuftInCell(cell + ivec2(dx, dy), cellSize);
        float reach = tuft.radius + 0.5 * cellSize * min(tuft.size, 1.0);
        float near = 1.0 - smoothstep(0.0, max(reach, 1e-4), distance(xz, tuft.centre));
        open *= 1.0 - (1.0 - OPEN_UNDER_TUFT) * near * min(tuft.size, 1.0);
    }

    return open;
}

// Colour of the ground once the strands of thatch on it are no longer drawn: the soil where
// there is none, the mat where there is. 'steepness': 1 looking straight down, 0 along the ground.
vec3 matOverSoil(vec3 soil, float thatch, float steepness)
{
    vec3 mat = mix(STRAW_PALE, STRAW_GREY, 0.5) * mix(MAT_SHADE_ALONG, MAT_SHADE_ABOVE, steepness);
    return mix(soil, mat, thatch * 0.85);
}

// The colour of the lawn at a spot as a whole, plants and all, seen from a direction.
vec3 lawnFromAfar(vec2 xz, float steepness, float viewDistance)
{
    Lawn lawn = sampleLawn(xz);

    float blurred = smoothstep(PATCH_BLUR_START, PATCH_BLUR_END, viewDistance);
    float region = textureLod(noiseMap, xz / FAR_REGION, 0.0).r - 0.5;
    lawn.vitality = mix(lawn.vitality, saturate(frame.lawn.x + region * frame.lawn.z), blurred);
    lawn.cover = mix(lawn.cover, saturate(frame.lawn.y + region * frame.lawn.z), blurred);
    lawn.thatch = mix(lawn.thatch, frame.growth.y, blurred);

    vec3 ground = matOverSoil(mix(SOIL, SOIL_PALE, 0.5), lawn.thatch, steepness) * FAR_GROUND_LIGHT;
    vec3 plants = lawnPlantAlbedo(lawn) * mix(PLANT_SHADE_ALONG, PLANT_SHADE_ABOVE, steepness);
    float hidden = 1.0 - exp(-PLANT_SCREEN * lawn.cover / max(steepness, 0.02));
    return mix(ground, plants, hidden);
}

// Light leaving a point on the ground towards the camera.
// 'steepness': 1 looking straight down at it, 0 looking along the ground.
vec3 shadeGround(vec3 position, float viewDistance, float steepness)
{
    vec2 xz = position.xz;
    Lawn lawn = sampleLawn(xz);
    Daylight light = daylightAt(position);
    vec3 toSun = frame.sunDirection.xyz;

    // Relief: the sun picks out lumps, clods and grit, each lit on one side.
    float nearby = 1.0 - smoothstep(RELIEF_FADE_START, RELIEF_FADE_END, viewDistance);
    const float STEP = 0.0008;
    float height = soilRelief(xz);
    vec2 slope = vec2(soilRelief(xz + vec2(STEP, 0.0)) - height, soilRelief(xz + vec2(0.0, STEP)) - height) / STEP;
    vec3 normal = normalize(vec3(-slope.x * RELIEF * 0.01 * nearby, 1.0, -slope.y * RELIEF * 0.01 * nearby));
    float chaff = textureLod(noiseMap, xz.yx / CHAFF_TILE + 0.29, 0.0).a;

    // Colour: darker in the hollows, paler on top, dusted with crumbled dead grass under thatch.
    vec3 albedo = mix(SOIL, SOIL_PALE, smoothstep(0.35, 0.75, height));
    albedo *= mix(1.0, 0.55 + 0.9 * height, nearby);
    albedo = mix(albedo, LITTER, lawn.thatch * nearby * CHAFF_COVER * smoothstep(CHAFF_FROM, CHAFF_FULL, chaff));

    float open = mix(1.0, OPEN_UNDER_THATCH, lawn.thatch) * skyPastTufts(xz);

    // Where the strands of thatch are no longer drawn, the ground shows the mat instead of the
    // soil under it, lit as the top of the mat would be.
    // It does so late: the few strands left half-way are in full sun, with no others to shade
    // them, and make up for the mat by themselves.
    float thatchGone = smoothstep(frame.detail.z, frame.detail.w, viewDistance);
    thatchGone *= thatchGone * thatchGone;
    albedo = mix(albedo, matOverSoil(albedo, lawn.thatch, steepness), thatchGone);
    open = mix(open, 1.0, thatchGone * lawn.thatch);

    vec3 sun = light.sun * sunVisibility(position, 0.0) * max(dot(normal, toSun), 0.0);
    vec3 soil = albedo * (sun + ambientLight(normal, open, lawn, light));

    // Far away the blades are no longer drawn, and the ground takes over their colour.
    float far = smoothstep(frame.detail.x, frame.detail.y, viewDistance);
    // Blades stand up, so a low sun that hardly lights the ground still lights them.
    vec3 lightOnPlants = light.sun * mix(LOW_SUN_CATCH, 1.0, max(toSun.y, 0.0)) + light.sky;
    vec3 lawnColour = lawnFromAfar(xz, steepness, viewDistance) * lightOnPlants;
    return mix(soil, lawnColour, far);
}

#endif
