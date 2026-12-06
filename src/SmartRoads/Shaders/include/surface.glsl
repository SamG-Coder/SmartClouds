#ifndef SMARTROADS_SURFACE_GLSL
#define SMARTROADS_SURFACE_GLSL

#include "road_coordinates.glsl"
#include "road_noise.glsl"

// What the road is like at one spot, at every scale bigger than a chip: how worn it is, whether
// bitumen has come up there, whether it lies in a crack. This is what puts wheel paths, streaks
// of tar, seams, patches and crazing on the road; stones.glsl and asphalt.glsl then turn it
// into chips.

struct RoadState
{
    float wear;   // 0 = a new seal ... 1 = ground flat by years of traffic
    float tar;    // how far bitumen has come up: 0 = not at all, 1 = over the tops of the chips
    float crack;  // 1 in a crack, 0 away from one
};

// ---- Traffic ----
const float WHEEL_PATH = 0.80;        // tyres run this far either side of the middle of the road (m)
const float WHEEL_PATH_WIDTH = 0.32;  // half the width of the strip a tyre wears (m)
const float WHEEL_WEAR = 0.25;        // how much more worn the wheel paths are than the rest
const float WEAR_PATCH = 2.25;        // wear varies in patches about this size (m) ...
const float WEAR_PATCHINESS = 0.25;   // ... by this much

// ---- Tar ----
const float TAR_STREAK = 0.56;        // bitumen comes up in streaks: along a wheel path, lengths about this long (m) bleed ...
const float TAR_STREAK_BROKEN = 0.63; // ... broken up at about this size (m)
const float TAR_LUMP = 0.047;         // within a streak it comes up in lumps about this far apart (m)
const float TAR_LUMP_PULL = 0.03;     // how far the lumps are pulled out of round (m)
const float TAR_FROM_WEAR = 0.2;      // a road has to be at least this worn before it bleeds at all

// ---- Laying and patching ----
const float LAID_LENGTH = 46.0;       // one length of road (m): the next was laid another day, and wears differently
const float LAID_DIFFERENCE = 0.35;   // how much one length's wear can differ from the next's
const float SEAM = 0.011;             // half the width of the line of bitumen that seals a seam or the edge of a patch (m)
const float SEAM_RAGGED = 0.0033;     // size of the wobble in a seam's edge (m)
const float EDGE_BAND = 0.38;         // width of the strip along the channel that is sometimes relaid on its own (m)
const float PATCH_SPACING = 9.0;      // at most one patch to each stretch of this length, on each side of the road (m)
const float NEW_SURFACE = 0.12;       // the wear of a patch or a relaid strip: nearly new

// ---- Cracks ----
const float CRACK_BLOCK = 0.14;       // crazed asphalt breaks into blocks about this size (m)
const float CRACK_WIDTH = 0.0016;     // half the width of a crack (m)
const float CRACK_WANDER = 0.02;      // how far a crack wanders from a straight line (m)
const float CRAZED_PATCH = 5.75;      // crazing comes in patches about this size (m)
const float CRAZED_FROM_WEAR = 0.3;   // a road has to be at least this worn before it crazes

// How much a spot is driven over, 0 to 1: most where the tyres run.
float wheelPathAt(vec2 road)
{
    float offset = (abs(road.x) - WHEEL_PATH) / WHEEL_PATH_WIDTH;
    return exp(-offset * offset);
}

// 1 within a sealed seam whose middle is 'fromSeam' metres away, 0 outside it. 'ragged' (m)
// pushes its edge in and out.
float sealedSeam(float fromSeam, float ragged)
{
    return 1.0 - smoothstep(SEAM * 0.6, SEAM, abs(fromSeam) + ragged);
}

// How far 'road' is from the nearest crack of a crazed stretch (m). The road is broken into
// blocks around scattered points; the cracks are the borders between blocks.
float crazingAt(vec2 road)
{
    vec2 grid = road / CRACK_BLOCK;
    ivec2 cell = ivec2(floor(grid));

    // The block this point belongs to: the nearest of the points dealt to the squares around it.
    ivec2 mine = cell;
    vec2 site = vec2(0.0);
    float nearest = 1e9;
    for (int i = 0; i < 9; i++)
    {
        ivec2 square = cell + ivec2(i % 3 - 1, i / 3 - 1);
        uint seed = cellSeed(square, 53u);
        vec2 at = vec2(square) + vec2(nextRandom(seed), nextRandom(seed));
        float d = distance(grid, at);
        if (d < nearest) { nearest = d; mine = square; site = at; }
    }

    // Its nearest border: looked for around the block's own square, not the point's, so that no
    // neighbour is missed.
    float border = 1e9;
    for (int i = 0; i < 25; i++)
    {
        ivec2 square = mine + ivec2(i % 5 - 2, i / 5 - 2);
        if (square == mine)
        {
            continue;
        }

        uint seed = cellSeed(square, 53u);
        vec2 at = vec2(square) + vec2(nextRandom(seed), nextRandom(seed));
        border = min(border, dot(grid - 0.5 * (site + at), normalize(site - at)));
    }

    return border * CRACK_BLOCK;
}

