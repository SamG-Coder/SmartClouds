using System.Globalization;
using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Slabs;
using SmartBuildings.Structure;

namespace SmartBuildings.Build;

/// <summary>One square of the grid buildings are put together on: x counts east, z south.</summary>
public readonly record struct Cell(int X, int Z);

/// <summary>The four sides of a cell.</summary>
public enum CellSide
{
    South,
    East,
    North,
    West,
}

/// <summary>What a piece of wall has in it.</summary>
public enum WallOpening
{
    None,
    Door,
    Window,
}

/// <summary>A floor in one cell.</summary>
/// <param name="Height">How far its top stands above the ground (m).</param>
/// <param name="Path">True for a path - grooved slabs level with the ground - false for the slab of a house.</param>
public readonly record struct FloorPiece(float Height, bool Path);

/// <summary>A piece of wall along one side of a cell, inside the cell.</summary>
/// <param name="Brick">Which kind of brick: its number in <see cref="Brickwork.Kinds"/>.</param>
/// <param name="Height">Height of the wall (m).</param>
public readonly record struct WallPiece(int Brick, float Height, WallOpening Opening);

/// <summary>A pier at the north-west corner of a cell.</summary>
public readonly record struct PierPiece(int Brick, float Height);

/// <summary>
/// What is being built by hand: floors, pieces of wall and piers on a grid of cells
/// <see cref="CellSize"/> square, put down and taken up one at a time. A plan is only that list.
/// <see cref="ToBuilding"/> turns it into a real building: floors that touch become one pour,
/// pieces of wall in a line become one wall with its openings, walls that meet are joined at the
/// corner, and the bond runs through all of it - because a cell is a whole number of bricks, and
/// every wall's bricks are counted from the same grid.
/// </summary>
public sealed class GridPlan
{
    /// <summary>Side of a cell (m): five bricks and their joints.</summary>
    public const float CellSize = 1.2f;

    private readonly Dictionary<Cell, FloorPiece> _floors = [];
    private readonly Dictionary<(Cell Cell, CellSide Side), WallPiece> _walls = [];
    private readonly Dictionary<Cell, PierPiece> _piers = [];

    /// <summary>Goes up every time the plan changes.</summary>
    public int Version { get; private set; }

    public int Count => _floors.Count + _walls.Count + _piers.Count;

    public IReadOnlyDictionary<Cell, FloorPiece> Floors => _floors;

    public IReadOnlyDictionary<(Cell Cell, CellSide Side), WallPiece> Walls => _walls;

    public IReadOnlyDictionary<Cell, PierPiece> Piers => _piers;

    public void Set(Cell cell, FloorPiece floor) => Change(_floors, cell, floor);

    public void Set(Cell cell, CellSide side, WallPiece wall) => Change(_walls, (cell, side), wall);

    public void Set(Cell cell, PierPiece pier) => Change(_piers, cell, pier);

    public bool RemoveFloor(Cell cell) => Changed(_floors.Remove(cell));

    public bool RemoveWall(Cell cell, CellSide side) => Changed(_walls.Remove((cell, side)));

    public bool RemovePier(Cell cell) => Changed(_piers.Remove(cell));

    public void Clear()
    {
        if (Count > 0)
        {
            _floors.Clear();
            _walls.Clear();
            _piers.Clear();
            Version++;
        }
    }

    /// <summary>Height of the floor a wall on a cell stands on (m): 0 where there is none, or only a path.</summary>
    public float StandingHeight(Cell cell) => _floors.TryGetValue(cell, out FloorPiece floor) && !floor.Path ? floor.Height : 0f;

    // ---- The geometry of a cell ----

    /// <summary>Which way a wall on a side runs, walking round the cell with it on the left: in cells, x east and z south.</summary>
    public static (int X, int Z) Heading(CellSide side) => side switch
    {
        CellSide.South => (1, 0),
        CellSide.East => (0, -1),
        CellSide.North => (-1, 0),
        _ => (0, 1),
    };

