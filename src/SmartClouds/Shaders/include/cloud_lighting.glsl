#ifndef SMARTCLOUDS_CLOUD_LIGHTING_GLSL
#define SMARTCLOUDS_CLOUD_LIGHTING_GLSL

#include "frame.glsl"
#include "common.glsl"
#include "atmosphere.glsl"
#include "sky_view.glsl"
#include "cloud_density.glsl"

// HOW cloud is lit. Requires the skyView sampler2D (plus everything cloud_density.glsl needs).
//
// Seen from below with the sun above, a cloud is brightest where it is thin (sunlight passes
// straight through and is scattered forwards) and grey where it is thick (little sunlight reaches
// the base, which is then lit mostly by light bounced off the ground). The pieces below reproduce
// exactly that: Beer-Lambert attenuation towards the sun, a strongly forward phase function, an
// approximation of multiple scattering, and a two-sided ambient term.

// Samples taken towards the sun for every lit sample on a view ray. Each step is longer than the
// last, so nearby cloud is resolved finely and the eight steps together still reach about 1.3 km.
const int LIGHT_STEPS = 8;
const float LIGHT_FIRST_STEP = 24.0; // metres
const float LIGHT_STEP_GROWTH = 1.5;

// Light samples are evaluated as if at least this far away, which skips the finest (and most
// expensive) detail layer: it is too small to matter for shadows.
const float LIGHT_DETAIL_DISTANCE = 12000.0;

// Multiple scattering, approximated as a series of "octaves" (Wrenninge 2013; Hillaire 2016).
// Each extra bounce is less directional and reaches deeper into the cloud, but keeps most of its
// energy because water droplets absorb almost nothing. That retained energy is what makes clouds
// brilliant white rather than grey.
const int SCATTERING_OCTAVES = 6;
const float OCTAVE_ENERGY = 0.6;        // energy kept per bounce
const float OCTAVE_PENETRATION = 0.3;   // optical depth seen by each bounce, relative to the last
const float OCTAVE_SPREAD = 0.5;        // directionality of each bounce, relative to the last

// Share of the light a droplet scatters into its broad forward lobe (the rest goes backwards).
const float FORWARD_WEIGHT = 0.55;

// The aureole lobe of the phase function: how tightly it points forwards, and its share of the light.
const float AUREOLE_SHARPNESS = 0.96;
const float AUREOLE_WEIGHT = 0.08;

// Iridescence appears between these angles from the sun (degrees).
const float IRIDESCENCE_INNER = 3.0;
const float IRIDESCENCE_OUTER = 24.0;
const float IRIDESCENCE_STRENGTH = 0.18;
const float IRIDESCENCE_BANDS_PER_DEGREE = 0.07;
const float IRIDESCENCE_BANDS_PER_DEPTH = 0.9;

// How much of the sky / ground light a cloud still receives on the side facing away from it.
const float AMBIENT_FAR_SIDE = 0.3;

// Light arriving at the cloud layer. It is the same for every pixel, so clouds.vert computes it
// once per frame and hands it to the fragment shader.
struct CloudLight
{
    vec3 sunDirection;
    vec3 sun;            // sunlight that has made it down to the clouds
    vec3 skyAmbient;     // average radiance of the sky above
    vec3 groundAmbient;  // average radiance from below: the sunlit ground and the air above it
};

CloudLight computeCloudLight()
{
    CloudLight light;
    light.sunDirection = frame.sunDirection.xyz;

    float layerCentre = 0.5 * (frame.cloudLayer.x + frame.cloudLayer.y);
    light.sun = frame.sunIlluminance.rgb
              * atmosphereTransmittance(vec3(0.0, PLANET_RADIUS + layerCentre, 0.0), light.sunDirection);

    // Average the sky from the zenith and four directions 30 degrees above the horizon.
    vec3 sky = textureLod(skyView, skyViewUv(vec3(0.0, 1.0, 0.0)), 0.0).rgb * 0.36;
    sky += textureLod(skyView, skyViewUv(vec3(0.866, 0.5, 0.0)), 0.0).rgb * 0.16;
    sky += textureLod(skyView, skyViewUv(vec3(-0.866, 0.5, 0.0)), 0.0).rgb * 0.16;
    sky += textureLod(skyView, skyViewUv(vec3(0.0, 0.5, 0.866)), 0.0).rgb * 0.16;
    sky += textureLod(skyView, skyViewUv(vec3(0.0, 0.5, -0.866)), 0.0).rgb * 0.16;
    light.skyAmbient = sky;

    // The ground reflects sunlight (less of it under more cloud) and skylight back up.
    vec3 sunAtGround = frame.sunIlluminance.rgb
                     * atmosphereTransmittance(vec3(0.0, PLANET_RADIUS + 1.0, 0.0), light.sunDirection)
                     * max(light.sunDirection.y, 0.0);
    float cloudShade = 1.0 - 0.6 * frame.weather.x;
    light.groundAmbient = GROUND_ALBEDO / PI * (sunAtGround * cloudShade + PI * sky);

    // So does the air under the clouds: it scatters as much blue light up as it scatters down.
    // Its share of the sky's light is the share of the atmosphere that lies below the cloud base.
    light.groundAmbient += sky * (1.0 - exp(-frame.cloudLayer.x / RAYLEIGH_SCALE_HEIGHT));

    return light;
}

