#ifndef SMARTEARTH_EARTH_SOIL_GLSL
#define SMARTEARTH_EARTH_SOIL_GLSL

#include "earth_grains.glsl"
#include "earth_strands.glsl"

// What bare earth looks like, a crumb at a time. Two earths: topsoil - dark, crumbly, the
// crumbs stuck together into clods, fine roots through it - and the gravelly earth under it - a
// sandy bed full of small stones of every colour. Each is a few layers of grains
// (earth_grains.glsl) with roots and stems lying on them (earth_strands.glsl).
// Everything here is in metres on the ground; nothing is stored anywhere.

// ---- Topsoil ----
// Sizes of its grains (include/earth_grains.glsl), each layer lying on the one before.
// (The side of a cell of each layer's grid; a grain is one to nearly two cells across.)
// The two largest - clods in topsoil, stones in the gravelly earth - are things of their own, each
// with its shape, wherever they are near enough to be seen as such (earth_lumps.vert draws them;
// here they are only the dark each casts on the ground). Their grids are cut to fit the blocks
// the ground is drawn in (earth_blocks.glsl): so many cells to the smallest block.
const float SMALLEST_BLOCK = 0.2;                    // EarthBlocks: side of the smallest block (m)
const float BIG_LUMP = SMALLEST_BLOCK / 8.0;         // the odd big clod, 2.5 to 4.5 cm; or stone, half that
const float LUMP = SMALLEST_BLOCK / 24.0;            // clods: crumbs stuck together, about a centimetre; or stones of 6 to 10 mm
const float LUMPS_TO = 2.4;                          // how far from the camera they are drawn (m): RANGE[0] in earth_blocks.glsl
const float BIG_LUMPS_TO = 6.0;                      // ... and the big ones: RANGE[1]
const float CRUMB = 0.0030;      // crumbs, 3 to 5 mm
const float FLAKE = 0.0075;      // flakes of bark and leaf, about a centimetre
const float UNEVEN = 0.034;      // how far apart the ups and downs of its surface are
const float FINE = 0.0022;       // the fine crumbs and grit that fill in between, and that the rest is made of

const vec3 TOPSOIL_DRY = vec3(0.262, 0.205, 0.138);    // on top, where the sun has dried it
const vec3 TOPSOIL_DAMP = vec3(0.098, 0.080, 0.066);   // underneath, and where it lies firm
const vec3 SOIL_STONE = vec3(0.34, 0.29, 0.23);        // the odd small stone in it
const vec3 SOIL_BARK = vec3(0.050, 0.040, 0.034);      // ... and the odd bit of bark or rotted wood

const vec3 ROOT_PALE = vec3(0.42, 0.33, 0.21);         // fine roots, dried
const vec3 ROOT_DARK = vec3(0.25, 0.185, 0.115);
const vec3 BLADE_PALE = vec3(0.62, 0.56, 0.42);        // a dead blade of grass, bleached
const vec3 BLADE_TAN = vec3(0.44, 0.34, 0.20);
const vec3 STEM_PALE = vec3(0.60, 0.54, 0.38);         // dead stems and straw, bleached
const vec3 STEM_GOLD = vec3(0.47, 0.37, 0.19);
const vec3 STEM_GREY = vec3(0.30, 0.27, 0.22);

// ---- The gravelly earth underneath ----
// (Again the side of a cell of each layer's grid; a stone is one to nearly two cells across.)
const float SMALL_STONE = 0.0021;// and the many of 2 to 4 mm
const float SAND = 0.0016;       // in coarse sand

const vec3 SAND_COLOUR = vec3(0.385, 0.275, 0.168);

// The largest share of their cells that hold a lump, and a big lump, in any earth.
const float MOST_LUMPS = 0.34;
const float MOST_BIG_LUMPS = 0.035;

// The layers of earth that lies so loose (0 = firm, raked down; 1 = just dug) and is so gravelly (0 topsoil, 1 gravelly).
GrainLayer bigLumps(float loose, float gravelly)
{
    return GrainLayer(BIG_LUMP, MOST_BIG_LUMPS * mix(loose * loose, 1.0, gravelly), mix(0.95, 0.75, gravelly), 0.0, mix(1.0, 0.5, gravelly), 0.0, 21u);
}

GrainLayer lumps(float loose, float gravelly)
{
    return GrainLayer(
        LUMP, mix(mix(0.05, 0.26, loose), MOST_LUMPS, gravelly), mix(mix(0.70, 1.15, loose), 0.80, gravelly), 0.0, mix(1.0, 0.72, gravelly), 0.0, 22u);
}

GrainLayer crumbs(float loose)
{
    return GrainLayer(CRUMB, mix(0.35, 0.90, loose), mix(0.70, 1.25, loose), 0.45, 1.0, 1.0, 23u);
}

const GrainLayer SMALL_STONES = GrainLayer(SMALL_STONE, 0.48, 0.85, 0.20, 1.0, 1.0, 33u);

