using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Slabs;
using SmartBuildings.Structure;
using SmartEngine.Scene.Collision;
using SmartRoads.Road;

namespace SmartCore.App;

/// <summary>
/// What is built around the street: a named set of buildings, placed where the street leaves
/// room for them. The buildings module knows nothing of streets; this is where the two meet.
/// </summary>
internal sealed record Neighbourhood(string Name, Estate Estate)
{
    /// <summary>Its buildings as what a walker runs into.</summary>
    public ObstacleField Obstacles { get; } = new(Estate.Obstacles);

    /// <summary>How far behind the row of edging bricks a front fence stands (m).</summary>
    private const float FenceSetBack = 0.6f;

    /// <summary>How far behind its front fence a house stands (m).</summary>
    private const float FrontGarden = 5.4f;

    /// <summary>Width of a plot along the street (m), and of the gateway in its front fence.</summary>
    private const float PlotWidth = 18f;
    private const float Gateway = 1.2f;

    /// <summary>What garden paths are laid in: slabs as wide as the path.</summary>
    private static readonly Concrete PathSlabs = new(SlabLength: 1.2f, SlabWidth: 1.2f);

    /// <summary>Brick houses with front fences along the far side of the street, and a house with a garden wall on this side.</summary>
    public static Neighbourhood Street { get; } = new("Street", new Estate(AlongTheStreet(RoadLayout.Street)));

    /// <summary>A few pieces of brickwork by themselves, a step from where the camera starts: for looking at bricks, not houses.</summary>
    public static Neighbourhood Yard { get; } = new("Yard", new Estate(SamplePieces()));

    public static IReadOnlyList<Neighbourhood> All { get; } = [Street, Yard];

