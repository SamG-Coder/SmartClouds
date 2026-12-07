#ifndef SMARTBUILDINGS_CARPET_GLSL
#define SMARTBUILDINGS_CARPET_GLSL

#include "faces.glsl"
#include "building_noise.glsl"
#include "surface.glsl"

// Carpet: a short cut pile. Every tuft is a bundle of fibres rooted in a weave of rows a few
// millimetres apart and leaning the way it was last brushed, so that what is seen from above is
// not the tufts' roots but their tops, each lying over the foot of the next like a scale: pale
// where the fibres' sides catch the light, dark down between them. Which way the pile leans
// changes from place to place - where it has been walked on, where the cleaner went - and that
// is what makes a plain carpet lighter here and darker there.
// Nothing is stored: a tuft is worked out from the number of its place in the weave.
//
// A face of it has: unit.rgb = the colour of its yarn, unit.w = how thick it lies (m),
// pattern.w = 1 for the edge where it stops and its thickness shows, 0 for its top.

const float TUFT = 0.0026;            // from one tuft to the next in the weave (m), both ways
const float PILE = 0.0062;            // how long the pile is (m)
const float TUFT_WIDE = 0.58;         // how far a tuft's top reaches to either side, in tufts ...
const float TUFT_LONG = 1.05;         // ... and along its lean: longer than wide, a top lying over the next one's foot
const float TIP_LIGHTER = 0.30;       // how much lighter a tuft's top is at its tip than in its middle

const float PILE_LEAN_LEAST = 0.30;        // how far over the pile leans: the tip this far from over the root, as a share of its length ...
const float PILE_LEAN_MOST = 0.62;         // ... where it stands up most, and where it has been pressed flat
const float PILE_BRUSHED = 0.40;           // size of the places it has been brushed one way or another (m)
const float PILE_TRODDEN = 0.17;           // ... and of the smaller ones within them

const float PILE_STRAND = 0.00060;         // from one strand of fibres to the next across a tuft (m)
const float PILE_FIBRE = 0.00017;          // ... and from one fibre to the next
const float PILE_FIBRE_LONG = 0.0030;      // how far a fibre shows along it

const float PILE_FOOT_DARK = 0.72;         // how much of the light reaches down to a tuft's foot, against its top
const float TUFTS_ALIKE = 0.24;       // how much one tuft's yarn differs from the next's
const float PILE_SHADING = 0.24;           // how much lighter the pile is seen along its lean than against it
const float PILE_GRAIN = 0.16;             // how much lighter and darker it is from pixel to pixel where a pixel holds several tufts

// Which way the pile leans at a spot, as a unit vector on the floor, and how far over (PILE_LEAN_LEAST to PILE_LEAN_MOST).
vec3 pileLean(vec2 p)
{
    float turn = 1.1 + 2.6 * (smoothNoise(p / PILE_BRUSHED) - 0.5) + 1.5 * (smoothNoise(p / PILE_TRODDEN + 19.7) - 0.5);
    float flat_ = smoothNoise(p / (0.6 * PILE_BRUSHED) + 43.1);
    return vec3(cos(turn), sin(turn), mix(PILE_LEAN_LEAST, PILE_LEAN_MOST, flat_));
}

