#version 460
#extension GL_GOOGLE_include_directive : require

// Everything behind the blades: the ground, water on it, and above the land the sky. Drawn as one
// screen-covering triangle; each pixel follows its own view ray down to the ground - the plane
// y = 0, or the land the lawn is handed (include/land.glsl), which the ray steps over until it
// passes under it. The ray gives the ground position exactly, which interpolating across polygons
// would not, and at this scale a fraction of a millimetre shows.
// The sky is not drawn here: it arrives as a finished picture (include/daylight.glsl) and is
// copied wherever the ground is not.

#include "include/ground.glsl"
#include "include/paving.glsl"
#include "include/worked.glsl"
#include "include/far_tiles.glsl"

layout(location = 0) in vec2 inUv;
layout(location = 0) out vec4 outColour;

// Distance (m) over which the air fades the lawn into the haze. What it fades into is the sky
// picture's own idea of the ground at that pixel: far-off land seen through the same air.
const float HAZE_DISTANCE = 6000.0;

// On land the far hills and mountains are seen through more air than the flat lawn ever is: on a
// clear day a range 20 km off is still a range, bluer and paler, not the sky. (Judged, not measured.)
// What they fade into is the sky without its clouds (daylight.glsl, clearSkyIn): the clouds are behind them.
const float LAND_HAZE_DISTANCE = 16000.0;

// ---- Following a ray over the land ----

// How far a ray is followed (m); past that the land is lost in the haze.
const float FARTHEST = 40000.0;

// A step goes at most this share of the ray's height above the land: little enough that a slope
// as steep as 1.5 in 1 rising ahead of it is not stepped through.
const float STEP_SHARE = 0.4;

// ... and at least this share of the way the ray has come, plus a little: far off, the land is
// coarse, and an exact answer would cost many steps for nothing.
const float LEAST_STEP = 0.006;

// The surface a ray meets: the ground, or water standing on it.
float surfaceAt(vec2 xz)
{
    vec2 land = landAt(xz);
    return land.x + land.y;
}

// How far the plants on the far tiles may stand over the ground (m): a ray passing nearer than this
// over a far ridge may meet them (FarTiles.TallestPlants).
const float FAR_PLANTS = 0.6;

// How far along a ray (from 'eye', 'direction' of length 1) it first meets the land's surface; and,
// past where the far tiles start, how near it passes over the land (m), and where.
bool followRay(vec3 eye, vec3 direction, out float along, out float nearestAlong, out float nearestGap)
{
    float highest = frame.land.w + 1.0;
    along = 0.0;
    nearestAlong = 0.0;
    nearestGap = 1e9;
    float gap = eye.y - surfaceAt(eye.xz);
    if (gap < 0.0)
    {
        return false;   // the eye is under the land (in a hill, or under water): nothing to see
    }

    if (eye.y > highest)
    {
        // Above everything: nothing to meet until the ray is down to the highest ground.
        if (direction.y >= 0.0)
        {
            return false;
        }

        along = (eye.y - highest) / -direction.y;
        vec3 there = eye + direction * along;
        gap = there.y - surfaceAt(there.xz);
    }

    for (int n = 0; n < 512; n++)
    {
        float next = along + max(gap * STEP_SHARE, LEAST_STEP * along + 0.002);
        vec3 there = eye + direction * next;
        float nextGap = there.y - surfaceAt(there.xz);
        if (nextGap < 0.0)
        {
            // It has passed under between the last two steps: halve the difference until it is
            // small, then take the straight line between the heights on either side.
            float above = along, below = next, gapAbove = gap, gapBelow = nextGap;
            for (int k = 0; k < 10; k++)
            {
                float middle = 0.5 * (above + below);
                vec3 at = eye + direction * middle;
                float g = at.y - surfaceAt(at.xz);
                if (g < 0.0)
                {
                    below = middle;
                    gapBelow = g;
                }
                else
                {
                    above = middle;
                    gapAbove = g;
                }
            }

            along = above + (below - above) * gapAbove / max(gapAbove - gapBelow, 1e-9);
            return true;
        }

        along = next;
        gap = nextGap;
        if (gap < nearestGap && along >= frame.farTiles.x)
        {
            nearestGap = gap;
            nearestAlong = along;
        }

        if (along > FARTHEST || (there.y > highest && direction.y >= 0.0))
        {
            return false;
        }
    }

    return false;
}

// ---- Water ----

// How quickly water takes each colour out of the light that passes through it (1/m): red first.
const vec3 WATER_ABSORBS = vec3(0.60, 0.30, 0.32);

