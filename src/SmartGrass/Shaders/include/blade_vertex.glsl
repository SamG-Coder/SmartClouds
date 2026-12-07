#ifndef SMARTGRASS_BLADE_VERTEX_GLSL
#define SMARTGRASS_BLADE_VERTEX_GLSL

#include "layer.glsl"
#include "paving.glsl"
#include "worked.glsl"
#include "plants.glsl"
#include "wind.glsl"

// Turns (instance, vertex) into one corner of one blade. Shared by the camera's vertex shader
// and the shadow map's, so both draw exactly the same lawn.

// How much each kind of plant resists the wind: 0 = moves freely, 1 = does not move.
const float STIFFNESS_THATCH = 0.75;
const float STIFFNESS_TUFT = 0.0;
const float STIFFNESS_WEED = 0.6;
const float STIFFNESS_LYING = 1.0;     // leaves and bark: they lie where they fell
const float STIFFNESS_CREEPER = 0.85;

// How much of the dead grass lying on a lawn is still lying there once the lawn has been raked
// off: litter on the bare earth. Only where the ground is still the ground it grew on - not in a
// hole, under a heap or on earth that has been dug over.
const float THATCH_LEFT = 0.26;
const float STILL_LEVEL = 0.004;   // how far the surface may have moved (m)

// The blade that grows in one slot, already bent by the wind.
Blade growBlade(BladeSlot slot)
{
    float fullSlots = float(layer.fullSlots);
    Blade blade;
    float stiffness;
    if (layer.kind == KIND_TUFT)
    {
        blade = tuftBlade(slot.cell, slot.index, slot.share, slot.widened, fullSlots, layer.cellSize, slot.cover, slot.ground);
        stiffness = STIFFNESS_TUFT;
    }
    else if (layer.kind == KIND_THATCH)
    {
        blade = thatchStrand(slot.cell, slot.index, slot.share, slot.widened, fullSlots, layer.cellSize, slot.cover, slot.ground);
        stiffness = STIFFNESS_THATCH;
    }
    else if (layer.kind == KIND_WEED)
    {
        blade = weedLeaf(slot.cell, slot.index, slot.share, slot.widened, fullSlots, layer.cellSize, slot.cover, slot.ground);
        stiffness = STIFFNESS_WEED;
    }
    else if (layer.kind == KIND_LEAF)
    {
        blade = fallenLeaf(slot.cell, slot.index, slot.share, slot.widened, fullSlots, layer.cellSize, slot.cover, slot.ground);
        stiffness = STIFFNESS_LYING;
    }
    else if (layer.kind == KIND_MULCH)
    {
        blade = barkChip(slot.cell, slot.index, slot.share, slot.widened, fullSlots, layer.cellSize, slot.cover, slot.ground);
        stiffness = STIFFNESS_LYING;
    }
    else if (layer.kind == KIND_CREEPER)
    {
        blade = creeperLeaf(slot.cell, slot.index, slot.share, slot.widened, fullSlots, layer.cellSize, slot.cover, slot.ground);
        stiffness = STIFFNESS_CREEPER;
    }
    else
    {
        blade = stoneLump(slot.cell, slot.index, slot.share, fullSlots, layer.cellSize, slot.cover, slot.ground, layer.kind == KIND_GRAVEL);
        stiffness = STIFFNESS_LYING;
    }

    // Nothing grows out of paving.
    if (blade.present > 0.0 && beyondPaving(blade.root.xz) < 0.0)
    {
        blade.present = 0.0;
    }

    // Nor where the ground has been worked and the lawn is gone: as the lawn goes, blade after blade.
    if (blade.present > 0.0 && frame.patching.y > 0.0)
    {
        vec4 worked = workedAt(blade.root.xz);
        if (worked.g < 1.0)
        {
            float left = worked.g;
            if (layer.kind == KIND_THATCH)
            {
                left = max(left, THATCH_LEFT * (1.0 - smoothstep(0.5 * STILL_LEVEL, STILL_LEVEL, abs(worked.r))) * (1.0 - worked.b));
            }

            uint going = cellSeed(slot.cell, slot.index + 977u);
            if (nextRandom(going) >= left)
            {
                blade.present = 0.0;
            }
        }
    }

    if (blade.present > 0.0 && !isStone(layer.kind))
    {
        uint state = cellSeed(slot.cell, slot.index + 101u);
        applyWind(blade, nextRandom(state), stiffness);
    }

    return blade;
}

