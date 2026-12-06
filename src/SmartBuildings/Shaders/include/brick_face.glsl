#ifndef SMARTBUILDINGS_BRICK_FACE_GLSL
#define SMARTBUILDINGS_BRICK_FACE_GLSL

#include "relief.glsl"
#include "surface.glsl"

// The face of one brick, looked at closely. An extruded, wire-cut clay brick some decades in
// the weather has a thin fired skin, smooth but gritty; fine lines up it where the wire dragged
// a grain of sand; hairline cracks, mostly lengthways, where the skin tore as the clay was
// pushed through the die; pits, dark specks of iron, the odd pale fleck of lime. All of it is
// relief: each is a shape with a depth, and it is the light on that shape that draws it.

// ---- The skin ----
const float GRIT_SIZE = 0.0009;       // the grit of the clay (m) ...
const float GRITTY = 0.075;           // ... how much it varies the colour ...
const float GRIT_SLOPE = 0.080;       // ... and how far it leans the surface, at its steepest (rise over run)
const float BLOTCH_SIZE = 0.050;      // the skin is lighter and darker in blotches about this size (m) ...
const float BLOTCHED = 0.14;          // ... by this much, lightest to darkest
const float SCUFF_SIZE = 0.011;       // and scuffed at about this size (m) ...
const float SCUFFED = 0.07;           // ... by this much
const float SHINE_SKIN = 14.0;        // how tight a highlight the skin makes: a dull sheen

// ---- The wire's lines ----
const float LINE_SPACING = 0.0052;    // at most one line to each strip of the face this wide (m) ...
const float LINE_CHANCE = 0.60;       // ... in this share of the strips
const float LINE_WIDTH = 0.00026;     // half the width of a line (m)
const float LINE_SHADE = 0.15;        // how much lighter or darker than the skin a line is
const float LINE_SLOPE = 0.22;        // how steep its sides are
const float LINE_RUN = 0.070;         // a line comes and goes over about this distance up the brick (m)

// ---- Cracks ----
const vec2 CRACK_CELL = vec2(0.0210, 0.0075);  // the net the skin tears along: its cells are about this long and this high (m);
const float CRACK_COARSEST = 1.9;    // every brick has a net of its own, from 0.7 times that size to this many times ...
const float CRACK_LONGEST = 1.8;     // ... and its cells from 0.7 times as long for their height to this many times
const float CRACK_BEND_SIZE = 0.0045; // cracks bend at about this size (m) ...
const float CRACK_BEND = 0.0009;      // ... by this much (m)
const float CRACK_WIDTH = 0.00026;    // half the width of a crack (m): a hairline
const float CRACK_STEEP = 0.6;        // how steep its sides are
const float CRACK_DARK = 0.34;        // how much darker its bottom is: dirt, and no light
const float CRACK_LIFT = 0.00010;     // the skin on one side of a crack stands this much prouder than on the other (m) ...
const float CRACK_LIFT_REACH = 0.0024;// ... falling back to level over this distance
const float CRACK_RUN = 0.034;        // a crack opens and closes over about this distance along itself (m)
const float CRACKED_MOST = 0.80;      // share of the net's lines that are cracks in the most cracked of bricks ...
const float CRACKED_LEAST = 0.02;     // ... and in the least: most bricks are nearer this

// ---- Pits, specks and flecks ----
const float SPECK_SPACING = 0.0034;   // small dark specks, drawn out like commas: at most one to a square this size (m) ...
const float SPECK_CHANCE = 0.80;
const float SPECK_SMALLEST = 0.00022; // radius, from this ...
const float SPECK_LARGEST = 0.00085;  // ... to this (m)
const vec3 SPECK = vec3(0.60, 0.50, 0.43);    // their colour next to the brick's
const float PIT_SPACING = 0.0062;     // at most one pit to a square this size (m) ...
const float PIT_CHANCE = 0.85;
const float PIT_SMALLEST = 0.00022;   // radius of a pit, from this ...
const float PIT_LARGEST = 0.0017;     // ... to this (m)
const float PIT_STEEP = 0.30;         // a pit is this deep for its radius
const float PIT_DARK = 0.36;          // how much darker its bottom is
const float IRON_SPACING = 0.050;     // iron in the clay burns to dark spots: at most one to a square this size (m) ...
const float IRON_CHANCE = 0.45;
const float IRON_SMALLEST = 0.0012;   // radius, from this ...
const float IRON_LARGEST = 0.0042;    // ... to this (m)
const vec3 IRON = vec3(0.46, 0.32, 0.27);     // colour of such a spot next to the brick's
const float FLECK_SPACING = 0.034;    // pale flecks of lime and sand: at most one to a square this size (m) ...
const float FLECK_CHANCE = 0.5;
const float FLECK_SMALLEST = 0.0005;
const float FLECK_LARGEST = 0.0016;
const vec3 FLECK = vec3(1.28, 1.34, 1.42);    // colour of a fleck next to the brick's

