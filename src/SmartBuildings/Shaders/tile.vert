#version 460
#extension GL_GOOGLE_include_directive : require

// One shaped piece of a roof - a tile, or a capping tile - as a small mesh worked out here from
// the piece's entry in the list of faces (include/tile_shape.glsl). There is no vertex buffer:
// gl_InstanceIndex says which piece and gl_VertexIndex which corner of which strip of it.

#include "include/building_frame.glsl"
#include "include/building_common.glsl"
#include "include/faces.glsl"
#include "include/tile_shape.glsl"

layout(location = 0) out vec3 outWorld;      // where the point is (world, m)
layout(location = 1) out vec2 outOn;         // where on the piece: metres across it and along it from its corner (for a moulding: how far round its outline, 0 to 1, and metres along it)
layout(location = 2) out float outEdge;      // 1 on the piece's lower end and the faces along its edges, 0 on its top
layout(location = 3) flat out int outFace;   // which piece

void main()
{
    Face face = faces[gl_InstanceIndex];

    // Which corner of the mesh: the strips run across the piece, row upon row along it.
    int quad = gl_VertexIndex / 6, corner = gl_VertexIndex % 6;
    ivec2 step = ivec2[6](ivec2(0, 0), ivec2(1, 0), ivec2(0, 1), ivec2(1, 0), ivec2(1, 1), ivec2(0, 1))[corner];
    int column = quad % PIECE_ACROSS + step.x, row = quad / PIECE_ACROSS + step.y;

    // Rows: 0 the foot of the lower end, 1 its top short of the rounding, 2 the top just behind the rounding, then the middle and the far end.
    float nose = TILE_NOSE / face.up.w;
    float alongIt = row <= 1 ? 0.0 : row == 2 ? 1.5 * nose : row == 3 ? 0.5 : 1.0;

    // A little difference from one piece to the next: no two lie quite alike.
    uint seed = pcgHash(face.seed ^ pcgHash(uint(int(floor(face.pattern.x * 20.0 + 0.5)) * 7919 + int(floor(face.pattern.y * 20.0 + 0.5)) * 104729)));
    float lifted = (nextRandom(seed) - 0.5) * 0.005;
    float skewed = (nextRandom(seed) - 0.5) * 0.004;

    vec3 on;   // across, along, and out of the surface (m)
    float edge = row <= 1 ? 1.0 : 0.0;
    float where = 0.0;   // for a moulding: how far round its outline, 0 to 1
    if (face.bond >= SHAPE_SKIRTING)
    {
        // A moulding: its outline at its two ends and half way, and each end closed back to the wall.
        where = float(column) / float(PIECE_ACROSS);
        bool end = row == 0 || row == PIECE_ROWS;
        vec2 outline = face.bond == SHAPE_SKIRTING ? skirtingOutline(where, face.along.w, face.pattern.z) : corniceOutline(where, face.along.w);
        outline = !end ? outline : face.bond == SHAPE_SKIRTING ? vec2(outline.x, 0.0) : vec2(0.0);
        on = vec3(outline.x, (row <= 1 ? 0.0 : row == 2 ? 0.5 : 1.0) * face.up.w, outline.y);
        edge = end ? (row == 0 ? 1.0 : 2.0) : 0.0;
    }
    else if (face.bond == SHAPE_CAPPING)
    {
        // Across: from one edge to the other, with a skirt of bedding down from each edge to the tiles.
        int within = clamp(column, 1, PIECE_ACROSS - 1);
        float aside = (float(within - 1) / float(PIECE_ACROSS - 2) * 2.0 - 1.0) * face.along.w;
        float high = cappingProfile(aside) + CAP_LAPS * (1.0 - alongIt);
        bool skirt = column == 0 || column == PIECE_ACROSS;
        high -= skirt ? CAP_BEDDED : 0.0;
        high -= row == 0 ? CAP_THICK : row == 1 ? TILE_NOSE * 0.5 : 0.0;
        edge = skirt ? 1.0 : edge;
        on = vec3(aside, alongIt * face.up.w, high);
    }
    else
    {
        // Across: a few strips for the pan, the rest round the roll.
        const int PAN_STRIPS = 4;
        float across = column <= PAN_STRIPS
            ? PAN_SHARE * float(column) / float(PAN_STRIPS)
            : PAN_SHARE + (1.0 - PAN_SHARE) * float(column - PAN_STRIPS) / float(PIECE_ACROSS - PAN_STRIPS);
        float high = tileProfile(across) + (TILE_BUTT + lifted) * (1.0 - alongIt);
        high -= row == 0 ? TILE_BUTT + lifted : row == 1 ? TILE_NOSE : 0.0;

        // The first course has no course under it: its lower edge goes down to the deck, closing the hollow under the roll.
        high = row == 0 && face.pattern.y < 0.01 ? 0.0 : high;
        on = vec3(across * face.along.w + skewed * (1.0 - alongIt), alongIt * face.up.w, high);
    }

    vec3 normal = cross(face.along.xyz, face.up.xyz);
    vec3 world = face.origin.xyz + face.along.xyz * on.x + face.up.xyz * on.y + normal * on.z;
    gl_Position = frame.viewProjection * vec4(world, 1.0);
    outWorld = world;
    outOn = face.bond >= SHAPE_SKIRTING ? vec2(where, on.y) : on.xy;
    outEdge = edge;
    outFace = gl_InstanceIndex;
}
