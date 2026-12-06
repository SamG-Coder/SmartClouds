#ifndef SMARTTREES_TREE_WIND_GLSL
#define SMARTTREES_TREE_WIND_GLSL

#include "tree_frame.glsl"
#include "tree_common.glsl"
#include "tree_draw.glsl"

// A tree in the wind moves at three sizes at once:
//   the trunk leans downwind and rocks slowly, carrying the whole crown with it
//   every branch swings on its own, each at its own pace, the more the slimmer it is
//   every leaf flutters (leaves/leaf.vert)
// How far a point is carried by the first two is worked out when the tree is grown
// (Node.sway and Twig.sway); here that is turned into a movement.
// Gusts are waves in the wind's strength that travel downwind at the wind's own speed.

// Metres from one gust to the next, and from one of the ripples riding on it to the next.
const float GUST_LENGTH = 26.0;
const float RIPPLE_LENGTH = 7.0;

// How far the top of a supple tree leans, as a share of its height, per m/s of wind.
const float TRUNK_LEAN = 0.004;

// How far the slimmest branch tip of a supple tree is pushed (m) per m/s of wind.
const float BRANCH_PUSH = 0.045;

// Strength of the wind at a spot right now, in m/s.
float windAt(vec2 xz)
{
    float travelled = dot(xz, frame.wind.xy) - frame.wind.z * frame.timing.x;
    float gust = sin(travelled * (TAU / GUST_LENGTH)) * 0.55 + sin(travelled * (TAU / RIPPLE_LENGTH) + 1.7) * 0.30;
    return frame.wind.z * max(1.0 + frame.wind.w * gust, 0.0);
}

// How far the wind moves a point of the tree being drawn (m, world space).
// 'sway' is Node.sway or Twig.sway.
vec3 treeSway(vec4 sway)
{
    float strength = windAt(draw.placement.xz) * draw.shape.z;
    if (strength <= 0.0)
    {
        return vec3(0.0);
    }

    vec2 along = frame.wind.xy;
    vec2 across = vec2(-along.y, along.x);
    float time = frame.timing.x;
    float own = draw.shape.w * TAU;

    // The trunk: a steady lean with a slow rocking on top of it.
    float rock = 1.0 + 0.35 * sin(time * 1.3 + own);
    vec2 trunk = (along * rock + across * 0.25 * sin(time * 0.9 + own * 1.7)) * strength * TRUNK_LEAN * draw.shape.y;

    // The branch: pushed downwind and swinging about that, in its own time.
    float phase = sway.z * TAU;
    float swing = sin(time * (1.9 + 1.6 * sway.z) + phase);
    float cross = sin(time * (2.6 + 1.1 * sway.z) + phase * 2.3);
    vec2 branch = (along * (0.75 + 0.5 * swing) + across * 0.4 * cross) * strength * BRANCH_PUSH;

    vec2 moved = trunk * sway.x + branch * sway.y;

    // What is pushed sideways also dips: a bent branch is no longer.
    return vec3(moved.x, -0.35 * length(moved) * sway.y, moved.y);
}

#endif
