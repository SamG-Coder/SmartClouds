#ifndef SMARTBUILDINGS_COURSING_GLSL
#define SMARTBUILDINGS_COURSING_GLSL

#include "building_common.glsl"

// Which unit of a wall - which brick - a point belongs to. Units are not stored: a wall is
// divided into courses and each course into units by the rule of its bond, so a unit is known
// by two whole numbers and everything about it follows from those.
// Mirrors Structure/Coursing.cs (the enum Bond, and ShiftOf).

const uint BOND_STRETCHER = 0u;       // every unit lengthways, each course half a unit along from the one below
const uint BOND_STACK = 1u;           // every unit straight above the one below
const uint BOND_ENGLISH = 2u;         // courses of units lengthways and courses end-on, turn about
const uint BOND_FLEMISH = 3u;         // lengthways and end-on turn about within every course
const uint BOND_HEADER = 4u;          // every unit end-on
const uint BOND_ENGLISH_GARDEN = 5u;  // three courses lengthways, then one end-on
const uint BOND_FLEMISH_GARDEN = 6u;  // three lengthways to each end-on one in every course
const uint BOND_MONK = 7u;            // two lengthways to each end-on one in every course

// Which side of its units a face shows (the second byte of a face's 'bond'; Structure/Face.cs, Laying).
const uint LAYING_COURSES = 0u;    // their faces, course upon course: the side of a wall
const uint LAYING_BEDS = 1u;       // their beds, from above or below: the top of a wall, a sill
const uint LAYING_BLOCK_TOP = 2u;  // the top of a solid block: its top course from above

struct CoursedUnit
{
    ivec2 id;     // which unit: two whole numbers that no other unit of the face has
    vec2 size;    // of the side of the unit that shows (m): along the unit, and across it
    vec2 within;  // the point, measured from the unit's corner along it and across it (m). A unit owns half the joint
                  // on each side of it, so this runs from -joint/2 to size + joint/2.
    vec2 axis;    // which way the unit runs on the face: a unit vector in the pattern's coordinates
};

// p       the point in the pattern's coordinates (m): a unit of course 0 has its lower left corner at 0, 0
// unit    length and height of a unit laid lengthways (m)
// header  length of one laid end-on (m)
// joint   width of the joints (m)
CoursedUnit unitAt(vec2 p, vec2 unit, float header, float joint, uint bond)
{
    float halfJoint = 0.5 * joint;
    float courseHeight = unit.y + joint;
    int course = int(floor((p.y + halfJoint) / courseHeight));
    bool odd = (course & 1) != 0;

    CoursedUnit found;
    found.size = unit;
    found.within.y = p.y - float(course) * courseHeight;
    found.axis = vec2(1.0, 0.0);

    // What this course is made of. Either units of one kind, lengthways or end-on, moved along by
    // so much; or groups of so many lengthways units and one end-on one, every other course half
    // a group along - which puts each end-on unit over the middle of the lengthways ones below.
    int toEachHeader = 0;        // lengthways units in a group; 0 = the course is all of one kind
    float unitLength = unit.x;
    float shift = 0.0;
    switch (bond)
    {
        case BOND_STRETCHER:
            shift = odd ? 0.5 * (unit.x + joint) : 0.0;
            break;

        case BOND_HEADER:
            unitLength = header;
            shift = odd ? 0.5 * (header + joint) : 0.0;
            break;

        case BOND_ENGLISH:
            if (odd)
            {
                unitLength = header;
                shift = 0.5 * (header + joint);
            }
            break;

        case BOND_ENGLISH_GARDEN:
        {
            int inFour = ((course % 4) + 4) % 4;
            if (inFour == 3)
            {
                unitLength = header;
                shift = 0.5 * (header + joint);
            }
            else
            {
                shift = (inFour & 1) != 0 ? 0.5 * (unit.x + joint) : 0.0;
            }
            break;
        }

        case BOND_FLEMISH:
            toEachHeader = 1;
            break;

        case BOND_MONK:
            toEachHeader = 2;
            break;

        case BOND_FLEMISH_GARDEN:
            toEachHeader = 3;
            break;
    }

    float x = p.x + halfJoint;
    float stretcher = unit.x + joint;
    if (toEachHeader > 0)
    {
        float group = float(toEachHeader) * stretcher + header + joint;
        x += odd ? 0.5 * group : 0.0;
        float groups = floor(x / group);
        float inGroup = x - groups * group;
        int which = min(int(inGroup / stretcher), toEachHeader);   // the last of a group is the end-on one
        bool endOn = which == toEachHeader;
        found.id = ivec2((toEachHeader + 1) * int(groups) + which, course);
        found.size.x = endOn ? header : unit.x;
        found.within.x = inGroup - float(which) * stretcher - halfJoint;
        return found;
    }

    x += shift;
    float spacing = unitLength + joint;
    float number = floor(x / spacing);
    found.id = ivec2(int(number), course);
    found.size.x = unitLength;
    found.within.x = x - number * spacing - halfJoint;
    return found;
}

