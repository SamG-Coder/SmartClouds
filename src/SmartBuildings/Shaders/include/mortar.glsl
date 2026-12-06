#ifndef SMARTBUILDINGS_MORTAR_GLSL
#define SMARTBUILDINGS_MORTAR_GLSL

#include "relief.glsl"
#include "surface.glsl"

// The joints of a wall: mortar, tooled. The bricklayer runs an iron along every joint, which
// presses the mortar back behind the faces of the bricks and drags the sand along with it. What
// is left is nearly flat, a shallow hollow, set back most under the brick above and least on the
// brick below. So a level joint in sun is an even band of lit mortar with a thin, sharp line of
// shadow under the brick above it.

const float SAND_SIZE = 0.00065;        // the sand in the mortar (m) ...
const float SAND_SHOWS = 0.22;               // ... how much it varies the colour ...
const float SAND_SLOPE = 0.20;          // ... and how far it leans the surface, at its steepest (rise over run)
const float DRAG_SIZE = 0.0015;         // the iron leaves streaks this far apart across the joint (m) ...
const float DRAG_LONG = 9.0;            // ... that run this many times as far along it ...
const float DRAGGED = 0.10;             // ... and differ this much in colour
const float PATCHY_SIZE = 0.035;        // the mortar is lighter and darker in patches about this size (m) ...
const float PATCHY = 0.12;              // ... by this much
const float SHINE_MORTAR = 4.0;         // how tight a highlight mortar makes: none to speak of
const float MIRROR_MORTAR = 0.4;
const float JOINT_SHADED = 0.6;          // how much of the light from all round the bricks' edges keep out of a joint, of what plain geometry says
const float JOINT_LENT = 0.22;          // light the sunlit side of a joint lends the shaded side, as a share of the sun on the wall
const float JOINT_SHADOW_EDGE = 0.00015; // width of the soft edge of the shadow in a joint (m): the edge that casts it is not sharp

const float SET_BACK_UNDER = 0.90;      // share of a joint's depth by which the mortar is set back right at the edge of the brick above it ...
const float SET_BACK_ON = 0.55;         // ... and of the brick below it

// How much of a joint's depth the mortar is set back right at a brick's edge, given which way
// that edge faces: most under a brick, least on top of one, in between at a brick's end.
float setBackAt(vec2 outward)
{
    return mix(SET_BACK_UNDER, SET_BACK_ON, 0.5 + 0.5 * outward.y);
}

// How far the mortar lies below the face of the wall, as a share of the joint's depth, and how
// fast that falls away from the brick's edge (per share of half the joint's width).
// inwards  0 at the edge of a brick, 1 at the middle of the joint
// setBack  share of the depth the mortar is set back right at the edge
vec2 hollowAt(float inwards, float setBack)
{
    float t = saturate(inwards);
    return vec2(setBack + (1.0 - setBack) * t * (2.0 - t), (1.0 - setBack) * 2.0 * (1.0 - t));
}

// Share of the sun's light that reaches a point of a joint past the bricks' edges.
// beyond     how far the point is from the edge of the brick it is nearest (m)
// gap        width of the joint there (m)
// sunk       how far below the face of the wall the mortar is there (m)
// sunToBrick how far the direction to the sun points back over that brick, sunOut out of the wall
// blur       width (m) over which the shadow's edge is spread: what a pixel covers
float sunInJoint(float beyond, float gap, float sunk, float sunToBrick, float sunOut, float blur)
{
    // The sun comes over this brick's edge or over the opposite one's.
    float toEdge = sunToBrick > 0.0 ? beyond : max(gap - beyond, 0.0);
    float clearance = sunOut * toEdge - abs(sunToBrick) * sunk;
    float spread = 0.5 * (blur + JOINT_SHADOW_EDGE) * (sunOut + abs(sunToBrick));
    return smoothstep(-spread, spread, clearance);
}

