#ifndef SMARTROADS_BRICKS_GLSL
#define SMARTROADS_BRICKS_GLSL

#include "concrete.glsl"

// The rows of bricks that edge the lawn: clay bricks laid on their sides end to end in the
// soil, no two quite in line, weathered pale, a few cracked. Every brick is worked out from
// its number along the row, so the same brick is there whenever the camera comes back.

const vec3 BRICK = vec3(0.360, 0.240, 0.205);        // weathered clay: a pale salmon
const vec3 BRICK_RED = vec3(0.270, 0.150, 0.120);    // one that has kept more of its colour
const vec3 BRICK_PALE = vec3(0.420, 0.330, 0.300);   // one bleached nearly white
const vec3 BRICK_BURNT = vec3(0.160, 0.110, 0.100);  // one that sat too near the fire in the kiln
const float BRICKS_RED = 0.25;         // shares of the bricks that are not the usual colour
const float BRICKS_PALE = 0.12;
const float BRICKS_BURNT = 0.07;
const float BRICK_DARKEST = 0.82;      // one brick to the next, the colour varies between this ...
const float BRICK_LIGHTEST = 1.15;     // ... and this times the usual
const vec3 SOIL = vec3(0.060, 0.050, 0.040);         // what shows between and beside the bricks
const float SHINE_BRICK = 8.0;         // how tight a highlight a brick makes: hardly any
const float BRICK_JOINT = 0.006;       // gap between one brick and the next (m)
const float BRICK_CORNER = 0.004;      // how far a brick's corners are rounded off (m)
const float BRICK_SHIFT = 0.004;       // a brick sits out of line by up to this much (m) ...
const float BRICK_TURN = 0.025;        // ... and askew by up to this much (radians)
const float BRICK_BLOTCH = 0.03;       // a brick's face varies at this size (m) ...
const float BRICK_BLOTCHED = 0.42;     // ... by this much
const float BRICK_GRAIN = 0.0012;      // the grain of the clay (m) ...
const float BRICK_GRAINY = 0.16;       // ... and how strongly it shows
const float BRICK_PIT = 0.0022;        // weather has pitted the faces: pits about this size (m) ...
const float BRICK_PITTED = 0.35;       // ... this much darker
const float BRICK_RIM = 0.008;         // dirt darkens a band this wide round a brick's edge (m) ...
const float BRICK_RIM_DARK = 0.22;     // ... by this much
const float BRICK_ROUNDED = 0.006;     // a brick's top rounds over within this far of its edge (m)
const float BRICKS_CRACKED = 0.14;     // share of the bricks that have cracked across
const float BRICK_CRACK = 0.0007;      // half the width of the crack (m)
const float BRICK_CRACK_DARK = 0.6;    // how dark it is

// across  metres across the row from its edge nearer the road
// along   metres along the road
// side    -1 for one side of the road, +1 for the other
vec3 brickRadiance(float across, float along, float side, vec3 view, RoadLight light, float footprint)
{
    vec2 size = frame.brick.xy;        // length along the row, width across it
    float play = frame.brick.z;
    vec2 spot = vec2(across + (side < 0.0 ? 0.0 : 23.9), along);

    // Which brick, and where on it: x along the brick from its middle, y across it.
    float pitch = size.x + BRICK_JOINT;
    float bricks = along / pitch + (side < 0.0 ? 0.0 : 0.43);
    uint seed = cellSeed(ivec2(int(floor(bricks)), side < 0.0 ? 4 : 5), 83u);
    vec2 onBrick = vec2((fract(bricks) - 0.5) * pitch, across - play - 0.5 * size.y);

    // No two bricks are quite in line.
    onBrick.y -= (nextRandom(seed) - 0.5) * 2.0 * min(BRICK_SHIFT, play);
    float turn = (nextRandom(seed) - 0.5) * 2.0 * BRICK_TURN;
    onBrick = vec2(onBrick.x * cos(turn) - onBrick.y * sin(turn), onBrick.x * sin(turn) + onBrick.y * cos(turn));

    // How far outside the brick's rounded outline this point is (m): negative on the brick.
    vec2 beyond = abs(onBrick) - (0.5 * size - BRICK_CORNER);
    float outside = length(max(beyond, 0.0)) + min(max(beyond.x, beyond.y), 0.0) - BRICK_CORNER;
    float brickShare = clamp(0.5 - outside / max(footprint, 1e-6), 0.0, 1.0);

    // The clay.
    float kind = nextRandom(seed);
    vec3 clay = BRICK;
    if (kind < BRICKS_RED) clay = BRICK_RED;
    else if (kind < BRICKS_RED + BRICKS_PALE) clay = BRICK_PALE;
    else if (kind < BRICKS_RED + BRICKS_PALE + BRICKS_BURNT) clay = BRICK_BURNT;

    clay *= mix(BRICK_DARKEST, BRICK_LIGHTEST, nextRandom(seed));
    clay *= 1.0 + (variationAt(spot, BRICK_BLOTCH, 3, 61.7, footprint) - 0.5) * BRICK_BLOTCHED;
    clay *= 1.0 + speckAt(spot, BRICK_GRAIN) * BRICK_GRAINY * seenAt(footprint, BRICK_GRAIN);
    clay *= 1.0 - BRICK_PITTED * smoothstep(0.7, 1.3, speckAt(spot + 9.1, BRICK_PIT)) * seenAt(footprint, BRICK_PIT);
    clay *= 1.0 - BRICK_RIM_DARK * (1.0 - smoothstep(0.0, BRICK_RIM, -outside));

    // Some have cracked across, a little off square.
    if (nextRandom(seed) < BRICKS_CRACKED)
    {
        float fromCrack = onBrick.x - (nextRandom(seed) - 0.5) * 0.6 * size.x - onBrick.y * (nextRandom(seed) - 0.5);
        clay *= 1.0 - BRICK_CRACK_DARK * lineCover(fromCrack, BRICK_CRACK, footprint);
    }

    vec3 soil = SOIL * (1.0 + speckAt(spot, BRICK_GRAIN * 2.0) * 0.3 * seenAt(footprint, BRICK_GRAIN * 2.0));
    vec3 albedo = mix(soil, clay, brickShare);

    // A brick's top rounds over at its edges; the soil between lies flat.
    vec2 outward = beyond.x > beyond.y ? vec2(sign(onBrick.x), 0.0) : vec2(0.0, sign(onBrick.y));
    float rounded = smoothstep(-BRICK_ROUNDED, 0.0, outside) * brickShare * seenAt(footprint, BRICK_ROUNDED);
    vec3 normal = normalize(vec3(outward.y * rounded, 1.0, outward.x * rounded));

    return hardSurfaceRadiance(albedo, normal, view, SHINE_BRICK, light);
}

#endif