// The units of one course seen from above or below. Along the wall they are those of the
// wall's side, so every joint meets its joint there; across the wall they lie in rows one unit's
// width apart - except a unit laid end-on in a wall thick enough for it, which runs right through.
// p          x = along the wall in the pattern's coordinates, y = across the wall from its front (m)
// courseAt   height in the pattern of the middle of the course (m)
// thickness  of the wall (m)
CoursedUnit bedUnitAt(vec2 p, float courseAt, float thickness, vec2 unit, float header, float joint, uint bond)
{
    CoursedUnit found = unitAt(vec2(p.x, courseAt), unit, header, joint, bond);
    if (found.size.x < 0.75 * unit.x && thickness > 1.5 * header)
    {
        found.size.y = thickness;
        found.within.y = p.y;
        return found;
    }

    float spacing = header + joint;
    float row = floor((p.y + 0.5 * joint) / spacing);
    found.size.y = header;
    found.within.y = p.y - row * spacing;
    found.id.x += 7919 * (int(row) + 1);
    return found;
}

// The top course of a solid block - a pier - seen from above. Round the outside lies a row of
// units along each of the four sides, each row the very units that side shows in its top course;
// where two rows cross at a corner, the corner belongs to the unit that runs into it whole. What
// is left inside the rows is filled with units laid along the front.
// p           x = along the front of the block, y = from the front towards the back (m)
// block       size of the block, along the front and front to back (m)
// wholeFirst  which sides begin the course with a whole unit: bit 0 the front, then round with the block on the left
CoursedUnit blockTopUnitAt(vec2 p, vec2 block, vec2 unit, float header, float joint, uint wholeFirst)
{
    const vec2 RUNS[4] = vec2[4](vec2(1.0, 0.0), vec2(0.0, 1.0), vec2(-1.0, 0.0), vec2(0.0, -1.0));
    float spacing = unit.x + joint;
    float halfJoint = 0.5 * joint;
    float row = header + halfJoint;   // how far in from a side its row reaches, with half the joint behind it

    // How far along each side the point is, walking round with the block on the left, and how far in from it.
    vec4 along = vec4(p.x, p.y, block.x - p.x, block.y - p.y);
    vec4 inward = vec4(p.y, block.x - p.x, block.y - p.y, p.x);

    int side = -1;
    for (int k = 0; k < 4 && side < 0; k++)
    {
        int next = (k + 1) & 3;
        if (inward[k] < row && inward[next] < row)
        {
            side = ((wholeFirst >> uint(next)) & 1u) != 0u ? next : k;   // the corner where side k ends and the next begins
        }
    }

    for (int k = 0; k < 4 && side < 0; k++)
    {
        side = inward[k] < row ? k : -1;
    }

    CoursedUnit found;
    if (side >= 0)
    {
        float x = along[side] + (((wholeFirst >> uint(side)) & 1u) != 0u ? 0.0 : 0.5 * spacing) + halfJoint;
        float number = floor(x / spacing);
        found.id = ivec2(int(number) + 101 * (side + 1), 7907);
        found.size = vec2(unit.x, header);
        found.within = vec2(x - number * spacing - halfJoint, inward[side]);
        found.axis = RUNS[side];
        return found;
    }

    vec2 inside = p - (header + joint) + halfJoint;
    vec2 number = floor(inside / vec2(spacing, header + joint));
    found.id = ivec2(int(number.x), 7919 + int(number.y));
    found.size = vec2(unit.x, header);
    found.within = inside - number * vec2(spacing, header + joint) - halfJoint;
    found.axis = vec2(1.0, 0.0);
    return found;
}

// Length of joint between 0 and 'x' (m), where units 'unit' long lie end to end with joints
// 'joint' wide between them, a unit beginning at 0.
float jointUpTo(float x, float unit, float joint)
{
    float spacing = unit + joint;
    float whole = floor(x / spacing);
    return whole * joint + max(x - whole * spacing - unit, 0.0);
}

// Share of a stretch 'width' long, centred on 'x', that such joints take up: exact however long
// the stretch, so that from far away a wall shows as much mortar as it has, no more and no less.
float jointShare(float x, float unit, float joint, float width)
{
    float stretch = max(width, 1e-6);
    return saturate((jointUpTo(x + 0.5 * stretch, unit, joint) - jointUpTo(x - 0.5 * stretch, unit, joint)) / stretch);
}

#endif