// footprint   metres of road one pixel covers at the spot
// chipsDrawn  false for a spot too far away for its chips to be drawn: cracks are then left out,
//             being far thinner than a pixel
RoadState roadStateAt(vec2 road, float footprint, bool chipsDrawn)
{
    float wheel = wheelPathAt(road);
    float patching = frame.surface.w;

    RoadState state;
    state.wear = frame.surface.x * (1.0 - 0.6 * WHEEL_WEAR + WHEEL_WEAR * wheel)
               + (variationAt(road, WEAR_PATCH, 5, 0.0, footprint) - 0.5) * WEAR_PATCHINESS;

    float ragged = (grainAt(road, SEAM_RAGGED) - 0.5) * SEAM * 1.6;
    float sealed = 0.0;

    // Lengths of road laid on different days, with a sealed seam between one and the next.
    float lengths = road.y / LAID_LENGTH + 0.37;
    uint laid = cellSeed(ivec2(int(floor(lengths)), 0), 61u);
    state.wear += (nextRandom(laid) - 0.5) * LAID_DIFFERENCE * patching;
    float fromSeam = (fract(lengths + 0.5) - 0.5) * LAID_LENGTH;
    sealed = max(sealed, sealedSeam(fromSeam, ragged) * step(0.15, patching));

    // The strip along the channel, relaid on its own along some lengths.
    if (nextRandom(laid) < patching * 1.1)
    {
        float fromBand = asphaltEdge() - EDGE_BAND - abs(road.x);
        state.wear = fromBand < 0.0 ? NEW_SURFACE : state.wear;
        sealed = max(sealed, sealedSeam(fromBand, ragged) * 0.8);
    }

    // Patches: a trench dug along a lane and filled in.
    float stretch = road.y / PATCH_SPACING;
    uint dug = cellSeed(ivec2(int(floor(stretch)), road.x < 0.0 ? 1 : 0), 67u);
    if (nextRandom(dug) < patching * 0.5)
    {
        vec2 middle = vec2(mix(0.9, asphaltEdge() - 1.0, nextRandom(dug)), (floor(stretch) + mix(0.3, 0.7, nextRandom(dug))) * PATCH_SPACING);
        vec2 size = vec2(mix(0.35, 0.85, nextRandom(dug)), mix(0.6, 1.8, nextRandom(dug)));
        vec2 outside = abs(vec2(abs(road.x), road.y) - middle) - size;
        float fromEdge = max(outside.x, outside.y);
        state.wear = fromEdge < 0.0 ? NEW_SURFACE + 0.2 * nextRandom(dug) : state.wear;
        sealed = max(sealed, sealedSeam(fromEdge, ragged));
    }

    state.wear = saturate(state.wear);

    // Bitumen comes up where the road is squeezed most: under the tyres, in streaks. Within a
    // streak it comes up in lumps, a few chips at a time. Most of the road is nowhere near one.
    state.tar = 0.0;
    float bleeding = frame.surface.y * wheel * smoothstep(TAR_FROM_WEAR, 0.5, state.wear);
    if (bleeding > 0.03)
    {
        float streak = smoothstep(0.35, 0.65, variationAt(road, TAR_STREAK, 4, 4.96, footprint)
                                            + (variationAt(road, TAR_STREAK_BROKEN, 5, 0.0, footprint) - 0.5) * 0.6);
        float reach = bleeding * streak;
        if (reach > 0.03)
        {
            vec2 pull = vec2(variationAt(road, 0.031, 4, 4.96, footprint), variationAt(road, 0.0078, 3, 42.9, footprint)) - 0.5;
            float lumps = lumpsAt(road + pull * TAR_LUMP_PULL, TAR_LUMP) + (variationAt(road, 0.023, 4, 9.1, footprint) - 0.5) * 0.6;
            state.tar = smoothstep(1.0 - 0.7 * reach, 1.08 - 0.7 * reach, lumps) * smoothstep(0.03, 0.10, reach);
        }
    }

    state.tar = max(state.tar, sealed);

    // Cracks: old asphalt crazes into blocks, in patches. No cracking, no cracks; a little, a few patches.
    state.crack = 0.0;
    float cracking = frame.surface.z;
    if (chipsDrawn && cracking > 0.0 && state.wear > CRAZED_FROM_WEAR)
    {
        float prone = 0.55 * variationAt(road, CRAZED_PATCH, 5, 0.0, footprint) + 0.45 * variationAt(road, 0.31, 4, 4.96, footprint) + 0.25;
        float threshold = max(1.27 - 2.1 * cracking, 0.35);
        float crazed = smoothstep(threshold, threshold + 0.1, prone) * smoothstep(CRAZED_FROM_WEAR, 0.6, state.wear);
        if (crazed > 0.0)
        {
            float width = CRACK_WIDTH * (0.5 + crazed) * (0.6 + 0.8 * variationAt(road, 0.0094, 3, 42.9, footprint));
            vec2 wander = vec2(variationAt(road, 0.0125, 3, 42.9, footprint), variationAt(road, 0.05, 4, 4.96, footprint)) - 0.5;
            state.crack = (1.0 - smoothstep(width * 0.6, width, crazingAt(road + wander * CRACK_WANDER))) * (1.0 - state.tar);
        }
    }

    return state;
}

#endif
