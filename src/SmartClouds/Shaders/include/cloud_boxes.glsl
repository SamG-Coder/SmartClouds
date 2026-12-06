#ifndef SMARTCLOUDS_CLOUD_BOXES_GLSL
#define SMARTCLOUDS_CLOUD_BOXES_GLSL

#include "frame.glsl"
#include "cloud_density.glsl"

// Hardware ray tracing for the clouds. The sky's cloudy regions are wrapped in boxes
// (cloud_boxes.comp) held in an acceleration structure. Tracing a ray through it returns the
// boxes the ray crosses, so the cloud density is only ever sampled where cloud can exist: clear
// sky between and around clouds costs nothing, however far the ray travels.
//
// Rays here are in cloud space: (world x, altitude, world z) in metres. The shader that includes
// this file must enable GL_EXT_ray_query.

// Set 2, bindings 0 and 1: must match Rendering/Passes/CloudPathTracePass.cs.
layout(set = 2, binding = 0) uniform accelerationStructureEXT cloudBoxScene;

struct CloudBox
{
    float minX, minY, minZ;
    float maxX, maxY, maxZ;
};
layout(set = 2, binding = 1, std430) readonly buffer CloudBoxes
{
    CloudBox boxes[];
} cloudBoxes;

// The most boxes a ray is followed through when the order matters (see sampleCloudCollision).
const int MAX_ORDERED_BOXES = 24;

// Shadow rays sample finely next to their origin and ever more coarsely further away.
const float SHADOW_MIN_STEP = 24.0;
const float SHADOW_STEP_GROWTH = 0.2;
const float SHADOW_MAX_STEP = 500.0;

// Box space is cloud space divided by the weather tile (see cloud_boxes.comp). The weather
// repeats every tile, so the origin can be moved into the central tile without changing anything;
// the box scene then only has to cover a fixed number of tiles around it.
vec3 toBoxSpace(vec3 position)
{
    vec3 p = position / frame.weather.z;
    p.xz = fract(p.xz);
    return p;
}

// Where a ray enters and leaves a box, as distances in metres (x = enter, y = leave).
// The ray is given in the box's own space, as the ray query reports it.
vec2 boxSpan(int boxIndex, vec3 rayOrigin, vec3 rayDirection)
{
    CloudBox box = cloudBoxes.boxes[boxIndex];
    vec3 inverse = 1.0 / mix(rayDirection, vec3(1e-9), lessThan(abs(rayDirection), vec3(1e-9)));
    vec3 a = (vec3(box.minX, box.minY, box.minZ) - rayOrigin) * inverse;
    vec3 b = (vec3(box.maxX, box.maxY, box.maxZ) - rayOrigin) * inverse;
    vec3 near = min(a, b);
    vec3 far = max(a, b);
    return vec2(max(max(near.x, near.y), near.z), min(min(far.x, far.y), far.z)) * frame.weather.z;
}

// Amount of cloud along a ray: density integrated over distance, up to 'maxDistance' metres.
// Multiply by an extinction to get optical depth. The order boxes are visited in does not matter
// for a sum, so every box is handled as the hardware reports it. Stops early once the sum
// exceeds 'enough'.
float cloudAmountAlong(vec3 origin, vec3 direction, float maxDistance, float enough, float viewDistance, float jitter)
{
    float amount = 0.0;

    rayQueryEXT query;
    rayQueryInitializeEXT(
        query, cloudBoxScene, gl_RayFlagsNoneEXT, 0xFF,
        toBoxSpace(origin), 0.0, direction, maxDistance / frame.weather.z);

    while (rayQueryProceedEXT(query))
    {
        if (rayQueryGetIntersectionTypeEXT(query, false) != gl_RayQueryCandidateIntersectionAABBEXT)
        {
            continue;
        }

        vec2 span = boxSpan(
            rayQueryGetIntersectionPrimitiveIndexEXT(query, false),
            rayQueryGetIntersectionObjectRayOriginEXT(query, false),
            rayQueryGetIntersectionObjectRayDirectionEXT(query, false));
        span = vec2(max(span.x, 0.0), min(span.y, maxDistance));
        if (span.y <= span.x)
        {
            continue;
        }

        float stepSize = clamp(span.x * SHADOW_STEP_GROWTH, SHADOW_MIN_STEP, SHADOW_MAX_STEP);
        int steps = int(ceil((span.y - span.x) / stepSize));
        stepSize = (span.y - span.x) / float(steps);
        for (int i = 0; i < steps; i++)
        {
            float t = span.x + (float(i) + jitter) * stepSize;
            amount += cloudDensity(origin + direction * t, viewDistance) * stepSize;
        }

        if (amount > enough)
        {
            rayQueryTerminateEXT(query);
            break;
        }
    }

    return amount;
}

// Follows a ray until the amount of cloud it has passed through reaches 'targetAmount' and
// returns how far that is, or -1 if the ray gets out of the clouds first (within 'maxDistance').
// Here the order does matter, so the boxes are collected first and then walked front to back.
float sampleCloudCollision(
    vec3 origin, vec3 direction, float maxDistance, float targetAmount, float stepSize, float viewDistance, float jitter)
{
    vec2 spans[MAX_ORDERED_BOXES];
    int count = 0;

    rayQueryEXT query;
    rayQueryInitializeEXT(
        query, cloudBoxScene, gl_RayFlagsNoneEXT, 0xFF,
        toBoxSpace(origin), 0.0, direction, maxDistance / frame.weather.z);

    while (rayQueryProceedEXT(query))
    {
        if (rayQueryGetIntersectionTypeEXT(query, false) != gl_RayQueryCandidateIntersectionAABBEXT)
        {
            continue;
        }

        vec2 span = boxSpan(
            rayQueryGetIntersectionPrimitiveIndexEXT(query, false),
            rayQueryGetIntersectionObjectRayOriginEXT(query, false),
            rayQueryGetIntersectionObjectRayDirectionEXT(query, false));
        span = vec2(max(span.x, 0.0), min(span.y, maxDistance));
        if (span.y <= span.x)
        {
            continue;
        }

        // Insertion sort by entry distance; if the list is full the farthest box is dropped.
        int slot = min(count, MAX_ORDERED_BOXES - 1);
        if (count == MAX_ORDERED_BOXES && spans[slot].x <= span.x)
        {
            continue;
        }

        while (slot > 0 && spans[slot - 1].x > span.x)
        {
            spans[slot] = spans[slot - 1];
            slot--;
        }

        spans[slot] = span;
        count = min(count + 1, MAX_ORDERED_BOXES);
    }

    float amount = 0.0;
    for (int i = 0; i < count; i++)
    {
        int steps = int(ceil((spans[i].y - spans[i].x) / stepSize));
        float boxStep = (spans[i].y - spans[i].x) / float(steps);
        for (int s = 0; s < steps; s++)
        {
            float t = spans[i].x + (float(s) + jitter) * boxStep;
            float density = cloudDensity(origin + direction * t, viewDistance);
            float stepAmount = density * boxStep;
            if (amount + stepAmount >= targetAmount)
            {
                // The target is reached somewhere inside this step.
                float into = (targetAmount - amount) / max(density, 1e-6);
                return spans[i].x + float(s) * boxStep + clamp(into, 0.0, boxStep);
            }

            amount += stepAmount;
        }
    }

    return -1.0;
}

#endif
