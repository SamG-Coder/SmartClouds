#ifndef SMARTBUILDINGS_PAINTED_GLSL
#define SMARTBUILDINGS_PAINTED_GLSL

#include "faces.glsl"
#include "building_noise.glsl"
#include "surface.glsl"

// Painted things: doors, architraves, skirtings, the linings of walls - and the bright metal of
// a door's handle. The mesh is a flat rectangle. What makes it a panelled door is worked out here
// for every pixel as relief: how far the surface stands above or below the flat of the face, from
// which follow the way it leans, how much light from all round reaches into its hollows, and where
// one moulding keeps the sun off the next. Paint is that shape's colour, its sheen, and the marks
// the brush or the roller left in it.
//
// For these faces (Finishes/Paint.cs, Structure/FaceList.cs AddFinished):
//   unit       rgb = the paint's colour (or the metal's), w = its sheen, 0 to 1
//   bond       the shape worked into the face: SHAPE_...
//   pattern.w  for a strip, how it runs and ends: STRIP_... bits
//   pattern.xy where the face's corner lies in the marks of the roller (m), for a lining cut into several faces

const uint SHAPE_FLAT = 0u;          // flat and brushed
const uint SHAPE_LINING = 1u;        // flat and rolled: a wall's lining
const uint SHAPE_DOOR_OUTSIDE = 2u;  // a two-panel door, bolection mouldings standing proud round the panels
const uint SHAPE_DOOR_INSIDE = 3u;   // its other face: the panels sunk within stepped mouldings
const uint SHAPE_STRIP = 4u;         // a strip with rounded edges: an architrave
const uint SHAPE_SKIRTING = 5u;      // a strip rounded over along its top
const uint SHAPE_PLATE = 6u;         // metal: a plate with rounded corners and a keyhole
const uint SHAPE_BAR = 7u;           // metal: a round bar seen from the side

const uint STRIP_UPRIGHT = 1u;       // the strip runs up the face, not along it
const uint STRIP_OUTER_FAR = 2u;     // its outer edge is the far one (right, or top)
const uint STRIP_MITRED_START = 4u;  // it turns a corner where it begins ...
const uint STRIP_MITRED_END = 8u;    // ... and where it ends

// ---- The door ----
// Measured from the two photographs of one door (docs: 820 x 2040 mm): the flat fields of its two
// panels, and the mouldings round them. A wider door has wider fields; nothing else changes.
const float FIELD_FROM_SIDE = 0.199;       // from the door's edge to the field of either panel (m)
const float LOWER_FIELD_BOTTOM = 0.247;    // the lower panel's field, measured up from the door's foot
const float LOWER_FIELD_TOP = 0.355;
const float UPPER_FIELD_BOTTOM = 0.626;    // the upper panel's
const float UPPER_FIELD_FROM_TOP = 0.236;  // ... and how far its top is below the top of the door
const float INSIDE_BAND = 0.066;           // width of the moulding round a field on the inside face (m)
const float INSIDE_FIELD = -0.010;         // the field lies this far behind the face of the stiles there
const float INSIDE_CORNER = 0.010;         // the inside is a pressed skin: its mouldings turn their corners on about this radius
const float OUTSIDE_BAND = 0.105;          // width of the bolection on the outside face
const float OUTSIDE_PROUD = 0.016;         // how far it stands out from the stiles ...
const float OUTSIDE_FIELD = -0.006;        // ... and how far behind them the field lies
const float REED = 0.007;                  // the bolection's reeds: this far from one to the next (m) ...
const float REEDS_FROM = 0.028;            // ... beginning this far in from its outer edge ...
const float REEDS = 5.0;                   // ... so many of them

// How far a point lies outside a rectangle (m): negative inside it. With no rounding the corners
// are square, as a moulding mitred round a panel has them; with some, they are turned on that radius.
float beyondField(vec2 q, vec2 low, vec2 high, float rounding)
{
    vec2 d = max(low - q, q - high);
    float sharp = max(d.x, d.y);
    float h = max(rounding - abs(d.x - d.y), 0.0);
    return rounding > 0.0 ? sharp + 0.25 * h * h / rounding : sharp;
}

