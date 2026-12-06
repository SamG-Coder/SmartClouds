#version 460
#extension GL_GOOGLE_include_directive : require

// The shape of the street: a cross-section of nine points - kerb, channel, the middle of the
// road, and the same again mirrored - swept along the road, and beside it the flat strips of the
// footpaths and the edging bricks. There is no vertex buffer:
// gl_InstanceIndex says which piece along the road and gl_VertexIndex which corner of the strip
// across it. The pieces are short near the camera and long far away, so that what is
// interpolated across them stays exact where it can be seen to matter.

#include "include/road_coordinates.glsl"

layout(location = 0) out vec3 outWorld;  // world position (m)
layout(location = 1) out vec2 outRoad;   // x = metres across the road from its centre line, y = metres along it

// Points of the cross-section; RoadRenderer.PointsAcross draws two vertices at each.
const int ROAD_ACROSS = 9;
const int ROAD_SIDE = ROAD_ACROSS / 2;   // points on each side of the middle one

// Where piece number 'index' begins, in metres along the road from the camera.
float pieceStart(int index)
{
    float t = float(index) / frame.mesh.x * 2.0 - 1.0;
    return frame.mesh.y * t * t * t;
}

// Point 'index' of the cross-section: x = metres across from the centre line, y = height (m).
// From the outside in: the back of the kerb, the top of its face, its foot (the lowest line of
// the channel), the edge of the asphalt, and the middle of the road.
vec2 crossSection(int index)
{
    float halfWidth = frame.section.x;
    float drop = frame.section.z;
    float edge = -drop + frame.edges.z;

    float side = index < ROAD_SIDE ? -1.0 : 1.0;
    int fromEdge = index < ROAD_SIDE ? index : ROAD_ACROSS - 1 - index;
    if (fromEdge == 0) return vec2(side * (halfWidth + frame.section.y), 0.0);
    if (fromEdge == 1) return vec2(side * (halfWidth + frame.edges.y), 0.0);
    if (fromEdge == 2) return vec2(side * halfWidth, -drop);
    if (fromEdge == 3) return vec2(side * asphaltEdge(), edge);
    return vec2(0.0, edge + frame.section.w * asphaltEdge());
}

// After the road's own vertices come four flat strips, four vertices each (RoadRenderer draws
// each on its own): the footpath on one side and on the other, then the row of edging bricks
// on one side and on the other.
vec2 sectionPoint(int point)
{
    if (point < ROAD_ACROSS)
    {
        return crossSection(point);
    }

    int strip = (point - ROAD_ACROSS) >> 1;                   // 0, 1 = footpaths; 2, 3 = rows of bricks
    float outer = float((point - ROAD_ACROSS) & 1);           // 0 = the edge nearer the road, 1 = the further one
    float side = (strip & 1) == 0 ? 1.0 : -1.0;
    vec4 flatStrip = strip < 2 ? frame.path : frame.edging;   // x = near edge, y = width, z = height
    return vec2(side * (flatStrip.x + outer * flatStrip.y), flatStrip.z);
}

void main()
{
    vec2 section = sectionPoint(gl_VertexIndex >> 1);
    vec2 road = vec2(section.x, frame.edges.w + pieceStart(gl_InstanceIndex + (gl_VertexIndex & 1)));
    vec3 world = roadPoint(road, section.y);

    gl_Position = frame.viewProjection * vec4(world, 1.0);
    outWorld = world;
    outRoad = road;
}
