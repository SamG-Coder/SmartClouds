#version 460
#extension GL_GOOGLE_include_directive : require

// One face of a building: four corners, worked out from the face's entry in the list. There is
// no vertex buffer: gl_InstanceIndex says which face and gl_VertexIndex which corner.

#include "include/building_frame.glsl"
#include "include/faces.glsl"

layout(location = 0) out vec2 outSpot;       // where on the face: metres to the right of its lower left corner, and up
layout(location = 1) flat out int outFace;   // which face

void main()
{
    Face face = faces[gl_InstanceIndex];
    int corner = cornerOf(face, gl_VertexIndex);
    vec2 spot = vec2(corner & 1, corner >> 1) * vec2(face.along.w, face.up.w);
    vec3 world = face.origin.xyz + face.along.xyz * spot.x + face.up.xyz * spot.y;

    // A face that looks away from the camera cannot be seen (walls are solid): all four of its
    // corners go to one point outside the view, and nothing is drawn.
    bool turnedAway = dot(cross(face.along.xyz, face.up.xyz), frame.camera.xyz - face.origin.xyz) <= 0.0;

    gl_Position = turnedAway ? vec4(0.0, 0.0, 2.0, 1.0) : frame.viewProjection * vec4(world, 1.0);
    outSpot = spot;
    outFace = gl_InstanceIndex;
}
