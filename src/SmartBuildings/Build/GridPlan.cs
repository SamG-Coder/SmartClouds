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

/// <summary>
/// One face of a piece of wall: the side of it that is seen from one of the two cells it lies
/// between. Named by the piece (as it is kept: <see cref="GridPlan.Edge"/>) and by whether the
/// face looks away from that cell or into it.
/// </summary>
/// <param name="Outward">True for the face that looks away from <paramref name="Cell"/> - south for a piece on a cell's south side, east for one on its east; false for the face that looks into the cell.</param>
public readonly record struct WallFace(Cell Cell, CellSide Side, bool Outward);

/// <summary>A door hung in a piece of wall that has a doorway in it.</summary>
/// <param name="Paint">What the door is painted with: its number in <see cref="Finishes.Paint.Colours"/>.</param>
/// <param name="Trim">What its frame and architraves are painted with.</param>
/// <param name="OpensOutward">True if it opens to the side its piece of wall looks <see cref="WallFace.Outward"/> to; false if to the other. The side it does not open to is the one it shows its bolection mouldings to.</param>
/// <param name="Open">True if it stands open.</param>
public readonly record struct DoorPiece(int Paint, int Trim, bool OpensOutward, bool Open = false);

/// <summary>Where a line of sight meets a wall of a plan.</summary>
/// <param name="Face">The face of the piece of wall it meets.</param>
/// <param name="Along">How far along the piece, from its western or northern end (m).</param>
/// <param name="Up">How far above the foot of the wall (m).</param>
/// <param name="Distance">How far from the eye (m).</param>
/// <param name="Door">True if what it meets is a door, or the doorway of one that stands open.</param>
public readonly record struct WallHit(WallFace Face, float Along, float Up, float Distance, bool Door);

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
    private readonly Dictionary<(Cell Cell, CellSide Side), DoorPiece> _doors = [];
    private readonly Dictionary<WallFace, int> _linings = [];     // the paint of each face that is lined
    private readonly Dictionary<WallFace, int> _skirtings = [];   // the paint of each face's skirting
    private readonly Dictionary<(Cell Cell, CellSide Side), float> _swinging = [];   // doors on their way open or shut: how far open, 0 to 1
    private readonly HashSet<Chunk> _changed = [];

    /// <summary>How long a door takes to swing open or shut (s).</summary>
    private const float SwingSeconds = 0.45f;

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
            if (wall.Opening != WallOpening.Door)
            {
                _doors.Remove(edge);   // no doorway, no door
                _swinging.Remove(edge);
            }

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

        // What was fitted to the piece goes with it.
        TouchWall(edge.Cell, edge.Side);
        _walls.Remove(edge);
        _doors.Remove(edge);
        _swinging.Remove(edge);
        foreach (bool outward in (ReadOnlySpan<bool>)[false, true])
        {
            _linings.Remove(new WallFace(edge.Cell, edge.Side, outward));
            _skirtings.Remove(new WallFace(edge.Cell, edge.Side, outward));
        }

        TouchWall(edge.Cell, edge.Side);
        Version++;
        return true;
    }

    // ---- What is fitted to a wall: doors, linings, skirtings ----

    /// <summary>The face of a piece of wall that is seen from a cell: the side of that cell the piece is on, looked at from inside the cell.</summary>
    public static WallFace FaceSeenFrom(Cell cell, CellSide side)
    {
        (Cell named, CellSide by) = Edge(cell, side);
        return new WallFace(named, by, Outward: side is CellSide.North or CellSide.West);
    }

    public IReadOnlyDictionary<(Cell Cell, CellSide Side), DoorPiece> Doors => _doors;

    public IReadOnlyDictionary<WallFace, int> Linings => _linings;

    public IReadOnlyDictionary<WallFace, int> Skirtings => _skirtings;

    /// <summary>Hangs a door in a piece of wall - which has to be there, with a doorway in it - or changes the one that hangs there.</summary>
    /// <returns>False if there is no doorway there to hang it in.</returns>
    public bool SetDoor(Cell cell, CellSide side, DoorPiece door)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        if (!_walls.TryGetValue(edge, out WallPiece wall) || wall.Opening != WallOpening.Door)
        {
            return false;
        }

        if (!_doors.TryGetValue(edge, out DoorPiece there) || there != door)
        {
            _doors[edge] = door;
            Changed(edge);
        }

        return true;
    }

    public bool RemoveDoor(Cell cell, CellSide side)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        _swinging.Remove(edge);
        return _doors.Remove(edge) && Changed(edge);
    }

    /// <summary>Lines one face of a piece of wall and paints the lining, or repaints it. False if there is no wall there.</summary>
    public bool SetLining(WallFace face, int paint) => SetFinish(_linings, face, paint);

    public bool RemoveLining(WallFace face) => _linings.Remove(face) && Changed((face.Cell, face.Side));

    /// <summary>Runs a skirting along the foot of one face of a piece of wall, or repaints it. False if there is no wall there.</summary>
    public bool SetSkirting(WallFace face, int paint) => SetFinish(_skirtings, face, paint);

    public bool RemoveSkirting(WallFace face) => _skirtings.Remove(face) && Changed((face.Cell, face.Side));

    private bool SetFinish(Dictionary<WallFace, int> finishes, WallFace face, int paint)
    {
        if (!_walls.ContainsKey((face.Cell, face.Side)))
        {
            return false;
        }

        if (!finishes.TryGetValue(face, out int there) || there != paint)
        {
            finishes[face] = Math.Clamp(paint, 0, Finishes.Paint.Colours.Count - 1);
            Changed((face.Cell, face.Side));
        }

        return true;
    }

    /// <summary>A piece of wall has something else fitted to it than it had: the wall it is part of has to be made again.</summary>
    private bool Changed((Cell Cell, CellSide Side) edge)
    {
        TouchWall(edge.Cell, edge.Side);
        Version++;
        return true;
    }

    // ---- Looking at walls ----

    /// <summary>
    /// The first wall of the plan a line of sight meets: which face of which piece, and where on
    /// it. A window, or a doorway with no door in it, is seen through; so is an open door, unless
    /// that is not wanted.
    /// </summary>
    /// <param name="eye">Where the line begins (m).</param>
    /// <param name="look">The way it goes: a unit vector.</param>
    /// <param name="reach">How far it goes (m).</param>
    /// <param name="throughOpenDoors">False to be stopped by the doorway of an open door too: for opening and shutting doors.</param>
    public WallHit? LookAt(Vector3 eye, Vector3 look, float reach, bool throughOpenDoors = true)
    {
        // From one line of the grid to the next along the line of sight, east-west lines and
        // north-south lines turn about, whichever comes first.
        float nextX = Crossing(eye.X, look.X), nextZ = Crossing(eye.Z, look.Z);
        float stepX = MathF.Abs(look.X) > 1e-6f ? CellSize / MathF.Abs(look.X) : float.PositiveInfinity;
        float stepZ = MathF.Abs(look.Z) > 1e-6f ? CellSize / MathF.Abs(look.Z) : float.PositiveInfinity;
        for (int crossings = 0; crossings < 64; crossings++)
        {
            bool northSouthLine = nextX < nextZ;   // a line of constant x
            float far = northSouthLine ? nextX : nextZ;
            if (far > reach)
            {
                break;
            }

            Vector3 at = eye + look * far;
            if (at.Y < 0f)
            {
                break;   // into the ground
            }

            // The piece of wall on that line there, and the face of it this side.
            int i = (int)MathF.Round((northSouthLine ? at.X : at.Z) / CellSize);
            float across = (northSouthLine ? at.Z : at.X) / CellSize;
            int j = (int)MathF.Floor(across);
            (Cell Cell, CellSide Side) edge = northSouthLine ? (new Cell(i - 1, j), CellSide.East) : (new Cell(j, i - 1), CellSide.South);
            if (_walls.TryGetValue(edge, out WallPiece wall))
            {
                float along = (across - j) * CellSize;
                float up = at.Y - WallBase(edge.Cell, edge.Side);
                bool outward = (northSouthLine ? look.X : look.Z) < 0f;
                Coursing coursing = Brickwork.Kinds[wall.Brick].Brickwork.Coursing;
                if (up >= 0f && up <= coursing.Top(coursing.CoursesIn(wall.Height)))
                {
                    var hit = new WallHit(new WallFace(edge.Cell, edge.Side, outward), along, up, far, Door: false);
                    if (!InOpening(edge, wall, coursing, along, up))
                    {
                        return hit;
                    }

                    if (_doors.ContainsKey(edge) && (!throughOpenDoors || DoorOpenness(edge) < 0.5f))
                    {
                        return hit with { Door = true };
                    }
                }
            }

            if (northSouthLine)
            {
                nextX += stepX;
            }
            else
            {
                nextZ += stepZ;
            }
        }

        return null;
    }

    /// <summary>How far along a line of sight the next line of the grid is crossed, one way.</summary>
    private static float Crossing(float from, float going)
    {
        if (MathF.Abs(going) < 1e-6f)
        {
            return float.PositiveInfinity;
        }

        float line = going > 0f ? MathF.Floor(from / CellSize) + 1f : MathF.Ceiling(from / CellSize) - 1f;
        return (line * CellSize - from) / going;
    }

    /// <summary>True if a point of a piece of wall lies in the opening the piece has.</summary>
    private bool InOpening((Cell Cell, CellSide Side) edge, WallPiece wall, Coursing coursing, float along, float up)
    {
        if (wall.Opening == WallOpening.None)
        {
            return false;
        }

        float sill = wall.Opening == WallOpening.Window ? coursing.Top(coursing.CoursesIn(0.95f)) : 0f;
        float head = MathF.Min(coursing.Bed(coursing.CoursesIn(2.06f)), coursing.Top(coursing.CoursesIn(wall.Height)));
        if (up < sill || up > head)
        {
            return false;
        }

        // The opening stops half the wall's thickness short of each end of the piece - unless the
        // piece beyond has the same opening, and the two are one.
        float half = 0.5f * coursing.UnitWidth;
        (int x, int z) = (edge.Side == CellSide.South ? 1 : 0, edge.Side == CellSide.South ? 0 : 1);
        bool Same(int step) =>
            _walls.TryGetValue((new Cell(edge.Cell.X + x * step, edge.Cell.Z + z * step), edge.Side), out WallPiece next) && next == wall;
        return (along >= half || Same(-1)) && (along <= CellSize - half || Same(1));
    }

    /// <summary>
    /// The piece of wall whose door stands with one of its edges at either of two spots of ground:
    /// the door a board that is a door belongs to, wherever it has swung to. Null if there is none.
    /// </summary>
    public (Cell Cell, CellSide Side)? DoorBy(Vector2 one, Vector2 other)
    {
        (Cell Cell, CellSide Side)? found = null;
        float nearest = 0.25f;   // a door's hinges are within this of its own wall's line
        foreach (Vector2 spot in (ReadOnlySpan<Vector2>)[one, other])
        {
            var cell = new Cell((int)MathF.Floor(spot.X / CellSize), (int)MathF.Floor(spot.Y / CellSize));
            foreach (CellSide side in (ReadOnlySpan<CellSide>)[CellSide.South, CellSide.East, CellSide.North, CellSide.West])
            {
                (Cell Cell, CellSide Side) edge = Edge(cell, side);
                if (!_doors.ContainsKey(edge))
                {
                    continue;
                }

                // How far the spot is from that piece's line, between its two ends.
                Vector2 from = SideStart(edge.Cell, edge.Side);
                (int x, int z) = Heading(edge.Side);
                Vector2 run = new(x, z);
                float along = Math.Clamp(Vector2.Dot(spot - from, run), 0f, CellSize);
                float away = Vector2.Distance(spot, from + run * along);
                if (away < nearest)
                {
                    nearest = away;
                    found = edge;
                }
            }
        }

        return found;
    }

    // ---- Doors that open ----

    /// <summary>How far open the door in a piece of wall stands right now: 0 shut, 1 open, between the two while it swings.</summary>
    public float DoorOpenness((Cell Cell, CellSide Side) edge) =>
        _swinging.TryGetValue(edge, out float open) ? open : _doors.TryGetValue(edge, out DoorPiece door) && door.Open ? 1f : 0f;

    /// <summary>
    /// Opens the door in a piece of wall if it is shut, shuts it if it is open - and with it the
    /// doors beside it that are the same doorway, a pair being opened together. It swings there
    /// over the next moments (<see cref="SwingDoors"/>).
    /// </summary>
    /// <returns>False if no door hangs there.</returns>
    public bool ToggleDoor(Cell cell, CellSide side)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        if (!_doors.TryGetValue(edge, out DoorPiece door))
        {
            return false;
        }

        foreach ((Cell Cell, CellSide Side) each in DoorsWith(edge))
        {
            _swinging[each] = DoorOpenness(each);
            _doors[each] = _doors[each] with { Open = !door.Open };
            Changed(each);
        }

        return true;
    }

    /// <summary>Paints the door in a piece of wall, or its frame and architraves, or both - and the doors beside it that are the same doorway with it.</summary>
    /// <returns>False if no door hangs there.</returns>
    public bool PaintDoor(Cell cell, CellSide side, int? door = null, int? trim = null)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        if (!_doors.ContainsKey(edge))
        {
            return false;
        }

        int most = Finishes.Paint.Colours.Count - 1;
        foreach ((Cell Cell, CellSide Side) each in DoorsWith(edge))
        {
            DoorPiece was = _doors[each];
            DoorPiece now = was with { Paint = Math.Clamp(door ?? was.Paint, 0, most), Trim = Math.Clamp(trim ?? was.Trim, 0, most) };
            if (now != was)
            {
                _doors[each] = now;
                Changed(each);
            }
        }

        return true;
    }

    /// <summary>A door and the doors along the line either way of it, as far as doors hang in the pieces next to one another: a pair, or more.</summary>
    private List<(Cell Cell, CellSide Side)> DoorsWith((Cell Cell, CellSide Side) edge)
    {
        (int x, int z) = edge.Side == CellSide.South ? (1, 0) : (0, 1);
        var together = new List<(Cell, CellSide)> { edge };
        foreach (int way in (ReadOnlySpan<int>)[-1, 1])
        {
            for (int step = way; _doors.ContainsKey((new Cell(edge.Cell.X + x * step, edge.Cell.Z + z * step), edge.Side)); step += way)
            {
                together.Add((new Cell(edge.Cell.X + x * step, edge.Cell.Z + z * step), edge.Side));
            }
        }

        return together;
    }

    /// <summary>
    /// Moves the doors that are swinging on by so much time. While any are, the plan changes every
    /// call - only in the chunks those doors are in.
    /// </summary>
    /// <returns>True if any door moved.</returns>
    public bool SwingDoors(float seconds)
    {
        if (_swinging.Count == 0)
        {
            return false;
        }

        foreach ((Cell Cell, CellSide Side) edge in _swinging.Keys.ToArray())
        {
            float target = _doors.TryGetValue(edge, out DoorPiece door) && door.Open ? 1f : 0f;
            float open = _swinging[edge];
            open = target > open ? MathF.Min(open + seconds / SwingSeconds, target) : MathF.Max(open - seconds / SwingSeconds, target);
            if (open == target)
            {
                _swinging.Remove(edge);
            }
            else
            {
                _swinging[edge] = open;
            }

            Changed(edge);
        }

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

        foreach (((Cell cell, CellSide side), DoorPiece door) in _doors.OrderBy(d => (d.Key.Cell.Z, d.Key.Cell.X, d.Key.Side)))
        {
            text.AppendLine(string.Create(plain, $"door {cell.X} {cell.Z} {side} {door.Paint} {door.Trim} {(door.OpensOutward ? "out" : "in")} {(door.Open ? "open" : "shut")}"));
        }

        foreach ((WallFace face, int paint) in _linings.OrderBy(l => (l.Key.Cell.Z, l.Key.Cell.X, l.Key.Side, l.Key.Outward)))
        {
            text.AppendLine(string.Create(plain, $"lining {face.Cell.X} {face.Cell.Z} {face.Side} {(face.Outward ? "out" : "in")} {paint}"));
        }

        foreach ((WallFace face, int paint) in _skirtings.OrderBy(k => (k.Key.Cell.Z, k.Key.Cell.X, k.Key.Side, k.Key.Outward)))
        {
            text.AppendLine(string.Create(plain, $"skirting {face.Cell.X} {face.Cell.Z} {face.Side} {(face.Outward ? "out" : "in")} {paint}"));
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

                    // What is fitted to walls comes after the walls in the text, and goes in only where its wall is.
                    case "door":
                        int most = Finishes.Paint.Colours.Count - 1;
                        plan.SetDoor(cell, Enum.Parse<CellSide>(words[3]), new DoorPiece(
                            Math.Clamp(int.Parse(words[4], plain), 0, most), Math.Clamp(int.Parse(words[5], plain), 0, most),
                            words[6] == "out", words[7] == "open"));
                        break;
                    case "lining" or "skirting":
                        (Cell named, CellSide by) = Edge(cell, Enum.Parse<CellSide>(words[3]));
                        var face = new WallFace(named, by, words[4] == "out");
                        _ = words[0] == "lining" ? plan.SetLining(face, int.Parse(words[5], plain)) : plan.SetSkirting(face, int.Parse(words[5], plain));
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
