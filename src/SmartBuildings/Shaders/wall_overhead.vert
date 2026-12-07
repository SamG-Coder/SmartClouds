#version 460
#extension GL_GOOGLE_include_directive : require

// The faces of the buildings once more, seen from straight above and in depth only: into the map
// of what is overhead (include/building_light.glsl). Only what makes a roof is drawn: faces that
// are level, or nearly, and wide both ways - a slab's top and its underside, the underside of a
// flight of stairs, the ceiling under a tiled roof. The top of a wall, a sill, the wall over a
// doorway are narrow, and roof nothing; nor do the faces marked as out in the open air - a roof's
// tiles and the lining under its eaves, which reach out past the walls.

#include "include/faces.glsl"

layout(push_constant) uniform OverheadPass
{
    mat4 worldToMap;   // world -> the map's clip space
} pass;

const float LEVEL = 0.5;        // a face is level enough if its normal is this upright
const float ROOF_WIDTH = 0.5;   // ... and wide enough if it is this far across both ways (m)

void main()
{
    Face face = faces[gl_InstanceIndex];
    bool roofs = !inOpenAir(face) && abs(cross(face.along.xyz, face.up.xyz).y) > LEVEL && min(face.along.w, face.up.w) >= ROOF_WIDTH;

    int corner = cornerOf(face, gl_VertexIndex);
    vec2 spot = vec2(corner & 1, corner >> 1) * vec2(face.along.w, face.up.w);
    gl_Position = roofs
        ? pass.worldToMap * vec4(face.origin.xyz + face.along.xyz * spot.x + face.up.xyz * spot.y, 1.0)
        : vec4(0.0, 0.0, 2.0, 1.0);
}
