#version 460
#extension GL_GOOGLE_include_directive : require

// Everything that makes the street a street. The mesh (road.vert) is a few flat strips; here
// every pixel of them is given its stones, its bitumen, its paint or its concrete, and lit.

#include "include/asphalt.glsl"
#include "include/concrete.glsl"

layout(location = 0) in vec3 inWorld;  // world position (m)
layout(location = 1) in vec2 inRoad;   // x = metres across the road from its centre line, y = metres along it

layout(location = 0) out vec4 outColour;

// Distance (m) over which the air fades the road into the haze, as it does the lawn. What it
// fades into is the sky picture's own idea of the ground at that pixel.
const float HAZE_DISTANCE = 6000.0;

void main()
{
    vec3 toCamera = frame.camera.xyz - inWorld;
    float viewDistance = length(toCamera);
    vec3 view = toRoad(toCamera / viewDistance);
    vec3 sun = toRoad(frame.sun.xyz);
    RoadLight light = roadLightAt(inWorld.xz);

    float halfWidth = frame.section.x;
    float fromFoot = abs(inRoad.x) - halfWidth;     // metres outwards from the foot of the kerb
    vec3 colour;
    if (fromFoot < -frame.lines.w)
    {
        // The road itself. One pixel covers more of it the further away and the flatter it is seen.
        float footprint = viewDistance * frame.camera.w / max(view.y, 0.08);
        colour = asphaltRadiance(inRoad, view, sun, light, footprint);
    }
    else
    {
        // Concrete: the channel, the face of the kerb, or its top. The face is rounded over into
        // the top, which is done here in the light: the mesh has a flat face and a flat top.
        float outward = sign(inRoad.x);
        vec3 normal = vec3(0.0, 1.0, 0.0);
        float across = fromFoot;
        if (fromFoot >= 0.0)
        {
            float height = inWorld.y + frame.section.z;                       // above the foot
            float up = fromFoot < KERB_NOSE ? height / frame.section.z : 1.0 + (fromFoot - KERB_NOSE) / KERB_NOSE;
            float lean = smoothstep(0.35, 1.6, up);                              // 0 = the upright face, 1 = the level top
            normal = normalize(mix(vec3(-outward * frame.section.z, KERB_NOSE, 0.0), vec3(0.0, 1.0, 0.0), lean));
            across = fromFoot < KERB_NOSE ? height : frame.section.z + fromFoot - KERB_NOSE;
        }

        float footprint = viewDistance * frame.camera.w / max(dot(normal, view), 0.08);
        colour = kerbRadiance(across, inRoad.y, normal, view, sun, light, footprint);
    }

    vec3 sky = texelFetch(skyImage, ivec2(gl_FragCoord.xy), 0).rgb;
    outColour = vec4(mix(sky, colour, exp(-viewDistance / HAZE_DISTANCE)), 1.0);
}
