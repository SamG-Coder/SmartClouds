#ifndef SMARTROADS_CONCRETE_GLSL
#define SMARTROADS_CONCRETE_GLSL

#include "road_light.glsl"
#include "road_noise.glsl"
#include "road_materials.glsl"

// The kerbs and the channels at their feet: cast concrete, some years old.

const vec3 CONCRETE = vec3(0.308, 0.305, 0.294);
const float SHINE_CONCRETE = 6.0;    // how tight a highlight it makes: none to speak of
const float WEATHERED = 0.26;        // how much lighter and darker the weather has left it, in patches a metre or two across ...
const float WEATHER_PATCH = 1.25;    // ... of this size (m)
const float MOTTLED = 0.16;          // ... and at the size of a hand
const float MOTTLE_SIZE = 0.0375;
const float SAND_GRAIN = 0.0016;     // size of the grains of sand that show on the surface (m)
const float SANDY = 0.55;            // how strongly they show
const float KERB_LENGTH = 2.4;       // a joint every so many metres
const float KERB_JOINT = 0.003;      // half the width of a joint (m)
const float JOINT_DARK = 0.75;       // how much darker a joint is than the concrete either side
const float WATER_LINE = 0.07;       // the strip along the foot of the kerb that the rain runs down, and stains (m)
const float TAR_EDGE = 0.006;        // half the width of the black edge the asphalt leaves on the channel (m)
const float TAR_EDGE_DARK = 0.55;    // how much darker it is
const float GUM_SPACING = 0.9;       // old chewing gum and the like: at most one dark spot to a square this size (m)
const float GUM_CHANCE = 0.35;
const float GUM_DARK = 0.70;         // how much darker a spot is

// across   metres from the foot of the kerb, measured along the concrete: negative on the channel, positive up the kerb
// along    metres along the road
// side     -1 for one side of the road, +1 for the other: the two kerbs are not alike
// normal   of the surface there, in the road's frame
vec3 kerbRadiance(float across, float along, float side, vec3 normal, vec3 view, RoadLight light, float footprint)
{
    vec2 spot = vec2(across + (side < 0.0 ? 0.0 : 91.7), along);

    // Weathering, and mottling at hand size.
    float weather = variationAt(spot, WEATHER_PATCH, 5, 0.0, footprint);
    float mottle = variationAt(spot, MOTTLE_SIZE, 4, 4.96, footprint);
    vec3 albedo = CONCRETE * (1.0 + (weather - 0.75) * WEATHERED) * (1.0 + (mottle - 0.5) * MOTTLED);

    // Sand in the surface, while it is big enough to see.
    albedo *= 1.0 + speckAt(spot, SAND_GRAIN) * 0.45 * SANDY * seenAt(footprint, SAND_GRAIN);

    // Where the rain runs: a darker line along the foot of the kerb, streaky along its length.
    float inWater = 1.0 - smoothstep(0.0, WATER_LINE, abs(across + 0.02));
    albedo *= 1.0 - inWater * (0.22 + 0.25 * variationAt(vec2(spot.x * 3.0, along), 0.106, 4, 4.96, footprint));

    // The top of the kerb weathers darker in places.
    albedo *= 1.0 - 0.20 * smoothstep(0.75, 1.0, variationAt(spot, 0.014, 3, 42.9, footprint) + 0.25 * weather);

    // Thin dark things: the black edge the asphalt leaves on the channel, the joints between one
    // length of kerb and the next, and spots. From far away each is only as dark as the share
    // of a pixel it covers.
    albedo *= 1.0 - TAR_EDGE_DARK * lineCover(across + frame.edges.x - TAR_EDGE, TAR_EDGE, footprint);

    float fromJoint = (fract(along / KERB_LENGTH + 0.5) - 0.5) * KERB_LENGTH;
    albedo *= 1.0 - JOINT_DARK * lineCover(fromJoint, KERB_JOINT, footprint);

    ivec2 square = ivec2(floor(spot / GUM_SPACING));
    uint seed = cellSeed(square, 41u);
    if (nextRandom(seed) < GUM_CHANCE)
    {
        vec2 at = (vec2(square) + vec2(nextRandom(seed), nextRandom(seed))) * GUM_SPACING;
        float radius = mix(0.008, 0.022, nextRandom(seed));
        albedo *= 1.0 - GUM_DARK * lineCover(distance(spot, at), radius, footprint) * min(1.0, 2.0 * radius / footprint);
    }

    albedo *= LIGHT_CORRECTION;
    float skySeen = skyFacing(normal);
    return albedo * (light.sun * max(dot(normal, frame.sun.xyz), 0.0) + light.sky * skySeen)
         + mirroredLight(normal, view, SHINE_CONCRETE, light, 1.0, skySeen);
}

#endif
