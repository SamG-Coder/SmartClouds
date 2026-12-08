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

    /// <summary>Why the piece cannot be put down at a place, in a few words - a slab with nothing to rest on - or null if it can.</summary>
    public virtual string? CannotPlace(GridPlan plan, BuildSpot spot) => null;

    /// <summary>
    /// Why the piece cannot stand on the ground at a place - on land the ground under it has to be
    /// flat, at the height its building stands at (<see cref="GridPlan.GroundUnfit(Cell)"/>) - or null
    /// if it can, or does not stand on the ground.
    /// </summary>
    public virtual string? NotOnFlatGround(GridPlan plan, BuildSpot spot) => null;

    /// <summary>Why the piece cannot be put down at a place, for whatever reason, or null if it can.</summary>
    public string? Refusal(GridPlan plan, BuildSpot spot) => CannotPlace(plan, spot) ?? NotOnFlatGround(plan, spot);

    /// <summary>Why the piece that is at a place cannot be taken up - something rests on it - or null if it can.</summary>
    public virtual string? CannotRemove(GridPlan plan, BuildSpot spot) => null;

    /// <summary>The room the piece takes up at a place: two opposite corners of a box square to the world (m).</summary>
    public abstract (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot);

    /// <summary>The piece as it would be at a place, by itself, as the parts it is made of: what is shown, half seen through, before it is put down.</summary>
    public abstract IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim);

    /// <summary>The cell a spot lies in, on a level.</summary>
    protected static Cell CellAt(Vector2 spot, int level = 0) =>
        new((int)MathF.Floor(spot.X / GridPlan.CellSize), (int)MathF.Floor(spot.Y / GridPlan.CellSize), level);

    /// <summary>
    /// Where the look comes down, for a piece that goes on a floor: on the first level along the
    /// line of sight where the cell will do, otherwise on the ground (<see cref="GridPlan.GroundLookedAt"/>).
    /// </summary>
    protected static Cell CellLookedAt(GridPlan plan, in BuildAim aim, Func<Cell, bool> willDo)
    {
        (Vector2 spot, int level) = plan.GroundLookedAt(aim.Eye, aim.Look, aim.Reach, aim.Ground, willDo);
        return CellAt(spot, level);
    }

    /// <summary>
    /// The piece of wall aimed at: the one looked at, if the look meets a wall within reach;
    /// otherwise the line of the grid nearest the spot of ground looked at.
    /// </summary>
    protected static BuildSpot WallAimedAt(GridPlan plan, in BuildAim aim)
    {
        // A wall that is looked at - unless a floor is in the way of it.
        if (plan.LookAt(aim.Eye, aim.Look, aim.Reach) is { } hit
            && !(plan.FloorLookedAt(aim.Eye, aim.Look, aim.Reach) is { } floor && floor.Distance < hit.Distance))
        {
            return new BuildSpot(hit.Face.Cell, hit.Face.Side, hit.Face.Outward);
        }

        // Otherwise the nearest side of the cell the look comes down in: on a slab up a level, or on the ground.
        (Vector2 spot, int level) = plan.GroundLookedAt(aim.Eye, aim.Look, aim.Reach, aim.Ground, plan.Floors.ContainsKey);
        Cell cell = CellAt(spot, level);
        Vector2 inCell = spot / GridPlan.CellSize - new Vector2(cell.X, cell.Z);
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

/// <summary>
/// A floor: the slab of a house, or a path. The slab of a house can also go a level up, across
/// the tops of the walls - a roof, and the floor of the level above - but only where it rests on
/// the top of a wall or joins a slab that is there.
/// </summary>
public sealed class FloorBuild(string name, float height, bool path) : BuildPiece(name)
{
    public override bool OfBrick => false;

    public override BuildSpot? Aim(GridPlan plan, in BuildAim aim)
    {
        if (path)
        {
            return new BuildSpot(CellAt(aim.Ground));
        }

        // The first place along the look where a slab is, or could rest. If there is none and the
        // look goes up, the place it meets the level overhead - where nothing can be laid, which is said.
        (Vector2 spot, int level) = plan.GroundLookedAt(aim.Eye, aim.Look, aim.Reach, aim.Ground, cell => plan.Floors.ContainsKey(cell) || plan.CanRest(cell));
        if (level == 0 && aim.Look.Y > 0.05f)
        {
            int overhead = Math.Max(plan.LevelAt(aim.Eye), 0) + 1;
            float far = (plan.LevelBase(CellAt(new Vector2(aim.Eye.X, aim.Eye.Z), overhead)) - aim.Eye.Y) / aim.Look.Y;
            if (far <= aim.Reach)
            {
                Vector3 at = aim.Eye + aim.Look * far;
                return new BuildSpot(CellAt(new Vector2(at.X, at.Z), overhead));
            }
        }

        return new BuildSpot(CellAt(spot, level));
    }

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.Floors.TryGetValue(spot.Cell, out FloorPiece there) && !there.Roof;

    public override string? CannotPlace(GridPlan plan, BuildSpot spot) =>
        plan.CanRest(spot.Cell) ? null
        : plan.StairsComeUp(spot.Cell) ? "the stairs come up through here"
        : plan.WallBelowStopsShort(spot.Cell) ? "the wall below does not reach up here: it is low, or stands on the ground and not on a slab"
        : "up here a slab rests on the top of a wall or of a flight of stairs, or joins another slab";

    public override string? NotOnFlatGround(GridPlan plan, BuildSpot spot) => plan.GroundUnfit(spot.Cell);

    public override string? CannotRemove(GridPlan plan, BuildSpot spot) =>
        plan.CanRemoveFloor(spot.Cell) ? null : "something stands or rests on this slab";

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => plan.Set(spot.Cell, new FloorPiece(height, path));

    public override void Remove(GridPlan plan, BuildSpot spot) => plan.RemoveFloor(spot.Cell);

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => [plan.Preview(spot.Cell, new FloorPiece(height, path))];

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        Vector2 corner = new Vector2(spot.Cell.X, spot.Cell.Z) * GridPlan.CellSize;
        float foot = plan.LevelBase(spot.Cell);
        return (new Vector3(corner.X, foot, corner.Y),
                new Vector3(corner.X + GridPlan.CellSize, foot + MathF.Max(height, 0.03f), corner.Y + GridPlan.CellSize));
    }
}

