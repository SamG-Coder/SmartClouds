#ifndef SMARTROADS_ASPHALT_GLSL
#define SMARTROADS_ASPHALT_GLSL

#include "road_light.glsl"
#include "road_cover.glsl"
#include "asphalt_afar.glsl"

// The road's surface, chip by chip: what shows at every point of it, and how it takes the light.
//
// A new road is clean chips of rock standing in black bitumen. Years of traffic change all of
// it: tyres grind the tops of the chips flat and polish them dark; the bitumen weathers to grey
// and, with the sand and grit that was in it or has washed into it, fills the gaps to the brim,
// burying the edges of the chips; pale dust settles in whatever hollows are left. One number,
// the wear (0 to 1), takes a spot from the one to the other.

// ---- Shape: heights as shares of the tallest chip's ----
const float POLISH_NEW = 1.05;         // traffic grinds away what stands above this: nothing, on a new road
const float POLISH_OLD = 0.88;         // ... the top eighth, on an old one
const float BINDER_NEW = 0.32;         // the bitumen between the chips comes up to here on a new road
const float BINDER_OLD = 0.80;         // ... and, with what has filled the gaps since, to here on an old one
const float FINES_FILL = 0.30;         // where fines have packed a gap full, it is filled this much of the rest of the way to the polish height
const float FINES_PATCH = 0.017;       // ... which they do in patches about this size (m)
const float TAR_OVER = 1.10;           // bled bitumen stands this far above the polish height: over the chips
const float BURIED_OLD = 3.2;          // on an old road the gaps between the visible parts of the chips are this many times wider ...
const float BURIED_PATCH = 0.034;      // ... unevenly: here the chips still touch, there they stand apart in a pool of mastic (patches this size, m)
const float BLUNTED_OLD = 0.8;         // how much of their angular tops old chips have lost
const float RAGGED = 0.0009;           // how far the outline of a worn chip wanders in and out (m) ...
const float RAGGED_SIZE = 0.0031;      // ... in wobbles of this size (m)
const float UNEVEN = 0.0035;           // chips are not dealt evenly: the squares they are dealt to are pulled about by up to this much (m) ...
const float UNEVEN_SIZE = 0.014;       // ... over distances like this (m)
const float ROUGH_SIZE = 0.0013;       // everything is rough at the size of a coarse grain of sand (m) ...
const float ROUGH_SLOPE = 0.55;        // ... with slopes up to about this (rise over run) between the chips,
const float ROUGH_ON_CHIPS = 0.45;     // and this share of that on the faces of the chips

// ---- What lies where ----
const float DUST_ON_CHIPS = 0.35;      // how much of the dust that lies between the chips also lies on them, in the pits of their faces
const float PIT_SIZE = 0.0017;         // size of those pits (m)
const float PAINT_IN_HOLLOWS = 0.70;   // paint lying between the chips is this much duller
const float RIM_SHADE = 0.70;          // right against a chip the mastic is in its shade, and dirt gathers there: this much darker
const float TAR_FRESH_BY = 0.25;       // bitumen that has come up this far is black and shining

// ---- Light between the chips ----
const float GAP_OPENING = 0.36;        // width of sky a point between chips looks up at, as a share of CHIP_SIZE
const float CRACK_DEPTH = 0.004;       // a crack is this deep (m), as far as the sky can tell
const int SHADOW_STEPS = 4;            // steps taken towards the sun to see whether a neighbouring chip is in the way
const float SHADOW_SOFT = 0.0002;      // height (m) over which a chip's shadow edge goes from dark to light

// ---- Distance ----
// Chips are drawn while a pixel is smaller than a chip; beyond that the road is the average of
// what they would have looked like (asphalt_afar.glsl).
const float CHIPS_FADE_START = 0.40;   // pixel size, in chips, at which the chips start to blur into the average
const float CHIPS_FADE_END = 1.20;     // ... and at which they are gone

// The levels that shape the surface at a spot (m above the bed the chips lie on).
struct RoadLevels
{
    float polish;  // traffic has ground away everything above this
    float binder;  // bitumen, and what has joined it, fills everything below this
};

