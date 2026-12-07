#ifndef SMARTGRASS_LAND_GLSL
#define SMARTGRASS_LAND_GLSL

#include "frame.glsl"
#include "common.glsl"

// The land the lawn grows on, when it is handed one (frame.land.x = 1): the shape of the ground
// and what covers it, as squares of samples one inside the other round the camera - each twice as
// coarse and twice as wide as the one inside it - side by side in two images. Sample i of a square
// is stored at place i mod its side (it wraps round as the camera moves). Read texel by texel, and
// worked out between samples here, so that every shader gets exactly the same ground.
// Without land the ground is the plane y = 0 and is covered as the lawn's settings say.

layout(set = 1, binding = 4) uniform sampler2D landHeights;   // x = the ground's height (m), y = how deep water stands on it (m)
layout(set = 1, binding = 5) uniform usampler2D landCovers;   // what covers the ground, packed (see Cover)

// What covers the ground at a spot.
struct Cover
{
    float living;       // share of the grass that is alive
    float cover;        // share of the ground with a plant on it
    float patchiness;   // how unevenly both are spread
    float thatch;       // dead grass lying on it
    float weeds;        // broad-leaved weeds
    float grassHeight;  // how long a full-grown blade is (m)
    float soil;         // what the bare ground is: 0 loam, 0.25 crust, 0.5 sand, 0.75 stone, 1 snow (materials.glsl)
    float litter;       // fallen leaves
    float tussocks;     // clumps of grass a hand or two across standing out of the rest
    float pebbles;      // small stones lying on the bare ground
    float cracks;       // how cracked the bare ground's crust is
};

// The longest grass that can be told (m). Mirrors LawnCover.TallestGrass.
const float TALLEST_GRASS = 0.4;

// Four whole numbers of a byte a number, in the order of the struct (Lawn/LawnLand.cs, LawnCover.Pack).
Cover unpackCover(uvec4 packed)
{
    vec4 a = unpackUnorm4x8(packed.x);
    vec4 b = unpackUnorm4x8(packed.y);
    vec4 c = unpackUnorm4x8(packed.z);
    return Cover(a.x, a.y, a.z, a.w, b.x, b.y * TALLEST_GRASS, b.z, b.w, c.x, c.y, c.z);
}

bool landShaped()
{
    return frame.land.x > 0.5;
}

// The lawn's own cover, the same everywhere: from its settings.
Cover settingsCover()
{
    return Cover(frame.lawn.x, frame.lawn.y, frame.lawn.z, frame.growth.y, frame.growth.z, frame.growth.x, 0.0, 0.0, 0.0, 0.0, 0.0);
}

// ---- Finding a spot in the squares ----

// Samples kept clear of a square's edge, and over how many more it gives way to the next coarser
// square: so that where one square ends the ground does not step.
const float LAND_EDGE = 2.0;
const float LAND_BLEND = 14.0;

// Where in the land a spot is: the finest square that holds it with room to spare, the spot in
// that square's samples, and how much of the answer is that square's rather than the next one's.
struct LandSpot
{
    int level;
    vec2 grid;   // in samples of that square's grid (sample i is at i times its spacing)
    float keep;    // 1 = all of it from this square; less, the rest from the next coarser one
};

LandSpot findLand(vec2 xz)
{
    int levels = int(frame.land.z);
    float side = frame.land.y;
    float finest = frame.landLevels[0].z;

    // A first guess from how far the spot is from the camera (the squares are round it).
    vec2 away = abs(xz - frame.cameraPosition.xz);
    float far = max(away.x, away.y);
    int level = int(clamp(floor(log2(max(far, 1e-3) / (finest * (0.5 * side - LAND_EDGE - LAND_BLEND)))), 0.0, float(levels - 1)));
    for (; level < levels; level++)
    {
        vec4 window = frame.landLevels[level];
        if (window.w < 0.5)
        {
            continue;
        }

        vec2 grid = xz / window.z;
        vec2 inSquare = grid - window.xy;
        float inside = min(min(inSquare.x, inSquare.y), min(side - 1.0 - inSquare.x, side - 1.0 - inSquare.y));
        if (inside >= LAND_EDGE || level == levels - 1)
        {
            float keep = level == levels - 1 ? 1.0 : smoothstep(LAND_EDGE, LAND_EDGE + LAND_BLEND, inside);
            return LandSpot(level, clamp(grid, window.xy, window.xy + side - 1.001), keep);
        }
    }

    return LandSpot(levels - 1, vec2(0.0), 1.0);
}

ivec2 landTexel(int level, ivec2 grid)
{
    int side = int(frame.land.y);
    return ivec2(level * side + (grid.x & (side - 1)), grid.y & (side - 1));
}

