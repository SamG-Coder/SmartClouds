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

// ... and where they stand apart on bare ground: each tuft lit on its own, half in its own shade.
// And how much less of the ground such tufts hide, seen from the side. (Judged, not measured.)
const float LONE_PLANT_SHADE = 0.6;
const float SPARSE_SCREEN = 0.2;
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

// ---- What lies on the ground, from too far away to draw it ----
// Each kind fades out over a range of distances (Rendering/GrassLayer.cs: these mirror its fades);
// as it does, the ground takes over its colour, as much of the ground as it hides.
const float LEAVES_FADE_START = 10.0, LEAVES_FADE_END = 22.0;
const float MULCH_FADE_START = 5.0, MULCH_FADE_END = 10.0;
const float CREEPERS_FADE_START = 8.0, CREEPERS_FADE_END = 18.0;
const float GRAVEL_FADE_START = 4.0, GRAVEL_FADE_END = 9.0;
const float STONES_FADE_START = 10.0, STONES_FADE_END = 20.0;

vec3 litterOver(vec3 ground, vec2 xz, Cover cover, float viewDistance)
{
    float mulch = MULCH_HIDE * min(mulchAt(xz, cover), 1.0) * smoothstep(MULCH_FADE_START, MULCH_FADE_END, viewDistance);
    ground = mix(ground, MULCH_AVERAGE, mulch);
    float leaves = min(LEAVES_HIDE * leavesAt(xz, cover), 0.9) * smoothstep(LEAVES_FADE_START, LEAVES_FADE_END, viewDistance);
    ground = mix(ground, LEAVES_AVERAGE, leaves);
    float gravel = min(GRAVEL_HIDE * gravelAt(xz, cover), 0.8) * smoothstep(GRAVEL_FADE_START, GRAVEL_FADE_END, viewDistance);
    ground = mix(ground, GRAVEL_AVERAGE, gravel);
    float stones = min(STONES_HIDE * stonesAt(xz, cover), 0.85) * smoothstep(STONES_FADE_START, STONES_FADE_END, viewDistance);
    ground = mix(ground, STONES_AVERAGE, stones);
    float creepers = CREEPERS_HIDE * creepersAt(xz, cover) * smoothstep(CREEPERS_FADE_START, CREEPERS_FADE_END, viewDistance);
    return mix(ground, CREEPERS_AVERAGE, creepers);
}

// ---- Cracks ----
// A crust of dry clay cracks into plates a hand or two across (the ground photographs): thin dark
// lines along the edges between plates, worked out as the edges of cells round scattered points.
const float CRACK_CELL = 0.16;     // m: about how wide a plate is
const float CRACK_WIDTH = 0.003;   // m: how wide an open crack is
const float CRACK_DARK = 0.45;     // how much of the light a crack sends back
const float CRACK_FADE = 10.0;     // m: from here on they are too fine to be seen

// How much of a pixel 'pixel' metres across at a spot is crack, 0 to 1.
float crackAt(vec2 xz, float pixel)
{
    // (The plates' edges wander a little, as cracks do.)
    vec2 bent = xz + 0.025 * (textureLod(noiseMap, xz / 0.37 + 0.11, 0.0).ra - 0.5);
    vec2 p = bent / CRACK_CELL;
    ivec2 home = ivec2(floor(p));
    vec2 nearestPoint = vec2(0.0);
    float nearest = 1e9;
    for (int dy = -1; dy <= 1; dy++)
    for (int dx = -1; dx <= 1; dx++)
    {
        uint state = cellSeed(home + ivec2(dx, dy), 71u);
        vec2 point = vec2(home + ivec2(dx, dy)) + vec2(nextRandom(state), nextRandom(state));
        float away = dot(point - p, point - p);
        if (away < nearest)
        {
            nearest = away;
            nearestPoint = point;
        }
    }

    // The distance to the nearest edge: to the line half-way between the nearest point and each other.
    float edge = 1e9;
    for (int dy = -2; dy <= 2; dy++)
    for (int dx = -2; dx <= 2; dx++)
    {
        uint state = cellSeed(home + ivec2(dx, dy), 71u);
        vec2 point = vec2(home + ivec2(dx, dy)) + vec2(nextRandom(state), nextRandom(state));
        vec2 between = point - nearestPoint;
        if (dot(between, between) > 1e-6)
        {
            edge = min(edge, dot(0.5 * (point + nearestPoint) - p, normalize(between)));
        }
    }

    float width = CRACK_WIDTH * (0.4 + 1.2 * textureLod(noiseMap, xz / 0.9 + 0.63, 0.0).g);
    float drawn = max(width, pixel);
    return (1.0 - smoothstep(0.5 * drawn, drawn, edge * CRACK_CELL)) * width / drawn;
}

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
float skyPastTufts(vec2 xz, Cover cover)
{
    float cellSize = frame.growth.w;
    ivec2 cell = ivec2(floor(xz / cellSize));

    float open = 1.0;
    for (int dy = -1; dy <= 1; dy++)
    for (int dx = -1; dx <= 1; dx++)
    {
        Tuft tuft = tuftInCell(cell + ivec2(dx, dy), cellSize, cover);
        float reach = tuft.radius + 0.5 * cellSize * min(tuft.size, 1.0);
        float near = 1.0 - smoothstep(0.0, max(reach, 1e-4), distance(xz, tuft.centre));
        open *= 1.0 - (1.0 - OPEN_UNDER_TUFT) * near * min(tuft.size, 1.0);
    }

    return open;
}

