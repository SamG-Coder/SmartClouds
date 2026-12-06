#ifndef SMARTROADS_ASPHALT_GLSL
#define SMARTROADS_ASPHALT_GLSL

#include "road_light.glsl"
#include "stones.glsl"
#include "surface.glsl"

// The road's surface: what every point of it is made of, and how it takes the light.
//
// A new road is clean chips of rock standing in black bitumen. Years of traffic change all of
// it: tyres grind the tops of the chips flat and polish them dark; the bitumen weathers to grey
// and, with the sand and grit that was in it or has washed into it, fills the gaps to the brim,
// burying the edges of the chips; pale dust settles in whatever hollows are left. One number,
// the wear (0 to 1), takes a spot from the one to the other.
//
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
const float ROCK_DARKEST = 0.75;       // one chip to the next, the rock varies between this ...
const float ROCK_LIGHTEST = 1.20;      // ... and this times its usual colour
const float ROCK_GRAIN = 0.0008;       // size of the crystals that speckle a chip (m)
const float DUST_ON_CHIPS = 0.35;      // how much of the dust that lies between the chips also lies on them
const float BITUMEN_FILM = 0.70;       // new chips still wear a film of bitumen: this much of their colour shows

// ---- What the chips sit in ----
const vec3 BITUMEN = vec3(0.022);                    // new: black
const vec3 MASTIC = vec3(0.242, 0.232, 0.212);       // old: bitumen, sand and filler weathered to grey
const vec3 TAR = vec3(0.020);                        // bitumen that has come up over the chips
const vec3 DUST = vec3(0.286, 0.242, 0.185);         // the tan dust that settles in the hollows of an old road
const float SAND_SIZE = 0.0006;                      // the sand in the mastic: grains of this size (m)
const float GRIT_SIZE = 0.0014;                      // the grit it is packed with: grains about this size (m), side by side
const float GRIT_DARKEST = 0.55;                     // one grain to the next, grit varies between this ...
const float GRIT_LIGHTEST = 1.80;                    // ... and this times its usual colour
const float GRIT_JOINT = 0.00012;                    // half the width of the seam of bitumen between two grains (m)
const float CHIPPINGS_SIZE = 0.0046;                 // the coarse grit: small chips, one to a square this size (m) if there is one
const float CHIPPINGS_CHANCE = 0.85;
const vec3 GRIT_GREY = vec3(0.212, 0.212, 0.205);    // most grit is the same rock as the chips
const vec3 GRIT_WHITE = vec3(0.436, 0.436, 0.415);   // some is quartz
const vec3 GRIT_TAN = vec3(0.403, 0.323, 0.215);     // some sandstone
const vec3 GRIT_RUST = vec3(0.282, 0.181, 0.114);    // and the odd piece ironstone or brick
const float PEBBLE_SIZE = 0.026;                     // pale pebbles a few millimetres across: at most one to a square this size (m)
const float PEBBLE_CHANCE = 0.75;

// ---- Dirt ----
const float MOTTLE_HAND = 0.035;        // how much lighter and darker the road is in patches the size of a hand
const float MOTTLE_COIN = 0.04;        // ... and of a coin

// ---- Paint ----
const vec3 PAINT_NEW = vec3(0.620, 0.620, 0.600);    // road-marking white as it was laid
const vec3 PAINT_OLD = vec3(0.340, 0.338, 0.330);    // ... and grey with years of tyres and dirt
const vec3 CRACK = vec3(0.012);                      // down a crack
const float PAINT_IN_HOLLOWS = 0.70;                 // paint lying between the chips is this much duller

// ---- Shine: how tight a highlight each surface makes (Blinn-Phong exponent) ----
const float SHINE_ROCK = 24.0;
const float SHINE_POLISHED = 60.0;
const float SHINE_MASTIC = 10.0;
const float SHINE_TAR = 70.0;
const float REFLECTANCE = 0.04;        // share of light mirrored at head-on incidence, for all of them
const float SKY_MIRRORED_ROUGH = 0.75; // a rough surface mirrors the sky too, in all directions at once: this much of what a smooth one does

