#ifndef SMARTCLOUDS_CLOUD_SCATTERING_GLSL
#define SMARTCLOUDS_CLOUD_SCATTERING_GLSL

#include "frame.glsl"
#include "common.glsl"
#include "sky_view.glsl"
#include "cloud_lighting.glsl"
#include "cloud_boxes.glsl"
#include "random.glsl"

// Path-traced light transport inside the clouds.
//
// Light in a cloud does not arrive straight from the sun: it bounces from droplet to droplet,
// tens of times in a thick cloud, before it comes out. That is what makes clouds glow softly from
// within, keeps their shaded sides from going black and turns their thick cores grey. The fast
// renderer replaces all of it with a formula (sunScattering in cloud_lighting.glsl). Here it is
// simulated: starting from a point a view ray sees, a path is followed backwards through the cloud
// - scatter in a random direction, fly to the next droplet, repeat - and at every stop the
// sunlight arriving there is added. One path is a very noisy estimate; averaging many, over
// neighbouring frames, gives the picture.

// Droplets scatter light mostly forwards. The phase function is modelled as three
// Henyey-Greenstein lobes: a broad forward lobe, a weak backward lobe and a narrow forward spike
// (the aureole). x = how directional each lobe is, in [-1, 1]; the weights add up to 1.
const vec3 LOBE_ASYMMETRY = vec3(0.85, -0.30, 0.975);
const vec3 LOBE_WEIGHT = vec3(0.86, 0.08, 0.06);

// Average cosine of the scattering angle: dot(LOBE_ASYMMETRY, LOBE_WEIGHT).
const float MEAN_COSINE = 0.7655;

// The first few bounces use the real, strongly forward phase function: they decide what the cloud
// looks like (bright rims, glow around the sun). After that the light has lost its direction, and
// the "similarity" shortcut applies: scattering in all directions equally in a cloud that is
// (1 - MEAN_COSINE) times as dense behaves the same, and takes far fewer bounces to get out.
const int EXACT_BOUNCES = 3;
const int MAX_BOUNCES = 24;

// Later bounces rarely point at the sun, but when one does the phase function is enormous: a
// single such path shows up as a bright speck. Capping it removes the specks and almost no light.
const float INDIRECT_PHASE_LIMIT = 2.0;

const float SUN_SHADOW_RANGE = 15000.0; // how far towards the sun other clouds can cast shadows (m)
const float OPAQUE_DEPTH = 30.0;        // optical depth beyond which no sunlight is worth tracking
const float WALK_RANGE = 4000.0;        // a path that flies this far without scattering has left the clouds (m)
const float WALK_STEP = 40.0;           // sampling distance along a path between bounces (m)

float dropletPhase(float mu)
{
    return LOBE_WEIGHT.x * henyeyGreenstein(mu, LOBE_ASYMMETRY.x)
         + LOBE_WEIGHT.y * henyeyGreenstein(mu, LOBE_ASYMMETRY.y)
         + LOBE_WEIGHT.z * henyeyGreenstein(mu, LOBE_ASYMMETRY.z);
}

// A unit vector at the given angle to 'axis' (cosine 'cosTheta'), turned 'phi' around it.
vec3 directionAround(vec3 axis, float cosTheta, float phi)
{
    vec3 side = normalize(cross(axis, abs(axis.y) < 0.99 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
    vec3 up = cross(axis, side);
    float sinTheta = sqrt(max(1.0 - cosTheta * cosTheta, 0.0));
    return normalize(axis * cosTheta + (side * cos(phi) + up * sin(phi)) * sinTheta);
}

// A random new direction after scattering off a droplet, distributed like dropletPhase.
vec3 sampleDropletDirection(vec3 incoming, inout uint random)
{
    float pick = randomFloat(random);
    float g = pick < LOBE_WEIGHT.x ? LOBE_ASYMMETRY.x
            : pick < LOBE_WEIGHT.x + LOBE_WEIGHT.y ? LOBE_ASYMMETRY.y
            : LOBE_ASYMMETRY.z;

    // Inverse of the Henyey-Greenstein distribution.
    float s = (1.0 - g * g) / (1.0 - g + 2.0 * g * randomFloat(random));
    float cosTheta = clamp((1.0 + g * g - s * s) / (2.0 * g), -1.0, 1.0);
    return directionAround(incoming, cosTheta, 2.0 * PI * randomFloat(random));
}

// A random direction, every direction equally likely.
vec3 sampleAnyDirection(inout uint random)
{
    float cosTheta = 1.0 - 2.0 * randomFloat(random);
    return directionAround(vec3(0.0, 1.0, 0.0), cosTheta, 2.0 * PI * randomFloat(random));
}

// What a path sees once it is out of the clouds: the sky above or the sunlit ground below.
vec3 surroundingRadiance(vec3 direction, CloudLight light)
{
    return direction.y > 0.0 ? textureLod(skyView, skyViewUv(direction), 0.0).rgb : light.groundAmbient;
}

// Light scattered towards the viewer from 'position' inside a cloud, estimated with one random
// path. 'direction' is the view ray's direction of travel (away from the camera); 'viewDistance'
// is how far away the camera is, which sets the level of detail.
vec3 scatteredLight(vec3 position, vec3 direction, float viewDistance, CloudLight light, inout uint random)
{
    vec3 radiance = vec3(0.0);
    float detailDistance = max(viewDistance, LIGHT_DETAIL_DISTANCE);

    for (int bounce = 0; bounce < MAX_BOUNCES; bounce++)
    {
        bool exact = bounce < EXACT_BOUNCES;
        float extinction = frame.cloudLayer.z * (exact ? 1.0 : 1.0 - MEAN_COSINE);

        // Sunlight that reaches this point and is scattered back along the path.
        float mu = dot(direction, light.sunDirection);
        float phase = exact ? dropletPhase(mu) : 1.0 / (4.0 * PI);
        if (bounce > 0)
        {
            phase = min(phase, INDIRECT_PHASE_LIMIT);
        }

        float sunDepth = extinction * cloudAmountAlong(
            position, light.sunDirection, SUN_SHADOW_RANGE, OPAQUE_DEPTH / extinction, detailDistance,
            randomFloat(random));
        vec3 sunlight = light.sun * phase * exp(-sunDepth);
        if (bounce == 0)
        {
            sunlight *= iridescence(mu, sunDepth);
        }

        radiance += sunlight;

        // Scatter, then fly until the next droplet. How far is random: it is the distance at which
        // the optical depth travelled reaches an exponentially distributed target.
        direction = exact ? sampleDropletDirection(direction, random) : sampleAnyDirection(random);
        float targetDepth = -log(max(1.0 - randomFloat(random), 1e-6));
        float travelled = sampleCloudCollision(
            position, direction, WALK_RANGE, targetDepth / extinction, exact ? WALK_STEP : 2.0 * WALK_STEP,
            detailDistance, randomFloat(random));

        if (travelled < 0.0)
        {
            return radiance + surroundingRadiance(direction, light);
        }

        position += direction * travelled;
    }

    // Still inside after the last bounce: stand in the average surroundings for whatever the
    // remaining bounces would have gathered.
    return radiance + 0.5 * (light.skyAmbient + light.groundAmbient);
}

#endif
