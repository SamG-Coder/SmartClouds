#version 460
#extension GL_GOOGLE_include_directive : require

// Vertex shader of every cloud pass (cloud_march.frag, cloud_pathtrace.frag, composite.frag).
// Besides the full-screen triangle (see fullscreen.vert) it computes everything that is identical
// for every pixel, so that work runs three times per frame instead of a million times:
//   - the light reaching the cloud layer
//   - how much of the sun the camera can currently see through the clouds (drives the glare)
// include/cloud_frame_inputs.glsl is the fragment-shader side of these outputs.

#include "include/cloud_resources.glsl"
#include "include/frame.glsl"
#include "include/atmosphere.glsl"
#include "include/cloud_lighting.glsl"
#include "include/cloud_march.glsl"

layout(location = 0) out vec2 outUv;
layout(location = 1) flat out vec3 outSunLight;
layout(location = 2) flat out vec3 outSkyAmbient;
layout(location = 3) flat out vec3 outGroundAmbient;
layout(location = 4) flat out vec3 outVisibleSun;

// Half-angle of the cone the sun's visibility is averaged over. Wider than the sun itself so the
// glare swells and fades smoothly as cloud edges pass in front of it.
const float VISIBILITY_CONE = 0.012;

// Sunlight reaching the camera: dimmed by the air, and by any cloud in front of the sun.
vec3 visibleSun(vec3 origin, vec3 sunDirection)
{
    vec3 side = normalize(cross(sunDirection, abs(sunDirection.y) < 0.99 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
    vec3 up = cross(side, sunDirection);

    float visibility = cloudTransmittance(origin, sunDirection);
    visibility += cloudTransmittance(origin, normalize(sunDirection + side * VISIBILITY_CONE));
    visibility += cloudTransmittance(origin, normalize(sunDirection - side * VISIBILITY_CONE));
    visibility += cloudTransmittance(origin, normalize(sunDirection + up * VISIBILITY_CONE));
    visibility += cloudTransmittance(origin, normalize(sunDirection - up * VISIBILITY_CONE));

    return frame.sunIlluminance.rgb * atmosphereTransmittance(origin, sunDirection) * (visibility / 5.0);
}

void main()
{
    outUv = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2);
    gl_Position = vec4(outUv * 2.0 - 1.0, 0.0, 1.0);

    CloudLight light = computeCloudLight();
    outSunLight = light.sun;
    outSkyAmbient = light.skyAmbient;
    outGroundAmbient = light.groundAmbient;

    vec3 origin = vec3(0.0, PLANET_RADIUS + max(frame.cameraPosition.y, 1.0), 0.0);
    outVisibleSun = visibleSun(origin, light.sunDirection);
}