// How far a point of the door lies outside the nearer of its two panels' fields.
float beyondPanels(vec2 q, vec2 size, float rounding)
{
    float left = FIELD_FROM_SIDE, right = size.x - FIELD_FROM_SIDE;
    return min(beyondField(q, vec2(left, UPPER_FIELD_BOTTOM), vec2(right, size.y - UPPER_FIELD_FROM_TOP), rounding),
               beyondField(q, vec2(left, LOWER_FIELD_BOTTOM), vec2(right, LOWER_FIELD_TOP), rounding));
}

// A rounded ridge: how high it stands so far across it, from 0 at either side to 1 on its crown.
float ridge(float t, float from, float to)
{
    float x = clamp((t - from) / (to - from), 0.0, 1.0) * 2.0 - 1.0;
    return sqrt(max(1.0 - x * x, 0.0));
}

// The moulding of the inside face, from its outer edge (t = 0) in to the field: a quirk and a
// bead, a flat band falling gently away, a second, smaller bead, and an ogee down to the panel.
float insideMoulding(float t)
{
    float quirk = -0.0015 * ridge(t, 0.000, 0.004);
    float bead = 0.0026 * ridge(t, 0.003, 0.014);
    float band = -0.003 * smoothstep(0.012, 0.040, t);
    float second = 0.0016 * ridge(t, 0.038, 0.046);
    float ogee = (INSIDE_FIELD + 0.003) * smoothstep(0.044, 0.064, t);
    return quirk + bead + band + second + ogee;
}

// The bolection of the outside face, from its outer edge in: a bold round standing proud of the
// stile, a quirk, five reeds stepping down, and a long cove past the face of the stiles to the panel.
float outsideMoulding(float t)
{
    float rise = sin(clamp(t / 0.011, 0.0, 1.0) * 1.5708);
    float crown = -0.004 * smoothstep(0.011, 0.025, t) * smoothstep(0.011, 0.025, t);
    float quirk = -0.0035 * ridge(t, 0.023, 0.028);
    float inReeds = clamp((t - REEDS_FROM) / (REED * REEDS), 0.0, 1.0);
    float reedsOn = step(REEDS_FROM, t) * step(t, REEDS_FROM + REED * REEDS);
    float reed = 0.0034 * (ridge(fract((t - REEDS_FROM) / REED), 0.0, 1.0) - 1.0) * reedsOn;
    float stepping = -0.005 * inReeds;
    float coveFrom = REEDS_FROM + REED * REEDS;
    float cove = sin(clamp((t - coveFrom) / (0.098 - coveFrom), 0.0, 1.0) * 1.5708);
    float last = -0.002 * smoothstep(0.098, OUTSIDE_BAND, t);
    return OUTSIDE_PROUD * rise + crown + quirk + reed + stepping - (OUTSIDE_PROUD - 0.009 - OUTSIDE_FIELD - 0.002) * cove + last;
}

float doorHeight(vec2 q, vec2 size, bool outside)
{
    float beyond = beyondPanels(q, size, outside ? 0.0 : INSIDE_CORNER);
    float band = outside ? OUTSIDE_BAND : INSIDE_BAND;
    if (beyond <= 0.0)
    {
        return outside ? OUTSIDE_FIELD : INSIDE_FIELD;
    }

    float t = band - beyond;
    return t <= 0.0 ? 0.0 : (outside ? outsideMoulding(t) : insideMoulding(t));
}

// ---- Strips ----
const float STRIP_ROUND = 0.006;     // an architrave's edges are rounded over by this much (m)
const float SKIRTING_ROUND = 0.010;  // a skirting's top by this

// How far a rounded-over edge has fallen away, so far in from the edge.
float roundedOver(float fromEdge, float radius)
{
    float x = clamp(1.0 - fromEdge / radius, 0.0, 1.0);
    return -radius * (1.0 - sqrt(1.0 - x * x));
}

