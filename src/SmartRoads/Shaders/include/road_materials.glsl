#ifndef SMARTROADS_ROAD_MATERIALS_GLSL
#define SMARTROADS_ROAD_MATERIALS_GLSL

#include "chips.glsl"
#include "road_noise.glsl"

// Every colour of the asphalt: the rock of the chips, and what they sit in.
// All colours are albedos (the share of light a matt surface sends back), not screen colours.

// ---- Rock: three kinds of chip, each with the colour of a freshly broken face and of one polished by tyres ----
const vec3 BASALT = vec3(0.181, 0.192, 0.208);
const vec3 BASALT_POLISHED = vec3(0.011, 0.012, 0.013);
const vec3 GREYSTONE = vec3(0.228, 0.232, 0.236);
const vec3 GREYSTONE_POLISHED = vec3(0.045, 0.047, 0.051);
const vec3 PALESTONE = vec3(0.403, 0.403, 0.396);
const vec3 PALESTONE_POLISHED = vec3(0.103, 0.104, 0.105);
const vec3 QUARTZ = vec3(0.336, 0.336, 0.323);
const float SHARE_GREY = 0.28;         // shares of the chips that are not basalt
const float SHARE_PALE = 0.05;
const float SHARE_QUARTZ = 0.003;
const float SPECKLE_BASALT = 0.60;     // how strongly each kind of rock is speckled by its crystals
const float SPECKLE_PALE = 0.70;
const float SPECKLE_QUARTZ = 0.15;
const float ROCK_DARKEST = 0.75;       // one chip to the next, the rock varies between this ...
const float ROCK_LIGHTEST = 1.20;      // ... and this times its usual colour
const float ROCK_CRYSTAL = 0.0008;     // size of the crystals that speckle a chip (m)
const float ROCK_BLOTCH = 0.0027;      // no face of a chip is one even colour: it varies at about this size (m) ...
const float ROCK_BLOTCHED = 0.36;      // ... by this much
const float BITUMEN_FILM = 0.70;       // new chips still wear a film of bitumen: this much of their colour shows

// ---- What the chips sit in ----
const vec3 BITUMEN = vec3(0.022);                    // new: black
const vec3 MASTIC = vec3(0.242, 0.232, 0.212);       // old: bitumen, sand and filler weathered to grey
const vec3 TAR = vec3(0.020);                        // bitumen that has come up over the chips
const vec3 CRACK = vec3(0.012);                      // down a crack
const vec3 DUST = vec3(0.286, 0.242, 0.185);         // the tan dust that settles in the hollows of an old road
const float SAND_SIZE = 0.0006;                      // the sand in the mastic: grains of this size (m)
const float GRIT_SIZE = 0.0014;                      // the grit it is packed with: grains about this size (m), side by side
const float GRIT_DARKEST = 0.55;                     // one grain to the next, grit varies between this ...
const float GRIT_LIGHTEST = 1.80;                    // ... and this times its usual colour
const float GRIT_JOINT = 0.00012;                    // half the width of the seam of bitumen between two grains (m)
const vec3 GRIT_GREY = vec3(0.212, 0.212, 0.205);    // most grit is the same rock as the chips
const vec3 GRIT_WHITE = vec3(0.436, 0.436, 0.415);   // some is quartz
const vec3 GRIT_TAN = vec3(0.403, 0.323, 0.215);     // some sandstone
const vec3 GRIT_RUST = vec3(0.282, 0.181, 0.114);    // and the odd piece ironstone or brick
const float SHARE_GRIT_WHITE = 0.06;                 // shares of the grit that are not grey
const float SHARE_GRIT_TAN = 0.13;
const float SHARE_GRIT_RUST = 0.008;
const float SPALL_SIZE = 0.0046;                     // spalls - small broken pieces of chip - lie among the grit: one to a square this size (m), mostly
const float SPALL_CHANCE = 0.85;
const float SPALL_DARK = 0.45;                       // share of the spalls that are dark basalt like the chips
const float PEBBLE_SIZE = 0.026;                     // pale pebbles a few millimetres across: at most one to a square this size (m)
const float PEBBLE_CHANCE = 0.75;

