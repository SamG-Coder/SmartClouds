#ifndef SMARTROADS_CHIPS_GLSL
#define SMARTROADS_CHIPS_GLSL

#include "road_common.glsl"

// The chips of the road: pieces of crushed rock, one layer deep, lying on their flat sides in
// bitumen. They are not stored. The road is divided into squares, each square is dealt one chip
// somewhere inside it, and every point of the road belongs to the chip with the strongest claim
// on it - which gives every chip a different, many-cornered outline, and neighbours that fit one
// another, the way rolled chips do. All of a chip's own properties come from random numbers
// seeded by its square, so the same chip is there whenever the camera comes back.

const float CHIP_SIZE = 0.0090;         // side of the square each chip is dealt (m): the average size of a chip
const float CHIP_JITTER = 0.80;         // how far from the middle of its square a chip may lie, as a share of the square
const float CHIP_CLAIM = 0.42;          // how much a big chip takes from its neighbours: 0 = all chips much the same size
const float CHIP_HEIGHT = 0.50;         // how high a chip stands on the bed, as a share of CHIP_SIZE: chips lie on their flat side
const float CHIP_HEIGHT_SPREAD = 0.24;  // ... and how much lower than that the lowest ones are
const float CHIP_SHOULDER = 0.11;       // a chip rises steeply from its outline and rounds over into its top within this
                                        // far of it, as a share of CHIP_SIZE: the lower the bitumen stands, the more of
                                        // the chip shows
const float CHIP_TILT = 0.45;           // slope of the steepest facets on top of a chip
const float CHIP_GAP_NARROW = 0.005;    // half the gap a chip leaves to its neighbours, as a share of CHIP_SIZE ...
const float CHIP_GAP_WIDE = 0.055;      // ... varies from chip to chip between these
const float CHIP_ROUNDING = 0.045;      // how far the corners of a chip's outline are rounded off, as a share of CHIP_SIZE
const int CHIP_FACETS = 3;              // flat facets that make up the top of a chip
const float CHIP_TALLEST = CHIP_SIZE * CHIP_HEIGHT;  // height of the tallest chip there can be (m)

// How the road's state has changed its chips at one spot.
struct ChipWear
{
    float polish;  // height (m) above which traffic has ground everything away
    float buried;  // how much of each chip's rim lies under what has filled the gaps: 1 = none (a new road), more = more
    float sharp;   // how much of the angular, freshly broken shape is left on top: 1 = all, 0 = worn smooth
    float ragged;  // how far this point's chip outline is pushed in or out (m): what makes outlines irregular
};

struct Chip
{
    float height;    // of the chip's surface at this point, above the bed the chips lie on (m); 0 between chips
    vec3 normal;     // of that surface: x across the road, y up, z along it
    float polished;  // 1 where traffic has ground the top flat
    uint seed;       // start of the chip's own random sequence
    vec2 centre;     // where the chip lies, in the coordinates it was asked for in (m)
};

// The chip at 'spot' (m), as the road's state has left it.
Chip chipAt(vec2 spot, ChipWear wear)
{
    ivec2 cell = ivec2(floor(spot / CHIP_SIZE));

    // The chips dealt to this square and the eight around it. Each has a claim: a big chip's is
    // larger, and a point belongs to the chip whose claim on it is strongest (squared distance
    // less the claim). That keeps every border between two chips a straight line, so chips are
    // polygons, as broken rock is.
    vec2 sites[9];
    float claims[9];
    uint seeds[9];
    int mine = 0;
    float strongest = 1e9;
    for (int i = 0; i < 9; i++)
    {
        ivec2 square = cell + ivec2(i % 3 - 1, i / 3 - 1);
        uint seed = cellSeed(square, 7u);
        vec2 jitter = vec2(nextRandom(seed), nextRandom(seed)) - 0.5;
        sites[i] = (vec2(square) + 0.5 + jitter * CHIP_JITTER) * CHIP_SIZE;
        float claim = CHIP_CLAIM * CHIP_SIZE * nextRandom(seed);
        claims[i] = claim * claim;
        seeds[i] = seed;

        vec2 away = spot - sites[i];
        float strength = dot(away, away) - claims[i];
        if (strength < strongest)
        {
            strongest = strength;
            mine = i;
        }
    }

    // How far this point is from the chip's border, and which way is in. The borders with all
    // the neighbours are blended a little, which rounds the corners of the outline off.
    // (Only the nine chips above are considered. Now and then a chip's true neighbour is a
    // tenth one, two squares off, and that border comes out a little wrong; with chips jittered
    // this little it is rare, and looking further would cost every pixel for it.)
    vec2 site = sites[mine];
    float rounding = CHIP_SIZE * CHIP_ROUNDING;
    float blended = 0.0;
    vec2 inward = vec2(0.0);
    for (int i = 0; i < 9; i++)
    {
        if (i == mine)
        {
            continue;
        }

        vec2 away = spot - sites[i];
        vec2 between = site - sites[i];
        float apart = length(between);
        float fromBorder = (dot(away, away) - claims[i] - strongest) / (2.0 * apart);
        float weight = exp(-fromBorder / rounding);
        blended += weight;
        inward += between / apart * weight;
    }

    float border = -rounding * log(blended);
    inward = normalize(inward);

    uint seed = seeds[mine];
    float gap = CHIP_SIZE * mix(CHIP_GAP_NARROW, CHIP_GAP_WIDE, nextRandom(seed)) * wear.buried;
    float tallest = CHIP_TALLEST * (1.0 - CHIP_HEIGHT_SPREAD * nextRandom(seed));

    Chip chip;
    chip.seed = seeds[mine];
    chip.centre = site;
    chip.polished = 0.0;
    chip.height = 0.0;
    chip.normal = vec3(0.0, 1.0, 0.0);

    // How far inside the chip's outline this point is (m): the border, less the gap.
    float inside = border - gap + wear.ragged;
    if (inside <= 0.0)
    {
        return chip;
    }

    // The side: steep at the outline, rounding over towards the top.
    float shoulder = CHIP_SIZE * CHIP_SHOULDER;
    float remaining = 1.0 - min(inside / shoulder, 1.0);
    float height = tallest * (1.0 - remaining * remaining);
    float steepness = tallest * 2.0 * remaining / shoulder;
    vec3 normal = normalize(vec3(-inward.x * steepness, 1.0, -inward.y * steepness));

    // The top: a few flat facets, each tilted its own way. The surface is the lowest of them all.
    vec2 fromCentre = spot - site;
    for (int i = 0; i < CHIP_FACETS; i++)
    {
        vec2 slope = unitVector(nextRandom(seed) * TAU) * (CHIP_TILT * wear.sharp * nextRandom(seed));
        float facet = tallest * (0.92 + 0.2 * float(i) * nextRandom(seed)) - dot(slope, fromCentre);
        if (facet < height)
        {
            height = facet;
            normal = normalize(vec3(slope.x, 1.0, slope.y));
        }
    }

    // Traffic grinds the tops of the tallest chips flat.
    if (height > wear.polish)
    {
        height = wear.polish;
        normal = vec3(0.0, 1.0, 0.0);
        chip.polished = 1.0;
    }

    chip.height = max(height, 0.0);
    chip.normal = normal;
    return chip;
}

#endif