// For a strip: x = how far a point is from the strip's outer edge, y = from its inner edge,
// z = how far it is from the nearer mitre, measured across the mitre's line (a great distance if there is none).
vec3 acrossStrip(vec2 q, vec2 size, uint flags)
{
    bool upright = (flags & STRIP_UPRIGHT) != 0u;
    float across = upright ? q.x : q.y, width = upright ? size.x : size.y;
    float along = upright ? q.y : q.x, length_ = upright ? size.y : size.x;
    float fromOuter = (flags & STRIP_OUTER_FAR) != 0u ? width - across : across;

    // Where it is mitred, the other strip's outer edge is the end of this one: the nearer of the
    // two edges is the outer edge there, and the two change over along the mitre.
    float mitre = 1e3;
    if ((flags & STRIP_MITRED_START) != 0u)
    {
        mitre = min(mitre, abs(along - fromOuter) * 0.7071);
        fromOuter = min(fromOuter, along);
    }

    if ((flags & STRIP_MITRED_END) != 0u)
    {
        mitre = min(mitre, abs(length_ - along - fromOuter) * 0.7071);
        fromOuter = min(fromOuter, length_ - along);
    }

    return vec3(fromOuter, width - fromOuter, mitre);
}

// ---- The shape of any painted face ----
// How far the surface stands above the flat of the face at a point (m).
float paintedHeight(uint shape, vec2 q, vec2 size, uint flags)
{
    switch (shape)
    {
        case SHAPE_DOOR_OUTSIDE:
            return doorHeight(q, size, true);

        case SHAPE_DOOR_INSIDE:
            return doorHeight(q, size, false);

        case SHAPE_STRIP:
        {
            vec3 strip = acrossStrip(q, size, flags);
            return roundedOver(strip.x, STRIP_ROUND) + roundedOver(strip.y, STRIP_ROUND * 0.6);
        }

        case SHAPE_SKIRTING:
            return roundedOver(size.y - q.y, SKIRTING_ROUND);

        default:
            return 0.0;
    }
}

// ---- Paint ----
const float RELIEF_STEP = 0.0012;      // the slope of the surface is taken across this far (m)
const float HOLLOW_NEAR = 0.0025;      // how far round a point is looked to see what stands over it: close by ...
const float HOLLOW_FAR = 0.010;        // ... and further off (m)
const float HOLLOW_DARK = 0.85;        // how much of the light from all round a point would lose with a wall standing over it on every side
const float SOFFIT = 0.45;             // how much of the light from all round reaches a face that looks down: the underside of a door's frame
const float SHADOW_REACH = 0.045;      // how far towards the sun a point looks for a moulding in its way (m)
const int SHADOW_STEPS = 8;
const float BRUSH_WIDTH = 0.0035;      // the marks of the brush: ridges about this far apart (m) ...
const float BRUSH_LENGTH = 0.11;       // ... and this long
const float BRUSHED = 0.030;           // how much lighter and darker they leave the paint
const float BRUSH_RIDGE = 0.012;       // how much they lean the surface
const float COAT_UNEVEN = 0.035;            // a coat goes on unevenly: lighter and darker by this much in patches ...
const float COAT_PATCH = 0.16;         // ... of this size (m)
const float STIPPLE = 0.0016;          // a roller leaves a fine stipple: bumps about this size (m) ...
const float STIPPLED = 0.050;          // ... leaning the surface this much
const float ROLLED_UNEVEN = 0.022;     // and a wall is lighter and darker by this much in patches ...
const float ROLLED_PATCH = 0.45;       // ... of this size (m)
const float MITRE_LINE = 0.00035;      // half the width of the line a mitre shows as (m)
const float MITRE_DARK = 0.30;