// One corner of a blade's ribbon.
struct BladeVertex
{
    vec3 position;
    vec3 normal;
    vec3 side;
    float across;    // -1 on one edge of the ribbon, +1 on the other, 0 at the tip
    float along;     // 0 at the root, 1 at the tip
    float coverage;  // 1, or less where the ribbon had to be drawn wider than it is
};

// The ribbon is a triangle strip: two vertices at every cut along the blade and one at the tip.
// 'minWidth' (m) is the narrowest it may be drawn; anything narrower is widened to that, and
// 'coverage' says by how much, so that it can be faded instead of flickering between pixels.
BladeVertex bladeVertex(Blade blade, int vertex, float minWidth)
{
    uint cut = min(uint(vertex) / 2u, layer.segments);
    bool isTip = cut == layer.segments;
    float along = float(cut) / float(layer.segments);
    float across = isTip ? 0.0 : float(vertex & 1) * 2.0 - 1.0;

    BladePoint point = bladePoint(blade, along);
    float drawn = max(point.halfWidth, 0.5 * minWidth);
    float coverage = point.halfWidth / drawn;

    return BladeVertex(point.position + point.side * across * drawn, point.normal, point.side, across, along, coverage);
}

// One corner of a stone (litter.glsl, stoneLump): a low dome over an uneven outline of six
// corners, with a shoulder ring between its top and its foot, drawn as one triangle strip - a fan
// round the top (13 vertices, every other triangle empty), then the band between shoulder and foot
// (14). Its foot is a little below the ground, so that it sits in it rather than on it.
const int STONE_CORNERS = 6;
const uint STONE_VERTICES = 27u;

BladeVertex stoneVertex(Blade stone, int vertex)
{
    int corner;
    int ring;   // 0 its foot, 1 its shoulder, 2 its top
    if (vertex < 2 * STONE_CORNERS)
    {
        corner = vertex / 2;
        ring = (vertex & 1) == 1 ? 2 : 1;
    }
    else if (vertex == 2 * STONE_CORNERS)
    {
        corner = 0;
        ring = 1;
    }
    else
    {
        int k = min(vertex - 2 * STONE_CORNERS - 1, 2 * STONE_CORNERS + 1);
        corner = (k / 2) % STONE_CORNERS;
        ring = (k & 1) == 0 ? 1 : 0;
    }

    float radius = stone.width;
    float height = stone.tip.y - stone.root.y;
    vec2 along = stone.facing;
    vec2 across = perpendicular(along);

    // The outline: six corners, each its own distance out, the whole drawn out along its length.
    uint state = pcgHash(uint(stone.twist * 65536.0) * 2654435761u + uint(corner));
    float angle = (float(corner) + 0.35 * (nextRandom(state) - 0.5)) * TAU / float(STONE_CORNERS);
    float out_ = radius * mix(0.78, 1.18, nextRandom(state));
    vec2 flat_ = (cos(angle) * (1.0 + stone.roll) * along + sin(angle) * across) * out_;

    // Its top is off its middle, and its shoulder at its own height: no two alike, none a neat dome.
    uint own = pcgHash(uint(stone.twist * 65536.0) * 2654435761u + 977u);
    vec2 offTop = (vec2(nextRandom(own), nextRandom(own)) - 0.5) * radius * 0.5;
    float shoulderAt = mix(0.5, 0.8, nextRandom(own));

    vec3 position;
    if (ring == 2)
    {
        position = stone.root + vec3(offTop.x, height, offTop.y);
    }
    else
    {
        float shoulder = ring == 1 ? mix(0.55, 0.8, nextRandom(state)) : 1.0;
        float rise = ring == 1 ? shoulderAt * height : -0.25 * height;
        position = stone.root + vec3(flat_.x, 0.0, flat_.y) * shoulder + UP * rise;
    }

    // Lit as the smooth lump it stands for: the normal of the squashed ball through its corners.
    vec3 fromMiddle = position - (stone.root + UP * (0.2 * height));
    vec3 normal = normalize(vec3(fromMiddle.x / max(radius * radius, 1e-8), fromMiddle.y / max(height * height, 1e-8), fromMiddle.z / max(radius * radius, 1e-8)));

    return BladeVertex(position, normal, vec3(across.x, 0.0, across.y), 0.0, ring == 2 ? 1.0 : ring == 1 ? 0.6 : 0.0, 1.0);
}

// A position that produces no pixels: every vertex of a missing blade goes here.
const vec4 NOWHERE = vec4(0.0, 0.0, 2.0, 1.0);

#endif
