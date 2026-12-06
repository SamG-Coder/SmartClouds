#ifndef SMARTROADS_CONCRETE_GLSL
#define SMARTROADS_CONCRETE_GLSL

#include "road_light.glsl"
#include "road_noise.glsl"
#include "road_materials.glsl"

// The street's concrete: kerbs and channels. (The footpaths are in footpath.glsl.) What concrete
// is - its colour, its weathering, the slabs it is laid in - is in shared/concrete_surface.glsl,
// common to every module that draws any.

#include "shared/concrete_surface.glsl"

// ---- Kerb and channel ----
const float KERB_LENGTH = 2.4;       // a joint every so many metres
const float KERB_JOINT = 0.003;      // half the width of a joint (m)
const float WATER_LINE = 0.07;       // the strip along the foot of the kerb that the rain runs down, and stains (m)
const float TAR_EDGE = 0.006;        // half the width of the black edge the asphalt leaves on the channel (m)
const float TAR_EDGE_DARK = 0.55;    // how much darker it is

// The light a matt, slightly weathered hard surface - concrete, brick - sends towards the camera.
vec3 hardSurfaceRadiance(vec3 albedo, vec3 normal, vec3 view, float shine, RoadLight light)
{
    float skySeen = skyFacing(normal);
    return albedo * LIGHT_CORRECTION * (light.sun * max(dot(normal, frame.sun.xyz), 0.0) + light.sky * skySeen)
         + mirroredLight(normal, view, shine, light, 1.0, skySeen);
}

// across   metres from the foot of the kerb, measured along the concrete: negative on the channel, positive up the kerb
// along    metres along the road
// side     -1 for one side of the road, +1 for the other: the two kerbs are not alike
// normal   of the surface there, in the road's frame
vec3 kerbRadiance(float across, float along, float side, vec3 normal, vec3 view, RoadLight light, float footprint)
{
    vec2 spot = vec2(across + (side < 0.0 ? 0.0 : 91.7), along);
    vec3 albedo = concreteAlbedo(spot, footprint);

    // Where the rain runs: a darker line along the foot of the kerb, streaky along its length.
    float inWater = 1.0 - smoothstep(0.0, WATER_LINE, abs(across + 0.02));
    albedo *= 1.0 - inWater * (0.22 + 0.25 * variationAt(vec2(spot.x * 3.0, along), 0.106, 4, 4.96, footprint));

    // Thin dark things: the black edge the asphalt leaves on the channel, the joints between one
    // length of kerb and the next, and spots. From far away each is only as dark as the share
    // of a pixel it covers.
    albedo *= 1.0 - TAR_EDGE_DARK * lineCover(across + frame.edges.x - TAR_EDGE, TAR_EDGE, footprint);

    float fromJoint = (fract(along / KERB_LENGTH + 0.5) - 0.5) * KERB_LENGTH;
    albedo *= 1.0 - JOINT_DARK * lineCover(fromJoint, KERB_JOINT, footprint);
    albedo *= darkSpots(spot, footprint);

    return hardSurfaceRadiance(albedo, normal, view, SHINE_CONCRETE, light);
}

#endif