/// <summary>
/// A cell of tiled roof, with the ceiling under it. It goes over what is looked at - the floor of
/// a room, the ground between walls - on the tops of the walls there, or beside roof that is
/// there; looked up at from inside, on the level overhead. The cells of roof that touch are one
/// roof, hipped all round, its eaves half a cell out past the walls.
/// </summary>
public sealed class RoofBuild(string name) : BuildPiece(name)
{
    public override bool OfBrick => false;

    public override BuildSpot? Aim(GridPlan plan, in BuildAim aim)
    {
        // A roof that is looked at - its ceiling from below, its tiles from above - is the one meant.
        if (plan.FloorLookedAt(aim.Eye, aim.Look, aim.Reach) is { } met && plan.Floors[met.Cell].Roof)
        {
            return new BuildSpot(met.Cell);
        }

        // Looking up, the level overhead where the look meets it.
        if (aim.Look.Y > 0.05f)
        {
            int overhead = Math.Max(plan.LevelAt(aim.Eye), 0) + 1;
            float far = (plan.LevelBase(CellAt(new Vector2(aim.Eye.X, aim.Eye.Z), overhead)) - aim.Eye.Y) / aim.Look.Y;
            if (far <= aim.Reach)
            {
                Vector3 at = aim.Eye + aim.Look * far;
                return new BuildSpot(CellAt(new Vector2(at.X, at.Z), overhead));
            }
        }

        // Otherwise over whatever the look comes down on: a floor, or the ground.
        (Vector2 spot, int level) = plan.GroundLookedAt(aim.Eye, aim.Look, aim.Reach, aim.Ground, plan.Floors.ContainsKey);
        return new BuildSpot(CellAt(spot, level + 1));
    }

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.Floors.TryGetValue(spot.Cell, out FloorPiece there) && there.Roof;

