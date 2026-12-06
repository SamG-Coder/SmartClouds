#ifndef SMARTCLOUDS_CLOUD_DENSITY_GLSL
#define SMARTCLOUDS_CLOUD_DENSITY_GLSL

#include "frame.glsl"
#include "common.glsl"
#include "cloud_profile.glsl"

// WHERE the main cloud layer has cloud, and how much. Requires these samplers to be declared by
// the including shader: shapeNoise, detailNoise (sampler3D) and weatherMap (sampler2D).
//
// A "position" here is (world x, altitude above the ground, world z) in metres.
// Densities are relative: multiply by frame.cloudLayer.z to get extinction per metre.
//
// The recipe, in the spirit of Schneider's "Nubis" clouds (Horizon Zero Dawn):
//   1. low-frequency shape noise, limited by a height profile, gives a smooth "cloudiness"
//   2. high-frequency detail noise is added to and subtracted from it, which folds and tears
//      the smooth shapes at every scale down to a few metres
//   3. cloud exists where the result is above a threshold set by the weather map
//
// What makes the result look like vapour rather than a solid object is its EDGE. A real cloud's
// edge is neither a hard line nor a blur: the body thins out over a few tens of metres, that
// edge is torn at every scale, and thin filaments of vapour trail off it into the clear air.
// So here density builds up gradually above the threshold (3), the folding (2) reaches down to
// the finest detail, and outside the body there is a fringe that holds cloud only along the
// wisps of the detail noise. A fog-like halo instead of the wisps looks blurred, not soft.

// The Perlin-Worley shape noise only uses this band of its range (measured from the texture).
// Stretching it to [0, 1] makes "coverage" behave like the fraction of the layer that is cloud.
const float SHAPE_FLOOR = 0.62;
const float SHAPE_CEILING = 0.97;

// Range of cloudiness over which the body's density goes from nothing to BODY_DENSITY.
const float EDGE_WIDTH = 0.45;
const float BODY_DENSITY = 3.0;

// Well inside a cloud the water content rises several-fold. The dense core is what goes grey
// when seen from below, because little sunlight makes it through.
const float CORE_START = 0.05;
const float CORE_FULL = 0.80;
const float CORE_DENSITY = 26.0;

// The fringe: outside the body, this far below the threshold (in cloudiness), cloud exists only
// along the detail noise's wisps. They are fat and merge into the body next to it, and thin out
// to nothing at the far end of the fringe.
const float FRINGE_REACH = 0.35;
const float FRINGE_DENSITY = 1.5;
const float FRINGE_SOFTNESS = 0.50;  // range of the wisp noise over which a wisp's own edge fades

// A faint veil of vapour around every cloud, far thinner than the wisps.
const float VEIL_REACH = 0.25;
const float VEIL_DENSITY = 0.15;

// How far below the threshold there can still be any cloud at all.
const float CLOUD_REACH = max(FRINGE_REACH, VEIL_REACH);

// Above this coverage the threshold falls faster, closing the gaps between clouds (overcast).
const float OVERCAST_START = 0.80;
const float OVERCAST_RATE = 3.0;

// Height-profile value below which cloud fades out at the top and bottom of its altitude band.
const float BAND_EDGE = 0.2;

// How the detail noise's first three channels are combined (see noise_detail.comp): mostly
// irregular Perlin turbulence, which reads as cotton, plus rounded Worley cells for billows.
// Its fourth channel holds the wisps.
const vec3 DETAIL_WEIGHTS = vec3(0.5, 0.3, 0.2);

// Mixing several noises pulls the result towards its mean; this restores the contrast.
const float DETAIL_CONTRAST = 1.6;

// The detail noise is used twice: once at its own size and once this many times smaller, for the
// finest folds. Must be a whole number so that both lookups stay continuous when the drift wraps.
const float FINE_DETAIL_SCALE = 4.0;
const float FINE_DETAIL_WEIGHT = 0.35;

// Detail fades out with distance once it is smaller than the steps a ray is marched in (see
// cloud_march.glsl): sampled that coarsely it would only show up as grain.
const float WISP_FADE_START = 4000.0;
const float WISP_FADE_END = 10000.0;
const float FINE_DETAIL_FADE_START = 3000.0;
const float FINE_DETAIL_FADE_END = 9000.0;
const float DETAIL_FADE_START = 12000.0;
const float DETAIL_FADE_END = 40000.0;

// Largest distance (m) the shape noise lookup is bent by the weather map.
const float SHAPE_BEND = 800.0;

// What the main layer looks like in one column of sky, read from the weather map.
struct CloudColumn
{
    float coverage;  // 0 = clear, 1 = solid cloud
    float type;      // 0 = thin flat sheet, 1 = tall cumulus
    vec2 bend;       // offset (m) applied to the shape noise lookup
};

CloudColumn sampleCloudColumn(vec2 worldXZ)
{
    vec4 weather = textureLod(weatherMap, worldXZ / frame.weather.z, 0.0);
    return CloudColumn(weather.r, weather.g, (weather.ba - 0.5) * SHAPE_BEND);
}

