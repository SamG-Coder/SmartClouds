#ifndef SMARTGRASS_PLANTS_GLSL
#define SMARTGRASS_PLANTS_GLSL

#include "materials.glsl"
#include "blade.glsl"

// WHAT grows on the lawn. Each function describes one blade of one kind of plant, from nothing
// but the cell it stands in, its slot in that cell and the lawn map. Three kinds make up a lawn:
//
//   tufts   grass grows in tufts: a few dozen blades fanning out of one crown, upright in the
//           middle and lying almost flat at the rim. A tuft is either alive (green, with the odd
//           dry blade) or dead (straw, and more collapsed).
//   thatch  the dead grass of earlier seasons, lying in a loose mat a centimetre or two deep.
//           Each strand rests at its own height, so they cross over and shade one another.
//   weeds   rosettes of broad leaves pressed against the ground.
//
// What makes a dry lawn look like one is the mix: pale strands catching the sun, the dark gaps
// between them, and green tufts standing out of the mat.

const uint SALT_THATCH = 11u;
const uint SALT_TUFT = 23u;
const uint SALT_WEED = 37u;

// 'age': 0 = recently dead, mostly pale and golden; 1 = long dead, mostly grey and brown.
void setDeadMaterial(inout Blade blade, inout uint state, float age)
{
    float pick = pow(nextRandom(state), mix(1.5, 0.5, age));
    blade.baseColour = strawColour(pick) * mix(0.8, 1.1, nextRandom(state));
    blade.tipColour = blade.baseColour;
    blade.tipStart = 1.0;
    blade.gloss = 0.45;
    blade.glow = 0.25;
}

// 'freshness': 0 = about to die back, 1 = thriving.
void setLivingMaterial(inout Blade blade, inout uint state, float freshness)
{
    blade.baseColour = mix(LEAF_DEEP, LEAF_BRIGHT, nextRandom(state)) * mix(0.85, 1.15, nextRandom(state));

    // Blades die from the tip: the drier the lawn, the further down the straw colour reaches.
    blade.tipColour = mix(blade.baseColour, STRAW_GOLD, saturate(1.1 - freshness) * nextRandom(state));
    blade.tipStart = mix(0.55, 0.95, nextRandom(state));
    blade.gloss = 0.7;
    blade.glow = 0.6;
}

Blade noBlade()
{
    Blade blade;
    blade.root = blade.bend = blade.tip = vec3(0.0);
    blade.facing = vec2(1.0, 0.0);
    blade.width = blade.outline = blade.roll = blade.twist = blade.present = 0.0;
    blade.baseColour = blade.tipColour = vec3(0.0);
    blade.tipStart = 1.0;
    blade.gloss = blade.glow = 0.0;
    blade.canopy = 0.01;
    return blade;
}

// ---- Tufts ----

// How strongly a tuft's blades are swept towards one side, as a fraction of their fanning out.
const float TUFT_COMB = 0.8;

// How much of a blade's direction is its own rather than straight out from the crown. Without
// it a tuft is a neat star, which grass never is.
const float TUFT_DISORDER = 1.2;

// Lean of a blade from the vertical (radians): in the middle of a tuft and at its rim.
const float LEAN_CENTRE = 0.25;
const float LEAN_RIM = 1.05;

// Extra lean of dead blades, which have lost the stiffness that held them up.
const float LEAN_DEAD = 0.55;

const float BLADE_WIDTH_MIN = 0.0013;  // m; most blades are near this
const float BLADE_WIDTH_MAX = 0.0036;

// Share of the blades of a living tuft that are dead.
const float DEAD_BLADES = 0.12;

struct Tuft
{
    vec2 centre;   // m
    float radius;  // of the crown the blades grow out of (m)
    float size;    // scales the number and length of its blades; 0 = no tuft in this cell
    float alive;   // 1 = alive, 0 = dead
    float fresh;   // how well a living tuft is doing, 0 to 1
    vec2 comb;     // its blades are swept towards this side
    uint seed;     // start of the random sequence of its blades
};

