using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Finishes;
using SmartBuildings.Structure;

namespace SmartBuildings.Build;

/// <summary>
/// From the pieces of wall on the lines of a <see cref="GridPlan"/> to walls.
/// <para>
/// (Lines and corners are counted here by column and row, the row being a cell's z and its level
/// in one number - <see cref="GridPlan.Row"/> - so that the walls of one level never meet those of
/// another, and nothing below has to know about levels.)
/// </para>
/// <para>
/// A piece of wall lies on a line of the grid, from one corner of the grid to the next, half its
/// thickness either side of the line. Where lines cross, the walls on them have to share the
/// square in the middle. Pieces of one kind in a row are one wall, running through; two of a kind
/// that meet at a right angle are joined at the corner, the bond carried round it; whatever else
/// arrives there stops against what stands - a straight joint, as a wall built against another has.
/// A piece that ends in the open covers the corner of the grid it ends at.
/// </para>
/// <para>
/// So a wall's ends, the sides of its openings and the faces of the walls that meet it all fall
/// half a wall's thickness from the grid's lines, on either side alike: a doorway is as wide as
/// the room between two walls standing on the lines beside it, whichever way they were built.
/// </para>
/// </summary>
internal static class GridWalls
{
    private const float CellSize = GridPlan.CellSize;

    /// <summary>The four ways a wall can leave a corner of the grid.</summary>
    private enum Arm
    {
        West,
        East,
        North,
        South,
    }

    /// <summary>What becomes of a wall at a corner of the grid.</summary>
    private enum Join
    {
        /// <summary>It goes on: the piece beyond is more of the same wall.</summary>
        Through,

        /// <summary>It ends there, and its own bricks fill the corner.</summary>
        Covers,

        /// <summary>It turns the corner into a wall of its own kind.</summary>
        Corner,

        /// <summary>It stops against what stands on the corner.</summary>
        Butts,
    }

    /// <summary>What makes two pieces of wall the same wall: their bricks, their height, and the height they stand at.</summary>
    private readonly record struct Kind(int Brick, float Height, float Base)
    {
        /// <summary>True if a wall of this kind standing against the end of another hides all of it.</summary>
        public bool Hides(Kind other) => Base <= other.Base + 1e-4f && Base + Height >= other.Base + other.Height - 1e-4f;
    }

    /// <param name="Partner">For a corner: the arm the wall turns into.</param>
    /// <param name="Hidden">For a wall that stops against another: whether that one hides its end.</param>
    private readonly record struct End(Join Join, Arm Partner = default, bool Hidden = false);

    /// <summary>Pieces of one kind in a row along a line of the grid: one wall.</summary>
    private sealed class Run
    {
        public bool Horizontal;      // along a line of constant z (east-west), or of constant x
        public int I, J;             // the corner of the grid it begins at, the one with the lower coordinate
        public int Pieces;
        public Kind Kind;
        public End Low, High;        // what becomes of it at that corner, and at the other
        public bool Forward = true;  // true if its front runs the way its coordinate grows
        public float Lead;           // where it begins in the pattern of its bricks
        public bool Settled;         // true once those two have been worked out

        /// <summary>Walls are told apart, and put in order, by where they begin.</summary>
        public (int, int, int) Key => (Horizontal ? 0 : 1, J, I);
    }

    /// <summary>The walls of a plan while some of them are being worked out: every one met so far, by where it begins.</summary>
    private sealed class Working(GridPlan plan)
    {
        public GridPlan Plan { get; } = plan;

        public Dictionary<(bool Horizontal, int I, int J), Run> Runs { get; } = [];
    }

    /// <summary>
    /// Adds to the parts of a building the walls that begin with any of the given pieces: a wall
    /// begins with the piece of it that lies furthest west, or north. (Whichever pieces are asked
    /// about, a wall comes out the same: it is worked out from the plan, not from what was asked.)
    /// </summary>
    public static void AddWalls(GridPlan plan, List<Part> parts, IEnumerable<(Cell Cell, CellSide Side)> pieces)
    {
        var work = new Working(plan);
        foreach ((Cell cell, CellSide side) in pieces)
        {
            (bool horizontal, int i, int j) = EdgeOf(cell, side);
            if (EndAt(plan, i, j, horizontal ? Arm.East : Arm.South).Join == Join.Through)
            {
                continue;   // not the first of its wall
            }

            Run run = RunFrom(work, horizontal, i, j);
            Settle(work, run);
            parts.Add(WallOf(plan, run, fitted: parts));
        }
    }

