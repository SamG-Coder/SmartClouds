#ifndef SMARTGRASS_FRAME_GLSL
#define SMARTGRASS_FRAME_GLSL

// Per-frame data, set 0 / binding 0, available to every shader.
// Mirrors Rendering/FrameUniforms.cs - keep them in sync, field for field (std140).
// World space is right-handed, +Y up, metres; the ground is the plane y = 0.
layout(set = 0, binding = 0, std140) uniform FrameUniforms
{
    mat4 viewProjection;     // world -> the camera's clip space
    mat4 sunViewProjection;  // world -> the shadow map's clip space

    // Camera
    vec4 cameraPosition;     // xyz = position (m)
    vec4 cameraRight;        // xyz = right,   w = tan(fovY / 2) * aspect
    vec4 cameraUp;           // xyz = up,      w = tan(fovY / 2)
    vec4 cameraForward;      // xyz = forward
    vec4 resolution;         // xy = size in pixels, zw = 1 / size
    vec4 timing;             // x = time (s), z = angle one pixel covers (radians)

    // Light (how much of it there is comes from the sky's maps, see daylight.glsl)
    vec4 sunDirection;       // xyz = unit vector towards the sun
    vec4 groundLight;        // xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side (1/m),
                             // w = 1 if the lawn is drawn, 0 if only the sky is
    vec4 shadow;             // x = 1 / shadow map size, y = distance at which shadows start to fade (m), z = where they are gone (m)

    // Wind
    vec4 wind;               // xy = unit direction the wind blows towards, z = speed (m/s), w = gustiness, 0 to 1
    vec4 windDrift;          // xy = how far the gusts have travelled (m)

    // Lawn
    vec4 lawn;               // x = vitality, y = cover, z = patchiness, w = lawn map tile (m)
    vec4 growth;             // x = blade length (m), y = thatch, z = weeds, w = size of a tuft cell (m)
    vec4 detail;             // distances from the camera (m): x = where plants start to thin out, y = where the last are gone,
                             //                                z = where thatch starts to thin out, w = where the last is gone

    // Paving
    vec4 paved;              // the strip of ground the lawn leaves bare: xy = a point on its centre line (m), zw = unit vector along it
    vec4 pavedSize;          // x = half the strip's width (m); 0 if there is no strip
} frame;

// How far a spot on the ground (x, z) is from the paved strip, in metres: negative on the strip,
// where there is no lawn, positive on the lawn.
float beyondPaving(vec2 ground)
{
    vec2 from = ground - frame.paved.xy;
    return abs(from.x * frame.paved.w - from.y * frame.paved.z) - frame.pavedSize.x;
}

#endif
