#version 460
#extension GL_GOOGLE_include_directive : require

// The worked ground once more, as the sun sees it and in depth only: into the map of the shade
// of solid things (SmartEngine, SolidShadows). A heap keeps the sun off the lawn behind it and
// the side of a hole off its floor. The smooth ground only: clods are too small for the map.

#include "include/earth_map.glsl"
#include "include/earth_blocks.glsl"

layout(push_constant) uniform ShadePass
{
    mat4 worldToMap;   // world -> the shade map's clip space
} pass;

void main()
{
    Block block = blocks[gl_InstanceIndex];
    vec2 xz = block.origin + vec2(blockGridPoint(gl_VertexIndex)) * (block.size / float(BLOCK_QUADS));
    gl_Position = pass.worldToMap * vec4(xz.x, landHeight(xz) + smoothGroundAt(xz).height, xz.y, 1.0);
}
