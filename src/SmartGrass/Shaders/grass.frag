#version 460
#extension GL_GOOGLE_include_directive : require

// Lights one blade of grass. A blade is a thin, slightly glossy, slightly translucent ribbon:
//   - the side facing the sun reflects it (matt colour plus a sheen)
//   - the side facing away still glows, because part of the light comes through
//   - the sky and the plants around light whatever the sun does not reach (include/ambient.glsl)
// How much sun and sky there is at the blade's spot comes from the sky's maps (include/daylight.glsl),
// so a cloud passing overhead takes the sun off it.

#include "include/shadow.glsl"
#include "include/ambient.glsl"

layout(location = 0) in vec3 inPosition;
layout(location = 1) in vec3 inNormal;
layout(location = 2) in vec3 inSide;
layout(location = 3) in vec3 inRibbon;               // x = across (-1..1), y = along (0..1), z = coverage
layout(location = 4) flat in vec3 inBaseColour;
layout(location = 5) flat in vec3 inTipColour;
layout(location = 6) flat in vec4 inMaterial;        // x = tip start, y = gloss, z = glow, w = canopy height (m)
layout(location = 7) flat in vec4 inLawn;            // the lawn where it grows: vitality, cover, vigour, thatch
layout(location = 8) flat in vec4 inGround;          // xyz = the colour of the bare ground there, w = the ground's height (m)

layout(location = 0) out vec4 outColour;

// A blade is folded along its midrib into a shallow V; this is how far each half tilts.
const float FOLD = 0.45;

// Length of the stretch over which a blade's colour turns into its tip colour.
const float TIP_BLEND = 0.3;

const float SHEEN_STRENGTH = 0.5;

void main()
{
    float across = inRibbon.x;
    float along = inRibbon.y;
    float tipStart = inMaterial.x;
    float gloss = inMaterial.y;
    float glow = inMaterial.z;
    float heightInCanopy = saturate((inPosition.y - inGround.w) / inMaterial.w);

    vec3 toCamera = normalize(frame.cameraPosition.xyz - inPosition);
    vec3 toSun = frame.sunDirection.xyz;

    // Both sides of the ribbon are drawn; light the one we are looking at.
    vec3 normal = normalize(inNormal - inSide * across * FOLD);
    if (dot(normal, toCamera) < 0.0)
    {
        normal = -normal;
    }

    // Colour: the tip colour takes over towards the tip, and the midrib is a little darker.
    vec3 albedo = mix(inBaseColour, inTipColour, smoothstep(tipStart, tipStart + TIP_BLEND, along));
    albedo *= 0.86 + 0.14 * smoothstep(0.0, 0.35, abs(across));

    Daylight light = daylightAt(inPosition.xz);
    vec3 sun = light.sun * sunVisibility(inPosition, heightInCanopy);
    float facingSun = dot(normal, toSun);

    // Sun on the side we see, and sun on the far side shining through. Light that has passed
    // through a leaf has lost more of the colours the leaf absorbs, so it is more saturated.
    vec3 through = albedo * albedo / max(luminance(albedo), 1e-3);
    vec3 colour = albedo * sun * max(facingSun, 0.0)
                + through * sun * max(-facingSun, 0.0) * glow;

    // Sheen: the waxy surface mirrors the sun over a narrow range of angles.
    vec3 halfway = normalize(toSun + toCamera);
    float power = mix(6.0, 70.0, gloss);
    float mirror = pow(max(dot(normal, halfway), 0.0), power) * (power + 2.0) / 8.0;
    float fresnel = 0.04 + 0.96 * pow(1.0 - max(dot(halfway, toCamera), 0.0), 5.0);
    colour += sun * max(facingSun, 0.0) * mirror * fresnel * gloss * SHEEN_STRENGTH * PI;

    // Everything that does not come straight from the sun.
    colour += albedo * ambientLight(normal, heightInCanopy, Lawn(inLawn.x, inLawn.y, inLawn.z, inLawn.w, inGround.xyz), light);

    // Alpha becomes the share of the pixel's samples that are written (alpha to coverage).
    outColour = vec4(colour, inRibbon.z);
}
