#ifndef SMARTEARTH_EARTH_GRAINS_GLSL
#define SMARTEARTH_EARTH_GRAINS_GLSL

#include "earth_noise.glsl"

// Grains: what crumbly earth is made of to look at. Crumbs lie heaped on and against one another,
// each its own size and shape - so a layer of grains is a scatter of rounded lumps, one to each
// cell of a grid and big enough to overlap its neighbours: at any spot the surface is whichever
// lump is uppermost there, there are creases where two meet, and here and there a gap between
// them goes down to whatever the layer lies on. Each lump is lit on its own slope and stands in
// the shadow of those beside it. Earth is a few such layers of different sizes laid on one
// another: grit on crumbs on clods. Nothing is stored: a grain is worked out from the number of
// its cell.
//
// A grain is the cap of a ball sunk part of the way into what it lies on, squeezed one way - and
// then pulled out of shape, each differently, because nothing in earth is round: the ground the
// grains are worked out on is itself bent a little (GRAIN_BENT), which bends every one of them.

// How far from the middle of its cell a grain's middle may lie, as a share of the cell.
const float GRAIN_SCATTER = 0.86;

// How far the ground a layer's grains are worked out on is bent, as a share of a cell, and how
// many cells one bend is across: what makes a grain a lump and not a ball.
// (Twice over: broadly, and again more finely, which gives a grain its corners.)
const float GRAIN_BENT = 0.30;
const float GRAIN_BENDS = 0.80;
const float GRAIN_KINKED = 0.11;
const float GRAIN_KINKS = 0.27;

// How much of the way to the ball's widest the ground cuts it, and how high in the ball that is.
const float GRAIN_SUNK = 0.86;
const float GRAIN_FOOT = 0.374166;   // sqrt(1 - GRAIN_SUNK)

// The cell of no grain.
const ivec2 NO_CELL = ivec2(0x7fffffff);

// A layer of grains.
struct GrainLayer
{
    float size;      // side of a cell of its grid (m); grains are half to nine tenths of that in radius
    float share;     // how many of the cells hold a grain, 0 to 1 (a little over 1: every one, full size)
    float stands;    // how high a grain stands, as a share of its radius
    float uneven;    // how far grains lie above and below one another, as a share of the cell
    float girth;     // how big the grains are for their cells: 1 as said above, less for smaller ones further apart
    float bent;      // 1 to pull the grains out of shape, 0 to leave them where and as their cells say: for a
                     // layer whose grains are also drawn as lumps of their own (earth_lumps.vert), which must know where they lie
    uint salt;       // keeps one layer's grains from lying where another's do
};

// One grain of a layer, in units of the layer's cells.
struct Grain
{
    vec2 site;       // where its middle lies
    vec2 along;      // unit vector along one side of it
    vec2 radii;      // half its size along that and across it
    float ball;      // half the height of the ball it is the cap of; 0 if the cell has no grain
    float lift;      // how high it lies
    float seed;      // a random number of its own, 0 to 1
};

// The grain of one cell of a layer.
Grain grainIn(ivec2 cell, GrainLayer layer)
{
    uint state = cellSeed(cell, layer.salt);
    float chance = nextRandom(state);
    Grain grain;
    grain.site = vec2(cell) + 0.5 + (vec2(nextRandom(state), nextRandom(state)) - 0.5) * GRAIN_SCATTER;
    float turn = nextRandom(state) * TAU;
    grain.along = vec2(cos(turn), sin(turn));
    float big = nextRandom(state);
    float radius = mix(0.50, 0.90, big * big) * layer.girth;   // more small ones than big
    float stretch = mix(0.85, 1.17, nextRandom(state));
    grain.radii = radius * vec2(stretch, 1.0 / stretch);
    grain.seed = nextRandom(state);

    // As fewer cells hold a grain, grains do not vanish at a stroke: each sinks away.
    float there = smoothstep(chance, chance + 0.15, layer.share);
    grain.ball = layer.stands * radius * mix(0.75, 1.15, fract(grain.seed * 5.3)) * there / (1.0 - GRAIN_FOOT);
    grain.lift = layer.uneven * (fract(grain.seed * 9.7) - 0.5) * there;
    return grain;
}

// The number a cell of a layer drew, 0 to 1: the cell holds a grain where the layer's share is
// more than this. Asked on its own it says cheaply that a cell holds none, whatever the ground is like.
float grainChance(ivec2 cell, GrainLayer layer)
{
    uint state = cellSeed(cell, layer.salt);
    return nextRandom(state);
}

