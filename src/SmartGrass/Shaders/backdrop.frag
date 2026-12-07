#version 460
#extension GL_GOOGLE_include_directive : require

// Everything behind the blades: the ground, and above the horizon the sky. Drawn as one
// screen-covering triangle; each pixel follows its own view ray down to the ground plane.
// The ray gives the ground position exactly, which interpolating across one huge polygon would
// not, and at this scale a fraction of a millimetre shows.
// The sky is not drawn here: it arrives as a finished picture (include/daylight.glsl) and is
// copied wherever the ground is not.

#include "include/ground.glsl"
#include "include/paving.glsl"
#include "include/worked.glsl"

layout(location = 0) in vec2 inUv;
layout(location = 0) out vec4 outColour;

// Distance (m) over which the air fades the lawn into the haze. What it fades into is the sky
// picture's own idea of the ground at that pixel: far-off land seen through the same air.
const float HAZE_DISTANCE = 6000.0;

void main()
{
    vec3 sky = texelFetch(skyImage, ivec2(gl_FragCoord.xy), 0).rgb;

    vec2 ndc = inUv * 2.0 - 1.0;
    vec3 direction = normalize(
        frame.cameraForward.xyz
        + frame.cameraRight.xyz * (ndc.x * frame.cameraRight.w)
        - frame.cameraUp.xyz * (ndc.y * frame.cameraUp.w));
    vec3 eye = frame.cameraPosition.xyz;

    bool lawnDrawn = frame.groundLight.w > 0.5;
    if (!lawnDrawn || direction.y > -1e-4 || eye.y <= 0.0)
    {
        outColour = vec4(sky, 1.0);
        gl_FragDepth = 1.0;
        return;
    }

    float viewDistance = -eye.y / direction.y;
    vec3 position = eye + direction * viewDistance;
    position.y = 0.0;

    vec3 colour = shadeGround(position, viewDistance, -direction.y);
    outColour = vec4(mix(sky, colour, exp(-viewDistance / HAZE_DISTANCE)), 1.0);

    // The blades are depth tested against the ground they stand on. On the paved strip the
    // lawn's ground is drawn as far away as can be, so that whatever lies there - below the
    // lawn's level, as a road is - is drawn over it; and where that leaves a sample uncovered,
    // at an edge or beyond its far end, lawn shows and not a hole. The same where the ground has
    // been worked: the earth there, in a hole or on a heap, is drawn by whoever keeps it.
    vec4 clip = frame.viewProjection * vec4(position, 1.0);
    bool left = beyondPaving(position.xz) < 0.0 || groundIsWorked(position.xz);
    gl_FragDepth = left ? 1.0 : clamp(clip.z / clip.w, 0.0, 1.0);
}
