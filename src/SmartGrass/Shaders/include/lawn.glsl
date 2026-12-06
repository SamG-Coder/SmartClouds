#ifndef SMARTGRASS_LAWN_GLSL
#define SMARTGRASS_LAWN_GLSL

#include "frame.glsl"

// The textures every plant and the ground are made from. Set 1, shared by all passes.
//   lawnMap  - what grows where (drawn by lawn_map.comp, which also describes the channels)
//   noiseMap - tiling noise (drawn once by noise.comp, which describes the channels)
layout(set = 1, binding = 0) uniform sampler2D lawnMap;
layout(set = 1, binding = 1) uniform sampler2D noiseMap;

// The state of the lawn at one spot.
struct Lawn
{
    float vitality;  // 0 = everything dead and dry, 1 = everything alive
    float cover;     // 0 = bare ground, 1 = a plant on every bit of it
    float vigour;    // how tall and full the plants are, around 1
    float thatch;    // 0 = clean soil, 1 = a thick mat of dead grass lying on it
};

// 'xz' in metres. (textureLod: vertex shaders have no implicit derivatives.)
Lawn sampleLawn(vec2 xz)
{
    vec4 map = textureLod(lawnMap, xz / frame.lawn.w, 0.0);
    return Lawn(map.r, map.g, map.b * 2.0, map.a);
}

#endif
