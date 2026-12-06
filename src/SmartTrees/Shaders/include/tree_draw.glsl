#ifndef SMARTTREES_TREE_DRAW_GLSL
#define SMARTTREES_TREE_DRAW_GLSL

// Which tree a draw call draws, and which part of it. Every tree in the grove is one of the
// grown trees of tree_data.glsl, set down somewhere, turned and scaled.
// Mirrors TreeDraw in Rendering/TreeUniforms.cs.
layout(push_constant) uniform TreeDraw
{
    vec4 placement;  // xyz = where the foot of the trunk is (m), w = the tree's turn about the vertical (radians)
    vec4 shape;      // x = size relative to the species' own, y = height of the tree (m),
                     // z = how easily the wind bends it, w = a random number for this tree
    uint first;      // index of the first segment (bark) or twig (leaves) of the draw
    uint perItem;    // bark: sides of each tube; leaves: leaves drawn on each twig
    uint style;      // bark: one of the BARK_ styles; leaves: one of the LEAF_ styles
    uint full;       // leaves: leaves a twig has when all are drawn
    vec4 detail;     // x = leaf length (m), y = leaf width (m)
} draw;

// A direction in the tree's own space -> world space.
vec3 treeDirection(vec3 local)
{
    float c = cos(draw.placement.w);
    float s = sin(draw.placement.w);
    return vec3(c * local.x + s * local.z, local.y, -s * local.x + c * local.z);
}

// A point in the tree's own space -> world space.
vec3 treePoint(vec3 local)
{
    return draw.placement.xyz + treeDirection(local) * draw.shape.x;
}

#endif
