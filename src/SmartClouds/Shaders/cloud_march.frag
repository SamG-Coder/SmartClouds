#version 460
#extension GL_GOOGLE_include_directive : require

// FAST cloud integrator: one ray-march per pixel, with multiple scattering approximated by a
// formula (include/cloud_lighting.glsl). Writes the main cloud layer; composite.frag adds the sky.
// The slower, more faithful alternative is cloud_pathtrace.frag.

#include "include/cloud_resources.glsl"
#include "include/cloud_frame_inputs.glsl"
#include "include/sky_view.glsl"
#include "include/cloud_march.glsl"
#include "include/cloud_output.glsl"

layout(location = 0) out vec4 outCloudLayer;

void main()
{
    vec3 origin = cameraPlanetPosition();
    vec3 direction = viewDirection(inUv);
    float jitter = pixelNoise(gl_FragCoord.xy);

    CloudLayerResult clouds = marchClouds(origin, direction, frameCloudLight(), jitter);

    vec3 clearSky = textureLod(skyView, skyViewUv(direction), 0.0).rgb;
    outCloudLayer = packCloudLayer(clouds.scattered, clouds.transmittance, clouds.distance, clearSky, origin, direction);
}
