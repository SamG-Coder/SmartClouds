using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Structure;

namespace SmartBuildings.Build;

/// <summary>Where on the grid a piece goes: a cell, for a piece of wall which side of it, and for what is put on a wall which face.</summary>
public readonly record struct BuildSpot(Cell Cell, CellSide Side = CellSide.South, bool Outward = false)
{
    /// <summary>The face of a piece of wall the spot names.</summary>
    public WallFace Face => new(Cell, Side, Outward);
}

/// <summary>What is aimed at, building: where the builder stands and looks, and the spot of ground that look comes down on.</summary>
/// <param name="Eye">Where the builder's eye is (m).</param>
/// <param name="Look">The way it looks: a unit vector.</param>
/// <param name="Ground">The spot of ground looked at, or the furthest that can be reached that way (x, z).</param>
/// <param name="Reach">How far away a piece can be put down (m).</param>
/// <param name="Turned">True to take the other of two places there are for a piece that <see cref="BuildPiece.Turns"/>.</param>
public readonly record struct BuildAim(Vector3 Eye, Vector3 Look, Vector2 Ground, float Reach, bool Turned = false);

/// <summary>
/// One kind of piece that can be put down in build mode: a floor, a wall, a wall with a door in
/// it, a pier, a skirting. A piece says where it would go for what is aimed at, how much room it
/// would take up there, what it would look like, and how to put itself into the plan and take
/// itself out again. Build mode knows nothing else about its pieces, so another kind is one more class.
/// </summary>
public abstract class BuildPiece(string name)
{
    /// <summary>What the piece is called on the build wheel.</summary>
    public string Name { get; } = name;

    /// <summary>True if the piece is built of bricks, and so comes in every kind of brick.</summary>
    public virtual bool OfBrick => true;

    /// <summary>True if there are two places for the piece wherever it is aimed, and turning it takes the other.</summary>
    public virtual bool Turns => false;

    /// <summary>Where the piece would go for what is aimed at; null if there is nowhere for it that way (a skirting, with no wall looked at).</summary>
    public abstract BuildSpot? Aim(GridPlan plan, in BuildAim aim);

    /// <summary>True if a piece of this kind is at a place already.</summary>
    public abstract bool IsThere(GridPlan plan, BuildSpot spot);

    /// <param name="brick">Which kind of brick, for pieces built of it: its number in <see cref="Brickwork.Kinds"/>.</param>
    /// <param name="aim">What was aimed at: a door opens away from whoever hangs it.</param>
    public abstract void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim);

    public abstract void Remove(GridPlan plan, BuildSpot spot);

    /// <summary>The room the piece takes up at a place: two opposite corners of a box square to the world (m).</summary>
    public abstract (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot);

    /// <summary>The piece as it would be at a place, by itself, as the parts it is made of: what is shown, half seen through, before it is put down.</summary>
    public abstract IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim);

    /// <summary>The cell a spot of ground lies in.</summary>
    protected static Cell CellAt(Vector2 spot) =>
        new((int)MathF.Floor(spot.X / GridPlan.CellSize), (int)MathF.Floor(spot.Y / GridPlan.CellSize));

    /// <summary>
    /// The piece of wall aimed at: the one looked at, if the look meets a wall within reach;
    /// otherwise the line of the grid nearest the spot of ground looked at.
    /// </summary>
    protected static BuildSpot WallAimedAt(GridPlan plan, in BuildAim aim)
    {
        if (plan.LookAt(aim.Eye, aim.Look, aim.Reach) is { } hit)
        {
            return new BuildSpot(hit.Face.Cell, hit.Face.Side, hit.Face.Outward);
        }

        Cell cell = CellAt(aim.Ground);
        Vector2 inCell = aim.Ground / GridPlan.CellSize - new Vector2(cell.X, cell.Z);
        float toWest = inCell.X, toEast = 1f - inCell.X, toNorth = inCell.Y, toSouth = 1f - inCell.Y;
        float nearest = MathF.Min(MathF.Min(toWest, toEast), MathF.Min(toNorth, toSouth));
        CellSide side = nearest == toSouth ? CellSide.South : nearest == toEast ? CellSide.East : nearest == toNorth ? CellSide.North : CellSide.West;
        WallFace face = GridPlan.FaceSeenFrom(cell, side);
        return new BuildSpot(face.Cell, face.Side, face.Outward);
    }

    /// <summary>The room a piece of wall takes up: its line from one corner of the grid to the next, half a wall's thickness either side, so high.</summary>
    protected static (Vector3 Min, Vector3 Max) RoomOfWall(GridPlan plan, BuildSpot spot, float height)
    {
        float half = 0.5f * Brickwork.StandardBrick.UnitWidth;
        Vector2 start = GridPlan.SideStart(spot.Cell, spot.Side);
        (int hx, int hz) = GridPlan.Heading(spot.Side);
        Vector2 end = start + new Vector2(hx, hz) * GridPlan.CellSize;
        Vector2 across = new Vector2(Math.Abs(hz), Math.Abs(hx)) * half;
        float standing = plan.WallBase(spot.Cell, spot.Side);
        return (new Vector3(MathF.Min(start.X, end.X) - across.X, standing, MathF.Min(start.Y, end.Y) - across.Y),
                new Vector3(MathF.Max(start.X, end.X) + across.X, standing + height, MathF.Max(start.Y, end.Y) + across.Y));
    }
}