    /// <summary>
    /// Marks the chunks of the plan in which a wall begins that passes a corner of the grid, or is
    /// joined round corners to one that does: the walls a change at that corner can alter.
    /// </summary>
    public static void MarkWallsAt(GridPlan plan, int i, int j, HashSet<Chunk> marked)
    {
        var work = new Working(plan);
        foreach (Arm arm in (ReadOnlySpan<Arm>)[Arm.West, Arm.East, Arm.North, Arm.South])
        {
            (bool horizontal, int ei, int ej) = EdgeOfArm(i, j, arm);
            if (TryPiece(plan, horizontal, ei, ej, out _))
            {
                foreach ((Run run, _) in ChainOf(work, RunOf(work, horizontal, ei, ej)))
                {
                    marked.Add(GridPlan.ChunkOf(run.Horizontal ? GridPlan.CellIn(run.I, run.J - 1) : GridPlan.CellIn(run.I - 1, run.J)));
                }
            }
        }
    }

    /// <summary>What a piece of wall may have fitted to it, for showing it before it is put down.</summary>
    /// <param name="Door">A door hung in it, if it has a doorway.</param>
    /// <param name="LinedInward">The paint of a lining on the face that looks into its cell, or -1.</param>
    /// <param name="LinedOutward">... and on the other.</param>
    /// <param name="SkirtedInward">The paint of a skirting on the face that looks into its cell, or -1.</param>
    /// <param name="SkirtedOutward">... and on the other.</param>
    /// <param name="CornicedInward">The paint of a cornice on the face that looks into its cell, or -1.</param>
    /// <param name="CornicedOutward">... and on the other.</param>
    public readonly record struct Fitted(
        DoorPiece? Door = null, int LinedInward = -1, int LinedOutward = -1, int SkirtedInward = -1, int SkirtedOutward = -1,
        int CornicedInward = -1, int CornicedOutward = -1);

    /// <summary>
    /// What one piece of wall would be, by itself, where it would stand: stopping against whatever
    /// stands at its ends already. What would be fitted to it - a door, a skirting - is added to a
    /// list, if one is given.
    /// </summary>
    public static Wall Preview(GridPlan plan, Cell cell, CellSide side, WallPiece piece, Fitted with = default, List<Part>? fitted = null)
    {
        (cell, side) = GridPlan.Edge(cell, side);
        (bool horizontal, int i, int j) = EdgeOf(cell, side);
        var kind = new Kind(piece.Brick, piece.Height, plan.WallBase(cell, side));
        (int highI, int highJ) = horizontal ? (i + 1, j) : (i, j + 1);
        var run = new Run
        {
            Horizontal = horizontal,
            I = i,
            J = j,
            Pieces = 1,
            Kind = kind,
            Low = OthersMeetAt(plan, i, j, horizontal ? Arm.East : Arm.South) ? new End(Join.Butts, Hidden: true) : new End(Join.Covers),
            High = OthersMeetAt(plan, highI, highJ, horizontal ? Arm.West : Arm.North) ? new End(Join.Butts, Hidden: true) : new End(Join.Covers),
        };
        run.Lead = StartLead(run);
        return WallOf(plan, run, _ => piece.Opening, fitted, with) with { Identity = 0 };
    }

    // ---- The grid's lines and corners ----

    /// <summary>
    /// The line a side of a cell lies on, as the piece of it from one corner of the grid to the
    /// next: whether it runs east-west, and the corner it begins at (the one further west, or north).
    /// </summary>
    private static (bool Horizontal, int I, int J) EdgeOf(Cell cell, CellSide side) => side switch
    {
        CellSide.South => (true, cell.X, GridPlan.Row(cell) + 1),
        CellSide.North => (true, cell.X, GridPlan.Row(cell)),
        CellSide.East => (false, cell.X + 1, GridPlan.Row(cell)),
        _ => (false, cell.X, GridPlan.Row(cell)),
    };

