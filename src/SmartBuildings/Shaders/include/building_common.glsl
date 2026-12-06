#ifndef SMARTBUILDINGS_BUILDING_COMMON_GLSL
#define SMARTBUILDINGS_BUILDING_COMMON_GLSL

const float TAU = 6.28318530718;

float saturate(float x)
{
    return clamp(x, 0.0, 1.0);
}

vec2 unitVector(float angle)
{
    return vec2(cos(angle), sin(angle));
}

float luminance(vec3 colour)
{
    return dot(colour, vec3(0.2126, 0.7152, 0.0722));
}

// ---- Random numbers ----
// Every brick is made from random numbers that depend only on where it lies in its wall, so the
// same wall comes back however the camera moves.

// PCG hash: scrambles one integer into another.
uint pcgHash(uint value)
{
    uint state = value * 747796405u + 2891336453u;
    uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
    return (word >> 22u) ^ word;
}

// Start of the random sequence of one grid cell. 'salt' keeps different uses of the grid apart.
uint cellSeed(ivec2 cell, uint salt)
{
    return pcgHash(uint(cell.x) + pcgHash(uint(cell.y) + pcgHash(salt)));
}

// Next value of a sequence, uniform in [0, 1).
float nextRandom(inout uint state)
{
    state = pcgHash(state);
    return float(state >> 8u) * (1.0 / 16777216.0);
}

// ---- Detail and distance ----
// 'footprint' is how many metres of surface one pixel covers.

// How much of a detail 'size' metres across a pixel still shows: 1 while the pixel is much
// smaller than the detail, 0 once it is as big.
float seenAt(float footprint, float size)
{
    return 1.0 - smoothstep(0.3, 1.0, footprint / size);
}

// How much of a pixel a thin line covers: the line is 'halfWidth' either side of its middle,
// which is 'away' metres from the middle of the pixel. Close up this is the line with a soft
// edge; from far away it is the share of the pixel the line takes up, which goes to nothing -
// a line does not get wider with distance, only fainter.
float lineCover(float away, float halfWidth, float footprint)
{
    float pixel = max(footprint, 1e-6);
    return clamp((halfWidth + 0.5 * pixel - abs(away)) / pixel, 0.0, min(1.0, 2.0 * halfWidth / pixel));
}

#endif
