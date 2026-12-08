using System.Globalization;
using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Finishes;
using SmartBuildings.Slabs;
using SmartBuildings.Roofing;
using SmartBuildings.Structure;

namespace SmartBuildings.Build;

/// <summary>
/// One square of the grid buildings are put together on: x counts east, z south, and the level up
/// from the ground - 0 for what stands on the ground, 1 for what stands on the tops of its walls,
/// and so on (<see cref="GridPlan.LevelHeight"/> apart).
/// </summary>
public readonly record struct Cell(int X, int Z, int Level = 0);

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

/// <summary>A floor in one cell: on the ground, or - a level up - a slab across the tops of the walls below.</summary>
/// <param name="Height">How far its top stands above the ground, or above the tops of the walls it lies on (m): its thickness.</param>
/// <param name="Path">True for a path - grooved slabs level with the ground - false for the slab of a house.</param>
/// <param name="TopPaint">What its top is painted with (its number in <see cref="Finishes.Paint.Colours"/>), or -1 for bare concrete.</param>
/// <param name="UnderPaint">What its underside is painted with - the ceiling of the room below - or -1.</param>
/// <param name="Roof">
/// True for a cell of tiled roof, with its ceiling: it lies across the tops of walls as a slab
/// does, but nothing stands on it. The cells of roof that touch are one roof, hipped all round.
/// </param>
/// <param name="Covering">
/// What is laid on its top - a carpet (its number in <see cref="Finishes.FloorCovering.All"/>) - or -1 for nothing: the
/// layer a floor is finished with, over whatever it is painted.
/// </param>
public readonly record struct FloorPiece(float Height, bool Path, int TopPaint = -1, int UnderPaint = -1, bool Roof = false, int Covering = -1)
{
    /// <summary>True if another floor is the same slab, whatever either is painted with.</summary>
    public bool SameSlab(FloorPiece other) => Height == other.Height && Path == other.Path && Roof == other.Roof;
}

/// <summary>
/// A piece of a concrete stair in one cell: four steps, a quarter of the way from one level to the
/// next. Four pieces in a line, each a quarter higher than the one before, are a flight.
/// </summary>
/// <param name="Rises">The side of its cell it climbs towards.</param>
/// <param name="Quarter">Which quarter of the way up it is: 0 for the one that starts on the floor, 3 for the one that arrives at the level above.</param>
/// <param name="TopPaint">What its treads and risers are painted with (its number in <see cref="Finishes.Paint.Colours"/>), or -1 for bare concrete.</param>
/// <param name="UnderPaint">What it is painted with underneath and down its sides, or -1.</param>
/// <param name="Covering">What is laid on its steps - a carpet (its number in <see cref="Finishes.FloorCovering.All"/>) - or -1 for nothing.</param>
public readonly record struct StairPiece(CellSide Rises, int Quarter, int TopPaint = -1, int UnderPaint = -1, int Covering = -1);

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
/// <param name="Window">True if what it meets is a window: its frame or its glass.</param>
public readonly record struct WallHit(WallFace Face, float Along, float Up, float Distance, bool Door, bool Window = false);

/// <summary>A pier at the north-west corner of a cell.</summary>
public readonly record struct PierPiece(int Brick, float Height);

/// <summary>
/// What is being built by hand: floors, pieces of wall, piers and pieces of stair on a grid of cells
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
/// <para>
/// A plan has levels (<see cref="Cell.Level"/>): a floor a level up is a slab across the tops of
/// the walls below - a roof, and the next storey's floor. Up there nothing floats, and nothing
/// that something rests on can be taken from under it: a change that would leave anything
/// unsound is refused (see "What rests on what" below).
/// </para>
/// </summary>
public sealed class GridPlan
{
    /// <summary>Side of a cell (m): five bricks and their joints.</summary>
    public const float CellSize = 1.2f;

    /// <summary>Cells along the side of a <see cref="Chunk"/>.</summary>
    public const int ChunkCells = 8;

    /// <summary>
    /// From one level to the next (m): the slab of a house and the walls on it. The tops of the
    /// walls of one level are where the next begins; a slab laid there is that level's floor.
    /// </summary>
    public const float LevelHeight = FloorThickness + WallHeight;

    /// <summary>Thickness of the slab of a house, on the ground or a level up (m).</summary>
    public const float FloorThickness = 0.15f;

    /// <summary>Height of the walls of a house, from their slab to their tops (m): thirty courses of brick.</summary>
    public const float WallHeight = 2.57f;

    /// <summary>How far the pieces of a stair rise each (m), and how many steps that is: four pieces are one level.</summary>
    public const float StairRise = LevelHeight / 4f;
    public const int StairSteps = 4;

    /// <summary>
    /// Height at which a cell's level begins (m): the ground its building stands on for level 0
    /// (<see cref="GroundOf"/>; 0 on level ground), the tops of the walls of the level below for the others.
    /// </summary>
    public float LevelBase(Cell cell) => GroundOf(cell.X, cell.Z) + cell.Level * LevelHeight;

    /// <summary>The level a point is on, over the ground of the building whose cells it is over.</summary>
    public int LevelAt(Vector3 point) =>
        (int)MathF.Floor((point.Y - GroundOf((int)MathF.Floor(point.X / CellSize), (int)MathF.Floor(point.Z / CellSize))) / LevelHeight);

    // ---- The ground each building stands on ----

    /// <summary>
    /// The ground under the plan as it lies now - dug, heaped and raked: its height at a spot (m).
    /// Null for level ground at 0 everywhere, as on the flat map. On land each building stands at the
    /// height of the flat ground it was begun on (<see cref="GroundOf"/>), and a piece goes down on
    /// the ground only where that is flat, at that height (<see cref="GroundUnfit(Cell)"/>).
    /// </summary>
    public Func<Vector2, float>? Terrain
    {
        get => _terrain;
        set
        {
            _terrain = value;
            GroundsChanged();
        }
    }

    private Func<Vector2, float>? _terrain;

    /// <summary>
    /// How far the ground under the first piece of a building may lie from the height it stands at -
    /// the ground's mean over its cell - either way (m): roughly flat, as a quick rake leaves it. It is
    /// made level with the piece as that goes down (<see cref="LaidOnGround"/>), as for every piece.
    /// </summary>
    public const float FlatEnough = 0.15f;

    /// <summary>
    /// How far the ground under a piece joined to a building may lie from the height the building
    /// stands at (m), either way: the ground there is made level with the building as the piece is put
    /// down (<see cref="LaidOnGround"/>), cut or filled, so that nothing hangs over it or is sunk into it.
    /// </summary>
    public const float LevelledForJoining = 0.5f;

    /// <summary>
    /// On land, a piece has been put down on the ground: the rectangle of ground it covers (x and z,
    /// least and most, in metres) and the height its building stands at. Whoever keeps the ground makes
    /// it level with that there.
    /// </summary>
    public event Action<Vector2, Vector2, float>? LaidOnGround;

    /// <summary>The ground each column of cells that has anything built in it stands on (m): its building's.</summary>
    private readonly Dictionary<(int X, int Z), float> _grounds = [];

    /// <summary>The heights the buildings stand at, each once: what a look is followed through, level by level.</summary>
    private readonly List<float> _groundHeights = [0f];

    /// <summary>
    /// The height the ground floor of whatever is built over a column of cells stands at (m): the
    /// building's own, if the column has something built in it or is beside one that has; otherwise
    /// where the ground is now, on average over the cell. 0 on level ground.
    /// </summary>
    public float GroundOf(int x, int z)
    {
        if (Terrain is null)
        {
            return 0f;
        }

        if (_grounds.TryGetValue((x, z), out float own))
        {
            return own;
        }

        return BuildingBeside(x, z) ?? MeasuredGround(x, z);
    }

