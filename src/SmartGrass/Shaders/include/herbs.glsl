#ifndef SMARTGRASS_HERBS_GLSL
#define SMARTGRASS_HERBS_GLSL

// Plants other than grass (Cover.herbs): weeds, creepers. Included by plants.glsl.

// ---- Weeds ----

// Chance that a weed cell holds a rosette when the lawn has as many weeds as it can.
const float WEED_CHANCE = 0.30;

const float WEED_LEAF_LENGTH = 0.075;  // m
const float WEED_LEAF_WIDTH = 0.30;    // as a fraction of the leaf's length

// The side of a weed's cell (m): Rendering/GrassLayer.cs, Weeds - two cells to a 0.4 m tile.
const float WEED_CELL = 0.2;

// The weed a spot belongs to, if any: how much the spot is under its leaves, 0 to 1 - the same weeds
// the near ground grows (weedLeaf), found from the cells round the spot. For the ground far off.
float weedAt(vec2 xz, Cover cover, float vitality)
{
    float chance = cover.herbs.weeds * WEED_CHANCE * (0.4 + 0.6 * vitality);
    if (chance <= 0.0)
    {
        return 0.0;
    }

    float cellSize = WEED_CELL;
    ivec2 home = ivec2(floor(xz / cellSize));
    float under = 0.0;
    for (int dy = -1; dy <= 1; dy++)
    for (int dx = -1; dx <= 1; dx++)
    {
        uint state = cellSeed(home + ivec2(dx, dy), SALT_WEED);
        vec2 centre = (vec2(home + ivec2(dx, dy)) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
        float size = smoothstep(0.0, 0.04, chance - nextRandom(state)) * mix(0.6, 1.4, nextRandom(state));
        float reach = 0.85 * WEED_LEAF_LENGTH * size;
        // (A rosette's leaves reach out unevenly: its outline is broken, and its edge soft.)
        float ragged = 0.75 + 0.5 * textureLod(noiseMap, (xz - centre) / 0.11 + 0.3, 0.0).g;
        under = max(under, 1.0 - smoothstep(0.25 * reach, 1.1 * reach * ragged, distance(xz, centre)));
    }

    return under;
}

// How much of the ground the weeds take, on average, where they are too small to tell apart.
float weedShare(Cover cover, float vitality)
{
    float chance = cover.herbs.weeds * WEED_CHANCE * (0.4 + 0.6 * vitality);
    float reach = 0.85 * WEED_LEAF_LENGTH;
    return chance * PI * reach * reach / (WEED_CELL * WEED_CELL) * 0.8;
}

Blade weedLeaf(ivec2 cell, uint slot, float share, float widened, float fullSlots, float cellSize, Cover cover, GroundPlane plane)
{
    Blade blade = noBlade();
    uint state = cellSeed(cell, SALT_WEED);

    vec2 centre = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
    Lawn lawn = sampleLawn(centre, cover);

    // Weeds come up where the grass leaves them room, but not on dead ground.
    float chance = cover.herbs.weeds * WEED_CHANCE * (0.4 + 0.6 * lawn.vitality);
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

    blade.root = onGround(plane, centre + blade.facing * 0.004);
    blade.ground = blade.root.y;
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

// ---- Creepers ----
// Creeping groundcover, as in the ground photographs (01, 05, 11): a mat a few centimetres deep of
// small oval leaves on stems that run along the ground, here and there a round white flower head
// standing just above it. It grows in patches that spread and join, and where it grows it hides
// the ground.

const uint SALT_CREEPER = 71u;
const float CREEPER_LEAF_MIN = 0.010;   // m
const float CREEPER_LEAF_MAX = 0.022;
const float CREEPER_DEPTH = 0.035;      // m: how deep the mat is
const float CREEPER_FLOWERS = 0.10;     // share of the slots that hold a flower head where it is flowering well
const float CREEPER_PATCH_TILE = 3.1;   // m: the size at which the noise that makes its patches repeats

const float CREEPERS_HIDE = 0.85;
const vec3 CREEPERS_AVERAGE = vec3(0.085, 0.165, 0.050);

// How much of a spot the creepers have grown over, 0 to 1: they spread in patches, and the more of
// them the country has, the more of it the patches cover.
float creepersAt(vec2 xz, Cover cover)
{
    if (cover.herbs.creepers <= 0.0)
    {
        return 0.0;
    }

    float spreading = textureLod(noiseMap, xz / CREEPER_PATCH_TILE + 0.23, 0.0).r * 0.6
                    + textureLod(noiseMap, xz / (0.31 * CREEPER_PATCH_TILE) + 0.67, 0.0).g * 0.4;
    float above = 0.5 + 0.35 * (1.0 - 2.0 * cover.herbs.creepers);   // (the noise lies mostly between 0.15 and 0.85)
    return smoothstep(above - 0.06, above + 0.06, spreading);
}

Blade creeperLeaf(ivec2 cell, uint slot, float share, float widened, float fullSlots, float cellSize, Cover cover, GroundPlane plane)
{
    Blade blade = noBlade();
    if (cover.herbs.creepers <= 0.0)
    {
        return blade;
    }

    uint state = cellSeed(cell, SALT_CREEPER);
    vec2 centre = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
    float amount = creepersAt(centre, cover);
    blade.present = saturate(fullSlots * amount * share - float(slot));
    if (blade.present <= 0.0)
    {
        return blade;
    }

    state = pcgHash(state ^ (slot * 2654435761u));
    Lawn lawn = sampleLawn(centre, cover);
    bool flower = nextRandom(state) < CREEPER_FLOWERS * lawn.vitality;
    vec2 spot = centre + (vec2(nextRandom(state), nextRandom(state)) - 0.5) * cellSize * 1.4;
    blade.facing = unitVector(TAU * nextRandom(state));
    vec3 forward = level(blade.facing);
    float above = CREEPER_DEPTH * mix(0.25, 1.0, nextRandom(state)) * amount;

    if (flower)
    {
        // A round head on a short stalk just above the leaves, seen from above as a dot.
        float head = mix(0.006, 0.010, nextRandom(state));
        vec3 middle = onGround(plane, spot) + UP * (above + 0.012);
        blade.root = middle - forward * head * 0.5;
        blade.tip = middle + forward * head * 0.5;
        blade.bend = middle + UP * 0.002;
        blade.width = head * 0.95 * widened;
        blade.outline = 1.0;
        blade.baseColour = FLOWER_WHITE * mix(0.85, 1.05, nextRandom(state));
        blade.tipColour = blade.baseColour * vec3(1.0, 0.92, 1.05);
        blade.gloss = 0.1;
        blade.glow = 0.4;
    }
    else
    {
        // A small oval leaf, held out level or a little up from its stem.
        float leafLength = mix(CREEPER_LEAF_MIN, CREEPER_LEAF_MAX, nextRandom(state));
        vec3 base = onGround(plane, spot) + UP * above;
        float tilt = mix(0.0, 0.45, nextRandom(state)) * leafLength;
        blade.root = base;
        blade.tip = base + forward * leafLength + UP * tilt;
        blade.bend = base + forward * leafLength * 0.5 + UP * (tilt * 0.7 + 0.002);
        blade.width = leafLength * mix(0.45, 0.62, nextRandom(state)) * widened;
        blade.outline = 0.8;
        vec3 green = mix(CREEPER_DEEP, CREEPER_BRIGHT, nextRandom(state)) * mix(0.85, 1.15, nextRandom(state));
        blade.baseColour = mix(mix(STRAW_GOLD, STRAW_BROWN, 0.5), green, smoothstep(0.0, 0.35, lawn.vitality));
        blade.tipColour = blade.baseColour * 1.08;
        blade.gloss = 0.55;
        blade.glow = 0.45;
    }

    blade.ground = heightOn(plane, spot);
    blade.roll = (nextRandom(state) - 0.5) * 0.6;
    blade.twist = (nextRandom(state) - 0.5) * 0.4;
    blade.tipStart = 0.6;
    blade.canopy = max(CREEPER_DEPTH * amount, 0.005);
    return blade;
}

#endif