    /// <summary>Which way a side faces, out of its cell.</summary>
    public static (int X, int Z) Outward(CellSide side) => side switch
    {
        CellSide.South => (0, 1),
        CellSide.East => (1, 0),
        CellSide.North => (0, -1),
        _ => (-1, 0),
    };

    /// <summary>Where a side begins on the ground (m), walking round the cell with it on the left.</summary>
    public static Vector2 SideStart(Cell cell, CellSide side) => CellSize * side switch
    {
        CellSide.South => new Vector2(cell.X, cell.Z + 1),
        CellSide.East => new Vector2(cell.X + 1, cell.Z + 1),
        CellSide.North => new Vector2(cell.X + 1, cell.Z),
        _ => new Vector2(cell.X, cell.Z),
    };

    private static CellSide Next(CellSide side) => (CellSide)(((int)side + 1) & 3);

    private static CellSide Previous(CellSide side) => (CellSide)(((int)side + 3) & 3);

    // ---- From the plan to a building ----

    /// <summary>The plan as a building. Null if nothing has been built.</summary>
    /// <param name="alsoPaved">
    /// Says of a cell whether it is paved by someone else - a footpath of the street's, say. A path
    /// built up to such a cell meets it as it would meet more path: with a groove, not with an edge.
    /// </param>
    public Building? ToBuilding(string name = "Built by hand", Func<Cell, bool>? alsoPaved = null)
    {
        if (Count == 0)
        {
            return null;
        }

        var parts = new List<Part>();

        // Every row of floors that touch is one slab; all slabs of a height are one pour. (A row
        // of path goes on only as far as the same lies beyond both its sides: see RowGoesOn.)
        foreach ((Cell cell, FloorPiece floor) in _floors)
        {
            if (RowGoesOn(cell with { X = cell.X - 1 }, floor, alsoPaved))
            {
                continue;   // not the first of its row
            }

            int cells = 1;
            while (RowGoesOn(cell with { X = cell.X + cells - 1 }, floor, alsoPaved))
            {
                cells++;
            }

            // What lies beyond each edge of the row: its front is its south side, its left its west end.
            Cell last = cell with { X = cell.X + cells - 1 };
            SlabEdges ground = SlabEdges.None, joined = SlabEdges.None;
            if (floor.Path)
            {
                ReadOnlySpan<(SlabEdges Edge, Beyond What)> edges =
                [
                    (SlabEdges.Left, BeyondFloor(cell, -1, 0, floor, alsoPaved)),
                    (SlabEdges.Right, BeyondFloor(last, 1, 0, floor, alsoPaved)),
                    (SlabEdges.Front, BeyondFloor(cell, 0, 1, floor, alsoPaved)),
                    (SlabEdges.Back, BeyondFloor(cell, 0, -1, floor, alsoPaved)),
                ];
                foreach ((SlabEdges edge, Beyond what) in edges)
                {
                    ground |= what == Beyond.Ground ? edge : SlabEdges.None;
                    joined |= what == Beyond.More ? edge : SlabEdges.None;
                }
            }

            parts.Add(FloorPart(cell, cells, floor, ground, joined));
        }

        // Every line of wall pieces that follow one another is one wall, joined at its ends to the walls it meets.
        foreach (((Cell cell, CellSide side), WallPiece piece) in _walls)
        {
            (int hx, int hz) = Heading(side);
            float standing = StandingHeight(cell);
            if (Continues(new Cell(cell.X - hx, cell.Z - hz), side, piece, standing))
            {
                continue;   // not the first of its line
            }

            int pieces = 1;
            while (Continues(new Cell(cell.X + hx * pieces, cell.Z + hz * pieces), side, piece, standing))
            {
                pieces++;
            }

            Cell last = new(cell.X + hx * (pieces - 1), cell.Z + hz * (pieces - 1));
            parts.Add(WallPart(
                cell, side, pieces, piece, standing, JoinAtStart(cell, side), JoinAtEnd(last, side),
                i => _walls[(new Cell(cell.X + hx * i, cell.Z + hz * i), side)].Opening));
        }

        foreach ((Cell cell, PierPiece pier) in _piers)
        {
            parts.Add(PierPart(cell, pier));
        }

        return new Building(name, parts);
    }