// Colour of the ground once the strands of thatch on it are no longer drawn: the soil where
// there is none, the mat where there is. 'steepness': 1 looking straight down, 0 along the ground.
// 'matted': how closed the place is, as a whole, by thatch or by grass (matted(), not the spot's).
// How closed a place is over its ground, 0 (open) to 1 (as closed as the lawn the far colours were
// measured on): what shades the ground, and what the plants shade on one another, grow in step
// with how much of the ground is covered - and from the lawn's 0.8 on, they are as measured.
float closedBy(float covered)
{
    return saturate(covered / 0.8);
}

// How closed a place is over its ground, as a whole: by a mat of dead grass, or by the grass
// standing over the mat - either shades what lies under it.
float matted(Cover cover)
{
    return max(cover.litter.thatch, cover.grass.cover);
}

vec3 matOverSoil(vec3 soil, float thatch, float steepness, float matted)
{
    // The strands shade one another only where the place has a mat of them, as a lawn does: a few
    // lying on bare ground are lit as well as the ground is.
    float shaded = closedBy(matted);
    vec3 mat = mix(STRAW_PALE, STRAW_GREY, 0.5) * mix(1.0, mix(MAT_SHADE_ALONG, MAT_SHADE_ABOVE, steepness), shaded);
    return mix(soil, mat, thatch * 0.85);
}

// The colour of the lawn at a spot as a whole, plants and all, seen from a direction.
vec3 lawnFromAfar(vec2 xz, float steepness, float viewDistance, Cover cover)
{
    Lawn lawn = sampleLawn(xz, cover);

    float blurred = smoothstep(PATCH_BLUR_START, PATCH_BLUR_END, viewDistance);
    float region = textureLod(noiseMap, xz / FAR_REGION, 0.0).r - 0.5;
    lawn.vitality = mix(lawn.vitality, saturate(cover.grass.living + region * cover.grass.patchiness), blurred);
    lawn.cover = mix(lawn.cover, saturate(cover.grass.cover + region * cover.grass.patchiness), blurred);
    lawn.thatch = mix(lawn.thatch, cover.litter.thatch, blurred);

    // (Where nothing grows or lies, nothing stands between the sun and the ground.)
    float between = mix(1.0, FAR_GROUND_LIGHT, saturate(2.0 * lawn.cover + lawn.thatch));
    vec3 ground = litterOver(matOverSoil(GROUND_LOAM * soilTint(lawn.soil), lawn.thatch, steepness, matted(cover)), xz, cover, 1e9) * between;

    // Plants shade one another, and from the side hide the ground, only where the place is
    // grown over as a lawn is: tufts standing apart on bare ground are lit, and seen between.
    float closed = closedBy(cover.grass.cover);
    vec3 plants = lawnPlantAlbedo(lawn) * mix(LONE_PLANT_SHADE, mix(PLANT_SHADE_ALONG, PLANT_SHADE_ABOVE, steepness), closed);
    // (A few tufts on bare ground hide little of it, even from the side: they stand apart, with ground showing between.)
    float hidden = 1.0 - exp(-PLANT_SCREEN * lawn.cover * mix(SPARSE_SCREEN, 1.0, closed) / max(steepness, 0.02));
    return mix(ground, plants, hidden);
}

