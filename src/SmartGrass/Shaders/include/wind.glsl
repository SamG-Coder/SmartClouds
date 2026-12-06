#ifndef SMARTGRASS_WIND_GLSL
#define SMARTGRASS_WIND_GLSL

#include "lawn.glsl"
#include "blade.glsl"

// Wind. It arrives in gusts: broad waves that travel downwind across the lawn, with smaller
// ripples on top, and every blade also trembles at its own pace.
// The gust pattern is read from the noise texture at (position - distance travelled), which is
// what makes the waves move. Wind.cs wraps that distance at a multiple of both sizes below.
const float GUST_SIZE = 7.0;    // metres from one gust to the next
const float RIPPLE_SIZE = 1.3;  // metres from one ripple to the next

// How far a free-standing blade's tip is pushed, per metre of its height and per m/s of wind.
const float LEAN_PER_SPEED = 0.06;

// How far something one metre tall is pushed sideways at a spot on the lawn (m).
// 'phase' in [0, 1) makes each blade tremble out of step with its neighbours.
vec2 windPush(vec2 xz, float phase)
{
    float speed = frame.wind.z;
    if (speed <= 0.0)
    {
        return vec2(0.0);
    }

    vec2 travelled = xz - frame.windDrift.xy;
    float gust = textureLod(noiseMap, travelled / GUST_SIZE, 0.0).r;
    float ripple = textureLod(noiseMap, travelled / RIPPLE_SIZE + 0.37, 0.0).g;
    float strength = max(speed * (1.0 + frame.wind.w * ((gust - 0.5) * 2.4 + (ripple - 0.5) * 1.2)), 0.0);

    float tremble = sin(frame.timing.x * (5.0 + 4.0 * phase) + phase * TAU) * 0.25;
    vec2 along = frame.wind.xy;
    return (along * (1.0 + 0.6 * tremble) + perpendicular(along) * tremble) * strength * LEAN_PER_SPEED;
}

// Bends a blade in the wind. Only what stands up catches it: the higher the tip is above the
// root, the further it moves, and a strand lying on the ground stays where it is.
// 'stiffness': 0 = moves freely, 1 = does not move at all.
void applyWind(inout Blade blade, float phase, float stiffness)
{
    float height = max(blade.tip.y - blade.root.y, 0.0);
    vec2 push = windPush(blade.root.xz, phase) * height * (1.0 - stiffness);
    float span = distance(blade.root, blade.tip);

    blade.bend.xz += push * 0.4;
    blade.tip.xz += push;

    // A blade bends, it does not stretch.
    blade.tip = blade.root + normalize(blade.tip - blade.root) * span;
}

#endif