// Carpet at a point of a face.
// p      where on the floor (m): the same for every face of one carpet
// pixel  how far a pixel reaches on the face (m), along it and up it
Surface carpetAt(Face face, vec2 p, vec2 pixel, vec3 sun, vec3 view)
{
    vec3 yarn = face.unit.rgb;
    float footprint = max(pixel.x, pixel.y);
    if (face.pattern.w > 0.5)
    {
        // Its edge: the cut ends of the pile over the dark line of the backing.
        Relief edge = Relief(yarn * 0.55, vec2(0.0), 0.7, 3.0, 0.0);
        return lit(edge, sun, view, 1.0, 0.0);
    }

    vec3 lean = pileLean(p);
    vec2 way = lean.xy, across = vec2(-way.y, way.x);
    float reach = PILE * lean.z;                 // how far a tuft's tip lies from over its root
    float seeTufts = seenAt(footprint, 0.7 * TUFT);

    // The tops of the tufts round about. A tuft is not a thing with an edge: it is a bundle of
    // fibres, soft, its top lying over the foot of the next - so what shows here is something of
    // each tuft whose top reaches this far, the nearer the more: lighter towards a tip, darker
    // towards a foot, each tuft's yarn a little its own; and dark where no top reaches at all.
    float tops = 1.0, pile = 0.84, lies = 0.0;
    vec2 rounded = vec2(0.0);
    vec2 inTuft = vec2(0.0);    // where the spot is in the tuft whose top is nearest: along its lean and across it (m)
    float tuftSeed = 0.5;
    if (seeTufts > 0.0)
    {
        float reached = 0.0, light = 0.0, nearest = 0.0;
        ivec2 home = ivec2(floor((p - way * (0.6 * reach)) / TUFT));
        for (int j = -1; j <= 1; j++)
        for (int i = -1; i <= 1; i++)
        {
            ivec2 place = home + ivec2(i, j);
            uint state = cellSeed(place, 61u);
            vec2 root = (vec2(place) + 0.5 + (vec2(nextRandom(state), nextRandom(state)) - 0.5) * 0.9) * TUFT;
            float longer = 0.75 + 0.5 * nextRandom(state);
            float own = nextRandom(state);
            vec2 from = p - (root + way * (0.62 * reach * longer));              // from the middle of its top
            float big = 0.7 + 0.8 * nextRandom(state);                           // no two tufts the same size
            float a = dot(from, way) / (TUFT_LONG * TUFT * big), b = dot(from, across) / (TUFT_WIDE * TUFT * big);
            float near = exp(-1.5 * (a * a + b * b));
            reached += near;
            light += near * (1.0 + TUFTS_ALIKE * 2.0 * (own - 0.5) + TIP_LIGHTER * a);
            rounded += near * vec2(a, b);
            if (near > nearest)
            {
                nearest = near;
                inTuft = vec2(dot(from, way), dot(from, across));
                tuftSeed = own;
            }
        }

        tops = smoothstep(0.05, 0.9, reached);
        lies = clamp(rounded.x / max(reached, 1e-4), -1.0, 1.0);                 // -1 at a tuft's foot, 1 at its tip
        rounded /= max(reached, 1e-4);
        pile = light / max(reached, 1e-4) * mix(PILE_FOOT_DARK, 1.0, tops);

        // Tufts lean together in clumps of a few, and a clump that leans one way is lighter than one that leans another.
        pile *= 1.0 + 0.24 * (smoothNoise(p / (3.2 * TUFT) + 71.3) - 0.5);
    }

    // Its fibres, where a pixel is fine enough to tell them apart: strands of them, and fine lines,
    // along the lean. (Lines drawn along a way that turns from place to place would tear; they are
    // drawn along the two of sixteen fixed ways nearest the lean, and the one fades into the other.)
    float seeStrands = seenAt(footprint, 1.2 * PILE_STRAND) * seeTufts, seeFibres = seenAt(footprint, 1.5 * PILE_FIBRE) * seeTufts;
    float fibres = 1.0;
    if (seeStrands > 0.0)
    {
        float turned = atan(way.y, way.x) / (TAU / 16.0) + 1.6 * (smoothNoise(p / (2.2 * TUFT) + 3.3) - 0.5);   // (tufts splay a little, each its own way)
        float first = floor(turned);
        vec2 lines = vec2(0.0);
        for (int n = 0; n < 2; n++)
        {
            float angle = (first + float(n)) * (TAU / 16.0);
            vec2 alongIt = vec2(cos(angle), sin(angle)), acrossIt = vec2(-alongIt.y, alongIt.x);
            vec2 q = vec2(dot(p, acrossIt), dot(p, alongIt)) + 3.7 * float(n);
            float share = n == 0 ? 1.0 - (turned - first) : turned - first;
            lines += share * vec2(
                smoothNoise(vec2(q.x / PILE_STRAND, q.y / (1.6 * PILE_FIBRE_LONG))),
                smoothNoise(vec2(q.x / PILE_FIBRE + 9.1, q.y / PILE_FIBRE_LONG)));
        }

        fibres += 0.26 * (lines.x - 0.5) * seeStrands + 0.30 * (lines.y - 0.5) * seeFibres;
    }

    // Where tufts are too small in the picture to be told apart: what they come to, and still not smooth.
    float grainSize = log2(max(footprint, 1e-5) * 1.6);
    float grain = mix(smoothNoise(p / exp2(floor(grainSize))), smoothNoise(p / exp2(floor(grainSize) + 1.0) + 5.3), fract(grainSize));
    pile = mix(0.84 + PILE_GRAIN * (grain - 0.5), pile * fibres, seeTufts);

    // Seen along its lean the sides of the fibres show, which are pale; seen against it their cut ends and the dark between.
    vec2 towards = view.xy / max(length(view.xy), 1e-4);
    float shading = 1.0 + PILE_SHADING * dot(towards, way) * (1.0 - view.z) * mix(0.6, 1.3, (lean.z - PILE_LEAN_LEAST) / (PILE_LEAN_MOST - PILE_LEAN_LEAST));

    Relief relief;
    relief.colour = yarn * pile * shading;

    // The pile's top leans as the pile does, and each tuft's top is rounded.
    relief.slope = -way * (0.30 * lean.z) - (way * rounded.x + across * rounded.y) * (0.5 * seeTufts);
    relief.open = mix(0.9, mix(0.6, 1.0, tops) * (0.85 + 0.15 * lies), seeTufts);
    relief.shine = 3.0;
    relief.mirror = 0.0;
    return lit(relief, sun, view, 1.0, 0.25);
}

#endif
