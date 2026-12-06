#version 460
#extension GL_GOOGLE_include_directive : require

// The shape of the street: a cross-section of nine points - kerb, channel, the middle of the
// road, and the same again mirrored - swept along the road. There is no vertex
// buffer: gl_InstanceIndex says which piece along the road and gl_VertexIndex which corner of
// the strip across it. The pieces are short near the camera and long far away, so that what is
// interpolated across them stays exact where it can be seen to matter.

#include "include/road_frame.glsl"

layout(location = 0) out vec3 outWorld;  // world position (m)
layout(location = 1) out vec2 outRoad;   // x = metres across the road from its centre line, y = metres along it

const int ROAD_ACROSS = 9;       // RoadRenderer.PointsAcross
const int ROAD_PIECES = 64;      // RoadRenderer.PiecesAlong
const float ROAD_REACH = 2200.0; // how far the mesh runs ahead of and behind the camera (m)

// Where piece number 'index' begins, in metres along the road from the camera.
float pieceStart(int index)
{
    float t = float(index) / float(ROAD_PIECES) * 2.0 - 1.0;
    return ROAD_REACH * t * t * t;
}

// Point 'index' of the cross-section: x = metres across from the centre line, y = height (m).
// From the outside in: the back of the kerb, the top of its face, its foot (the lowest line of
// the channel), the edge of the asphalt, and the middle of the road.
vec2 crossSection(int index)
{
    float halfWidth = frame.section.x;
    float kerb = frame.section.y;
    float drop = frame.section.z;
    float channel = frame.lines.w;
    float edge = -drop + CHANNEL_LIP;

    float side = index < 4 ? -1.0 : 1.0;
    int fromEdge = index < 4 ? index : ROAD_ACROSS - 1 - index;
    if (fromEdge == 0) return vec2(side * (halfWidth + kerb), 0.0);
    if (fromEdge == 1) return vec2(side * (halfWidth + KERB_NOSE), 0.0);
    if (fromEdge == 2) return vec2(side * halfWidth, -drop);
    if (fromEdge == 3) return vec2(side * (halfWidth - channel), edge);
    return vec2(0.0, edge + frame.section.w * (halfWidth - channel));
}

void main()
{
    vec2 section = crossSection(gl_VertexIndex >> 1);
    float along = frame.lines.z + pieceStart(gl_InstanceIndex + (gl_VertexIndex & 1));

    vec2 ground = frame.centreLine.xy + frame.centreLine.zw * along + vec2(-frame.centreLine.w, frame.centreLine.z) * section.x;
    vec3 world = vec3(ground.x, section.y, ground.y);

    gl_Position = frame.viewProjection * vec4(world, 1.0);
    outWorld = world;
    outRoad = vec2(section.x, along);
}