    /// <summary>What one floor would be, by itself: for showing it before it is put down.</summary>
    public Part Preview(Cell cell, FloorPiece floor) =>
        FloorPart(cell, 1, floor, floor.Path ? SlabEdges.All : SlabEdges.None, SlabEdges.None);

    /// <summary>What one piece of wall would be, by itself, standing where it would stand.</summary>
    public Part Preview(Cell cell, CellSide side, WallPiece wall) =>
        WallPart(cell, side, 1, wall, StandingHeight(cell), WallEnd.Free, WallEnd.Free, _ => wall.Opening);

    /// <summary>What one pier would be.</summary>
    public Part Preview(Cell cell, PierPiece pier) => PierPart(cell, pier);

    /// <summary>
    /// The concrete of a path: slabs the size of a cell, their grooves on the lines of the grid,
    /// so that every piece of path that is put down is one slab of it.
    /// </summary>
    private static readonly Concrete PathConcrete = new(CellSize, CellSize);

    /// <summary>What lies beyond one side of a floor.</summary>
    private enum Beyond
    {
        /// <summary>Nothing built: the ground.</summary>
        Ground,

        /// <summary>More of the same floor, or paving of someone else's.</summary>
        More,

        /// <summary>A floor of another kind, or at another height.</summary>
        Other,
    }

    private Beyond BeyondFloor(Cell cell, int east, int south, FloorPiece floor, Func<Cell, bool>? alsoPaved)
    {
        Cell beyond = new(cell.X + east, cell.Z + south);
        if (_floors.TryGetValue(beyond, out FloorPiece there))
        {
            return there == floor ? Beyond.More : Beyond.Other;
        }

        return alsoPaved?.Invoke(beyond) == true ? Beyond.More : Beyond.Ground;
    }

    /// <summary>
    /// True if a cell's floor and the floor east of it are one slab: the same floor, and - for a
    /// path, whose edges show - with the same lying beyond both to the north and to the south, so
    /// that the slab's long edges are the same from end to end.
    /// </summary>
    private bool RowGoesOn(Cell cell, FloorPiece floor, Func<Cell, bool>? alsoPaved)
    {
        Cell east = cell with { X = cell.X + 1 };
        if (!_floors.TryGetValue(cell, out FloorPiece here) || here != floor
            || !_floors.TryGetValue(east, out FloorPiece next) || next != floor)
        {
            return false;
        }

        return !floor.Path
            || (BeyondFloor(cell, 0, -1, floor, alsoPaved) == BeyondFloor(east, 0, -1, floor, alsoPaved)
                && BeyondFloor(cell, 0, 1, floor, alsoPaved) == BeyondFloor(east, 0, 1, floor, alsoPaved));
    }

    /// <summary>A row of floors, so many cells east from one, as a slab.</summary>
    /// <param name="ground">The edges of the row the ground comes up to.</param>
    /// <param name="joined">The edges past which the same concrete goes on.</param>
    private static Slab FloorPart(Cell first, int cells, FloorPiece floor, SlabEdges ground, SlabEdges joined)
    {
        // A slab's corner is its front's left one, and its front faces south.
        Vector2 corner = new Vector2(first.X, first.Z + 1) * CellSize;
        return new Slab(corner, Vector2.UnitX, cells * CellSize, CellSize, floor.Height, floor.Path ? PathConcrete : Concrete.InOnePiece)
        {
            PatternStart = new Vector2(corner.X, -corner.Y),
            GroundAt = ground,
            JoinedAt = joined,
            Pour = 1 + (int)MathF.Round(floor.Height * 1000f) * 2 + (floor.Path ? 1 : 0),
        };
    }

    private static Pier PierPart(Cell cell, PierPiece pier)
    {
        Brickwork brick = Brickwork.Kinds[pier.Brick].Brickwork;
        float size = brick.Coursing.Run(3);
        Vector2 corner = new Vector2(cell.X, cell.Z) * CellSize + new Vector2(-0.5f * size, 0.5f * size);
        return new Pier(corner, Vector2.UnitX, size, size, pier.Height, brick);
    }

