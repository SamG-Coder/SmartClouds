#version 460
#extension GL_GOOGLE_include_directive : require

// The shape of the worked ground: holes, heaps, raked beds. A grid of quads to every block
// (include/earth_blocks.glsl), each vertex lifted to where the ground is - the smooth surface
// kept in the picture of the ground (include/earth_map.glsl). On it stand the clods and stones,
// each a lump of its own (earth_lumps.vert); what is smaller than those - crumbs, grit, sand - is
// in the fragment shader's light.

#include "include/earth_map.glsl"
#include "include/earth_blocks.glsl"

layout(location = 0) out vec3 outWorld;   // world position (m)

void main()
{
    Block block = blocks[gl_InstanceIndex];
    ivec2 point = blockGridPoint(gl_VertexIndex);
    float quad = block.size / float(BLOCK_QUADS);
    vec2 xz = block.origin + vec2(point) * quad;
    float above = eyeAboveGround();
    float away = length(vec3(xz - frame.camera.xz, above));

    // Towards the end of the range its size is used in, a block's every other vertex slides onto
    // its neighbour, till the block is the grid of the next size up: whatever block of that size
    // begins there, the two meet vertex for vertex.
    int level = int(block.level);
    if (level < BLOCK_LEVELS - 1)
    {
        float slid = smoothstep(SLIDE_FROM * RANGE[level], RANGE[level], away);
        xz -= vec2(point & 1) * quad * slid;
        away = length(vec3(xz - frame.camera.xz, above));
    }

    // (On the land, as far over or under it as the earth has been heaped or dug.)
    outWorld = vec3(xz.x, landHeight(xz) + smoothGroundAt(xz).height, xz.y);
    gl_Position = frame.viewProjection * vec4(outWorld, 1.0);
}