RoadLevels roadLevels(vec2 road, RoadState state, float footprint)
{
    RoadLevels levels;
    levels.polish = CHIP_TALLEST * mix(POLISH_NEW, POLISH_OLD, state.wear);
    levels.binder = CHIP_TALLEST * mix(BINDER_NEW, BINDER_OLD, state.wear);

    // On a worn road fines pack some of the gaps full and leave others open.
    float packed = smoothstep(0.35, 0.70, variationAt(road, FINES_PATCH, 3, 42.9, footprint)) * state.wear;
    levels.binder = mix(levels.binder, levels.polish, FINES_FILL * packed);

    levels.binder = mix(levels.binder, levels.polish * TAR_OVER, state.tar);
    return levels;
}

// What the road's state at a spot has done to the chips there.
ChipWear chipWear(vec2 road, float aged, RoadLevels levels, float footprint)
{
    ChipWear wear;
    wear.polish = levels.polish;
    wear.buried = mix(1.0, BURIED_OLD * mix(0.30, 1.55, smoothstep(0.30, 0.70, variationAt(road, BURIED_PATCH, 3, 17.2, footprint))), aged);
    wear.sharp = 1.0 - BLUNTED_OLD * aged;
    wear.ragged = (grainAt(road, RAGGED_SIZE) - 0.5) * 2.0 * RAGGED * aged;
    return wear;
}

// Share of the sky a point 'depth' metres below the tops of the chips around it can see.
float skySeenFrom(float depth)
{
    float opening = GAP_OPENING * CHIP_SIZE;
    return opening / sqrt(opening * opening + 4.0 * depth * depth);
}

// Share of the sun's beam that reaches a point at 'height' on the chip field: a few steps are
// taken towards the sun to see whether a neighbouring chip stands in the way. 'spot' and
// 'wear' are what the point's own chip was asked for with; a neighbour's outline is taken to
// be shaped like the point's own, which is close enough for a shadow.
float sunlitAt(vec2 spot, float height, ChipWear wear, RoadLevels levels)
{
    vec3 sun = frame.sun.xyz;
    float towards = length(sun.xz);
    float headroom = min(levels.polish, CHIP_TALLEST) - height;   // nothing stands higher than this above the point
    if (sun.y <= 0.02 || towards <= 1e-4 || headroom <= 0.0)
    {
        return 1.0;
    }

    vec2 stride = sun.xz / towards;
    float rise = sun.y / towards;  // height the sun's ray gains per metre travelled towards it
    float sunlit = 1.0;
    for (int i = 1; i <= SHADOW_STEPS && sunlit > 0.0; i++)
    {
        float reach = CHIP_SIZE * 0.45 * float(i) * (0.6 + 0.2 * float(i));
        if (reach * rise > headroom)
        {
            break;
        }

        float there = max(chipAt(spot + stride * reach, wear).height, levels.binder);
        sunlit = min(sunlit, smoothstep(-SHADOW_SOFT, SHADOW_SOFT, height + reach * rise - there));
    }

    return sunlit;
}