    public static Neighbourhood? Find(string name) =>
        All.FirstOrDefault(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A house of four walls: a door between two windows at the front, windows on the sides, a door and windows at the back.</summary>
    private static Building Cottage(string name, Brickwork brickwork) =>
        new BuildingPlan(name, brickwork)
            .Outline(2.6f, new(0f, 0f), new(9.6f, 0f), new(9.6f, -7.2f), new(0f, -7.2f))
            .Window(side: 0, at: 1.2f, width: 1.8f)
            .Door(side: 0, at: 4.32f, width: 0.96f)
            .Window(side: 0, at: 6.6f, width: 1.8f)
            .Window(side: 1, at: 1.44f)
            .Window(side: 1, at: 4.56f)
            .Window(side: 2, at: 1.2f)
            .Door(side: 2, at: 4.32f)
            .Window(side: 2, at: 6.96f, width: 1.44f)
            .Window(side: 3, at: 3f)
            .Floor(Concrete.InOnePiece)
            .Build();

    /// <summary>An L-shaped house: a wing that comes forward on the left, and the door in the front beside it.</summary>
    private static Building Ell(string name, Brickwork brickwork) =>
        new BuildingPlan(name, brickwork)
            .Outline(2.6f, new(0f, 0f), new(4.8f, 0f), new(4.8f, -2.4f), new(12f, -2.4f), new(12f, -9.6f), new(0f, -9.6f))
            .Window(side: 0, at: 1.44f, width: 1.8f)
            .Door(side: 2, at: 0.72f, width: 0.96f)
            .Window(side: 2, at: 3.36f, width: 2.4f)
            .Window(side: 3, at: 1.2f)
            .Window(side: 3, at: 4.56f)
            .Window(side: 4, at: 1.44f, width: 1.8f)
            .Door(side: 4, at: 5.52f)
            .Window(side: 4, at: 8.4f, width: 1.8f)
            .Window(side: 5, at: 2.4f)
            .Window(side: 5, at: 6.24f)
            .Floor(Concrete.InOnePiece)
            .Build();

    private static IEnumerable<Building> AlongTheStreet(RoadLayout street)
    {
        // The far side: north of the street (-z), fronts facing south towards it.
        float fence = street.Point.Y - (street.EdgingStart + RoadLayout.EdgingWidth + FenceSetBack);
        float front = fence - FrontGarden;
        (float West, Brickwork Brickwork, bool Ell)[] plots =
        [
            (-38f, Brickwork.Buff, false),
            (-20f, Brickwork.Buff, true),
            (-2f, Brickwork.Red, false),
            (16f, Brickwork.Buff, true),
        ];

        foreach ((float west, Brickwork brickwork, bool ell) in plots)
        {
            string name = $"{(ell ? "Ell" : "Cottage")} at {west:0}";
            Building house = ell ? Ell(name, brickwork) : Cottage(name, brickwork);
            float houseWest = west + (ell ? 3f : 4.2f);
            yield return house.Placed(new Vector2(houseWest, front));

            // The front fence, with a gateway in line with the front door, and a path from the one to the other.
            float gate = houseWest + (ell ? 5.4f : 4.2f);
            float door = front - (ell ? 2.4f : 0f);
            yield return new BuildingPlan($"Front fence at {west:0}", brickwork)
                .Fence(new Vector2(west, fence), new Vector2(gate, fence), height: 0.6f, pierHeight: 0.78f)
                .Fence(new Vector2(gate + Gateway + 0.36f, fence), new Vector2(west + PlotWidth - 0.36f, fence), height: 0.6f, pierHeight: 0.78f)
                .Slab(new Vector2(gate + 0.36f, fence + 0.2f), Vector2.UnitX, Gateway, fence + 0.2f - door, PathSlabs)
                .Build();
        }

        // This side: the house the lawn belongs to, behind where the camera starts and facing the
        // street, and the garden wall along the east of the lawn.
        yield return Ell("Home", Brickwork.Buff).Placed(new Vector2(6f, 9f), turnDegrees: 180f);
        float lawnEnd = street.Point.Y + street.EdgingStart + RoadLayout.EdgingWidth;
        yield return new BuildingPlan("Home's path", Brickwork.Buff)
            .Slab(new Vector2(-0.6f, 11.4f), Vector2.UnitX, 1.2f, 11.4f - lawnEnd, PathSlabs)
            .Build();
        float lawnEdge = street.Point.Y + street.EdgingStart + RoadLayout.EdgingWidth + 0.3f;
        yield return new BuildingPlan("Garden wall", Brickwork.Buff)
            .Fence(new Vector2(9f, lawnEdge), new Vector2(9f, 19f), height: 1.2f, pierHeight: 1.38f)
            .Build();
    }

    private static IEnumerable<Building> SamplePieces()
    {
        Brickwork brickwork = Brickwork.Buff;

        // A block of four walls with an opening in one, so that some wall faces every way.
        yield return new BuildingPlan("Sample walls", brickwork)
            .Outline(1.9f, new(0f, 0f), new(2.4f, 0f), new(2.4f, -2.4f), new(0f, -2.4f))
            .Window(side: 0, at: 0.72f, width: 0.96f, sill: 0.6f, height: 0.7f)
            .Build()
            .Placed(new Vector2(-1.2f, -1.7f));

        yield return new BuildingPlan("Sample pier and wall", brickwork)
            .Pier(new Vector2(3f, -1.7f), Vector2.UnitX, height: 1.6f)
            .Wall(new Vector2(4.2f, -1.7f), new Vector2(6.6f, -1.7f), height: 1.2f)
            .Fence(new Vector2(-6.6f, -1.7f), new Vector2(-2.4f, -1.7f), height: 0.9f, pierHeight: 1.1f, bay: 1.56f)
            .Build();

        // The same bricks in other bonds, in walls a whole brick thick.
        yield return new BuildingPlan("Sample of English bond", brickwork.In(Bond.English))
            .Wall(new Vector2(7.2f, -1.7f), new Vector2(9.6f, -1.7f), height: 1.2f, unitsThick: 2)
            .Build();
        yield return new BuildingPlan("Sample of Flemish bond", brickwork.In(Bond.Flemish))
            .Wall(new Vector2(10.2f, -1.7f), new Vector2(12.6f, -1.7f), height: 1.2f, unitsThick: 2)
            .Build();
    }
}