float henyeyGreenstein(float mu, float g)
{
    float g2 = g * g;
    return (1.0 - g2) / (4.0 * PI * pow(1.0 + g2 - 2.0 * g * mu, 1.5));
}

// Cloud droplets scatter mostly forwards, with a weaker lobe backwards and a very narrow, very
// bright spike almost straight ahead (the aureole: the white glow of thin cloud in front of the
// sun). 'spread' < 1 flattens all three lobes; it is used for the multiple-scattering octaves.
float cloudPhase(float mu, float spread)
{
    float broad = mix(henyeyGreenstein(mu, -0.25 * spread), henyeyGreenstein(mu, 0.8 * spread), FORWARD_WEIGHT);
    return mix(broad, henyeyGreenstein(mu, AUREOLE_SHARPNESS * spread), AUREOLE_WEIGHT);
}

// Iridescence: the pastel pink, green and yellow fringes on thin cloud near the sun. Sunlight
// diffracts around droplets of similar size, and each colour is deflected by a different angle.
// The colour therefore depends on the angle from the sun and on droplet size; optical depth
// stands in for size here, so the bands follow the contours of a cloud's thin edges as they do
// in the sky. Returns a tint that averages to white.
vec3 iridescence(float mu, float opticalDepth)
{
    float angle = degrees(acos(clamp(mu, -1.0, 1.0)));
    float nearSun = smoothstep(IRIDESCENCE_INNER, IRIDESCENCE_INNER + 5.0, angle)
                  * (1.0 - smoothstep(IRIDESCENCE_OUTER - 12.0, IRIDESCENCE_OUTER, angle));
    float thin = exp(-1.5 * opticalDepth); // multiple scattering washes the colours out of thick cloud

    float band = angle * IRIDESCENCE_BANDS_PER_DEGREE + opticalDepth * IRIDESCENCE_BANDS_PER_DEPTH;
    vec3 spectrum = 1.0 + cos(2.0 * PI * (band + vec3(0.0, 0.33, 0.67)));

    return mix(vec3(1.0), spectrum, IRIDESCENCE_STRENGTH * nearSun * thin);
}

// Optical depth of cloud between a position and the sun.
float sunOpticalDepth(vec3 position, vec3 sunDirection, float viewDistance)
{
    float density = 0.0;
    float stepSize = LIGHT_FIRST_STEP;
    float travelled = 0.0;

    for (int i = 0; i < LIGHT_STEPS; i++)
    {
        // Light samples keep the detail: variations in how much cloud lies between a point and
        // the sun are what mottle a cloud with light and shade instead of a smooth gradient.
        vec3 p = position + sunDirection * (travelled + 0.5 * stepSize);
        density += cloudDensity(p, max(viewDistance, LIGHT_DETAIL_DISTANCE)) * stepSize;
        travelled += stepSize;
        stepSize *= LIGHT_STEP_GROWTH;
    }

    return density * frame.cloudLayer.z;
}

// Sunlight scattered towards the viewer, per unit of sunlight, after travelling through
// 'opticalDepth' of cloud. 'mu' is the cosine of the angle between the view ray and the sun.
float sunScattering(float opticalDepth, float mu)
{
    float scattering = 0.0;
    float energy = 1.0;
    float penetration = 1.0;
    float spread = 1.0;
    for (int i = 0; i < SCATTERING_OCTAVES; i++)
    {
        scattering += energy * cloudPhase(mu, spread) * exp(-opticalDepth * penetration);
        energy *= OCTAVE_ENERGY;
        penetration *= OCTAVE_PENETRATION;
        spread *= OCTAVE_SPREAD;
    }
    return scattering;
}

// Sky light from above and ground light from below; each fades towards the far side of the cloud.
vec3 cloudAmbient(float heightFraction, CloudLight light)
{
    float h = saturate(heightFraction);
    return 0.5 * (light.skyAmbient * mix(AMBIENT_FAR_SIDE, 1.0, h) + light.groundAmbient * mix(1.0, AMBIENT_FAR_SIDE, h));
}

// Radiance leaving a point inside the cloud towards the viewer.
vec3 cloudRadiance(vec3 position, float viewDistance, float mu, CloudLight light)
{
    float opticalDepth = sunOpticalDepth(position, light.sunDirection, viewDistance);
    vec3 sunlight = light.sun * sunScattering(opticalDepth, mu) * iridescence(mu, opticalDepth);
    return sunlight + cloudAmbient(cloudHeightFraction(position.y), light);
}

#endif
