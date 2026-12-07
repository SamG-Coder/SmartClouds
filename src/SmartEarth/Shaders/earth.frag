#version 460
#extension GL_GOOGLE_include_directive : require

// What the worked ground is made of. The mesh (earth.vert) is the smooth shape of holes and
// heaps with their larger clods; here every pixel of it is given its earth - crumbs and clods of
// topsoil, or the sand and stones from underneath, with the roots and dead stems that lie on
// them (include/earth_soil.glsl) - and lit: each lump by the sun on its own slope, in the
// shadow of the ones beside it.

#include "include/earth_map.glsl"
#include "include/earth_soil.glsl"
#include "include/earth_light.glsl"

layout(location = 0) in vec3 inWorld;   // world position (m)

layout(location = 0) out vec4 outColour;

// Distance (m) over which the air fades the ground into the haze, as it does the lawn (the same
// number as in the lawn's backdrop.frag).
const float HAZE_DISTANCE = 6000.0;

// A surface seen nearly edge-on covers no more ground per pixel than one seen at this slant.
const float FLATTEST_VIEW = 0.10;

// How deep a hole (m) lets in this share of the sky's light at its bottom.
const float HOLE_DEPTH = 0.5;
const float HOLE_SKY = 0.42;

// How far roots, stems and dead blades lie above the crumbs they rest on (m): what their shadows are cast from.
const float ROOT_LIFT = 0.0012;
const float STEM_LIFT = 0.0028;
const float BLADE_LIFT = 0.0020;

// Nothing that lies on earth lies straight: how far roots and stems wander from the line they are
// drawn on (m), and over what length (m).
const float WANDER = 0.0020;
const float WANDER_LENGTH = 0.012;

// How much lighter and darker earth is from pixel to pixel where its crumbs are too small to show.
const float GRAININESS = 0.42;

// Light that sunlit earth throws back into its own shadows and creases, as a share of the sunlight on level ground.
const float THROWN_BACK = 0.07;

// The colour of a root or stem with this random number.
vec3 rootColour(float seed)
{
    return mix(ROOT_DARK, ROOT_PALE, fract(seed * 3.7));
}

vec3 stemColour(float seed)
{
    float pick = fract(seed * 5.3);
    vec3 colour = pick < 0.5 ? mix(STEM_PALE, STEM_GOLD, pick * 2.0) : mix(STEM_GOLD, STEM_GREY, pick * 2.0 - 1.0);
    return colour * (0.8 + 0.4 * fract(seed * 11.1));
}