// The tuft in one cell of the tuft grid (which may be no tuft at all).
// Also used by the ground shader, to darken the soil under each tuft.
Tuft tuftInCell(ivec2 cell, float cellSize)
{
    uint state = cellSeed(cell, SALT_TUFT);

    Tuft tuft;
    tuft.centre = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
    Lawn lawn = sampleLawn(tuft.centre);

    // More cover means more of the cells hold a tuft. A tuft grows in over a small range of
    // cover instead of popping up, which matters while the lawn is changing.
    float grown = smoothstep(0.0, 0.08, lawn.cover - nextRandom(state) * 0.92);
    tuft.size = grown * lawn.vigour * mix(0.6, 1.35, nextRandom(state));
    // In a closed lawn the tufts have grown into one another and there is no telling them apart.
    tuft.radius = cellSize * mix(0.30, 0.60, nextRandom(state)) * max(tuft.size, 0.3) * mix(1.0, 1.8, lawn.cover * lawn.cover);

    float luck = nextRandom(state);
    tuft.alive = smoothstep(-0.04, 0.04, lawn.vitality - luck);
    tuft.fresh = saturate(lawn.vitality * 0.6 + 0.4 * (lawn.vitality - luck) + 0.3);

    tuft.comb = unitVector(TAU * nextRandom(state)) * TUFT_COMB * nextRandom(state);
    tuft.seed = state;
    return tuft;
}

Blade tuftBlade(ivec2 cell, uint slot, float share, float widened, float fullSlots, float cellSize)
{
    Blade blade = noBlade();
    Tuft tuft = tuftInCell(cell, cellSize);
    if (tuft.size <= 0.0)
    {
        return blade;
    }

    uint tuftState = tuft.seed;
    float count = fullSlots * mix(0.7, 1.0, nextRandom(tuftState)) * smoothstep(0.0, 0.5, tuft.size);
    blade.present = saturate(count * share - float(slot));
    if (blade.present <= 0.0)
    {
        return blade;
    }

    uint state = pcgHash(tuft.seed ^ (slot * 2654435761u));
    float rim = nextRandom(state);  // 0 = in the middle of the tuft, 1 = at its rim
    vec2 outward = unitVector(TAU * nextRandom(state));
    vec2 ownWay = unitVector(TAU * nextRandom(state)) * TUFT_DISORDER * nextRandom(state);
    blade.facing = normalize(outward + ownWay + tuft.comb);

    float dead = max(1.0 - tuft.alive, step(1.0 - DEAD_BLADES, nextRandom(state)));
    float bladeLength = frame.growth.x * tuft.size * mix(0.45, 1.1, nextRandom(state)) * mix(1.0, 0.75, dead);
    float lean = mix(LEAN_CENTRE, LEAN_RIM, pow(rim, 0.7)) + dead * LEAN_DEAD + (nextRandom(state) - 0.5) * 0.4;
    lean = clamp(lean, 0.08, 1.50);

    float reach = bladeLength * sin(lean);
    float rise = bladeLength * cos(lean);
    vec3 forward = level(blade.facing);
    vec3 sideways = level(perpendicular(blade.facing));

    // A blade starts out steeper than it ends: it leaves the crown going up and bows over.
    blade.root = level(tuft.centre + outward * tuft.radius * rim);
    blade.tip = blade.root + forward * reach + UP * rise;
    blade.bend = blade.root + forward * reach * 0.30 + UP * (rise * 0.90 + reach * 0.18)
               + sideways * (nextRandom(state) - 0.5) * 0.25 * bladeLength;

    // (Thinned-out lawn far away is drawn with fewer, wider blades that cover the same ground.)
    float widthPick = nextRandom(state);
    blade.width = mix(BLADE_WIDTH_MIN, BLADE_WIDTH_MAX, widthPick * widthPick) * sqrt(min(tuft.size, 1.2))
                * mix(1.0, 0.6, dead) * widened;
    blade.outline = 0.0;
    blade.roll = (nextRandom(state) - 0.5) * 0.9;
    blade.twist = (nextRandom(state) - 0.5) * 1.8;
    blade.canopy = max(frame.growth.x * tuft.size * 0.5, 0.01);

    // A dead blade is straw from the tip down to the crown, which rots brown.
    Blade living = blade;
    setLivingMaterial(living, state, tuft.fresh);
    setDeadMaterial(blade, state, 0.7);
    blade.baseColour = mix(blade.tipColour, STRAW_BROWN, 0.7);
    blade.tipStart = 0.1;
    if (dead < 1.0)
    {
        // While a tuft is dying (or coming back) its blades are part-way between the two.
        blade.baseColour = mix(living.baseColour, blade.baseColour, dead);
        blade.tipColour = mix(living.tipColour, blade.tipColour, dead);
        blade.tipStart = mix(living.tipStart, blade.tipStart, dead);
        blade.gloss = mix(living.gloss, blade.gloss, dead);
        blade.glow = mix(living.glow, blade.glow, dead);
    }

    return blade;
}