// The colour of the light the water itself scatters back (as a share of the light arriving): what a
// deep lake looks like when nothing of its bed shows.
const vec3 WATER_BODY = vec3(0.020, 0.026, 0.018);

// How much darker the bed is than the same ground dry.
const float WET_BED = 0.45;

// How rough its surface is: the power of the highlight the sun makes on it.
const float WATER_SMOOTH = 260.0;

// The sky as the camera's picture shows it in a direction, where the picture reaches; otherwise
// the light of the whole sky, which is near enough for a glance into water.
vec3 skyInDirection(vec3 direction, Daylight light)
{
    vec4 clip = frame.viewProjection * vec4(frame.cameraPosition.xyz + direction * 1000.0, 1.0);
    if (clip.w > 0.0 && direction.y > 0.0)
    {
        vec2 uv = clip.xy / clip.w * 0.5 + 0.5;
        vec2 inside = min(uv, 1.0 - uv);
        float shown = smoothstep(0.0, 0.08, min(inside.x, inside.y));
        if (shown > 0.0)
        {
            return mix(light.sky, textureLod(skyImage, uv, 0.0).rgb, shown);
        }
    }

    return light.sky;
}

// Light leaving a spot of the water's surface towards the camera.
vec3 shadeWater(vec3 surface, vec3 direction, float viewDistance, float depth, Cover cover)
{
    vec2 xz = surface.xz;
    Daylight light = daylightAt(xz);
    vec3 toSun = frame.sunDirection.xyz;

    // Ripples tilt the surface, more where the wind is stronger and less far off, where they are
    // smaller than a pixel and only the average shows.
    vec2 drift = frame.windDrift.xy * 0.4;
    float near = 1.0 - smoothstep(20.0, 300.0, viewDistance);
    vec2 ripple = (textureLod(noiseMap, (xz + drift) / 3.1, 0.0).rg - 0.5)
                + 0.6 * (textureLod(noiseMap, (xz - 0.7 * drift) / 0.83 + 0.37, 0.0).ba - 0.5);
    float wavy = (0.05 + 0.04 * frame.wind.z) * near;
    vec3 normal = normalize(vec3(ripple.x * wavy, 1.0, ripple.y * wavy));

    float looking = max(dot(-direction, normal), 0.02);
    float fresnel = 0.02 + 0.98 * pow(1.0 - looking, 5.0);
    vec3 mirrored = reflect(direction, normal);
    mirrored.y = abs(mirrored.y);
    vec3 sky = skyInDirection(mirrored, light);

    // What comes up out of it: its bed, through water that takes the red out first, and the light
    // the water scatters back itself, more of it the deeper it is.
    vec3 bedAt = vec3(xz.x, surface.y - depth, xz.y);
    vec3 bed = shadeGround(bedAt, viewDistance, looking, vec3(0.0, 1.0, 0.0), cover) * WET_BED;
    vec3 through = exp(-WATER_ABSORBS * depth * (1.0 + 1.0 / looking));
    vec3 body = WATER_BODY * lightOnLevelGround(light) * (1.0 - through);
    vec3 under = bed * through + body;

    // And the sun on its ripples.
    vec3 halfway = normalize(toSun - direction);
    float glint = pow(max(dot(normal, halfway), 0.0), WATER_SMOOTH) * (WATER_SMOOTH + 2.0) / 8.0 / looking;
    vec3 sun = light.sun * glint * fresnel * step(0.0, toSun.y);

    return mix(under, sky, fresnel) + sun;
}

