#ifndef SMARTBUILDINGS_TILE_SHAPE_GLSL
#define SMARTBUILDINGS_TILE_SHAPE_GLSL

// The shape of one roof tile, and of one capping tile: what tile.vert makes a mesh of and
// tile.frag lights. A piece is written down as a face is (faces.glsl):
//   origin   its lower left corner as seen from outside, on the surface it lies on
//   along    across it (a unit vector), w = how far it reaches that way (m)
//   up       along it - up the slope, for a tile - w = how far (m)
//   pattern  xy = where its corner lies on the roof (m: along the eaves, up the slope), z = for a
//            capping tile, how steeply the roof falls away to either side of it
//   unit     what of it is kept, if it is cut: where x * unit.x + y * unit.y + unit.z >= 0
//   bond     which shape: SHAPE_TILE or SHAPE_CAPPING
// It stands out of its surface along cross(along, up).
//
// The tile is a concrete tile of the rolled kind: a flat pan with a broad roll beside it. Only
// what shows of it is made - its cover by its gauge - the rest lies under its neighbours. It
// lies tilted: its lower edge, the butt, rests on the course below, a tile's thickness up.

const uint SHAPE_TILE = 0u;
const uint SHAPE_CAPPING = 1u;
const uint SHAPE_SKIRTING = 2u;   // a skirting: a moulding along the foot of a wall, flat with its top edge rounded over
const uint SHAPE_CORNICE = 3u;    // a cornice: a moulding along the top of a wall, hollowed out between the wall and the ceiling

// A moulding is one outline drawn out along its length. For one, the piece's entry says:
//   origin   where the run begins, on the wall: at the floor for a skirting, at the ceiling for a cornice
//   along    the way its outline is measured along the wall - up from the floor, down from the ceiling -
//            w = how far the moulding reaches that way (m)
//   up       the way it runs, w = how long (m)
//   pattern  z = how far it stands out from the wall (m)
//   unit     rgb = its paint's colour, w = the paint's sheen

const int PIECE_ACROSS = 24;   // strips across a piece ...
const int PIECE_ROWS = 4;      // ... and along it: its butt, the rounding of its nose, and two more (Rendering: BuildingRenderer.PieceCorners)

const float PAN_SHARE = 0.23;      // how much of a tile's width is its pan; the rest is the roll
const float ROLL_HEIGHT = 0.046;   // how high the roll stands above the pan (m)
const float LAP_EDGE = 0.011;      // the roll's far edge lies on the next tile's pan, this thick (m)
const float PAN_LIP = 0.006;       // the pan's own edge turns up this much, under that
const float TILE_BUTT = 0.026;     // thickness of a tile's lower edge, nose and all (m)
const float TILE_NOSE = 0.007;     // how much of that edge is rounded over (m)

const float CAP_STANDS = 0.105;    // how high a capping tile's top is above the line the two slopes meet in (m)
const float CAP_FLAT = 0.034;      // its top is flat for this far either side of its middle (m) ...
const float CAP_SIDES = 0.78;      // ... and its sides fall away from there this steeply: an angular capping, not a round one
const float CAP_THICK = 0.020;     // its thickness, which shows at its lower end
const float CAP_BEDDED = 0.040;    // how far below its edges the mortar it is bedded in goes down to the tiles (m)
const float CAP_LAPS = 0.020;      // how much higher its lower end lies than its upper, on the tile before it

// Height of a tile across its width (m): across = 0 at the pan's edge to 1 at the roll's.
float tileProfile(float across)
{
    if (across < PAN_SHARE)
    {
        return PAN_LIP * (1.0 - smoothstep(0.0, 0.25, across / PAN_SHARE));
    }

    float onRoll = (across - PAN_SHARE) / (1.0 - PAN_SHARE);
    float arch = pow(max(sin(3.14159265 * onRoll), 0.0), 0.72);
    return max(ROLL_HEIGHT * arch, LAP_EDGE * smoothstep(0.55, 1.0, onRoll));
}

// Height of the tiled roof above the surface the tiles lie on, at a point of it (m): x along the
// eaves, y up the slope, in metres. size = a tile's cover and gauge.
float tilesHeight(vec2 p, vec2 size)
{
    vec2 on = fract(p / size);
    return tileProfile(on.x) + TILE_BUTT * (1.0 - on.y);
}

// A point of a skirting's outline: across = 0 at the floor to 1 where its rounded top meets the
// wall. x = how far up the wall, y = how far out from it (m). reach = its height, stands = its thickness.
vec2 skirtingOutline(float across, float reach, float stands)
{
    const float FLAT = 0.3;   // this much of the way round is its flat face; the rest goes round the top edge
    if (across < FLAT)
    {
        return vec2((reach - stands) * across / FLAT, stands);
    }

    float round = 1.5707963 * (across - FLAT) / (1.0 - FLAT);
    return vec2(reach - stands + stands * sin(round), stands * cos(round));
}

// The way a skirting's surface looks at that point, in the same two directions.
vec2 skirtingLooks(float across)
{
    const float FLAT = 0.3;
    float round = 1.5707963 * max(across - FLAT, 0.0) / (1.0 - FLAT);
    return vec2(sin(round), cos(round));
}

// A cornice is a cove: a shallow hollow from the ceiling to the wall. Its outline is an arc of a
// circle whose middle lies out in the room; this is how much bigger than the cove that circle is.
const float COVE_SHALLOW = 1.45;

// Where the arc is at 'across' (0 at the ceiling, 1 at the wall): the angle round the circle, and the circle's radius and middle.
void coveArc(float across, float reach, out float angle, out float radius, out vec2 middle)
{
    float aside = COVE_SHALLOW * reach;   // the middle is this far from the wall and from the ceiling
    radius = sqrt(aside * aside + (aside - reach) * (aside - reach));
    angle = asin(clamp(0.7071068 * reach / radius, 0.0, 1.0)) * (2.0 * across - 1.0);
    middle = vec2(aside);
}

// A point of a cornice's outline: x = how far down the wall from the ceiling, y = how far out from the wall (m).
vec2 corniceOutline(float across, float reach)
{
    float angle, radius;
    vec2 middle;
    coveArc(across, reach, angle, radius, middle);
    return middle + radius * (cos(angle) * vec2(-0.7071068) + sin(angle) * vec2(0.7071068, -0.7071068));
}

// The way a cornice's surface looks at that point, in the same two directions: towards the middle of its arc.
vec2 corniceLooks(float across, float reach)
{
    float angle, radius;
    vec2 middle;
    coveArc(across, reach, angle, radius, middle);
    return -(cos(angle) * vec2(-0.7071068) + sin(angle) * vec2(0.7071068, -0.7071068));
}

// Height of a capping tile above the line the slopes meet in, so far to one side of it (m):
// a flat top, and a flat side falling away from each edge of it.
float cappingProfile(float aside)
{
    return CAP_STANDS - CAP_SIDES * max(abs(aside) - CAP_FLAT, 0.0);
}

#endif
