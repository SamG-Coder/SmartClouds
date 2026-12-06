#ifndef SMARTROADS_ROAD_NOISE_GLSL
#define SMARTROADS_ROAD_NOISE_GLSL

#include "road_common.glsl"

// All the unevenness of the road comes from noise, of two kinds.

// ---- Grain: for detail much finer than a chip ----
// A small tiling texture (road_noise.comp): R = soft specks, G = finer ones. Laid a few
// centimetres across it repeats, which cannot be seen at the size of a grain of sand.
layout(set = 1, binding = 0) uniform sampler2D grainTexture;

// Smooth grain about 'size' metres across: 0 to 1, 0.5 on average.
float grainAt(vec2 road, float size)
{
    return textureLod(grainTexture, road / (size * 64.0), 0.0).g;
}

// Irregular specks about 'size' metres across: 0 on average, mostly within -1 to 1.
float speckAt(vec2 road, float size)
{
    return (textureLod(grainTexture, road / (size * 64.0), 0.0).g
          + textureLod(grainTexture, (road.yx + 0.31) / (size * 23.0), 0.0).r - 1.0) * 2.2;
}

// ---- Variation: for everything bigger than a chip ----
// Worked out from the position itself, so that no stretch of road is ever the same as another.

// Pseudo-random vector in [-1, 1] for one point of a lattice, given the hash of its row.
vec2 latticeVector(uint row, int x)
{
    uint word = pcgHash(uint(x) + row);
    return vec2(float(word & 0xffffu), float(word >> 16u)) * (2.0 / 65535.0) - 1.0;
}

// Smooth noise with features one unit across, roughly in [-1, 1] (Perlin's gradient noise).
float smoothNoise(vec2 x)
{
    ivec2 cell = ivec2(floor(x));
    vec2 w = x - vec2(cell);
    vec2 u = w * w * w * (w * (w * 6.0 - 15.0) + 10.0);
    uint lower = pcgHash(uint(cell.y));
    uint upper = pcgHash(uint(cell.y + 1));

    float n00 = dot(latticeVector(lower, cell.x), w);
    float n10 = dot(latticeVector(lower, cell.x + 1), w - vec2(1.0, 0.0));
    float n01 = dot(latticeVector(upper, cell.x), w - vec2(0.0, 1.0));
    float n11 = dot(latticeVector(upper, cell.x + 1), w - vec2(1.0, 1.0));
    return mix(mix(n00, n10, u.x), mix(n01, n11, u.x), u.y) * 1.6;
}

const float OCTAVE_GAIN = 0.55;   // each finer layer of variation is this much weaker than the one before

// Cloudy variation: 0 to 1, 0.5 on average.
// size      size of its largest features (m)
// octaves   layers of detail, each half the size of the one before
// salt      any number; different numbers give unrelated patterns
// footprint metres of road one pixel covers: layers finer than a pixel are left out, since they
//           could only flicker
float variationAt(vec2 road, float size, int octaves, float salt, float footprint)
{
    vec2 x = road / size + salt;
    float feature = size;
    float amplitude = 1.0;
    float sum = 0.0;
    for (int i = 0; i < octaves; i++)
    {
        float seen = smoothstep(1.0, 2.0, feature / footprint);
        if (seen <= 0.0)
        {
            break;
        }

        sum += amplitude * seen * smoothNoise(x + float(i) * 17.3);
        x *= 2.0;
        feature *= 0.5;
        amplitude *= OCTAVE_GAIN;
    }

    float total = (1.0 - pow(OCTAVE_GAIN, float(octaves))) / (1.0 - OCTAVE_GAIN);
    return clamp(0.5 + 0.9 * sum / total, 0.0, 1.0);
}

// Packed round lumps one unit apart: 1 at the middle of a lump, falling to 0 between lumps.
float lumpsOf(vec2 x)
{
    ivec2 cell = ivec2(floor(x));
    float nearest = 1e4;
    for (int i = 0; i < 9; i++)
    {
        ivec2 square = cell + ivec2(i % 3 - 1, i / 3 - 1);
        vec2 d = x - (vec2(square) + latticeVector(pcgHash(uint(square.y)), square.x) * 0.5 + 0.5);
        nearest = min(nearest, dot(d, d));
    }

    return clamp(1.0 - sqrt(nearest), 0.0, 1.0);
}

// Lumps about 'size' metres apart, with smaller ones among them.
float lumpsAt(vec2 road, float size)
{
    return 0.7 * lumpsOf(road / size) + 0.3 * lumpsOf(road / size * 2.0 + 0.37);
}

#endif
