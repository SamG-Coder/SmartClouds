#version 460
#extension GL_GOOGLE_include_directive : require

// The face of a clod or a stone (earth_lumps.vert): the same earth as the ground it stands on
// (include/earth_soil.glsl), rough with the same grit, lit by the same sun - on its own slope,
// in the shadow of the lumps beside it.

#include "include/earth_map.glsl"
#include "include/earth_soil.glsl"
#include "include/earth_light.glsl"

layout(location = 0) in vec3 inWorld;
layout(location = 1) in vec3 inNormal;
layout(location = 2) in float inUp;
layout(location = 3) flat in vec4 inLump;
layout(location = 4) flat in ivec2 inCell;

layout(location = 0) out vec4 outColour;

const float HAZE_DISTANCE = 6000.0;   // as for the ground (earth.frag)
const float THROWN_BACK = 0.07;       // likewise
const float HOLE_DEPTH = 0.5;
const float HOLE_SKY = 0.42;

void main()
{
    float seed = inLump.x, gravelly = inLump.y, loose = inLump.z;
    bool big = inLump.w > 0.5;
    vec3 toCamera = frame.camera.xyz - inWorld;
    float viewDistance = length(toCamera);
    vec3 toSun = frame.sun.xyz;
    float footprint = viewDistance * frame.camera.w;

    // Its face: rough all over, with the grit it is made of (a stone much less so).
    vec2 over = inWorld.xz + inWorld.y * vec2(0.71, -0.53);   // (so that its sides are rough as well as its top)
    Rough rough = roughAt(over, mix(FINE, SAND, gravelly), mix(mix(0.5, 0.8, loose), 0.2, gravelly), footprint, 24u);
    vec3 normal = normalize(normalize(inNormal) - vec3(rough.slope.x, 0.0, rough.slope.y) * 0.6);

    vec3 albedo;
    if (gravelly > 0.5)
    {
        albedo = mix(stoneColour(fract(seed * 5.77)), SAND_COLOUR, 0.28) * (0.92 + 0.16 * rough.high);
    }
    else
    {
        float patches = smoothNoise(inWorld.xz / 0.33, 51u) * 0.6 + smoothNoise(inWorld.xz / 0.085, 52u) * 0.4;
        float dry = saturate(mix(0.10, 0.92, loose) + (patches - 0.5) * 0.35 + 0.05);
        albedo = mix(TOPSOIL_DAMP, TOPSOIL_DRY, dry) * (0.88 + 0.24 * seed) * (0.84 + 0.32 * rough.high);
        albedo *= mix(vec3(1.04, 0.99, 0.94), vec3(0.96, 1.0, 1.05), fract(seed * 7.31));
    }

    // Darker down where it meets the ground: it is damp there, and sees little sky.
    albedo *= mix(0.80, 1.0, smoothstep(0.0, 0.45, inUp));
    float open = mix(0.36, 1.0, smoothstep(0.0, 0.6, inUp)) * mix(0.75, 1.0, rough.high);

    // The sun: past whatever solid stands near, and past the lumps on the sun's side of this one.
    Ground ground = groundAt(inWorld.xz);
    vec3 point = vec3(inWorld.x, inWorld.y - ground.height - landHeight(inWorld.xz), inWorld.z);
    EarthLight light = earthLightAt(inWorld, vec3(0.0, 1.0, 0.0));
    float sun = sunPastGrainsTo(point, bigLumps(loose, gravelly), toSun, big ? inCell : NO_CELL)
        * sunPastGrainsTo(point, lumps(loose, gravelly), toSun, big ? NO_CELL : inCell);

    float inHole = saturate(-ground.height / HOLE_DEPTH);
    vec3 skyLight = light.sky * mix(1.0, HOLE_SKY, inHole);
    vec3 thrownBack = light.sun * (max(toSun.y, 0.0) * THROWN_BACK * mix(1.0, 0.4, inHole));
    vec3 colour = albedo * (light.sun * max(dot(normal, toSun), 0.0) * sun + (skyLight * skyFacing(normal) + thrownBack) * open);

    vec3 sky = texelFetch(skyImage, ivec2(gl_FragCoord.xy), 0).rgb;
    outColour = vec4(mix(sky, colour, exp(-viewDistance / HAZE_DISTANCE)), 1.0);
}