void main()
{
    vec2 xz = inWorld.xz;
    Ground ground = groundAt(xz);
    if (ground.cover > 1.0 - 1e-3)
    {
        discard;   // untouched: the lawn's own ground is there
    }

    vec3 toCamera = frame.camera.xyz - inWorld;
    float viewDistance = length(toCamera);
    vec3 view = toCamera / viewDistance;
    vec3 toSun = frame.sun.xyz;

    vec2 lie = groundSlopeAt(xz);
    vec3 smoothNormal = normalize(vec3(-lie.x, 1.0, -lie.y));
    float footprint = viewDistance * frame.camera.w / max(dot(smoothNormal, view), FLATTEST_VIEW);

    // The earth itself.
    // (What a lawn leaves lying when it is raked off lies on ground that is still the ground it grew on.)
    float surface = 1.0 - smoothstep(0.03, 0.10, abs(ground.height));
    float litter = surface * (1.0 - smoothstep(0.35, 0.8, ground.loose));
    float gravelly = gravelAt(xz, ground.gravel);

    // (Near the camera the clods and stones are lumps drawn on their own: here they are then only the dark they cast.)
    float away = length(vec3(xz - frame.camera.xz, frame.camera.y));
    vec2 shaped = vec2(smoothstep(0.75 * LUMPS_TO, LUMPS_TO, away), smoothstep(0.75 * BIG_LUMPS_TO, BIG_LUMPS_TO, away));
    Soil soil = soilAt(xz, gravelly, ground.loose, litter, footprint, toSun, shaped);

    vec2 tilt = lie + soil.slope;
    vec3 normal = normalize(vec3(-tilt.x, 1.0, -tilt.y));

    EarthLight light = earthLightAt(inWorld, smoothNormal);
    float inHole = saturate(-ground.height / HOLE_DEPTH);
    vec3 skyLight = light.sky * mix(1.0, HOLE_SKY, inHole);
    vec3 thrownBack = light.sun * (max(toSun.y, 0.0) * THROWN_BACK * mix(1.0, 0.4, inHole));
    vec3 colour = soil.albedo * (light.sun * max(dot(normal, toSun), 0.0) * soil.sun + (skyLight * skyFacing(normal) + thrownBack) * soil.sky);

    // What lies on it: fine roots through topsoil that has been dug, dead stems on ground the lawn has left.
    float topsoil = 1.0 - gravelly;
    // (Roots come in tangles: where one is there are more. Straw likewise lies where it was dropped or has blown together.)
    float strewn = smoothstep(0.38, 0.78, smoothNoise(xz / 0.23, 75u));
    float tangled = smoothstep(0.42, 0.75, smoothNoise(xz / 0.11, 73u));
    StrandKind roots = StrandKind(
        0.035, topsoil * mix(0.10, 0.45 + 1.55 * tangled, ground.loose), vec2(0.012, 0.065), vec2(0.0004, 0.0009), vec2(8.0, 60.0), 71u);
    StrandKind stems = StrandKind(
        0.10, mix(0.05, 0.20 + (0.35 + 1.5 * strewn) * litter, topsoil), vec2(0.03, 0.20), vec2(0.0011, 0.0034), vec2(0.5, 6.0), 72u);
    StrandKind blades = StrandKind(
        0.13, mix(0.03, 0.22 + 0.5 * litter, topsoil), vec2(0.018, 0.060), vec2(0.0022, 0.0042), vec2(2.0, 16.0), 74u);
    vec2 wandered = xz + WANDER * 2.0 * (vec2(smoothNoise(xz / WANDER_LENGTH, 91u), smoothNoise(xz / WANDER_LENGTH + 37.1, 92u)) - 0.5);
    vec2 sunwards = toSun.xz / max(toSun.y, 0.2);
    float shadowed = toSun.y > 0.02 ? (luminance(light.sun) > 0.0 ? 0.72 : 0.2) : 0.0;
    if (footprint < 0.004)
    {
        colour *= 1.0 - shadowed * strandAt(wandered + sunwards * ROOT_LIFT, roots, footprint).cover;
        Strand root = strandAt(wandered, roots, footprint);
        if (root.cover > 0.0)
        {
            vec3 rounded = normalize(smoothNormal + vec3(root.side.x, 0.0, root.side.y) * root.across * 0.8);
            vec3 lit = rootColour(root.seed) * (light.sun * max(dot(rounded, toSun), 0.0) * mix(1.0, soil.sun, 0.5) + skyLight * skyFacing(rounded) + thrownBack);
            colour = mix(colour, lit, root.cover);
        }
    }

    if (footprint < 0.012)
    {
        // Dead blades of grass, flat on the earth: wide, and streaked along their length.
        vec2 straighter = mix(xz, wandered, 0.35);
        colour *= 1.0 - shadowed * strandAt(straighter + sunwards * BLADE_LIFT, blades, footprint).cover;
        Strand blade = strandAt(straighter, blades, footprint);
        if (blade.cover > 0.0)
        {
            vec3 cupped = normalize(smoothNormal + vec3(blade.side.x, 0.0, blade.side.y) * blade.across * 0.35);
            float streaks = 0.82 + 0.18 * cos(blade.across * 9.0 + blade.seed * 20.0);
            vec3 tint = mix(BLADE_TAN, BLADE_PALE, fract(blade.seed * 4.9)) * streaks;
            vec3 lit = tint * (light.sun * max(dot(cupped, toSun), 0.0) * mix(1.0, soil.sun, 0.3) + skyLight * skyFacing(cupped) + thrownBack);
            colour = mix(colour, lit, blade.cover);
        }

        colour *= 1.0 - shadowed * strandAt(straighter + sunwards * STEM_LIFT, stems, footprint).cover;
        Strand stem = strandAt(straighter, stems, footprint);
        if (stem.cover > 0.0)
        {
            vec3 rounded = normalize(smoothNormal + vec3(stem.side.x, 0.0, stem.side.y) * stem.across * 0.8);
            vec3 lit = stemColour(stem.seed) * (light.sun * max(dot(rounded, toSun), 0.0) * mix(1.0, soil.sun, 0.35) + skyLight * skyFacing(rounded) + thrownBack);
            colour = mix(colour, lit, stem.cover);
        }
    }

    // Earth is never smooth, however far off: where its crumbs are too small in the picture to be
    // told apart they still leave it grainy - lighter and darker from one pixel to the next.
    float grainSize = log2(max(footprint, 1e-5) * 1.7);
    float coarser = fract(grainSize);
    float grain = mix(smoothNoise(xz / exp2(floor(grainSize)), 131u), smoothNoise(xz / exp2(floor(grainSize) + 1.0), 132u), coarser);
    colour *= 1.0 + GRAININESS * (grain - 0.5) * (1.0 - seenAt(footprint, 0.9 * CRUMB));

    // Where lawn is left the earth shows through it raggedly, and not at all where the lawn is whole.
    float ragged = smoothNoise(xz / 0.035, 81u);
    float shows = smoothstep(0.03, 0.42, (1.0 - ground.cover) * (0.55 + 0.9 * ragged));

    vec3 sky = texelFetch(skyImage, ivec2(gl_FragCoord.xy), 0).rgb;
    outColour = vec4(mix(sky, colour, exp(-viewDistance / HAZE_DISTANCE)), shows);
}