// ---- Shape: heights as shares of the tallest chip's ----
const float POLISH_NEW = 1.05;         // traffic grinds away what stands above this: nothing, on a new road
const float POLISH_OLD = 0.88;         // ... the top eighth, on an old one
const float BINDER_NEW = 0.32;         // the bitumen between the chips comes up to here on a new road
const float BINDER_OLD = 0.80;         // ... and, with what has filled the gaps since, to here on an old one
const float FINES_FILL = 0.30;         // where fines have packed a gap full, it is filled this much of the rest of the way to the polish height
const float TAR_OVER = 1.10;           // bled bitumen stands this far above the polish height: over the chips
const float GAP_OPENING = 0.36;        // width of sky a point between chips looks up at, as a share of STONE_SIZE
const float ROUGH_SIZE = 0.0013;       // everything is rough at the size of a coarse grain of sand (m) ...
const float ROUGH_SLOPE = 0.55;        // ... with slopes up to about this (rise over run) between the chips,
const float ROUGH_ON_CHIPS = 0.45;     // and this share of that on the faces of the chips
const float SKY_LEAN = 0.6;            // the sky is brightest towards the sun even through cloud: how far its light leans that way
const float BURIED_OLD = 3.2;          // on an old road the gaps between the visible parts of the chips are this many times wider
const float RAGGED = 0.0009;           // how far the outline of a worn chip wanders in and out (m)
const float RAGGED_SIZE = 0.20;        // the noise texture laid at this size (m) gives that wandering its grain
const float CROWDED = 0.0035;          // chips are not dealt evenly: the squares they are dealt to are pulled about by up to this much (m)

// ---- Distance ----
// Chips are drawn while a pixel is smaller than a chip; beyond that the road is the average of
// what they would have looked like (see asphaltFromAfar).
const float STONES_FADE_START = 0.40;  // pixel size, in chips, at which the chips start to blur into the average
const float STONES_FADE_END = 1.20;    // ... and at which they are gone
const float SHADOW_STEPS = 4.0;        // steps taken towards the sun to see whether a neighbouring chip is in the way

// The levels that shape the surface at a spot (m above the bed the chips lie on).
struct RoadLevels
{
    float polish;  // traffic has ground away everything above this
    float binder;  // bitumen, and what has joined it, fills everything below this
};

RoadLevels roadLevels(vec2 road, RoadState state)
{
    RoadLevels levels;
    levels.polish = tallestStone() * mix(POLISH_NEW, POLISH_OLD, state.wear);
    levels.binder = tallestStone() * mix(BINDER_NEW, BINDER_OLD, state.wear);

    // On a worn road fines pack some of the gaps full and leave others open.
    float packed = smoothstep(0.35, 0.70, fineAt(road, 1.1)) * state.wear;
    levels.binder = mix(levels.binder, levels.polish, FINES_FILL * packed);

    levels.binder = mix(levels.binder, levels.polish * TAR_OVER, state.tar);
    return levels;
}

// What the road's state at a spot has done to the stones there.
StoneWear stoneWear(vec2 road, RoadState state, RoadLevels levels)
{
    float aged = smoothstep(0.10, 0.70, state.wear);
    StoneWear wear;
    wear.polish = levels.polish;
    // ... and unevenly: here the chips still touch, there they stand apart in a pool of mastic.
    wear.buried = mix(1.0, BURIED_OLD * mix(0.30, 1.55, smoothstep(0.30, 0.70, fineAt(road, 2.2))), aged);
    wear.sharp = 1.0 - 0.8 * aged;
    wear.ragged = (roadNoiseAt(road, RAGGED_SIZE).a - 0.5) * 2.0 * RAGGED * aged;
    return wear;
}

// Fine grain, -1 to 1: irregular specks about 'size' metres across.
float speckAt(vec2 road, float size)
{
    return (roadNoiseAt(road, size * 64.0).a + roadNoiseAt(road.yx + 0.31, size * 23.0).g - 1.0) * 2.2;
}

// How far a spot has gone from new to old in colour: the bitumen greys and the chips polish
// well before the surface is worn flat.
float agedBy(float wear)
{
    return smoothstep(0.10, 0.70, wear);
}

// How much lighter or darker than usual the road is at a spot, from dirt: about 1.
float roadMottle(vec2 road)
{
    return 1.0 + (mediumAt(road, 1.2) - 0.5) * 2.0 * MOTTLE_HAND + (fineAt(road, 1.7) - 0.5) * 2.0 * MOTTLE_COIN;
}

// How much dust lies at a spot, 0 to 1: in drifts a hand to a pace across, on old roads.
float dustAt(vec2 road, float wear)
{
    float drifts = 0.4 * mediumAt(road, 2.6) + 0.6 * broadAt(road, 7.0) + (fineAt(road, 0.9) - 0.5) * 0.12;
    return smoothstep(0.34, 0.74, drifts) * agedBy(wear);
}

