#ifndef SMARTBUILDINGS_BRICKWORK_GLSL
#define SMARTBUILDINGS_BRICKWORK_GLSL

#include "faces.glsl"
#include "coursing.glsl"
#include "brick_face.glsl"
#include "mortar.glsl"

// Brickwork: clay bricks in mortar. Given a point of a wall this works out which brick it is
// on, or which joint it is in, and what that sends back of the sun's light and of the sky's.
// The face of a brick is in brick_face.glsl and the mortar in mortar.glsl; here is the brick as
// a whole - its colour, where exactly it was laid, its outline - and the putting together.

// ---- One brick and the next ----
// No two bricks come out of the kiln alike. Most differ a little in lightness and in warmth; some
// the fire has marked - flashed - pinker, greyer or darker, over the whole face or over the part
// of it that another brick did not cover.
const float LIGHTNESS_SPREAD = 0.11;   // ordinary bricks are up to this much lighter or darker than the usual
const float WARMTH_SPREAD = 0.07;      // ... and up to this much warmer or cooler
const vec3 WARMER = vec3(0.35, -0.05, -1.0);          // what a warmer brick has more and less of
const vec3 FLASHED_GREY = vec3(0.80, 0.86, 0.92);     // what flashing does to the colour of a brick, at its strongest: one
const vec3 FLASHED_DARK = vec3(0.80, 0.70, 0.62);     // kind is the brickwork's own (a buff brick turns pink), the others are these
const float OWN_SHARE = 0.45;          // shares of the flashed bricks that are the brickwork's own kind and that are grey; the rest are dark
const float GREY_SHARE = 0.25;
const float FLASH_WEAKEST = 0.4;       // a flashed brick is marked between this much and fully
const float PART_FLASHED = 0.4;        // share of the flashed bricks that are marked over only part of the face
const float FLASH_EDGE = 0.012;        // width of the edge of such a mark (m)
const float HEADER_LEAST_BURNT = 0.35; // where end-on bricks are of another colour, each is so between this much and fully

// What the average brick's colour is next to an ordinary brick's: flashing darkens a wall a little.
vec3 averageBrickTint(float flashed, vec3 flash)
{
    vec3 marked = OWN_SHARE * flash + GREY_SHARE * FLASHED_GREY + (1.0 - OWN_SHARE - GREY_SHARE) * FLASHED_DARK;
    float strength = 0.5 * (FLASH_WEAKEST + 1.0) * (1.0 - 0.5 * PART_FLASHED);
    return mix(vec3(1.0), marked, flashed * strength);
}

// The colour of one brick next to an ordinary brick's, at a point of its face.
// seed       start of the brick's own random numbers
// variety    how much bricks differ, 0 to 1
// flashed    share of the bricks that are flashed
// flash      what the brickwork's own kind of flashing does to the colour
vec3 brickTint(CoursedUnit brick, uint seed, float variety, float flashed, vec3 flash)
{
    vec3 tint = vec3(1.0 + (nextRandom(seed) - 0.5) * 2.0 * LIGHTNESS_SPREAD * variety);
    tint *= 1.0 + (nextRandom(seed) - 0.5) * 2.0 * WARMTH_SPREAD * variety * WARMER;

    float chance = nextRandom(seed);
    float kind = nextRandom(seed);
    float strength = mix(FLASH_WEAKEST, 1.0, nextRandom(seed));
    float part = nextRandom(seed);
    float edge = nextRandom(seed);
    if (chance < flashed)
    {
        // Marked all over, or from somewhere along the face to one of its ends.
        if (part < PART_FLASHED)
        {
            float from = (brick.within.x - mix(0.25, 0.75, edge) * brick.size.x) * (part < 0.5 * PART_FLASHED ? 1.0 : -1.0);
            strength *= smoothstep(-FLASH_EDGE, FLASH_EDGE, from);
        }

        vec3 mark = kind < OWN_SHARE ? flash : kind < OWN_SHARE + GREY_SHARE ? FLASHED_GREY : FLASHED_DARK;
        tint *= mix(vec3(1.0), mark, strength);
    }

    return tint;
}

