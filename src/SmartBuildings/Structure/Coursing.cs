namespace SmartBuildings.Structure;

/// <summary>The pattern the units of a wall are laid in, course upon course.</summary>
public enum Bond
{
    /// <summary>Every unit lengthways, each course half a unit along from the one below. What a wall one unit thick is built in.</summary>
    Stretcher,

    /// <summary>Every unit lengthways and straight above the one below: joints in unbroken lines both ways.</summary>
    Stack,

    /// <summary>Courses of units laid lengthways and courses laid end-on, turn about.</summary>
    English,

    /// <summary>Lengthways and end-on units turn about within every course, each end-on one centred on a lengthways one below.</summary>
    Flemish,

    /// <summary>Every unit end-on, each course half a unit's width along from the one below. For walls a whole unit thick, and for curves.</summary>
    Header,

    /// <summary>Three courses of units lengthways, half-lapped, then one course end-on: English bond with fewer of the costly end-on courses.</summary>
    EnglishGarden,

    /// <summary>Three lengthways units to each end-on one in every course (Sussex bond): Flemish bond with fewer end-on units.</summary>
    FlemishGarden,

    /// <summary>Two lengthways units to each end-on one in every course, the end-on one over the joint between the two below.</summary>
    Monk,
}

/// <summary>
/// How the units of a wall - bricks, blocks - are sized and laid: what a bricklayer sets out by.
/// Everything built of whole units has lengths and heights that follow from these, and the
/// methods here give them, so that walls, corners and openings come out without cut units.
/// </summary>
/// <param name="UnitLength">Length of a unit (m).</param>
/// <param name="UnitHeight">Height of a unit as it lies in the wall (m).</param>
/// <param name="UnitWidth">Width of a unit, front to back (m): the thickness of a wall one unit thick, and what shows of a unit laid end-on.</param>
/// <param name="Joint">Width of the mortar joint between one unit and the next (m).</param>
/// <param name="Bond">The pattern the units are laid in.</param>
public readonly record struct Coursing(float UnitLength, float UnitHeight, float UnitWidth, float Joint, Bond Bond = Bond.Stretcher)
{
    /// <summary>From the start of one unit to the start of the next along a course (m).</summary>
    public float Module => UnitLength + Joint;

    /// <summary>Half a module: the step everything is set out in. Half a brick and its joint.</summary>
    public float Step => Module * 0.5f;

    /// <summary>From the bottom of one course to the bottom of the next (m).</summary>
    public float CourseHeight => UnitHeight + Joint;

    /// <summary>The whole number of steps nearest to a length (at least one).</summary>
    public int StepsIn(float metres) => Math.Max(1, (int)MathF.Round(metres / Step));

    /// <summary>The whole number of courses nearest to a height (at least one).</summary>
    public int CoursesIn(float metres) => Math.Max(1, (int)MathF.Round(metres / CourseHeight));

    /// <summary>Length of a piece of wall that many steps long with a unit's end at both of its own ends (m): a free-standing wall, a pier, the outside of a house from corner to corner.</summary>
    public float Run(int steps) => steps * Step - Joint;

    /// <summary>Width of a gap that many steps wide with a unit's end on either side of it (m): an opening, or the space between two piers.</summary>
    public float Gap(int steps) => steps * Step + Joint;

    /// <summary>Height of the top of that many courses (m): where a wall stops, or a sill lies.</summary>
    public float Top(int courses) => courses * CourseHeight - Joint;

    /// <summary>Height at which the course after that many begins (m): the underside of the units over an opening.</summary>
    public float Bed(int courses) => courses * CourseHeight;

    /// <summary>
    /// How far (m) the units of a course of plain lengthways units are moved along from those of
    /// course 0: in stretcher bond, half a unit in every other course. (What the other bonds do
    /// with each course is in <c>Shaders/include/coursing.glsl</c>, the only place that needs it.)
    /// </summary>
    public float ShiftOf(int course) => Bond == Bond.Stretcher && (course & 1) != 0 ? Step : 0f;

    /// <summary>
    /// Going round a corner in stretcher bond, a course that ended with a whole unit shows that
    /// unit's end on the next face, and a course that ended with an end goes on with a whole one.
    /// Which courses begin with a whole unit therefore swaps from one face to the next when the
    /// face is an even number of steps long. This is that swap: 1 or 0 courses.
    /// </summary>
    internal static int CourseSwap(int steps) => (steps & 1) == 0 ? 1 : 0;
}