// The colour of the paint of the lines, as worn as they are.
vec3 paintAlbedo()
{
    return mix(PAINT_NEW, PAINT_OLD, smoothstep(0.0, 0.7, frame.marking.x));
}

// What a chip is made of at one point of its surface.
vec3 rockAlbedo(Stone stone, vec2 road, float wear, float footprint)
{
    uint state = pcgHash(stone.seed ^ 0x9e3779b9u);
    float kind = nextRandom(state);
    float shade = mix(ROCK_DARKEST, ROCK_LIGHTEST, nextRandom(state));

    vec3 broken = BASALT;
    vec3 polished = BASALT_POLISHED;
    float speckle = 0.60;
    if (kind < SHARE_QUARTZ)
    {
        broken = polished = QUARTZ;
        speckle = 0.15;
    }
    else if (kind < SHARE_QUARTZ + SHARE_PALE)
    {
        broken = PALESTONE;
        polished = PALESTONE_POLISHED;
        speckle = 0.70;
    }
    else if (kind < SHARE_QUARTZ + SHARE_PALE + SHARE_GREY)
    {
        broken = GREYSTONE;
        polished = GREYSTONE_POLISHED;
        speckle = 0.60;
    }

    // Tyres polish what they touch, and the weather takes the bitumen film off the rest.
    vec3 rock = mix(broken * mix(BITUMEN_FILM, 1.0, agedBy(wear)), polished, max(stone.polished, agedBy(wear))) * shade;

    // No face of a chip is one even colour.
    rock *= 0.82 + 0.36 * roadNoiseAt(road, 0.17).a;

    // The crystals of the rock, while they are big enough to see.
    float seen = 1.0 - smoothstep(0.3, 1.0, footprint / ROCK_GRAIN);
    return rock * max(1.0 + speckAt(road, ROCK_GRAIN) * speckle * seen, 0.25);
}

