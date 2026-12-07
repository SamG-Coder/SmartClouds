using System.Globalization;
using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Slabs;
using SmartBuildings.Structure;

namespace SmartBuildings.Build;

/// <summary>One square of the grid buildings are put together on: x counts east, z south.</summary>
public readonly record struct Cell(int X, int Z);

/// <summary>
/// A square of <see cref="GridPlan.ChunkCells"/> by as many cells: the piece a plan is turned into
/// buildings by. What is built in one chunk is one building, made again only when something in
/// it - or joined to it - changes.
/// </summary>
public readonly record struct Chunk(int X, int Z);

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

/// <summary>
/// A piece of wall on the line along one side of a cell, from one corner of the grid to the next:
/// half its thickness in the cell, half in the cell beyond. It is the same piece whichever of the
/// two cells it is named by.
/// </summary>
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
/// every wall stands on a line of the same grid (<see cref="GridWalls"/>).
/// <para>
/// A plan of any size is turned into buildings a <see cref="Chunk"/> at a time
/// (<see cref="ToBuilding(Chunk)"/>), and says which chunks a change has touched
/// (<see cref="TakeChanged"/>): putting down a piece costs what its own corner of the plan costs,
/// however much has been built elsewhere.
/// </para>
/// </summary>
public sealed class GridPlan
{
    /// <summary>Side of a cell (m): five bricks and their joints.</summary>
    public const float CellSize = 1.2f;

    /// <summary>Cells along the side of a <see cref="Chunk"/>.</summary>
    public const int ChunkCells = 8;

    /// <summary>Where the random numbers of everything built from a plan begin: the same for every chunk of it, so that what crosses from one chunk into the next is of a piece.</summary>
    private const int PlanSeed = 7919;

    private readonly Dictionary<Cell, FloorPiece> _floors = [];
    private readonly Dictionary<(Cell Cell, CellSide Side), WallPiece> _walls = [];
    private readonly Dictionary<Cell, PierPiece> _piers = [];
    private readonly HashSet<Chunk> _changed = [];

    /// <summary>
    /// Says of a cell whether it is paved by someone else - a footpath of the street's, say. A path
    /// built up to such a cell meets it as it would meet more path: with a groove, not with an edge.
    /// Set it before anything is built.
    /// </summary>
    public Func<Cell, bool>? AlsoPaved { get; set; }

    /// <summary>The chunk a cell lies in.</summary>
    public static Chunk ChunkOf(Cell cell) => new(Math.DivRem(cell.X, ChunkCells, out int x) - (x < 0 ? 1 : 0), Math.DivRem(cell.Z, ChunkCells, out int z) - (z < 0 ? 1 : 0));

    /// <summary>
    /// The chunks in which something has changed since this was last asked - what is built there
    /// has to be made again (<see cref="ToBuilding(Chunk)"/>) - and forgets them.
    /// </summary>
    public Chunk[] TakeChanged()
    {
        Chunk[] changed = [.. _changed];
        _changed.Clear();
        return changed;
    }

    /// <summary>Goes up every time the plan changes.</summary>
    public int Version { get; private set; }

    public int Count => _floors.Count + _walls.Count + _piers.Count;

    public IReadOnlyDictionary<Cell, FloorPiece> Floors => _floors;

    /// <summary>The pieces of wall, each under the one name it is kept by (<see cref="Edge"/>).</summary>
    public IReadOnlyDictionary<(Cell Cell, CellSide Side), WallPiece> Walls => _walls;

    public IReadOnlyDictionary<Cell, PierPiece> Piers => _piers;

    public void Set(Cell cell, FloorPiece floor)
    {
        if (!_floors.TryGetValue(cell, out FloorPiece there) || there != floor)
        {
            TouchFloor(cell);
            _floors[cell] = floor;
            TouchFloor(cell);
            Version++;
        }
    }

