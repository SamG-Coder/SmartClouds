using System.Numerics;

namespace SmartBuildings.Structure;

/// <summary>
/// Draws up a building the way it is set out on site: in whole units. Sizes are given in metres
/// and taken to the nearest step of the material's coursing (half a brick and its joint), heights
/// to the nearest course, so walls meet at corners, stop at openings and finish at the top
/// without a cut unit, and the bond carries on round every corner.
/// <para>
/// Plans are drawn on the ground in metres, x to the east and z to the south, usually around
/// (0, 0); <see cref="Building.Placed"/> then puts the building where it is wanted.
/// </para>
/// </summary>
public sealed class BuildingPlan
{
    private sealed class PlannedWall(Wall wall, List<Opening>? openings = null)
    {
        public Wall Wall { get; } = wall;

        public List<Opening> Openings { get; } = openings ?? [];

        /// <summary>The same wall with its foot that far above the ground.</summary>
        public PlannedWall Lifted(float height) => new(Wall with { Base = height }, Openings);
    }

    private readonly string _name;
    private readonly BuildingMaterial _material;
    private readonly Coursing _coursing;
    private readonly List<PlannedWall> _walls = [];
    private readonly List<Part> _others = [];
    private Vector2[] _outline = [];
    private int _pours;
    private int _firstSide;

    public BuildingPlan(string name, BuildingMaterial material)
    {
        _name = name;
        _material = material;
        _coursing = material.Coursing;
    }

    /// <summary>The height a wall asked to be this high comes out at (m): a whole number of courses.</summary>
    public float HeightOf(float height) => _coursing.Top(_coursing.CoursesIn(height));

    /// <summary>
    /// Walls all the way round an outline, joined at its corners. The corners are those of the
    /// outside of the building, listed anticlockwise as they appear on a map with north at the
    /// top - so that walking from one to the next the building is on the left - and every corner
    /// has to be a right angle. Side 0 runs from the first corner to the second, and so on;
    /// <see cref="Opening"/>, <see cref="Door"/> and <see cref="Window"/> then refer to these sides.
    /// </summary>
    public BuildingPlan Outline(float height, params ReadOnlySpan<Vector2> corners)
    {
        int count = corners.Length;
        if (count < 4)
        {
            throw new ArgumentException("An outline needs at least four corners.", nameof(corners));
        }

        float step = _coursing.Step;
        float halfJoint = _coursing.Joint * 0.5f;

        // The corners on the grid of steps (measured from the first), which is where the middles of
        // the joints fall; and the way each side runs.
        Span<Vector2> grid = stackalloc Vector2[count];
        for (int i = 0; i < count; i++)
        {
            Vector2 fromFirst = (corners[i] - corners[0]) / step;
            grid[i] = corners[0] + new Vector2(MathF.Round(fromFirst.X), MathF.Round(fromFirst.Y)) * step;
        }

        Span<Vector2> heading = stackalloc Vector2[count];
        for (int i = 0; i < count; i++)
        {
            Vector2 side = grid[(i + 1) % count] - grid[i];
            bool alongX = MathF.Abs(side.Y) < 1e-4f && MathF.Abs(side.X) > 1e-4f;
            bool alongZ = MathF.Abs(side.X) < 1e-4f && MathF.Abs(side.Y) > 1e-4f;
            if (!alongX && !alongZ)
            {
                throw new ArgumentException("Every side of an outline has to run due east-west or north-south on its plan, and have a length.", nameof(corners));
            }

            heading[i] = Vector2.Normalize(side);
        }

        // Which way the outline turns at each corner: towards the building (a corner that sticks
        // out) or away from it (one that goes in).
        Span<WallEnd> corner = stackalloc WallEnd[count];
        int turns = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 before = heading[(i + count - 1) % count];
            float turn = before.X * heading[i].Y - before.Y * heading[i].X;
            if (MathF.Abs(turn) < 0.5f)
            {
                throw new ArgumentException("Two sides of an outline that follow one another have to meet at a right angle.", nameof(corners));
            }

            corner[i] = turn < 0f ? WallEnd.OuterCorner : WallEnd.InnerCorner;
            turns += turn < 0f ? 1 : -1;
        }

        if (turns != 4)
        {
            throw new ArgumentException(
                "An outline has to be listed anticlockwise as it appears on a map with north at the top, and must not cross itself.", nameof(corners));
        }

        // The faces of the walls stand half a joint inside the grid, all the way round.
        Span<Vector2> actual = stackalloc Vector2[count];
        for (int i = 0; i < count; i++)
        {
            actual[i] = grid[i] + (Inward(heading[(i + count - 1) % count]) + Inward(heading[i])) * halfJoint;
        }