// The colour of a piece of grit or a pebble lying at a spot, or of what it lies in if there is none.
// 'cellSize' is the square each piece is dealt, 'chance' the odds that a square has one,
// 'smallest' and 'largest' its radius as a share of the square.
vec3 gritOver(vec3 under, vec2 road, float cellSize, uint salt, float chance, float smallest, float largest, bool pale)
{
    ivec2 cell = ivec2(floor(road / cellSize));
    for (int i = 0; i < 9; i++)
    {
        uint state = cellSeed(cell + ivec2(i % 3 - 1, i / 3 - 1), salt);
        if (nextRandom(state) > chance)
        {
            continue;
        }

        vec2 at = (vec2(cell + ivec2(i % 3 - 1, i / 3 - 1)) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
        float size = nextRandom(state);
        float radius = cellSize * mix(smallest, largest, size * size);

        // A piece is neither round nor square, and longer one way than the other.
        vec2 axis = unitVector(nextRandom(state) * TAU);
        vec2 away = road - at;
        vec2 local = vec2(dot(away, axis), dot(away, vec2(-axis.y, axis.x)) * mix(1.0, 1.7, nextRandom(state)));
        if (0.5 * max(abs(local.x), abs(local.y)) + 0.5 * length(local) > radius)
        {
            continue;
        }

        float kind = nextRandom(state);
        float shade = mix(0.40, 1.70, nextRandom(state));
        if (pale) return GRIT_WHITE * mix(0.8, 1.2, shade - 0.4);
        if (kind > 0.55) return BASALT_POLISHED * 1.6 * shade;
        if (kind < 0.07) return GRIT_WHITE * mix(0.8, 1.2, shade - 0.4);
        if (kind < 0.22) return GRIT_TAN * mix(0.8, 1.2, shade - 0.45);
        if (kind < 0.228) return GRIT_RUST;
        return GRIT_GREY * shade;
    }

    return under;
}

// What lies between the chips at a spot.
// aged  0 = new black bitumen ... 1 = old grey mastic
// dust  how much dust lies there, 0 to 1
vec3 matrixAlbedo(vec2 road, float aged, float dust, float footprint)
{
    float sandSeen = 1.0 - smoothstep(0.3, 1.0, footprint / SAND_SIZE);
    float grain = speckAt(road + 0.13, SAND_SIZE) * 0.5;
    vec3 mastic = MASTIC * (1.0 + grain * 1.00 * sandSeen);

    // The grit the mastic is packed with: grains side by side, each its own shade, with a seam
    // of bitumen between them - while they are big enough to see.
    float gritSeen = 1.0 - smoothstep(0.3, 1.0, footprint / GRIT_SIZE);
    if (gritSeen > 0.0)
    {
        ivec2 cell = ivec2(floor(road / GRIT_SIZE));
        float nearest = 1e9;
        float second = 1e9;
        uint seed = 0u;
        for (int i = 0; i < 9; i++)
        {
            ivec2 square = cell + ivec2(i % 3 - 1, i / 3 - 1);
            uint state = cellSeed(square, 23u);
            vec2 at = (vec2(square) + vec2(nextRandom(state), nextRandom(state))) * GRIT_SIZE;
            float d = distance(road, at);
            if (d < nearest) { second = nearest; nearest = d; seed = state; }
            else if (d < second) { second = d; }
        }

        float kind = nextRandom(seed);
        vec3 grit = GRIT_GREY * mix(GRIT_DARKEST, GRIT_LIGHTEST, nextRandom(seed));
        if (kind < 0.05) grit = GRIT_WHITE;
        else if (kind < 0.17) grit = GRIT_TAN * mix(0.8, 1.2, nextRandom(seed));
        else if (kind < 0.178) grit = GRIT_RUST;

        float inSeam = 1.0 - smoothstep(GRIT_JOINT, GRIT_JOINT * 2.5 + footprint, 0.5 * (second - nearest));
        grit = mix(grit, MASTIC * 0.6, inSeam);

        // Bigger pieces lie among the grit: small chips, and pale pebbles.
        grit = gritOver(grit, road, CHIPPINGS_SIZE, 37u, CHIPPINGS_CHANCE, 0.16, 0.46, false);
        grit = gritOver(grit, road, PEBBLE_SIZE, 29u, PEBBLE_CHANCE, 0.05, 0.13, true);
        mastic = mix(mastic * 1.05, grit, gritSeen);
    }

    vec3 between = mix(BITUMEN, mastic, aged);

    // Dust lies over all of it, thickest in the seams.
    return mix(between, DUST * (1.0 + grain * 0.3), dust * saturate(0.75 + grain * 0.6));
}

// Share of the sky a point 'depth' metres below the tops of the chips around it can see.
float skySeenFrom(float depth)
{
    float opening = GAP_OPENING * STONE_SIZE;
    return opening / sqrt(opening * opening + 4.0 * depth * depth);
}

// ---- The light ----
// The sunlight the sky hands over is a little yellower at ground level than the camera's white
// balance assumes (the lawn's colours allow for the same). A road is as good as a grey card, so
// here it shows; every colour of the road is corrected by this.
const vec3 LIGHT_CORRECTION = vec3(0.975, 0.990, 1.020);

// ---- From afar: measured from the chips themselves (tools: render close and from high up, compare) ----
// Past the distance at which chips can be drawn, the road is still not smooth: chips a pixel or
// less across show as grain. How strong that grain is at each size was measured on photographs
// (the contrast figures of tools/compare_road.py), as a share of the average brightness.
const float GRAIN_AT_CHIP = 0.115;     // grain when a pixel is the size of a chip ...
const float GRAIN_HALVES = 2.0;        // ... and it halves every time a pixel covers this many times more
const float GRAIN_GONE = 40.0;         // pixels this many chips across show none
const float FAR_ALBEDO = 1.0;          // the average colour, relative to what the ingredients add up to
const float FAR_POLISHED = 0.25;       // share of an old road's surface that is polished chip, and glints

// The road too far away to make out its chips: the average colour they have, lit the way they
// are on average, with the sheen their polished tops make together. The numbers here are
// measured from the chips themselves, so that no seam shows where one takes over from the other.
vec3 asphaltFromAfar(vec2 road, RoadState state, vec3 view, vec3 sun, RoadLight light, float footprint)
{
    float aged = agedBy(state.wear);
    vec3 broken = mix(mix(BASALT, GREYSTONE, SHARE_GREY), PALESTONE, SHARE_PALE) * mix(BITUMEN_FILM, 1.0, aged);
    vec3 polished = mix(mix(BASALT_POLISHED, GREYSTONE_POLISHED, SHARE_GREY), PALESTONE_POLISHED, SHARE_PALE);
    vec3 rock = mix(broken, polished, aged);
    vec3 between = mix(mix(BITUMEN, MASTIC, aged), DUST, dustAt(road, state.wear) * 0.75);

    float stoneShare = mix(0.80, 0.45, aged);
    vec3 albedo = mix(between, rock, stoneShare) * roadMottle(road) * FAR_ALBEDO * LIGHT_CORRECTION;

    // Grain about two pixels across. It is taken at whole doublings of size and blended from one
    // to the next, so that it stays where it is on the road as the camera moves.
    float chips = max(footprint / STONE_SIZE, 1.0);
    float octave = log2(max(footprint * 2.0 / STONE_SIZE, 1.0));
    float coarser = fract(octave);
    float grainSize = STONE_SIZE * exp2(floor(octave));
    float grain = mix(gradientNoise(road / grainSize), gradientNoise(road / (grainSize * 2.0) + 31.7), coarser)
                + 0.6 * mix(gradientNoise(road / grainSize * 2.3 + 11.1), gradientNoise(road / grainSize * 1.15 + 5.3), coarser);
    albedo *= 1.0 + grain * 1.7 * GRAIN_AT_CHIP * pow(0.5, log2(chips) / log2(GRAIN_HALVES)) * (1.0 - smoothstep(GRAIN_GONE * 0.5, GRAIN_GONE, chips));
    albedo = mix(albedo, paintAlbedo() * 0.88, lineAt(road) * paintLeftAt(road));
    albedo = mix(albedo, TAR * 2.5, state.tar);

    float sunShare = mix(0.80, 0.97, state.wear);
    float skyShare = mix(0.72, 0.90, state.wear);
    vec3 colour = albedo * (light.sun * max(sun.y, 0.0) * sunShare + light.sky * skyShare);

    // The sheen: a broad one from every rough surface, a tighter one from the polished tops.
    float glinting = FAR_POLISHED * aged * (1.0 - state.tar);
    float towardsCamera = max(view.y, 0.0);
    float halfwayUp = max(normalize(sun + view).y, 0.0);
    float broad = (SHINE_MASTIC + 2.0) / 8.0 * pow(halfwayUp, SHINE_MASTIC);
    float tight = (SHINE_POLISHED + 2.0) / 8.0 * pow(halfwayUp, SHINE_POLISHED);
    float mirrored = REFLECTANCE + (1.0 - REFLECTANCE) * pow(1.0 - towardsCamera, 5.0);
    colour += light.sun * REFLECTANCE * mix(broad, tight, glinting) / max(towardsCamera, 0.25)
            + light.sky * mirrored * mix(SKY_MIRRORED_ROUGH, 1.0, glinting * smoothstep(8.0, 200.0, SHINE_POLISHED)) * skyShare;
    return colour;
}

// The light the road sends towards the camera from one point.
// road      the point, in road coordinates (m)
// view, sun unit vectors towards the camera and the sun, in the road's frame (x across, y up, z along)
// footprint metres of road that one pixel covers there
vec3 asphaltRadiance(vec2 road, vec3 view, vec3 sun, RoadLight light, float footprint)
{
    RoadState state = roadStateAt(road);
    vec3 afar = asphaltFromAfar(road, state, view, sun, light, footprint);

    float detail = 1.0 - smoothstep(STONES_FADE_START, STONES_FADE_END, footprint / STONE_SIZE);
    if (detail <= 0.0)
    {
        return afar;
    }

    RoadLevels levels = roadLevels(road, state);
    // Chips lie closer here and further apart there, bigger here and smaller there.
    vec2 crowding = (vec2(fineAt(road, 0.9), fineAt(road + 7.37, 0.9)) - 0.5) * 2.0 * CROWDED;

    StoneWear stoneState = stoneWear(road, state, levels);
    Stone stone = stoneAt(road + crowding, stoneState);
    bool onStone = stone.height > levels.binder && state.crack < 0.5;
    float height = max(stone.height, levels.binder);
    vec3 normal = onStone ? stone.normal : vec3(0.0, 1.0, 0.0);

    // What it is made of here.
    vec3 albedo;
    float shine;
    float painted;
    if (onStone)
    {
        albedo = rockAlbedo(stone, road, state.wear, footprint);

        // Some of the dust lies on the chips too, in the pits of their faces.
        float lying = dustAt(road, state.wear) * DUST_ON_CHIPS * smoothstep(0.35, 0.75, roadNoiseAt(road, 0.11).a);
        albedo = mix(albedo, DUST, lying);
        shine = mix(SHINE_ROCK, SHINE_POLISHED, stone.polished);

        // Paint lies on the chips it was sprayed over: whole chips are painted or not, which is
        // what makes the edge of a line ragged.
        uint flake = pcgHash(stone.seed ^ 0x51ed270bu);
        painted = lineAt(stone.centre) * step(nextRandom(flake), paintLeftAt(stone.centre) * 1.2);
    }
    else
    {
        // Bitumen and what has joined it between the chips; black and shining where it has come up fresh.
        float fresh = smoothstep(0.0, 0.25, state.tar);
        albedo = mix(matrixAlbedo(road, agedBy(state.wear), dustAt(road, state.wear), footprint), TAR, fresh);
        shine = mix(SHINE_MASTIC, SHINE_TAR, fresh);
        painted = lineAt(road) * paintLeftAt(road) * PAINT_IN_HOLLOWS * (1.0 - fresh);

        // Right against a chip the mastic is in its shade, and dirt gathers there.
        albedo *= mix(0.70, 1.0, smoothstep(0.0, 0.5 * levels.binder, levels.binder - stone.height));
    }

    albedo = mix(albedo * roadMottle(road) * LIGHT_CORRECTION, paintAlbedo(), painted);
    albedo = mix(albedo, CRACK, state.crack);

    // Nothing here is smooth: every surface is pitted and grainy, which tilts it this way and that.
    float roughSeen = 1.0 - smoothstep(0.3, 1.0, footprint / ROUGH_SIZE);
    if (roughSeen > 0.0)
    {
        float reach = ROUGH_SIZE * 0.5;
        float here = speckAt(road, ROUGH_SIZE);
        vec2 tilt = vec2(speckAt(road + vec2(reach, 0.0), ROUGH_SIZE) - here, speckAt(road + vec2(0.0, reach), ROUGH_SIZE) - here)
                  * (ROUGH_SLOPE * roughSeen * (onStone ? ROUGH_ON_CHIPS : 1.0));
        normal = normalize(normal + vec3(-tilt.x, 0.0, -tilt.y));
    }

    // Sky light: a point down between the chips sees only a strip of sky.
    float skyline = min(levels.polish, tallestStone() * 0.9);
    vec3 skyFrom = normalize(vec3(sun.x, 0.0, sun.z) * SKY_LEAN + vec3(0.0, 1.0, 0.0));
    float skySeen = skySeenFrom(max(skyline - height, 0.0) + state.crack * 0.004) * (0.5 + 0.5 * dot(normal, skyFrom)) / (0.5 + 0.5 * skyFrom.y);

    // Sunlight: is a neighbouring chip in the way?
    float sunlit = 1.0;
    float towards = length(sun.xz);
    if (sun.y > 0.02 && towards > 1e-4)
    {
        vec2 stride = sun.xz / towards;
        float rise = sun.y / towards;  // height the sun's ray gains per metre travelled towards it
        for (float i = 1.0; i <= SHADOW_STEPS; i++)
        {
            float reach = STONE_SIZE * 0.45 * i * (0.6 + 0.2 * i);
            if (reach * rise > tallestStone() - levels.binder)
            {
                break;
            }

            float there = max(stoneAt(road + crowding + stride * reach, stoneState).height, levels.binder);
            sunlit = min(sunlit, smoothstep(-0.0002, 0.0002, height + reach * rise - there));
        }
    }

    float facing = max(dot(normal, sun), 0.0);
    vec3 colour = albedo * (light.sun * facing * sunlit + light.sky * skySeen);

    // What is mirrored: the sun as a highlight, and a little of the sky.
    vec3 halfway = normalize(sun + view);
    float towardsCamera = max(dot(normal, view), 0.0);
    float highlight = (shine + 2.0) / 8.0 * pow(max(dot(normal, halfway), 0.0), shine);
    float grazing = pow(1.0 - towardsCamera, 5.0);
    float mirrored = REFLECTANCE + (1.0 - REFLECTANCE) * grazing;
    colour += light.sun * sunlit * REFLECTANCE * highlight / max(towardsCamera, 0.25)
            + light.sky * skySeen * mirrored * mix(SKY_MIRRORED_ROUGH, 1.0, smoothstep(8.0, 200.0, shine));

    return mix(afar, colour, detail);
}

#endif
