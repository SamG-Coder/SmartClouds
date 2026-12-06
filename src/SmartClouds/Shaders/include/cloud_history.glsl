#ifndef SMARTCLOUDS_CLOUD_HISTORY_GLSL
#define SMARTCLOUDS_CLOUD_HISTORY_GLSL

#include "frame.glsl"
#include "common.glsl"
#include "atmosphere.glsl"

// Averaging the path-traced cloud layer over frames.
//
// A new frame is blended into the image accumulated so far. Clouds drift and the camera turns, so
// "the same piece of cloud" is at a different place on screen each frame: before blending, each
// pixel works out where its cloud was a frame ago and reads the history there (reprojection).
// How much the new frame counts is decided on the CPU (Rendering/TemporalAccumulation.cs).

// Set 2, binding 2: the previous frame's accumulated cloud layer. Must match CloudPathTracePass.cs.
layout(set = 2, binding = 2) uniform sampler2D cloudHistory;

// Cloud is assumed to sit at this fraction of the layer's height when working out where it was.
// Most cloud is near the base, and an error here only shifts the lookup by a fraction of a pixel.
const float HISTORY_HEIGHT = 0.15;

// True if neither the camera nor the clouds moved since the previous frame.
bool nothingMoved()
{
    return frame.cloudMotion.xyz == vec3(0.0)
        && frame.previousCameraPosition.xyz == frame.cameraPosition.xyz
        && frame.previousCameraForward.xyz == frame.cameraForward.xyz
        && frame.previousCameraRight == frame.cameraRight
        && frame.previousCameraUp == frame.cameraUp;
}

// Screen position (0..1) at which the cloud seen along 'direction' appeared in the previous frame.
// Returns false if it was off screen or cannot be determined.
bool previousScreenPosition(vec3 origin, vec3 direction, out vec2 uv)
{
    uv = vec2(0.0);

    float radius = PLANET_RADIUS + mix(frame.cloudLayer.x, frame.cloudLayer.y, HISTORY_HEIGHT);
    if (length(origin) >= radius)
    {
        return false; // only worked out for a camera below the clouds
    }

    // Where the ray meets that altitude, then where that parcel of cloud was one frame earlier,
    // measured from the previous camera position.
    vec3 hit = origin + direction * raySphere(origin, direction, radius).y;
    vec2 offset = hit.xz + frame.cameraPosition.xz - frame.cloudMotion.xz - frame.previousCameraPosition.xz;

    float height = sqrt(max(radius * radius - dot(offset, offset), 0.0));
    float previousCameraHeight = PLANET_RADIUS + max(frame.previousCameraPosition.y, 1.0);
    vec3 toCloud = normalize(vec3(offset.x, height - previousCameraHeight, offset.y));

    float ahead = dot(toCloud, frame.previousCameraForward.xyz);
    if (ahead <= 0.0)
    {
        return false;
    }

    vec2 ndc = vec2(
        dot(toCloud, frame.previousCameraRight.xyz) / (ahead * frame.previousCameraRight.w),
        -dot(toCloud, frame.previousCameraUp.xyz) / (ahead * frame.previousCameraUp.w));
    uv = ndc * 0.5 + 0.5;
    return all(greaterThanEqual(uv, vec2(0.0))) && all(lessThanEqual(uv, vec2(1.0)));
}

// Blends this frame's cloud layer into the accumulated one.
vec4 accumulateCloudLayer(vec4 current, vec3 origin, vec3 direction)
{
    float weight = frame.temporal.x;
    if (weight >= 1.0)
    {
        return current; // no usable history
    }

    if (nothingMoved())
    {
        // Exactly the same pixel: read it without filtering so repeated blending cannot blur it.
        return mix(texelFetch(cloudHistory, ivec2(gl_FragCoord.xy), 0), current, weight);
    }

    vec2 uv;
    if (!previousScreenPosition(origin, direction, uv))
    {
        return current;
    }

    return mix(textureLod(cloudHistory, uv, 0.0), current, weight);
}

#endif
