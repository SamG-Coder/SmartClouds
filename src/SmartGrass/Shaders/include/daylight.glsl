#ifndef SMARTGRASS_DAYLIGHT_GLSL
#define SMARTGRASS_DAYLIGHT_GLSL

#include "frame.glsl"

// What is over the lawn (set 3, fragment shaders only). The lawn does not know how the sky is
// made or what else stands on it; it is handed four pictures by whoever draws those:
//   skyImage     the sky as the camera sees it: radiance for every pixel of the screen
//   sunOnGround  top-down map of the sunlight arriving on the ground, cloud shadows included
//   skyOnGround  top-down map of the light arriving on the ground from the rest of the sky
//   shadeMap     a shadow map, seen from the sun, of whatever stands on the lawn (trees)
// The two maps hold the radiance a white, matt card would have under that light - facing the sun
// for the first, lying level for the second - so a surface's radiance is its albedo times the
// map (times how squarely it faces the sun, for the first).
layout(set = 3, binding = 0) uniform sampler2D skyImage;
layout(set = 3, binding = 1) uniform sampler2D sunOnGround;
layout(set = 3, binding = 2) uniform sampler2D skyOnGround;
layout(set = 3, binding = 3) uniform sampler2DShadow shadeMap;

// The light at one spot on the lawn.
struct Daylight
{
    vec3 sun;  // on a surface facing the sun; black in the shadow of a cloud or a tree
    vec3 sky;  // on level ground, from the whole sky
};

// Share of the sun that gets past whatever stands on the lawn to 'position', 0 to 1.
// The edge of a leaf's shadow five metres below it is a few centimetres soft, so the map is
// averaged over a small patch (nine filtered lookups).
float shadeFromAbove(vec3 position)
{
    vec4 clip = frame.shadeViewProjection * vec4(position, 1.0);
    vec3 coordinate = vec3(clip.xy * 0.5 + 0.5, min(clip.z, 1.0));
    float texel = frame.shade.x;

    float lit = 0.0;
    for (int y = -1; y <= 1; y++)
    for (int x = -1; x <= 1; x++)
    {
        lit += texture(shadeMap, coordinate + vec3(vec2(x, y) * texel, 0.0));
    }

    return lit / 9.0;
}

// 'position' in metres.
Daylight daylightAt(vec3 position)
{
    vec2 uv = (position.xz - frame.groundLight.xy) * frame.groundLight.z + 0.5;
    vec3 sun = textureLod(sunOnGround, uv, 0.0).rgb * shadeFromAbove(position);
    return Daylight(sun, textureLod(skyOnGround, uv, 0.0).rgb);
}

// Everything that arrives on a level patch of the lawn.
vec3 lightOnLevelGround(Daylight light)
{
    return light.sun * max(frame.sunDirection.y, 0.0) + light.sky;
}

#endif
