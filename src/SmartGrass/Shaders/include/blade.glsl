#ifndef SMARTGRASS_BLADE_GLSL
#define SMARTGRASS_BLADE_GLSL

#include "common.glsl"

// One blade of grass - or strand of thatch, or leaf of a weed: a narrow ribbon bent along a curve.
// plants.glsl decides what each blade is like; this file turns the description into geometry.
struct Blade
{
    // Shape. The centre line is a quadratic Bezier curve from 'root' to 'tip' that is pulled
    // towards 'bend' on the way.
    vec3 root;
    vec3 bend;
    vec3 tip;
    vec2 facing;      // unit horizontal direction from the root towards the tip
    float width;      // at its widest (m)
    float outline;    // 0 = widest near the base, tapering to a point (a growing blade)
                      // 1 = widest in the middle, pointed at both ends (a fallen one)
    float roll;       // radians the ribbon is turned about its own length at the root (0 = lying level)
    float twist;      // radians it turns further between root and tip
    float present;    // 0 = this slot holds no blade, 1 = fully there; in between it is narrower

    // Material.
    vec3 baseColour;  // albedo at the root (linear RGB)
    vec3 tipColour;   // albedo at the tip
    float tipStart;   // fraction of the length at which the colour starts to turn into tipColour
    float gloss;      // 0 = matt, 1 = waxy
    float glow;       // share of the light falling on its back that shines through
    float canopy;     // height (m) of the plants around it: below that, part of the sky is hidden
    float ground;     // height (m) of the ground it grows out of or lies on
};

// A point on a blade's centre line and the ribbon's orientation there.
struct BladePoint
{
    vec3 position;
    vec3 normal;      // of the ribbon's face
    vec3 side;        // unit vector across the ribbon
    float halfWidth;  // m
};

// Width at fraction 't' of the length, as a fraction of the widest width.
float bladeOutline(float t, float outline)
{
    float growing = (0.7 + 0.3 * smoothstep(0.0, 0.3, t)) * (1.0 - pow(t, 5.0));
    float fallen = pow(max(sin(PI * t), 0.0), 0.6);
    return mix(growing, fallen, outline);
}

BladePoint bladePoint(Blade blade, float t)
{
    float s = 1.0 - t;
    vec3 position = s * s * blade.root + 2.0 * s * t * blade.bend + t * t * blade.tip;
    vec3 tangent = normalize(s * (blade.bend - blade.root) + t * (blade.tip - blade.bend));

    // The ribbon lies level across its direction of travel. Where it stands straight up it has
    // no direction of travel over the ground, so it falls back on the way the blade faces.
    vec2 heading = normalize(tangent.xz + blade.facing * 0.05);
    vec3 side = level(perpendicular(heading));

    // ...and then turns about its own length.
    float angle = blade.roll + blade.twist * t;
    side = normalize(side * cos(angle) + cross(tangent, side) * sin(angle));

    return BladePoint(position, cross(side, tangent), side, 0.5 * blade.width * blade.present * bladeOutline(t, blade.outline));
}

#endif