// Light leaving a point on the ground towards the camera.
// 'steepness': 1 looking straight down at it, 0 looking along the ground; 'up': which way is up
// from the ground there (land.glsl); 'cover': what covers it.
vec3 shadeGround(vec3 position, float viewDistance, float steepness, vec3 up, Cover cover)
{
    vec2 xz = position.xz;
    Lawn lawn = sampleLawn(xz, cover);
    Daylight light = daylightAt(xz);
    vec3 toSun = frame.sunDirection.xyz;

    // Relief: the sun picks out lumps, clods and grit, each lit on one side.
    float nearby = 1.0 - smoothstep(RELIEF_FADE_START, RELIEF_FADE_END, viewDistance);
    const float STEP = 0.0008;
    float height = soilRelief(xz);
    vec2 slope = vec2(soilRelief(xz + vec2(STEP, 0.0)) - height, soilRelief(xz + vec2(0.0, STEP)) - height) / STEP;
    float relief = RELIEF * mix(0.25, 1.0, cover.soil.crumbs) * 0.01 * nearby;
    vec3 normal = normalize(up + vec3(-slope.x * relief, 0.0, -slope.y * relief));
    float chaff = textureLod(noiseMap, xz.yx / CHAFF_TILE + 0.29, 0.0).a;

    // Colour: darker in the hollows, paler on top, dusted with crumbled dead grass under thatch.
    vec3 albedo = mix(SOIL, SOIL_PALE, smoothstep(0.35, 0.75, height)) * soilTint(lawn.soil);
    albedo *= mix(1.0, 0.55 + 0.9 * height, nearby * mix(0.35, 1.0, cover.soil.crumbs));

    // A dry crust: smoother than crumbly earth, and cracked.
    if (cover.soil.cracks > 0.0 && viewDistance < CRACK_FADE)
    {
        float crack = crackAt(xz, viewDistance * frame.timing.z) * cover.soil.cracks * (1.0 - smoothstep(0.6 * CRACK_FADE, CRACK_FADE, viewDistance));
        albedo *= 1.0 - (1.0 - CRACK_DARK) * crack;
    }
    albedo = mix(albedo, LITTER, lawn.thatch * nearby * CHAFF_COVER * smoothstep(CHAFF_FROM, CHAFF_FULL, chaff));

    float open = mix(1.0, OPEN_UNDER_THATCH, lawn.thatch) * skyPastTufts(xz, cover);

    // Where the strands of thatch are no longer drawn, the ground shows the mat instead of the
    // soil under it, lit as the top of the mat would be.
    // It does so late: the few strands left half-way are in full sun, with no others to shade
    // them, and make up for the mat by themselves.
    float thatchGone = smoothstep(frame.detail.z, frame.detail.w, viewDistance);
    thatchGone *= thatchGone * thatchGone;
    albedo = mix(albedo, matOverSoil(albedo, lawn.thatch, steepness, matted(cover)), thatchGone);

    // And where the leaves, the bark and the creepers lying on it are no longer drawn, their colour.
    albedo = litterOver(albedo, xz, cover, viewDistance);
    open = mix(open, 1.0, thatchGone * lawn.thatch);

    // Past the blades' shadow map, what is given is the sunlight that reaches the ground under a
    // lawn; where the place is not grown over, nearly all of it does, but for the tufts' own shadows.
    float sunSeen = sunVisibility(position, 0.0);
    float pastMap = smoothstep(frame.shadow.y, frame.shadow.z, viewDistance);
    float grownOver = closedBy(cover.grass.cover);
    sunSeen = mix(sunSeen, mix(1.0 - 0.3 * lawn.cover, sunSeen, grownOver), pastMap);
    vec3 sun = light.sun * sunSeen * max(dot(normal, toSun), 0.0);
    vec3 soil = albedo * (sun + ambientLight(normal, open, lawn, light));

    // Far away the blades are no longer drawn, and the ground takes over their colour.
    float far = smoothstep(frame.detail.x, frame.detail.y, viewDistance);
    // Blades stand up, so a low sun that hardly lights the ground still lights them - but not on
    // a slope that faces away from it; and a slope sees less of the sky.
    float facing = dot(up, toSun);
    vec3 lightOnPlants = light.sun * mix(LOW_SUN_CATCH, 1.0, max(facing, 0.0)) * smoothstep(-0.2, 0.1, facing)
                       + light.sky * (0.5 + 0.5 * up.y);
    vec3 lawnColour = lawnFromAfar(xz, steepness, viewDistance, cover) * lightOnPlants;
    return mix(soil, lawnColour, far);
}

#endif
