#version 460
#extension GL_GOOGLE_include_directive : require

// Everything that makes a face a wall, or a slab. The mesh (wall.vert) is a flat rectangle; here
// every pixel of it is given its material - its bricks and joints, its concrete - and lit.

#include "include/building_light.glsl"
#include "include/faces.glsl"
#include "include/brickwork.glsl"
#include "include/concrete_slab.glsl"
#include "include/painted.glsl"
#include "include/carpet.glsl"

layout(location = 0) in vec2 inSpot;       // where on the face: metres to the right of its lower left corner, and up
layout(location = 1) flat in int inFace;   // which face

layout(location = 0) out vec4 outColour;

// Distance (m) over which the air fades a building into the haze, as it does the lawn and the
// road (the same number as theirs). What it fades into is the sky picture's own idea of that pixel.
const float HAZE_DISTANCE = 6000.0;

void main()
{
    Face face = faces[inFace];
    vec3 along = face.along.xyz;
    vec3 up = face.up.xyz;
    vec3 normal = cross(along, up);
    vec3 world = face.origin.xyz + along * inSpot.x + up * inSpot.y;
    float viewDistance = distance(frame.camera.xyz, world);

    // The point in the pattern the face's units are laid in, how far a pixel reaches there, and
    // the sun and the camera as seen from the pattern: x along it, y up it, z out of the wall.
    vec2 p = face.pattern.xy + vec2(face.pattern.z * inSpot.x, inSpot.y);
    vec2 pixel = sqrt(dFdx(inSpot) * dFdx(inSpot) + dFdy(inSpot) * dFdy(inSpot));
    vec3 sun = vec3(face.pattern.z * dot(frame.sun.xyz, along), dot(frame.sun.xyz, up), dot(frame.sun.xyz, normal));
    vec3 toCamera = (frame.camera.xyz - world) / viewDistance;
    vec3 view = vec3(face.pattern.z * dot(toCamera, along), dot(toCamera, up), dot(toCamera, normal));

    Surface surface;
    switch (face.kind)
    {
        case KIND_BRICK:
            surface = brickworkAt(face, p, pixel, sun, view);
            break;

        case KIND_CONCRETE:
            surface = concreteAt(face, p, inSpot, pixel, sun);
            break;

        case KIND_PAINT:
            surface = paintedAt(face, inSpot, pixel, sun, view);
            break;

        case KIND_METAL:
            surface = metalAt(face, inSpot, pixel, sun, view);
            break;

        case KIND_CARPET:
            surface = carpetAt(face, p, pixel, sun, view);
            break;

        default:
            // A kind this shader has not been taught: plain grey, so that it shows.
            surface = Surface(vec3(0.3) * max(sun.z, 0.0), vec3(0.3));
            break;
    }

    WallLight light = wallLightAt(world, normal);
    vec3 allRound = lightFromAllRound(normal, light);

    // What the surface mirrors besides. Concrete does it as the street's concrete does, by the
    // same rule (shared/mirrored_light.glsl): a path that is built is lit like the footpath it meets.
    vec3 mirrored;
    switch (face.kind)
    {
        case KIND_CONCRETE:
            mirrored = mirroredBy(normal, toCamera, frame.sun.xyz, SHINE_CONCRETE, light.sun, allRound);
            break;

        case KIND_PAINT:
            // Paint mirrors what is round it the more the glossier it is, and the flatter it is looked along.
            mirrored = mirroredBy(normal, toCamera, frame.sun.xyz, mix(8.0, 90.0, face.unit.w), vec3(0.0), allRound);
            break;

        case KIND_METAL:
            mirrored = allRound * face.unit.rgb * 0.45;
            break;

        case KIND_CARPET:
            mirrored = vec3(0.0);   // a pile mirrors nothing
            break;

        default:
            mirrored = allRound * MIRRORED;
            break;
    }

    vec3 colour = (surface.inSun * light.sun + surface.inSky * allRound) * LIGHT_CORRECTION + mirrored;

    vec3 sky = texelFetch(skyImage, ivec2(gl_FragCoord.xy), 0).rgb;
    outColour = vec4(mix(sky, colour, exp(-viewDistance / HAZE_DISTANCE)), frame.cover.x);
}
