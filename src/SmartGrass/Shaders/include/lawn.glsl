#ifndef SMARTGRASS_LAWN_GLSL
#define SMARTGRASS_LAWN_GLSL

#include "frame.glsl"
#include "land.glsl"

// The textures every plant and the ground are made from. Set 1, shared by all passes.
//   lawnMap  - where the ground holds water, and so where plants do well (drawn by lawn_map.comp,
//              which also describes the channels)
//   noiseMap - tiling noise (drawn once by noise.comp, which describes the channels)
layout(set = 1, binding = 0) uniform sampler2D lawnMap;
layout(set = 1, binding = 1) uniform sampler2D noiseMap;

// The swatches: each kind of ground drawn from straight above in full detail, made to repeat, a
// layer each, with mip levels (Rendering/GroundSwatches.cs; ground.glsl, swatchDetail).
layout(set = 1, binding = 6) uniform sampler2DArray groundSwatches;

// How much larger the second, turned lookup of the lawn map is than the first (sampleLawn).
const float LAWN_MAP_SECOND = 1.618;

// The state of the lawn at one spot.
struct Lawn
{
    float vitality;  // 0 = everything dead and dry, 1 = everything alive
    float cover;     // 0 = bare ground, 1 = a plant on every bit of it
    float vigour;    // how tall and full the plants are, around 1
    float thatch;    // 0 = clean soil, 1 = a thick mat of dead grass lying on it
    vec3 soil;       // the colour of the bare ground (soils.glsl)
};

// The lawn at a spot: what covers the ground there, as a whole, made uneven by the lawn map - green
// where the ground holds water, dead where it does not, bare where feet have worn it.
// 'xz' in metres. (textureLod: vertex shaders have no implicit derivatives.)
Lawn sampleLawn(vec2 xz, Cover cover)
{
    // The map repeats; two lookups of it, one turned and larger, do not repeat together for kilometres.
    // Taken together they are about as uneven as one: the sum of two differences from the middle,
    // divided by the square root of two.
    vec2 turned = vec2(0.8090 * xz.x - 0.5878 * xz.y, 0.5878 * xz.x + 0.8090 * xz.y) / (LAWN_MAP_SECOND * frame.lawn.w);
    vec4 map = 0.5 + 0.7071 * (textureLod(lawnMap, xz / frame.lawn.w, 0.0) + textureLod(lawnMap, turned + vec2(0.31, 0.67), 0.0) - 1.0);
    float spread = 2.0 * cover.grass.patchiness;
    return Lawn(
        saturate(cover.grass.living + (map.r - 0.5) * spread),
        saturate(cover.grass.cover + (map.g - 0.5) * spread),
        map.b * 2.0,
        saturate(cover.litter.thatch + (map.a - 0.5) * 0.6 * spread),
        cover.soil.colour);
}

#endif
