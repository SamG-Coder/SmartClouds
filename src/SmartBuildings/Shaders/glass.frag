#version 460
#extension GL_GOOGLE_include_directive : require

// A pane of glass, laid over what is behind it. Glass sends back two things: what it mirrors -
// little of it looked at squarely, nearly all of it looked along - and the light the dust on it
// scatters. The rest of what is seen is what is behind the pane, which is there already: the
// pane is drawn last, and covers it only by as much as those two come to.

#include "include/building_light.glsl"
#include "include/faces.glsl"
#include "include/building_noise.glsl"

layout(location = 0) in vec2 inSpot;       // where on the face: metres to the right of its lower left corner, and up
layout(location = 1) flat in int inFace;   // which face

layout(location = 0) out vec4 outColour;

const float GLASS_MIRRORS = 0.08;    // share of the light a pane mirrors looked at squarely: 4% at each of its two surfaces
const float HORIZON_BRIGHT = 1.7;    // the sky near the horizon, against the sky taken all together: brighter, and with less colour
const float SUN_SHARP = 3000.0;      // how small the sun's own mirror image is
const float SUN_BRIGHT = 60.0;       // ... and how bright, against a white card in the sun
const vec3 DUST = vec3(0.50, 0.48, 0.45);

void main()
{
    Face face = faces[inFace];
    vec3 along = face.along.xyz, up = face.up.xyz, normal = cross(along, up);
    vec3 world = face.origin.xyz + along * inSpot.x + up * inSpot.y;
    float viewDistance = distance(frame.camera.xyz, world);
    vec3 toCamera = (frame.camera.xyz - world) / viewDistance;
    float squarely = clamp(dot(normal, toCamera), 0.0, 1.0);
    float mirrors = GLASS_MIRRORS + (1.0 - GLASS_MIRRORS) * pow(1.0 - squarely, 5.0);

    // What is mirrored: the sky - brighter and paler low down - above, the ground below; indoors, the room.
    WallLight light = wallLightAt(world, normal);
    vec3 way = reflect(-toCamera, normal);
    vec3 sky = mix(vec3(luminance(light.sky)) * HORIZON_BRIGHT, light.sky, smoothstep(0.0, 0.5, way.y));
    vec3 ground = light.ground * GROUND_RETURNS;
    vec3 mirrored = mix(ground, sky, smoothstep(-0.04, 0.04, way.y));
    mirrored += light.sun * (SUN_BRIGHT * pow(max(dot(way, frame.sun.xyz), 0.0), SUN_SHARP));
    mirrored = mix(light.indoors, mirrored, light.open);

    // The dust on it, lit like any matt surface: more of it in some places than others, and along the bottom.
    float footprint = viewDistance * frame.camera.w;
    vec2 spot = face.pattern.xy + inSpot;
    float dust = face.unit.x * (0.5 + variationAt(spot, 0.30, 3, 2.3, footprint) + 1.5 * smoothstep(0.12, 0.0, inSpot.y));
    vec3 dusty = DUST * (light.sun * max(dot(normal, frame.sun.xyz), 0.0) + lightFromAllRound(normal, light));

    float cover = clamp(mirrors + dust, 0.0, 1.0);
    vec3 colour = (mirrored * mirrors + dusty * dust) / max(cover, 1e-4) * LIGHT_CORRECTION;
    outColour = vec4(colour, cover * frame.cover.x);
}