    public override string? CannotPlace(GridPlan plan, BuildSpot spot) =>
        plan.Floors.ContainsKey(spot.Cell) ? "a slab is here already"
        : plan.CanRest(spot.Cell) ? null
        : plan.StairsComeUp(spot.Cell) ? "the stairs come up through here"
        : plan.WallBelowStopsShort(spot.Cell) ? "the wall below does not reach up here: it is low, or stands on the ground and not on a slab"
        : "a roof rests on the top of a wall, or joins roof that is there";

    public override string? CannotRemove(GridPlan plan, BuildSpot spot) =>
        plan.CanRemoveFloor(spot.Cell) ? null : "the rest of the roof hangs on this piece of it";

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim)
    {
        if (!plan.Floors.ContainsKey(spot.Cell))
        {
            plan.Set(spot.Cell, new FloorPiece(GridPlan.FloorThickness, Path: false, Roof: true));
        }
    }

    public override void Remove(GridPlan plan, BuildSpot spot)
    {
        if (IsThere(plan, spot))
        {
            plan.RemoveFloor(spot.Cell);
        }
    }

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => plan.PreviewRoof(spot.Cell);

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        Vector2 corner = new Vector2(spot.Cell.X, spot.Cell.Z) * GridPlan.CellSize;
        float foot = plan.LevelBase(spot.Cell);
        return (new Vector3(corner.X, foot, corner.Y), new Vector3(corner.X + GridPlan.CellSize, foot + 0.45f, corner.Y + GridPlan.CellSize));
    }
}

/// <summary>
/// A piece of a concrete stair: four steps in one cell. The first piece of a flight goes on a
/// slab and climbs the way the builder looks; the next goes where the flight ends - looked at,
/// the place shows - each a quarter of a level higher than the one before. Four of them arrive
/// at the level above, where no slab can be over any of them: the stairs come up through it.
/// </summary>
public sealed class StairBuild(string name) : BuildPiece(name)
{
    public override bool OfBrick => false;

    public override BuildSpot? Aim(GridPlan plan, in BuildAim aim)
    {
        // A flight that is looked at: one of its pieces, or the place its next piece would go -
        // unless a floor is in the way of it.
        (Cell Cell, bool FromBelow, float Distance)? floor = plan.FloorLookedAt(aim.Eye, aim.Look, aim.Reach);
        if (plan.StairLookedAt(aim.Eye, aim.Look, aim.Reach) is { } flight && !(floor is { } nearer && nearer.Distance < flight.Distance))
        {
            return new BuildSpot(flight.Cell, flight.Rises);
        }

        // Otherwise a new flight, on the slab that is looked down on - or wherever on the ground
        // the look comes down - climbing the way the builder looks, along the grid.
        CellSide rises = MathF.Abs(aim.Look.X) > MathF.Abs(aim.Look.Z)
            ? (aim.Look.X > 0f ? CellSide.East : CellSide.West)
            : (aim.Look.Z > 0f ? CellSide.South : CellSide.North);
        return new BuildSpot(floor is { FromBelow: false } on ? on.Cell : CellAt(aim.Ground), rises);
    }

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.Stairs.ContainsKey(spot.Cell);

    public override string? CannotPlace(GridPlan plan, BuildSpot spot) =>
        plan.CanPlaceStair(spot.Cell, spot.Side) ? null
        : plan.Floors.ContainsKey(spot.Cell with { Level = spot.Cell.Level + 1 }) ? "the slab above is in the way of the stairs"
        : "a flight of stairs starts on a slab";

    public override string? CannotRemove(GridPlan plan, BuildSpot spot) =>
        plan.CanRemoveStair(spot.Cell) ? null
        : plan.Stairs.TryGetValue(spot.Cell, out StairPiece top) && top.Quarter == 3 ? "the floor at the top of the flight rests on it"
        : "the flight goes on from this piece: take the top one first";

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => plan.SetStair(spot.Cell, spot.Side);

