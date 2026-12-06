#ifndef SMARTGRASS_PAVING_GLSL
#define SMARTGRASS_PAVING_GLSL

#include "frame.glsl"

// The ground that is not lawn, because something else lies there: straight strips (a road, a
// footpath) and rectangular patches (a slab, a floor). Nothing grows on them, and whatever lies
// there is drawn over the lawn's ground by whoever put it there. Mirrors Lawn/PavedStrip.cs and
// Lawn/PavedPatch.cs.

const int PAVED_MOST = 6;     // PavedStrip.Most; the size of frame.paved
const int PATCHES_MOST = 32;  // PavedPatch.Most; half the size of frame.patches

// How far a spot on the ground (x, z) is from the nearest paving, in metres: negative on it,
// positive on the lawn (and zero or more where there is none at all).
float beyondPaving(vec2 ground)
{
    float beyond = 1e9;
    for (int i = 0; i < PAVED_MOST; i++)
    {
        vec4 strip = frame.paved[i];
        beyond = min(beyond, abs(dot(ground, strip.xy) - strip.z) - strip.w);
    }

    int patches = min(int(frame.patching.x), PATCHES_MOST);
    for (int i = 0; i < patches; i++)
    {
        vec4 place = frame.patches[2 * i];
        vec2 halfSize = frame.patches[2 * i + 1].xy;
        vec2 from = ground - place.xy;
        vec2 outside = abs(vec2(dot(from, place.zw), from.x * place.w - from.y * place.z)) - halfSize;
        beyond = min(beyond, max(outside.x, outside.y));
    }

    return beyond;
}

#endif
