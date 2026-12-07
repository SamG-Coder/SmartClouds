#ifndef SMARTEARTH_EARTH_NOISE_GLSL
#define SMARTEARTH_EARTH_NOISE_GLSL

// Random numbers and noise for the earth: worked out from where a point is, with no texture
// behind them, so that the same spot of ground is the same crumbs every frame and from every side.

const float TAU = 6.2831853;

float saturate(float x)
{
    return clamp(x, 0.0, 1.0);
}

float luminance(vec3 colour)
{
    return dot(colour, vec3(0.2126, 0.7152, 0.0722));
}

// The vector turned a quarter turn.
vec2 quarterTurned(vec2 v)
{
    return vec2(-v.y, v.x);
}

uint pcgHash(uint value)
{
    uint state = value * 747796405u + 2891336453u;
    uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
    return (word >> 22u) ^ word;
}

// A number that belongs to one cell of a grid, to start that cell's random numbers from.
uint cellSeed(ivec2 cell, uint salt)
{
    return pcgHash(uint(cell.x) * 0x9E3779B9u ^ pcgHash(uint(cell.y) + salt * 0x85EBCA6Bu));
}

// The next random number between 0 and 1.
float nextRandom(inout uint state)
{
    state = pcgHash(state);
    return float(state >> 8u) * (1.0 / 16777216.0);
}

// How much of a detail 'size' metres across a pixel still shows: 1 while the pixel is much
// smaller than the detail, 0 once it is as big. 'footprint' is the metres of ground one pixel covers.
float seenAt(float footprint, float size)
{
    return 1.0 - smoothstep(0.3, 1.0, footprint / size);
}

// Smooth noise between 0 and 1, one lump to a unit of x.
float smoothNoise(vec2 x, uint salt)
{
    ivec2 cell = ivec2(floor(x));
    vec2 within = x - vec2(cell);
    within = within * within * (3.0 - 2.0 * within);
    uint a = cellSeed(cell, salt), b = cellSeed(cell + ivec2(1, 0), salt), c = cellSeed(cell + ivec2(0, 1), salt), d = cellSeed(cell + ivec2(1, 1), salt);
    float low = mix(float(a >> 8u), float(b >> 8u), within.x), high = mix(float(c >> 8u), float(d >> 8u), within.x);
    return mix(low, high, within.y) * (1.0 / 16777216.0);
}

// The same noise with how fast it changes: x = the noise, yz = its change per unit of x along each axis.
vec3 smoothNoiseSloped(vec2 x, uint salt)
{
    ivec2 cell = ivec2(floor(x));
    vec2 f = x - vec2(cell);
    vec2 u = f * f * (3.0 - 2.0 * f), du = 6.0 * f * (1.0 - f);
    const float SCALE = 1.0 / 16777216.0;
    float a = float(cellSeed(cell, salt) >> 8u) * SCALE, b = float(cellSeed(cell + ivec2(1, 0), salt) >> 8u) * SCALE;
    float c = float(cellSeed(cell + ivec2(0, 1), salt) >> 8u) * SCALE, d = float(cellSeed(cell + ivec2(1, 1), salt) >> 8u) * SCALE;
    float cross_ = a - b - c + d;
    return vec3(a + (b - a) * u.x + (c - a) * u.y + cross_ * u.x * u.y, du.x * ((b - a) + cross_ * u.y), du.y * ((c - a) + cross_ * u.x));
}

// A direction that belongs to one corner of a grid: each part between -1 and 1.
vec2 cornerSlope(ivec2 cell, uint salt)
{
    uint bits = cellSeed(cell, salt);
    return vec2(float(bits & 0xffffu), float(bits >> 16u)) * (2.0 / 65535.0) - 1.0;
}

// Noise with no grain to it - nothing in it lines up with the grid it is worked out on - and how
// fast it changes: x = the noise, about -0.7 to 0.7, yz = its change per unit of x along each axis.
vec3 roughNoise(vec2 x, uint salt)
{
    ivec2 cell = ivec2(floor(x));
    vec2 f = x - vec2(cell);
    vec2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    vec2 du = 30.0 * f * f * (f * (f - 2.0) + 1.0);
    vec2 ga = cornerSlope(cell, salt), gb = cornerSlope(cell + ivec2(1, 0), salt);
    vec2 gc = cornerSlope(cell + ivec2(0, 1), salt), gd = cornerSlope(cell + ivec2(1, 1), salt);
    float va = dot(ga, f), vb = dot(gb, f - vec2(1.0, 0.0)), vc = dot(gc, f - vec2(0.0, 1.0)), vd = dot(gd, f - vec2(1.0, 1.0));
    float cross_ = va - vb - vc + vd;
    return vec3(
        va + u.x * (vb - va) + u.y * (vc - va) + u.x * u.y * cross_,
        ga + u.x * (gb - ga) + u.y * (gc - ga) + u.x * u.y * (ga - gb - gc + gd) + du * (u.yx * cross_ + vec2(vb, vc) - va));
}

// Noise of several sizes laid over one another, 0 to 1: lumps 'size' metres across and finer.
// Sizes a pixel cannot show are left out, and what is left keeps the same mean.
float variationAt(vec2 spot, float size, int layers, uint salt, float footprint)
{
    float sum = 0.0, weight = 0.0, amplitude = 1.0;
    for (int layer = 0; layer < layers; layer++)
    {
        float shown = seenAt(footprint, size * 0.6);
        sum += amplitude * mix(0.5, smoothNoise(spot / size + float(layer) * 17.3, salt + uint(layer)), shown);
        weight += amplitude;
        amplitude *= 0.5;
        size *= 0.5;
    }

    return sum / weight;
}

#endif
