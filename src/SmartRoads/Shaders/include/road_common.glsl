#ifndef SMARTROADS_ROAD_COMMON_GLSL
#define SMARTROADS_ROAD_COMMON_GLSL

const float PI = 3.14159265359;
const float TAU = 6.28318530718;
const vec3 UP = vec3(0.0, 1.0, 0.0);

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
// Every stone is made from random numbers that depend only on where it lies, so the same road
// comes back however the camera moves.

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

#endif
