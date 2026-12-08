#ifndef SMARTEARTH_EARTH_MAP_GLSL
#define SMARTEARTH_EARTH_MAP_GLSL

#include "earth_frame.glsl"
#include "earth_land.glsl"

// The worked ground as a picture (Rendering/EarthMap.cs): for every point of a grid how far the
// surface has gone up or down from the level lawn, how much lawn is left, how loose the earth
// lies and which earth shows. The picture wraps; it holds the ground round the camera.
layout(set = 1, binding = 0) uniform sampler2D earthMap;

const float MAP_SPACING = 0.05;   // Earth.Spacing: metres between the points
const float MAP_TEXELS = 2048.0;  // EarthMap.Texels: points along the side of the picture

// What the ground is like at a spot.
struct Ground
{
    float height;  // of its surface above the level lawn (m)
    float cover;   // how much lawn is left, 1 = untouched, 0 = bare earth
    float loose;   // 0 = firm or raked down, 1 = just dug or tipped out
    float gravel;  // 0 = topsoil, 1 = the gravelly earth from underneath
};

const Ground UNTOUCHED = Ground(0.0, 1.0, 0.0, 0.0);

// How much the picture counts at a spot: all of it near the camera, nothing at the edge of what it holds.
float mapCounts(vec2 xz)
{
    return 1.0 - smoothstep(0.86 * frame.map.x, frame.map.x, distance(xz, frame.camera.xz));
}

Ground asGround(vec4 texel, float counts)
{
    return Ground(texel.r * counts, mix(1.0, texel.g, counts), texel.b, texel.a);
}

// The ground at a spot, straight between the four points round it.
Ground groundAt(vec2 xz)
{
    return asGround(textureLod(earthMap, (xz / MAP_SPACING + 0.5) / MAP_TEXELS, 0.0), mapCounts(xz));
}

// The same, smoothly: a curve through the points round the spot that has no creases at them
// (a cubic B-spline, as four lookups that each blend four points).
Ground smoothGroundAt(vec2 xz)
{
    vec2 at = xz / MAP_SPACING;
    vec2 base = floor(at);
    vec2 f = at - base;
    vec2 f2 = f * f, f3 = f2 * f;
    vec2 w0 = (1.0 - 3.0 * f + 3.0 * f2 - f3) / 6.0;
    vec2 w1 = (4.0 - 6.0 * f2 + 3.0 * f3) / 6.0;
    vec2 w2 = (1.0 + 3.0 * f + 3.0 * f2 - 3.0 * f3) / 6.0;
    vec2 w3 = f3 / 6.0;
    vec2 low = w0 + w1, high = w2 + w3;
    vec2 lowAt = (base - 1.0 + w1 / low + 0.5) / MAP_TEXELS;
    vec2 highAt = (base + 1.0 + w3 / high + 0.5) / MAP_TEXELS;
    vec4 texel =
        (textureLod(earthMap, vec2(lowAt.x, lowAt.y), 0.0) * low.x + textureLod(earthMap, vec2(highAt.x, lowAt.y), 0.0) * high.x) * low.y
        + (textureLod(earthMap, vec2(lowAt.x, highAt.y), 0.0) * low.x + textureLod(earthMap, vec2(highAt.x, highAt.y), 0.0) * high.x) * high.y;
    return asGround(texel, mapCounts(xz));
}

// How steeply the ground rises at a spot: metres up per metre along x and along z.
vec2 groundSlopeAt(vec2 xz)
{
    vec2 uv = (xz / MAP_SPACING + 0.5) / MAP_TEXELS;
    float texel = 1.0 / MAP_TEXELS;
    float east = textureLod(earthMap, uv + vec2(texel, 0.0), 0.0).r, west = textureLod(earthMap, uv - vec2(texel, 0.0), 0.0).r;
    float south = textureLod(earthMap, uv + vec2(0.0, texel), 0.0).r, north = textureLod(earthMap, uv - vec2(0.0, texel), 0.0).r;
    return vec2(east - west, south - north) * (mapCounts(xz) / (2.0 * MAP_SPACING));
}

#endif
