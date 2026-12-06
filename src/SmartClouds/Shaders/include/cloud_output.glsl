#ifndef SMARTCLOUDS_CLOUD_OUTPUT_GLSL
#define SMARTCLOUDS_CLOUD_OUTPUT_GLSL

#include "common.glsl"
#include "atmosphere.glsl"

// The format in which a cloud layer is handed to composite.frag:
//   rgb = light arriving at the camera from the layer
//   a   = fraction of whatever is behind the layer that is still visible
// so that compositing is simply: colour = background * a + rgb.
//
// Packing a layer also puts the AIR in front of it: the air between the camera and a cloud dims
// the cloud a little and adds blue sky light of its own. That light is what tints the shaded,
// grey parts of a cloud blue-grey, and what makes distant clouds fade into the horizon.

// Samples of the air taken in front of the cloud and beyond it.
const int AIR_STEPS_TO_CLOUD = 4;
const int AIR_STEPS_BEYOND = 8;

// Scattering optical depth of the air (molecules + haze) along the ray between two distances.
vec3 airScatteringDepth(vec3 origin, vec3 direction, float tStart, float tEnd, int steps)
{
    vec3 depth = vec3(0.0);
    for (int i = 0; i < steps; i++)
    {
        // Quadratic spacing: more samples near the start, where the air usually is densest.
        float u0 = float(i) / float(steps);
        float u1 = float(i + 1) / float(steps);
        float t0 = mix(tStart, tEnd, u0 * u0);
        float t1 = mix(tStart, tEnd, u1 * u1);

        AtmosphereSample air = sampleAtmosphere(length(origin + direction * (0.5 * (t0 + t1))) - PLANET_RADIUS);
        depth += (air.rayleigh + air.mie) * (t1 - t0);
    }
    return depth;
}

// 'scattered' is the light the clouds send towards the camera, 'transmittance' what they let
// through and 'distance' how far away they are along the ray from 'origin' (relative to the planet
// centre). 'clearSky' is the sky's radiance along the same ray with no cloud at all.
vec4 packCloudLayer(vec3 scattered, float transmittance, float distance, vec3 clearSky, vec3 origin, vec3 direction)
{
    if (transmittance >= 1.0)
    {
        return vec4(0.0, 0.0, 0.0, 1.0); // no cloud on this ray
    }

    float ground = raySphere(origin, direction, PLANET_RADIUS).x;
    float rayEnd = ground > 0.0 ? ground : raySphere(origin, direction, ATMOSPHERE_RADIUS).y;
    distance = min(distance, rayEnd);

    vec3 airInFront = exp(-airScatteringDepth(origin, direction, 0.0, distance, AIR_STEPS_TO_CLOUD));
    vec3 airBeyond = exp(-airScatteringDepth(origin, direction, distance, rayEnd, AIR_STEPS_BEYOND));

    // The clear sky's light is scattered towards the camera all along the ray. The share that
    // comes from in front of the cloud is the share of the ray's scattering that happens there.
    // Looking up, the air is thin enough that this is a large part of the sky's blue even for a
    // cloud only a few kilometres away.
    vec3 skyInFront = clearSky * (1.0 - airInFront) / max(1.0 - airInFront * airBeyond, 1e-5);

    return vec4(airInFront * scattered + skyInFront * (1.0 - transmittance), transmittance);
}

#endif
