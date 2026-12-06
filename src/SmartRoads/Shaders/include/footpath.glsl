#ifndef SMARTROADS_FOOTPATH_GLSL
#define SMARTROADS_FOOTPATH_GLSL

#include "concrete.glsl"

// The footpaths: concrete laid a slab at a time, with a groove tooled between one slab and the
// next, the float's arcs still in the surface, and the lawn creeping in over the edges.

const float SLAB_DIFFERENCE = 0.08;    // one slab to the next, the concrete differs by up to this much
const float SLAB_JOINT = 0.004;        // half the width of the groove between slabs (m)
const float TOOLED = 0.035;            // the edging tool smoothed a band this wide (m) beside every groove and edge ...
const float TOOLED_LIGHTER = 0.05;     // ... which is this much lighter, and has no arcs
const float ARC_SPACING = 0.006;       // the float left arcs in the surface, this far apart (m) ...
const float ARC_DEPTH = 0.055;         // ... and this strong
const float EDGE_DIRT = 0.03;          // soil and clippings stain a band this wide along each edge (m) ...
const float EDGE_DIRT_DARK = 0.20;     // ... by up to this much
const float CRACKED_SLABS = 0.18;      // share of the slabs with a hairline crack across them
const float HAIRLINE = 0.0008;         // half its width (m)
const float HAIRLINE_DARK = 0.55;      // how dark it is
const float HAIRLINE_WANDER = 0.12;    // how far it wanders from a straight line (m)

// across  metres across the path from its edge nearer the road
// along   metres along the road
// side    -1 for one side of the road, +1 for the other
vec3 pathRadiance(float across, float along, float side, vec3 view, RoadLight light, float footprint)
{
    float width = frame.path.y;
    float slabLength = frame.path.w;
    vec2 spot = vec2(across + (side < 0.0 ? 0.0 : 57.3), along);

    // Which slab, and where on it. The two paths' grooves do not line up.
    float slabs = along / slabLength + (side < 0.0 ? 0.0 : 0.37);
    uint seed = cellSeed(ivec2(int(floor(slabs)), side < 0.0 ? 2 : 3), 71u);
    vec2 onSlab = vec2(across, fract(slabs) * slabLength);
    float fromJoint = (fract(slabs + 0.5) - 0.5) * slabLength;
    float fromEdge = min(across, width - across);

    vec3 albedo = concreteAlbedo(spot, footprint) * (1.0 + (nextRandom(seed) - 0.5) * SLAB_DIFFERENCE);

    // The finish: arcs swept from somewhere off the side of the slab, smoothed away beside grooves and edges.
    float tooled = 1.0 - smoothstep(TOOLED * 0.8, TOOLED, min(abs(fromJoint), fromEdge));
    vec2 sweptFrom = vec2(mix(-1.2, -0.3, nextRandom(seed)), mix(0.2, 0.8, nextRandom(seed)) * slabLength);
    float arcs = sin(distance(onSlab, sweptFrom) * TAU / ARC_SPACING);
    albedo *= 1.0 + arcs * ARC_DEPTH * (1.0 - tooled) * seenAt(footprint, ARC_SPACING);
    albedo *= 1.0 + TOOLED_LIGHTER * tooled;

    // Dirt along the edges, where the lawn meets the path.
    float dirty = (1.0 - smoothstep(0.0, EDGE_DIRT, fromEdge)) * variationAt(spot, 0.05, 3, 13.7, footprint);
    albedo *= 1.0 - EDGE_DIRT_DARK * 2.0 * dirty;

    // Some slabs have cracked across.
    if (nextRandom(seed) < CRACKED_SLABS)
    {
        float crackAt = mix(0.25, 0.75, nextRandom(seed)) * slabLength
                      + (variationAt(vec2(across, floor(slabs) * 7.3), 0.2, 4, 3.1, footprint) - 0.5) * HAIRLINE_WANDER;
        albedo *= 1.0 - HAIRLINE_DARK * lineCover(onSlab.y - crackAt, HAIRLINE, footprint);
    }

    // The grooves, and spots.
    albedo *= 1.0 - JOINT_DARK * lineCover(fromJoint, SLAB_JOINT, footprint);
    albedo *= darkSpots(spot, footprint);

    return hardSurfaceRadiance(albedo, vec3(0.0, 1.0, 0.0), view, SHINE_CONCRETE, light);
}

#endif