// What one point of a painted face sends back.
// onFace  the point, measured from the face's lower left corner (m)
// pixel   how far one pixel reaches along the face and up it (m)
// sun, view  unit vectors towards the sun and the camera in the face's frame: x along it, y up it, z out of it
Surface paintedAt(Face face, vec2 onFace, vec2 pixel, vec3 sun, vec3 view)
{
    uint shape = face.bond & 0xffu;
    uint flags = uint(face.pattern.w + 0.5);
    vec2 size = vec2(face.along.w, face.up.w);
    float footprint = max(pixel.x, pixel.y);
    vec2 spot = onFace + face.pattern.xy + float(face.seed & 1023u) * 0.731;   // no two boards have the same marks
    vec3 colour = face.unit.rgb;
    float sheen = face.unit.w;

    // The shape: its height here and a step away each way give how it leans; its height round
    // about, whether this point lies in a hollow.
    float seen = seenAt(footprint, 0.030);   // the mouldings are still told apart from some metres off
    float e = max(RELIEF_STEP, 0.5 * footprint);
    float here = paintedHeight(shape, onFace, size, flags);
    float east = paintedHeight(shape, onFace + vec2(e, 0.0), size, flags), west = paintedHeight(shape, onFace - vec2(e, 0.0), size, flags);
    float north = paintedHeight(shape, onFace + vec2(0.0, e), size, flags), south = paintedHeight(shape, onFace - vec2(0.0, e), size, flags);
    vec2 slope = vec2(east - west, north - south) / (2.0 * e);

    // How open the point lies: each way along the face, how steeply what is nearby rises over
    // it; the steeper, the more of the light from that side it keeps off. (Mouldings show in
    // soft light by this more than by anything.)
    float hidden = 0.0;
    for (int way = 0; way < 4; way++)
    {
        vec2 towards = way == 0 ? vec2(1.0, 0.0) : way == 1 ? vec2(-1.0, 0.0) : way == 2 ? vec2(0.0, 1.0) : vec2(0.0, -1.0);
        float rises = max((paintedHeight(shape, onFace + towards * HOLLOW_NEAR, size, flags) - here) / HOLLOW_NEAR,
                          (paintedHeight(shape, onFace + towards * HOLLOW_FAR, size, flags) - here) / HOLLOW_FAR);
        rises = max(rises, 0.0);
        hidden += rises / sqrt(1.0 + rises * rises);
    }

    float open = 1.0 - HOLLOW_DARK * 0.25 * hidden;
    open *= shape != SHAPE_LINING && cross(face.along.xyz, face.up.xyz).y < -0.5 ? SOFFIT : 1.0;   // (a lining that looks down is a ceiling: no nook)

    // Whether a moulding stands between the point and the sun: a few steps towards it along the face.
    float reached = 1.0;
    if (sun.z > 0.02 && (shape == SHAPE_DOOR_OUTSIDE || shape == SHAPE_DOOR_INSIDE))
    {
        vec2 towards = sun.xy / max(length(sun.xy), 1e-4);
        float rise = sun.z / max(length(sun.xy), 1e-4);   // how fast the sun's ray climbs away from the face
        float inWay = 0.0;
        for (int i = 1; i <= SHADOW_STEPS; i++)
        {
            float far = SHADOW_REACH * float(i) / float(SHADOW_STEPS);
            inWay = max(inWay, paintedHeight(shape, onFace + towards * far, size, flags) - here - far * rise);
        }

        reached = 1.0 - smoothstep(0.0, 0.0015, inWay);
    }

    // The paint. On timber the brush leaves fine ridges along the way it was drawn - up and down
    // the stiles and the panels, along a strip - and the coat lies unevenly; on a wall the roller
    // leaves a stipple.
    vec2 lean = vec2(0.0);
    float shine, mirror;
    if (shape == SHAPE_LINING)
    {
        colour *= 1.0 + (variationAt(spot, ROLLED_PATCH, 3, 7.3, footprint) - 0.5) * 2.0 * ROLLED_UNEVEN;
        lean = leanAt(spot, STIPPLE) * STIPPLED * seenAt(footprint, STIPPLE);
        shine = mix(6.0, 30.0, sheen);
        mirror = mix(0.25, 0.9, sheen);
    }
    else
    {
        bool sideways = (shape == SHAPE_STRIP || shape == SHAPE_SKIRTING) && (flags & STRIP_UPRIGHT) == 0u;
        vec2 brushed = sideways ? spot.yx : spot;   // x across the strokes, y along them
        vec2 stroke = vec2(brushed.x, brushed.y * BRUSH_WIDTH / BRUSH_LENGTH);
        float marks = variationAt(stroke, BRUSH_WIDTH, 3, 3.1, footprint) - 0.5;
        float ridge = variationAt(stroke + vec2(BRUSH_WIDTH * 0.25, 0.0), BRUSH_WIDTH, 3, 3.1, footprint) - 0.5 - marks;
        colour *= 1.0 + marks * 2.0 * BRUSHED + (variationAt(spot, COAT_PATCH, 3, 19.7, footprint) - 0.5) * 2.0 * COAT_UNEVEN;
        lean = (sideways ? vec2(0.0, ridge) : vec2(ridge, 0.0)) * BRUSH_RIDGE / 0.25 * seenAt(footprint, BRUSH_WIDTH);
        shine = mix(10.0, 70.0, sheen);
        mirror = mix(0.3, 1.3, sheen);

        if (shape == SHAPE_STRIP)
        {
            colour *= 1.0 - MITRE_DARK * lineCover(acrossStrip(onFace, size, flags).z, MITRE_LINE, footprint);
        }
    }

    Relief relief = Relief(colour, slope * seen + lean, mix(1.0, open, seen), shine, mirror);
    return lit(relief, sun, view, mix(1.0, reached, seen), 0.0);
}

