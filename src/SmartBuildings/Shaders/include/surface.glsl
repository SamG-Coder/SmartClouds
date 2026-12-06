#ifndef SMARTBUILDINGS_SURFACE_GLSL
#define SMARTBUILDINGS_SURFACE_GLSL

#include "building_common.glsl"

// ---- What a material is, at one point ----
// A material describes each point of a face as a little piece of surface with a shape of its
// own: every crack, pit and grain is relief - the surface standing above or below the flat of
// the wall and sloping this way or that - and how it looks follows from how the light strikes
// that. The frame is the face's: x along it, y up it, z out of the wall.
struct Relief
{
    vec3 colour;   // of the material there
    vec2 slope;    // how the surface leans: its rise over run along the face and up it; its normal is (-slope, 1)
    float open;    // how much of the light from all round reaches it: 1 on the flat of the wall, less in a hollow
    float shine;   // how tight a highlight it makes: low for a rough surface, high for a smooth one
    float mirror;  // how much of a highlight it makes at all, 0 to 1: none where it is broken or dusty
};

// ---- What that sends back ----
// Every kind of material ends in one of these, and none of them needs to know how the light is
// found (building_light.glsl) or what happens to it after.
struct Surface
{
    vec3 inSun;  // share of the sun's light sent back towards the camera: the colour, times how squarely the sun
                 // strikes the point, times how much of it gets there, plus what the surface mirrors of it
    vec3 inSky;  // share of the light from all round sent back: the colour, times how open the point lies to it
};

const float REFLECTANCE = 0.04;   // share of light a smooth surface of clay or mortar mirrors, seen square on
const float SKY_TILT = 0.35;      // a surface leaning up towards the sky takes this much more light from all round, one leaning down as much less
const float SUN_GRAZES = 0.05;    // the sun has to stand this far in front of a face (as the cosine of its angle to it) to light its relief fully
const float GRAZING_LIMIT = 0.25; // highlights do not grow without bound as the view flattens: this stands in for the roughness that hides them

// The light a piece of relief sends back.
// sun, view  unit vectors towards the sun and the camera, in the face's frame
// reached    share of the sun's light that gets to the point past whatever stands in its way
// lent       sunlight that reaches it by way of its lit surroundings, as a share of the sun on the flat wall
Surface lit(Relief relief, vec3 sun, vec3 view, float reached, float lent)
{
    vec3 normal = normalize(vec3(-relief.slope, 1.0));

    // A wall that faces away from the sun is in its own shade, however its small bumps lean.
    reached *= smoothstep(0.0, SUN_GRAZES, sun.z);
    float facing = max(dot(normal, sun), 0.0);

    // What it mirrors: a broad highlight, as rough things make.
    vec3 halfway = normalize(sun + view + vec3(0.0, 0.0, 1e-4));
    float highlight = (relief.shine + 2.0) / 8.0 * pow(max(dot(normal, halfway), 0.0), relief.shine)
                    * REFLECTANCE * relief.mirror * step(1e-4, facing) / max(dot(normal, view), GRAZING_LIMIT);

    Surface surface;
    surface.inSun = relief.colour * (facing * reached + lent * max(sun.z, 0.0) * (1.0 - reached)) + vec3(highlight * reached);
    surface.inSky = relief.colour * relief.open * clamp(1.0 + SKY_TILT * normal.y, 0.5, 1.5);
    return surface;
}

#endif