// How near the ray from a point to the sun passes the middle of the ball a grain is the cap of:
// 0 through the middle, 1 grazing it, more than 1 clear of it; and very far if the grain is not
// on the sun's side. (p and above in cells; toSun the same way round as p.)
float sunClears(Grain grain, vec2 p, float above, vec3 toSun)
{
    vec2 across = vec2(-grain.along.y, grain.along.x);
    vec3 axes = vec3(grain.radii.x, grain.ball, grain.radii.y) * vec3(1.0 / sqrt(GRAIN_SUNK), 1.0, 1.0 / sqrt(GRAIN_SUNK));
    vec2 from = p - grain.site;
    vec3 q = vec3(dot(from, grain.along), above - grain.lift + grain.ball * GRAIN_FOOT, dot(from, across)) / axes;
    vec3 s = vec3(dot(toSun.xz, grain.along), toSun.y, dot(toSun.xz, across)) / axes;
    float along = -dot(q, s) / dot(s, s);
    return along > 0.0 ? length(q + along * s) : 1e9;
}

// What a layer of grains is like at a spot.
struct Grains
{
    float height;    // of the surface above the ground the layer lies on (m); below it in a gap
    vec2 slope;      // how steeply it rises: metres up per metre along x and along z
    float sun;       // share of the sun's light that gets past the grains beside this one: 1 in the open
    float open;      // share of the sky the spot sees: least in the creases and gaps between grains
    float seed;      // the grain's own random number, 0 to 1
    float stands;    // 1 on a grain, 0 in a gap between grains
};

// toSun  unit vector towards the sun; anything pointing down for no shadows
Grains grainsAt(vec2 xz, GrainLayer layer, vec3 toSun)
{
    // The spot on the bent ground, and how the bending stretches things there (the rows of 'bent':
    // what a step along x, and along z, on the true ground comes to on the bent one).
    vec2 p = xz / layer.size;
    mat2 bent = mat2(1.0);
    if (layer.bent > 0.0)
    {
        vec3 bendX = smoothNoiseSloped(p / GRAIN_BENDS, layer.salt + 101u);
        vec3 bendZ = smoothNoiseSloped(p / GRAIN_BENDS + 31.7, layer.salt + 102u);
        vec3 kinkX = smoothNoiseSloped(p / GRAIN_KINKS + 11.3, layer.salt + 103u);
        vec3 kinkZ = smoothNoiseSloped(p / GRAIN_KINKS + 57.9, layer.salt + 104u);
        float bending = GRAIN_BENT / GRAIN_BENDS, kinking = GRAIN_KINKED / GRAIN_KINKS;
        bent = mat2(
            1.0 + bending * bendX.y + kinking * kinkX.y, bending * bendZ.y + kinking * kinkZ.y,
            bending * bendX.z + kinking * kinkX.z, 1.0 + bending * bendZ.z + kinking * kinkZ.z);
        p += GRAIN_BENT * (vec2(bendX.x, bendZ.x) - 0.5) + GRAIN_KINKED * (vec2(kinkX.x, kinkZ.x) - 0.5);
    }

    vec3 sunBent = vec3(bent * toSun.xz, toSun.y).xzy;
    ivec2 home = ivec2(floor(p));

    // The nine grains that can be here; the one that is uppermost is the one this is.
    Grain around[9];
    int own = -1;
    float above = -0.5 * layer.uneven;   // the bottom of a gap between grains
    float next = above;                  // the surface of whichever grain lies under the uppermost
    float beside = 1e9;                  // how far the spot is outside the nearest grain it is not on, in that grain's radii
    vec2 slope = vec2(0.0);
    float seed = 0.5, rise = 0.0;
    for (int k = 0; k < 9; k++)
    {
        Grain grain = grainIn(home + ivec2(k % 3 - 1, k / 3 - 1), layer);
        around[k] = grain;
        if (grain.ball <= 0.0)
        {
            continue;
        }

        vec2 across = vec2(-grain.along.y, grain.along.x);
        vec2 from = p - grain.site;
        vec2 local = vec2(dot(from, grain.along), dot(from, across)) / grain.radii;
        float out2 = dot(local, local);
        if (out2 >= 1.0)
        {
            beside = min(beside, sqrt(out2) - 1.0);
            continue;
        }

        // (Flatter on top and steeper at the sides than a ball: a lump broken off something, not a marble.)
        float root = sqrt(1.0 - GRAIN_SUNK * out2 * out2);
        float height = grain.lift + grain.ball * (root - GRAIN_FOOT);
        next = max(next, min(height, above));
        if (height > above)
        {
            vec2 steep = -grain.ball * GRAIN_SUNK * 2.0 * out2 * local / (root * grain.radii);
            above = height;
            slope = grain.along * steep.x + across * steep.y;
            seed = grain.seed;
            rise = (root - GRAIN_FOOT) / (1.0 - GRAIN_FOOT);
            own = k;
        }
    }

    Grains grains;
    grains.height = above * layer.size;
    grains.slope = slope * bent;   // (the slope on the bent ground, taken back to the true one)
    grains.seed = seed;
    grains.stands = own < 0 ? 0.0 : 1.0;

    // The sky: least in the corner where a grain meets what it lies on - seen from the grain and
    // from the ground beside it - and in the crease where two grains meet.
    float corner = own < 0 ? smoothstep(0.0, 0.45, beside) : smoothstep(0.0, 0.5, rise);
    float crease = smoothstep(0.0, 0.16 * layer.stands, above - next);
    grains.open = mix(0.32, 1.0, corner) * mix(0.50, 1.0, own < 0 ? 1.0 : crease);

    // The shadows of the grains on the sun's side, each the ball it is the cap of.
    grains.sun = 1.0;
    if (toSun.y > 0.02)
    {
        for (int k = 0; k < 9; k++)
        {
            if (k != own && around[k].ball > 0.0)
            {
                grains.sun = min(grains.sun, smoothstep(0.88, 1.04, sunClears(around[k], p, above, sunBent)));
            }
        }
    }

    return grains;
}

