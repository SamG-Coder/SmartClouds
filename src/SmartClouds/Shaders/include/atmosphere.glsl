#ifndef SMARTCLOUDS_ATMOSPHERE_GLSL
#define SMARTCLOUDS_ATMOSPHERE_GLSL

#include "common.glsl"

// Earth's atmosphere:
//   Rayleigh scattering (air molecules)  - makes the sky blue and sunsets red
//   Mie scattering (haze, dust)          - makes the pale glow around the sun and at the horizon
//   Ozone absorption                     - deepens the blue overhead
// Coefficients follow Hillaire, "A Scalable and Production Ready Sky and Atmosphere Rendering
// Technique" (2020). Positions are relative to the planet centre; all distances are metres.

const float PLANET_RADIUS = 6360000.0;
const float ATMOSPHERE_RADIUS = 6460000.0;

const vec3 RAYLEIGH_SCATTERING = vec3(5.802e-6, 13.558e-6, 33.1e-6);
const float RAYLEIGH_SCALE_HEIGHT = 8000.0;

// Haze is set for a clear, dry day (a third of the "standard" hazy atmosphere).
const float MIE_SCATTERING = 1.4e-6;
const float MIE_ABSORPTION = 0.3e-6;
const float MIE_SCALE_HEIGHT = 1200.0;
const float MIE_ANISOTROPY = 0.8;

const vec3 OZONE_ABSORPTION = vec3(0.650e-6, 1.881e-6, 0.085e-6);
const float OZONE_CENTRE = 25000.0;
const float OZONE_HALF_WIDTH = 15000.0;

const vec3 GROUND_ALBEDO = vec3(0.20, 0.19, 0.16);

// Light that has bounced more than once, as a fraction of single scattering spread evenly over
// all directions. A cheap stand-in for a multiple-scattering lookup table.
const float MULTIPLE_SCATTERING = 0.25;

const int SKY_VIEW_STEPS = 32;
const int TRANSMITTANCE_STEPS = 16;

struct AtmosphereSample
{
    vec3 rayleigh;    // Rayleigh scattering coefficient (1/m)
    float mie;        // Mie scattering coefficient (1/m)
    vec3 extinction;  // everything that removes light from a ray (1/m)
};

AtmosphereSample sampleAtmosphere(float altitude)
{
    float rayleighDensity = exp(-altitude / RAYLEIGH_SCALE_HEIGHT);
    float mieDensity = exp(-altitude / MIE_SCALE_HEIGHT);
    float ozoneDensity = max(0.0, 1.0 - abs(altitude - OZONE_CENTRE) / OZONE_HALF_WIDTH);

    AtmosphereSample s;
    s.rayleigh = RAYLEIGH_SCATTERING * rayleighDensity;
    s.mie = MIE_SCATTERING * mieDensity;
    s.extinction = s.rayleigh + (MIE_SCATTERING + MIE_ABSORPTION) * mieDensity + OZONE_ABSORPTION * ozoneDensity;
    return s;
}

float rayleighPhase(float mu)
{
    return 3.0 / (16.0 * PI) * (1.0 + mu * mu);
}

// Cornette-Shanks phase function.
float miePhase(float mu)
{
    float g = MIE_ANISOTROPY;
    float g2 = g * g;
    return 3.0 / (8.0 * PI) * ((1.0 - g2) * (1.0 + mu * mu)) / ((2.0 + g2) * pow(1.0 + g2 - 2.0 * g * mu, 1.5));
}

// Fraction of light that survives the trip from 'origin' out of the atmosphere along 'direction'.
// Zero if the planet is in the way.
vec3 atmosphereTransmittance(vec3 origin, vec3 direction)
{
    if (raySphere(origin, direction, PLANET_RADIUS).x > 0.0)
    {
        return vec3(0.0);
    }

    float tMax = raySphere(origin, direction, ATMOSPHERE_RADIUS).y;
    if (tMax <= 0.0)
    {
        return vec3(1.0);
    }

    vec3 opticalDepth = vec3(0.0);
    for (int i = 0; i < TRANSMITTANCE_STEPS; i++)
    {
        // Quadratic spacing: more samples near the start, where the air is densest.
        float u0 = float(i) / float(TRANSMITTANCE_STEPS);
        float u1 = float(i + 1) / float(TRANSMITTANCE_STEPS);
        float t0 = tMax * u0 * u0;
        float t1 = tMax * u1 * u1;

        vec3 p = origin + direction * (0.5 * (t0 + t1));
        opticalDepth += sampleAtmosphere(length(p) - PLANET_RADIUS).extinction * (t1 - t0);
    }

    return exp(-opticalDepth);
}

// Radiance of the clear sky (no clouds, no sun disc) seen from 'origin' along 'direction'.
// Rays that reach the ground return the sunlit ground seen through the air in between.
vec3 skyRadiance(vec3 origin, vec3 direction, vec3 sunDirection, vec3 sunIlluminance)
{
    vec2 ground = raySphere(origin, direction, PLANET_RADIUS);
    bool hitsGround = ground.x > 0.0;
    float tMax = hitsGround ? ground.x : raySphere(origin, direction, ATMOSPHERE_RADIUS).y;
    if (tMax <= 0.0)
    {
        return vec3(0.0);
    }

    float mu = dot(direction, sunDirection);
    float phaseR = rayleighPhase(mu);
    float phaseM = miePhase(mu);

    vec3 radiance = vec3(0.0);
    vec3 transmittance = vec3(1.0);

    for (int i = 0; i < SKY_VIEW_STEPS; i++)
    {
        float u0 = float(i) / float(SKY_VIEW_STEPS);
        float u1 = float(i + 1) / float(SKY_VIEW_STEPS);
        float t0 = tMax * u0 * u0;
        float t1 = tMax * u1 * u1;
        float stepSize = t1 - t0;

        vec3 p = origin + direction * (0.5 * (t0 + t1));
        AtmosphereSample air = sampleAtmosphere(length(p) - PLANET_RADIUS);
        vec3 sunTransmittance = atmosphereTransmittance(p, sunDirection);

        vec3 single = air.rayleigh * phaseR + air.mie * phaseM;
        vec3 multiple = (air.rayleigh + air.mie) * (MULTIPLE_SCATTERING / (4.0 * PI));
        vec3 inScattered = sunIlluminance * sunTransmittance * (single + multiple);

        // Integrate the in-scattered light over the step analytically (stays stable for long steps).
        vec3 stepTransmittance = exp(-air.extinction * stepSize);
        radiance += transmittance * inScattered * (1.0 - stepTransmittance) / max(air.extinction, vec3(1e-9));
        transmittance *= stepTransmittance;
    }

    if (hitsGround)
    {
        vec3 p = origin + direction * tMax;
        vec3 normal = normalize(p);
        vec3 sunAtGround = sunIlluminance * atmosphereTransmittance(p + normal, sunDirection);
        radiance += transmittance * GROUND_ALBEDO / PI * sunAtGround * max(dot(normal, sunDirection), 0.0);
    }

    return radiance;
}

#endif