// ---- The brick as it lies in the wall ----
// A bricklayer sets every brick by hand and by eye: none is exactly where the next one says it
// should be. And a brick is not a ruled rectangle: its corners are rounded, its edges wavy and
// crumbled, and here and there a piece has broken off.
const float LAID_OFF = 0.0012;       // a brick lies up to this far from its place (m), any way ...
const float LAID_ASKEW = 0.006;      // ... and up to this far out of level (radians)
const float CORNER = 0.0030;         // radius of the rounded corners of a brick's face (m)
const float UNDERSIZE = 0.0008;      // bricks are this much smaller all round than their nominal size (m)
const float RAGGED_SIZE = 0.012;     // the edge of a brick is wavy at about this size (m) ...
const float RAGGED = 0.00045;        // ... by up to this much (m), in or out
const float CRUMB_SIZE = 0.0014;     // and crumbled at this size ...
const float CRUMBLED = 0.00022;      // ... by this much
const float CHIP_SIZE = 0.016;       // chips out of an edge are about this size (m) ...
const float CHIPPED = 0.0032;        // ... and this deep (m) at full weathering
const float ARRIS = 0.0012;          // a brick's face rounds over into its sides within this far of its edges (m) ...
const float ARRIS_LEAN = 0.06;       // ... leaning this far at the very edge (rise over run)
const float LAPPED = 0.0009;         // mortar laps up to this far onto the top edge of a brick (m) ...
const float LAP_SIZE = 0.009;        // ... in stretches about this long

// How much further out than true the edge of a brick's face lies near a point (m): negative where
// the brick falls short, or mortar covers it.
// upward  how far the nearest edge faces upwards, -1 to 1: mortar lies on the edges that do
float edgeGrowAt(vec2 p, float upward, float footprint, float weathering)
{
    float seen = seenAt(footprint, LAP_SIZE * 0.5);
    if (seen <= 0.0)
    {
        return -UNDERSIZE;
    }

    float ragged = (variationAt(p, RAGGED_SIZE, 3, 23.1, footprint) - 0.5) * 2.0 * RAGGED;
    float chip = smoothstep(0.60, 0.95, variationAt(p, CHIP_SIZE, 3, 67.9, footprint) + 0.06 * max(-upward, 0.0));   // the lower edge of a brick breaks most
    float chipped = CHIPPED * weathering * chip * chip;
    float crumbled = (grainAt(p + 0.19, CRUMB_SIZE) - 0.5) * 2.0 * CRUMBLED * seenAt(footprint, CRUMB_SIZE);
    float lapped = LAPPED * max(upward, 0.0) * smoothstep(0.35, 0.75, variationAt(p, LAP_SIZE, 3, 44.1, footprint));
    return (ragged - chipped + crumbled - lapped) * seen - UNDERSIZE;
}