// The ground and the water on it, between the four samples round a spot of one square.
vec2 landOnLevel(int level, vec2 grid)
{
    vec2 below = floor(grid);
    vec2 f = grid - below;
    ivec2 i = ivec2(below);
    vec2 a = texelFetch(landHeights, landTexel(level, i), 0).xy;
    vec2 b = texelFetch(landHeights, landTexel(level, i + ivec2(1, 0)), 0).xy;
    vec2 c = texelFetch(landHeights, landTexel(level, i + ivec2(0, 1)), 0).xy;
    vec2 d = texelFetch(landHeights, landTexel(level, i + ivec2(1, 1)), 0).xy;
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

Cover coverOnLevel(int level, vec2 grid)
{
    vec2 below = floor(grid);
    vec2 f = grid - below;
    ivec2 i = ivec2(below);
    Cover a = unpackCover(texelFetch(landCovers, landTexel(level, i), 0));
    Cover b = unpackCover(texelFetch(landCovers, landTexel(level, i + ivec2(1, 0)), 0));
    Cover c = unpackCover(texelFetch(landCovers, landTexel(level, i + ivec2(0, 1)), 0));
    Cover d = unpackCover(texelFetch(landCovers, landTexel(level, i + ivec2(1, 1)), 0));
    float wa = (1.0 - f.x) * (1.0 - f.y), wb = f.x * (1.0 - f.y), wc = (1.0 - f.x) * f.y, wd = f.x * f.y;
    return Cover(
        a.living * wa + b.living * wb + c.living * wc + d.living * wd,
        a.cover * wa + b.cover * wb + c.cover * wc + d.cover * wd,
        a.patchiness * wa + b.patchiness * wb + c.patchiness * wc + d.patchiness * wd,
        a.thatch * wa + b.thatch * wb + c.thatch * wc + d.thatch * wd,
        a.weeds * wa + b.weeds * wb + c.weeds * wc + d.weeds * wd,
        a.grassHeight * wa + b.grassHeight * wb + c.grassHeight * wc + d.grassHeight * wd,
        a.soil * wa + b.soil * wb + c.soil * wc + d.soil * wd,
        a.litter * wa + b.litter * wb + c.litter * wc + d.litter * wd,
        a.tussocks * wa + b.tussocks * wb + c.tussocks * wc + d.tussocks * wd,
        a.pebbles * wa + b.pebbles * wb + c.pebbles * wc + d.pebbles * wd,
        a.cracks * wa + b.cracks * wb + c.cracks * wc + d.cracks * wd);
}

// The same spot of the next coarser square: its grid is every other sample of this one's.
vec2 coarser(LandSpot spot)
{
    vec4 window = frame.landLevels[spot.level + 1];
    float side = frame.land.y;
    return clamp(spot.grid * 0.5, window.xy, window.xy + side - 1.001);
}

// ---- What anyone may ask ----

// The ground's height at a spot (x), and how deep water stands on it (y), both in metres.
vec2 landAt(vec2 xz)
{
    if (!landShaped())
    {
        return vec2(0.0);
    }

    LandSpot spot = findLand(xz);
    vec2 here = landOnLevel(spot.level, spot.grid);
    if (spot.keep < 1.0)
    {
        here = mix(landOnLevel(spot.level + 1, coarser(spot)), here, spot.keep);
    }

    return here;
}

float groundHeight(vec2 xz)
{
    return landAt(xz).x;
}

// The distance between samples of the finest square that holds a spot (m): what is worth telling apart there.
float landSpacing(vec2 xz)
{
    return landShaped() ? frame.landLevels[findLand(xz).level].z : 0.05;
}

// Which way is up at a spot of the ground: across one sample each way, so that it turns smoothly
// from sample to sample instead of in facets.
vec3 groundNormal(vec2 xz)
{
    if (!landShaped())
    {
        return vec3(0.0, 1.0, 0.0);
    }

    float e = landSpacing(xz);
    float east = groundHeight(xz + vec2(e, 0.0)) - groundHeight(xz - vec2(e, 0.0));
    float south = groundHeight(xz + vec2(0.0, e)) - groundHeight(xz - vec2(0.0, e));
    return normalize(vec3(-east, 2.0 * e, -south));
}

// What covers the ground at a spot.
Cover coverAt(vec2 xz)
{
    if (!landShaped())
    {
        return settingsCover();
    }

    LandSpot spot = findLand(xz);
    Cover here = coverOnLevel(spot.level, spot.grid);
    if (spot.keep < 1.0)
    {
        Cover next = coverOnLevel(spot.level + 1, coarser(spot));
        float k = spot.keep;
        here = Cover(
            mix(next.living, here.living, k), mix(next.cover, here.cover, k), mix(next.patchiness, here.patchiness, k),
            mix(next.thatch, here.thatch, k), mix(next.weeds, here.weeds, k), mix(next.grassHeight, here.grassHeight, k),
            mix(next.soil, here.soil, k), mix(next.litter, here.litter, k),
            mix(next.tussocks, here.tussocks, k), mix(next.pebbles, here.pebbles, k), mix(next.cracks, here.cracks, k));
    }

    return here;
}

// ---- The ground under a tile of the lawn, taken as flat (the tile list hands it on) ----

struct GroundPlane
{
    vec2 corner;    // the tile's corner (m)
    float height;   // the ground's height there (m)
    vec2 slope;     // its rise for a metre along x and along z
};

float heightOn(GroundPlane plane, vec2 xz)
{
    return plane.height + dot(plane.slope, xz - plane.corner);
}

// A spot of the ground, on it.
vec3 onGround(GroundPlane plane, vec2 xz)
{
    return vec3(xz.x, heightOn(plane, xz), xz.y);
}

#endif