/// <summary>A floor: the slab of a house, or a path.</summary>
public sealed class FloorBuild(string name, float height, bool path) : BuildPiece(name)
{
    public override bool OfBrick => false;

    public override BuildSpot? Aim(GridPlan plan, in BuildAim aim) => new BuildSpot(CellAt(aim.Ground));

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.Floors.ContainsKey(spot.Cell);

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => plan.Set(spot.Cell, new FloorPiece(height, path));

    public override void Remove(GridPlan plan, BuildSpot spot) => plan.RemoveFloor(spot.Cell);

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => [plan.Preview(spot.Cell, new FloorPiece(height, path))];

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        Vector2 corner = new Vector2(spot.Cell.X, spot.Cell.Z) * GridPlan.CellSize;
        return (new Vector3(corner.X, 0f, corner.Y),
                new Vector3(corner.X + GridPlan.CellSize, MathF.Max(height, 0.03f), corner.Y + GridPlan.CellSize));
    }
}

/// <summary>
/// A piece of wall on the line along one side of a cell, from one corner of the grid to the next:
/// plain, or with a doorway or a window opening in it. Aimed at a piece of wall that stands, it
/// takes that one's place: a window is cut into a wall by looking at the wall.
/// </summary>
public class WallBuild(string name, float height, WallOpening opening) : BuildPiece(name)
{
    protected float Height { get; } = height;

    public override BuildSpot? Aim(GridPlan plan, in BuildAim aim) => WallAimedAt(plan, in aim) with { Outward = false };

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.TryGetWall(spot.Cell, spot.Side, out _);

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) =>
        plan.Set(spot.Cell, spot.Side, new WallPiece(brick, Height, opening));

    public override void Remove(GridPlan plan, BuildSpot spot) => plan.RemoveWall(spot.Cell, spot.Side);

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) =>
        [GridWalls.Preview(plan, spot.Cell, spot.Side, new WallPiece(brick, Height, opening))];

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot) => RoomOfWall(plan, spot, Height);
}

/// <summary>
/// A door: a piece of wall with a doorway in it and a door hung in the doorway, in its frame.
/// Aimed at a piece of wall that stands, the door goes into that wall, whatever it is built of.
/// It opens away from whoever hangs it. Taking it up takes the door, and leaves the doorway.
/// </summary>
public sealed class DoorBuild(string name, float height) : WallBuild(name, height, WallOpening.Door)
{
    public override BuildSpot? Aim(GridPlan plan, in BuildAim aim)
    {
        // The side the builder stands on is the side the door will not open to.
        BuildSpot spot = WallAimedAt(plan, in aim);
        (int x, int z) = GridPlan.Outward(spot.Side);
        Vector2 line = GridPlan.SideStart(spot.Cell, spot.Side);
        bool fromOutward = (aim.Eye.X - line.X) * x + (aim.Eye.Z - line.Y) * z > 0f;
        return spot with { Outward = fromOutward };
    }

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.Doors.ContainsKey((spot.Cell, spot.Side));

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim)
    {
        // The wall that stands there keeps its bricks and its height; only the doorway is new.
        WallPiece wall = plan.TryGetWall(spot.Cell, spot.Side, out WallPiece there) ? there with { Opening = WallOpening.Door } : new WallPiece(brick, Height, WallOpening.Door);
        plan.Set(spot.Cell, spot.Side, wall);
        plan.SetDoor(spot.Cell, spot.Side, DoorFor(plan, spot));
    }

    public override void Remove(GridPlan plan, BuildSpot spot)
    {
        if (!plan.RemoveDoor(spot.Cell, spot.Side))
        {
            plan.RemoveWall(spot.Cell, spot.Side);
        }
    }

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim)
    {
        WallPiece wall = plan.TryGetWall(spot.Cell, spot.Side, out WallPiece there) ? there with { Opening = WallOpening.Door } : new WallPiece(brick, Height, WallOpening.Door);
        var parts = new List<Part>();
        parts.Add(GridWalls.Preview(plan, spot.Cell, spot.Side, wall, new GridWalls.Fitted(Door: DoorFor(plan, spot)), parts));
        return parts;
    }

    /// <summary>The door for a spot: like the one beside it if there is one - a pair is of a piece - otherwise white, opening away from the builder.</summary>
    private static DoorPiece DoorFor(GridPlan plan, BuildSpot spot)
    {
        (int x, int z) = GridPlan.Heading(spot.Side);
        foreach (int way in (ReadOnlySpan<int>)[-1, 1])
        {
            if (plan.Doors.TryGetValue((new Cell(spot.Cell.X + x * way, spot.Cell.Z + z * way), spot.Side), out DoorPiece beside))
            {
                return beside with { Open = false };
            }
        }

        return new DoorPiece(Paint: 0, Trim: 0, OpensOutward: !spot.Outward);
    }
}