        _outline = actual.ToArray();
        _firstSide = _walls.Count;
        float wallHeight = HeightOf(height);
        int bondCourse = 0;
        for (int i = 0; i < count; i++)
        {
            int next = (i + 1) % count;
            _walls.Add(new PlannedWall(new Wall(actual[i], actual[next], wallHeight, _material)
            {
                AtStart = corner[i],
                AtEnd = corner[next],
                BondLead = corner[i] == WallEnd.InnerCorner ? -_coursing.Joint : 0f,
                BondCourse = bondCourse & 1,
            }));

            bondCourse += Coursing.CourseSwap(_coursing.StepsIn(Vector2.Distance(grid[i], grid[next])));
        }

        return this;
    }

    /// <summary>A wall standing on its own, from one point to (about) another; its front is the side with <paramref name="from"/> on the left. <see cref="Opening"/> with side 0 then refers to it.</summary>
    /// <param name="unitsThick">How many units thick: 1 for a wall the width of one unit, 2 for one a whole unit's length thick.</param>
    public BuildingPlan Wall(Vector2 from, Vector2 to, float height, int unitsThick = 1)
    {
        Vector2 run = to - from;
        float length = _coursing.Run(_coursing.StepsIn(run.Length()));
        _firstSide = _walls.Count;
        _walls.Add(new PlannedWall(new Wall(from, from + Vector2.Normalize(run) * length, HeightOf(height), _material)
        {
            Thickness = _coursing.Run(Math.Max(unitsThick, 1)),
        }));
        return this;
    }

    /// <summary>A square pier: <paramref name="corner"/> is its front's left corner seen from the front, and <paramref name="along"/> the way its front runs from there.</summary>
    /// <param name="steps">Its size in steps of the coursing: 3 makes a brick-and-a-half pier, 350 mm square.</param>
    public BuildingPlan Pier(Vector2 corner, Vector2 along, float height, int steps = 3)
    {
        float size = _coursing.Run(steps);
        _others.Add(new Pier(corner, along, size, size, HeightOf(height), _material));
        return this;
    }

    /// <summary>A slab on the ground - a path, a drive - of a material of its own. <paramref name="corner"/> is its front's left corner seen from the front, <paramref name="along"/> the way its front runs from there; the slab lies behind its front.</summary>
    /// <param name="height">How far its top stands above the ground (m).</param>
    public BuildingPlan Slab(Vector2 corner, Vector2 along, float length, float width, BuildingMaterial material, float height = 0.012f)
    {
        _others.Add(new Slab(corner, along, length, width, height, material));
        return this;
    }

    /// <summary>
    /// The slab the outline last added stands on: poured in one piece to the outside of the walls,
    /// which are lifted onto it, so that its edge shows under them all the way round and its top
    /// is the floor inside.
    /// </summary>
    /// <param name="height">How far the top of the slab stands above the ground (m).</param>
    public BuildingPlan Floor(BuildingMaterial material, float height = 0.15f)
    {
        if (_outline.Length == 0)
        {
            throw new InvalidOperationException("A floor needs an outline to lie under.");
        }

        for (int i = _firstSide; i < _walls.Count; i++)
        {
            _walls[i] = _walls[i].Lifted(height);
        }

        // A right-angled outline is so many rectangles: cut it into bands from north to south at
        // every corner, and each band into the stretches that lie inside the outline. They are
        // one pour all the same.
        Vector2[] corners = _outline;
        int count = corners.Length;
        int pour = ++_pours;
        float west = corners.Min(c => c.X);
        float south = corners.Max(c => c.Y);
        float[] cuts = [.. corners.Select(c => c.Y).Distinct().Order()];
        var crossings = new List<float>();
        for (int band = 0; band + 1 < cuts.Length; band++)
        {
            float middle = 0.5f * (cuts[band] + cuts[band + 1]);
            crossings.Clear();
            for (int i = 0; i < count; i++)
            {
                Vector2 from = corners[i];
                Vector2 to = corners[(i + 1) % count];
                if (MathF.Abs(from.X - to.X) < 1e-4f && (from.Y - middle) * (to.Y - middle) < 0f)
                {
                    crossings.Add(from.X);
                }
            }

            crossings.Sort();
            for (int i = 0; i + 1 < crossings.Count; i += 2)
            {
                Vector2 corner = new(crossings[i], cuts[band + 1]);
                _others.Add(new Slab(corner, Vector2.UnitX, crossings[i + 1] - crossings[i], cuts[band + 1] - cuts[band], height, material)
                {
                    PatternStart = new Vector2(corner.X - west, south - corner.Y),
                    GroundAt = SlabEdges.None,
                    Pour = pour,
                });
            }
        }

        return this;
    }

    /// <summary>
    /// A wall between piers, from one point to (about) another: a pier at each end and others
    /// between them, evenly spaced, the wall centred on them. Its front is the side with
    /// <paramref name="from"/> on the left.
    /// </summary>
    /// <param name="height">Height of the wall between the piers (m).</param>
    /// <param name="pierHeight">Height of the piers (m).</param>
    /// <param name="bay">Length of wall between one pier and the next, about (m).</param>
    /// <param name="pierSteps">Size of the piers in steps of the coursing.</param>
    public BuildingPlan Fence(Vector2 from, Vector2 to, float height, float pierHeight, float bay = 2.4f, int pierSteps = 3)
    {
        Vector2 run = to - from;
        Vector2 along = Vector2.Normalize(run);
        Vector2 back = Inward(along);
        float pier = _coursing.Run(pierSteps);
        int baySteps = _coursing.StepsIn(bay);
        float pitch = (baySteps + pierSteps) * _coursing.Step;   // from one pier's corner to the next's
        int bays = Math.Max(1, (int)MathF.Round((run.Length() - pier) / pitch));
        float wallHeight = HeightOf(height);
        float setBack = (pier - _coursing.UnitWidth) * 0.5f;

        for (int i = 0; i <= bays; i++)
        {
            Vector2 corner = from + along * (i * pitch);
            _others.Add(new Pier(corner, along, pier, pier, HeightOf(pierHeight), _material));
            if (i < bays)
            {
                Vector2 start = corner + along * pier + back * setBack;
                _walls.Add(new PlannedWall(new Wall(start, start + along * _coursing.Gap(baySteps), wallHeight, _material)
                {
                    AtStart = WallEnd.Abutting,
                    AtEnd = WallEnd.Abutting,
                    BondLead = -_coursing.Joint,
                }));
            }
        }

        return this;
    }

    /// <summary>An opening through one of the sides of the outline (or the wall) last added.</summary>
    /// <param name="side">Which side: 0 is the first.</param>
    /// <param name="at">Distance of the opening from the side's first corner (m), measured along the outside.</param>
    /// <param name="sill">Height of its bottom above the ground (m): 0 for a doorway.</param>
    /// <param name="height">Its height (m). An opening that would reach the top of the wall is left open at the top.</param>
    public BuildingPlan Opening(int side, float at, float width, float sill, float height)
    {
        if (side < 0 || _firstSide + side >= _walls.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(side), "There is no such side.");
        }

        PlannedWall planned = _walls[_firstSide + side];
        Wall wall = planned.Wall;

        // On the grid the opening runs from step to step; the units either side of it stop half a
        // joint short of those. The wall's own start is half a joint inside the grid where a unit
        // begins it, and half a joint outside where a joint does.
        float halfJoint = _coursing.Joint * 0.5f;
        float startInGrid = wall.AtStart is WallEnd.Free or WallEnd.OuterCorner ? halfJoint : -halfJoint;
        float start = MathF.Round(at / _coursing.Step) * _coursing.Step - halfJoint - startInGrid;
        float gap = _coursing.Gap(_coursing.StepsIn(width));

        float bottom = sill <= 0f ? 0f : _coursing.Top(_coursing.CoursesIn(sill));
        float top = MathF.Min(_coursing.Bed(_coursing.CoursesIn(sill + height)), wall.Height);
        planned.Openings.Add(new Opening(start, gap, bottom, top - bottom));
        return this;
    }

    /// <summary>A doorway through a side: an opening from the ground up.</summary>
    public BuildingPlan Door(int side, float at, float width = 0.84f, float height = 2.06f) => Opening(side, at, width, 0f, height);

    /// <summary>A window opening through a side.</summary>
    public BuildingPlan Window(int side, float at, float width = 1.2f, float sill = 0.95f, float height = 1.1f) =>
        Opening(side, at, width, sill, height);

    /// <summary>The building as drawn up so far.</summary>
    public Building Build()
    {
        var parts = new List<Part>(_walls.Count + _others.Count);
        foreach (PlannedWall planned in _walls)
        {
            parts.Add(planned.Wall with { Openings = [.. planned.Openings] });
        }

        parts.AddRange(_others);
        return new Building(_name, parts);
    }

    /// <summary>Unit vector to the left of a heading on the ground (x, z): into a building whose outline runs that way.</summary>
    private static Vector2 Inward(Vector2 heading) => new(heading.Y, -heading.X);
}
