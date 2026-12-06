#ifndef SMARTROADS_ROAD_COORDINATES_GLSL
#define SMARTROADS_ROAD_COORDINATES_GLSL

#include "road_frame.glsl"

// Everything about the road is worked out in its own coordinates: a point on it is (metres
// across from the centre line, metres along the road), and directions are in the road's frame,
// x across, y up, z along.

// Unit vectors across and along the road, in the world.
vec3 roadAcross() { return vec3(-frame.centreLine.w, 0.0, frame.centreLine.z); }
vec3 roadAlong() { return vec3(frame.centreLine.z, 0.0, frame.centreLine.w); }

// A world direction in the road's frame.
vec3 toRoad(vec3 v) { return vec3(dot(v, roadAcross()), v.y, dot(v, roadAlong())); }

// The world position of a point of the road at a height (m).
vec3 roadPoint(vec2 road, float height)
{
    return vec3(frame.centreLine.x, 0.0, frame.centreLine.y) + roadAcross() * road.x + roadAlong() * road.y + vec3(0.0, height, 0.0);
}

// Half the width of the asphalt (m): from the centre line to the channel.
float asphaltEdge() { return frame.section.x - frame.edges.x; }

#endif
