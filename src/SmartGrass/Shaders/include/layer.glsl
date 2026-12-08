#ifndef SMARTGRASS_LAYER_GLSL
#define SMARTGRASS_LAYER_GLSL

#include "frame.glsl"
#include "land.glsl"

// How the instances of one draw call map to blades (vertex shaders only).
//
// The lawn is cut into square tiles, each tile into square cells, and each cell has a fixed
// number of slots that may each hold one blade. One draw call covers a run of tiles for one kind
// of plant at one level of detail: instance i is slot (i mod slots) of cell (i / slots) of tile
// (i / slots / cells). The CPU only decides which tiles to draw (Rendering/GrassField.cs).

const uint KIND_THATCH = 0u;  // dead grass lying on the ground
const uint KIND_TUFT = 1u;    // grass growing in tufts
const uint KIND_WEED = 2u;    // broad-leaved weeds
const uint KIND_LEAF = 3u;    // fallen leaves
const uint KIND_MULCH = 4u;   // chips of bark and bits of twig
const uint KIND_CREEPER = 5u; // creeping groundcover and its flowers
const uint KIND_GRAVEL = 6u;  // small stones
const uint KIND_STONE = 7u;   // stones of a few centimetres

// Stones are lumps, not ribbons (blade_vertex.glsl, stoneVertex).
bool isStone(uint kind)
{
    return kind == KIND_GRAVEL || kind == KIND_STONE;
}

// Mirrors Rendering/LayerConstants.cs.
layout(push_constant) uniform LayerConstants
{
    uint kind;          // one of the KIND_ values
    uint cellsPerSide;  // cells along one side of a tile
    uint slots;         // slots per cell drawn at this level of detail
    uint fullSlots;     // slots per cell at the highest level of detail
    uint segments;      // pieces each blade is cut into along its length
    uint firstTile;     // index of this draw's first tile in the tile list
    float cellSize;     // m
    float minWidth;     // blades are drawn at least this many metres wide (shadow map texels)
    float fadeStart;    // distance from the camera (m) at which this kind of plant starts to thin out
    float fadeEnd;      // distance at which the last of it is gone
    uint stride;        // only one cell in stride x stride is drawn (far off, in the far tiles' pictures), 1 = every cell
    uint span;          // tiles along a side of each entry of the tile list: 1, or more far off, where one entry
                        // stands for a block of them (its ground one plane, its cover one), every cell of each drawn
} layer;

// Mirrors Tile in Rendering/GrassField.cs.
struct Tile
{
    ivec2 coordinate;   // position in whole tiles
    float keep;         // share of this level's slots that are drawn, 1 near the camera and falling with distance
    float height;       // the ground under it, taken as flat: its height at the tile's corner (m)...
    vec2 slope;         // ... and its rise for a metre along x and along z
    uvec2 cover;        // what covers the ground there, packed (land.glsl, unpackCover): the first two numbers...
    uvec2 coverMore;    // ... and the last two
};

// The side of a tile (m). Mirrors GrassField.TileSize.
const float TILE_SIZE = 0.4;

layout(set = 1, binding = 2, std430) readonly buffer TileList
{
    Tile tiles[];
};

const float WIDEN_POWER = 0.6;

// Where one instance's blade may grow.
struct BladeSlot
{
    ivec2 cell;     // position in whole cells of this kind
    uint index;     // slot within the cell
    float share;    // share of the full number of slots that is being drawn here, 0 to 1
    float widened;  // how many times wider than life the blades are drawn
    float thinned;  // the share of the full number of blades drawn here, before any fading
    GroundPlane ground;  // the ground under the tile it is in
    Cover cover;         // what covers the ground there
};

BladeSlot bladeSlot(int instance)
{
    // (An entry for a block of span x span tiles has the cells of all of them: the same blades.)
    uint drawnPerSide = max(layer.cellsPerSide * layer.span / layer.stride, 1u);
    uint slotsPerTile = drawnPerSide * drawnPerSide * layer.slots;
    Tile tile = tiles[layer.firstTile + uint(instance) / slotsPerTile];
    uint local = uint(instance) % slotsPerTile;
    uint cellIndex = local / layer.slots;

    ivec2 cell = tile.coordinate * int(layer.cellsPerSide)
               + ivec2(cellIndex % drawnPerSide, cellIndex / drawnPerSide) * int(layer.stride);
    if (layer.stride > 1u)
    {
        // Which cell of its block is drawn is left to chance, so that those drawn make no grid.
        uint pick = cellSeed(cell, 0x5bd1e995u) % (layer.stride * layer.stride);
        cell += ivec2(pick % layer.stride, pick / layer.stride);
    }

    // Two things reduce the number of blades with distance. Levels of detail thin them out, and
    // the blades that are left are drawn wider: by 1 / share^WIDEN_POWER. With a power of 1 they
    // would cover exactly as much ground as before, but a few broad blades shade one another
    // less than many narrow ones and the lawn would come out brighter; this power keeps its
    // colour the same (measured, like the numbers in ground.glsl).
    float thinned = tile.keep * float(layer.slots) / float(layer.fullSlots) / float(layer.stride * layer.stride);

    // And near the end of its range each kind of plant fades away, with nothing to make up for
    // it: there the ground takes over its colour (include/ground.glsl).
    GroundPlane ground = GroundPlane(vec2(tile.coordinate) * TILE_SIZE, tile.height, tile.slope);
    vec2 centre = (vec2(cell) + 0.5) * layer.cellSize;
    vec3 rooted = onGround(ground, centre);
    float faded = smoothstep(layer.fadeStart, layer.fadeEnd, distanceForDetail(distance(rooted, frame.cameraPosition.xyz)));

    return BladeSlot(cell, local % layer.slots, thinned * (1.0 - faded), pow(thinned, -WIDEN_POWER), thinned, ground, unpackCover(uvec4(tile.cover, tile.coverMore)));
}

#endif
