#ifndef SMARTGRASS_PAVING_GLSL
#define SMARTGRASS_PAVING_GLSL

#include "frame.glsl"

// The strips of ground that are not lawn, because something else (a road, a path) lies there.
// Nothing grows on them, and whatever lies there is drawn over the lawn's ground by whoever put
// it there. Mirrors Lawn/PavedStrip.cs.

const int PAVED_MOST = 6;  // PavedStrip.Most; the size of frame.paved

// How far a spot on the ground (x, z) is from the nearest paved strip, in metres: negative on a
// strip, positive on the lawn (and zero or more where there are no strips at all).
float beyondPaving(vec2 ground)
{
    float beyond = 1e9;
    for (int i = 0; i < PAVED_MOST; i++)
    {
        vec4 strip = frame.paved[i];
        beyond = min(beyond, abs(dot(ground, strip.xy) - strip.z) - strip.w);
    }

    return beyond;
}

#endif
