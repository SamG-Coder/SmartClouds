#ifndef SMARTGRASS_MATERIALS_GLSL
#define SMARTGRASS_MATERIALS_GLSL

#include "lawn.glsl"
#include "common.glsl"

// The colours of everything on the lawn (albedo, linear RGB), in one place so that they can be
// tuned against photographs together.

const vec3 LEAF_DEEP = vec3(0.085, 0.140, 0.040);    // older blades in the middle of a tuft
const vec3 LEAF_BRIGHT = vec3(0.200, 0.255, 0.080);  // young growth
const vec3 WEED_LEAF = vec3(0.070, 0.115, 0.055);    // greyer and bluer than grass

const vec3 STRAW_PALE = vec3(0.78, 0.64, 0.41);      // bleached by the sun
const vec3 STRAW_GOLD = vec3(0.58, 0.41, 0.195);
const vec3 STRAW_GREY = vec3(0.37, 0.31, 0.23);      // weathered
const vec3 STRAW_BROWN = vec3(0.25, 0.15, 0.07);     // rotting, and the crowns of dead tufts

const vec3 SOIL = vec3(0.105, 0.086, 0.078);         // dry, crumbly earth
const vec3 SOIL_PALE = vec3(0.175, 0.150, 0.133);    // dust, and the tops of clods
const vec3 LITTER = vec3(0.480, 0.380, 0.210);       // chaff: crumbs of dead grass lying on the surface

// One of the colours dead grass takes; 'pick' in [0, 1).
vec3 strawColour(float pick)
{
    if (pick < 0.45)
    {
        return mix(STRAW_PALE, STRAW_GOLD, pick / 0.45);
    }

    if (pick < 0.82)
    {
        return mix(STRAW_GOLD, STRAW_GREY, (pick - 0.45) / 0.37);
    }

    return mix(STRAW_GREY, STRAW_BROWN, (pick - 0.82) / 0.18);
}

// The colour of what lies on the ground at a spot - thatch, with soil showing through where it
// is thin - and of the plants standing on it, each taken as a whole.
vec3 lawnFloorAlbedo(Lawn lawn)
{
    return mix(SOIL, mix(STRAW_PALE, STRAW_GREY, 0.5), lawn.thatch * 0.85);
}

vec3 lawnPlantAlbedo(Lawn lawn)
{
    vec3 living = mix(LEAF_DEEP, LEAF_BRIGHT, 0.5);
    vec3 dead = mix(STRAW_GOLD, STRAW_GREY, 0.4);
    return mix(dead, living, lawn.vitality);
}

// The colour of a stretch of lawn taken as a whole: the tint of the light that the lawn hands
// on between its own blades.
vec3 lawnAlbedo(Lawn lawn)
{
    return mix(lawnFloorAlbedo(lawn), lawnPlantAlbedo(lawn), saturate(lawn.cover * 1.3));
}

#endif