// ---- Metal ----
const float PLATE_CORNER = 0.004;      // radius of a plate's corners, shown as a dark rounding (m)
const float KEYHOLE_FROM_FOOT = 0.045; // the cylinder of the lock: its middle this far up the plate (m) ...
const float KEYHOLE_RADIUS = 0.0085;   // ... and this big

// What one point of a metal face sends back: mostly a mirror, of the sun and of the light from all round.
Surface metalAt(Face face, vec2 onFace, vec2 pixel, vec3 sun, vec3 view)
{
    uint shape = face.bond & 0xffu;
    vec2 size = vec2(face.along.w, face.up.w);
    float footprint = max(pixel.x, pixel.y);
    vec3 colour = face.unit.rgb;
    vec2 slope = vec2(0.0);
    float open = 1.0;

    if (shape == SHAPE_BAR)
    {
        // A round bar: across its narrower way the surface turns from one side of it to the other.
        bool upright = size.y > size.x;
        float across = (upright ? onFace.x / size.x : onFace.y / size.y) * 2.0 - 1.0;
        float turned = across / sqrt(max(1.0 - across * across, 0.02));
        slope = upright ? vec2(-turned, 0.0) : vec2(0.0, -turned);
        open = 0.55 + 0.45 * sqrt(max(1.0 - across * across, 0.0));
    }
    else
    {
        // A plate: its edges eased, and the lock's cylinder a darker ring with a slot in it.
        vec2 fromEdge = min(onFace, size - onFace);
        float edge = min(fromEdge.x, fromEdge.y);
        open = 0.6 + 0.4 * smoothstep(0.0, PLATE_CORNER, edge);
        vec2 key = onFace - vec2(0.5 * size.x, KEYHOLE_FROM_FOOT);
        float ring = lineCover(length(key) - KEYHOLE_RADIUS, 0.0007, footprint);
        float slot = lineCover(key.x, 0.0006, footprint) * step(abs(key.y), 0.005);
        colour *= 1.0 - 0.55 * max(ring, slot) * step(0.11, size.y);   // only a plate tall enough to have a lock in it
    }

    // Metal scatters little: most of what it sends back it mirrors, the sun as a tight highlight.
    Relief relief = Relief(colour * 0.55, slope, open, 180.0, 14.0);
    return lit(relief, sun, view, 1.0, 0.0);
}

#endif