// ---- Dirt ----
const float MOTTLE_HAND = 0.035;       // how much lighter and darker the road is in patches the size of a hand
const float MOTTLE_COIN = 0.04;        // ... and of a coin
const float HAND = 0.075;              // those sizes (m)
const float COIN = 0.027;
const float DUST_DRIFT = 1.75;         // dust lies in drifts about this size (m) ...
const float DUST_DRIFT_BROKEN = 0.16;  // ... with edges broken up at this size (m)

// ---- Shine: how tight a highlight each surface makes (Blinn-Phong exponent) ----
const float SHINE_ROCK = 24.0;
const float SHINE_POLISHED = 60.0;
const float SHINE_MASTIC = 10.0;
const float SHINE_TAR = 70.0;

// ---- The light ----
// The sunlight the sky hands over is a little yellower at ground level than the camera's white
// balance assumes (the lawn's colours allow for the same). A road is as good as a grey card, so
// here it would show; every colour of the road and its kerbs is multiplied by this last of all.
const vec3 LIGHT_CORRECTION = vec3(0.975, 0.990, 1.020);

// How far a spot has gone from new to old in colour, 0 to 1: the bitumen greys and the chips
// polish well before the surface is worn flat.
float agedBy(float wear)
{
    return smoothstep(0.10, 0.70, wear);
}

// How much lighter or darker than usual the road is at a spot, from dirt: about 1.
float mottleAt(vec2 road, float footprint)
{
    return 1.0 + (variationAt(road, HAND, 4, 4.96, footprint) - 0.5) * 2.0 * MOTTLE_HAND
               + (variationAt(road, COIN, 3, 42.9, footprint) - 0.5) * 2.0 * MOTTLE_COIN;
}

// How much dust has drifted to a spot, 0 to 1, on a road old enough to hold any.
float dustAt(vec2 road, float footprint)
{
    float drifts = 0.4 * variationAt(road, DUST_DRIFT_BROKEN, 4, 4.96, footprint)
                 + 0.6 * variationAt(road, DUST_DRIFT, 5, 0.0, footprint)
                 + (variationAt(road, 0.014, 3, 42.9, footprint) - 0.5) * 0.12;
    return smoothstep(0.34, 0.74, drifts);
}

// What a chip is made of at one point of its surface.
// aged  0 = as broken at the quarry ... 1 = weathered and polished
vec3 rockAlbedo(Chip chip, vec2 road, float aged, float footprint)
{
    uint seed = pcgHash(chip.seed ^ 0x9e3779b9u);
    float kind = nextRandom(seed);
    float shade = mix(ROCK_DARKEST, ROCK_LIGHTEST, nextRandom(seed));

    vec3 broken = BASALT;
    vec3 polished = BASALT_POLISHED;
    float speckle = SPECKLE_BASALT;
    if (kind < SHARE_QUARTZ)
    {
        broken = polished = QUARTZ;
        speckle = SPECKLE_QUARTZ;
    }
    else if (kind < SHARE_QUARTZ + SHARE_PALE)
    {
        broken = PALESTONE;
        polished = PALESTONE_POLISHED;
        speckle = SPECKLE_PALE;
    }
    else if (kind < SHARE_QUARTZ + SHARE_PALE + SHARE_GREY)
    {
        broken = GREYSTONE;
        polished = GREYSTONE_POLISHED;
    }

    // Tyres polish what they touch, and the weather takes the bitumen film off the rest.
    vec3 rock = mix(broken * mix(BITUMEN_FILM, 1.0, aged), polished, max(chip.polished, aged)) * shade;
    rock *= 1.0 + (grainAt(road, ROCK_BLOTCH) - 0.5) * ROCK_BLOTCHED;

    // The crystals of the rock, while they are big enough to see.
    return rock * max(1.0 + speckAt(road, ROCK_CRYSTAL) * speckle * seenAt(footprint, ROCK_CRYSTAL), 0.25);
}

// The colour of one piece of grit: grey rock of any shade, or one of the odd kinds.
// 'dark' is the share of pieces that are dark basalt like the chips.
vec3 gritAlbedo(inout uint seed, float dark)
{
    float kind = nextRandom(seed);
    float shade = nextRandom(seed);
    if (kind < dark) return BASALT_POLISHED * mix(0.65, 2.7, shade);
    kind = (kind - dark) / (1.0 - dark);
    if (kind < SHARE_GRIT_WHITE) return GRIT_WHITE * mix(0.8, 1.2, shade);
    if (kind < SHARE_GRIT_WHITE + SHARE_GRIT_TAN) return GRIT_TAN * mix(0.8, 1.2, shade);
    if (kind < SHARE_GRIT_WHITE + SHARE_GRIT_TAN + SHARE_GRIT_RUST) return GRIT_RUST;
    return GRIT_GREY * mix(GRIT_DARKEST, GRIT_LIGHTEST, shade);
}

