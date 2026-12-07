#ifndef SMARTEARTH_EARTH_STRANDS_GLSL
#define SMARTEARTH_EARTH_STRANDS_GLSL

#include "earth_noise.glsl"

// Thin things that lie on earth: the fine roots that come up with every spadeful, and the dead
// stems and bits of straw that a lawn leaves behind. Each is a piece of a circle - nearly
// straight for a stem, curled for a root - lying where it lies whatever looks at it, like the
// grains (earth_grains.glsl): a few to a cell of a grid, worked out from the number of the cell.

// One kind of strand.
struct StrandKind
{
    float cell;        // side of a cell of its grid (m); a strand is at most twice that long
    float perCell;     // how many strands a cell has, up to 2 (fractions: that share of cells has one more)
    vec2 lengths;      // shortest and longest (m)
    vec2 widths;       // thinnest and thickest (m)
    vec2 bends;        // least and most it curls: radians turned per metre
    uint salt;
};

// The strand that lies over a spot, if any.
struct Strand
{
    float cover;       // how much of the pixel it covers, 0 to 1
    float across;      // where across the strand the spot is: -1 at one edge, 1 at the other
    vec2 side;         // unit vector across the strand there
    float seed;        // the strand's own random number
    float width;       // how thick it is (m)
};

const Strand NO_STRAND = Strand(0.0, 0.0, vec2(1.0, 0.0), 0.0, 0.0);

// The strand of one kind that covers a spot most. 'footprint' is the metres of ground a pixel covers.
Strand strandAt(vec2 xz, StrandKind kind, float footprint)
{
    Strand found = NO_STRAND;
    ivec2 home = ivec2(floor(xz / kind.cell));
    for (int j = -1; j <= 1; j++)
    for (int i = -1; i <= 1; i++)
    {
        ivec2 cell = home + ivec2(i, j);
        uint state = cellSeed(cell, kind.salt);
        for (int n = 0; n < 2; n++)
        {
            float chance = nextRandom(state);
            vec2 middle = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * kind.cell;
            float turn = nextRandom(state) * TAU;
            float halfLength = 0.5 * min(mix(kind.lengths.x, kind.lengths.y, nextRandom(state)), 2.0 * kind.cell);
            float bend = mix(kind.bends.x, kind.bends.y, nextRandom(state)) * (nextRandom(state) < 0.5 ? -1.0 : 1.0);
            float width = mix(kind.widths.x, kind.widths.y, nextRandom(state));
            float seed = nextRandom(state);
            if (chance >= kind.perCell - float(n))
            {
                continue;
            }

            // A piece of a circle: its middle, the way it heads there, and how sharply it turns.
            bend = clamp(bend, -1.1 / halfLength, 1.1 / halfLength);   // no more than a third of a circle
            bend = abs(bend) < 2.0 ? (bend < 0.0 ? -2.0 : 2.0) : bend;
            float radius = 1.0 / abs(bend);
            vec2 heading = vec2(cos(turn), sin(turn));
            vec2 inward = quarterTurned(heading) * sign(bend);
            vec2 from = xz - (middle + inward * radius);
            float out_ = length(from);
            float reach = 0.5 * width + footprint;
            if (abs(out_ - radius) > reach)
            {
                continue;
            }

            vec2 local = vec2(-dot(from, inward), dot(from, heading));
            float halfSweep = halfLength / radius;
            float away, across;
            if (abs(atan(local.y, local.x)) <= halfSweep)
            {
                away = abs(out_ - radius);
                across = (out_ - radius) / (0.5 * width);
            }
            else
            {
                vec2 end = radius * vec2(cos(halfSweep), sin(halfSweep));
                away = length(vec2(local.x, abs(local.y)) - end);
                across = sign(out_ - radius) * away / (0.5 * width);
            }

            float cover = saturate((0.5 * width - away) / max(footprint, 1e-5) + 0.5) * min(width / max(footprint, 1e-5), 1.0);
            if (cover > found.cover)
            {
                found = Strand(cover, clamp(across, -1.0, 1.0), from / max(out_, 1e-6), seed, width);
            }
        }
    }

    return found;
}

#endif