    public override void Remove(GridPlan plan, BuildSpot spot) => plan.RemoveStair(spot.Cell);

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => plan.PreviewStair(spot.Cell, spot.Side);

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        StairPiece stair = plan.Stairs.TryGetValue(spot.Cell, out StairPiece there) ? there : plan.StairFor(spot.Cell, spot.Side);
        Vector2 corner = new Vector2(spot.Cell.X, spot.Cell.Z) * GridPlan.CellSize;
        float foot = plan.StairFoot(spot.Cell, stair);
        float under = stair.Quarter == 0 ? 0f : GridPlan.StairRise / GridPlan.StairSteps;
        return (new Vector3(corner.X, foot - under, corner.Y), new Vector3(corner.X + GridPlan.CellSize, foot + GridPlan.StairRise, corner.Y + GridPlan.CellSize));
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

    public override string? CannotPlace(GridPlan plan, BuildSpot spot) =>
        !plan.CanPlaceWall(spot.Cell, spot.Side) ? "up here a wall stands on a slab"
        : Height != GridPlan.WallHeight && !plan.CanPlaceWall(spot.Cell, spot.Side, new WallPiece(0, Height, opening)) ? "the wall here holds up the slab above it"
        : null;

    public override string? CannotRemove(GridPlan plan, BuildSpot spot) =>
        plan.CanRemoveWall(spot.Cell, spot.Side) ? null : "this wall holds up the slab above it";

    // (A wall that stands on a slab stands on that; one in place of a wall that stands, where that one does.)
    public override string? NotOnFlatGround(GridPlan plan, BuildSpot spot) =>
        plan.TryGetWall(spot.Cell, spot.Side, out _) || plan.WallBase(spot.Cell, spot.Side) > plan.LevelBase(spot.Cell) + 0.01f ? null
        : plan.GroundUnfit(spot.Cell, spot.Side);

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) =>
        plan.Set(spot.Cell, spot.Side, new WallPiece(brick, Height, opening));

    public override void Remove(GridPlan plan, BuildSpot spot) => plan.RemoveWall(spot.Cell, spot.Side);

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim)
    {
        // With whatever is fitted to it by its nature: a window's frame and glass.
        var parts = new List<Part>();
        parts.Insert(0, GridWalls.Preview(plan, spot.Cell, spot.Side, new WallPiece(brick, Height, opening), new GridWalls.Fitted(), parts));
        return parts;
    }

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

    public override string? CannotRemove(GridPlan plan, BuildSpot spot) =>
        plan.Doors.ContainsKey((spot.Cell, spot.Side)) ? null : base.CannotRemove(plan, spot);   // the door comes out first; then the wall is asked about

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
            if (plan.Doors.TryGetValue((spot.Cell with { X = spot.Cell.X + x * way, Z = spot.Cell.Z + z * way }, spot.Side), out DoorPiece beside))
            {
                return beside with { Open = false };
            }
        }

        return new DoorPiece(Paint: 0, Trim: 0, OpensOutward: !spot.Outward);
    }
}

/// <summary>What can be put on one face of a piece of wall.</summary>
public enum WallFinish
{
    /// <summary>Its lining ("wallpaper"): the wall lined and painted.</summary>
    Lining,

    /// <summary>A skirting along its foot.</summary>
    Skirting,

    /// <summary>A cornice along its top, between the wall and the ceiling.</summary>
    Cornice,
}

/// <summary>
/// Something put on one face of a piece of wall that stands: its lining ("wallpaper" - the wall
/// lined and painted), a skirting along its foot, or a cornice along its top. It goes on the face
/// that is looked at.
/// </summary>
public sealed class FinishBuild(string name, WallFinish finish, int paint) : BuildPiece(name)
{
    public override bool OfBrick => false;

    public override BuildSpot? Aim(GridPlan plan, in BuildAim aim) =>
        plan.LookAt(aim.Eye, aim.Look, aim.Reach) is { } hit && !(plan.FloorLookedAt(aim.Eye, aim.Look, aim.Reach) is { } floor && floor.Distance < hit.Distance)
            ? new BuildSpot(hit.Face.Cell, hit.Face.Side, hit.Face.Outward)
            : null;

