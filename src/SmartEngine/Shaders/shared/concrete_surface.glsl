#ifndef SHARED_CONCRETE_SURFACE_GLSL
#define SHARED_CONCRETE_SURFACE_GLSL

// Cast concrete, some years old, and the slabs it is laid in: what kerbs, channels, footpaths,
// floors and drives are made of. Shared by every module that draws concrete, so that a slab is
// the same concrete wherever it lies.
//
// This file works out colour only - what the concrete is - and leaves the light to whoever
// includes it. It expects the including shader to have these already (each module has its own,
// alike): TAU, cellSeed, nextRandom, seenAt, lineCover, variationAt, speckAt.

const vec3 CONCRETE = vec3(0.272, 0.268, 0.258);
const float SHINE_CONCRETE = 6.0;    // how tight a highlight it makes: none to speak of
const float WEATHERED = 0.26;        // how much lighter and darker the weather has left it, in patches a metre or two across ...
const float WEATHER_PATCH = 1.25;    // ... of this size (m)
const float MOTTLED = 0.22;          // ... and at the size of a hand
const float MOTTLE_SIZE = 0.0375;
const float SAND_GRAIN = 0.0016;     // size of the grains of sand that show on the surface (m)
const float SANDY = 0.38;            // how strongly they show
const float STAINED = 0.20;          // stains a pace or less across darken and lighten it by this much ...
const float STAIN_SIZE = 0.25;       // ... at about this size (m)
const float STONE_FLECK = 0.003;     // the small stones of the mix show as flecks about this size (m) ...
const float FLECKED = 0.10;          // ... this strongly
const float DARKENED = 0.20;         // here and there it has weathered darker, by this much
const float JOINT_DARK = 0.75;       // how much darker a joint is than the concrete either side
const float GUM_SPACING = 0.9;       // old chewing gum and the like: at most one dark spot to a square this size (m)
const float GUM_CHANCE = 0.35;
const float GUM_DARK = 0.70;         // how much darker a spot is

// The colour of weathered concrete at a spot (any two coordinates in metres that are its own).
vec3 concreteAlbedo(vec2 spot, float footprint)
{
    float weather = variationAt(spot, WEATHER_PATCH, 5, 0.0, footprint);
    float mottle = variationAt(spot, MOTTLE_SIZE, 4, 4.96, footprint);
    float stains = variationAt(spot, STAIN_SIZE, 4, 27.4, footprint);
    vec3 albedo = CONCRETE * (1.0 + (weather - 0.75) * WEATHERED) * (1.0 + (mottle - 0.5) * MOTTLED) * (1.0 + (stains - 0.5) * STAINED);

    // Sand in the surface, while it is big enough to see; and patches weathered darker.
    albedo *= 1.0 + speckAt(spot, SAND_GRAIN) * SANDY * seenAt(footprint, SAND_GRAIN);
    albedo *= 1.0 + speckAt(spot + 3.7, STONE_FLECK) * FLECKED * seenAt(footprint, STONE_FLECK);
    return albedo * (1.0 - DARKENED * smoothstep(0.75, 1.0, variationAt(spot, 0.014, 3, 42.9, footprint) + 0.25 * weather));
}

// How much dark spots - old chewing gum and the like - dim a spot: 1 where there is none.
float darkSpots(vec2 spot, float footprint)
{
    ivec2 square = ivec2(floor(spot / GUM_SPACING));
    uint seed = cellSeed(square, 41u);
    if (nextRandom(seed) >= GUM_CHANCE)
    {
        return 1.0;
    }

    vec2 at = (vec2(square) + vec2(nextRandom(seed), nextRandom(seed))) * GUM_SPACING;
    float radius = mix(0.008, 0.022, nextRandom(seed));
    return 1.0 - GUM_DARK * lineCover(distance(spot, at), radius, footprint) * min(1.0, 2.0 * radius / footprint);
}

// ---- Slabs ----
// Concrete laid a slab at a time, with a groove tooled between one slab and the next, the float's
// arcs still in the surface, and the ground creeping in over the edges.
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

// The colour of one slab at a point.
// spot        the point in coordinates of the surface's own (m): what the concrete itself varies by
// onSlab      the point measured from the slab's corner: x across the slab, y along it (m)
// slabLength  length of the slab (m)
// slabNumber  which slab, as a number: no two slabs crack along the same line
// fromJoint   distance to the nearest groove between slabs (m)
// fromEdge    distance to the nearest edge where the concrete ends and the ground begins (m); a great
//             distance for concrete that has no such edge
// seed        start of the slab's own random numbers
vec3 slabAlbedo(vec2 spot, vec2 onSlab, float slabLength, float slabNumber, float fromJoint, float fromEdge, uint seed, float footprint)
{
    vec3 albedo = concreteAlbedo(spot, footprint) * (1.0 + (nextRandom(seed) - 0.5) * SLAB_DIFFERENCE);

    // The finish: arcs swept from somewhere off the side of the slab, smoothed away beside grooves and edges.
    float tooled = 1.0 - smoothstep(TOOLED * 0.8, TOOLED, min(abs(fromJoint), fromEdge));
    vec2 sweptFrom = vec2(mix(-1.2, -0.3, nextRandom(seed)), mix(0.2, 0.8, nextRandom(seed)) * slabLength);
    float arcs = sin(distance(onSlab, sweptFrom) * TAU / ARC_SPACING);
    albedo *= 1.0 + arcs * ARC_DEPTH * (1.0 - tooled) * seenAt(footprint, ARC_SPACING);
    albedo *= 1.0 + TOOLED_LIGHTER * tooled;

    // Dirt along the edges, where the ground meets the concrete.
    float dirty = (1.0 - smoothstep(0.0, EDGE_DIRT, fromEdge)) * variationAt(spot, 0.05, 3, 13.7, footprint);
    albedo *= 1.0 - EDGE_DIRT_DARK * 2.0 * dirty;

    // Some slabs have cracked across.
    if (nextRandom(seed) < CRACKED_SLABS)
    {
        float crackAt = mix(0.25, 0.75, nextRandom(seed)) * slabLength
                      + (variationAt(vec2(onSlab.x, slabNumber * 7.3), 0.2, 4, 3.1, footprint) - 0.5) * HAIRLINE_WANDER;
        albedo *= 1.0 - HAIRLINE_DARK * lineCover(onSlab.y - crackAt, HAIRLINE, footprint);
    }

    // The grooves, and spots.
    albedo *= 1.0 - JOINT_DARK * lineCover(fromJoint, SLAB_JOINT, footprint);
    return albedo * darkSpots(spot, footprint);
}

#endif
