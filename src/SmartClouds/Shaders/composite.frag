#version 460
#extension GL_GOOGLE_include_directive : require

// The picture of the sky. For each pixel, back to front:
//   1. clear sky (from the sky-view lookup table) and the sun's disc
//   2. the high cloud sheet                         include/high_clouds.glsl
//   3. the main cloud layer, already rendered by cloud_march.frag or cloud_pathtrace.frag
//   4. camera glare around the sun
// The result is radiance, not yet a colour for the screen: whoever shows the picture puts the
// rest of the scene in front of it and applies exposure and tone mapping to both.

#include "include/cloud_resources.glsl"

// Set 2: the main cloud layer (format described in include/cloud_output.glsl).
layout(set = 2, binding = 0) uniform sampler2D cloudLayer;

#include "include/cloud_frame_inputs.glsl"
#include "include/sky_view.glsl"
#include "include/high_clouds.glsl"
#include "include/cloud_output.glsl"

layout(location = 0) out vec4 outColor;

const float SUN_COS_RADIUS = 0.99998918;  // the sun's disc is 0.53 degrees across
const float SUN_EDGE_SOFTNESS = 4.0e-6;

// Disc radiance relative to the sun's illuminance. The physical value is about ten times higher;
// this is already far beyond white and keeps the disc stable when it shines through thin cloud.
const float SUN_DISC_BRIGHTNESS = 1500.0;

// Glare: light from the sun that the camera's lens spreads over the picture around it.
// Radiance relative to the visible sunlight = STRENGTH / (angle^2 + CORE^2), angles in degrees.
const float GLARE_STRENGTH = 0.5;
const float GLARE_CORE = 0.5;
const float GLARE_REACH = 10.0;  // degrees over which the glare dies away

vec3 sunDisc(vec3 origin, vec3 direction)
{
    float mu = dot(direction, frame.sunDirection.xyz);
    if (mu < SUN_COS_RADIUS - SUN_EDGE_SOFTNESS)
    {
        return vec3(0.0);
    }

    float disc = smoothstep(SUN_COS_RADIUS - SUN_EDGE_SOFTNESS, SUN_COS_RADIUS + SUN_EDGE_SOFTNESS, mu);
    return disc * SUN_DISC_BRIGHTNESS * frame.sunIlluminance.rgb * atmosphereTransmittance(origin, direction);
}

vec3 sunGlare(vec3 direction)
{
    float angle = degrees(acos(clamp(dot(direction, frame.sunDirection.xyz), -1.0, 1.0)));
    float falloff = GLARE_STRENGTH / (angle * angle + GLARE_CORE * GLARE_CORE) * exp(-angle / GLARE_REACH);
    return inVisibleSun * falloff;
}

void main()
{
    vec3 direction = viewDirection(inUv);
    vec3 origin = cameraPlanetPosition();

    vec3 clearSky = textureLod(skyView, skyViewUv(direction), 0.0).rgb;
    vec3 color = clearSky + sunDisc(origin, direction);

    HighCloudResult high = shadeHighClouds(origin, direction, frameCloudLight());
    vec4 highLayer = packCloudLayer(high.scattered, high.transmittance, high.distance, clearSky, origin, direction);
    color = color * highLayer.a + highLayer.rgb;

    vec4 mainLayer = textureLod(cloudLayer, inUv, 0.0);
    color = color * mainLayer.a + mainLayer.rgb;

    color += sunGlare(direction);

    outColor = vec4(color, 1.0);
}