    private static (int I, int J) HighCorner(Run run) => run.Horizontal ? (run.I + run.Pieces, run.J) : (run.I, run.J + run.Pieces);

    /// <summary>The piece of wall on a piece of line, if there is one.</summary>
    private static bool TryPiece(GridPlan plan, bool horizontal, int i, int j, out WallPiece piece) =>
        horizontal
            ? plan.Walls.TryGetValue((GridPlan.CellIn(i, j - 1), CellSide.South), out piece)
            : plan.Walls.TryGetValue((GridPlan.CellIn(i - 1, j), CellSide.East), out piece);

    private static bool TryKind(GridPlan plan, bool horizontal, int i, int j, out Kind kind)
    {
        if (!TryPiece(plan, horizontal, i, j, out WallPiece piece))
        {
            kind = default;
            return false;
        }

        (Cell cell, CellSide side) = horizontal ? (GridPlan.CellIn(i, j - 1), CellSide.South) : (GridPlan.CellIn(i - 1, j), CellSide.East);
        kind = new Kind(piece.Brick, piece.Height, plan.WallBase(cell, side));
        return true;
    }

    /// <summary>The piece of line an arm of a corner is.</summary>
    private static (bool Horizontal, int I, int J) EdgeOfArm(int i, int j, Arm arm) => arm switch
    {
        Arm.West => (true, i - 1, j),
        Arm.East => (true, i, j),
        Arm.North => (false, i, j - 1),
        _ => (false, i, j),
    };

    private static Vector2 Direction(Arm arm) => arm switch
    {
        Arm.West => new Vector2(-1f, 0f),
        Arm.East => new Vector2(1f, 0f),
        Arm.North => new Vector2(0f, -1f),
        _ => new Vector2(0f, 1f),
    };