// The light the road sends towards the camera from one point, with its chips drawn.
vec3 asphaltChips(vec2 road, RoadState state, RoadCover cover, vec3 view, RoadLight light, float footprint)
{
    RoadLevels levels = roadLevels(road, state, footprint);
    ChipWear wear = chipWear(road, cover.aged, levels, footprint);

    // Chips lie closer here and further apart there, bigger here and smaller there.
    vec2 uneven = (vec2(variationAt(road, UNEVEN_SIZE, 3, 42.9, footprint), variationAt(road, UNEVEN_SIZE, 3, 71.3, footprint)) - 0.5) * 2.0 * UNEVEN;
    Chip chip = chipAt(road + uneven, wear);

    bool onChip = chip.height > levels.binder && state.crack < 0.5;
    float height = max(chip.height, levels.binder);
    vec3 normal = onChip ? chip.normal : vec3(0.0, 1.0, 0.0);

    // What it is made of here.
    vec3 albedo;
    float shine;
    float painted = 0.0;
    if (onChip)
    {
        albedo = rockAlbedo(chip, road, cover.aged, footprint);
        albedo = mix(albedo, DUST, cover.dust * DUST_ON_CHIPS * smoothstep(0.35, 0.75, grainAt(road, PIT_SIZE)));
        shine = mix(SHINE_ROCK, SHINE_POLISHED, chip.polished);

        // Paint lies on the chips it was sprayed over: whole chips are painted or not, which is
        // what makes the edge of a line ragged.
        vec2 centre = chip.centre - uneven;
        if (lineAt(centre) > 0.0)
        {
            uint flake = pcgHash(chip.seed ^ 0x51ed270bu);
            painted = step(nextRandom(flake), paintLeftAt(centre, footprint) * 1.2);
        }
    }
    else
    {
        // Bitumen and what has joined it between the chips; black and shining where it has come up fresh.
        float fresh = smoothstep(0.0, TAR_FRESH_BY, state.tar);
        albedo = mix(matrixAlbedo(road, cover.aged, cover.dust, footprint), TAR, fresh);
        albedo *= mix(RIM_SHADE, 1.0, smoothstep(0.0, 0.5 * levels.binder, levels.binder - chip.height));
        shine = mix(SHINE_MASTIC, SHINE_TAR, fresh);
        painted = cover.paint * PAINT_IN_HOLLOWS * (1.0 - fresh);
    }

    albedo = mix(albedo * cover.mottle, paintAlbedo(), painted);
    albedo = mix(albedo, CRACK, state.crack) * LIGHT_CORRECTION;

    // Nothing here is smooth: every surface is pitted and grainy, which tilts it this way and that.
    float roughSeen = seenAt(footprint, ROUGH_SIZE);
    if (roughSeen > 0.0)
    {
        float reach = ROUGH_SIZE * 0.5;
        float here = speckAt(road, ROUGH_SIZE);
        vec2 tilt = vec2(speckAt(road + vec2(reach, 0.0), ROUGH_SIZE) - here, speckAt(road + vec2(0.0, reach), ROUGH_SIZE) - here)
                  * (ROUGH_SLOPE * roughSeen * (onChip ? ROUGH_ON_CHIPS : 1.0));
        normal = normalize(normal + vec3(-tilt.x, 0.0, -tilt.y));
    }

    // Skylight reaches less far down between the chips; sunlight may be stopped by a neighbour.
    float skyline = min(levels.polish, CHIP_TALLEST * 0.9);
    float skySeen = skySeenFrom(max(skyline - height, 0.0) + state.crack * CRACK_DEPTH) * skyFacing(normal);
    float sunlit = sunIsOut(light) ? sunlitAt(road + uneven, height, wear, levels) : 1.0;

    float facing = max(dot(normal, frame.sun.xyz), 0.0);
    return albedo * (light.sun * facing * sunlit + light.sky * skySeen)
         + mirroredLight(normal, view, shine, light, sunlit, skySeen);
}

// The light the road sends towards the camera from one point.
// road      the point, in road coordinates (m)
// view      unit vector towards the camera, in the road's frame
// footprint metres of road that one pixel covers there
vec3 asphaltRadiance(vec2 road, vec3 view, RoadLight light, float footprint)
{
    // How much of the chips a pixel this size still shows: all, some, or none.
    float chips = 1.0 - smoothstep(CHIPS_FADE_START, CHIPS_FADE_END, footprint / CHIP_SIZE);

    RoadState state = roadStateAt(road, footprint, chips > 0.0);
    RoadCover cover = roadCoverAt(road, state, footprint);

    vec3 colour = vec3(0.0);
    if (chips < 1.0)
    {
        colour = asphaltFromAfar(road, state, cover, view, light, footprint);
    }

    if (chips > 0.0)
    {
        colour = mix(colour, asphaltChips(road, state, cover, view, light, footprint), chips);
    }

    return colour;
}

#endif
