#version 460
#extension GL_GOOGLE_include_directive : require

// The last pass when an upscaler has made the picture itself (SmartEngine Graphics/Upscaling): its
// HDR colour, one texel to a pixel on screen, metered and tone mapped as present.frag does the scene.

#include "include/tonemap.glsl"

layout(set = 0, binding = 0) uniform sampler2D picture;

// The light arriving on the ground (the sky's maps): what the camera meters.
layout(set = 0, binding = 1) uniform sampler2D sunOnGround;
layout(set = 0, binding = 2) uniform sampler2D skyOnGround;

// Mirrors CameraConstants in Rendering/PresentPass.cs.
layout(push_constant) uniform CameraConstants
{
    vec4 veil;      // rgb = veiling glare in full sun (see tonemap.glsl), a = exposure in full sun
    vec4 metering;  // xy = where the camera stands in the ground-light maps, z = sine of the sun's
                    // height, w = how far the exposure follows the light (0 = not at all)
    vec4 sampling;  // (for present.frag)
} camera;

layout(location = 0) out vec4 outColour;

void main()
{
    vec3 light = textureLod(sunOnGround, camera.metering.xy, 0.0).rgb * camera.metering.z
               + textureLod(skyOnGround, camera.metering.xy, 0.0).rgb;
    float exposure = meteredExposure(camera.veil.a, light, camera.metering.w);
    vec3 colour = texelFetch(picture, ivec2(gl_FragCoord.xy), 0).rgb;
    outColour = vec4(addGlare(tonemap(colour, exposure), camera.veil.rgb), 1.0);
}