    /// <summary>A line of wall pieces along one side of their cells, as a wall.</summary>
    /// <param name="first">The cell of the first piece; the others follow the way the side runs.</param>
    /// <param name="standing">Height of what the wall stands on (m).</param>
    /// <param name="openingOf">What each piece has in it, by its number along the line.</param>
    private static Wall WallPart(
        Cell first, CellSide side, int pieces, WallPiece piece, float standing, WallEnd atStart, WallEnd atEnd,
        Func<int, WallOpening> openingOf)
    {
        Brickwork brick = Brickwork.Kinds[piece.Brick].Brickwork;
        Coursing coursing = brick.Coursing;
        float halfJoint = 0.5f * coursing.Joint;

        // The grid's lines are where the middles of the joints fall: the face of a wall stands
        // half a joint inside its line, and its ends half a joint short of the corners - or
        // half a joint past them, where the corner goes in.
        (int hx, int hz) = Heading(side);
        (int ox, int oz) = Outward(side);
        Vector2 heading = new(hx, hz);
        Vector2 inward = new(-ox, -oz);
        Vector2 lineStart = SideStart(first, side);
        Vector2 start = lineStart + inward * halfJoint + heading * (atStart == WallEnd.InnerCorner ? -halfJoint : halfJoint);
        Vector2 end = lineStart + heading * (pieces * CellSize) + inward * halfJoint
                    + heading * (atEnd == WallEnd.InnerCorner ? halfJoint : -halfJoint);

        var openings = new List<Opening>();
        float height = coursing.Top(coursing.CoursesIn(piece.Height));
        for (int i = 0; i < pieces; i++)
        {
            WallOpening opening = openingOf(i);
            float sill = opening == WallOpening.Window ? coursing.Top(coursing.CoursesIn(0.95f)) : 0f;
            float head = MathF.Min(coursing.Bed(coursing.CoursesIn(2.06f)), height);
            if (opening != WallOpening.None && head - sill > 0.2f)
            {
                // Eight steps wide in the middle of the piece, a step of wall either side.
                float from = i * CellSize + coursing.Step - halfJoint - Vector2.Dot(start - lineStart, heading);
                openings.Add(new Opening(from, coursing.Gap(8), sill, head - sill));
            }
        }

        return new Wall(start, end, height, brick)
        {
            Base = standing,
            AtStart = atStart,
            AtEnd = atEnd,
            Openings = openings,
            BondLead = BondLead(start, side, coursing),
        };
    }

    /// <summary>True if a cell has a piece of wall on a side that belongs to the same wall as another: the same bricks, as high, standing as high.</summary>
    private bool Continues(Cell cell, CellSide side, WallPiece like, float standing) =>
        _walls.TryGetValue((cell, side), out WallPiece piece)
        && piece.Brick == like.Brick && piece.Height == like.Height && StandingHeight(cell) == standing;

    /// <summary>How a wall ends at the far corner of a piece: against the wall round the corner of its own cell (a corner that sticks out), or the one round the other way (a corner that goes in).</summary>
    private WallEnd JoinAtEnd(Cell cell, CellSide side)
    {
        if (_walls.ContainsKey((cell, Next(side))))
        {
            return WallEnd.OuterCorner;
        }

        (int hx, int hz) = Heading(side);
        (int ox, int oz) = Outward(side);
        return _walls.ContainsKey((new Cell(cell.X + hx + ox, cell.Z + hz + oz), Previous(side))) ? WallEnd.InnerCorner : WallEnd.Free;
    }

    private WallEnd JoinAtStart(Cell cell, CellSide side)
    {
        if (_walls.ContainsKey((cell, Previous(side))))
        {
            return WallEnd.OuterCorner;
        }

        // The wall that would turn the other way into this one: the one this is the turn of.
        CellSide turning = Next(side);
        (int hx, int hz) = Heading(turning);
        (int ox, int oz) = Outward(turning);
        return _walls.ContainsKey((new Cell(cell.X - hx - ox, cell.Z - hz - oz), turning)) ? WallEnd.InnerCorner : WallEnd.Free;
    }

