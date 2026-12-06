#ifndef SMARTGRASS_PAVING_GLSL
#define SMARTGRASS_PAVING_GLSL

#include "frame.glsl"

// The strip of ground that is not lawn, because something else (a road) lies there. Nothing
// grows on it, and whatever lies there is drawn over the lawn's ground by whoever put it there.
// Mirrors PavedStrip.Beyond in Lawn/PavedStrip.cs.

// How far a spot on the ground (x, z) is from the paved strip, in metres: negative on the strip,
// positive on the lawn.
float beyondPaving(vec2 ground)
{
    vec2 from = ground - frame.paved.xy;
    return abs(from.x * frame.paved.w - from.y * frame.paved.z) - frame.pavedSize.x;
}

#endif