/// <summary>
/// Something put on one face of a piece of wall that stands: its lining ("wallpaper" - the wall
/// lined and painted), or a skirting along its foot. It goes on the face that is looked at.
/// </summary>
public sealed class FinishBuild(string name, bool skirting, int paint) : BuildPiece(name)
{
    public override bool OfBrick => false;

    public override BuildSpot? Aim(GridPlan plan, in BuildAim aim) =>
        plan.LookAt(aim.Eye, aim.Look, aim.Reach) is { } hit ? new BuildSpot(hit.Face.Cell, hit.Face.Side, hit.Face.Outward) : null;

    public override bool IsThere(GridPlan plan, BuildSpot spot) => (skirting ? plan.Skirtings : plan.Linings).ContainsKey(spot.Face);

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) =>
        _ = skirting ? plan.SetSkirting(spot.Face, paint) : plan.SetLining(spot.Face, paint);

    public override void Remove(GridPlan plan, BuildSpot spot) =>
        _ = skirting ? plan.RemoveSkirting(spot.Face) : plan.RemoveLining(spot.Face);

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim)
    {
        if (!plan.TryGetWall(spot.Cell, spot.Side, out WallPiece wall))
        {
            return [];
        }

        // The piece of wall as it would be with this on it: for a lining the wall itself, lined;
        // for a skirting only the skirting.
        var fitted = new List<Part>();
        GridWalls.Fitted with = skirting
            ? new GridWalls.Fitted(SkirtedInward: spot.Outward ? -1 : paint, SkirtedOutward: spot.Outward ? paint : -1)
            : new GridWalls.Fitted(LinedInward: spot.Outward ? -1 : paint, LinedOutward: spot.Outward ? paint : -1);
        Wall lined = GridWalls.Preview(plan, spot.Cell, spot.Side, wall, with, fitted);
        return skirting ? fitted : [lined];
    }

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        float height = skirting ? Finishes.Joinery.SkirtingHeight : plan.TryGetWall(spot.Cell, spot.Side, out WallPiece wall) ? wall.Height : 0f;
        return RoomOfWall(plan, spot, height);
    }
}

/// <summary>A pier, on a corner of the grid.</summary>
public sealed class PierBuild(string name, float height) : BuildPiece(name)
{
    public override BuildSpot? Aim(GridPlan plan, in BuildAim aim) =>
        new BuildSpot(new Cell((int)MathF.Round(aim.Ground.X / GridPlan.CellSize), (int)MathF.Round(aim.Ground.Y / GridPlan.CellSize)));

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.Piers.ContainsKey(spot.Cell);

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => plan.Set(spot.Cell, new PierPiece(brick, height));

    public override void Remove(GridPlan plan, BuildSpot spot) => plan.RemovePier(spot.Cell);

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => [plan.Preview(spot.Cell, new PierPiece(brick, height))];

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        Vector2 middle = new Vector2(spot.Cell.X, spot.Cell.Z) * GridPlan.CellSize;
        float half = 0.5f * Brickwork.StandardBrick.Run(3);
        return (new Vector3(middle.X - half, 0f, middle.Y - half), new Vector3(middle.X + half, height, middle.Y + half));
    }
}
