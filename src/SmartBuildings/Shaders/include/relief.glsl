#ifndef SMARTBUILDINGS_RELIEF_GLSL
#define SMARTBUILDINGS_RELIEF_GLSL

#include "building_noise.glsl"

// Shapes that relief is made of: where they are, and which way is away from them. What height
// and slope a shape gives the surface is up to the material that uses it.

// ---- A net of lines: what a surface cracks along ----
// The surface is divided into cells around scattered points; the lines are the borders between
// cells. Cells can be longer one way than the other, which makes most lines run that way.
struct NetLine
{
    float away;   // distance from the point to the nearest line of the net (m)
    vec2 toLine;  // unit vector from the point towards that line
    float side;   // +1 on one side of the line, -1 on the other
    uint seed;    // start of the line's own random numbers: the same whichever side it is seen from
};

const float NET_JITTER = 0.8;   // how far from the middle of its square a cell's point may lie, as a share of the square

// cellSize  size of a cell along and up (m)
NetLine netLineAt(vec2 p, vec2 cellSize, uint salt)
{
    vec2 q = p / cellSize;
    ivec2 cell = ivec2(floor(q));

    // The two cells nearest the point: its own, and the one it would cross into first.
    vec2 mine = vec2(0.0), next = vec2(0.0);
    uint mineSeed = 0u, nextSeed = 0u;
    float nearest = 1e9, second = 1e9;
    for (int i = 0; i < 9; i++)
    {
        ivec2 square = cell + ivec2(i % 3 - 1, i / 3 - 1);
        uint seed = cellSeed(square, salt);
        uint id = seed;
        vec2 site = vec2(square) + 0.5 + (vec2(nextRandom(seed), nextRandom(seed)) - 0.5) * NET_JITTER;
        vec2 d = q - site;
        float distance2 = dot(d, d);
        if (distance2 < nearest)
        {
            second = nearest; next = mine; nextSeed = mineSeed;
            nearest = distance2; mine = site; mineSeed = id;
        }
        else if (distance2 < second)
        {
            second = distance2; next = site; nextSeed = id;
        }
    }

    // The border between the two is a straight line; in metres its normal is (next - mine) / cellSize.
    vec2 between = next - mine;
    vec2 normal = between / cellSize;
    float reach = length(normal);

    NetLine line;
    line.away = dot(0.5 * (mine + next) - q, between) / reach;
    line.toLine = normal / reach;
    line.side = mineSeed < nextSeed ? 1.0 : -1.0;
    line.seed = pcgHash(min(mineSeed, nextSeed) ^ (max(mineSeed, nextSeed) * 0x9E3779B9u));
    return line;
}

// ---- Scattered spots: pits, specks, stones ----
// At most one spot to a square, wholly inside it, so only the point's own square need be looked at.
struct Spot
{
    float fromCentre;  // 0 at the middle of the spot, 1 at its rim; more than 1 outside, and 9 where there is no spot
    vec2 outward;      // unit vector from the spot's middle to the point
    uint seed;         // what is left of the spot's random numbers
};

// spacing   side of the squares (m)
// chance    share of the squares that have a spot
// smallest, largest  radius of a spot (m); small ones are much commoner than large
Spot spotAt(vec2 p, float spacing, float chance, float smallest, float largest, uint salt)
{
    ivec2 cell = ivec2(floor(p / spacing));
    uint seed = cellSeed(cell, salt);

    Spot spot;
    spot.fromCentre = 9.0;
    spot.outward = vec2(1.0, 0.0);
    spot.seed = seed;
    if (nextRandom(seed) >= chance)
    {
        return spot;
    }

    float size = nextRandom(seed);
    float radius = mix(smallest, largest, size * size * size);
    float margin = min(radius * 1.3 / spacing, 0.5);
    vec2 middle = (vec2(cell) + mix(vec2(margin), vec2(1.0 - margin), vec2(nextRandom(seed), nextRandom(seed)))) * spacing;

    // Not round: drawn out one way or another.
    vec2 from = p - middle;
    vec2 drawn = unitVector(nextRandom(seed) * TAU);
    float along = dot(from, drawn);
    from += drawn * along * (mix(0.35, 1.0, nextRandom(seed)) - 1.0);

    float away = length(from);
    spot.fromCentre = away / radius;
    spot.outward = from / max(away, 1e-7);
    spot.seed = seed;
    return spot;
}

#endif
