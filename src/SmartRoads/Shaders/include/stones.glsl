#ifndef SMARTROADS_STONES_GLSL
#define SMARTROADS_STONES_GLSL

#include "road_common.glsl"

// The stones of the road: chips of crushed rock, one layer deep, lying on their flat sides in
// bitumen. They are not stored. The road is divided into squares, each square is dealt one stone
// somewhere inside it, and every point of the road belongs to the stone it is nearest to - which
// gives every stone a different, many-cornered outline, and neighbours that fit one another, the
// way rolled chips do. All of a stone's own properties come from random numbers seeded by its
// square, so the same stone is there whenever the camera comes back.

const float STONE_SIZE = 0.0090;        // side of the square each stone is dealt (m): the average size of a stone
const float STONE_JITTER = 0.80;        // how far from the middle of its square a stone may lie, as a share of the square
const float STONE_CROWDING = 0.42;      // how much a big stone takes from its neighbours: 0 = all stones much the same size
const float STONE_HEIGHT = 0.50;        // how high a stone stands on the bed, as a share of STONE_SIZE: chips lie on their flat side
const float STONE_HEIGHT_SPREAD = 0.24; // ... and how much lower than that the lowest ones are
const float STONE_SHOULDER = 0.11;      // a stone rises steeply from its outline and rounds over into its top within this
                                        // far of it, as a share of STONE_SIZE: the lower the bitumen stands, the more of
                                        // the stone shows
const float STONE_TILT = 0.45;          // slope of the steepest facets on top of a stone
const float STONE_GAP_NARROW = 0.005;   // half the gap a stone leaves to its neighbours, as a share of STONE_SIZE ...
const float STONE_GAP_WIDE = 0.055;     // ... varies from stone to stone between these
const float STONE_ROUNDING = 0.045;     // how far the corners of a stone's outline are rounded off, as a share of STONE_SIZE
const int STONE_FACETS = 3;             // flat facets that make up the top of a stone

// How the road's state has changed its stones at one spot.
struct StoneWear
{
    float polish;  // height (m) above which traffic has ground everything away
    float buried;  // how much of each stone's rim lies under what has filled the gaps: 1 = none (a new road), more = more
    float sharp;   // how much of the angular, freshly broken shape is left on top: 1 = all, 0 = worn smooth
    float ragged;  // how far this point's stone outline is pushed in or out (m): what makes outlines irregular
};

struct Stone
{
    float height;    // of the stone's surface at this point, above the bed the stones lie on (m); 0 between stones
    float inside;    // how far this point is inside the stone's outline (m); negative in the gap between stones
    vec3 normal;     // of that surface: x across the road, y up, z along it
    float polished;  // 1 where traffic has ground the top flat
    float tallest;   // height of this stone's highest point before any wear (m)
    uint seed;       // start of the stone's own random sequence
    vec2 centre;     // where the stone lies (road coordinates, m)
};

// The height of the tallest stone there can be (m).
float tallestStone()
{
    return STONE_SIZE * STONE_HEIGHT;
}

// The stone at 'road' (road coordinates, m), as the road's state has left it.
Stone stoneAt(vec2 road, StoneWear wear)
{
    ivec2 cell = ivec2(floor(road / STONE_SIZE));

    // The stones dealt to this square and the eight around it. Each has a claim: a big stone's
    // is larger, and a point belongs to the stone whose claim on it is strongest (squared
    // distance less the claim). That keeps every border between two stones a straight line, so
    // stones are polygons, as broken rock is.
    vec2 sites[9];
    float claims[9];
    uint seeds[9];
    int mine = 0;
    float strongest = 1e9;
    for (int i = 0; i < 9; i++)
    {
        ivec2 square = cell + ivec2(i % 3 - 1, i / 3 - 1);
        uint state = cellSeed(square, 7u);
        vec2 jitter = vec2(nextRandom(state), nextRandom(state)) - 0.5;
        sites[i] = (vec2(square) + 0.5 + jitter * STONE_JITTER) * STONE_SIZE;
        float claim = STONE_CROWDING * STONE_SIZE * nextRandom(state);
        claims[i] = claim * claim;
        seeds[i] = state;

        vec2 away = road - sites[i];
        float strength = dot(away, away) - claims[i];
        if (strength < strongest)
        {
            strongest = strength;
            mine = i;
        }
    }

    // How far this point is from the stone's border, and which way is in. The borders with all
    // the neighbours are blended a little, which rounds the corners of the outline off.
    vec2 site = sites[mine];
    float rounding = STONE_SIZE * STONE_ROUNDING;
    float blended = 0.0;
    vec2 inward = vec2(0.0);
    for (int i = 0; i < 9; i++)
    {
        if (i == mine)
        {
            continue;
        }

        vec2 away = road - sites[i];
        vec2 between = site - sites[i];
        float apart = length(between);
        float fromBorder = (dot(away, away) - claims[i] - strongest) / (2.0 * apart);
        float weight = exp(-fromBorder / rounding);
        blended += weight;
        inward += between / apart * weight;
    }

    float border = -rounding * log(blended);
    inward = normalize(inward);

    uint state = seeds[mine];
    float gap = STONE_SIZE * mix(STONE_GAP_NARROW, STONE_GAP_WIDE, nextRandom(state)) * wear.buried;

    Stone stone;
    stone.seed = seeds[mine];
    stone.centre = site;
    stone.tallest = STONE_SIZE * STONE_HEIGHT * (1.0 - STONE_HEIGHT_SPREAD * nextRandom(state));
    stone.polished = 0.0;
    stone.height = 0.0;
    stone.normal = vec3(0.0, 1.0, 0.0);

    // How far inside the stone's outline this point is (m): the border, less the gap.
    float inside = border - gap + wear.ragged;
    stone.inside = inside;
    if (inside <= 0.0)
    {
        return stone;
    }

    // The side: steep at the outline, rounding over towards the top.
    float shoulder = STONE_SIZE * STONE_SHOULDER;
    float remaining = 1.0 - min(inside / shoulder, 1.0);
    float height = stone.tallest * (1.0 - remaining * remaining);
    float steepness = stone.tallest * 2.0 * remaining / shoulder;
    vec3 normal = normalize(vec3(-inward.x * steepness, 1.0, -inward.y * steepness));

    // The top: a few flat facets, each tilted its own way. The surface is the lowest of them all.
    vec2 fromCentre = road - site;
    for (int i = 0; i < STONE_FACETS; i++)
    {
        vec2 slope = unitVector(nextRandom(state) * TAU) * (STONE_TILT * wear.sharp * nextRandom(state));
        float facet = stone.tallest * (0.92 + 0.2 * float(i) * nextRandom(state)) - dot(slope, fromCentre);
        if (facet < height)
        {
            height = facet;
            normal = normalize(vec3(slope.x, 1.0, slope.y));
        }
    }

    // Traffic grinds the tops of the tallest stones flat.
    if (height > wear.polish)
    {
        height = wear.polish;
        normal = vec3(0.0, 1.0, 0.0);
        stone.polished = 1.0;
    }

    stone.height = max(height, 0.0);
    stone.normal = normal;
    return stone;
}

#endif
