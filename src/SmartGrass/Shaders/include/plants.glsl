#ifndef SMARTGRASS_PLANTS_GLSL
#define SMARTGRASS_PLANTS_GLSL

#include "materials.glsl"
#include "blade.glsl"

// WHAT grows on the ground and lies on it, sorted as what covers the ground is sorted (land.glsl,
// Cover): grasses.glsl, litter.glsl, herbs.glsl. This file has what they share.
//
// WHAT grows on the lawn. Each function describes one blade of one kind of plant, from nothing
// but the cell it stands in, its slot in that cell, the lawn map, what covers the ground there and
// the lie of the ground under it (land.glsl). Three kinds make up a lawn:
//
//   tufts   grass grows in tufts: a few dozen blades fanning out of one crown, upright in the
//           middle and lying almost flat at the rim. A tuft is either alive (green, with the odd
//           dry blade) or dead (straw, and more collapsed).
//   thatch  the dead grass of earlier seasons, lying in a loose mat a centimetre or two deep.
//           Each strand rests at its own height, so they cross over and shade one another.
//   weeds   rosettes of broad leaves pressed against the ground.
//
// What makes a dry lawn look like one is the mix: pale strands catching the sun, the dark gaps
// between them, and green tufts standing out of the mat.

const uint SALT_THATCH = 11u;
const uint SALT_TUFT = 23u;
const uint SALT_WEED = 37u;
const uint SALT_TUSSOCK = 53u;

// 'age': 0 = recently dead, mostly pale and golden; 1 = long dead, mostly grey and brown.
void setDeadMaterial(inout Blade blade, inout uint state, float age)
{
    float pick = pow(nextRandom(state), mix(1.5, 0.5, age));
    blade.baseColour = strawColour(pick) * mix(0.8, 1.1, nextRandom(state));
    blade.tipColour = blade.baseColour;
    blade.tipStart = 1.0;
    blade.gloss = 0.45;
    blade.glow = 0.25;
}

// 'freshness': 0 = about to die back, 1 = thriving.
void setLivingMaterial(inout Blade blade, inout uint state, float freshness)
{
    blade.baseColour = mix(LEAF_DEEP, LEAF_BRIGHT, nextRandom(state)) * mix(0.85, 1.15, nextRandom(state));

    // Blades die from the tip: the drier the lawn, the further down the straw colour reaches.
    blade.tipColour = mix(blade.baseColour, STRAW_GOLD, saturate(1.1 - freshness) * nextRandom(state));
    blade.tipStart = mix(0.55, 0.95, nextRandom(state));
    blade.gloss = 0.7;
    blade.glow = 0.6;
}

Blade noBlade()
{
    Blade blade;
    blade.root = blade.bend = blade.tip = vec3(0.0);
    blade.facing = vec2(1.0, 0.0);
    blade.width = blade.outline = blade.roll = blade.twist = blade.present = 0.0;
    blade.baseColour = blade.tipColour = vec3(0.0);
    blade.tipStart = 1.0;
    blade.gloss = blade.glow = 0.0;
    blade.canopy = 0.01;
    blade.ground = 0.0;
    return blade;
}

#include "grasses.glsl"
#include "litter.glsl"
#include "herbs.glsl"

#endif