    /// <summary>The ground of a building that has something in a column beside this one (or on a corner of it), if there is one.</summary>
    private float? BuildingBeside(int x, int z)
    {
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (_grounds.TryGetValue((x + dx, z + dz), out float ground))
                {
                    return ground;
                }
            }
        }

        return null;
    }

    /// <summary>Where the ground is over a cell, on average (m).</summary>
    private float MeasuredGround(int x, int z)
    {
        const int Across = 5;
        float sum = 0f;
        for (int b = 0; b < Across; b++)
        {
            for (int a = 0; a < Across; a++)
            {
                sum += Terrain!(new Vector2(x + (a + 0.5f) / Across, z + (b + 0.5f) / Across) * CellSize);
            }
        }

        return sum / (Across * Across);
    }

    /// <summary>Something is built in a column of cells: from now on it stands at its building's ground, whatever the ground round it does.</summary>
    private void Claim(int x, int z)
    {
        if (Terrain is not null && !_grounds.ContainsKey((x, z)))
        {
            _grounds[(x, z)] = GroundOf(x, z);
            GroundsChanged();
        }
    }

    /// <summary>Something was taken away from a column of cells: if nothing is left in it, it no longer belongs to a building.</summary>
    private void Release(int x, int z)
    {
        if (!_grounds.ContainsKey((x, z)))
        {
            return;
        }

        for (int level = 0; level <= TopLevel; level++)
        {
            var cell = new Cell(x, z, level);
            if (_floors.ContainsKey(cell) || _stairs.ContainsKey(cell) || _piers.ContainsKey(cell)
                || _walls.ContainsKey((cell, CellSide.South)) || _walls.ContainsKey((cell, CellSide.East)))
            {
                return;
            }
        }

        _grounds.Remove((x, z));
        GroundsChanged();
    }

    private void GroundsChanged()
    {
        _groundHeights.Clear();
        if (Terrain is null)
        {
            _groundHeights.Add(0f);
            return;
        }

        foreach (float ground in _grounds.Values)
        {
            if (!_groundHeights.Exists(known => MathF.Abs(known - ground) < 1e-4f))
            {
                _groundHeights.Add(ground);
            }
        }
    }

    /// <summary>True if a cell is over the column of a building standing at a ground (to within a tenth of a millimetre).</summary>
    private bool StandsAt(Cell cell, float ground) => MathF.Abs(GroundOf(cell.X, cell.Z) - ground) < 1e-4f;

    /// <summary>
    /// Why a floor cannot be put down on the ground in a cell - or the first piece of a flight on the
    /// ground there - or null if it can: the ground under it has to be flat, at the height its building
    /// stands at, or a new building's.
    /// </summary>
    public string? GroundUnfit(Cell cell)
    {
        if (Terrain is null || cell.Level != 0)
        {
            return null;
        }

        Span<Vector2> points = stackalloc Vector2[25];
        for (int b = 0; b < 5; b++)
        {
            for (int a = 0; a < 5; a++)
            {
                points[a + 5 * b] = new Vector2(cell.X + 0.04f + 0.23f * a, cell.Z + 0.04f + 0.23f * b) * CellSize;
            }
        }

        return Unfit(cell.X, cell.Z, points);
    }

    /// <summary>Why a piece of wall cannot be put down on the ground on a side of a cell, or null if it can (<see cref="GroundUnfit(Cell)"/>).</summary>
    public string? GroundUnfit(Cell cell, CellSide side)
    {
        if (Terrain is null || cell.Level != 0)
        {
            return null;
        }

        (Cell edgeCell, CellSide edgeSide) = Edge(cell, side);
        Vector2 start = SideStart(edgeCell, edgeSide);
        (int hx, int hz) = Heading(edgeSide);
        Span<Vector2> points = stackalloc Vector2[7];
        for (int n = 0; n < points.Length; n++)
        {
            points[n] = start + new Vector2(hx, hz) * (CellSize * (0.02f + 0.16f * n));
        }

        return Unfit(edgeCell.X, edgeCell.Z, points);
    }

    /// <summary>Why a pier cannot be put down on the ground on a corner of the grid, or null if it can (<see cref="GroundUnfit(Cell)"/>).</summary>
    public string? GroundUnfitAtCorner(Cell corner)
    {
        if (Terrain is null || corner.Level != 0)
        {
            return null;
        }

        Vector2 middle = new Vector2(corner.X, corner.Z) * CellSize;
        Span<Vector2> points = stackalloc Vector2[9];
        for (int n = 0; n < points.Length; n++)
        {
            points[n] = middle + new Vector2(n % 3 - 1, n / 3 - 1) * 0.16f;
        }

        return Unfit(corner.X, corner.Z, points);
    }

    private string? Unfit(int x, int z, ReadOnlySpan<Vector2> points)
    {
        // Built beside two buildings that stand at different heights, it would join them.
        float? beside = null;
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (_grounds.TryGetValue((x + dx, z + dz), out float ground))
                {
                    if (beside is { } one && MathF.Abs(one - ground) > 1e-4f)
                    {
                        return "two buildings that stand at different heights would meet here";
                    }

                    beside = ground;
                }
            }
        }

        float at = GroundOf(x, z), furthest = 0f;
        foreach (Vector2 point in points)
        {
            float off = Terrain!(point) - at;
            furthest = MathF.Abs(off) > MathF.Abs(furthest) ? off : furthest;
        }

        // The ground under a piece is made level with it as it goes down: joined to a building, by as
        // much as it takes; a new building begins only on ground that is roughly flat already.
        if (MathF.Abs(furthest) <= (beside is null ? FlatEnough : LevelledForJoining))
        {
            return null;
        }

        int centimetres = (int)MathF.Round(MathF.Abs(furthest) * 100f);
        return beside is null ? $"the ground here is not flat ({centimetres} cm out): rake it level"
            : furthest > 0f ? $"the ground here is {centimetres} cm higher than the building stands, too much to level as it is built: dig it down first"
            : $"the ground here is {centimetres} cm lower than the building stands, too much to level as it is built: tip earth on it first";
    }

    /// <summary>Tells whoever keeps the ground that a piece now covers a rectangle of it, at its building's height (<see cref="LaidOnGround"/>).</summary>
    private void Laid(int x, int z, Vector2 min, Vector2 max)
    {
        if (Terrain is not null)
        {
            LaidOnGround?.Invoke(min, max, GroundOf(x, z));
        }
    }

    /// <summary>
    /// Levels are kept apart, for working out walls, by counting rows on from one level to the
    /// next: this many rows to a level. A cell's row is its z and its level in one number.
    /// </summary>
    internal const int LevelRows = 1 << 16;

    internal static int Row(Cell cell) => cell.Z + cell.Level * LevelRows;

    /// <summary>The cell in a column and a row (<see cref="Row"/>).</summary>
    internal static Cell CellIn(int x, int row)
    {
        int level = (int)Math.Floor((row + LevelRows / 2) / (double)LevelRows);
        return new Cell(x, row - level * LevelRows, level);
    }

    /// <summary>Where the random numbers of everything built from a plan begin: the same for every chunk of it, so that what crosses from one chunk into the next is of a piece.</summary>
    private const int PlanSeed = 7919;

    private readonly Dictionary<Cell, FloorPiece> _floors = [];
    private readonly Dictionary<(Cell Cell, CellSide Side), WallPiece> _walls = [];
    private readonly Dictionary<Cell, PierPiece> _piers = [];
    private readonly Dictionary<Cell, StairPiece> _stairs = [];
    private readonly Dictionary<(Cell Cell, CellSide Side), DoorPiece> _doors = [];
    private readonly Dictionary<(Cell Cell, CellSide Side), int> _windowPaints = [];   // the paint of each window that has been painted
    private readonly Dictionary<WallFace, int> _linings = [];     // the paint of each face that is lined
    private readonly Dictionary<WallFace, int> _skirtings = [];   // the paint of each face's skirting
    private readonly Dictionary<WallFace, int> _cornices = [];    // ... and of each face's cornice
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

    public int Count => _floors.Count + _walls.Count + _piers.Count + _stairs.Count;

    /// <summary>The highest level anything has been built on.</summary>
    public int TopLevel { get; private set; }

    public IReadOnlyDictionary<Cell, FloorPiece> Floors => _floors;

    /// <summary>The pieces of wall, each under the one name it is kept by (<see cref="Edge"/>).</summary>
    public IReadOnlyDictionary<(Cell Cell, CellSide Side), WallPiece> Walls => _walls;

    public IReadOnlyDictionary<Cell, PierPiece> Piers => _piers;

    public IReadOnlyDictionary<Cell, StairPiece> Stairs => _stairs;

    /// <returns>False if the floor cannot be there: up a level with nothing to rest on, or in place of a slab that something needs as it is.</returns>
    public bool Set(Cell cell, FloorPiece floor)
    {
        bool isThere = _floors.TryGetValue(cell, out FloorPiece there);
        if (isThere && there == floor)
        {
            return true;
        }

        // The same slab painted otherwise changes nothing that rests on anything; any other change has to leave everything sound.
        if (!(isThere && there.SameSlab(floor)) && !SoundIf(cell, floor))
        {
            return false;
        }

        Claim(cell.X, cell.Z);
        TouchFloor(cell);
        _floors[cell] = floor;
        TouchFloor(cell);
        if (cell.Level == 0)
        {
            // (As far out as the slab reaches past its cells, under the walls on its edges.)
            Vector2 corner = new Vector2(cell.X, cell.Z) * CellSize;
            Laid(cell.X, cell.Z, corner - new Vector2(UnderWall), corner + new Vector2(CellSize + UnderWall));
        }

        Version++;
        return true;
    }

    /// <returns>False if the wall cannot be there: up a level with no slab to stand on, or in place of a wall that holds something up and would not itself.</returns>
    public bool Set(Cell cell, CellSide side, WallPiece wall)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        bool isThere = _walls.TryGetValue(edge, out WallPiece there);
        if (isThere && there == wall)
        {
            return true;
        }

        if (!SoundIf(edge, wall))
        {
            return false;
        }

        Claim(edge.Cell.X, edge.Cell.Z);
        TouchWall(edge.Cell, edge.Side);
        _walls[edge] = wall;
        if (wall.Opening != WallOpening.Door)
        {
            _doors.Remove(edge);   // no doorway, no door
            _swinging.Remove(edge);
        }

        if (wall.Opening != WallOpening.Window)
        {
            _windowPaints.Remove(edge);
        }

        TouchWall(edge.Cell, edge.Side);
        if (edge.Cell.Level == 0 && WallBase(edge.Cell, edge.Side) <= LevelBase(edge.Cell) + 0.01f)
        {
            // A wall that stands on the ground, not on a slab: its line, as thick as the wall.
            (int hx, int hz) = Heading(edge.Side);
            Vector2 start = SideStart(edge.Cell, edge.Side), end = start + new Vector2(hx, hz) * CellSize;
            Vector2 half = new(UnderWall);
            Laid(edge.Cell.X, edge.Cell.Z, Vector2.Min(start, end) - half, Vector2.Max(start, end) + half);
        }

        Version++;
        return true;
    }

    public void Set(Cell cell, PierPiece pier)
    {
        if (!_piers.TryGetValue(cell, out PierPiece there) || there != pier)
        {
            Claim(cell.X, cell.Z);
            TouchCorner(cell.X, cell.Z, cell.Level);
            _piers[cell] = pier;
            TouchCorner(cell.X, cell.Z, cell.Level);
            Vector2 middle = new Vector2(cell.X, cell.Z) * CellSize;
            Laid(cell.X, cell.Z, middle - new Vector2(0.2f), middle + new Vector2(0.2f));
            Version++;
        }
    }

    public bool RemoveFloor(Cell cell)
    {
        if (!_floors.ContainsKey(cell) || !CanRemoveFloor(cell))
        {
            return false;
        }

        TouchFloor(cell);
        _floors.Remove(cell);
        TouchFloor(cell);
        Release(cell.X, cell.Z);
        Version++;
        return true;
    }

    public bool RemoveWall(Cell cell, CellSide side)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        if (!_walls.ContainsKey(edge) || !CanRemoveWall(edge.Cell, edge.Side))
        {
            return false;
        }

        // What was fitted to the piece goes with it.
        TouchWall(edge.Cell, edge.Side);
        _walls.Remove(edge);
        _doors.Remove(edge);
        _windowPaints.Remove(edge);
        _swinging.Remove(edge);
        foreach (bool outward in (ReadOnlySpan<bool>)[false, true])
        {
            _linings.Remove(new WallFace(edge.Cell, edge.Side, outward));
            _skirtings.Remove(new WallFace(edge.Cell, edge.Side, outward));
            _cornices.Remove(new WallFace(edge.Cell, edge.Side, outward));
        }

        TouchWall(edge.Cell, edge.Side);
        Release(edge.Cell.X, edge.Cell.Z);
        Version++;
        return true;
    }

    // ---- What rests on what ----
    // A level up, nothing floats: a slab rests on the tops of walls, or joins a slab that does; a
    // wall stands on a slab; a flight of stairs starts on a slab and comes up through the level
    // above. Nothing that something rests on can be taken away from under it, or changed so that
    // it no longer carries. Every change is asked about the same way: with the change made - as
    // if - is everything round it still sound?

    private (Cell Cell, FloorPiece? Floor)? _floorIf;                      // a floor taken to be other than it is (null: not there), while that is asked
    private ((Cell Cell, CellSide Side) Edge, WallPiece? Wall)? _wallIf;   // ... and a piece of wall

    /// <summary>The floor of a cell - as it is, or as it is being taken to be.</summary>
    private bool FloorAt(Cell cell, out FloorPiece floor)
    {
        if (_floorIf is { } taken && taken.Cell == cell)
        {
            floor = taken.Floor.GetValueOrDefault();
            return taken.Floor.HasValue;
        }

        return _floors.TryGetValue(cell, out floor);
    }

    /// <summary>The piece of wall on an edge - as it is, or as it is being taken to be.</summary>
    private bool WallAt((Cell Cell, CellSide Side) edge, out WallPiece wall)
    {
        if (_wallIf is { } taken && taken.Edge == edge)
        {
            wall = taken.Wall.GetValueOrDefault();
            return taken.Wall.HasValue;
        }

        return _walls.TryGetValue(edge, out wall);
    }

    private bool HasFloor(Cell cell) => FloorAt(cell, out _);

    /// <summary>True if a cell has the slab of a house: a floor that is neither a path nor a roof - what a wall can stand on, and a flight start on.</summary>
    private bool HasSlab(Cell cell) => FloorAt(cell, out FloorPiece floor) && !floor.Path && !floor.Roof;

    /// <summary>True if a piece of wall holds up the level above it: a wall whose top is where that level begins - one of a house's full height, on its slab.</summary>
    public bool HoldsUp(Cell cell, CellSide side)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        if (!WallAt(edge, out WallPiece wall))
        {
            return false;
        }

        Coursing coursing = Brickwork.Kinds[wall.Brick].Brickwork.Coursing;
        float top = WallBase(edge.Cell, edge.Side) + coursing.Top(coursing.CoursesIn(wall.Height));
        return MathF.Abs(top - LevelBase(edge.Cell with { Level = edge.Cell.Level + 1 })) < 0.02f;
    }

    /// <summary>
    /// True if a cell that is a level up has something under it to rest on: a wall under one of
    /// its four sides, holding that level up - or the top of a flight of stairs that arrives at it.
    /// </summary>
    private bool OnWallTops(Cell cell)
    {
        Cell below = cell with { Level = cell.Level - 1 };
        return HoldsUp(below, CellSide.South) || HoldsUp(below, CellSide.East) || HoldsUp(below, CellSide.North) || HoldsUp(below, CellSide.West)
            || FlightArrivesAt(cell);
    }

    private Cell? _stairGone;   // a piece of stair taken not to be there, while it is asked what would happen without it

    /// <summary>
    /// True if a flight of stairs arrives at a cell from the level below: its last piece is in the
    /// cell before it, climbing towards it. The landing a flight comes up to can rest on the flight.
    /// </summary>
    public bool FlightArrivesAt(Cell cell)
    {
        Cell below = cell with { Level = cell.Level - 1 };
        foreach (CellSide side in (ReadOnlySpan<CellSide>)[CellSide.South, CellSide.East, CellSide.North, CellSide.West])
        {
            (int x, int z) = Outward(side);
            Cell before = below with { X = below.X - x, Z = below.Z - z };
            if (before != _stairGone && _stairs.TryGetValue(before, out StairPiece top) && top.Quarter == 3 && top.Rises == side)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True if a wall stands under one of the four sides of a cell that is a level up, but stops
    /// short of it: a low wall, or a wall of full height that stands on the ground and not on a slab.
    /// </summary>
    public bool WallBelowStopsShort(Cell cell)
    {
        Cell below = cell with { Level = cell.Level - 1 };
        foreach (CellSide side in (ReadOnlySpan<CellSide>)[CellSide.South, CellSide.East, CellSide.North, CellSide.West])
        {
            if (_walls.ContainsKey(Edge(below, side)) && !HoldsUp(below, side))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True if a flight of stairs comes up through a cell from the level below. That is so over
    /// every piece of a flight, its first as well: by the far end of the first piece a head is
    /// already where the slab would be.
    /// </summary>
    public bool StairsComeUp(Cell cell) => _stairs.ContainsKey(cell with { Level = cell.Level - 1 });

    private static readonly (int X, int Z)[] Beside = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>
    /// True if the slab of a house could be laid in a cell: on the ground anywhere; a level up,
    /// only where it would rest on the top of a wall, or join a floor of that level that is
    /// there - and not where stairs come up.
    /// </summary>
    public bool CanRest(Cell cell)
    {
        if (cell.Level <= 0)
        {
            return cell.Level == 0;
        }

        if (StairsComeUp(cell))
        {
            return false;
        }

        if (OnWallTops(cell))
        {
            return true;
        }

        foreach ((int x, int z) in Beside)
        {
            if (HasFloor(cell with { X = cell.X + x, Z = cell.Z + z }))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True if a floor that is a level up is held up: joined, through the floors of its level, to one that rests on a wall.</summary>
    private bool HeldUp(Cell cell)
    {
        if (cell.Level == 0)
        {
            return true;
        }

        var seen = new HashSet<Cell> { cell };
        var waiting = new Queue<Cell>();
        waiting.Enqueue(cell);
        while (waiting.TryDequeue(out Cell at))
        {
            if (OnWallTops(at) || seen.Count > 20000)
            {
                return true;   // (a floor that large is taken to rest on something)
            }

            foreach ((int x, int z) in Beside)
            {
                Cell next = at with { X = at.X + x, Z = at.Z + z };
                if (HasFloor(next) && seen.Add(next))
                {
                    waiting.Enqueue(next);
                }
            }
        }

        return false;
    }

    /// <summary>
    /// True if all is sound at a cell and round it: its floor, if it has one up a level, is the
    /// slab of a house, held up, and not where stairs come up; the floors beside it are held up;
    /// a flight that starts in it has its slab; and the walls on its four sides are sound.
    /// </summary>
    private bool SoundAt(Cell cell)
    {
        bool has = FloorAt(cell, out FloorPiece floor);
        if (has && (cell.Level < 0 || (cell.Level > 0 && (floor.Path || StairsComeUp(cell) || !HeldUp(cell))) || (floor.Roof && (cell.Level == 0 || floor.Path))))
        {
            return false;   // (a roof lies on the tops of walls: there is none on the ground)
        }

        if (_stairs.TryGetValue(cell, out StairPiece stair) && stair.Quarter == 0 && !HasSlab(cell))
        {
            return false;
        }

        foreach ((int x, int z) in Beside)
        {
            Cell next = cell with { X = cell.X + x, Z = cell.Z + z };
            if (cell.Level > 0 && HasFloor(next) && !HeldUp(next))
            {
                return false;
            }
        }

        foreach (CellSide side in (ReadOnlySpan<CellSide>)[CellSide.South, CellSide.East, CellSide.North, CellSide.West])
        {
            if (!SoundOn(Edge(cell, side)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// True if all is sound on an edge: a piece of wall there, up a level, has a slab to stand
    /// on; and the floors of the level above on either side of the line are held up - by it, or
    /// without it.
    /// </summary>
    private bool SoundOn((Cell Cell, CellSide Side) edge)
    {
        (int x, int z) = Outward(edge.Side);
        Cell beyond = edge.Cell with { X = edge.Cell.X + x, Z = edge.Cell.Z + z };
        if (WallAt(edge, out _) && (edge.Cell.Level < 0 || (edge.Cell.Level > 0 && !HasSlab(edge.Cell) && !HasSlab(beyond))))
        {
            return false;
        }

        Cell above = edge.Cell with { Level = edge.Cell.Level + 1 }, aboveBeyond = beyond with { Level = beyond.Level + 1 };
        return (!HasFloor(above) || HeldUp(above)) && (!HasFloor(aboveBeyond) || HeldUp(aboveBeyond));
    }

    /// <summary>True if all would be sound with a cell's floor other than it is: another floor, or (null) none.</summary>
    private bool SoundIf(Cell cell, FloorPiece? floor)
    {
        (Cell, FloorPiece?)? before = _floorIf;
        _floorIf = (cell, floor);
        try
        {
            return SoundAt(cell);
        }
        finally
        {
            _floorIf = before;
        }
    }

    /// <summary>True if all would be sound with the piece of wall on an edge other than it is: another piece, or (null) none.</summary>
    private bool SoundIf((Cell Cell, CellSide Side) edge, WallPiece? wall)
    {
        ((Cell, CellSide), WallPiece?)? before = _wallIf;
        _wallIf = (edge, wall);
        try
        {
            return SoundOn(edge);
        }
        finally
        {
            _wallIf = before;
        }
    }

    /// <summary>True if a piece of wall can be on a side of a cell: on the ground anywhere; a level up, only with a slab to stand on, in the cell or the one beyond.</summary>
    public bool CanPlaceWall(Cell cell, CellSide side)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        (int x, int z) = Outward(edge.Side);
        return edge.Cell.Level == 0
            || (edge.Cell.Level > 0 && (HasSlab(edge.Cell) || HasSlab(edge.Cell with { X = edge.Cell.X + x, Z = edge.Cell.Z + z })));
    }

    /// <summary>True if a given piece of wall can be on a side of a cell: as above - and, in place of a wall that holds up the slab over it, only if it would hold it up too.</summary>
    public bool CanPlaceWall(Cell cell, CellSide side, WallPiece wall) => SoundIf(Edge(cell, side), wall);

    /// <summary>
    /// True if a piece of wall can be taken away: unless the floor above rests on it and would be
    /// left resting on nothing.
    /// </summary>
    public bool CanRemoveWall(Cell cell, CellSide side)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        return !_walls.ContainsKey(edge) || SoundIf(edge, null);
    }

    /// <summary>
    /// True if a floor can be taken up. A level up: unless a wall stands on it with no other slab
    /// to stand on, a flight of stairs starts on it, or a floor beside it would be left resting
    /// on nothing. On the ground: unless a flight starts on it, or a wall on it holds something
    /// up and, without its slab, would not reach.
    /// </summary>
    public bool CanRemoveFloor(Cell cell) => !_floors.ContainsKey(cell) || SoundIf(cell, null);

    // ---- Stairs ----

    /// <summary>
    /// The piece of stair that would go in a cell, climbing towards a side: the next quarter of a
    /// flight if the cell it climbs from has a piece of the same flight, otherwise the first.
    /// </summary>
    public StairPiece StairFor(Cell cell, CellSide rises)
    {
        (int x, int z) = Outward(rises);
        return _stairs.TryGetValue(cell with { X = cell.X - x, Z = cell.Z - z }, out StairPiece below) && below.Rises == rises && below.Quarter < 3
            ? new StairPiece(rises, below.Quarter + 1)
            : new StairPiece(rises, 0);
    }

    /// <summary>
    /// True if a piece of stair can go in a cell. A flight begins on a slab - its first piece
    /// stands on it; the pieces after it follow the one before. And a flight comes up through
    /// the level above: no slab of that level can be over any piece of it.
    /// </summary>
    public bool CanPlaceStair(Cell cell, CellSide rises) =>
        cell.Level >= 0 && !_stairs.ContainsKey(cell) && !HasFloor(cell with { Level = cell.Level + 1 })
        && (StairFor(cell, rises).Quarter > 0 || HasSlab(cell));

    /// <summary>Puts a piece of stair in a cell, climbing towards a side.</summary>
    /// <returns>False if it cannot go there.</returns>
    public bool SetStair(Cell cell, CellSide rises)
    {
        if (!CanPlaceStair(cell, rises))
        {
            return false;
        }

        // A piece that carries a flight on is painted as the flight is.
        StairPiece stair = StairFor(cell, rises);
        (int x, int z) = Outward(rises);
        if (stair.Quarter > 0 && _stairs.TryGetValue(cell with { X = cell.X - x, Z = cell.Z - z }, out StairPiece before))
        {
            stair = stair with { TopPaint = before.TopPaint, UnderPaint = before.UnderPaint, Covering = before.Covering };
        }

        Claim(cell.X, cell.Z);
        _stairs[cell] = stair;
        TopLevel = Math.Max(TopLevel, cell.Level);
        _changed.Add(ChunkOf(cell));
        Version++;
        return true;
    }

    /// <summary>
    /// Paints a piece of stair - the four steps in one square, and no more of the flight than
    /// that: its top (treads and risers), or what is under and beside them.
    /// </summary>
    /// <returns>False if there is no stair there.</returns>
    public bool PaintStair(Cell cell, bool underside, int paint)
    {
        if (!_stairs.TryGetValue(cell, out StairPiece stair))
        {
            return false;
        }

        paint = Math.Clamp(paint, -1, Finishes.Paint.Colours.Count - 1);
        ChangeStair(cell, stair, underside ? stair with { UnderPaint = paint } : stair with { TopPaint = paint });
        return true;
    }

    private void ChangeStair(Cell cell, StairPiece was, StairPiece now)
    {
        if (now != was)
        {
            _stairs[cell] = now;
            _changed.Add(ChunkOf(cell));
            Version++;
        }
    }

    /// <summary>True if a covering can be laid on the floor of a cell: on the slab of a house, not on a path or a roof.</summary>
    public bool CanCoverFloor(Cell cell) => _floors.TryGetValue(cell, out FloorPiece floor) && !floor.Path && !floor.Roof;

    /// <summary>Lays a covering on the floor of a cell - one square of it - or with -1 takes up what is there.</summary>
    /// <param name="covering">Its number in <see cref="Finishes.FloorCovering.All"/>, or -1 for none.</param>
    /// <returns>False if there is no floor there that takes one.</returns>
    public bool CoverFloor(Cell cell, int covering)
    {
        if (!CanCoverFloor(cell))
        {
            return false;
        }

        FloorPiece floor = _floors[cell];
        FloorPiece covered = floor with { Covering = Math.Clamp(covering, -1, Finishes.FloorCovering.All.Count - 1) };
        if (covered != floor)
        {
            TouchFloor(cell);
            _floors[cell] = covered;
            TouchFloor(cell);
            Version++;
        }

        return true;
    }

    /// <summary>Lays a covering on a piece of stair - the four steps in one square - or with -1 takes up what is there.</summary>
    /// <returns>False if there is no stair there.</returns>
    public bool CoverStair(Cell cell, int covering)
    {
        if (!_stairs.TryGetValue(cell, out StairPiece stair))
        {
            return false;
        }

        ChangeStair(cell, stair, stair with { Covering = Math.Clamp(covering, -1, Finishes.FloorCovering.All.Count - 1) });
        return true;
    }

    /// <summary>Height at which a piece of stair begins (m): on the slab of its level, and a quarter of a level higher for each piece of its flight before it.</summary>
    public float StairFoot(Cell cell, StairPiece stair) => LevelBase(cell) + FloorThickness + stair.Quarter * StairRise;

    /// <summary>
    /// The piece of stair a line of sight meets first: one that is there, or the place where the
    /// next piece of a flight that is not yet finished would go.
    /// </summary>
    /// <returns>
    /// The cell, the way its flight climbs, whether a piece is there already, how far off it is, and
    /// whether it is met from under or beside its steps rather than on them; null if the look meets neither.
    /// </returns>
    public (Cell Cell, CellSide Rises, bool There, float Distance, bool Under)? StairLookedAt(Vector3 eye, Vector3 look, float reach)
    {
        (Cell, CellSide, bool, float, bool)? nearest = null;
        float nearestFar = reach;

        // Every cell the look could pass over within reach, on every level. (A few hundred at most: a look reaches a few cells.)
        int x0 = (int)MathF.Floor((MathF.Min(eye.X, eye.X + look.X * reach) - CellSize) / CellSize), x1 = (int)MathF.Floor((MathF.Max(eye.X, eye.X + look.X * reach) + CellSize) / CellSize);
        int z0 = (int)MathF.Floor((MathF.Min(eye.Z, eye.Z + look.Z * reach) - CellSize) / CellSize), z1 = (int)MathF.Floor((MathF.Max(eye.Z, eye.Z + look.Z * reach) + CellSize) / CellSize);
        for (int level = 0; level <= TopLevel; level++)
        {
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    var cell = new Cell(x, z, level);
                    if (!_stairs.TryGetValue(cell, out StairPiece stair))
                    {
                        continue;
                    }

                    Consider(cell, stair, there: true);

                    // The place after it, if its flight goes on and nothing is there yet.
                    (int east, int south) = Outward(stair.Rises);
                    Cell next = cell with { X = x + east, Z = z + south };
                    if (stair.Quarter < 3 && !_stairs.ContainsKey(next))
                    {
                        Consider(next, new StairPiece(stair.Rises, stair.Quarter + 1), there: false);
                    }
                }
            }
        }

        return nearest;

        void Consider(Cell cell, StairPiece stair, bool there)
        {
            // The box the piece fills, from its underside to the top of its last step.
            float foot = StairFoot(cell, stair);
            Vector3 min = new(cell.X * CellSize, foot - (stair.Quarter == 0 ? 0f : StairRise / StairSteps), cell.Z * CellSize);
            Vector3 max = new(min.X + CellSize, foot + StairRise, min.Z + CellSize);
            float enters = 0f, leaves = nearestFar;
            int through = -1;   // the way the look comes into the box: 0 along x, 1 from above or below, 2 along z
            for (int axis = 0; axis < 3; axis++)
            {
                float from = eye[axis], way = look[axis];
                if (MathF.Abs(way) < 1e-6f)
                {
                    if (from < min[axis] || from > max[axis])
                    {
                        return;
                    }

                    continue;
                }

                float a = (min[axis] - from) / way, b = (max[axis] - from) / way;
                if (MathF.Min(a, b) > enters)
                {
                    (enters, through) = (MathF.Min(a, b), axis);
                }

                leaves = MathF.Min(leaves, MathF.Max(a, b));
            }

            if (enters <= leaves && enters < nearestFar)
            {
                // Met on its steps, or under or beside them: by where the look comes into the box.
                (int east, int south) = Outward(stair.Rises);
                Vector3 at = eye + look * enters;
                bool under;
                if (through == 1)
                {
                    under = look.Y > 0f;
                }
                else if (through == (east != 0 ? 0 : 2))
                {
                    under = look.X * east + look.Z * south < 0f;   // in at its high end: its back
                }
                else if (through < 0)
                {
                    under = false;
                }
                else
                {
                    // In at a side: on the steps if above them there, beside them if not.
                    float along = east > 0 ? at.X - min.X : east < 0 ? max.X - at.X : south > 0 ? at.Z - min.Z : max.Z - at.Z;
                    float going = CellSize / StairSteps, riser = StairRise / StairSteps;
                    under = at.Y < foot + (MathF.Floor(Math.Clamp(along / going, 0f, StairSteps - 1)) + 1f) * riser;
                }

                (nearest, nearestFar) = ((cell, stair.Rises, there, enters, under), enters);
            }
        }
    }

    /// <summary>
    /// True if a piece of stair can be taken away: unless the next piece of its flight follows it,
    /// or - for the top piece of a flight - the floor it arrives at rests on it and on nothing else.
    /// </summary>
    public bool CanRemoveStair(Cell cell)
    {
        if (!_stairs.TryGetValue(cell, out StairPiece stair))
        {
            return true;
        }

        (int x, int z) = Outward(stair.Rises);
        Cell beyond = cell with { X = cell.X + x, Z = cell.Z + z };
        if (_stairs.TryGetValue(beyond, out StairPiece next) && next.Rises == stair.Rises && next.Quarter == stair.Quarter + 1)
        {
            return false;
        }

        Cell landing = beyond with { Level = cell.Level + 1 };
        if (stair.Quarter < 3 || !HasFloor(landing))
        {
            return true;
        }

        Cell? before = _stairGone;
        _stairGone = cell;
        try
        {
            return HeldUp(landing);
        }
        finally
        {
            _stairGone = before;
        }
    }

    public bool RemoveStair(Cell cell)
    {
        if (!_stairs.ContainsKey(cell) || !CanRemoveStair(cell))
        {
            return false;
        }

        _stairs.Remove(cell);
        _changed.Add(ChunkOf(cell));
        Release(cell.X, cell.Z);
        Version++;
        return true;
    }

    /// <summary>What a piece of stair would be, by itself: for showing it before it is put down.</summary>
    public IReadOnlyList<Part> PreviewStair(Cell cell, CellSide rises)
    {
        var parts = new List<Part>();
        AddStair(cell, StairFor(cell, rises), parts);
        return parts;
    }

    // ---- Floors looked at, and where a look comes down ----

    /// <summary>
    /// The first floor of the plan a line of sight meets: which cell's, and whether it is met from
    /// below - its underside, a ceiling - or from above.
    /// </summary>
    public (Cell Cell, bool FromBelow, float Distance)? FloorLookedAt(Vector3 eye, Vector3 look, float reach)
    {
        (Cell, bool, float)? nearest = null;
        if (MathF.Abs(look.Y) < 1e-5f)
        {
            return null;
        }

        // Each building's levels, at the height it stands at.
        foreach (float ground in _groundHeights)
        for (int level = 0; level <= TopLevel; level++)
        {
            bool fromBelow = look.Y > 0f;
            if (fromBelow && level == 0)
            {
                continue;   // nothing is under the ground to look up from
            }

            float far = (ground + level * LevelHeight + (fromBelow ? 0f : FloorThickness) - eye.Y) / look.Y;
            if (far <= 0f || far > reach || (nearest is { } before && before.Item3 <= far))
            {
                continue;
            }

            Vector3 at = eye + look * far;
            var cell = new Cell((int)MathF.Floor(at.X / CellSize), (int)MathF.Floor(at.Z / CellSize), level);
            if (_floors.ContainsKey(cell) && StandsAt(cell, ground))
            {
                nearest = (cell, fromBelow, far);
            }
        }

        return nearest;
    }

    /// <summary>
    /// Where a look comes down for building: the first level - going along the line of sight - on
    /// which the cell it passes through is one that will do (<paramref name="willDo"/>): a floor
    /// that is there, or a place a floor could rest. Otherwise the ground, as far off as can be reached.
    /// </summary>
    /// <returns>The spot (x, z) and the level.</returns>
    public (Vector2 Spot, int Level) GroundLookedAt(Vector3 eye, Vector3 look, float reach, Vector2 onTheGround, Func<Cell, bool> willDo)
    {
        (Vector2, int)? nearest = null;
        float nearestFar = float.PositiveInfinity;
        if (MathF.Abs(look.Y) > 1e-5f)
        {
            foreach (float ground in _groundHeights)
            for (int level = TopLevel + 1; level >= 1; level--)
            {
                // Seen from below, a level is its underside; from above, the top of its slab.
                float far = (ground + level * LevelHeight + (look.Y > 0f ? 0f : FloorThickness) - eye.Y) / look.Y;
                if (far <= 0f || far > reach || far >= nearestFar)
                {
                    continue;
                }

                Vector3 at = eye + look * far;
                var cell = new Cell((int)MathF.Floor(at.X / CellSize), (int)MathF.Floor(at.Z / CellSize), level);
                if (StandsAt(cell, ground) && willDo(cell))
                {
                    (nearest, nearestFar) = ((new Vector2(at.X, at.Z), level), far);
                }
            }
        }

        return nearest ?? (onTheGround, 0);
    }

    /// <summary>Paints the top of a floor, or its underside.</summary>
    /// <returns>False if there is no floor there.</returns>
    public bool PaintFloor(Cell cell, bool underside, int paint)
    {
        if (!_floors.TryGetValue(cell, out FloorPiece floor))
        {
            return false;
        }

        paint = Math.Clamp(paint, -1, Finishes.Paint.Colours.Count - 1);
        FloorPiece painted = underside ? floor with { UnderPaint = paint } : floor with { TopPaint = paint };
        if (painted != floor)
        {
            TouchFloor(cell);
            _floors[cell] = painted;
            TouchFloor(cell);
            Version++;
        }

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

    /// <summary>The faces that have a cornice along their top, and its paint.</summary>
    public IReadOnlyDictionary<WallFace, int> Cornices => _cornices;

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

    /// <summary>Runs a cornice along the top of a face of a piece of wall - a moulding between the wall and the ceiling - or repaints the one there.</summary>
    public bool SetCornice(WallFace face, int paint) => SetFinish(_cornices, face, paint);

    public bool RemoveCornice(WallFace face) => _cornices.Remove(face) && Changed((face.Cell, face.Side));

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
    /// <param name="throughWindows">False to be stopped by a window too: for painting one.</param>
    public WallHit? LookAt(Vector3 eye, Vector3 look, float reach, bool throughOpenDoors = true, bool throughWindows = true)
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

            // The piece of wall on that line there, on the level the line of sight is at - over the
            // ground the building there stands on - and the face of it this side.
            int i = (int)MathF.Round((northSouthLine ? at.X : at.Z) / CellSize);
            float across = (northSouthLine ? at.Z : at.X) / CellSize;
            int j = (int)MathF.Floor(across);
            (int cellX, int cellZ) = northSouthLine ? (i - 1, j) : (j, i - 1);
            float level = MathF.Floor((at.Y - GroundOf(cellX, cellZ)) / LevelHeight);
            if (level < 0f && Terrain is null)
            {
                break;   // into the ground
            }

            (Cell Cell, CellSide Side) edge = (new Cell(cellX, cellZ, (int)level), northSouthLine ? CellSide.East : CellSide.South);
            if (level >= 0f && _walls.TryGetValue(edge, out WallPiece wall))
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

                    if (!throughWindows && wall.Opening == WallOpening.Window)
                    {
                        return hit with { Window = true };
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

    /// <summary>Courses of brick under a window's sill.</summary>
    public const int WindowSillCourses = 6;

    /// <summary>Courses of brick over a window's head: where the lining under a roof's eaves comes down to (<see cref="EavesDrop"/>).</summary>
    public const int WindowHeadCourses = 2;

    /// <summary>
    /// Where an opening in a wall begins and ends, above the wall's foot (m): a doorway from the
    /// floor to a door's height; a window from a low sill up to two courses short of the top of
    /// the wall - tall, as the windows of the house in the reference photo are.
    /// </summary>
    public static (float Sill, float Head) OpeningHeights(WallOpening opening, Coursing coursing, float wallHeight)
    {
        int courses = coursing.CoursesIn(wallHeight);
        float top = coursing.Top(courses);
        return opening == WallOpening.Window
            ? (coursing.Top(WindowSillCourses), MathF.Min(coursing.Bed(courses - WindowHeadCourses), top))
            : (0f, MathF.Min(coursing.Bed(coursing.CoursesIn(2.06f)), top));
    }

    /// <summary>True if a point of a piece of wall lies in the opening the piece has.</summary>
    private bool InOpening((Cell Cell, CellSide Side) edge, WallPiece wall, Coursing coursing, float along, float up)
    {
        if (wall.Opening == WallOpening.None)
        {
            return false;
        }

        (float sill, float head) = OpeningHeights(wall.Opening, coursing, wall.Height);
        if (up < sill || up > head)
        {
            return false;
        }

        // The opening stops half the wall's thickness short of each end of the piece - unless the
        // piece beyond has the same opening, and the two are one.
        float half = 0.5f * coursing.UnitWidth;
        (int x, int z) = (edge.Side == CellSide.South ? 1 : 0, edge.Side == CellSide.South ? 0 : 1);
        bool Same(int step) =>
            _walls.TryGetValue((edge.Cell with { X = edge.Cell.X + x * step, Z = edge.Cell.Z + z * step }, edge.Side), out WallPiece next) && next == wall;
        return (along >= half || Same(-1)) && (along <= CellSize - half || Same(1));
    }

    /// <summary>
    /// The piece of wall whose door stands with one of its edges at either of two spots of ground:
    /// the door a board that is a door belongs to, wherever it has swung to. Null if there is none.
    /// </summary>
    /// <param name="level">The level the door is on.</param>
    public (Cell Cell, CellSide Side)? DoorBy(Vector2 one, Vector2 other, int level = 0)
    {
        (Cell Cell, CellSide Side)? found = null;
        float nearest = 0.25f;   // a door's hinges are within this of its own wall's line
        foreach (Vector2 spot in (ReadOnlySpan<Vector2>)[one, other])
        {
            var cell = new Cell((int)MathF.Floor(spot.X / CellSize), (int)MathF.Floor(spot.Y / CellSize), level);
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
    /// <summary>What a window's timber is painted with: white until it is painted.</summary>
    public int WindowPaint(Cell cell, CellSide side) => _windowPaints.TryGetValue(Edge(cell, side), out int paint) ? paint : 0;

    /// <summary>The paint a window was given, if it was given one: its number in <see cref="Finishes.Paint.Colours"/>.</summary>
    public IReadOnlyDictionary<(Cell Cell, CellSide Side), int> WindowPaints => _windowPaints;

    /// <summary>
    /// Paints the window in a piece of wall - and with it the windows in the pieces beside it that
    /// are one window with it.
    /// </summary>
    /// <returns>False if there is no window there.</returns>
    public bool PaintWindow(Cell cell, CellSide side, int paint)
    {
        (Cell Cell, CellSide Side) edge = Edge(cell, side);
        if (!_walls.TryGetValue(edge, out WallPiece wall) || wall.Opening != WallOpening.Window)
        {
            return false;
        }

        paint = Math.Clamp(paint, 0, Finishes.Paint.Colours.Count - 1);
        (int x, int z) = edge.Side == CellSide.South ? (1, 0) : (0, 1);
        foreach (int way in (ReadOnlySpan<int>)[-1, 1])
        {
            // Along the wall from the piece, one way and then the other, for as long as there are windows.
            for (int step = way < 0 ? 0 : 1; ; step++)
            {
                (Cell Cell, CellSide Side) each = (edge.Cell with { X = edge.Cell.X + x * way * step, Z = edge.Cell.Z + z * way * step }, edge.Side);
                if (!_walls.TryGetValue(each, out WallPiece there) || there.Opening != WallOpening.Window)
                {
                    break;
                }

                if (WindowPaint(each.Cell, each.Side) != paint)
                {
                    _windowPaints[each] = paint;
                    Changed(each);
                }
            }
        }

        return true;
    }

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
            for (int step = way; _doors.ContainsKey((edge.Cell with { X = edge.Cell.X + x * step, Z = edge.Cell.Z + z * step }, edge.Side)); step += way)
            {
                together.Add((edge.Cell with { X = edge.Cell.X + x * step, Z = edge.Cell.Z + z * step }, edge.Side));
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

        TouchCorner(cell.X, cell.Z, cell.Level);
        _piers.Remove(cell);
        TouchCorner(cell.X, cell.Z, cell.Level);
        Release(cell.X, cell.Z);
        Version++;
        return true;
    }

    // ---- What a change touches ----
    // Called before a change and again after it: between them the two say everything that was
    // one thing before, or is one thing now, with what is changing.

    /// <summary>A corner of the grid, as far as walls go: every wall that passes it, or is joined round corners to one that does; and the pier that may stand on it.</summary>
    private void TouchCorner(int i, int j, int level)
    {
        TopLevel = Math.Max(TopLevel, level);
        _changed.Add(ChunkOf(new Cell(i, j)));
        GridWalls.MarkWallsAt(this, i, j + level * LevelRows, _changed);
    }

    private void TouchWall(Cell cell, CellSide side)
    {
        _changed.Add(ChunkOf(cell));
        Vector2 start = SideStart(cell, side) / CellSize;
        (int x, int z) = Heading(side);
        int i = (int)MathF.Round(start.X), j = (int)MathF.Round(start.Y);
        TouchCorner(i, j, cell.Level);
        TouchCorner(i + x, j + z, cell.Level);
        TouchRoofsNear(cell with { Level = cell.Level + 1 });   // a roof has eaves where a wall stands under its edge
    }

    /// <summary>A floor: the rows of floor on and beside it, which are cut where what lies beside them changes, and the walls round it, which stand on it.</summary>
    private void TouchFloor(Cell cell)
    {
        TopLevel = Math.Max(TopLevel, cell.Level);
        for (int z = cell.Z - 1; z <= cell.Z + 1; z++)
        {
            for (int x = cell.X - 1; x <= cell.X + 1; x++)
            {
                Cell near = cell with { X = x, Z = z };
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
                GridWalls.MarkWallsAt(this, i, j + cell.Level * LevelRows, _changed);
            }
        }

        TouchRoofsNear(cell);
        TouchRoofsNear(cell with { Level = cell.Level + 1 });   // (the walls on a slab are what a roof over them has its eaves by)
    }

    /// <summary>Every roof a cell is part of, or near enough to be made part of: a roof is one thing, begun where its first cell is.</summary>
    private void TouchRoofsNear(Cell cell)
    {
        HashSet<Cell>? seen = null;
        for (int z = cell.Z - RoofReach; z <= cell.Z + RoofReach; z++)
        {
            for (int x = cell.X - RoofReach; x <= cell.X + RoofReach; x++)
            {
                Cell near = cell with { X = x, Z = z };
                if (IsRoof(near) && (seen ??= []).Add(near))
                {
                    _changed.Add(ChunkOf(RoofFrom(near, seen)[0]));
                }
            }
        }
    }

    // ---- Roofs ----

    /// <summary>
    /// Cells of roof this near each other, in cells either way, are one roof: side by side, corner
    /// to corner, or with one cell between them - whose eaves would otherwise run into each other.
    /// </summary>
    private const int RoofReach = 2;

    private bool IsRoof(Cell cell) => _floors.TryGetValue(cell, out FloorPiece floor) && floor.Roof;

    /// <summary>
    /// The cells of the roof a cell of roof belongs to, the first of them first: the one furthest
    /// north, and of those the furthest west. That is the cell the roof is built with, whole.
    /// </summary>
    /// <param name="seen">If given, every cell found is added to it.</param>
    /// <param name="also">A cell to take as roof though it is not: for showing a roof as it would be with one more cell.</param>
    private List<Cell> RoofFrom(Cell cell, HashSet<Cell>? seen = null, Cell? also = null)
    {
        var cells = new List<Cell> { cell };
        var found = new HashSet<Cell> { cell };
        seen?.Add(cell);
        for (int next = 0; next < cells.Count; next++)
        {
            Cell at = cells[next];
            for (int z = at.Z - RoofReach; z <= at.Z + RoofReach; z++)
            {
                for (int x = at.X - RoofReach; x <= at.X + RoofReach; x++)
                {
                    Cell near = at with { X = x, Z = z };
                    if ((IsRoof(near) || near == also) && found.Add(near))
                    {
                        cells.Add(near);
                        seen?.Add(near);
                    }
                }
            }
        }

        int first = 0;
        for (int i = 1; i < cells.Count; i++)
        {
            if ((cells[i].Z, cells[i].X).CompareTo((cells[first].Z, cells[first].X)) < 0)
            {
                first = i;
            }
        }

        (cells[0], cells[first]) = (cells[first], cells[0]);
        return cells;
    }

    /// <summary>A roof, from its cells, as the part it is.</summary>
    private HipRoof RoofPart(List<Cell> cells)
    {
        Cell first = cells[0];
        var own = new HashSet<Cell>(cells);

        // The sides of a cell the roof has eaves on: where it ends, and a wall of the level below stands under its edge.
        RoofSides EavesOf(Cell cell)
        {
            Cell below = cell with { Level = cell.Level - 1 };
            RoofSides eaves = RoofSides.None;
            foreach ((CellSide side, RoofSides flag) in ((CellSide, RoofSides)[])[(CellSide.North, RoofSides.North), (CellSide.East, RoofSides.East), (CellSide.South, RoofSides.South), (CellSide.West, RoofSides.West)])
            {
                (int x, int z) = Outward(side);
                Cell beyond = cell with { X = cell.X + x, Z = cell.Z + z };
                if (!own.Contains(beyond) && !_floors.ContainsKey(beyond) && HoldsUp(below, side))
                {
                    eaves |= flag;
                }
            }

            return eaves;
        }

        return new HipRoof(
            Vector2.Zero, Vector2.UnitX, CellSize, LevelBase(first),
            [.. cells.Select(cell => new RoofCell(
                cell.X, cell.Z, _floors.TryGetValue(cell, out FloorPiece floor) && floor.UnderPaint >= 0 ? Paint.Colours[floor.UnderPaint] : null, EavesOf(cell)))],
            RoofTiles.Terracotta)
        {
            Drop = EavesDrop,
            Identity = ((first.X * 73856093) ^ (first.Z * 19349663) ^ (first.Level * 83492791)) | 1,
        };
    }

    /// <summary>
    /// How far below the tops of the walls the lining under a roof's eaves is (m): two courses of
    /// brick, which is where the heads of the windows are - the eaves come down to them.
    /// </summary>
    public static readonly float EavesDrop = 2f * Brickwork.StandardBrick.CourseHeight;

    /// <summary>What a roof would be with one more cell: for showing a cell of roof before it is put down.</summary>
    public IReadOnlyList<Part> PreviewRoof(Cell cell) => [RoofPart(RoofFrom(cell, also: cell))];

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
            _stairs.Clear();
            _doors.Clear();
            _windowPaints.Clear();
            _linings.Clear();
            _skirtings.Clear();
            _cornices.Clear();
            _swinging.Clear();
            _grounds.Clear();
            GroundsChanged();
            Version++;
        }
    }

    /// <summary>Marks every chunk that has anything in it as changed.</summary>
    private void MarkAllChanged()
    {
        _changed.UnionWith(_floors.Keys.Select(ChunkOf));
        _changed.UnionWith(_walls.Keys.Select(wall => ChunkOf(wall.Cell)));
        _changed.UnionWith(_piers.Keys.Select(ChunkOf));
        _changed.UnionWith(_stairs.Keys.Select(ChunkOf));
        foreach (int level in _floors.Keys.Concat(_piers.Keys).Concat(_stairs.Keys).Concat(_walls.Keys.Select(wall => wall.Cell)).Select(cell => cell.Level))
        {
            TopLevel = Math.Max(TopLevel, level);
        }
    }

    /// <summary>Height a wall on a cell stands at (m): on the cell's slab if it has one, otherwise where its level begins - the ground, for level 0.</summary>
    public float StandingHeight(Cell cell) =>
        LevelBase(cell) + (FloorAt(cell, out FloorPiece floor) && !floor.Path && !floor.Roof ? floor.Height : 0f);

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
        return MathF.Max(StandingHeight(cell), StandingHeight(cell with { X = cell.X + x, Z = cell.Z + z }));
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
        Count == 0 ? null : BuildingOf(name, _floors.Keys, _walls.Keys, _piers.Keys, _stairs.Keys);

    /// <summary>
    /// What is built in one chunk of the plan - on every level of it - as a building: every floor,
    /// wall, pier and stair that begins there. (A row of floor begins at its western end and a wall at its western, or
    /// northern: each is whole in the chunk it begins in, however far it runs on.) Null if nothing
    /// begins there. The buildings of all a plan's chunks together are the plan, and fit: what is
    /// built from one chunk does not depend on which others have been made.
    /// </summary>
    public Building? ToBuilding(Chunk chunk, string name = "Built by hand")
    {
        var floors = new List<Cell>();
        var walls = new List<(Cell, CellSide)>();
        var piers = new List<Cell>();
        var stairs = new List<Cell>();
        for (int level = 0; level <= TopLevel; level++)
        for (int z = chunk.Z * ChunkCells; z < (chunk.Z + 1) * ChunkCells; z++)
        {
            for (int x = chunk.X * ChunkCells; x < (chunk.X + 1) * ChunkCells; x++)
            {
                var cell = new Cell(x, z, level);
                if (_stairs.ContainsKey(cell))
                {
                    stairs.Add(cell);
                }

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

        return BuildingOf(name, floors, walls, piers, stairs);
    }

    /// <summary>The floors, walls and piers that begin with any of the given pieces, as a building; null if there are none.</summary>
    private Building? BuildingOf(
        string name, IEnumerable<Cell> floors, IEnumerable<(Cell Cell, CellSide Side)> walls, IEnumerable<Cell> piers, IEnumerable<Cell> stairs)
    {
        var parts = new List<Part>();

        // Every row of floors that touch is one slab; all slabs of a height are one pour. (A row
        // goes on only as far as the same lies beyond both its sides: see RowGoesOn.)
        HashSet<Cell>? roofed = null;
        foreach (Cell cell in floors)
        {
            FloorPiece floor = _floors[cell];
            if (floor.Roof)
            {
                // A roof is one part however many cells it has, made with its first cell.
                if ((roofed ??= []).Add(cell))
                {
                    List<Cell> roof = RoofFrom(cell, roofed);
                    if (roof[0] == cell)
                    {
                        parts.Add(RoofPart(roof));
                    }
                    else
                    {
                        roofed.Remove(roof[0]);   // (its first cell may be among these floors still to come: let it be met)
                    }
                }

                continue;
            }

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

        foreach (Cell cell in stairs)
        {
            AddStair(cell, _stairs[cell], parts);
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
        Cell beyond = cell with { X = cell.X + east, Z = cell.Z + south };
        if (_floors.TryGetValue(beyond, out FloorPiece there))
        {
            return there.SameSlab(floor) ? Beyond.More : Beyond.Other;   // the same slab, whatever either is painted
        }

        return cell.Level == 0 && AlsoPaved?.Invoke(beyond) == true ? Beyond.More : Beyond.Ground;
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
    private Slab FloorPart(Cell first, int cells, FloorPiece floor, SlabEdges ground, SlabEdges joined)
    {
        // A slab's corner is its front's left one, and its front faces south.
        Vector2 corner = new Vector2(first.X, first.Z + 1) * CellSize;
        float length = cells * CellSize;
        float width = CellSize;
        Paint? top = floor.TopPaint >= 0 ? Paint.Colours[floor.TopPaint] : null;
        Paint? under = floor.UnderPaint >= 0 ? Paint.Colours[floor.UnderPaint] : null;
        FloorCovering? covering = FloorCovering.Numbered(floor.Covering);
        if (floor.Path && first.Level == 0)
        {
            return new Slab(corner, Vector2.UnitX, length, width, floor.Height, PathConcrete)
            {
                PatternStart = new Vector2(corner.X, -corner.Y),
                GroundAt = ground,
                JoinedAt = joined,
                Pour = PourOf(floor, first.Level),
                Base = LevelBase(first),
                TopPaint = top,
            };
        }

        // The slab of a house - on the ground, or a level up on the tops of walls: a little larger
        // than its cells wherever it does not go on, to reach the outer faces of the walls there.
        float west = joined.HasFlag(SlabEdges.Left) ? 0f : UnderWall;
        float east = joined.HasFlag(SlabEdges.Right) ? 0f : UnderWall;
        float south = joined.HasFlag(SlabEdges.Front) ? 0f : UnderWall;
        float north = joined.HasFlag(SlabEdges.Back) ? 0f : UnderWall;
        corner += new Vector2(-west, south);
        return new Slab(corner, Vector2.UnitX, length + west + east, width + south + north, floor.Height, Concrete.InOnePiece)
        {
            PatternStart = new Vector2(corner.X, -corner.Y),
            GroundAt = SlabEdges.None,
            Pour = PourOf(floor, first.Level),
            Base = LevelBase(first),
            TopPaint = top,
            UnderPaint = under,

            // (What is laid on it covers its cells and no more: not the part that reaches under the walls.)
            Covering = covering,
            CoveringInset = new Vector4(west, south, east, north),
        };
    }

    /// <summary>
    /// A piece of stair as the part it is: four steps as wide as the cell, cast in the concrete
    /// of a house's slab. The first piece of a flight stands on its slab; the last is a little
    /// short, where the slab it arrives at reaches over the line of the grid.
    /// </summary>
    private void AddStair(Cell cell, StairPiece stair, List<Part> parts)
    {
        (int east, int south) = Outward(stair.Rises);
        Vector2 climbs = new(east, south), right = new(-south, east);
        Vector2 middle = new Vector2(cell.X + 0.5f, cell.Z + 0.5f) * CellSize;
        parts.Add(new Steps(
            middle - (climbs + right) * (0.5f * CellSize), climbs, CellSize, StairFoot(cell, stair), StairSteps, CellSize / StairSteps,
            StairRise / StairSteps, Concrete.InOnePiece)
        {
            OnFloor = stair.Quarter == 0,
            TopCut = stair.Quarter == 3 ? UnderWall : 0f,
            Run = stair.Quarter * CellSize,
            Pour = 9001,
            TopPaint = stair.TopPaint >= 0 ? Paint.Colours[stair.TopPaint] : null,
            UnderPaint = stair.UnderPaint >= 0 ? Paint.Colours[stair.UnderPaint] : null,
            Covering = FloorCovering.Numbered(stair.Covering),
        });
    }

    /// <summary>All floors of a kind and a height are one pour.</summary>
    private static int PourOf(FloorPiece floor, int level) => 1 + (int)MathF.Round(floor.Height * 1000f) * 2 + (floor.Path ? 1 : 0) + level * 4000;

    private Pier PierPart(Cell cell, PierPiece pier)
    {
        Brickwork brick = Brickwork.Kinds[pier.Brick].Brickwork;
        float size = brick.Coursing.Run(3);
        Vector2 corner = new Vector2(cell.X, cell.Z) * CellSize + new Vector2(-0.5f * size, 0.5f * size);
        return new Pier(corner, Vector2.UnitX, size, size, pier.Height, brick)
        {
            Identity = ((cell.X * 73856093) ^ (cell.Z * 19349663)) | 1,
            Base = LevelBase(cell),
        };
    }

    // ---- Keeping a plan ----

    /// <summary>The plan as text, a line to a piece.</summary>
    public string ToText()
    {
        // A piece above the ground says its level last; one on the ground says nothing, as it always did.
        static string Up(Cell cell) => cell.Level != 0 ? $" {cell.Level}" : "";

        var text = new System.Text.StringBuilder();
        CultureInfo plain = CultureInfo.InvariantCulture;
        foreach ((Cell cell, FloorPiece floor) in _floors.OrderBy(f => (f.Key.Z, f.Key.X)))
        {
            // (What is laid on it comes last, and only if anything is.)
            bool more = cell.Level != 0 || floor.TopPaint >= 0 || floor.UnderPaint >= 0 || floor.Covering >= 0;
            string laid = floor.Covering >= 0 ? $" {floor.Covering}" : "";
            text.AppendLine(string.Create(plain, $"floor {cell.X} {cell.Z} {floor.Height} {(floor.Roof ? "roof" : floor.Path ? "path" : "slab")}{(more ? $" {cell.Level} {floor.TopPaint} {floor.UnderPaint}{laid}" : "")}"));
        }

        foreach (((Cell cell, CellSide side), WallPiece wall) in _walls.OrderBy(w => (w.Key.Cell.Z, w.Key.Cell.X, w.Key.Side)))
        {
            text.AppendLine(string.Create(plain, $"wall {cell.X} {cell.Z} {side} {wall.Brick} {wall.Height} {wall.Opening}{Up(cell)}"));
        }

        foreach ((Cell cell, PierPiece pier) in _piers.OrderBy(p => (p.Key.Z, p.Key.X)))
        {
            text.AppendLine(string.Create(plain, $"pier {cell.X} {cell.Z} {pier.Brick} {pier.Height}{Up(cell)}"));
        }

        foreach ((Cell cell, StairPiece stair) in _stairs.OrderBy(s => (s.Key.Level, s.Key.Z, s.Key.X)))
        {
            string paints = stair.TopPaint >= 0 || stair.UnderPaint >= 0 || stair.Covering >= 0
                ? $" {stair.TopPaint} {stair.UnderPaint}{(stair.Covering >= 0 ? $" {stair.Covering}" : "")}"
                : "";
            text.AppendLine(string.Create(plain, $"stair {cell.X} {cell.Z} {cell.Level} {stair.Rises} {stair.Quarter}{paints}"));
        }

        foreach (((Cell cell, CellSide side), DoorPiece door) in _doors.OrderBy(d => (d.Key.Cell.Z, d.Key.Cell.X, d.Key.Side)))
        {
            text.AppendLine(string.Create(plain, $"door {cell.X} {cell.Z} {side} {door.Paint} {door.Trim} {(door.OpensOutward ? "out" : "in")} {(door.Open ? "open" : "shut")}{Up(cell)}"));
        }

        foreach (((Cell cell, CellSide side), int paint) in _windowPaints.OrderBy(w => (w.Key.Cell.Z, w.Key.Cell.X, w.Key.Side)))
        {
            text.AppendLine(string.Create(plain, $"window {cell.X} {cell.Z} {side} {paint}{Up(cell)}"));
        }

        foreach ((WallFace face, int paint) in _linings.OrderBy(l => (l.Key.Cell.Z, l.Key.Cell.X, l.Key.Side, l.Key.Outward)))
        {
            text.AppendLine(string.Create(plain, $"lining {face.Cell.X} {face.Cell.Z} {face.Side} {(face.Outward ? "out" : "in")} {paint}{Up(face.Cell)}"));
        }

        foreach ((WallFace face, int paint) in _skirtings.OrderBy(k => (k.Key.Cell.Z, k.Key.Cell.X, k.Key.Side, k.Key.Outward)))
        {
            text.AppendLine(string.Create(plain, $"skirting {face.Cell.X} {face.Cell.Z} {face.Side} {(face.Outward ? "out" : "in")} {paint}{Up(face.Cell)}"));
        }

        foreach ((WallFace face, int paint) in _cornices.OrderBy(k => (k.Key.Cell.Z, k.Key.Cell.X, k.Key.Side, k.Key.Outward)))
        {
            text.AppendLine(string.Create(plain, $"cornice {face.Cell.X} {face.Cell.Z} {face.Side} {(face.Outward ? "out" : "in")} {paint}{Up(face.Cell)}"));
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
                // The level of a piece is the word after its others, if there is one.
                int LevelAt(int word) => words.Length > word ? int.Parse(words[word], plain) : 0;
                var cell = new Cell(int.Parse(words[1], plain), int.Parse(words[2], plain), words[0] switch
                {
                    "floor" or "pier" => LevelAt(5),
                    "wall" => LevelAt(7),
                    "door" => LevelAt(8),
                    "lining" or "skirting" or "cornice" => LevelAt(6),
                    "window" => LevelAt(5),
                    "stair" => LevelAt(3),
                    _ => 0,
                });
                switch (words[0])
                {
                    case "floor":
                        plan._floors[cell] = new FloorPiece(
                            float.Parse(words[3], plain), words[4] == "path", words.Length > 6 ? int.Parse(words[6], plain) : -1, words.Length > 7 ? int.Parse(words[7], plain) : -1,
                            Roof: words[4] == "roof",
                            Covering: words.Length > 8 ? Math.Clamp(int.Parse(words[8], plain), -1, Finishes.FloorCovering.All.Count - 1) : -1);
                        break;
                    case "stair":
                        plan._stairs[cell] = new StairPiece(
                            Enum.Parse<CellSide>(words[4]), Math.Clamp(int.Parse(words[5], plain), 0, 3),
                            words.Length > 6 ? Math.Clamp(int.Parse(words[6], plain), -1, Finishes.Paint.Colours.Count - 1) : -1,
                            words.Length > 7 ? Math.Clamp(int.Parse(words[7], plain), -1, Finishes.Paint.Colours.Count - 1) : -1,
                            words.Length > 8 ? Math.Clamp(int.Parse(words[8], plain), -1, Finishes.FloorCovering.All.Count - 1) : -1);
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
                    case "window":
                        plan._windowPaints[Edge(cell, Enum.Parse<CellSide>(words[3]))] = Math.Clamp(int.Parse(words[4], plain), 0, Finishes.Paint.Colours.Count - 1);
                        break;
                    case "lining" or "skirting" or "cornice":
                        (Cell named, CellSide by) = Edge(cell, Enum.Parse<CellSide>(words[3]));
                        var face = new WallFace(named, by, words[4] == "out");
                        int with = int.Parse(words[5], plain);
                        _ = words[0] == "lining" ? plan.SetLining(face, with) : words[0] == "skirting" ? plan.SetSkirting(face, with) : plan.SetCornice(face, with);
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
