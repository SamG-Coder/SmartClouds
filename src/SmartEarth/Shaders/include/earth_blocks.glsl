#ifndef SMARTEARTH_EARTH_BLOCKS_GLSL
#define SMARTEARTH_EARTH_BLOCKS_GLSL

// The blocks the worked ground is drawn in (Rendering/EarthBlocks.cs): squares of every size from
// 20 cm to 3.2 m, each drawn as the same grid of quads - small blocks near the camera, large
// ones far off. There is no vertex buffer: gl_InstanceIndex says which block and gl_VertexIndex
// which corner of which quad.

struct Block
{
    vec2 origin;   // the corner with the least x and z (m)
    float size;    // length of its side (m)
    float level;   // which size it is, from 0 for the smallest
};

layout(set = 1, binding = 1, std430) readonly buffer BlockList
{
    Block blocks[];
};

const int BLOCK_QUADS = 32;   // EarthBlocks.Quads
const int BLOCK_LEVELS = 5;   // EarthBlocks.Levels

// EarthBlocks.Range: within this distance of the camera (m) blocks of each size but the largest are used.
const float RANGE[4] = float[4](2.4, 6.0, 15.0, 37.5);

// A block's vertices begin to slide onto the grid of the next size up this share of the way to
// the end of its range, and are there at the end: where a block of that size may begin.
const float SLIDE_FROM = 0.7;

// Which point of the block's grid a vertex is: a strip to each row of quads, joined to the next
// by its first and last vertex being there twice.
ivec2 blockGridPoint(int vertex)
{
    int perRow = 2 * BLOCK_QUADS + 4;
    int row = vertex / perRow;
    int along = clamp(vertex % perRow - 1, 0, 2 * BLOCK_QUADS + 1);
    return ivec2(along >> 1, row + (along & 1));
}

#endif
