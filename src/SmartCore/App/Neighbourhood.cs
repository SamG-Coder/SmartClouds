using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Build;
using SmartBuildings.Finishes;
using SmartBuildings.Slabs;
using SmartBuildings.Structure;
using SmartRoads.Road;

namespace SmartCore.App;

/// <summary>
/// What is built around the street to begin with. A neighbourhood is mostly a plan on the grid
/// that build mode builds on (<see cref="GridPlan"/>): its houses, fences and paths are made of
/// the very pieces the player has, stand on the same grid, and can be added to or taken apart
/// like anything built by hand. It may also have buildings that merely stand there
/// (<see cref="Standing"/>) - things the grid's pieces cannot make.
/// <para>
/// The buildings module knows nothing of streets; this is where the two meet. The street's
/// footpaths lie on lines of the grid, so that a path laid up to one meets it edge to edge.
/// </para>
/// </summary>
/// <param name="Standing">Buildings that are there and stay as they are.</param>
/// <param name="Start">Makes the plan the neighbourhood starts with: a new one each time, since plans change.</param>
internal sealed record Neighbourhood(string Name, IReadOnlyList<Building> Standing, Func<GridPlan> Start)
{
    // Kinds of brick, by their number in Brickwork.Kinds.
    private const int Buff = 0, Red = 1, Brown = 2, Cream = 3;

    private const float HouseWall = 2.57f;
    private const float FenceWall = 0.6f;
    private const float FencePier = 0.78f;
    private const float SlabHeight = 0.15f;
    private const float PathHeight = 0.02f;

    /// <summary>Width of a plot along the street, in cells.</summary>
    private const int PlotCells = 15;

    /// <summary>Brick houses with front fences along the far side of the street, and a house with a garden wall on this side.</summary>
    public static Neighbourhood Street { get; } = new("Street", [], () => AlongTheStreet(RoadLayout.Street));

    /// <summary>A few pieces of brickwork by themselves, a step from where the camera starts: every kind of brick and every bond, for looking at.</summary>
    public static Neighbourhood Yard { get; } = new("Yard", [.. SamplePieces()], () => new GridPlan());

    /// <summary>
    /// One wall on a slab, a step from the camera, fitted out: a door in its frame with architraves
    /// and a handle, the wall lined and painted on both sides, a skirting along its foot. For
    /// looking at the joinery close up, from the outside (the south) and the inside - and the same
    /// again further east, turned round, so that either face can be seen in the sun.
    /// </summary>
    public static Neighbourhood Joinery { get; } = new(
        "Joinery", [FittedWall(), FittedWall().Placed(new Vector2(9f, 6f), 180f)], () => new GridPlan());

    public static IReadOnlyList<Neighbourhood> All { get; } = [Street, Yard, Joinery];

