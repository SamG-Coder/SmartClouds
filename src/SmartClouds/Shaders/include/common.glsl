#ifndef SMARTCLOUDS_COMMON_GLSL
#define SMARTCLOUDS_COMMON_GLSL

const float PI = 3.14159265359;

float saturate(float x)
{
    return clamp(x, 0.0, 1.0);
}

// Maps value from [inMin, inMax] to [outMin, outMax] without clamping.
float remap(float value, float inMin, float inMax, float outMin, float outMax)
{
    return outMin + (value - inMin) / (inMax - inMin) * (outMax - outMin);
}

// Distances along a ray to a sphere centred on the origin: x = entry, y = exit.
// Both are negative if the ray misses or the sphere is behind it; entry is negative if the ray
// starts inside. Uses the cancellation-free form of the quadratic, which matters because
// planet-sized radii sit close to the precision limit of 32-bit floats.
vec2 raySphere(vec3 origin, vec3 direction, float radius)
{
    float b = dot(origin, direction);
    float c = dot(origin, origin) - radius * radius;
    float discriminant = b * b - c;
    if (discriminant < 0.0)
    {
        return vec2(-1.0);
    }

    float q = -(b + (b >= 0.0 ? 1.0 : -1.0) * sqrt(discriminant));
    if (q == 0.0)
    {
        return vec2(0.0);
    }

    float t0 = q;
    float t1 = c / q;
    return vec2(min(t0, t1), max(t0, t1));
}

// Per-pixel random value in [0, 1) used to offset ray-march samples, trading banding for fine
// grain. Plain white noise: unlike ordered dither patterns it has no direction, so it cannot line
// up into stripes.
float pixelNoise(vec2 pixel)
{
    vec3 p = fract(vec3(pixel.xyx) * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return fract((p.x + p.y) * p.z);
}

#endif