const float MARKS_GONE = 0.012;       // none of these marks is drawn once a pixel covers this much of the face (m)

// What cracks, pits and specks together take from the average brightness of a face at full
// weathering: allowed for where they are too small to draw, so that a wall is as dark far away as near.
const float DETAIL_DARKENS = 0.02;

// The face at one point, its colour given next to the brick's own.
// p           the point in the pattern's coordinates (m)
// brickSeed   start of the brick's own random numbers
// pixel       how far one pixel reaches along the pattern and up it (m)
// weathering  0 to 1
Relief brickFaceAt(vec2 p, uint brickSeed, vec2 pixel, float weathering)
{
    float footprint = max(pixel.x, pixel.y);
    Relief face = Relief(vec3(1.0), vec2(0.0), 1.0, SHINE_SKIN, 1.0);

    float shade = (1.0 + (variationAt(p, BLOTCH_SIZE, 3, 13.7, footprint) - 0.5) * BLOTCHED)
                * (1.0 + (variationAt(p, SCUFF_SIZE, 2, 58.3, footprint) - 0.5) * SCUFFED);

    // Grit: in the colour, and in the way the surface leans.
    float grit = seenAt(footprint, GRIT_SIZE);
    if (grit > 0.0)
    {
        shade *= 1.0 + speckAt(p, GRIT_SIZE) * GRITTY * grit;
        face.slope += leanAt(p, GRIT_SIZE * 1.4) * GRIT_SLOPE * grit;
    }

    // The wire's lines: thin ridges and furrows straight up the brick, each brick's its own.
    float lines = seenAt(pixel.x, LINE_WIDTH * 2.0);
    if (lines > 0.0)
    {
        float strip = floor(p.x / LINE_SPACING);
        uint seed = pcgHash(uint(int(strip)) ^ brickSeed);
        float chance = nextRandom(seed);
        float at = (strip + mix(0.15, 0.85, nextRandom(seed))) * LINE_SPACING;
        float proud = (nextRandom(seed) - 0.5) * 2.0;   // a ridge if positive, a furrow if negative
        float there = smoothstep(-0.25, 0.25, noiseAlong(p.y / LINE_RUN + 31.0 * nextRandom(seed), seed).x);
        float t = (p.x - at) / LINE_WIDTH;
        float line = exp(-t * t) * step(chance, LINE_CHANCE) * there * lines;
        shade *= 1.0 + LINE_SHADE * proud * line;
        face.slope.x -= LINE_SLOPE * proud * 1.2 * t * line;
    }

    // The marks on the skin. Each kind stays for as long as a pixel is small enough to hold one of
    // it; a crack, being a line, first grows fainter: it is drawn no thinner than a pixel, and
    // so much the lighter.
    float fine = seenAt(footprint, MARKS_GONE) * weathering;
    float marks = 0.0;   // how much of the point is dark hollow
    if (fine > 0.0)
    {
        // Cracks: some of the lines of a net, bent. No two bricks tore alike: each has its own net,
        // coarse or fine, drawn out lengthways or not, and most have hardly a crack at all.
        uint brick = brickSeed;
        float cracked = nextRandom(brick);
        cracked *= cracked * cracked;
        vec2 cell = CRACK_CELL * mix(0.7, CRACK_COARSEST, nextRandom(brick)) * vec2(mix(0.7, CRACK_LONGEST, nextRandom(brick)), 1.0);
        float weight = mix(0.6, 1.4, nextRandom(brick));
        vec2 bent = p + vec2(smoothNoise(p / CRACK_BEND_SIZE + 3.1), smoothNoise(p / CRACK_BEND_SIZE + 47.7)) * CRACK_BEND;
        NetLine crack = netLineAt(bent, cell, 151u ^ brickSeed);
        uint seed = crack.seed;
        float torn = variationAt(p, CRACK_RUN, 2, 37.3, footprint);   // cracks come in clusters: where the skin is torn
        float lengthways = mix(0.45, 1.25, abs(crack.toLine.y));       // and mostly along the brick, the way the clay was pushed
        if (nextRandom(seed) < mix(CRACKED_LEAST, CRACKED_MOST, cracked) * weathering * lengthways * smoothstep(0.38, 0.58, torn))
        {
            float open = smoothstep(0.42, 0.56, torn) * fine;
            float width = CRACK_WIDTH * weight * mix(0.5, 1.5, nextRandom(seed)) * (0.35 + 0.65 * open)   // thinning to nothing at its ends,
                        * (0.45 + 1.3 * grainAt(p + 0.71, 0.0022));                                  // and wider and narrower all along
            float drawn = max(width, 0.6 * footprint);
            float t = crack.away / drawn;
            float slit = exp(-t * t) * open * (width / drawn);

            // The slit itself, steep-sided; and the skin either side of it, one side a little proud.
            face.slope -= crack.toLine * (CRACK_STEEP * 1.2 * t * slit);
            face.slope += crack.toLine * (crack.side * CRACK_LIFT / CRACK_LIFT_REACH * exp(-crack.away / CRACK_LIFT_REACH) * open);
            marks = slit;
            shade *= 1.0 - CRACK_DARK * slit;
        }

        // Specks: small, dark and many.
        Spot speck = spotAt(p, SPECK_SPACING, SPECK_CHANCE * weathering, SPECK_SMALLEST, SPECK_LARGEST, 199u);
        if (speck.fromCentre < 2.0)
        {
            float r = speck.fromCentre * (0.6 + 0.8 * grainAt(p + 0.3, 0.0005));
            face.colour *= mix(vec3(1.0), SPECK, (1.0 - smoothstep(0.5, 1.0, r)) * fine * seenAt(footprint, SPECK_LARGEST * 3.0));
        }

        // Pits: little hollows, their outlines broken.
        Spot pit = spotAt(p, PIT_SPACING, PIT_CHANCE * weathering, PIT_SMALLEST, PIT_LARGEST, 211u);
        if (pit.fromCentre < 2.0)
        {
            float r = pit.fromCentre * (0.55 + 0.9 * grainAt(p, 0.0005));
            float seen = fine * seenAt(footprint, PIT_LARGEST * 3.0);
            float hollow = (1.0 - smoothstep(0.35, 1.0, r)) * seen;
            float rim = 6.0 * r * (1.0 - r) * step(r, 1.0) * seen;
            face.slope += pit.outward * (PIT_STEEP * rim);
            marks = max(marks, hollow);
            shade *= 1.0 - PIT_DARK * hollow;
        }

        // Iron spots: flat and dark, their edges ragged.
        Spot iron = spotAt(p, IRON_SPACING, IRON_CHANCE, IRON_SMALLEST, IRON_LARGEST, 223u);
        if (iron.fromCentre < 2.0)
        {
            float r = iron.fromCentre * (0.6 + 0.8 * grainAt(p, 0.0011));
            face.colour *= mix(vec3(1.0), IRON, (1.0 - smoothstep(0.45, 0.85, r)) * fine);
        }

        // Pale flecks.
        Spot fleck = spotAt(p, FLECK_SPACING, FLECK_CHANCE, FLECK_SMALLEST, FLECK_LARGEST, 227u);
        if (fleck.fromCentre < 2.0)
        {
            float r = fleck.fromCentre * (0.7 + 0.6 * grainAt(p, 0.0007));
            face.colour *= mix(vec3(1.0), FLECK, (1.0 - smoothstep(0.5, 1.0, r)) * fine);
        }
    }

    // Too far to draw them, their darkening stays. In a hollow less light gets in, and nothing shines.
    face.colour *= shade * (1.0 - DETAIL_DARKENS * weathering * (1.0 - seenAt(footprint, MARKS_GONE)));
    face.open = 1.0 - 0.5 * marks;
    face.mirror = 1.0 - marks;
    return face;
}

#endif