    public void Set(Cell cell, CellSide side, WallPiece wall)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        if (!_walls.TryGetValue(edge, out WallPiece there) || there != wall)
        {
            TouchWall(edge.Cell, edge.Side);
            _walls[edge] = wall;
            TouchWall(edge.Cell, edge.Side);
            Version++;
        }
    }

    public void Set(Cell cell, PierPiece pier)
    {
        if (!_piers.TryGetValue(cell, out PierPiece there) || there != pier)
        {
            TouchCorner(cell.X, cell.Z);
            _piers[cell] = pier;
            TouchCorner(cell.X, cell.Z);
            Version++;
        }
    }

    public bool RemoveFloor(Cell cell)
    {
        if (!_floors.ContainsKey(cell))
        {
            return false;
        }

        TouchFloor(cell);
        _floors.Remove(cell);
        TouchFloor(cell);
        Version++;
        return true;
    }

    public bool RemoveWall(Cell cell, CellSide side)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        if (!_walls.ContainsKey(edge))
        {
            return false;
        }

        TouchWall(edge.Cell, edge.Side);
        _walls.Remove(edge);
        TouchWall(edge.Cell, edge.Side);
        Version++;
        return true;
    }

    /// <summary>The piece of wall on a side of a cell, if there is one.</summary>
    public bool TryGetWall(Cell cell, CellSide side, out WallPiece wall) => _walls.TryGetValue(Edge(cell, side), out wall);

    public bool RemovePier(Cell cell)
    {
        if (!_piers.ContainsKey(cell))
        {
            return false;
        }

        TouchCorner(cell.X, cell.Z);
        _piers.Remove(cell);
        TouchCorner(cell.X, cell.Z);
        Version++;
        return true;
    }

    // ---- What a change touches ----
    // Called before a change and again after it: between them the two say everything that was
    // one thing before, or is one thing now, with what is changing.

    /// <summary>A corner of the grid, as far as walls go: every wall that passes it, or is joined round corners to one that does; and the pier that may stand on it.</summary>
    private void TouchCorner(int i, int j)
    {
        _changed.Add(ChunkOf(new Cell(i, j)));
        GridWalls.MarkWallsAt(this, i, j, _changed);
    }

    private void TouchWall(Cell cell, CellSide side)
    {
        _changed.Add(ChunkOf(cell));
        Vector2 start = SideStart(cell, side) / CellSize;
        (int x, int z) = Heading(side);
        int i = (int)MathF.Round(start.X), j = (int)MathF.Round(start.Y);
        TouchCorner(i, j);
        TouchCorner(i + x, j + z);
    }

    /// <summary>A floor: the rows of floor on and beside it, which are cut where what lies beside them changes, and the walls round it, which stand on it.</summary>
    private void TouchFloor(Cell cell)
    {
        for (int z = cell.Z - 1; z <= cell.Z + 1; z++)
        {
            for (int x = cell.X - 1; x <= cell.X + 1; x++)
            {
                var near = new Cell(x, z);
                _changed.Add(ChunkOf(near));
                if (_floors.TryGetValue(near, out FloorPiece floor))
                {
                    _changed.Add(ChunkOf(RowStart(near, floor)));
                }
            }
        }

        for (int j = cell.Z; j <= cell.Z + 1; j++)
        {
            for (int i = cell.X; i <= cell.X + 1; i++)
            {
                GridWalls.MarkWallsAt(this, i, j, _changed);
            }
        }
    }

    /// <summary>The cell a row of floor begins at: the furthest west that is one slab with a given cell.</summary>
    private Cell RowStart(Cell cell, FloorPiece floor)
    {
        while (RowGoesOn(cell with { X = cell.X - 1 }, floor))
        {
            cell = cell with { X = cell.X - 1 };
        }

        return cell;
    }

    public void Clear()
    {
        if (Count > 0)
        {
            MarkAllChanged();
            _floors.Clear();
            _walls.Clear();
            _piers.Clear();
            Version++;
        }
    }

    /// <summary>Marks every chunk that has anything in it as changed.</summary>
    private void MarkAllChanged()
    {
        _changed.UnionWith(_floors.Keys.Select(ChunkOf));
        _changed.UnionWith(_walls.Keys.Select(wall => ChunkOf(wall.Cell)));
        _changed.UnionWith(_piers.Keys.Select(ChunkOf));
    }

    /// <summary>Height of the floor a wall on a cell stands on (m): 0 where there is none, or only a path.</summary>
    public float StandingHeight(Cell cell) => _floors.TryGetValue(cell, out FloorPiece floor) && !floor.Path ? floor.Height : 0f;

    /// <summary>
    /// The one name a piece of wall is kept by. A line between two cells is the south side of one
    /// and the north side of the other, or the east side of one and the west side of the other:
    /// it is kept as the south, or the east.
    /// </summary>
    public static (Cell Cell, CellSide Side) Edge(Cell cell, CellSide side) => side switch
    {
        CellSide.North => (cell with { Z = cell.Z - 1 }, CellSide.South),
        CellSide.West => (cell with { X = cell.X - 1 }, CellSide.East),
        _ => (cell, side),
    };

    /// <summary>Height a wall on a side of a cell stands at (m): on the floor of whichever of the two cells it lies between has the higher one.</summary>
    public float WallBase(Cell cell, CellSide side)
    {
        (int x, int z) = Outward(side);
        return MathF.Max(StandingHeight(cell), StandingHeight(new Cell(cell.X + x, cell.Z + z)));
    }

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

    // ---- From the plan to buildings ----

    /// <summary>The whole plan as one building. Null if nothing has been built.</summary>
    public Building? ToBuilding(string name = "Built by hand") =>
        Count == 0 ? null : BuildingOf(name, _floors.Keys, _walls.Keys, _piers.Keys);

    /// <summary>
    /// What is built in one chunk of the plan, as a building: every floor, wall and pier that
    /// begins there. (A row of floor begins at its western end and a wall at its western, or
    /// northern: each is whole in the chunk it begins in, however far it runs on.) Null if nothing
    /// begins there. The buildings of all a plan's chunks together are the plan, and fit: what is
    /// built from one chunk does not depend on which others have been made.
    /// </summary>
    public Building? ToBuilding(Chunk chunk, string name = "Built by hand")
    {
        var floors = new List<Cell>();
        var walls = new List<(Cell, CellSide)>();
        var piers = new List<Cell>();
        for (int z = chunk.Z * ChunkCells; z < (chunk.Z + 1) * ChunkCells; z++)
        {
            for (int x = chunk.X * ChunkCells; x < (chunk.X + 1) * ChunkCells; x++)
            {
                var cell = new Cell(x, z);
                if (_floors.ContainsKey(cell))
                {
                    floors.Add(cell);
                }

                if (_walls.ContainsKey((cell, CellSide.South)))
                {
                    walls.Add((cell, CellSide.South));
                }

                if (_walls.ContainsKey((cell, CellSide.East)))
                {
                    walls.Add((cell, CellSide.East));
                }

                if (_piers.ContainsKey(cell))
                {
                    piers.Add(cell);
                }
            }
        }

        return BuildingOf(name, floors, walls, piers);
    }

    /// <summary>The floors, walls and piers that begin with any of the given pieces, as a building; null if there are none.</summary>
    private Building? BuildingOf(string name, IEnumerable<Cell> floors, IEnumerable<(Cell Cell, CellSide Side)> walls, IEnumerable<Cell> piers)
    {
        var parts = new List<Part>();

        // Every row of floors that touch is one slab; all slabs of a height are one pour. (A row
        // goes on only as far as the same lies beyond both its sides: see RowGoesOn.)
        foreach (Cell cell in floors)
        {
            FloorPiece floor = _floors[cell];
            if (RowGoesOn(cell with { X = cell.X - 1 }, floor))
            {
                continue;   // not the first of its row
            }

            int cells = 1;
            while (RowGoesOn(cell with { X = cell.X + cells - 1 }, floor))
            {
                cells++;
            }

            // What lies beyond each edge of the row: its front is its south side, its left its west end.
            Cell last = cell with { X = cell.X + cells - 1 };
            SlabEdges ground = SlabEdges.None, joined = SlabEdges.None;
            ReadOnlySpan<(SlabEdges Edge, Beyond What)> edges =
            [
                (SlabEdges.Left, BeyondFloor(cell, -1, 0, floor)),
                (SlabEdges.Right, BeyondFloor(last, 1, 0, floor)),
                (SlabEdges.Front, BeyondFloor(cell, 0, 1, floor)),
                (SlabEdges.Back, BeyondFloor(cell, 0, -1, floor)),
            ];
            foreach ((SlabEdges edge, Beyond what) in edges)
            {
                ground |= what == Beyond.Ground ? edge : SlabEdges.None;
                joined |= what == Beyond.More ? edge : SlabEdges.None;
            }

            parts.Add(FloorPart(cell, cells, floor, ground, joined));
        }

        // Every line of wall pieces that follow one another is one wall, joined at its ends to the walls it meets.
        GridWalls.AddWalls(this, parts, walls);

        foreach (Cell cell in piers)
        {
            parts.Add(PierPart(cell, _piers[cell]));
        }

        return parts.Count == 0 ? null : new Building(name, parts) { Seed = PlanSeed };
    }

    /// <summary>What one floor would be, by itself: for showing it before it is put down.</summary>
    public Part Preview(Cell cell, FloorPiece floor) =>
        FloorPart(cell, 1, floor, floor.Path ? SlabEdges.All : SlabEdges.None, SlabEdges.None);

    /// <summary>What one piece of wall would be, by itself, standing where it would stand.</summary>
    public Part Preview(Cell cell, CellSide side, WallPiece wall) => GridWalls.Preview(this, cell, side, wall);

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

    private Beyond BeyondFloor(Cell cell, int east, int south, FloorPiece floor)
    {
        Cell beyond = new(cell.X + east, cell.Z + south);
        if (_floors.TryGetValue(beyond, out FloorPiece there))
        {
            return there == floor ? Beyond.More : Beyond.Other;
        }

        return AlsoPaved?.Invoke(beyond) == true ? Beyond.More : Beyond.Ground;
    }

    /// <summary>
    /// True if a cell's floor and the floor east of it are one slab: the same floor, with the same
    /// lying beyond both to the north and to the south, so that each of the slab's long edges is
    /// one thing from end to end.
    /// </summary>
    private bool RowGoesOn(Cell cell, FloorPiece floor)
    {
        Cell east = cell with { X = cell.X + 1 };
        if (!_floors.TryGetValue(cell, out FloorPiece here) || here != floor
            || !_floors.TryGetValue(east, out FloorPiece next) || next != floor)
        {
            return false;
        }

        return BeyondFloor(cell, 0, -1, floor) == BeyondFloor(east, 0, -1, floor)
            && BeyondFloor(cell, 0, 1, floor) == BeyondFloor(east, 0, 1, floor);
    }

    /// <summary>
    /// How far the slab of a house reaches past the lines of the grid wherever it ends (m): half
    /// the thickness of a wall, so that a wall standing on the line stands on the slab, its face
    /// level with the slab's edge.
    /// </summary>
    private static readonly float UnderWall = 0.5f * Brickwork.StandardBrick.UnitWidth;

    /// <summary>A row of floors, so many cells east from one, as a slab.</summary>
    /// <param name="ground">The edges of the row the ground comes up to.</param>
    /// <param name="joined">The edges past which the same concrete goes on.</param>
    private static Slab FloorPart(Cell first, int cells, FloorPiece floor, SlabEdges ground, SlabEdges joined)
    {
        // A slab's corner is its front's left one, and its front faces south.
        Vector2 corner = new Vector2(first.X, first.Z + 1) * CellSize;
        float length = cells * CellSize;
        float width = CellSize;
        if (floor.Path)
        {
            return new Slab(corner, Vector2.UnitX, length, width, floor.Height, PathConcrete)
            {
                PatternStart = new Vector2(corner.X, -corner.Y),
                GroundAt = ground,
                JoinedAt = joined,
                Pour = PourOf(floor),
            };
        }

        // The slab of a house: a little larger than its cells wherever it does not go on.
        float west = joined.HasFlag(SlabEdges.Left) ? 0f : UnderWall;
        float east = joined.HasFlag(SlabEdges.Right) ? 0f : UnderWall;
        float south = joined.HasFlag(SlabEdges.Front) ? 0f : UnderWall;
        float north = joined.HasFlag(SlabEdges.Back) ? 0f : UnderWall;
        corner += new Vector2(-west, south);
        return new Slab(corner, Vector2.UnitX, length + west + east, width + south + north, floor.Height, Concrete.InOnePiece)
        {
            PatternStart = new Vector2(corner.X, -corner.Y),
            GroundAt = SlabEdges.None,
            Pour = PourOf(floor),
        };
    }

    /// <summary>All floors of a kind and a height are one pour.</summary>
    private static int PourOf(FloorPiece floor) => 1 + (int)MathF.Round(floor.Height * 1000f) * 2 + (floor.Path ? 1 : 0);

    private static Pier PierPart(Cell cell, PierPiece pier)
    {
        Brickwork brick = Brickwork.Kinds[pier.Brick].Brickwork;
        float size = brick.Coursing.Run(3);
        Vector2 corner = new Vector2(cell.X, cell.Z) * CellSize + new Vector2(-0.5f * size, 0.5f * size);
        return new Pier(corner, Vector2.UnitX, size, size, pier.Height, brick)
        {
            Identity = ((cell.X * 73856093) ^ (cell.Z * 19349663)) | 1,
        };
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
                        plan._walls[Edge(cell, Enum.Parse<CellSide>(words[3]))] =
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

        plan.MarkAllChanged();
        return plan;
    }
}