// How much of what shows at a spot is the gravelly earth: 0 topsoil, 1 gravelly. Where the
// ground is some of each the one comes in among the other in patches, more and more of them.
float gravelAt(vec2 xz, float gravel)
{
    if (gravel <= 0.02 || gravel >= 0.98)
    {
        return step(0.5, gravel);
    }

    float patches = smoothNoise(xz / 0.045, 41u) * 0.55 + smoothNoise(xz / 0.012, 42u) * 0.45;
    return smoothstep(-0.16, 0.16, gravel - mix(0.10, 0.90, patches));
}

// A bit of earth as light meets it.
struct Soil
{
    vec3 albedo;
    vec2 slope;    // how its grains tilt it: metres up per metre along x and along z, on top of the ground's own slope
    float sun;     // share of the sun's light that gets past the grains round it
    float sky;     // share of the sky's light that does
};

// Lays one more layer of grains on a bit of earth, as much as a pixel can show of it. Returns the grains.
// relief  how much of their height the grains have here: less where they are pressed onto something bigger
// shaped  how much of the grains' own shape is drawn here in the light, 0 to 1: nothing of it where each
//         grain is a lump drawn on its own, and only the dark it casts is wanted
Grains layGrains(inout Soil soil, vec2 xz, GrainLayer layer, float relief, float shaped, float footprint, vec3 toSun)
{
    float seen = seenAt(footprint, 0.9 * layer.size);   // (a grain is one to nearly two cells across)
    Grains grains = Grains(0.0, vec2(0.0), 1.0, 1.0, 0.5, 0.0);
    if (seen > 0.0)
    {
        grains = grainsAt(xz, layer, toSun);
        soil.slope += grains.slope * (seen * relief * shaped);
    }

    soil.sun *= mix(1.0, mix(sunPastGrains(layer, toSun), grains.sun, seen), relief);
    soil.sky *= mix(1.0, mix(skyPastGrains(layer), grains.open, seen), relief);
    grains.stands *= seen * shaped;
    return grains;
}

// Topsoil at a spot.
// loose      how loose it lies
// litter     how much of what a lawn leaves behind lies on it, 0 to 1: flakes of bark and rotted leaf
// footprint  metres of ground one pixel covers
// toSun      unit vector towards the sun
// shaped     how much the lumps, and the big lumps, are shapes in the light here and not things of their own
Soil topsoilAt(vec2 xz, float loose, float litter, float footprint, vec3 toSun, vec2 shaped)
{
    Soil soil = Soil(vec3(0.0), vec2(0.0), 1.0, 1.0);

    // Clods, each a lump of its own, and loose crumbs between them; a clod's own face is crumbs
    // pressed together, which shows as little more than a roughness.
    Grains big = layGrains(soil, xz, bigLumps(loose, 0.0), 1.0, shaped.y, footprint, toSun);
    Grains clod = layGrains(soil, xz, lumps(loose, 0.0), 1.0, shaped.x, footprint, toSun);
    float onClod = max(big.stands, clod.stands);
    float pressed = mix(1.0, 0.22, onClod);
    Grains crumb = layGrains(soil, xz, crumbs(loose), pressed, 1.0, footprint, toSun);
    float creases = soil.sky;

    // And all of it rough: fine crumbs and grit, on the lumps as between them.
    Rough rough = roughAt(xz, FINE, mix(0.50, 0.85, loose), footprint, 24u);
    soil.slope += rough.slope;
    soil.sky *= mix(0.72, 1.0, rough.high);

    // And none of it level: the ups and downs a hand would feel, that show from standing when the crumbs do not.
    Rough uneven = roughAt(xz, UNEVEN, mix(0.16, 0.42, loose), footprint, 27u);
    soil.slope += uneven.slope;
    soil.sky *= mix(0.86, 1.0, uneven.high);

    // The colour: dried pale on top, darker where it lies firm and down in the creases; every crumb a little its own.
    float patches = smoothNoise(xz / 0.33, 51u) * 0.6 + smoothNoise(xz / 0.085, 52u) * 0.4;
    float dry = saturate(mix(0.10, 0.92, loose) + (patches - 0.5) * 0.35 + (creases - 0.8) * 0.25);
    vec3 albedo = mix(TOPSOIL_DAMP, TOPSOIL_DRY, dry);
    albedo *= mix(1.0, 0.90 + 0.20 * clod.seed, clod.stands);
    albedo *= mix(1.0, 0.86 + 0.28 * crumb.seed, crumb.stands * pressed);
    albedo *= 0.84 + 0.32 * rough.high;
    albedo *= mix(vec3(1.04, 0.99, 0.94), vec3(0.96, 1.0, 1.05), mix(0.5, fract(clod.seed * 7.31), clod.stands));

    // The odd stone and the odd bit of bark among the loose crumbs.
    float rare = fract(crumb.seed * 13.7);
    float among = crumb.stands * (1.0 - onClod);
    albedo = mix(albedo, SOIL_STONE * (0.7 + 0.6 * fract(crumb.seed * 3.1)), step(0.985, rare) * among);
    albedo = mix(albedo, SOIL_BARK, step(rare, 0.02) * among);

    // Flakes of bark and rotted leaf, lying flat and dark on ground a lawn has left.
    if (litter > 0.0)
    {
        float gathered = smoothstep(0.35, 0.8, smoothNoise(xz / 0.16, 53u));   // (they lie where they have drifted together)
        Grains flake = layGrains(soil, xz, GrainLayer(FLAKE, (0.015 + 0.10 * gathered) * litter, 0.16, 0.0, 1.0, 1.0, 28u), 1.0, 1.0, footprint, toSun);
        albedo = mix(albedo, SOIL_BARK * (0.8 + 1.1 * flake.seed), flake.stands);
    }

    soil.albedo = albedo;
    return soil;
}