// Step 1: smooth cloudiness in [0, 1]. Also returns the shape's billow octaves and the height
// profile for the detail step.
float cloudShape(vec3 position, CloudColumn column, float heightFraction, out vec3 billows, out float profile)
{
    // Bending the lookup by a smooth, slowly varying offset keeps the repeating noise from
    // lining up into a visible grid.
    vec3 lookup = position + frame.shapeDrift.xyz;
    lookup.xz += column.bend;

    vec4 shape = textureLod(shapeNoise, lookup / frame.cloudNoise.x, 0.0);
    billows = shape.gba;

    // Inflate the Perlin-Worley base with the Worley octaves, then stretch to the full range.
    float lumps = dot(billows, vec3(0.625, 0.25, 0.125));
    float cloudiness = remap(shape.r, lumps - 1.0, 1.0, 0.0, 1.0);
    cloudiness = saturate(remap(cloudiness, SHAPE_FLOOR, SHAPE_CEILING, 0.0, 1.0));

    profile = cloudHeightProfile(heightFraction, column.type);
    return cloudiness * profile;
}

// Step 2: the detail noise at a position.
struct CloudDetail
{
    float folding;  // [-0.5, 0.5]: positive removes cloud, negative adds it; averages to no change
    float wisps;    // [0, 1]: 1 on the axis of a wisp, falling to 0 a few metres to either side
};

// 'viewDistance' is how far the camera is, which decides how much detail is worth sampling.
CloudDetail cloudDetail(vec3 position, float heightFraction, vec3 billows, float viewDistance)
{
    // Push the lookup around with the shape's own billows, so the detail follows the lumps.
    vec3 swirl = (billows - 0.5) * frame.cloudNoise.z * (1.0 - heightFraction);
    vec3 lookup = (position + frame.detailDrift.xyz + swirl) / frame.cloudNoise.y;

    vec4 noise = textureLod(detailNoise, lookup, 0.0);
    float detail = dot(noise.rgb, DETAIL_WEIGHTS);

    float fineFade = smoothstep(FINE_DETAIL_FADE_START, FINE_DETAIL_FADE_END, viewDistance);
    if (fineFade < 1.0)
    {
        float fine = dot(textureLod(detailNoise, lookup * FINE_DETAIL_SCALE, 0.0).rgb, DETAIL_WEIGHTS);
        detail = mix(detail, fine, FINE_DETAIL_WEIGHT * (1.0 - fineFade));
    }

    detail = saturate((detail - 0.5) * DETAIL_CONTRAST + 0.5);
    float foldingVisible = 1.0 - smoothstep(DETAIL_FADE_START, DETAIL_FADE_END, viewDistance);
    float wispsVisible = 1.0 - smoothstep(WISP_FADE_START, WISP_FADE_END, viewDistance);
    return CloudDetail((detail - 0.5) * foldingVisible, noise.a * wispsVisible);
}

// Step 3a: the cloudiness a column needs before it holds cloud. It falls as coverage rises, and
// drops below zero near full coverage so that the gaps close and the layer becomes a deck.
float cloudThreshold(float coverage)
{
    return 1.0 - coverage - max(coverage - OVERCAST_START, 0.0) * OVERCAST_RATE;
}

// Step 3b: density from how far the cloudiness is above (positive) or below the threshold.
// From the outside in: a faint veil, the fringe of wisps, the body and its much denser core.
float cloudDensityFromExcess(float excess, float wisps)
{
    float veil = VEIL_DENSITY * smoothstep(-VEIL_REACH, 0.0, excess);

    // A wisp holds cloud where its noise value is above a level that falls from 1 at the far end
    // of the fringe to 0 at the body, so wisps taper away from the cloud they come off.
    float level = saturate(-excess / FRINGE_REACH);
    float fringe = FRINGE_DENSITY * smoothstep(level, level + FRINGE_SOFTNESS, wisps);

    float body = smoothstep(0.0, EDGE_WIDTH, excess)
               * mix(BODY_DENSITY, CORE_DENSITY, smoothstep(CORE_START, CORE_FULL, excess));

    return veil + max(fringe, body);
}

// Density at a position, relative to frame.cloudLayer.z: BODY_DENSITY in the body of a cloud, up
// to CORE_DENSITY in its core, and a small fraction of that in the veil around it.
// 'viewDistance' is the distance from the camera in metres.
float cloudDensity(vec3 position, float viewDistance)
{
    float heightFraction = cloudHeightFraction(position.y);
    if (heightFraction <= 0.0 || heightFraction >= 1.0)
    {
        return 0.0;
    }

    CloudColumn column = sampleCloudColumn(position.xz);
    if (column.coverage < CLOUD_MIN_COVERAGE)
    {
        return 0.0;
    }

    vec3 billows;
    float profile;
    float cloudiness = cloudShape(position, column, heightFraction, billows, profile);
    float threshold = cloudThreshold(column.coverage);

    // Scaling by the height profile keeps the detail from creating cloud above or below the
    // band of altitudes this type of cloud occupies.
    float strength = frame.cloudLayer.w * profile;
    if (profile <= 0.0 || cloudiness + 0.5 * strength - threshold <= -CLOUD_REACH)
    {
        return 0.0; // too far below the threshold for any detail to bring cloud here
    }

    CloudDetail detail = cloudDetail(position, heightFraction, billows, viewDistance);
    float density = cloudDensityFromExcess(cloudiness - detail.folding * strength - threshold, detail.wisps);

    // Fade out at the top and bottom of the type's altitude band (matters once the threshold is low).
    return density * smoothstep(0.0, BAND_EDGE, profile);
}

#endif
