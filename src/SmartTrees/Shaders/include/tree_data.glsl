#ifndef SMARTTREES_TREE_DATA_GLSL
#define SMARTTREES_TREE_DATA_GLSL

// Every grown tree, as three arrays (set 1, vertex shaders only). They are filled once, when the
// trees are grown (Trees/TreeGrower.cs); the structures mirror Trees/TreeSkeleton.cs.

// One ring of a branch.
struct Node
{
    vec4 position;  // xyz = position in the tree's own space, root at the origin (m); w = radius (m)
    vec4 axis;      // xyz = unit direction the branch grows in here; w = distance along the branch from its base (m)
    vec4 side;      // xyz = unit vector across the branch; w = branch order (0 = trunk)
    vec4 sway;      // x = how far the trunk's sway carries it, y = how far its own branch's does,
                    // z = phase of the branch's sway (0-1), w = share of the sky it sees through the crown
};

// A piece of branch between two rings.
struct Segment
{
    uint nodeA;
    uint nodeB;
};

// A twig: the thin shoot the leaves grow on.
struct Twig
{
    vec4 base;       // xyz = where it leaves its branch (m); w = length (m)
    vec4 direction;  // xyz = unit direction; w = 1 for a living twig, 0 for a dead one
    vec4 sway;       // as Node.sway, for the twig as a whole
    vec4 seed;       // x = a random number, 0 to 1, that makes this twig's leaves its own; y = leaves grow from this fraction of its length on
};

layout(set = 1, binding = 0, std430) readonly buffer Nodes { Node nodes[]; };
layout(set = 1, binding = 1, std430) readonly buffer Segments { Segment segments[]; };
layout(set = 1, binding = 2, std430) readonly buffer Twigs { Twig twigs[]; };

#endif
