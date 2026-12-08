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
    vec4 timing;             // x = time (s), y = 1 if everything is drawn in full detail (no stand-ins), z = angle one pixel covers (radians),
                             // w = 1 once the swatches of every kind of ground are made (ground.glsl)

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

    uvec4 flatCover;         // what covers level ground, packed (land.glsl): the lawn's settings, or the kind a swatch is made of
    vec4 bake;               // x = 1 while a swatch is drawn (straight down, without perspective), y = half the side of the square (m)

    // The far tiles (Rendering/FarTiles.cs, far_tiles.glsl)
    vec4 capture;            // while a far tile's picture is drawn: x = 1, yz = how far off the middle of the view its middle is,
                             // to the right and up (tangents: the picture's view is off-centre), w = how much nearer than it is
                             // everything is drawn, for detail (its pixels are finer than the lawn near's are at that distance).
                             // Otherwise x = 0, and yz are how far the view is moved for an upscaler (the camera's jitter)
    vec4 farTiles;           // x = where the lawn drawn every frame ends (m), and the far tiles' pictures are shown from;
                             // y = side of the smallest far tile (m), z = how many sizes there are, w = how far the tiles reach (m),
                             // 0 if none is shown. While a picture is drawn: x = its far distance along its view (m)
} frame;

// How far a spot (m away) counts as, for the detail it is drawn in - which blades are drawn and how
// they are lit: its distance; but in a far tile's picture, as far as it looks on the screen (its
// pixels may be finer than the lawn near's are at that distance).
float distanceForDetail(float distance)
{
    return frame.capture.x > 0.5 ? distance * frame.capture.w : distance;
}

#endif
