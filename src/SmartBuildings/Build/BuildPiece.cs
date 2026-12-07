using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Structure;

namespace SmartBuildings.Build;

/// <summary>Where on the grid a piece goes: a cell, and for a piece of wall which side of it.</summary>
public readonly record struct BuildSpot(Cell Cell, CellSide Side = CellSide.South);

/// <summary>
/// One kind of piece that can be put down in build mode: a floor, a wall, a wall with a door in
/// it, a pier. A piece says where it would go for a spot that is aimed at, how much room it would
/// take up there, and how to put itself into the plan and take itself out again. Build mode knows
/// nothing else about its pieces, so another kind is one more class.
/// </summary>
public abstract class BuildPiece(string name)
{
    /// <summary>What the piece is called on the build wheel.</summary>
    public string Name { get; } = name;

    /// <summary>True if the piece is built of bricks, and so comes in every kind of brick.</summary>
    public virtual bool OfBrick => true;

    /// <summary>True if there are two places for the piece wherever it is aimed, and turning it takes the other.</summary>
    public virtual bool Turns => false;

    /// <summary>Where the piece would go, aiming at a spot of ground.</summary>
    /// <param name="turned">True to take the other of two places there are for it, for a piece that <see cref="Turns"/>.</param>
    public abstract BuildSpot Aim(GridPlan plan, Vector2 target, bool turned);

    /// <summary>True if a piece of this kind is at a place already.</summary>
    public abstract bool IsThere(GridPlan plan, BuildSpot spot);

    /// <param name="brick">Which kind of brick, for pieces built of it: its number in <see cref="Brickwork.Kinds"/>.</param>
    public abstract void Place(GridPlan plan, BuildSpot spot, int brick);

    public abstract void Remove(GridPlan plan, BuildSpot spot);

    /// <summary>The room the piece takes up at a place: two opposite corners of a box square to the world (m).</summary>
    public abstract (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot);

    /// <summary>The piece as it would be at a place, by itself: what is shown, half seen through, before it is put down.</summary>
    public abstract Part Preview(GridPlan plan, BuildSpot spot, int brick);

    /// <summary>The cell a spot of ground lies in.</summary>
    protected static Cell CellAt(Vector2 spot) =>
        new((int)MathF.Floor(spot.X / GridPlan.CellSize), (int)MathF.Floor(spot.Y / GridPlan.CellSize));
}

/// <summary>A floor: the slab of a house, or a path.</summary>
public sealed class FloorBuild(string name, float height, bool path) : BuildPiece(name)
{
    public override bool OfBrick => false;

    public override BuildSpot Aim(GridPlan plan, Vector2 target, bool turned) => new(CellAt(target));

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.Floors.ContainsKey(spot.Cell);

    public override void Place(GridPlan plan, BuildSpot spot, int brick) => plan.Set(spot.Cell, new FloorPiece(height, path));

    public override void Remove(GridPlan plan, BuildSpot spot) => plan.RemoveFloor(spot.Cell);

    public override Part Preview(GridPlan plan, BuildSpot spot, int brick) => plan.Preview(spot.Cell, new FloorPiece(height, path));

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        Vector2 corner = new Vector2(spot.Cell.X, spot.Cell.Z) * GridPlan.CellSize;
        return (new Vector3(corner.X, 0f, corner.Y),
                new Vector3(corner.X + GridPlan.CellSize, MathF.Max(height, 0.03f), corner.Y + GridPlan.CellSize));
    }
}

/// <summary>
/// A piece of wall on the line along one side of a cell, from one corner of the grid to the next:
/// plain, or with a doorway or a window opening in it.
/// </summary>
public sealed class WallBuild(string name, float height, WallOpening opening) : BuildPiece(name)
{
    /// <summary>Half the thickness of the wall in its outline (m): half a brick's width.</summary>
    private static readonly float HalfThickness = 0.5f * Brickwork.StandardBrick.UnitWidth;

    public override BuildSpot Aim(GridPlan plan, Vector2 target, bool turned)
    {
        // The side of the cell aimed at that is nearest the spot aimed at: the wall goes on that
        // line, and is the same wall whichever of the two cells beside the line was aimed at.
        Cell cell = CellAt(target);
        Vector2 inCell = target / GridPlan.CellSize - new Vector2(cell.X, cell.Z);
        float toWest = inCell.X, toEast = 1f - inCell.X, toNorth = inCell.Y, toSouth = 1f - inCell.Y;
        float nearest = MathF.Min(MathF.Min(toWest, toEast), MathF.Min(toNorth, toSouth));
        CellSide side = nearest == toSouth ? CellSide.South : nearest == toEast ? CellSide.East : nearest == toNorth ? CellSide.North : CellSide.West;
        (Cell named, CellSide by) = GridPlan.Edge(cell, side);
        return new BuildSpot(named, by);
    }

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.TryGetWall(spot.Cell, spot.Side, out _);

    public override void Place(GridPlan plan, BuildSpot spot, int brick) => plan.Set(spot.Cell, spot.Side, new WallPiece(brick, height, opening));

    public override void Remove(GridPlan plan, BuildSpot spot) => plan.RemoveWall(spot.Cell, spot.Side);

    public override Part Preview(GridPlan plan, BuildSpot spot, int brick) =>
        plan.Preview(spot.Cell, spot.Side, new WallPiece(brick, height, opening));

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        Vector2 start = GridPlan.SideStart(spot.Cell, spot.Side);
        (int hx, int hz) = GridPlan.Heading(spot.Side);
        Vector2 end = start + new Vector2(hx, hz) * GridPlan.CellSize;
        Vector2 across = new Vector2(Math.Abs(hz), Math.Abs(hx)) * HalfThickness;
        float standing = plan.WallBase(spot.Cell, spot.Side);
        return (new Vector3(MathF.Min(start.X, end.X) - across.X, standing, MathF.Min(start.Y, end.Y) - across.Y),
                new Vector3(MathF.Max(start.X, end.X) + across.X, standing + height, MathF.Max(start.Y, end.Y) + across.Y));
    }
}

/// <summary>A pier, on a corner of the grid.</summary>
public sealed class PierBuild(string name, float height) : BuildPiece(name)
{
    public override BuildSpot Aim(GridPlan plan, Vector2 target, bool turned) =>
        new(new Cell((int)MathF.Round(target.X / GridPlan.CellSize), (int)MathF.Round(target.Y / GridPlan.CellSize)));

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.Piers.ContainsKey(spot.Cell);

    public override void Place(GridPlan plan, BuildSpot spot, int brick) => plan.Set(spot.Cell, new PierPiece(brick, height));

    public override void Remove(GridPlan plan, BuildSpot spot) => plan.RemovePier(spot.Cell);

    public override Part Preview(GridPlan plan, BuildSpot spot, int brick) => plan.Preview(spot.Cell, new PierPiece(brick, height));

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        Vector2 middle = new Vector2(spot.Cell.X, spot.Cell.Z) * GridPlan.CellSize;
        float half = 0.5f * Brickwork.StandardBrick.Run(3);
        return (new Vector3(middle.X - half, 0f, middle.Y - half), new Vector3(middle.X + half, height, middle.Y + half));
    }
}
