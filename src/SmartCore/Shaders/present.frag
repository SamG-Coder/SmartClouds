#version 460
#extension GL_GOOGLE_include_directive : require

// The last pass: turns the multisampled scene (sky, ground and blades, as radiance) into the
// picture on screen. Each sample is tone mapped on its own and the results are averaged.
// Averaging first would let one very bright sample (a glint on a blade, the edge of the sun)
// outweigh the others and leave a jagged edge. Where the scene is drawn larger than the screen,
// each pixel on screen averages all the samples of the block of the scene's pixels it covers, as
// a camera's pixel takes in all the light falling on it.

#include "include/tonemap.glsl"

layout(set = 0, binding = 0) uniform sampler2DMS scene;

// The light arriving on the ground (the sky's maps): what the camera meters.
layout(set = 0, binding = 1) uniform sampler2D sunOnGround;
layout(set = 0, binding = 2) uniform sampler2D skyOnGround;

// Mirrors CameraConstants in Rendering/PresentPass.cs.
layout(push_constant) uniform CameraConstants
{
    vec4 veil;      // rgb = veiling glare in full sun (see tonemap.glsl), a = exposure in full sun
    vec4 metering;  // xy = where the camera stands in the ground-light maps, z = sine of the sun's
                    // height, w = how far the exposure follows the light (0 = not at all)
    vec4 sampling;  // x = how many times larger each way the scene is than the picture on screen
} camera;

layout(location = 0) out vec4 outColour;

void main()
{
    // The light on a white card lying at the camera's feet.
    vec3 light = textureLod(sunOnGround, camera.metering.xy, 0.0).rgb * camera.metering.z
               + textureLod(skyOnGround, camera.metering.xy, 0.0).rgb;
    float exposure = meteredExposure(camera.veil.a, light, camera.metering.w);

    int scale = max(int(camera.sampling.x), 1);
    ivec2 first = ivec2(gl_FragCoord.xy) * scale;
    int samples = textureSamples(scene);

    vec3 sum = vec3(0.0);
    for (int y = 0; y < scale; y++)
    {
        for (int x = 0; x < scale; x++)
        {
            for (int i = 0; i < samples; i++)
            {
                sum += tonemap(texelFetch(scene, first + ivec2(x, y), i).rgb, exposure);
            }
        }
    }

    outColour = vec4(addGlare(sum / float(samples * scale * scale), camera.veil.rgb), 1.0);
}
