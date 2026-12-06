#ifndef SMARTTREES_TREE_COMMON_GLSL
#define SMARTTREES_TREE_COMMON_GLSL

const float PI = 3.14159265359;
const float TAU = 6.28318530718;
const vec3 UP = vec3(0.0, 1.0, 0.0);

float saturate(float x)
{
    return clamp(x, 0.0, 1.0);
}

float luminance(vec3 colour)
{
    return dot(colour, vec3(0.2126, 0.7152, 0.0722));
}

// Any unit vector at right angles to 'v'.
vec3 anyPerpendicular(vec3 v)
{
    return normalize(cross(abs(v.y) < 0.9 ? UP : vec3(1.0, 0.0, 0.0), v));
}

// ---- Random numbers ----

// PCG hash: scrambles one integer into another.
uint pcgHash(uint value)
{
    uint state = value * 747796405u + 2891336453u;
    uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
    return (word >> 22u) ^ word;
}

// Next value of a sequence, uniform in [0, 1).
float nextRandom(inout uint state)
{
    state = pcgHash(state);
    return float(state >> 8) * (1.0 / 16777216.0);
}

// ---- Noise without a texture (bark and leaf patterns) ----

float hash21(vec2 p)
{
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

// Smooth noise in [0, 1], one feature per unit of 'p'.
float valueNoise(vec2 p)
{
    vec2 cell = floor(p);
    vec2 w = fract(p);
    vec2 u = w * w * (3.0 - 2.0 * w);
    return mix(mix(hash21(cell), hash21(cell + vec2(1.0, 0.0)), u.x),
               mix(hash21(cell + vec2(0.0, 1.0)), hash21(cell + vec2(1.0, 1.0)), u.x), u.y);
}

// 'wrap' makes the noise repeat in x after that many units, for patterns that go round a branch.
float valueNoiseWrapped(vec2 p, float wrap)
{
    vec2 cell = floor(p);
    vec2 w = fract(p);
    vec2 u = w * w * (3.0 - 2.0 * w);
    float x0 = mod(cell.x, wrap);
    float x1 = mod(cell.x + 1.0, wrap);
    return mix(mix(hash21(vec2(x0, cell.y)), hash21(vec2(x1, cell.y)), u.x),
               mix(hash21(vec2(x0, cell.y + 1.0)), hash21(vec2(x1, cell.y + 1.0)), u.x), u.y);
}

#endif