    /// <summary>
    /// Where a wall begins in the pattern of its bricks. Every wall counts its bricks from the
    /// grid, walls that run north-south half a brick off those that run east-west: that alone
    /// makes the courses of two walls that meet lap over one another, wherever they meet.
    /// </summary>
    private static float BondLead(Vector2 start, CellSide side, Coursing coursing)
    {
        float halfJoint = 0.5f * coursing.Joint;
        bool alongX = side is CellSide.South or CellSide.North;
        float along = alongX ? start.X : start.Y;
        float line = alongX ? start.Y : start.X;
        float steps = MathF.Round(line / coursing.Step) + (alongX ? 0f : 1f);
        float inPattern = along - halfJoint + coursing.Step * steps;

        // South and west sides run the way the pattern does; north and east sides run against it.
        return side is CellSide.South or CellSide.West ? inPattern : coursing.UnitLength - inPattern;
    }

    // ---- Keeping a plan ----

    /// <summary>The plan as text, a line to a piece.</summary>
    public string ToText()
    {
        var text = new System.Text.StringBuilder();
        CultureInfo plain = CultureInfo.InvariantCulture;
        foreach ((Cell cell, FloorPiece floor) in _floors.OrderBy(f => (f.Key.Z, f.Key.X)))
        {
            text.AppendLine(string.Create(plain, $"floor {cell.X} {cell.Z} {floor.Height} {(floor.Path ? "path" : "slab")}"));
        }

        foreach (((Cell cell, CellSide side), WallPiece wall) in _walls.OrderBy(w => (w.Key.Cell.Z, w.Key.Cell.X, w.Key.Side)))
        {
            text.AppendLine(string.Create(plain, $"wall {cell.X} {cell.Z} {side} {wall.Brick} {wall.Height} {wall.Opening}"));
        }

        foreach ((Cell cell, PierPiece pier) in _piers.OrderBy(p => (p.Key.Z, p.Key.X)))
        {
            text.AppendLine(string.Create(plain, $"pier {cell.X} {cell.Z} {pier.Brick} {pier.Height}"));
        }

        return text.ToString();
    }

    /// <summary>A plan from text written by <see cref="ToText"/>. Lines it cannot read are left out.</summary>
    public static GridPlan FromText(string text)
    {
        var plan = new GridPlan();
        CultureInfo plain = CultureInfo.InvariantCulture;
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            try
            {
                var cell = new Cell(int.Parse(words[1], plain), int.Parse(words[2], plain));
                switch (words[0])
                {
                    case "floor":
                        plan._floors[cell] = new FloorPiece(float.Parse(words[3], plain), words[4] == "path");
                        break;
                    case "wall":
                        int brick = Math.Clamp(int.Parse(words[4], plain), 0, Brickwork.Kinds.Count - 1);
                        plan._walls[(cell, Enum.Parse<CellSide>(words[3]))] =
                            new WallPiece(brick, float.Parse(words[5], plain), Enum.Parse<WallOpening>(words[6]));
                        break;
                    case "pier":
                        plan._piers[cell] = new PierPiece(
                            Math.Clamp(int.Parse(words[3], plain), 0, Brickwork.Kinds.Count - 1), float.Parse(words[4], plain));
                        break;
                }
            }
            catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException or ArgumentException or OverflowException)
            {
                // A line that is not a piece.
            }
        }

        return plan;
    }

    private void Change<TKey, TPiece>(Dictionary<TKey, TPiece> pieces, TKey key, TPiece piece)
        where TKey : notnull
        where TPiece : struct, IEquatable<TPiece>
    {
        if (!pieces.TryGetValue(key, out TPiece there) || !there.Equals(piece))
        {
            pieces[key] = piece;
            Version++;
        }
    }

    private bool Changed(bool removed)
    {
        if (removed)
        {
            Version++;
        }

        return removed;
    }
}
