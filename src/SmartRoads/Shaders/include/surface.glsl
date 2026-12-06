#ifndef SMARTROADS_SURFACE_GLSL
#define SMARTROADS_SURFACE_GLSL

#include "road_frame.glsl"
#include "road_common.glsl"

// What the road is like at one spot, at every scale bigger than a stone: how worn it is, whether
// bitumen has come up there, whether a line is painted across it. This is what puts wheel
// paths, streaks of tar and worn lines on the road; stones.glsl and asphalt.glsl then turn it
// into stones.
//
// All the unevenness there is comes from noise: for anything bigger than a chip, noise worked
// out from the position, which never repeats; for grain finer than that, a small tiling texture
// (road_noise.comp).
layout(set = 1, binding = 0) uniform sampler2D roadNoise;

const float WHEEL_PATH = 0.80;        // tyres run this far either side of the middle of the road (m)
const float WHEEL_PATH_WIDTH = 0.32;  // half the width of the strip a tyre wears (m)
const float TAR_LUMP = 1.50;          // the noise texture laid at this size (m) gives lumps of tar a few centimetres across

// A road is laid a length at a time, and dug up and patched afterwards.
const float LAID_LENGTH = 46.0;       // one length of road (m): the next was laid another day, and wears differently
const float SEAM = 0.011;             // half the width of the line of bitumen that seals a seam or the edge of a dug (m)
const float EDGE_BAND = 0.38;         // width of the strip along the channel that is sometimes relaid on its own (m)
const float PATCH_SPACING = 9.0;      // at most one dug to each stretch of this length, on each side of the road (m)
const float NEW_SURFACE = 0.12;       // the wear of a dug or a relaid strip: nearly new

// Cracks.
const float CRACK_BLOCK = 0.14;       // crazed asphalt breaks into blocks about this size (m)
const float CRACK_WIDTH = 0.0016;     // half the width of a crack (m)

struct RoadState
{
    float wear;   // 0 = a new seal ... 1 = ground flat and pale by years of traffic
    float tar;    // how far bitumen has come up: 0 = not at all, 1 = over the tops of the stones
    float crack;  // 1 in a crack, 0 away from one
};

// The noise texture laid so that it repeats every 'size' metres. Only for grain much finer than
// a chip, where a repeat every few centimetres cannot be seen; everything larger uses the
// functions below, which never repeat.
vec4 roadNoiseAt(vec2 road, float size)
{
    return texture(roadNoise, road / size);
}

// ---- Noise that never repeats ----
// The same patterns as the texture's channels, worked out from the position itself, so that no
// stretch of road is ever the same as another. 'size' means what it does for the texture: the
// pattern is as coarse as the texture's would be if laid to repeat every 'size' metres.

// Lattice point -> pseudo-random vector in [-1, 1].
vec2 latticeVector(ivec2 p)
{
    uint a = pcgHash(uint(p.x) + pcgHash(uint(p.y)));
    uint b = pcgHash(a);
    return vec2(float(a >> 8u), float(b >> 8u)) * (2.0 / 16777216.0) - 1.0;
}

// Perlin (gradient) noise, roughly in [-1, 1].
float gradientNoise(vec2 x)
{
    ivec2 cell = ivec2(floor(x));
    vec2 w = x - vec2(cell);
    vec2 u = w * w * w * (w * (w * 6.0 - 15.0) + 10.0);

    float n00 = dot(latticeVector(cell), w);
    float n10 = dot(latticeVector(cell + ivec2(1, 0)), w - vec2(1.0, 0.0));
    float n01 = dot(latticeVector(cell + ivec2(0, 1)), w - vec2(0.0, 1.0));
    float n11 = dot(latticeVector(cell + ivec2(1, 1)), w - vec2(1.0, 1.0));
    return mix(mix(n00, n10, u.x), mix(n01, n11, u.x), u.y) * 1.6;
}

