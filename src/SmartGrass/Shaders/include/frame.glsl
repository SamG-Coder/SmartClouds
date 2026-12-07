#ifndef SMARTGRASS_FRAME_GLSL
#define SMARTGRASS_FRAME_GLSL

// Per-frame data, set 0 / binding 0, available to every shader.
// Mirrors Rendering/FrameUniforms.cs - keep them in sync, field for field (std140).
// World space is right-handed, +Y up, metres; the ground is the plane y = 0, unless the lawn is
// handed land (land.glsl).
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
    vec4 paved[6];           // the strips of ground the lawn leaves bare (see paving.glsl), each as xy = unit vector across it,
                             // z = where its middle is along that vector (m), w = half its width (m); all zero where there is none
    vec4 patching;           // x = how many patches of ground the lawn leaves bare besides; and of the picture of worked ground
                             // (worked.glsl): y = how far from the camera it is to be believed (m), 0 if nowhere,
                             // z = 1 / the metres it repeats over, w = half a texel of it
    vec4 patches[64];        // those patches, two entries each: first xy = its middle (m), zw = unit vector along it; then
                             // xy = half its size along that vector and across it (m)

    // The shade of solid things (shared/solid_shade.glsl)
    mat4 shadeToMap;         // world -> the clip space of its map
    vec4 shade;              // x = 1 / the map's size in texels, y = metres a texel covers, z = how far it reaches (m),
                             // w = 0 if nothing casts shade
    vec4 shadeMiddle;        // xy = middle of the ground the map covers (m)

    // The land the lawn grows on (land.glsl)
    vec4 land;               // x = 1 if the ground has a shape (land), 0 if it is level lawn; y = samples along a square's side;
                             // z = how many squares; w = the highest the ground stands (m)
    vec4 landLevels[16];     // each square: xy = its first sample's place in the world's grid at its spacing, z = the spacing (m),
                             // w = 1 if it holds anything
} frame;

#endif