    /// <summary>True if a corner of the grid has a wall on it besides the one that leaves it by a given arm.</summary>
    private static bool OthersMeetAt(GridPlan plan, int i, int j, Arm but)
    {
        foreach (Arm arm in (ReadOnlySpan<Arm>)[Arm.West, Arm.East, Arm.North, Arm.South])
        {
            (bool horizontal, int ei, int ej) = EdgeOfArm(i, j, arm);
            if (arm != but && TryPiece(plan, horizontal, ei, ej, out _))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True if no wall crosses or meets a wall at a corner of the grid it runs through, and no pier stands there.</summary>
    private static bool RunsClearThrough(GridPlan plan, bool horizontal, int i, int j) =>
        !plan.Piers.ContainsKey(GridPlan.CellIn(i, j))
        && (horizontal
            ? !TryPiece(plan, false, i, j - 1, out _) && !TryPiece(plan, false, i, j, out _)
            : !TryPiece(plan, true, i - 1, j, out _) && !TryPiece(plan, true, i, j, out _));

    /// <summary>
    /// What becomes, at a corner of the grid, of the wall that leaves it by one arm. The same
    /// corner gives every wall on it an answer that fits the others': one of them has the square
    /// in the middle, or two share it as a corner, and the rest stop against that.
    /// </summary>
    private static End EndAt(GridPlan plan, int i, int j, Arm arm)
    {
        Span<bool> stands = stackalloc bool[4];
        Span<Kind> kinds = stackalloc Kind[4];
        for (int a = 0; a < 4; a++)
        {
            (bool horizontal, int ei, int ej) = EdgeOfArm(i, j, (Arm)a);
            stands[a] = TryKind(plan, horizontal, ei, ej, out kinds[a]);
        }

        Kind mine = kinds[(int)arm];
        bool eastWest = arm is Arm.West or Arm.East;
        static bool Same(ReadOnlySpan<bool> stands, ReadOnlySpan<Kind> kinds, Arm a, Arm b) =>
            stands[(int)a] && stands[(int)b] && kinds[(int)a] == kinds[(int)b];

        // A wall that runs straight through has the corner: east-west before north-south.
        if (Same(stands, kinds, Arm.West, Arm.East))
        {
            return eastWest ? new End(Join.Through) : new End(Join.Butts, Hidden: kinds[(int)Arm.West].Hides(mine));
        }

        if (Same(stands, kinds, Arm.North, Arm.South))
        {
            return eastWest ? new End(Join.Butts, Hidden: kinds[(int)Arm.North].Hides(mine)) : new End(Join.Through);
        }

        // Two of a kind at a right angle are a corner.
        foreach ((Arm a, Arm b) in (ReadOnlySpan<(Arm, Arm)>)[(Arm.West, Arm.North), (Arm.West, Arm.South), (Arm.East, Arm.North), (Arm.East, Arm.South)])
        {
            if (Same(stands, kinds, a, b))
            {
                return arm == a ? new End(Join.Corner, b)
                    : arm == b ? new End(Join.Corner, a)
                    : new End(Join.Butts, Hidden: kinds[(int)a].Hides(mine));
            }
        }

        // Otherwise the first wall there has it.
        for (int a = 0; a < 4; a++)
        {
            if (stands[a])
            {
                return (Arm)a == arm ? new End(Join.Covers) : new End(Join.Butts, Hidden: kinds[a].Hides(mine));
            }
        }

        return new End(Join.Covers);
    }

    // ---- The walls, and the chains of them joined round corners ----

    /// <summary>The wall that begins with a given piece of line.</summary>
    private static Run RunFrom(Working work, bool horizontal, int i, int j)
    {
        if (work.Runs.TryGetValue((horizontal, i, j), out Run? run))
        {
            return run;
        }

        GridPlan plan = work.Plan;
        Arm behind = horizontal ? Arm.West : Arm.North;
        int pieces = 1;
        End high;
        while ((high = horizontal ? EndAt(plan, i + pieces, j, behind) : EndAt(plan, i, j + pieces, behind)).Join == Join.Through)
        {
            pieces++;
        }

        TryKind(plan, horizontal, i, j, out Kind kind);
        run = new Run
        {
            Horizontal = horizontal,
            I = i,
            J = j,
            Pieces = pieces,
            Kind = kind,
            Low = EndAt(plan, i, j, horizontal ? Arm.East : Arm.South),
            High = high,
        };
        work.Runs[(horizontal, i, j)] = run;
        return run;
    }

    /// <summary>The wall a given piece of line is part of.</summary>
    private static Run RunOf(Working work, bool horizontal, int i, int j)
    {
        Arm ahead = horizontal ? Arm.East : Arm.South;
        while (EndAt(work.Plan, i, j, ahead).Join == Join.Through)
        {
            (i, j) = horizontal ? (i - 1, j) : (i, j - 1);
        }

        return RunFrom(work, horizontal, i, j);
    }

    /// <summary>The wall a wall turns a corner into at one of its ends, and whether that corner is the other's lower one; null if it turns none there.</summary>
    private static (Run Run, bool AtItsLow)? Linked(Working work, Run run, bool low)
    {
        End end = low ? run.Low : run.High;
        if (end.Join != Join.Corner)
        {
            return null;
        }

        (int i, int j) = low ? (run.I, run.J) : HighCorner(run);
        (bool horizontal, int ei, int ej) = EdgeOfArm(i, j, end.Partner);
        Run other = RunOf(work, horizontal, ei, ej);
        return (other, other.I == i && other.J == j);
    }

    /// <summary>
    /// The walls joined to a wall round corners, one after another as they would be walked along,
    /// each with whether the walk takes it from its lower corner to its higher. The same chain
    /// comes out in the same order whichever of its walls is asked about: it begins at the end
    /// with the wall that sorts first - or, for a ring of walls, with the one of them that does.
    /// </summary>
    private static List<(Run Run, bool LowFirst)> ChainOf(Working work, Run from)
    {
        var chain = new List<(Run Run, bool LowFirst)> { (from, true) };

        // On from its higher corner, then back from its lower one.
        bool ring = false;
        for ((Run run, bool lowFirst) = (from, true); Linked(work, run, low: !lowFirst) is { } next;)
        {
            if (ReferenceEquals(next.Run, from))
            {
                ring = true;
                break;
            }

            (run, lowFirst) = (next.Run, next.AtItsLow);
            chain.Add((run, lowFirst));
        }

        if (!ring)
        {
            for ((Run run, bool lowFirst) = (from, true); Linked(work, run, low: lowFirst) is { } before;)
            {
                (run, lowFirst) = (before.Run, !before.AtItsLow);
                chain.Insert(0, (run, lowFirst));
            }
        }

        static void Reverse(List<(Run Run, bool LowFirst)> chain)
        {
            chain.Reverse();
            for (int k = 0; k < chain.Count; k++)
            {
                chain[k] = (chain[k].Run, !chain[k].LowFirst);
            }
        }

        if (ring)
        {
            // A ring is walked from the wall that sorts first, the way that wall's coordinate grows.
            int first = 0;
            for (int k = 1; k < chain.Count; k++)
            {
                first = chain[k].Run.Key.CompareTo(chain[first].Run.Key) < 0 ? k : first;
            }

            if (!chain[first].LowFirst)
            {
                Reverse(chain);
                first = chain.Count - 1 - first;
            }

            chain = [.. chain[first..], .. chain[..first]];
        }
        else if (chain[^1].Run.Key.CompareTo(chain[0].Run.Key) < 0)
        {
            Reverse(chain);
        }

        return chain;
    }

    /// <summary>
    /// Works out, for a wall and every wall joined to it round corners, the way its front runs
    /// and the place in the pattern of its bricks that it begins at.
    /// <para>
    /// A wall's front is on its right as it runs, and walls joined at corners run one into the
    /// next, so that all their fronts are on one side: the outside of the corners that stick out,
    /// the inside of those that go in. The first of them begins with a brick - or, begun against
    /// something, with the joint before it; each of the others carries on from the one before,
    /// so that course by course one of the two has the corner brick and the other a brick's end
    /// beside it.
    /// </para>
    /// </summary>
    private static void Settle(Working work, Run run)
    {
        if (run.Settled)
        {
            return;
        }

        List<(Run Run, bool LowFirst)> chain = ChainOf(work, run);
        foreach ((Run each, bool lowFirst) in chain)
        {
            each.Forward = lowFirst;
        }

        for (int k = 0; k < chain.Count; k++)
        {
            Run each = chain[k].Run;
            if (k == 0)
            {
                each.Lead = StartLead(each);
            }
            else
            {
                Run before = chain[k - 1].Run;
                Coursing coursing = CoursingOf(before.Kind);
                each.Lead = before.Lead + FrontLength(before) + coursing.Step + (IsInner(each, start: true) ? -coursing.Joint : coursing.Joint);
            }

            each.Settled = true;
        }
    }

    private static End StartEnd(Run run) => run.Forward ? run.Low : run.High;

    private static End EndEnd(Run run) => run.Forward ? run.High : run.Low;

    private static Coursing CoursingOf(Kind kind) => Brickwork.Kinds[kind.Brick].Brickwork.Coursing;

    private static Vector2 Heading(Run run) => (run.Horizontal ? Vector2.UnitX : Vector2.UnitY) * (run.Forward ? 1f : -1f);

    /// <summary>The way a wall's front looks: to the right of the way it runs.</summary>
    private static Vector2 Outward(Run run)
    {
        Vector2 heading = Heading(run);
        return new Vector2(-heading.Y, heading.X);
    }

    /// <summary>True if the corner a wall turns at one of its ends goes in, as seen from its front: the wall it turns into leaves on the front's side.</summary>
    private static bool IsInner(Run run, bool start) =>
        Vector2.Dot(Direction((start ? StartEnd(run) : EndEnd(run)).Partner), Outward(run)) > 0.5f;

    /// <summary>
    /// How far from the corner of the grid a wall's front begins, measured the way the wall runs
    /// (m): half its thickness short of it if it has the corner or its front is on the outside of
    /// one, half its thickness past it otherwise.
    /// </summary>
    private static float StartOffset(Run run)
    {
        float half = 0.5f * CoursingOf(run.Kind).UnitWidth;
        End end = StartEnd(run);
        return end.Join == Join.Butts || (end.Join == Join.Corner && IsInner(run, start: true)) ? half : -half;
    }

    /// <summary>How far past the corner of the grid a wall's front ends (m).</summary>
    private static float EndOffset(Run run)
    {
        float half = 0.5f * CoursingOf(run.Kind).UnitWidth;
        End end = EndEnd(run);
        return end.Join == Join.Butts || (end.Join == Join.Corner && IsInner(run, start: false)) ? -half : half;
    }

    private static float FrontLength(Run run) => run.Pieces * CellSize + EndOffset(run) - StartOffset(run);

    /// <summary>
    /// Where a wall that carries on from no other begins in its pattern: with a brick, or - begun
    /// against the face of something, as at a corner that goes in - with the joint before it.
    /// </summary>
    private static float StartLead(Run run) => StartOffset(run) > 0f ? -CoursingOf(run.Kind).Joint : 0f;

    // ---- The wall itself ----

    /// <param name="openingOf">What each piece has in it, in place of what the plan says: for a wall that is only shown.</param>
    /// <param name="fitted">Where to put what is fitted to the wall - doors in their frames, skirtings - or null to leave it out.</param>
    /// <param name="shown">What is fitted to a wall that is only shown, in place of what the plan says.</param>
    private static Wall WallOf(GridPlan plan, Run run, Func<int, WallOpening>? openingOf = null, List<Part>? fitted = null, Fitted? shown = null)
    {
        Brickwork brick = Brickwork.Kinds[run.Kind.Brick].Brickwork;
        Coursing coursing = brick.Coursing;
        float thickness = coursing.UnitWidth;
        float half = 0.5f * thickness;
        Vector2 heading = Heading(run);
        Vector2 outward = Outward(run);
        Vector2 low = new Vector2(run.I, GridPlan.CellIn(run.I, run.J).Z) * CellSize;   // the wall's place on the ground: its row without its level
        Vector2 high = low + (run.Horizontal ? Vector2.UnitX : Vector2.UnitY) * (run.Pieces * CellSize);
        float startOffset = StartOffset(run);
        Vector2 start = (run.Forward ? low : high) + outward * half + heading * startOffset;
        Vector2 end = (run.Forward ? high : low) + outward * half + heading * EndOffset(run);
        float length = Vector2.Distance(start, end);
        float height = coursing.Top(coursing.CoursesIn(run.Kind.Height));

        // The piece so many along from the wall's beginning, as the plan names it; what it has in
        // it; and whether the wall runs clear through the corner of the grid after it.
        (Cell Cell, CellSide Side) EdgeOfPiece(int along)
        {
            int piece = run.Forward ? along : run.Pieces - 1 - along;
            return run.Horizontal ? (GridPlan.CellIn(run.I + piece, run.J - 1), CellSide.South) : (GridPlan.CellIn(run.I - 1, run.J + piece), CellSide.East);
        }

        WallOpening OpeningOf(int along) =>
            openingOf is not null ? openingOf(run.Forward ? along : run.Pieces - 1 - along)
            : plan.Walls.TryGetValue(EdgeOfPiece(along), out WallPiece there) ? there.Opening : WallOpening.None;

        bool ClearAfter(int along)
        {
            int corner = run.Forward ? along + 1 : run.Pieces - 1 - along;
            return RunsClearThrough(plan, run.Horizontal, run.Horizontal ? run.I + corner : run.I, run.Horizontal ? run.J : run.J + corner);
        }

        // What is fitted to a piece: from the plan, or - for a wall that is only shown - as given.
        // The wall's front is one of the two faces the plan knows each piece by.
        bool frontIsOutward = run.Horizontal ? run.Forward : !run.Forward;
        DoorPiece? DoorOf(int along) =>
            shown is { } s ? s.Door : plan.Doors.TryGetValue(EdgeOfPiece(along), out DoorPiece door) ? door : null;
        int Finish(IReadOnlyDictionary<WallFace, int> finishes, int along, bool front, int shownInward, int shownOutward)
        {
            bool faceOutward = front == frontIsOutward;
            if (shown is not null)
            {
                return faceOutward ? shownOutward : shownInward;
            }

            (Cell cell, CellSide side) = EdgeOfPiece(along);
            return finishes.TryGetValue(new WallFace(cell, side, faceOutward), out int paint) ? paint : -1;
        }

        // An opening is as wide as its piece less half the wall's thickness at either side: it
        // runs from the corner of the grid's own square to the next one's. The same opening in
        // the next piece along is the same opening, twice as wide, unless something meets the
        // wall between the two.
        var openings = new List<Opening>();
        var doorways = new List<(float From, float To, bool Fitted)>();   // doorways, and whether doors with their architraves are in them
        for (int along = 0; along < run.Pieces;)
        {
            WallOpening opening = OpeningOf(along);
            int pieces = 1;
            while (opening != WallOpening.None && along + pieces < run.Pieces && OpeningOf(along + pieces) == opening && ClearAfter(along + pieces - 1))
            {
                pieces++;
            }

            (float sill, float head) = GridPlan.OpeningHeights(opening, coursing, run.Kind.Height);
            head = MathF.Min(head, height);
            if (opening != WallOpening.None && head - sill > 0.2f)
            {
                float from = along * CellSize + half - startOffset;
                float width = pieces * CellSize - 2f * half;
                openings.Add(new Opening(from, width, sill, head - sill));

                // A window: its frame and its glass, a light to every piece of wall it takes up.
                if (opening == WallOpening.Window && fitted is not null)
                {
                    // (White until it is painted; a window that takes up several pieces has the paint any of them was given.)
                    (Cell cell, CellSide side) = EdgeOfPiece(along);
                    int painted = 0;
                    for (int k = 0; k < pieces; k++)
                    {
                        if (plan.WindowPaints.TryGetValue(EdgeOfPiece(along + k), out int given))
                        {
                            painted = given;
                            break;
                        }
                    }

                    Vector2 foot = start + heading * from;
                    fitted.AddRange(Joinery.Window(
                        new Vector3(foot.X, run.Kind.Base + sill, foot.Y), heading, width, head - sill, thickness,
                        new WindowFit(pieces, Paint.Colours[painted], ((cell.X * 73856093) ^ (cell.Z * 19349663) ^ (cell.Level * 83492791) ^ ((int)side + 5)) | 1)));
                }

                // A door, if one hangs in every piece of the doorway: one to a piece, the first one's
                // paint and way of opening for all. It shows its bolection side to the side it does not open to.
                bool hung = opening == WallOpening.Door && DoorOf(along) is not null;
                for (int k = 1; k < pieces; k++)
                {
                    hung &= DoorOf(along + k) is not null;
                }

                if (opening == WallOpening.Door)
                {
                    doorways.Add((from, from + width, hung));
                }

                if (hung && fitted is not null && DoorOf(along) is { } door)
                {
                    (Cell cell, CellSide side) = EdgeOfPiece(along);
                    bool frontIsFront = frontIsOutward != door.OpensOutward;
                    Vector2 foot = frontIsFront ? start + heading * from : start + heading * (from + width) - outward * thickness;

                    // A wall that stands square to this one at either side of the doorway, on the side
                    // the door opens to: the door is hung on that side, to fold back against it, and
                    // stops short of it. (The doorway's sides as the door has them: its own left and right.)
                    Vector2 opensTo = frontIsFront ? -outward : outward;
                    bool WallBeside(int corner)
                    {
                        int n = run.Forward ? corner : run.Pieces - corner;
                        (int i, int j) = run.Horizontal ? (run.I + n, run.J) : (run.I, run.J + n);
                        Arm arm = opensTo.X > 0.5f ? Arm.East : opensTo.X < -0.5f ? Arm.West : opensTo.Y > 0.5f ? Arm.South : Arm.North;
                        (bool horizontal, int ei, int ej) = EdgeOfArm(i, j, arm);
                        return TryPiece(plan, horizontal, ei, ej, out _);
                    }

                    bool wallAtStart = WallBeside(frontIsFront ? along : along + pieces);
                    bool wallAtEnd = WallBeside(frontIsFront ? along + pieces : along);
                    var fit = new DoorFit(
                        pieces, Paint.Colours[door.Paint], Paint.Colours[door.Trim], shown is null ? plan.DoorOpenness((cell, side)) : 0f,
                        HingedAtEnd: wallAtEnd || !wallAtStart, Identity: ((cell.X * 73856093) ^ (cell.Z * 19349663) ^ (int)side) | 1,
                        AgainstWall: wallAtStart || wallAtEnd);
                    fitted.AddRange(Joinery.Door(
                        new Vector3(foot.X, run.Kind.Base, foot.Y), frontIsFront ? heading : -heading, width, head, thickness, fit));
                }
            }

            along += pieces;
        }

        // Linings and skirtings, face by face and piece by piece. A piece's share of a face runs
        // from one corner of the grid to the next; the first and the last have whatever of the
        // face lies beyond those as well.
        float backStart = WallEndOf(run, start: true) switch { WallEnd.OuterCorner => thickness, WallEnd.InnerCorner => -thickness, _ => 0f };
        float backEnd = length - WallEndOf(run, start: false) switch { WallEnd.OuterCorner => thickness, WallEnd.InnerCorner => -thickness, _ => 0f };
        var frontLinings = new List<WallLining>();
        var backLinings = new List<WallLining>();
        for (int along = 0; along < run.Pieces; along++)
        {
            float from = along == 0 ? -1f : along * CellSize - startOffset;
            float to = along == run.Pieces - 1 ? length + 1f : (along + 1) * CellSize - startOffset;
            foreach (bool front in (ReadOnlySpan<bool>)[true, false])
            {
                if (Finish(plan.Linings, along, front, shown?.LinedInward ?? -1, shown?.LinedOutward ?? -1) is >= 0 and var lined)
                {
                    (front ? frontLinings : backLinings).Add(new WallLining(from, to, Paint.Colours[lined]));
                }

                if (fitted is null)
                {
                    continue;
                }

                float faceFrom = MathF.Max(from, front ? 0f : backStart), faceTo = MathF.Min(to, front ? length : backEnd);
                (Cell cell, CellSide side) = EdgeOfPiece(along);
                int identity = ((cell.X * 83492791) ^ (cell.Z * 73856093) ^ (front ? 5 : 9)) | 1;

                // A cornice runs along the top of the piece's share of the face, over doors and windows alike.
                if (Finish(plan.Cornices, along, front, shown?.CornicedInward ?? -1, shown?.CornicedOutward ?? -1) is >= 0 and var corniced && faceTo - faceFrom > 0.02f)
                {
                    Vector2 top = front ? start + heading * faceFrom : start + heading * faceTo - outward * thickness;
                    fitted.Add(Joinery.Cornice(
                        new Vector3(top.X, run.Kind.Base + height, top.Y), front ? heading : -heading, faceTo - faceFrom, Paint.Colours[corniced], identity + 2));
                }

                if (Finish(plan.Skirtings, along, front, shown?.SkirtedInward ?? -1, shown?.SkirtedOutward ?? -1) is not (>= 0 and var skirted))
                {
                    continue;
                }

                // The skirting runs along the piece's share of the face, but not across a doorway -
                // and where a door is fitted, not under its architraves either.
                float done = faceFrom;
                void Skirt(float a, float b)
                {
                    if (b - a > 0.02f)
                    {
                        Vector2 foot = front ? start + heading * a : start + heading * b - outward * thickness;
                        fitted.Add(Joinery.Skirting(new Vector3(foot.X, run.Kind.Base, foot.Y), front ? heading : -heading, b - a, Paint.Colours[skirted], identity));
                    }
                }

                foreach ((float doorFrom, float doorTo, bool hung) in doorways)
                {
                    float reach = hung ? Joinery.ArchitraveReach : 0f;
                    if (doorTo + reach > faceFrom && doorFrom - reach < faceTo)
                    {
                        Skirt(done, MathF.Min(doorFrom - reach, faceTo));
                        done = MathF.Max(done, doorTo + reach);
                    }
                }

                Skirt(done, faceTo);
            }
        }

        return new Wall(start, end, height, brick)
        {
            Identity = (((run.Horizontal ? 1 : 2) * 73856093) ^ (run.I * 19349663) ^ (run.J * 83492791)) | 1,   // its bricks are told apart by where the wall begins
            Base = run.Kind.Base,
            AtStart = WallEndOf(run, start: true),
            AtEnd = WallEndOf(run, start: false),
            Openings = openings,
            FrontLinings = frontLinings,
            BackLinings = backLinings,
            BondLead = run.Lead,
        };
    }

    private static WallEnd WallEndOf(Run run, bool start)
    {
        End end = start ? StartEnd(run) : EndEnd(run);
        return end.Join switch
        {
            Join.Corner => IsInner(run, start) ? WallEnd.InnerCorner : WallEnd.OuterCorner,
            Join.Butts when end.Hidden => WallEnd.Abutting,
            _ => WallEnd.Free,
        };
    }
}