// ---- Thatch ----

// Depth of a full mat of thatch (m). Strands rest anywhere between the soil and its top.
const float THATCH_DEPTH = 0.018;

// Strands lie within this angle (radians) either side of the way the mat was last combed -
// by the mower, by feet, by the wind. The combing changes direction every metre or so.
const float STRAND_SPREAD = 4.4;
const float COMB_PATCH = 6.0;

// Most strands are fallen leaves: flat ribbons pointed at both ends.
const float STRAND_LENGTH_MIN = 0.008;  // m
const float STRAND_LENGTH_MAX = 0.036;
const float STRAND_WIDTH_MIN = 0.0009;
const float STRAND_WIDTH_MAX = 0.0022;

// The rest are stems and runners: thin, long and nearly straight.
const float STEM_SHARE = 0.12;
const float STEM_LENGTH_MIN = 0.025;
const float STEM_LENGTH_MAX = 0.08;
const float STEM_WIDTH_MIN = 0.0006;
const float STEM_WIDTH_MAX = 0.0013;

// Size (m) of the patches in which the thatch is all of one age, and so of one colour.
const float THATCH_PATCH = 1.6;

// Thatch lies in drifts: thick in one spot, worn thin a few centimetres on. This is the size
// (m) at which the noise that decides it repeats, and the thinnest and thickest it makes the mat.
const float DRIFT_TILE = 0.9;
const float DRIFT_THIN = 0.35;
const float DRIFT_THICK = 1.5;

Blade thatchStrand(ivec2 cell, uint slot, float share, float widened, float fullSlots, float cellSize)
{
    Blade blade = noBlade();
    uint state = pcgHash(cellSeed(cell, SALT_THATCH) ^ (slot * 2654435761u));

    vec2 centre = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
    Lawn lawn = sampleLawn(centre);

    // The more thatch, the more of the slots hold a strand.
    float drift = textureLod(noiseMap, centre / DRIFT_TILE + 0.17, 0.0).g;
    float amount = lawn.thatch * mix(DRIFT_THIN, DRIFT_THICK, smoothstep(0.3, 0.7, drift));
    blade.present = saturate(fullSlots * amount * share - float(slot));
    if (blade.present <= 0.0)
    {
        return blade;
    }

    float combed = PI * textureLod(noiseMap, centre / COMB_PATCH + 0.71, 0.0).r;
    blade.facing = unitVector(combed + (nextRandom(state) - 0.5) * STRAND_SPREAD);
    vec3 forward = level(blade.facing);
    vec3 sideways = level(perpendicular(blade.facing));

    float stem = step(1.0 - STEM_SHARE, nextRandom(state));
    float pick = pow(nextRandom(state), 1.5);
    float bladeLength = mix(mix(STRAND_LENGTH_MIN, STRAND_LENGTH_MAX, pick), mix(STEM_LENGTH_MIN, STEM_LENGTH_MAX, pick), stem);
    float depth = THATCH_DEPTH * min(amount, 1.0);
    vec3 middle = level(centre) + UP * (0.001 + depth * nextRandom(state));

    // Each end rests at its own height, and the strand bows a little to one side.
    blade.root = middle - forward * bladeLength * 0.5;
    blade.tip = middle + forward * bladeLength * 0.5;
    blade.root.y = 0.001 + depth * nextRandom(state);
    blade.tip.y = 0.001 + depth * nextRandom(state);
    blade.bend = middle + sideways * (nextRandom(state) - 0.5) * mix(0.35, 0.12, stem) * bladeLength;

    pick = nextRandom(state);
    blade.width = mix(mix(STRAND_WIDTH_MIN, STRAND_WIDTH_MAX, pick), mix(STEM_WIDTH_MIN, STEM_WIDTH_MAX, pick), stem)
                * widened;
    blade.outline = mix(mix(0.55, 1.0, nextRandom(state)), 0.0, stem);

    // Dead leaves curl and twist as they dry, so few of them lie flat: each catches the sun at
    // its own angle, and at angles that change along it.
    blade.roll = (nextRandom(state) - 0.5) * 1.1;
    blade.twist = (nextRandom(state) - 0.5) * 2.2;
    blade.canopy = max(depth, 0.004);

    // Old thatch is greyer and browner than fresh, and darker, in patches a hand or two wide.
    float age = saturate((textureLod(noiseMap, centre / THATCH_PATCH + 0.43, 0.0).g - 0.5) * 3.0 + 0.4);
    setDeadMaterial(blade, state, age);
    blade.baseColour *= mix(1.2, 0.65, age);
    blade.tipColour = blade.baseColour;
    return blade;
}

