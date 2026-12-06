#ifndef SMARTROADS_MARKINGS_GLSL
#define SMARTROADS_MARKINGS_GLSL

#include "road_frame.glsl"
#include "road_noise.glsl"

// The painted lines: where they are, how much of the paint is left, and what colour it is.

const vec3 PAINT_NEW = vec3(0.620, 0.620, 0.600);  // road-marking white as it was laid
const vec3 PAINT_OLD = vec3(0.340, 0.338, 0.330);  // ... and grey with years of tyres and dirt
const float PAINT_GREY_BY = 0.7;                   // the wear at which the paint has gone all the way to grey
const float FLAKE_SIZE = 0.034;                    // paint comes off in flakes about this size (m) ...
const float FLAKE_CHIP = 0.002;                    // ... and in specks this size, where single chips have shed it
const float FLAKE_EDGE = 0.06;                     // how gradually a flake's edge gives way

// 1 on a line as it was painted, 0 off it.
float lineAt(vec2 road)
{
    return step(abs(abs(road.x) - frame.lines.x), frame.lines.y);
}

// How much of the paint is left at a spot on a line, 0 to 1: lines wear away in flakes.
float paintLeftAt(vec2 road, float footprint)
{
    float flakes = 0.6 * variationAt(road, FLAKE_SIZE, 4, 4.96, footprint) + 0.4 * variationAt(road, FLAKE_CHIP, 3, 42.9, footprint);
    float gone = mix(-0.2, 0.85, frame.lines.z);
    return smoothstep(gone - FLAKE_EDGE, gone + FLAKE_EDGE, flakes);
}

// The colour of the paint, as worn as the lines are.
vec3 paintAlbedo()
{
    return mix(PAINT_NEW, PAINT_OLD, smoothstep(0.0, PAINT_GREY_BY, frame.lines.z));
}

#endif