// Several octaves of it, in [0, 1] with a mean of 0.5.
float cloudy(vec2 x, int octaves)
{
    float amplitude = 1.0;
    float total = 0.0;
    float sum = 0.0;
    for (int i = 0; i < octaves; i++)
    {
        sum += amplitude * gradientNoise(x + float(i) * 17.3);
        total += amplitude;
        x *= 2.0;
        amplitude *= 0.55;
    }

    return clamp(0.5 + 0.5 * sum / total * 1.8, 0.0, 1.0);
}

// Broad, soft variation; medium variation; fine grain: the texture's R, G and A.
float broadAt(vec2 road, float size) { return cloudy(road / size * 4.0, 5); }
float mediumAt(vec2 road, float size) { return cloudy(road / size * 16.0 + 4.96, 4); }
float fineAt(vec2 road, float size) { return cloudy(road / size * 64.0 + 42.9, 3); }

// Packed round lumps, 1 at the middle of a lump falling to 0 between lumps: the texture's B.
float lumpsOf(vec2 x)
{
    ivec2 cell = ivec2(floor(x));
    float nearest = 1e4;
    for (int i = 0; i < 9; i++)
    {
        ivec2 square = cell + ivec2(i % 3 - 1, i / 3 - 1);
        vec2 d = x - (vec2(square) + latticeVector(square) * 0.5 + 0.5);
        nearest = min(nearest, dot(d, d));
    }

    return clamp(1.0 - sqrt(nearest), 0.0, 1.0);
}

float lumpsAt(vec2 road, float size)
{
    return 0.7 * lumpsOf(road / size * 32.0) + 0.3 * lumpsOf(road / size * 64.0 + 0.37);
}

// How much a spot is driven over, 0 to 1: most where the tyres run.
float wheelPathAt(vec2 road)
{
    float offset = (abs(road.x) - WHEEL_PATH) / WHEEL_PATH_WIDTH;
    return exp(-offset * offset);
}

// 1 within a sealed seam whose middle is 'fromSeam' metres away, 0 outside it; the edge is ragged.
float sealedSeam(float fromSeam, vec2 road)
{
    float ragged = (roadNoiseAt(road, 0.21).a - 0.5) * SEAM * 1.6;
    return 1.0 - smoothstep(SEAM * 0.6, SEAM, abs(fromSeam) + ragged);
}

// How far 'road' is from the nearest crack of a crazed dug (m).
float crazingAt(vec2 road)
{
    vec2 grid = road / CRACK_BLOCK;
    ivec2 cell = ivec2(floor(grid));
    vec2 sites[9];
    int mine = 0;
    float nearest = 1e9;
    for (int i = 0; i < 9; i++)
    {
        ivec2 square = cell + ivec2(i % 3 - 1, i / 3 - 1);
        uint state = cellSeed(square, 53u);
        sites[i] = vec2(square) + vec2(nextRandom(state), nextRandom(state));
        float d = distance(grid, sites[i]);
        if (d < nearest) { nearest = d; mine = i; }
    }

    float border = 1e9;
    for (int i = 0; i < 9; i++)
    {
        if (i == mine) continue;
        vec2 between = sites[mine] - sites[i];
        border = min(border, dot(grid - 0.5 * (sites[mine] + sites[i]), normalize(between)));
    }

    return border * CRACK_BLOCK;
}