    public static Neighbourhood? Find(string name) =>
        All.FirstOrDefault(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static GridPlan AlongTheStreet(RoadLayout street)
    {
        var plan = new GridPlan();

        // The lines of the grid the street's footpaths end on, on the far side (north, -z) and on this side.
        int farEdge = Line(street.Point.Y - street.PathStart - street.PathWidth);
        int nearEdge = Line(street.Point.Y + street.PathStart + street.PathWidth);

        // The far side: a fence one cell back from the footpath, and the houses four cells behind
        // it, fronts facing south towards the street.
        int fence = farEdge - 1;
        int front = fence - 4;
        (int West, int Brick, bool Ell)[] plots = [(-32, Buff, false), (-17, Brown, true), (-2, Red, false), (13, Cream, true)];
        foreach ((int west, int brick, bool ell) in plots)
        {
            int gate;
            if (ell)
            {
                // A wing that comes forward on the left, four cells by two; the door in the front beside it.
                int x = west + 2;
                var cells = Cells(x, front - 8, 10, 6);
                cells.UnionWith(Cells(x, front - 2, 4, 2));
                gate = x + 4;
                House(plan, cells, brick, (cell, side) => side switch
                {
                    CellSide.South when cell == new Cell(gate, front - 3) => WallOpening.Door,
                    CellSide.South when cell.Z == front - 3 && cell.X is var c && (c == x + 6 || c == x + 7) => WallOpening.Window,
                    CellSide.South when cell.Z == front - 1 && (cell.X == x + 1 || cell.X == x + 2) => WallOpening.Window,
                    CellSide.East when cell.Z == front - 7 || cell.Z == front - 5 => WallOpening.Window,
                    CellSide.North when cell.X == x + 5 => WallOpening.Door,
                    CellSide.North when cell.X == x + 2 || cell.X == x + 7 => WallOpening.Window,
                    CellSide.West when cell.Z == front - 7 || cell.Z == front - 4 => WallOpening.Window,
                    _ => WallOpening.None,
                });
                Path(plan, gate, front - 2, farEdge);
            }
            else
            {
                // Four walls, eight cells by six: a door between two pairs of windows at the front.
                int x = west + 3;
                gate = x + 3;
                House(plan, Cells(x, front - 6, 8, 6), brick, (cell, side) => side switch
                {
                    CellSide.South when cell.X == gate => WallOpening.Door,
                    CellSide.South when cell.X - x is 1 or 2 or 5 or 6 => WallOpening.Window,
                    CellSide.East when cell.Z == front - 5 || cell.Z == front - 3 => WallOpening.Window,
                    CellSide.North when cell.X == gate => WallOpening.Door,
                    CellSide.North when cell.X - x is 1 or 6 => WallOpening.Window,
                    CellSide.West when cell.Z == front - 4 => WallOpening.Window,
                    _ => WallOpening.None,
                });
                Path(plan, gate, front, farEdge);
            }

            // The front fence: a low wall along the south side of the row of cells behind the line,
            // a pier every other cell, and a gateway in line with the front door.
            for (int x = west; x < west + PlotCells; x++)
            {
                if (x != gate)
                {
                    plan.Set(new Cell(x, fence - 1), CellSide.South, new WallPiece(brick, FenceWall, WallOpening.None));
                }

                if ((x - west) % 2 == 0 || x == gate || x == gate + 1)
                {
                    plan.Set(new Cell(x, fence), new PierPiece(brick, FencePier));
                }
            }
        }

        // This side: the house the lawn belongs to, behind where the camera starts and facing the
        // street, a wing coming forward on its east; a path two cells wide from its door to the
        // footpath, through where the camera stands; and a garden wall along the east of the lawn.
        var home = Cells(-5, 9, 10, 6);
        home.UnionWith(Cells(1, 7, 4, 2));
        House(plan, home, Buff, (cell, side) => side switch
        {
            CellSide.North when cell == new Cell(0, 9) => WallOpening.Door,
            CellSide.North when cell.Z == 9 && (cell.X == -3 || cell.X == -2) => WallOpening.Window,
            CellSide.North when cell.Z == 7 && (cell.X == 2 || cell.X == 3) => WallOpening.Window,
            CellSide.West when cell.Z == 11 || cell.Z == 13 => WallOpening.Window,
            CellSide.South when cell.X == 0 => WallOpening.Door,
            CellSide.South when cell.X == -3 || cell.X == 3 => WallOpening.Window,
            CellSide.East when cell.Z == 10 || cell.Z == 12 => WallOpening.Window,
            _ => WallOpening.None,
        });
        Path(plan, -1, nearEdge, 9);
        Path(plan, 0, nearEdge, 9);

        for (int z = nearEdge + 1; z <= 15; z++)
        {
            plan.Set(new Cell(7, z), CellSide.East, new WallPiece(Buff, 1.2f, WallOpening.None));
            if ((z - nearEdge) % 2 == 1)
            {
                plan.Set(new Cell(8, z), new PierPiece(Buff, 1.38f));
            }
        }

        plan.Set(new Cell(8, 16), new PierPiece(Buff, 1.38f));
        return plan;
    }

    /// <summary>The line of the grid nearest a distance (m): its number.</summary>
    private static int Line(float metres) => (int)MathF.Round(metres / GridPlan.CellSize);

    /// <summary>
    /// True for a cell one of the street's own footpaths lies on: paved already, though not by
    /// anything on the grid. A path built up to such a cell meets the footpath as it would more path.
    /// </summary>
    public static bool UnderFootpath(Cell cell)
    {
        RoadLayout street = RoadLayout.Street;
        return street.HasPaths
            && (cell.Z == Line(street.Point.Y - street.PathStart - street.PathWidth) || cell.Z == Line(street.Point.Y + street.PathStart));
    }

    /// <summary>The cells of a rectangle: so many east from a cell and so many south.</summary>
    private static HashSet<Cell> Cells(int west, int north, int wide, int deep)
    {
        var cells = new HashSet<Cell>();
        for (int z = north; z < north + deep; z++)
        {
            for (int x = west; x < west + wide; x++)
            {
                cells.Add(new Cell(x, z));
            }
        }

        return cells;
    }

    /// <summary>A house over a set of cells: a floor in every cell, and a wall along every side of a cell that has no cell of the house beyond it.</summary>
    /// <param name="openings">What each piece of wall has in it.</param>
    private static void House(GridPlan plan, HashSet<Cell> cells, int brick, Func<Cell, CellSide, WallOpening> openings)
    {
        foreach (Cell cell in cells)
        {
            plan.Set(cell, new FloorPiece(SlabHeight, Path: false));
            foreach (CellSide side in Enum.GetValues<CellSide>())
            {
                (int x, int z) = GridPlan.Outward(side);
                if (!cells.Contains(new Cell(cell.X + x, cell.Z + z)))
                {
                    plan.Set(cell, side, new WallPiece(brick, HouseWall, openings(cell, side)));
                }
            }
        }

        // A tiled roof over all of it: the cells over the walls first, which it rests on, then the rest, each beside roof that is there.
        var roof = new FloorPiece(SlabHeight, Path: false, Roof: true);
        for (bool laid = true; laid;)
        {
            laid = false;
            foreach (Cell cell in cells)
            {
                Cell over = cell with { Level = 1 };
                laid |= !plan.Floors.ContainsKey(over) && plan.Set(over, roof);
            }
        }
    }

    /// <summary>A path one cell wide in a column of cells, from one row to just short of another.</summary>
    private static void Path(GridPlan plan, int column, int fromRow, int toRow)
    {
        for (int z = Math.Min(fromRow, toRow); z < Math.Max(fromRow, toRow); z++)
        {
            plan.Set(new Cell(column, z), new FloorPiece(PathHeight, Path: true));
        }
    }

    /// <summary>What the grid's pieces cannot make: walls a whole brick thick in every bond, a block with a window in it. Set out on the grid's lines all the same.</summary>
    private static IEnumerable<Building> SamplePieces()
    {
        const float Step = GridPlan.CellSize;
        Brickwork brickwork = Brickwork.Buff;

        // A block of four walls with an opening in one, so that some wall faces every way.
        yield return new BuildingPlan("Sample walls", brickwork)
            .Outline(1.9f, new(0f, 0f), new(2 * Step, 0f), new(2 * Step, -2 * Step), new(0f, -2 * Step))
            .Window(side: 0, at: 0.72f, width: 0.96f, sill: 0.6f, height: 0.7f)
            .Build()
            .Placed(new Vector2(-Step, -Step));

        yield return new BuildingPlan("Sample pier and wall", brickwork)
            .Pier(new Vector2(3 * Step, -Step), Vector2.UnitX, height: 1.6f)
            .Wall(new Vector2(4 * Step, -Step), new Vector2(6 * Step, -Step), height: 1.2f)
            .Fence(new Vector2(-5 * Step, -Step), new Vector2(-2 * Step, -Step), height: 0.9f, pierHeight: 1.1f, bay: 1.56f)
            .Build();

        // The same bricks in the other bonds, in walls a whole brick thick: a row to the east.
        Bond[] bonds = [Bond.English, Bond.Flemish, Bond.Header, Bond.EnglishGarden, Bond.FlemishGarden, Bond.Monk, Bond.Stack];
        for (int i = 0; i < bonds.Length; i++)
        {
            float west = (7 + 2 * i) * Step;
            yield return new BuildingPlan($"Sample of {bonds[i]} bond", brickwork.In(bonds[i]))
                .Wall(new Vector2(west, -Step), new Vector2(west + 1.92f, -Step), height: 1.2f, unitsThick: 2)
                .Build();
        }

        // And every kind of brick there is, in a row behind where the camera starts, facing it.
        for (int i = 0; i < Brickwork.Kinds.Count; i++)
        {
            float east = (5 - 2 * i) * Step;
            yield return new BuildingPlan($"Sample of {Brickwork.Kinds[i].Name} brick", Brickwork.Kinds[i].Brickwork)
                .Wall(new Vector2(east, 2 * Step), new Vector2(east - 1.92f, 2 * Step), height: 1.4f, unitsThick: 2)
                .Build();
        }
    }

    private static Building FittedWall()
    {
        Brickwork brick = Brickwork.Buff;
        Coursing coursing = brick.Coursing;
        const float Floor = 0.15f, Length = 3.71f, DoorAt = 1.31f, DoorWidth = 1.09f;
        float doorHeight = coursing.Bed(coursing.CoursesIn(2.06f));
        Vector2 start = new(-1.3f, 3.0f);
        Vector2 east = Vector2.UnitX;
        Paint walls = Paint.WallBeige;
        var parts = new List<Part>
        {
            new Slab(new Vector2(-1.6f, 4.7f), east, 4.31f, 3.4f, Floor, Concrete.InOnePiece) { GroundAt = SlabEdges.None },
            new Wall(start, start + east * Length, coursing.Top(coursing.CoursesIn(2.57f)), brick)
            {
                Base = Floor,
                Openings = [new Opening(DoorAt, DoorWidth, 0f, doorHeight)],
                FrontLinings = [new WallLining(0f, Length, walls)],
                BackLinings = [new WallLining(0f, Length, walls)],
            },
        };

        // The door opens to the north; its bolection side faces south. Skirtings either side of it, on both faces.
        Vector3 foot = new(start.X + DoorAt, Floor, start.Y);
        parts.AddRange(SmartBuildings.Finishes.Joinery.Door(foot, east, DoorWidth, doorHeight, coursing.UnitWidth, new DoorFit(1, Paint.TrimWhite, Paint.TrimWhite, HingedAtEnd: true, Identity: 1)));
        float reach = SmartBuildings.Finishes.Joinery.ArchitraveReach;
        Vector3 front = new(start.X, Floor, start.Y);
        Vector3 back = new(start.X + Length, Floor, start.Y - coursing.UnitWidth);
        parts.Add(SmartBuildings.Finishes.Joinery.Skirting(front, east, DoorAt - reach, Paint.TrimWhite, 2));
        parts.Add(SmartBuildings.Finishes.Joinery.Skirting(front + new Vector3(DoorAt + DoorWidth + reach, 0f, 0f), east, Length - DoorAt - DoorWidth - reach, Paint.TrimWhite, 3));
        parts.Add(SmartBuildings.Finishes.Joinery.Skirting(back, -east, Length - DoorAt - DoorWidth - reach, Paint.TrimWhite, 4));
        parts.Add(SmartBuildings.Finishes.Joinery.Skirting(back - new Vector3(Length - DoorAt + reach, 0f, 0f), -east, DoorAt - reach, Paint.TrimWhite, 5));
        return new Building("A fitted wall", parts);
    }
}
