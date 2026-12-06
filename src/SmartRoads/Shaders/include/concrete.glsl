#ifndef SMARTROADS_CONCRETE_GLSL
#define SMARTROADS_CONCRETE_GLSL

#include "road_light.glsl"
#include "surface.glsl"

// The kerbs and the channels at their feet: cast concrete, some years old.

const vec3 CONCRETE = vec3(0.300, 0.302, 0.300);  // weathered; the light correction of asphalt.glsl is in it
const float KERB_LENGTH = 2.4;       // a joint every so many metres
const float KERB_JOINT = 0.003;      // half the width of a joint (m)
const float SAND_GRAIN = 0.0016;     // size of the grains of sand that show on the surface (m)
const float WATER_LINE = 0.07;       // the strip along the foot of the kerb that the rain runs down, and stains (m)
const float GUM_SPACING = 0.9;       // old chewing gum and the like: at most one dark spot to a square this size (m)

// across  metres from the foot of the kerb, measured along the concrete: negative on the channel, positive up the kerb
// along   metres along the road
// normal  of the surface there, in the road's frame
vec3 kerbRadiance(float across, float along, vec3 normal, vec3 view, vec3 sun, RoadLight light, float footprint)
{
    vec2 spot = vec2(across, along);

    // Weathering, a metre or two across, and mottling at hand size.
    float stains = broadAt(spot, 5.0);
    float mottle = mediumAt(spot, 0.6);
    vec3 albedo = CONCRETE * (0.80 + 0.26 * stains) * (0.92 + 0.16 * mottle);

    // Sand in the surface, while it is big enough to see.
    float sandSeen = 1.0 - smoothstep(0.3, 1.0, footprint / SAND_GRAIN);
    albedo *= 1.0 + (roadNoiseAt(spot, SAND_GRAIN * 64.0).a + roadNoiseAt(spot.yx + 0.31, SAND_GRAIN * 23.0).g - 1.0) * 0.55 * sandSeen;

    // Where the rain runs: a darker line along the foot of the kerb, streaky along its length.
    float inWater = 1.0 - smoothstep(0.0, WATER_LINE, abs(across + 0.02));
    albedo *= 1.0 - inWater * (0.22 + 0.25 * mediumAt(vec2(across * 3.0, along), 1.7));

    // The top of the kerb weathers darker along its edges, and the asphalt leaves a black edge on the channel.
    albedo *= 1.0 - 0.20 * smoothstep(0.75, 1.0, fineAt(spot, 0.9) + 0.25 * stains);
    albedo *= mix(0.45, 1.0, smoothstep(0.0, 0.012 + footprint, across + frame.lines.w));

    // Dark spots.
    ivec2 square = ivec2(floor(spot / GUM_SPACING));
    uint state = cellSeed(square, 41u);
    if (nextRandom(state) < 0.35)
    {
        vec2 at = (vec2(square) + vec2(nextRandom(state), nextRandom(state))) * GUM_SPACING;
        float size = mix(0.008, 0.022, nextRandom(state));
        albedo *= mix(0.30, 1.0, smoothstep(size * 0.7, size + footprint, distance(spot, at)));
    }

    // Joints between one length of kerb and the next.
    float fromJoint = abs(fract(along / KERB_LENGTH + 0.5) - 0.5) * KERB_LENGTH;
    albedo *= mix(0.25, 1.0, smoothstep(KERB_JOINT * 0.5, KERB_JOINT + footprint, fromJoint));

    vec3 skyFrom = normalize(vec3(sun.x, 0.0, sun.z) * 0.6 + vec3(0.0, 1.0, 0.0));
    float skySeen = (0.5 + 0.5 * dot(normal, skyFrom)) / (0.5 + 0.5 * skyFrom.y);
    return albedo * (light.sun * max(dot(normal, sun), 0.0) + light.sky * skySeen) + light.sky * skySeen * 0.03;
}

#endif