    private IReadOnlyDictionary<WallFace, int> Kept(GridPlan plan) =>
        finish switch { WallFinish.Skirting => plan.Skirtings, WallFinish.Cornice => plan.Cornices, _ => plan.Linings };

    public override bool IsThere(GridPlan plan, BuildSpot spot) => Kept(plan).ContainsKey(spot.Face);

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) =>
        _ = finish switch
        {
            WallFinish.Skirting => plan.SetSkirting(spot.Face, paint),
            WallFinish.Cornice => plan.SetCornice(spot.Face, paint),
            _ => plan.SetLining(spot.Face, paint),
        };

    public override void Remove(GridPlan plan, BuildSpot spot) =>
        _ = finish switch
        {
            WallFinish.Skirting => plan.RemoveSkirting(spot.Face),
            WallFinish.Cornice => plan.RemoveCornice(spot.Face),
            _ => plan.RemoveLining(spot.Face),
        };

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim)
    {
        if (!plan.TryGetWall(spot.Cell, spot.Side, out WallPiece wall))
        {
            return [];
        }

        // The piece of wall as it would be with this on it: for a lining the wall itself, lined;
        // for a skirting or a cornice only the moulding.
        var fitted = new List<Part>();
        int inward = spot.Outward ? -1 : paint, outward = spot.Outward ? paint : -1;
        GridWalls.Fitted with = finish switch
        {
            WallFinish.Skirting => new GridWalls.Fitted(SkirtedInward: inward, SkirtedOutward: outward),
            WallFinish.Cornice => new GridWalls.Fitted(CornicedInward: inward, CornicedOutward: outward),
            _ => new GridWalls.Fitted(LinedInward: inward, LinedOutward: outward),
        };
        Wall lined = GridWalls.Preview(plan, spot.Cell, spot.Side, wall, with, fitted);
        return finish == WallFinish.Lining ? [lined] : fitted;
    }

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        float tall = plan.TryGetWall(spot.Cell, spot.Side, out WallPiece wall) ? wall.Height : 0f;
        (Vector3 min, Vector3 max) = RoomOfWall(plan, spot, finish == WallFinish.Skirting ? Finishes.Joinery.SkirtingHeight : tall);
        return finish == WallFinish.Cornice ? (min with { Y = max.Y - MouldingRun.CorniceReach }, max) : (min, max);
    }
}

/// <summary>A pier, on a corner of the grid.</summary>
public sealed class PierBuild(string name, float height) : BuildPiece(name)
{
    public override BuildSpot? Aim(GridPlan plan, in BuildAim aim) =>
        new BuildSpot(new Cell((int)MathF.Round(aim.Ground.X / GridPlan.CellSize), (int)MathF.Round(aim.Ground.Y / GridPlan.CellSize)));

    public override bool IsThere(GridPlan plan, BuildSpot spot) => plan.Piers.ContainsKey(spot.Cell);

    public override string? NotOnFlatGround(GridPlan plan, BuildSpot spot) => plan.GroundUnfitAtCorner(spot.Cell);

    public override void Place(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => plan.Set(spot.Cell, new PierPiece(brick, height));

    public override void Remove(GridPlan plan, BuildSpot spot) => plan.RemovePier(spot.Cell);

    public override IReadOnlyList<Part> Preview(GridPlan plan, BuildSpot spot, int brick, in BuildAim aim) => [plan.Preview(spot.Cell, new PierPiece(brick, height))];

    public override (Vector3 Min, Vector3 Max) Room(GridPlan plan, BuildSpot spot)
    {
        Vector2 middle = new Vector2(spot.Cell.X, spot.Cell.Z) * GridPlan.CellSize;
        float half = 0.5f * Brickwork.StandardBrick.Run(3);
        float foot = plan.LevelBase(spot.Cell);
        return (new Vector3(middle.X - half, foot, middle.Y - half), new Vector3(middle.X + half, foot + height, middle.Y + half));
    }
}