// The colour of a loose piece - a spall or a pebble - lying at a spot, or 'under' if none does.
// cellSize           the square each piece is dealt (m)
// chance             the odds that a square has one
// smallest, largest  its radius as a share of the square (less than half)
// pale               true for pebbles, which are all pale
vec3 looseOver(vec3 under, vec2 road, float cellSize, uint salt, float chance, float smallest, float largest, bool pale)
{
    // A piece reaches less than half a square from its middle, so only the four squares
    // nearest the point can hold one that covers it.
    ivec2 corner = ivec2(floor(road / cellSize - 0.5));
    for (int i = 0; i < 4; i++)
    {
        ivec2 square = corner + ivec2(i & 1, i >> 1);
        uint seed = cellSeed(square, salt);
        if (nextRandom(seed) > chance)
        {
            continue;
        }

        vec2 at = (vec2(square) + vec2(nextRandom(seed), nextRandom(seed))) * cellSize;
        float size = nextRandom(seed);
        float radius = cellSize * mix(smallest, largest, size * size);

        // A piece is neither round nor square, and longer one way than the other.
        vec2 axis = unitVector(nextRandom(seed) * TAU);
        vec2 away = road - at;
        vec2 local = vec2(dot(away, axis), dot(away, vec2(-axis.y, axis.x)) * mix(1.0, 1.7, nextRandom(seed)));
        if (0.5 * max(abs(local.x), abs(local.y)) + 0.5 * length(local) > radius)
        {
            continue;
        }

        return pale ? GRIT_WHITE * mix(0.8, 1.2, nextRandom(seed)) : gritAlbedo(seed, SPALL_DARK);
    }

    return under;
}

// What lies between the chips at a spot.
// aged  0 = new black bitumen ... 1 = old grey mastic
// dust  how much dust lies there, 0 to 1
vec3 matrixAlbedo(vec2 road, float aged, float dust, float footprint)
{
    float grain = speckAt(road + 0.13, SAND_SIZE) * 0.5;
    vec3 mastic = MASTIC * (1.0 + grain * seenAt(footprint, SAND_SIZE));

    // The grit the mastic is packed with: grains side by side, each its own shade, with a seam
    // of bitumen between them - while they are big enough to see.
    float gritSeen = seenAt(footprint, GRIT_SIZE);
    if (gritSeen > 0.0 && aged > 0.0)
    {
        ivec2 cell = ivec2(floor(road / GRIT_SIZE));
        float nearest = 1e9;
        float second = 1e9;
        uint mine = 0u;
        for (int i = 0; i < 9; i++)
        {
            ivec2 square = cell + ivec2(i % 3 - 1, i / 3 - 1);
            uint seed = cellSeed(square, 23u);
            vec2 at = (vec2(square) + vec2(nextRandom(seed), nextRandom(seed))) * GRIT_SIZE;
            float d = distance(road, at);
            if (d < nearest) { second = nearest; nearest = d; mine = seed; }
            else if (d < second) { second = d; }
        }

        vec3 grit = gritAlbedo(mine, 0.0);
        grit = mix(grit, MASTIC * 0.6, lineCover(0.5 * (second - nearest), GRIT_JOINT, footprint));

        // Bigger pieces lie among the grit: spalls, and pale pebbles.
        grit = looseOver(grit, road, SPALL_SIZE, 37u, SPALL_CHANCE, 0.16, 0.46, false);
        grit = looseOver(grit, road, PEBBLE_SIZE, 29u, PEBBLE_CHANCE, 0.05, 0.13, true);
        mastic = mix(mastic * 1.05, grit, gritSeen);
    }

    // Dust lies over all of it, thicker on some grains of sand than on others.
    vec3 between = mix(BITUMEN, mastic, aged);
    return mix(between, DUST * (1.0 + grain * 0.3), dust * saturate(0.75 + grain * 0.6));
}

#endif