// How open a point of a joint lies to the light from all round: each edge hides what is behind it.
float openInJoint(float beyond, float gap, float sunk)
{
    vec2 hidden = sunk / max(vec2(beyond, gap - beyond), 2e-4);
    vec2 open = inversesqrt(1.0 + hidden * hidden);
    return mix(1.0, 0.5 * (open.x + open.y), JOINT_SHADED);
}

// The mortar at one point of a joint.
// p        the point in the pattern's coordinates (m)
// beyond   how far the point is from the edge of the brick it is nearest (m)
// gap      width of the joint there (m)
// outward  unit vector from that brick's edge into the joint
// colour   of the mortar
// depth    of the hollow along the middle of the joint (m)
// reached  out: share of the sun's light that gets to the point
Relief mortarAt(vec2 p, float beyond, float gap, vec2 outward, vec3 colour, float depth, vec2 pixel, vec3 sun, out float reached)
{
    float footprint = max(pixel.x, pixel.y);
    float halfGap = 0.5 * gap;
    vec2 hollow = hollowAt(beyond / halfGap, setBackAt(outward));
    float sunk = depth * hollow.x;

    Relief mortar = Relief(colour, -outward * (depth * hollow.y / halfGap), openInJoint(beyond, gap, sunk), SHINE_MORTAR, MIRROR_MORTAR);
    reached = sunInJoint(beyond, gap, sunk, -dot(sun.xy, outward), sun.z, dot(abs(outward), pixel));

    float shade = 1.0 + (variationAt(p, PATCHY_SIZE, 2, 71.9, footprint) - 0.5) * PATCHY;

    // Sand: grains that stand out of the surface; and the streaks the iron left along the joint.
    float sand = seenAt(footprint, SAND_SIZE);
    if (sand > 0.0)
    {
        shade *= 1.0 + speckAt(p.yx + 2.7, SAND_SIZE) * SAND_SHOWS * sand;
        mortar.slope += leanAt(p + 0.37, SAND_SIZE * 1.3) * SAND_SLOPE * sand;

        vec2 along = vec2(-outward.y, outward.x);
        vec2 streak = vec2(dot(p, along) / DRAG_LONG, dot(p, outward));
        shade *= 1.0 + (variationAt(streak, DRAG_SIZE, 2, 83.1, footprint) - 0.5) * DRAGGED * sand;
    }

    mortar.colour *= shade;
    return mortar;
}

// What a joint too thin to make out sends back, next to the mortar's colour: x of the sun's light,
// y of the light from all round. Averaged over four points across the joint.
// sunAcross  how far the direction to the sun points across the joint, sunOut out of the wall
// level      true for a level joint (across is then upwards), false for an upright one
vec2 jointFromAfar(float width, float depth, float sunAcross, float sunOut, bool level)
{
    vec2 sum = vec2(0.0);
    for (int i = 0; i < 4; i++)
    {
        // From one brick's edge to the middle and on to the other's.
        float across = (float(i) + 0.5) * 0.25;
        float beyond = min(across, 1.0 - across) * width;
        float toBrick = across < 0.5 ? -sunAcross : sunAcross;
        float setBack = level ? setBackAt(vec2(0.0, across < 0.5 ? 1.0 : -1.0)) : setBackAt(vec2(1.0, 0.0));
        vec2 hollow = hollowAt(beyond / (0.5 * width), setBack);
        float sunk = depth * hollow.x;
        float slope = depth * hollow.y / (0.5 * width);   // falls away from the nearer brick
        float facing = max((sunOut - slope * toBrick) * inversesqrt(1.0 + slope * slope), 0.0);
        float reached = sunInJoint(beyond, width, sunk, toBrick, sunOut, 0.25 * width);
        sum += vec2(facing * reached + JOINT_LENT * max(sunOut, 0.0) * (1.0 - reached), openInJoint(beyond, width, sunk));
    }

    return 0.25 * sum;
}

#endif