// What one point of a brick wall sends back.
// face   the face the point is on
// p      the point in the pattern's coordinates (m)
// pixel  how far one pixel reaches along the pattern and up it (m)
// sun    unit vector towards the sun in the pattern's frame: x along it, y up it, z out of the wall
// view   unit vector towards the camera, in the same frame
Surface brickworkAt(Face face, vec2 p, vec2 pixel, vec3 sun, vec3 view)
{
    Brickwork brickwork = frame.brickworks[face.material];
    float joint = face.unit.w;
    float depth = brickwork.clay.w;
    float variety = brickwork.character.x;
    float flashed = brickwork.character.y;
    float weathering = brickwork.character.z;

    // Which brick: by the bond in the side of a wall; on a top or a sill, by the course that shows there.
    uint bond = face.bond & 0xffu;
    uint laying = (face.bond >> 8u) & 0xffu;
    CoursedUnit brick;
    if (laying == LAYING_BEDS)
    {
        brick = bedUnitAt(p, face.pattern.w, face.up.w, face.unit.xy, face.unit.z, joint, bond);
    }
    else if (laying == LAYING_BLOCK_TOP)
    {
        brick = blockTopUnitAt(p, vec2(face.along.w, face.up.w), face.unit.xy, face.unit.z, joint, uint(face.pattern.w + 0.5));
    }
    else
    {
        brick = unitAt(p, face.unit.xy, face.unit.z, joint, bond);
    }

    // From here on everything is measured along the brick and across it, whichever way it lies on the face.
    vec2 acrossBrick = vec2(-brick.axis.y, brick.axis.x);
    p = vec2(dot(p, brick.axis), dot(p, acrossBrick));
    sun.xy = vec2(dot(sun.xy, brick.axis), dot(sun.xy, acrossBrick));
    view.xy = vec2(dot(view.xy, brick.axis), dot(view.xy, acrossBrick));
    pixel = abs(brick.axis.x) > 0.5 ? pixel : pixel.yx;
    float footprint = max(pixel.x, pixel.y);

    uint brickSeed = cellSeed(brick.id, face.seed);
    uint seed = brickSeed;

    // Close enough to make out a joint, the brick is drawn as it lies; from further off, the wall
    // is so much brick and so much mortar.
    float close = seenAt(footprint, 0.5 * joint);

    // Where the point is on the brick as laid: measured from the brick's middle, the brick a
    // little off its place and a little askew.
    vec2 fromMiddle = brick.within - 0.5 * brick.size;
    vec2 laid = (vec2(nextRandom(seed), nextRandom(seed)) - 0.5) * 2.0 * LAID_OFF;
    float askew = (nextRandom(seed) - 0.5) * 2.0 * LAID_ASKEW;
    fromMiddle = fromMiddle - laid + askew * vec2(-fromMiddle.y, fromMiddle.x);

    // Its outline: a rectangle with rounded corners, and its edge in or out of that. 'beyond' is
    // how far outside the edge the point is (m), negative on the brick; 'outward' points away
    // from the brick across its nearest edge.
    vec2 past = abs(fromMiddle) - (0.5 * brick.size - CORNER);
    vec2 side = mix(vec2(-1.0), vec2(1.0), step(0.0, fromMiddle));
    vec2 outward = (past.x > 0.0 && past.y > 0.0 ? normalize(past) : past.x > past.y ? vec2(1.0, 0.0) : vec2(0.0, 1.0)) * side;
    float grow = edgeGrowAt(p, outward.y, footprint, weathering);
    float beyond = length(max(past, 0.0)) + min(max(past.x, past.y), 0.0) - CORNER - grow;
    float gap = max(joint - 2.0 * grow, 0.3 * joint);

    // How much of the pixel is mortar.
    float beds = jointShare(brick.within.y, brick.size.y, joint, pixel.y);
    float perpends = (1.0 - beds) * jointShare(brick.within.x, brick.size.x, joint, pixel.x);
    float mortarShare = mix(beds + perpends, saturate(0.5 + beyond / max(dot(abs(outward), pixel), 1e-6)), close);

    Surface result = Surface(vec3(0.0), vec3(0.0));

    if (mortarShare < 1.0)
    {
        // The brick's own colour, while bricks can be told apart; the average brick's once they cannot.
        float apart = seenAt(pixel.x, brick.size.x) * seenAt(pixel.y, brick.size.y);
        vec3 flash = brickwork.flash.rgb;
        vec3 clay = brickwork.clay.rgb * mix(averageBrickTint(flashed, flash), brickTint(brick, pcgHash(brickSeed ^ 0x51u), variety, flashed, flash), apart);

        // Bricks laid end-on may be of another colour - burnt, where their ends faced the fire - which
        // draws a bond as a pattern. No two are burnt alike.
        if (brick.size.x < 0.75 * face.unit.x)
        {
            uint burn = pcgHash(brickSeed ^ 0x77u);
            clay *= mix(vec3(1.0), brickwork.headers.rgb, mix(HEADER_LEAST_BURNT, 1.0, nextRandom(burn) * apart + (1.0 - apart) * 0.5));
        }

        Relief brickFace = brickFaceAt(p, brickSeed, pixel, weathering);
        brickFace.colour *= clay;

        // The edge: the face rounds over a little into the side of the brick.
        float inside = max(-beyond, 0.0);
        float arris = seenAt(footprint, ARRIS) * close;
        if (arris > 0.0 && inside < ARRIS)
        {
            float rounding = 1.0 - smoothstep(0.0, ARRIS, inside);
            brickFace.slope -= outward * (ARRIS_LEAN * rounding * rounding * arris);
        }

        Surface onBrick = lit(brickFace, sun, view, 1.0, 0.0);
        result.inSun += onBrick.inSun * (1.0 - mortarShare);
        result.inSky += onBrick.inSky * (1.0 - mortarShare);
    }

    if (mortarShare > 0.0)
    {
        // From afar: every joint averaged across its width, the level ones and the upright ones.
        vec3 mortar = brickwork.mortar.rgb;
        vec2 inBeds = jointFromAfar(joint, depth, sun.y, sun.z, true);
        vec2 inPerpends = jointFromAfar(joint, depth, sun.x, sun.z, false);
        vec2 afar = (inBeds * beds + inPerpends * perpends) / max(beds + perpends, 1e-4);
        Surface inJoint = Surface(mortar * afar.x, mortar * afar.y);

        if (close > 0.0)
        {
            float reached;
            Relief hollow = mortarAt(p, max(beyond, 0.0), gap, outward, mortar, depth, pixel, sun, reached);
            Surface near = lit(hollow, sun, view, reached, JOINT_LENT);
            inJoint.inSun = mix(inJoint.inSun, near.inSun, close);
            inJoint.inSky = mix(inJoint.inSky, near.inSky, close);
        }

        result.inSun += inJoint.inSun * mortarShare;
        result.inSky += inJoint.inSky * mortarShare;
    }

    return result;
}

#endif
