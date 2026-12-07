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
    else
    {
        blade = weedLeaf(slot.cell, slot.index, slot.share, slot.widened, fullSlots, layer.cellSize, slot.cover, slot.ground);
        stiffness = STIFFNESS_WEED;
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

    if (blade.present > 0.0)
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

// A position that produces no pixels: every vertex of a missing blade goes here.
const vec4 NOWHERE = vec4(0.0, 0.0, 2.0, 1.0);

#endif