void main()
{
    vec3 sky = texelFetch(skyImage, ivec2(gl_FragCoord.xy), 0).rgb;

    vec2 ndc = inUv * 2.0 - 1.0;
    vec3 direction = normalize(
        frame.cameraForward.xyz
        + frame.cameraRight.xyz * (ndc.x * frame.cameraRight.w + frame.capture.y)
        - frame.cameraUp.xyz * (ndc.y * frame.cameraUp.w - frame.capture.z));
    bool picture = frame.capture.x > 0.5;
    vec3 eye = frame.cameraPosition.xyz;
    if (frame.bake.x > 0.5)
    {
        // A swatch: straight down, every ray parallel.
        eye += frame.bake.y * (frame.cameraRight.xyz * ndc.x - frame.cameraUp.xyz * ndc.y);
        direction = frame.cameraForward.xyz;
    }

    bool lawnDrawn = frame.groundLight.w > 0.5;
    float viewDistance;
    float nearestAlong = 0.0, nearestGap = 1e9;
    bool found;
    if (landShaped())
    {
        found = lawnDrawn && followRay(eye, direction, viewDistance, nearestAlong, nearestGap);

        // (A far tile's picture holds its tile and what stands in front of it: no further than its far distance.)
        if (found && picture && viewDistance * dot(direction, frame.cameraForward.xyz) > frame.farTiles.x)
        {
            found = false;
        }
    }
    else
    {
        found = lawnDrawn && direction.y < -1e-4 && eye.y > 0.0;
        viewDistance = found ? -eye.y / direction.y : 0.0;
    }

    // (How the ground moves from pixel to pixel, for the swatches' mip levels: worked out here, where
    // every pixel of the screen is still taking part.)
    vec3 probe = eye + direction * (found ? viewDistance : 1e4);
    swatchDx = dFdx(probe.xz);
    swatchDy = dFdy(probe.xz);

    bool farTiles = !picture && frame.farTiles.w > 0.0;
    if (!found)
    {
        // Passing just over a far ridge, the ray may meet the plants standing on it, against the sky.
        vec3 plants;
        float t = nearestAlong;
        float shown = farTiles && landShaped() && nearestGap < FAR_PLANTS ? farGroundAt(eye, direction, false, t, plants) : 0.0;
        if (shown > 0.0)
        {
            float clear = exp(-t / LAND_HAZE_DISTANCE);
            outColour = vec4(mix(sky, mix(clearSkyIn(direction), plants, clear), shown), 1.0);
            vec4 at = frame.viewProjection * vec4(eye + direction * t, 1.0);
            gl_FragDepth = clamp(at.z / at.w, 0.0, 1.0);
            return;
        }

        outColour = vec4(sky, 1.0);
        gl_FragDepth = 1.0;
        return;
    }

    vec3 position = eye + direction * viewDistance;
    vec3 colour = vec3(0.0);
    bool farTile = farTiles && viewDistance >= frame.farTiles.x;
    if (landShaped())
    {
        vec2 land = landAt(position.xz);
        Cover cover = coverAt(position.xz);
        if (land.y > 0.01)
        {
            colour = shadeWater(position, direction, viewDistance, land.y, cover);
        }
        else
        {
            vec3 up = groundNormal(position.xz);
            float steepness = max(dot(-direction, up), 0.02);
            float t = viewDistance;
            float shown = farTile ? farGroundAt(eye, direction, true, t, colour) : 0.0;
            if (shown < 1.0)
            {
                vec3 own = shadeGround(position, viewDistance, steepness, up, cover);
                colour = shown > 0.0 ? mix(own, colour, shown) : own;
            }

            // (Where the ray meets the plants, in front of the ground.)
            if (shown > 0.0)
            {
                viewDistance = t;
                position = eye + direction * t;
            }
        }
    }
    else
    {
        position.y = 0.0;
        Cover cover = settingsCover();
        float t = viewDistance;
        float shown = farTile ? farGroundAt(eye, direction, true, t, colour) : 0.0;
        if (shown < 1.0)
        {
            vec3 own = shadeGround(position, viewDistance, -direction.y, vec3(0.0, 1.0, 0.0), cover);
            colour = shown > 0.0 ? mix(own, colour, shown) : own;
        }

        if (shown > 0.0)
        {
            viewDistance = t;
            position = eye + direction * t;
        }
    }

    // (A far tile's picture is drawn without the air: it is put on where the picture is shown.)
    float clear = picture ? 1.0 : exp(-viewDistance / (landShaped() ? LAND_HAZE_DISTANCE : HAZE_DISTANCE));
    vec3 air = landShaped() ? clearSkyIn(direction) : sky;
    outColour = vec4(mix(air, colour, clear), 1.0);

    // The blades are depth tested against the ground they stand on. On the paved strip the
    // lawn's ground is drawn as far away as can be, so that whatever lies there - below the
    // lawn's level, as a road is - is drawn over it; and where that leaves a sample uncovered,
    // at an edge or beyond its far end, lawn shows and not a hole. The same where the ground has
    // been worked: the earth there, in a hole or on a heap, is drawn by whoever keeps it.
    vec4 clip = frame.viewProjection * vec4(position, 1.0);
    bool left = beyondPaving(position.xz) < 0.0 || groundIsWorked(position.xz);
    gl_FragDepth = left ? 1.0 : clamp(clip.z / clip.w, 0.0, 1.0);
}