RoadState roadStateAt(vec2 road)
{
    float broad = broadAt(road, 9.0);
    float broadStreaks = mediumAt(road, 9.0);
    float wheel = wheelPathAt(road);
    float patching = frame.surface.w;
    float edge = frame.section.x - frame.lines.w;   // half the width of the asphalt

    RoadState state;
    state.wear = frame.surface.x * (0.85 + 0.25 * wheel) + (broad - 0.5) * 0.25;
    float sealed = 0.0;

    // Lengths of road laid on different days.
    float lengths = road.y / LAID_LENGTH + 0.37;
    uint laid = cellSeed(ivec2(int(floor(lengths)), 0), 61u);
    state.wear += (nextRandom(laid) - 0.5) * 0.35 * patching;
    float fromSeam = (fract(lengths + 0.5) - 0.5) * LAID_LENGTH;
    sealed = max(sealed, sealedSeam(fromSeam, road) * step(0.15, patching));

    // The strip along the channel, relaid on its own along some lengths.
    float fromBand = edge - EDGE_BAND - abs(road.x);
    if (nextRandom(laid) < patching * 1.1)
    {
        state.wear = fromBand < 0.0 ? NEW_SURFACE : state.wear;
        sealed = max(sealed, sealedSeam(fromBand, road) * 0.8);
    }

    // Patches: a trench dug across a lane and filled in.
    float stretch = road.y / PATCH_SPACING;
    uint dug = cellSeed(ivec2(int(floor(stretch)), road.x < 0.0 ? 1 : 0), 67u);
    if (nextRandom(dug) < patching * 0.5)
    {
        vec2 middle = vec2(mix(0.9, edge - 1.0, nextRandom(dug)), (floor(stretch) + mix(0.3, 0.7, nextRandom(dug))) * PATCH_SPACING);
        vec2 size = vec2(mix(0.35, 0.85, nextRandom(dug)), mix(0.6, 1.8, nextRandom(dug)));
        vec2 outside = abs(vec2(abs(road.x), road.y) - middle) - size;
        float fromEdge = max(outside.x, outside.y);
        state.wear = fromEdge < 0.0 ? NEW_SURFACE + 0.2 * nextRandom(dug) : state.wear;
        sealed = max(sealed, sealedSeam(fromEdge, road));
    }

    state.wear = saturate(state.wear);

    // Bitumen comes up where the road is squeezed most: under the tyres, in streaks. Within a
    // streak it comes up in lumps, a few stones at a time.
    float streak = wheel * smoothstep(0.35, 0.65, broadStreaks + (broadAt(road, 2.5) - 0.5) * 0.6);
    vec2 pulled = road + (vec2(mediumAt(road, 0.5), fineAt(road, 0.5)) - 0.5) * 0.03;
    float lumps = lumpsAt(pulled, TAR_LUMP) + (mediumAt(road, 0.37) - 0.5) * 0.6;
    float reach = frame.surface.y * streak * smoothstep(0.2, 0.5, state.wear);
    state.tar = smoothstep(1.0 - 0.7 * reach, 1.08 - 0.7 * reach, lumps) * smoothstep(0.03, 0.10, reach);
    state.tar = max(state.tar, sealed);

    // Cracks: old asphalt crazes into blocks, in patches.
    state.crack = 0.0;
    float crazed = smoothstep(1.0 - 0.75 * frame.surface.z, 1.1 - 0.75 * frame.surface.z, 0.55 * broadAt(road, 23.0) + 0.45 * mediumAt(road, 5.0) + 0.25)
                 * smoothstep(0.3, 0.6, state.wear);
    if (crazed > 0.0)
    {
        float width = CRACK_WIDTH * (0.5 + crazed) * (0.6 + 0.8 * fineAt(road, 0.6));
        state.crack = (1.0 - smoothstep(width * 0.6, width, crazingAt(road + (vec2(fineAt(road, 0.8), mediumAt(road, 0.8)) - 0.5) * 0.02))) * (1.0 - state.tar);
    }

    return state;
}

// ---- Painted lines ----

// 1 on a line as it was painted, 0 off it.
float lineAt(vec2 road)
{
    float fromLine = abs(abs(road.x) - (frame.section.x - frame.lines.x));
    return step(fromLine, 0.5 * frame.lines.y);
}

// How much of the paint is left at a spot, 0 to 1: lines wear away in flakes.
float paintLeftAt(vec2 road)
{
    float flakes = 0.6 * mediumAt(road, 0.55) + 0.4 * fineAt(road, 0.13);
    float gone = mix(-0.2, 0.85, frame.marking.x);
    return smoothstep(gone - 0.06, gone + 0.06, flakes);
}

#endif
