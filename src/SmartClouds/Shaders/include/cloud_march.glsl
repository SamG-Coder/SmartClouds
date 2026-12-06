#ifndef SMARTCLOUDS_CLOUD_MARCH_GLSL
#define SMARTCLOUDS_CLOUD_MARCH_GLSL

#include "frame.glsl"
#include "common.glsl"
#include "atmosphere.glsl"
#include "cloud_density.glsl"
#include "cloud_lighting.glsl"

// Ray-marches the main cloud layer: a shell between two altitudes that curves with the planet,
// so clouds sink towards the horizon the way they do in a real sky.

const int MAX_VIEW_STEPS = 192;

// A ray looking straight up crosses the layer in about this many steps.
const float STEPS_THROUGH_LAYER = 110.0;

// Step length per metre of distance. Growing the step with distance keeps the number of samples
// roughly the same for every view angle and matches the detail a pixel can actually show.
const float STEP_GROWTH = 0.004;

const float MAX_CLOUD_DISTANCE = 250000.0;

struct CloudLayerResult
{
    vec3 scattered;       // light the clouds send towards the camera
    float transmittance;  // fraction of the background still visible through them
    float distance;       // typical distance to the visible cloud (m), for aerial perspective
};

// Finds the part of the ray inside the cloud layer. 'origin' is relative to the planet centre.
bool cloudLayerSegment(vec3 origin, vec3 direction, out float tStart, out float tEnd)
{
    float innerRadius = PLANET_RADIUS + frame.cloudLayer.x;
    float outerRadius = PLANET_RADIUS + frame.cloudLayer.y;
    float originRadius = length(origin);

    vec2 inner = raySphere(origin, direction, innerRadius);
    vec2 outer = raySphere(origin, direction, outerRadius);

    if (originRadius < innerRadius)
    {
        // Below the clouds: they are hidden wherever the ground is in the way.
        if (raySphere(origin, direction, PLANET_RADIUS).x > 0.0)
        {
            return false;
        }

        tStart = inner.y;
        tEnd = outer.y;
    }
    else if (originRadius < outerRadius)
    {
        // Inside the layer: march until the ray leaves through the bottom or the top.
        tStart = 0.0;
        tEnd = inner.x > 0.0 ? inner.x : outer.y;
    }
    else
    {
        // Above the clouds.
        if (outer.x <= 0.0)
        {
            return false;
        }

        tStart = outer.x;
        tEnd = inner.x > 0.0 ? inner.x : outer.y;
    }

    return tEnd > tStart;
}

// Planet-relative point on the ray -> cloud-space position (world x, altitude, world z).
vec3 cloudPosition(vec3 origin, vec3 direction, float t)
{
    vec3 p = origin + direction * t;
    return vec3(frame.cameraPosition.x + p.x, length(p) - PLANET_RADIUS, frame.cameraPosition.z + p.z);
}

// 'jitter' in [0, 1) offsets the samples per pixel, trading banding for fine grain.
CloudLayerResult marchClouds(vec3 origin, vec3 direction, CloudLight light, float jitter)
{
    CloudLayerResult result = CloudLayerResult(vec3(0.0), 1.0, 0.0);

    float tStart;
    float tEnd;
    if (!cloudLayerSegment(origin, direction, tStart, tEnd))
    {
        return result;
    }

    tEnd = min(tEnd, MAX_CLOUD_DISTANCE);

    float minStep = (frame.cloudLayer.y - frame.cloudLayer.x) / STEPS_THROUGH_LAYER;
    float mu = dot(direction, light.sunDirection);

    float t = tStart;
    float weight = 0.0;

    for (int i = 0; i < MAX_VIEW_STEPS && t < tEnd; i++)
    {
        float stepSize = max(minStep, t * STEP_GROWTH);
        float tSample = t + stepSize * jitter;

        vec3 position = cloudPosition(origin, direction, tSample);
        float density = cloudDensity(position, tSample);

        if (density > 0.0)
        {
            float stepTransmittance = exp(-density * frame.cloudLayer.z * stepSize);

            // Share of the final pixel contributed by this step.
            float contribution = result.transmittance * (1.0 - stepTransmittance);
            result.scattered += contribution * cloudRadiance(position, tSample, mu, light);
            result.distance += contribution * tSample;
            weight += contribution;

            result.transmittance *= stepTransmittance;
            if (result.transmittance < 0.005)
            {
                result.transmittance = 0.0;
                break;
            }
        }

        t += stepSize;
    }

    result.distance = weight > 0.0 ? result.distance / weight : tStart;
    return result;
}

// Fraction of light that passes through the cloud layer along a ray (no lighting, fixed steps).
float cloudTransmittance(vec3 origin, vec3 direction)
{
    const int STEPS = 48;

    float tStart;
    float tEnd;
    if (!cloudLayerSegment(origin, direction, tStart, tEnd))
    {
        return 1.0;
    }

    float stepSize = (tEnd - tStart) / float(STEPS);
    float density = 0.0;
    for (int i = 0; i < STEPS; i++)
    {
        float t = tStart + (float(i) + 0.5) * stepSize;
        density += cloudDensity(cloudPosition(origin, direction, t), t);
    }

    return exp(-density * frame.cloudLayer.z * stepSize);
}

#endif