// ---- Weeds ----

// Chance that a weed cell holds a rosette when the lawn has as many weeds as it can.
const float WEED_CHANCE = 0.30;

const float WEED_LEAF_LENGTH = 0.075;  // m
const float WEED_LEAF_WIDTH = 0.30;    // as a fraction of the leaf's length

Blade weedLeaf(ivec2 cell, uint slot, float share, float widened, float fullSlots, float cellSize)
{
    Blade blade = noBlade();
    uint state = cellSeed(cell, SALT_WEED);

    vec2 centre = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
    Lawn lawn = sampleLawn(centre);

    // Weeds come up where the grass leaves them room, but not on dead ground.
    float chance = frame.growth.z * WEED_CHANCE * (0.4 + 0.6 * lawn.vitality);
    float size = smoothstep(0.0, 0.04, chance - nextRandom(state)) * mix(0.6, 1.4, nextRandom(state));
    float leaves = fullSlots * mix(0.5, 1.0, nextRandom(state));
    float turn = nextRandom(state);
    blade.present = size > 0.0 ? saturate(leaves * share - float(slot)) : 0.0;
    if (blade.present <= 0.0)
    {
        return blade;
    }

    state = pcgHash(state ^ (slot * 2654435761u));

    // Leaves spread evenly around the crown, like the spokes of a wheel.
    blade.facing = unitVector(TAU * (turn + (float(slot) + 0.6 * nextRandom(state)) / leaves));
    vec3 forward = level(blade.facing);

    float bladeLength = WEED_LEAF_LENGTH * size * mix(0.6, 1.0, nextRandom(state));
    float lean = mix(1.05, 1.45, nextRandom(state));
    float reach = bladeLength * sin(lean);
    float rise = bladeLength * cos(lean);

    blade.root = level(centre + blade.facing * 0.004);
    blade.tip = blade.root + forward * reach + UP * rise;
    blade.bend = blade.root + forward * reach * 0.45 + UP * (rise * 1.3 + 0.004);

    blade.width = bladeLength * WEED_LEAF_WIDTH * mix(0.8, 1.2, nextRandom(state));
    blade.outline = 1.0;
    blade.twist = (nextRandom(state) - 0.5) * 0.5;
    blade.canopy = max(bladeLength * 0.3, 0.01);

    blade.baseColour = WEED_LEAF * mix(0.8, 1.2, nextRandom(state));
    blade.tipColour = blade.baseColour * 1.1;
    blade.tipStart = 0.5;
    blade.gloss = 0.3;
    blade.glow = 0.35;
    return blade;
}

#endif
