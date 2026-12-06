#ifndef SMARTCLOUDS_FRAME_GLSL
#define SMARTCLOUDS_FRAME_GLSL

// Per-frame data, set 0 / binding 0, available to every shader.
// Mirrors Rendering/FrameUniforms.cs (SceneUniforms followed by TemporalUniforms) - keep them in
// sync, field for field (std140, vec4 members only).
layout(set = 0, binding = 0, std140) uniform FrameUniforms
{
    // ---- Scene: what the sky looks like right now ----

    // Camera
    vec4 cameraPosition;  // xyz = position (m)
    vec4 cameraRight;     // xyz = right,   w = tan(fovY / 2) * aspect
    vec4 cameraUp;        // xyz = up,      w = tan(fovY / 2)
    vec4 cameraForward;   // xyz = forward
    vec4 resolution;      // xy = size in pixels, zw = 1 / size
    vec4 timing;          // x = simulation time (s)

    // Sun
    vec4 sunDirection;    // xyz = unit vector towards the sun
    vec4 sunIlluminance;  // rgb = sunlight above the atmosphere

    // Main cloud layer
    vec4 cloudLayer;      // x = base altitude (m), y = top altitude (m), z = extinction at full density (1/m), w = erosion strength
    vec4 cloudNoise;      // x = shape noise tile (m), y = detail noise tile (m), z = detail distortion (m)
    vec4 shapeDrift;      // xyz = offset of the shape noise (m)
    vec4 detailDrift;     // xyz = offset of the detail noise (m)

    // Weather map
    vec4 weather;         // x = coverage, y = cloud type, z = map tile (m)
    vec4 coverageDrift;   // xy = offset of coverage field A, zw = offset of coverage field B (map tiles)

    // High cloud layer
    vec4 highClouds;      // x = altitude (m), y = cirrus amount, z = ripple amount, w = pattern tile (m)
    vec4 highDrift;       // xy = offset of the high cloud pattern (m)

    // Ground light maps (see ground_light.comp)
    vec4 groundLight;     // xy = world position of the maps' centre (m), z = length of their side (m)

    // ---- Temporal: how this frame relates to the previous one ----

    vec4 previousCameraPosition;  // as cameraPosition, one frame ago
    vec4 previousCameraRight;
    vec4 previousCameraUp;
    vec4 previousCameraForward;
    vec4 cloudMotion;     // xyz = how far the clouds have moved since the previous frame (m)
    vec4 temporal;        // x = weight of this frame in the accumulated image (1 = no usable history), y = frame number
} frame;

#endif
