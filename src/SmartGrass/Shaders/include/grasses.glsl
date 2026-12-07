#ifndef SMARTGRASS_GRASSES_GLSL
#define SMARTGRASS_GRASSES_GLSL

// The grass (Cover.grass): tufts, and tussocks made of them. Included by plants.glsl.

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
    float tussock;       // how much it is part of a tussock (below): 0 not at all, 1 wholly
    vec2 tussockCentre;  // the middle of that tussock (m)
    float tussockReach;  // how far from its middle that tussock's crown reaches (m)
};

// ---- Tussocks ----
// Clumps of grass a hand or two across standing out of the rest, as in a dry lawn and on bare sand
// (the photographs): the tufts within one are all part of it - fuller, with longer blades fanning
// out from its middle, and greener than the dead grass round them, for a tussock is deep-rooted.

// One tussock at most to a cell of this grid (m); the chance a cell has one is what covers the
// ground's 'tussocks' times this.
const float TUSSOCK_CELL = 0.55;
const float TUSSOCK_CHANCE = 0.9;

// How far its crown reaches from its middle (m), and how many times longer than the lawn's its blades grow.
const float TUSSOCK_REACH_MIN = 0.10;
const float TUSSOCK_REACH_MAX = 0.21;
const float TUSSOCK_LENGTH = 3.0;

// How much greener a tussock is than the grass round it: it counts the lawn as this much more alive.
const float TUSSOCK_GREENER = 0.3;

// How much of a tussock cell a tussock's crown takes, on average (its crown about 0.85 of its reach
// across: pi * (0.85 * 0.155)^2 / 0.55^2), and how much its flank adds to that seen from the side.
const float TUSSOCK_AREA = 0.18;
const float TUSSOCK_FLANK = 0.9;

// The tussock a spot belongs to, if any: x and y its middle, z how far its crown reaches, w how much the spot is part of it.
vec4 tussockAt(vec2 xz, Cover cover)
{
    vec4 found = vec4(0.0);
    if (cover.grass.tussocks <= 0.0)
    {
        return found;
    }

    ivec2 nearest = ivec2(floor(xz / TUSSOCK_CELL - 0.5));
    for (int dy = 0; dy <= 1; dy++)
    for (int dx = 0; dx <= 1; dx++)
    {
        uint state = cellSeed(nearest + ivec2(dx, dy), SALT_TUSSOCK);
        if (nextRandom(state) >= cover.grass.tussocks * TUSSOCK_CHANCE)
        {
            continue;
        }

        // Kept a crown's reach from the cell's edges, so that no tussock is cut off by the next cell.
        vec2 middle = (vec2(nearest + ivec2(dx, dy)) + 0.3 + 0.4 * vec2(nextRandom(state), nextRandom(state))) * TUSSOCK_CELL;
        float reach = mix(TUSSOCK_REACH_MIN, TUSSOCK_REACH_MAX, nextRandom(state));
        float part = 1.0 - smoothstep(0.7, 1.0, distance(xz, middle) / reach);
        if (part > found.w)
        {
            found = vec4(middle, reach, part);
        }
    }

    return found;
}

// ---- The tuft in a cell ----

// The tuft in one cell of the tuft grid (which may be no tuft at all).
// Also used by the ground shader, to darken the soil under each tuft.
Tuft tuftInCell(ivec2 cell, float cellSize, Cover cover)
{
    uint state = cellSeed(cell, SALT_TUFT);

    Tuft tuft;
    tuft.centre = (vec2(cell) + vec2(nextRandom(state), nextRandom(state))) * cellSize;
    Lawn lawn = sampleLawn(tuft.centre, cover);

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

    // Part of a tussock: there is a tuft in every cell of it, full, and it lives or dies with the tussock.
    vec4 tussock = tussockAt(tuft.centre, cover);
    tuft.tussock = tussock.w;
    tuft.tussockCentre = tussock.xy;
    tuft.tussockReach = max(tussock.z, 1e-3);
    if (tussock.w > 0.0)
    {
        uint own = cellSeed(ivec2(floor(tussock.xy * 97.0)), SALT_TUSSOCK + 1u);
        float luck = nextRandom(own);
        float alive = smoothstep(-0.06, 0.06, lawn.vitality + TUSSOCK_GREENER - luck);
        float fresh = saturate((lawn.vitality + TUSSOCK_GREENER) * 0.6 + 0.4 * (lawn.vitality + TUSSOCK_GREENER - luck) + 0.3);
        tuft.size = mix(tuft.size, mix(0.9, 1.25, nextRandom(state)), tussock.w);
        tuft.radius = mix(tuft.radius, 0.5 * cellSize, tussock.w);
        tuft.alive = mix(tuft.alive, alive, tussock.w);
        tuft.fresh = mix(tuft.fresh, fresh, tussock.w);
        tuft.comb *= 1.0 - tussock.w;
    }

    return tuft;
}

Blade tuftBlade(ivec2 cell, uint slot, float share, float widened, float fullSlots, float cellSize, Cover cover, GroundPlane plane)
{
    Blade blade = noBlade();
    Tuft tuft = tuftInCell(cell, cellSize, cover);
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
    float bladeLength = cover.grass.height * tuft.size * mix(0.45, 1.1, nextRandom(state)) * mix(1.0, 0.75, dead);
    float lean = mix(LEAN_CENTRE, LEAN_RIM, pow(rim, 0.7)) + dead * LEAN_DEAD + (nextRandom(state) - 0.5) * 0.4;

    // In a tussock the blades are longer, fan out from its middle and lean the more the further out they grow.
    if (tuft.tussock > 0.0)
    {
        vec2 fromMiddle = tuft.centre - tuft.tussockCentre;
        float out_ = saturate(length(fromMiddle) / tuft.tussockReach);
        vec2 away = length(fromMiddle) > 1e-4 ? normalize(fromMiddle) : outward;
        // (Not a neat star: as many blades cross the clump as fan out of it.)
        blade.facing = normalize(mix(blade.facing, normalize(away * mix(0.3, 1.0, out_) + ownWay * 0.9), tuft.tussock));
        bladeLength *= mix(1.0, TUSSOCK_LENGTH * mix(0.6, 1.15, nextRandom(state)) * mix(1.1, 0.8, out_), tuft.tussock);
        lean = mix(lean, mix(0.3, 0.9, out_) + dead * LEAN_DEAD + (nextRandom(state) - 0.5) * 0.5, tuft.tussock);
    }

    lean = clamp(lean, 0.08, 1.50);

    float reach = bladeLength * sin(lean);
    float rise = bladeLength * cos(lean);
    vec3 forward = level(blade.facing);
    vec3 sideways = level(perpendicular(blade.facing));

    // (A blade starts out steeper than it ends: it leaves the crown going up and bows over.)
    blade.root = onGround(plane, tuft.centre + outward * tuft.radius * rim);
    blade.ground = blade.root.y;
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
    blade.canopy = max(cover.grass.height * tuft.size * 0.5 * mix(1.0, TUSSOCK_LENGTH, tuft.tussock), 0.01);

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

#endif
