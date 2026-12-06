#ifndef SMARTTREES_BARK_VERTEX_GLSL
#define SMARTTREES_BARK_VERTEX_GLSL

#include "include/tree_data.glsl"
#include "include/tree_draw.glsl"
#include "include/tree_wind.glsl"

// Turns (instance, vertex) into one corner of one piece of branch. Shared by the camera's vertex
// shader and the shadow map's, so both draw exactly the same wood.
//
// A piece of branch is a tube between two rings. It is a triangle strip that zigzags between the
// rings once around: vertex 2k is on the first ring and vertex 2k+1 on the second, both at the
// same angle, for k = 0 .. sides (the last pair closes the tube on the first).
// Neighbouring pieces share a ring, so the tubes join without a seam.

struct BarkVertex
{
    vec3 position;  // world space (m)
    vec3 normal;    // straight out of the branch
    vec3 axis;      // the way the branch grows
    vec2 around;    // x = angle about the branch as a fraction of a full turn, y = distance along the branch from its base (m)
    float radius;   // of the branch here (m)
    float order;    // branch order: 0 = trunk
    float skySeen;  // share of the sky this point sees through the crown
};

BarkVertex barkVertex(int instance, int vertex)
{
    Segment segment = segments[draw.first + uint(instance)];
    Node node = nodes[(vertex & 1) == 0 ? segment.nodeA : segment.nodeB];

    float turn = float(vertex >> 1) / float(draw.perItem);
    float angle = turn * TAU;
    vec3 axis = node.axis.xyz;
    vec3 outward = node.side.xyz * cos(angle) + cross(axis, node.side.xyz) * sin(angle);
    float radius = node.position.w;

    BarkVertex result;
    result.position = treePoint(node.position.xyz + outward * radius) + treeSway(node.sway);
    result.normal = treeDirection(outward);
    result.axis = treeDirection(axis);
    result.around = vec2(turn, node.axis.w);
    result.radius = radius * draw.shape.x;
    result.order = node.side.w;
    result.skySeen = node.sway.w;
    return result;
}

#endif
