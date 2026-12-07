#ifndef SMARTGRASS_LITTER_GLSL
#define SMARTGRASS_LITTER_GLSL

// What lies on the ground (Cover.litter): dead grass, fallen leaves, bark. Included by plants.glsl.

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

Blade thatchStrand(ivec2 cell, uint slot, float share, float widened, float fullSlots, float cellSize, Cover cover, GroundPlane plane)
{
    Blade blade = noBlade();
    uint state = pcgHash(cellSeed(cell, SALT_THATCH) ^ (slot * 2654435761u));

    vec2 centre = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
    Lawn lawn = sampleLawn(centre, cover);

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
    vec3 middle = onGround(plane, centre) + UP * (0.001 + depth * nextRandom(state));

    // Each end rests at its own height, and the strand bows a little to one side.
    blade.root = middle - forward * bladeLength * 0.5;
    blade.tip = middle + forward * bladeLength * 0.5;
    blade.root.y = heightOn(plane, blade.root.xz) + 0.001 + depth * nextRandom(state);
    blade.tip.y = heightOn(plane, blade.tip.xz) + 0.001 + depth * nextRandom(state);
    blade.ground = heightOn(plane, centre);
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

// ---- Fallen leaves ----
// Gum leaves, as on every lawn of the ground photographs: long, narrow, pointed at both ends, dried
// pale or reddened or weathered grey, curling a little as they dry. They lie in drifts - thick
// under where a tree would be, a few blown across open ground - on the grass where there is grass.

const uint SALT_LEAF = 61u;
const float FALLEN_LEAF_LENGTH_MIN = 0.06;   // m
const float FALLEN_LEAF_LENGTH_MAX = 0.14;
const float FALLEN_LEAF_WIDTH = 0.25;        // as a share of its length
const float LEAF_DRIFT_TILE = 2.3;           // m: the size at which the noise that drifts them repeats

// How much of the ground a full litter of leaves hides, and their colour taken together: what the
// ground shows where they are too far off to be drawn (ground.glsl).
const float LEAVES_HIDE = 0.33;
const vec3 LEAVES_AVERAGE = vec3(0.40, 0.29, 0.18);

// How many leaves lie at a spot, as a share of a full litter of them (more than 1 in a drift).
float leavesAt(vec2 xz, Cover cover)
{
    float drift = textureLod(noiseMap, xz / LEAF_DRIFT_TILE + 0.41, 0.0).r;
    return cover.litter.leaves * mix(0.25, 1.75, smoothstep(0.35, 0.65, drift));
}

Blade fallenLeaf(ivec2 cell, uint slot, float share, float widened, float fullSlots, float cellSize, Cover cover, GroundPlane plane)
{
    Blade blade = noBlade();
    if (cover.litter.leaves <= 0.0)
    {
        return blade;
    }

    uint state = pcgHash(cellSeed(cell, SALT_LEAF) ^ (slot * 2654435761u));
    vec2 centre = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
    float amount = leavesAt(centre, cover);
    blade.present = saturate(fullSlots * amount * share - float(slot));
    if (blade.present <= 0.0)
    {
        return blade;
    }

    blade.facing = unitVector(TAU * nextRandom(state));
    vec3 forward = level(blade.facing);
    vec3 sideways = level(perpendicular(blade.facing));
    float leafLength = mix(FALLEN_LEAF_LENGTH_MIN, FALLEN_LEAF_LENGTH_MAX, nextRandom(state));

    // On grass it rests on the blades; on bare ground, on the ground. Its ends and its middle each at their own height.
    Lawn lawn = sampleLawn(centre, cover);
    float resting = 0.002 + 0.45 * cover.grass.height * lawn.cover * nextRandom(state);
    vec3 middle = onGround(plane, centre) + UP * resting;
    blade.root = middle - forward * leafLength * 0.5;
    blade.tip = middle + forward * leafLength * 0.5;
    blade.root.y = heightOn(plane, blade.root.xz) + resting * nextRandom(state) + 0.001;
    blade.tip.y = heightOn(plane, blade.tip.xz) + resting * nextRandom(state) + 0.001;
    blade.bend = middle + sideways * (nextRandom(state) - 0.5) * 0.18 * leafLength + UP * 0.004 * nextRandom(state);
    blade.ground = heightOn(plane, centre);

    blade.width = leafLength * FALLEN_LEAF_WIDTH * mix(0.75, 1.25, nextRandom(state)) * widened;
    blade.outline = 1.0;
    blade.roll = (nextRandom(state) - 0.5) * 0.8;   // dried leaves curl a little: few lie quite flat
    blade.twist = (nextRandom(state) - 0.5) * 1.0;
    blade.canopy = 0.01;

    float pick = nextRandom(state);
    vec3 colour = pick < 0.45 ? mix(LEAF_LITTER_PALE, LEAF_LITTER_GREY, nextRandom(state) * 0.7)
                : pick < 0.8 ? mix(LEAF_LITTER_RED, LEAF_LITTER_PALE, nextRandom(state) * 0.6)
                : mix(LEAF_LITTER_GREY, STRAW_BROWN, nextRandom(state));
    colour *= 0.85;
    blade.baseColour = colour * mix(0.8, 1.15, nextRandom(state));
    blade.tipColour = blade.baseColour * mix(0.85, 1.1, nextRandom(state));
    blade.tipStart = 0.5;
    blade.gloss = 0.35;
    blade.glow = 0.25;
    return blade;
}

// ---- Bark mulch ----
// Chips of bark and bits of twig, as in the garden beds of the ground photographs, and the forest
// floor under trees: flat pieces a few centimetres long, grey where weathered and dark where not,
// in a loose layer a centimetre or two deep that hides the ground where it is thick.

const uint SALT_MULCH = 67u;
const float MULCH_DEPTH = 0.016;   // m, of a full layer
const float CHIP_LENGTH_MIN = 0.012;
const float CHIP_LENGTH_MAX = 0.055;
const float TWIG_SHARE = 0.15;

const float MULCH_HIDE = 1.0;
const vec3 MULCH_AVERAGE = vec3(0.125, 0.112, 0.098);

// How much bark lies at a spot, as a share of a full layer of it.
float mulchAt(vec2 xz, Cover cover)
{
    float drift = textureLod(noiseMap, xz / 1.1 + 0.87, 0.0).g;
    return cover.litter.mulch * mix(0.6, 1.4, smoothstep(0.3, 0.7, drift));
}

Blade barkChip(ivec2 cell, uint slot, float share, float widened, float fullSlots, float cellSize, Cover cover, GroundPlane plane)
{
    Blade blade = noBlade();
    if (cover.litter.mulch <= 0.0)
    {
        return blade;
    }

    uint state = pcgHash(cellSeed(cell, SALT_MULCH) ^ (slot * 2654435761u));
    vec2 centre = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
    float amount = mulchAt(centre, cover);
    blade.present = saturate(fullSlots * amount * share - float(slot));
    if (blade.present <= 0.0)
    {
        return blade;
    }

    blade.facing = unitVector(TAU * nextRandom(state));
    vec3 forward = level(blade.facing);
    vec3 sideways = level(perpendicular(blade.facing));
    float twig = step(1.0 - TWIG_SHARE, nextRandom(state));
    float pieceLength = mix(mix(CHIP_LENGTH_MIN, CHIP_LENGTH_MAX, pow(nextRandom(state), 1.3)), mix(0.03, 0.09, nextRandom(state)), twig);
    float depth = MULCH_DEPTH * min(amount, 1.0);
    vec3 middle = onGround(plane, centre) + UP * (0.001 + depth * nextRandom(state));
    blade.root = middle - forward * pieceLength * 0.5;
    blade.tip = middle + forward * pieceLength * 0.5;
    blade.root.y = heightOn(plane, blade.root.xz) + 0.001 + depth * nextRandom(state);
    blade.tip.y = heightOn(plane, blade.tip.xz) + 0.001 + depth * nextRandom(state);
    blade.bend = middle + sideways * (nextRandom(state) - 0.5) * 0.08 * pieceLength;
    blade.ground = heightOn(plane, centre);

    blade.width = mix(pieceLength * mix(0.22, 0.42, nextRandom(state)), mix(0.002, 0.004, nextRandom(state)), twig) * widened;
    blade.outline = mix(mix(0.05, 0.35, nextRandom(state)), 0.0, twig);   // chips: blunt and square-ish
    blade.roll = (nextRandom(state) - 0.5) * 0.7;
    blade.twist = (nextRandom(state) - 0.5) * 0.4;
    blade.canopy = max(depth, 0.004);

    float weathered = pow(nextRandom(state), 0.6);
    blade.baseColour = mix(BARK_DARK, BARK_PALE, weathered) * mix(0.85, 1.15, nextRandom(state));
    blade.baseColour = mix(blade.baseColour, BARK_DARK * 1.3, twig * 0.6);
    blade.tipColour = blade.baseColour * mix(0.8, 1.1, nextRandom(state));
    blade.tipStart = 0.6;
    blade.gloss = 0.15;
    blade.glow = 0.0;
    return blade;
}

// ---- Gravel and stones ----
// Small rounded stones scattered on sandy ground, and stones of a few centimetres lying close
// together (the ground photographs 19, 20 and 12). Not ribbons: each is a lump, a little dome
// with an uneven outline (blade_vertex.glsl, stoneVertex), sitting partly in the ground. A Blade
// carries it: root its middle on the ground, width its radius, tip.y - root.y its height,
// facing the way it is longest, roll how much longer than wide it is, twist a number for its outline.

const uint SALT_GRAVEL = 73u;
const uint SALT_STONE = 79u;

const float GRAVEL_HIDE = 0.5;
const vec3 GRAVEL_AVERAGE = vec3(0.36, 0.26, 0.14);
const float STONES_HIDE = 0.7;
const vec3 STONES_AVERAGE = vec3(0.48, 0.43, 0.32);

// How many lie at a spot, as a share of as many as there is room for: they lie in drifts too.
float gravelAt(vec2 xz, Cover cover)
{
    float drift = textureLod(noiseMap, xz / 1.7 + 0.19, 0.0).g;
    return cover.litter.gravel * mix(0.3, 1.5, smoothstep(0.3, 0.7, drift));
}

float stonesAt(vec2 xz, Cover cover)
{
    float drift = textureLod(noiseMap, xz / 3.3 + 0.53, 0.0).r;
    return cover.litter.stones * mix(0.2, 1.6, smoothstep(0.35, 0.65, drift));
}

Blade stoneLump(ivec2 cell, uint slot, float share, float fullSlots, float cellSize, Cover cover, GroundPlane plane, bool small)
{
    Blade blade = noBlade();
    if ((small ? cover.litter.gravel : cover.litter.stones) <= 0.0)
    {
        return blade;
    }

    uint state = pcgHash(cellSeed(cell, small ? SALT_GRAVEL : SALT_STONE) ^ (slot * 2654435761u));
    vec2 centre = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
    float amount = small ? gravelAt(centre, cover) : stonesAt(centre, cover);
    blade.present = saturate(fullSlots * amount * share - float(slot));
    if (blade.present <= 0.0)
    {
        return blade;
    }

    float size = pow(nextRandom(state), 1.8);
    float radius = small ? mix(0.002, 0.007, size) : mix(0.010, 0.032, size);
    blade.width = radius;
    blade.facing = unitVector(TAU * nextRandom(state));
    blade.roll = mix(0.0, 0.6, nextRandom(state));
    blade.twist = nextRandom(state);
    blade.root = onGround(plane, centre);
    blade.ground = blade.root.y;
    blade.tip = blade.root + UP * radius * mix(0.55, 1.1, nextRandom(state));
    blade.bend = blade.root;
    blade.canopy = max(2.0 * radius, 0.004);

    float pick = nextRandom(state);
    vec3 colour = small
        ? (pick < 0.7 ? mix(GRAVEL_OCHRE, GRAVEL_OCHRE * vec3(1.15, 1.1, 0.9), nextRandom(state)) : mix(GRAVEL_GREY, STONE_QUARTZ, nextRandom(state) * 0.6))
        : (pick < 0.5 ? mix(STONE_QUARTZ, STONE_YELLOW, nextRandom(state) * 0.5) : pick < 0.85 ? mix(STONE_YELLOW, STONE_QUARTZ, nextRandom(state) * 0.4) : mix(STONE_RUST, STONE_YELLOW, nextRandom(state) * 0.5));
    blade.baseColour = colour * mix(0.6, 1.05, nextRandom(state));
    blade.tipColour = blade.baseColour * mix(0.95, 1.1, nextRandom(state));   // tops a little paler, bleached
    blade.tipStart = 0.75;
    blade.gloss = 0.1;
    blade.glow = 0.0;
    blade.present = 1.0;   // (a stone is not drawn thinner where there are fewer: it is there or not)
    return blade;
}

#endif