// One of the colours stones come in: most of them buff, cream or tan, a few white, grey, rust or near black.
vec3 stoneColour(float seed)
{
    const vec3 COLOURS[12] = vec3[12](
        vec3(0.50, 0.40, 0.26),    // cream
        vec3(0.46, 0.35, 0.21),    // buff
        vec3(0.42, 0.30, 0.17),    // tan
        vec3(0.48, 0.37, 0.23),    // buff again: the commonest
        vec3(0.52, 0.42, 0.28),    // cream again
        vec3(0.55, 0.47, 0.34),    // pale
        vec3(0.44, 0.33, 0.20),    // tan again
        vec3(0.60, 0.55, 0.45),    // white quartz
        vec3(0.44, 0.27, 0.12),    // ochre
        vec3(0.33, 0.17, 0.10),    // rust
        vec3(0.25, 0.23, 0.22),    // grey
        vec3(0.10, 0.09, 0.09));   // near black
    float pick = seed * 12.0;
    int index = min(int(pick), 11);
    return COLOURS[index] * (0.84 + 0.32 * fract(pick));
}

// The gravelly earth at a spot.
Soil gravelSoilAt(vec2 xz, float loose, float footprint, vec3 toSun, vec2 shaped)
{
    Soil soil = Soil(vec3(0.0), vec2(0.0), 1.0, 1.0);

    // Stones of three sizes, the smaller only where no bigger one lies; and coarse sand between.
    Grains big = layGrains(soil, xz, bigLumps(loose, 1.0), 1.0, shaped.y, footprint, toSun);
    Grains stone = layGrains(soil, xz, lumps(loose, 1.0), 1.0 - big.stands, shaped.x, footprint, toSun);
    float onBigger = max(big.stands, stone.stands);
    Grains small = layGrains(soil, xz, SMALL_STONES, 1.0 - onBigger, 1.0, footprint, toSun);
    float onStone = max(onBigger, small.stands);
    float seed = big.stands > 0.0 ? big.seed : stone.stands > 0.0 ? stone.seed : small.seed;

    Rough rough = roughAt(xz, SAND, mix(0.85, 0.22, onStone), footprint, 34u);
    soil.slope += rough.slope;
    soil.sky *= mix(mix(0.70, 0.92, onStone), 1.0, rough.high);
    Rough uneven = roughAt(xz, UNEVEN, mix(0.12, 0.30, loose), footprint, 37u);
    soil.slope += uneven.slope;
    soil.sky *= mix(0.88, 1.0, uneven.high);

    // The sand its own colour, a little different from patch to patch; every stone its own, dusted with sand.
    float patches = smoothNoise(xz / 0.21, 61u);
    vec3 sand = SAND_COLOUR * mix(0.88, 1.10, patches) * (0.84 + 0.32 * rough.high);
    vec3 stones = mix(stoneColour(fract(seed * 5.77)), SAND_COLOUR, 0.28) * (0.92 + 0.16 * rough.high);
    soil.albedo = mix(sand, stones, onStone);
    return soil;
}

// The earth at a spot that is so much gravelly (0 to 1) and the rest topsoil.
Soil soilAt(vec2 xz, float gravelly, float loose, float litter, float footprint, vec3 toSun, vec2 shaped)
{
    if (gravelly <= 0.0)
    {
        return topsoilAt(xz, loose, litter, footprint, toSun, shaped);
    }

    Soil gravel = gravelSoilAt(xz, loose, footprint, toSun, shaped);
    if (gravelly >= 1.0)
    {
        return gravel;
    }

    Soil topsoil = topsoilAt(xz, loose, litter, footprint, toSun, shaped);
    return Soil(
        mix(topsoil.albedo, gravel.albedo, gravelly), mix(topsoil.slope, gravel.slope, gravelly),
        mix(topsoil.sun, gravel.sun, gravelly), mix(topsoil.sky, gravel.sky, gravelly));
}

#endif
