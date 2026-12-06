#ifndef SMARTGRASS_AMBIENT_GLSL
#define SMARTGRASS_AMBIENT_GLSL

#include "materials.glsl"
#include "daylight.glsl"

// Light that reaches a point without coming straight from the sun (fragment shaders).
//
// Down between the blades very little of the blue sky is visible. What lights the shade there
// is sunlight that the straw and leaves around have already reflected or let through, once or
// several times, and every pass through a plant tints it further towards that plant's colour.
// That is why the gaps in dry grass are a warm dark brown and not the blue-grey of open shade.

// Share of the sky seen from the foot of the plants.
const float SKY_AT_ROOT = 0.15;

// Share of the light falling on the lawn that the plants around a point hand on to it.
const float BOUNCE = 0.80;

// At the foot of the plants the light has bounced once more; this is how much survives that.
const float SECOND_BOUNCE = 0.9;

// 'heightInCanopy': 0 on the ground, 1 at the top of the plants around the point.
// 'light': the daylight at the point (see daylight.glsl).
vec3 ambientLight(vec3 normal, float heightInCanopy, Lawn lawn, Daylight light)
{
    vec3 arriving = lightOnLevelGround(light);
    vec3 surroundings = lawnAlbedo(lawn);

    vec3 sky = light.sky * mix(SKY_AT_ROOT, 1.0, heightInCanopy) * (0.6 + 0.4 * normal.y);

    vec3 once = arriving * surroundings * BOUNCE;
    vec3 handedOn = mix(once * surroundings * SECOND_BOUNCE, once, heightInCanopy);
    return sky + handedOn * (0.8 - 0.2 * normal.y);
}

#endif
