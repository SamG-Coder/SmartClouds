#ifndef SMARTTREES_LEAF_VERTEX_GLSL
#define SMARTTREES_LEAF_VERTEX_GLSL

#include "include/tree_data.glsl"
#include "include/tree_draw.glsl"
#include "include/tree_wind.glsl"

// Turns (instance, vertex) into one corner of one leaf. Shared by the camera's vertex shader and
// the shadow map's, so both draw exactly the same foliage.
//
// Leaves are not stored. A twig has a fixed number of leaf positions, and the leaf in each is
// worked out from random numbers that belong to the twig and the position: instance i is leaf
// (i mod leaves-per-twig) of twig (i / leaves-per-twig).
// A leaf is a small ribbon: a triangle strip with two vertices at every cut along it and one at
// its tip.

const int LEAF_CUTS = 3;  // the strip has 2 * LEAF_CUTS + 1 vertices (Leaves/LeafRenderer.cs draws that many)

const uint LEAF_BROAD = 0u;
const uint LEAF_NARROW = 1u;

struct LeafVertex
{
    vec3 position;   // world space (m)
    vec3 normal;     // of the leaf's face
    vec3 across;     // unit vector across the leaf
    vec2 blade;      // x = -1 on one edge, +1 on the other; y = 0 at the stalk, 1 at the tip
    float skySeen;   // share of the sky the twig sees through the crown
    float alive;     // 1 = living, 0 = dead and brown
    float tint;      // a random number for this leaf, 0 to 1
};

LeafVertex leafVertex(int instance, int vertex)
{
    uint slot = uint(instance) % draw.perItem;
    Twig twig = twigs[draw.first + uint(instance) / draw.perItem];
    uint state = pcgHash(floatBitsToUint(twig.seed.x) ^ (slot * 2654435761u));
    bool narrow = draw.style == LEAF_NARROW;

    vec3 twigAxis = twig.direction.xyz;
    vec3 side = anyPerpendicular(twigAxis);

    // Where on the twig. Fewer leaves are drawn far away; they still spread over the whole twig.
    float order = (float(slot) + nextRandom(state)) / float(draw.perItem);
    float along = mix(twig.seed.y, 1.0, order);
    vec3 attach = twig.base.xyz + twigAxis * (twig.base.w * along);

    // Which way it points: leaves stand in a spiral round the twig, leaning towards its tip.
    float spiral = float(slot) * 2.39996 + twig.seed.x * TAU + nextRandom(state) * 0.8;
    vec3 outward = side * cos(spiral) + cross(twigAxis, side) * sin(spiral);
    float lean = (narrow ? 0.85 : 1.05) + (nextRandom(state) - 0.5) * 0.6;
    vec3 forward = normalize(twigAxis * cos(lean) + outward * sin(lean) - UP * (narrow ? 0.05 : 0.25));
    vec3 across = normalize(cross(forward, twigAxis + outward * 0.3));

    // The leaf is turned a little about its own length, each in its own way.
    float roll = (nextRandom(state) - 0.5) * (narrow ? 2.2 : 1.4);
    across = normalize(across * cos(roll) + cross(forward, across) * sin(roll));
    vec3 normal = cross(across, forward);

    float size = draw.detail.x * mix(0.7, 1.15, nextRandom(state));
    float width = draw.detail.y * (size / draw.detail.x) * sqrt(float(draw.full) / float(draw.perItem));
    float stalk = narrow ? 0.0 : size * 0.3;
    float tint = nextRandom(state);

    // Which corner.
    int cut = min(vertex >> 1, LEAF_CUTS);
    float s = float(cut) / float(LEAF_CUTS);
    float edge = cut == LEAF_CUTS ? 0.0 : float(vertex & 1) * 2.0 - 1.0;

    // Outline: a narrow leaf is widest in the middle; a broad one nearer the stalk, with a drawn-out tip.
    float outline = narrow ? sqrt(4.0 * s * (1.0 - s)) : pow(sin(PI * pow(s, 0.72)), 0.85);

    // A leaf curves back a little towards its tip.
    vec3 local = attach
               + forward * (stalk + size * s)
               - normal * (size * 0.18 * s * s)
               + across * (edge * 0.5 * width * outline);

    LeafVertex result;
    result.position = treePoint(local) + treeSway(twig.sway);
    result.normal = treeDirection(normal);
    result.across = treeDirection(across);
    result.blade = vec2(edge, s);
    result.skySeen = twig.sway.w;
    result.alive = twig.direction.w;
    result.tint = tint;
    return result;
}

#endif
