#ifndef SMARTCLOUDS_HIGH_CLOUDS_GLSL
#define SMARTCLOUDS_HIGH_CLOUDS_GLSL

#include "frame.glsl"
#include "common.glsl"
#include "atmosphere.glsl"
#include "cloud_lighting.glsl"

// The high cloud layer: a single thin sheet far above the main clouds, drawn from 2D noise
// instead of being ray-marched. It carries two kinds of cloud:
//   cirrus       - long fibrous streaks
//   cirrocumulus - fields of small regular ripples ("mackerel sky")
// Requires the planarNoise sampler2D (channels documented in noise_planar.comp).
//
// Every lookup uses a whole-number multiple of the base UV, so the pattern repeats exactly once
// per frame.highClouds.w metres and its drift can be wrapped at that distance.

const float FIELD_FREQUENCY = 3.0;
const vec2 FIBRE_FREQUENCY = vec2(3.0, 14.0);  // stretched ~5:1 to make streaks
const float RIPPLE_FREQUENCY = 12.0;           // x 32 noise cells per repeat = cloudlets ~230 m across
const float CIRRUS_OPTICAL_DEPTH = 0.30;
const float RIPPLE_OPTICAL_DEPTH = 0.22;

struct HighCloudResult
{
    vec3 scattered;
    float transmittance;
    float distance;
};

// Turns broad noise (mean 0.5) into soft-edged patches covering more of the sky as 'amount' rises.
float patchMask(float noise, float amount)
{
    float threshold = mix(0.78, 0.30, amount);
    return smoothstep(threshold, threshold + 0.14, noise) * step(0.001, amount);
}

HighCloudResult shadeHighClouds(vec3 origin, vec3 direction, CloudLight light)
{
    HighCloudResult result = HighCloudResult(vec3(0.0), 1.0, 0.0);

    float cirrusAmount = frame.highClouds.y;
    float rippleAmount = frame.highClouds.z;
    if (cirrusAmount + rippleAmount <= 0.0 || raySphere(origin, direction, PLANET_RADIUS).x > 0.0)
    {
        return result;
    }

    float shellRadius = PLANET_RADIUS + frame.highClouds.x;
    if (length(origin) >= shellRadius)
    {
        return result; // the camera is above the sheet
    }

    float t = raySphere(origin, direction, shellRadius).y;
    vec3 hit = origin + direction * t;
    vec2 uv = (frame.cameraPosition.xz + hit.xz + frame.highDrift.xy) / frame.highClouds.w;

    // Two scales of broad noise decide where each kind of cloud appears, and bend the patterns
    // a little so that streaks are not ruler-straight.
    vec4 regions = textureLod(planarNoise, uv, 0.0);                                         // tens of km
    vec4 fields = textureLod(planarNoise, uv * FIELD_FREQUENCY + vec2(0.31, 0.67), 0.0);     // several km
    vec2 warped = uv + (fields.ra - 0.5) * 0.02;

    float fibres = textureLod(planarNoise, warped * FIBRE_FREQUENCY, 0.0).b;
    float cirrus = patchMask(regions.r, cirrusAmount) * smoothstep(0.42, 0.75, fibres);

    // Ripples come in fields a few km across, broken into smaller clumps. Only the centre of
    // each noise cell becomes a cloudlet, which leaves blue between them.
    float cells = textureLod(planarNoise, warped * RIPPLE_FREQUENCY, 0.0).g;
    float rippleField = patchMask(mix(regions.a, fields.r, 0.6), rippleAmount) * smoothstep(0.32, 0.56, fields.b);
    float ripples = rippleField * smoothstep(0.45, 0.95, cells);

    // A slanted view passes through more of the sheet.
    float slant = 1.0 / max(dot(direction, normalize(hit)), 0.2);
    float opticalDepth = (cirrus * CIRRUS_OPTICAL_DEPTH + ripples * RIPPLE_OPTICAL_DEPTH) * slant;

    // Thin enough that the sheet does not shadow itself.
    float mu = dot(direction, light.sunDirection);
    vec3 radiance = light.sun * sunScattering(0.0, mu) + 0.5 * light.skyAmbient;

    result.transmittance = exp(-opticalDepth);
    result.scattered = radiance * (1.0 - result.transmittance);
    result.distance = t;
    return result;
}

#endif
