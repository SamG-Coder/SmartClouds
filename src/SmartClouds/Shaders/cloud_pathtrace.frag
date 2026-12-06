#version 460
#extension GL_GOOGLE_include_directive : require
#extension GL_EXT_ray_query : require

// PATH-TRACED cloud integrator: the quality alternative to cloud_march.frag.
//
// For each pixel:
//   1. march the view ray through the cloud layer to find how much of the background shows
//      through, and pick the point(s) the pixel "sees" in the cloud
//   2. from each of those points, follow light through the cloud bounce by bounce
//      (include/cloud_scattering.glsl), using hardware ray queries to skip empty sky
//      (include/cloud_boxes.glsl)
//   3. blend the noisy result into the image accumulated over previous frames
//      (include/cloud_history.glsl)
// Writes the main cloud layer; composite.frag adds the sky.

#include "include/cloud_resources.glsl"
#include "include/cloud_frame_inputs.glsl"
#include "include/sky_view.glsl"
#include "include/cloud_march.glsl"
#include "include/cloud_output.glsl"
#include "include/random.glsl"
#include "include/cloud_scattering.glsl"
#include "include/cloud_history.glsl"

layout(location = 0) out vec4 outCloudLayer;

// Light paths started per pixel each frame. More paths = less noise for proportionally more work.
const int PATHS_PER_PIXEL = 2;

// A single path can occasionally return an absurdly bright value; left alone it would stay
// visible in the average for many frames.
const float MAX_PATH_RADIANCE = 400.0;

// Marches the view ray like the fast renderer does, but without lighting. Returns how much of the
// background remains visible and the typical distance to the cloud, and picks one point per path:
// each step is chosen with a probability equal to its share of what the pixel shows.
void marchViewRay(
    vec3 origin, vec3 direction, inout uint random,
    out float transmittance, out float distance,
    out vec3 pathStart[PATHS_PER_PIXEL], out float pathDistance[PATHS_PER_PIXEL])
{
    transmittance = 1.0;
    distance = 0.0;
    for (int p = 0; p < PATHS_PER_PIXEL; p++)
    {
        pathStart[p] = vec3(0.0);
        pathDistance[p] = 0.0;
    }

    float tStart;
    float tEnd;
    if (!cloudLayerSegment(origin, direction, tStart, tEnd))
    {
        return;
    }

    tEnd = min(tEnd, MAX_CLOUD_DISTANCE);

    float minStep = (frame.cloudLayer.y - frame.cloudLayer.x) / STEPS_THROUGH_LAYER;
    float jitter = randomFloat(random);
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
            float contribution = transmittance * (1.0 - stepTransmittance);
            weight += contribution;
            distance += contribution * tSample;

            // Reservoir sampling: replacing the pick with probability contribution / total so far
            // leaves every step chosen in proportion to its contribution.
            for (int p = 0; p < PATHS_PER_PIXEL; p++)
            {
                if (randomFloat(random) * weight < contribution)
                {
                    pathStart[p] = position;
                    pathDistance[p] = tSample;
                }
            }

            transmittance *= stepTransmittance;
            if (transmittance < 0.005)
            {
                transmittance = 0.0;
                break;
            }
        }

        t += stepSize;
    }

    distance = weight > 0.0 ? distance / weight : tStart;
}

void main()
{
    vec3 origin = cameraPlanetPosition();
    CloudLight light = frameCloudLight();
    uint random = randomSeed(ivec2(gl_FragCoord.xy), uint(frame.temporal.y));

    // Each frame looks through a slightly different point of the pixel. Averaged over frames this
    // smooths edges and recovers detail finer than the (reduced) resolution of the cloud target.
    vec2 pixelSize = 1.0 / vec2(textureSize(cloudHistory, 0));
    vec2 jitter = vec2(randomFloat(random), randomFloat(random)) - 0.5;
    vec3 direction = viewDirection(inUv + jitter * pixelSize);

    float transmittance;
    float distance;
    vec3 pathStart[PATHS_PER_PIXEL];
    float pathDistance[PATHS_PER_PIXEL];
    marchViewRay(origin, direction, random, transmittance, distance, pathStart, pathDistance);

    vec3 scattered = vec3(0.0);
    if (transmittance < 1.0)
    {
        for (int p = 0; p < PATHS_PER_PIXEL; p++)
        {
            vec3 path = scatteredLight(pathStart[p], direction, pathDistance[p], light, random);
            scattered += min(path, vec3(MAX_PATH_RADIANCE));
        }

        // The paths estimate the light per unit of cloud the pixel sees; scale by how much it sees.
        scattered *= (1.0 - transmittance) / float(PATHS_PER_PIXEL);
    }

    vec3 clearSky = textureLod(skyView, skyViewUv(direction), 0.0).rgb;
    vec4 current = packCloudLayer(scattered, transmittance, distance, clearSky, origin, direction);
    if (any(isnan(current)) || any(isinf(current)))
    {
        current = vec4(0.0, 0.0, 0.0, 1.0);
    }

    // The history is looked up through the centre of the pixel, not the jittered point.
    outCloudLayer = accumulateCloudLayer(current, origin, viewDirection(inUv));
}
