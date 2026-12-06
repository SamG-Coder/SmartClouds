#version 460
#extension GL_GOOGLE_include_directive : require

// Everything that makes the street a street. The mesh (road.vert) is a few flat strips; here
// every pixel of them is given its chips, its bitumen, its paint or its concrete, and lit.

#include "include/road_coordinates.glsl"
#include "include/asphalt.glsl"
#include "include/concrete.glsl"

layout(location = 0) in vec3 inWorld;  // world position (m)
layout(location = 1) in vec2 inRoad;   // x = metres across the road from its centre line, y = metres along it

layout(location = 0) out vec4 outColour;

// Distance (m) over which the air fades the road into the haze, as it does the lawn (the same
// number as in the lawn's backdrop.frag). What it fades into is the sky picture's own idea of
// the ground at that pixel.
const float HAZE_DISTANCE = 6000.0;

// A surface seen nearly edge-on covers no more road per pixel than one seen at this slant.
const float FLATTEST_VIEW = 0.08;

// The kerb's upright face is rounded over into its level top. That is done in the light: the
// mesh has a flat face and a flat top. The rounding runs from this share of the way up the
// face to this far across the top, in face-heights.
const float ROUNDED_FROM = 0.35;
const float ROUNDED_TO = 1.6;

void main()
{
    vec3 toCamera = frame.camera.xyz - inWorld;
    float viewDistance = length(toCamera);
    vec3 view = toRoad(toCamera / viewDistance);
    RoadLight light = roadLightAt(inWorld.xz);

    float fromFoot = abs(inRoad.x) - frame.section.x;     // metres outwards from the foot of the kerb
    vec3 colour;
    if (fromFoot < -frame.edges.x)
    {
        // The road itself. One pixel covers more of it the further away and the flatter it is seen.
        float footprint = viewDistance * frame.camera.w / max(view.y, FLATTEST_VIEW);
        colour = asphaltRadiance(inRoad, view, light, footprint);
    }
    else
    {
        // Concrete: the channel, the face of the kerb, or its top.
        float side = sign(inRoad.x);
        float kerbHeight = frame.section.z;
        float lean = frame.edges.y;
        vec3 normal = vec3(0.0, 1.0, 0.0);
        float across = fromFoot;
        if (fromFoot >= 0.0)
        {
            float height = inWorld.y + kerbHeight;                    // above the foot
            bool onFace = fromFoot < lean;
            float up = onFace ? height / kerbHeight : 1.0 + (fromFoot - lean) / lean;
            float levelled = smoothstep(ROUNDED_FROM, ROUNDED_TO, up);  // 0 = the upright face, 1 = the level top
            normal = normalize(mix(vec3(-side * kerbHeight, lean, 0.0), vec3(0.0, 1.0, 0.0), levelled));
            across = onFace ? height : kerbHeight + fromFoot - lean;
        }

        float footprint = viewDistance * frame.camera.w / max(dot(normal, view), FLATTEST_VIEW);
        colour = kerbRadiance(across, inRoad.y, side, normal, view, light, footprint);
    }

    vec3 sky = texelFetch(skyImage, ivec2(gl_FragCoord.xy), 0).rgb;
    outColour = vec4(mix(sky, colour, exp(-viewDistance / HAZE_DISTANCE)), 1.0);
}