// Share of the sun's light that gets past the grains of a layer that is not bent to a point so
// high above the ground the layer lies on (m) - a point on a lump that is drawn on its own, say.
// own  the cell of the grain the point belongs to, which is left out
float sunPastGrainsTo(vec3 point, GrainLayer layer, vec3 toSun, ivec2 own)
{
    if (toSun.y <= 0.02)
    {
        return 1.0;
    }

    vec2 p = point.xz / layer.size;
    ivec2 home = ivec2(floor(p));
    float lit = 1.0;
    for (int k = 0; k < 9; k++)
    {
        ivec2 cell = home + ivec2(k % 3 - 1, k / 3 - 1);
        if (cell == own)
        {
            continue;
        }

        Grain grain = grainIn(cell, layer);
        if (grain.ball > 0.0)
        {
            lit = min(lit, smoothstep(0.88, 1.04, sunClears(grain, p, point.y / layer.size, toSun)));
        }
    }

    return lit;
}

// Roughness with no shape to it: what the finest crumbs and the grit they are made of come to,
// lying packed. Too small and too many to be grains of their own with edges - a surface that
// goes up and down at random, of three sizes laid on one another.
struct Rough
{
    vec2 slope;      // how steeply it rises: metres up per metre along x and along z
    float high;      // how high the spot is in it: 0 in the lowest places, 1 on the highest
};

// size       about how far across its coarsest ups and downs are (m)
// steepness  how steep it gets
// footprint  metres of ground one pixel covers: what is too small to show is left out
Rough roughAt(vec2 xz, float size, float steepness, float footprint, uint salt)
{
    Rough rough = Rough(vec2(0.0), 0.5);
    float amplitude = 1.0, high = 0.0;
    for (int layer = 0; layer < 3; layer++)
    {
        float seen = seenAt(footprint, 0.5 * size);
        if (seen <= 0.0)
        {
            break;
        }

        // (Each size on a grid turned from the last, so that the grids never show.)
        float turn = 0.6 + 1.1 * float(layer);
        mat2 turned = mat2(cos(turn), sin(turn), -sin(turn), cos(turn));
        vec3 noise = roughNoise(turned * xz / size + 17.3 * float(layer), salt + uint(layer));
        rough.slope += (noise.yz * turned) * (steepness * amplitude * seen);
        high += noise.x * amplitude * seen;
        amplitude *= 0.8;
        size *= 0.45;
    }

    rough.high = saturate(0.5 + 0.55 * high);
    return rough;
}

// How much sun gets past a layer of grains on the whole, and how much sky its surface sees, for
// when the grains are too small in the picture to be told apart.
float sunPastGrains(GrainLayer layer, vec3 toSun)
{
    float low = sqrt(max(1.0 - toSun.y * toSun.y, 0.0)) / max(toSun.y, 0.08);   // how long shadows are for what casts them
    return 1.0 - min(0.9 * min(layer.share, 1.0) * layer.stands * low, 0.55);
}

float skyPastGrains(GrainLayer layer)
{
    return 1.0 - 0.2 * min(layer.share, 1.0);
}

#endif
