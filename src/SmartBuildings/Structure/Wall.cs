using System.Numerics;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Structure;

/// <summary>How a wall ends.</summary>
public enum WallEnd
{
    /// <summary>It stops, and its end shows.</summary>
    Free,

    /// <summary>It stops against something that hides its end: a pier, the face of another wall.</summary>
    Abutting,

    /// <summary>It meets another wall at a corner that sticks out. The two fronts meet at the corner; the back stops short of it by the other wall's thickness.</summary>
    OuterCorner,

    /// <summary>It meets another wall at a corner that goes in. The two fronts meet at the corner; the back runs on past it by the other wall's thickness.</summary>
    InnerCorner,
}

/// <summary>A stretch of one side of a wall that is lined and painted, instead of showing what the wall is built of.</summary>
/// <param name="From">Where it begins, measured along the wall's front from its start (m) - for the back as well.</param>
/// <param name="To">Where it ends.</param>
/// <param name="Paint">What the lining is painted with.</param>
public readonly record struct WallLining(float From, float To, Finishes.Paint Paint);

/// <summary>
/// A straight wall standing on the ground - or on a slab, <see cref="Base"/> above it - with any number of openings through it.
/// <para>
/// Its front is the side that has <see cref="Start"/> on the left and <see cref="End"/> on the
/// right; the wall's thickness lies behind that. Both sides show the same units - the back is the
/// far side of the bricks of the front - and so do the top, the ends and the sides of the openings.
/// Walls that meet at a corner are taken to be equally thick.
/// </para>
/// </summary>
/// <param name="Start">Where the foot of the front begins (x, z), in metres.</param>
/// <param name="End">Where it ends.</param>
/// <param name="Height">Height of the wall (m).</param>
/// <param name="Material">What it is built of.</param>
public sealed record Wall(Vector2 Start, Vector2 End, float Height, BuildingMaterial Material) : Part
{
    /// <summary>Height of the wall's foot above the ground (m): 0 unless it stands on something.</summary>
    public float Base { get; init; }

    /// <summary>
    /// A number of the wall's own, by which its bricks are told from another wall's: give it, and
    /// the wall looks the same whatever else is built or taken away around it. 0 to have the wall
    /// numbered by its place in its building.
    /// </summary>
    public int Identity { get; init; }

    internal override int Piece => Identity;

    /// <summary>Front to back (m). One unit's width unless set.</summary>
    public float Thickness { get; init; } = Material.Coursing.UnitWidth;

    public WallEnd AtStart { get; init; }

    public WallEnd AtEnd { get; init; }

    /// <summary>
    /// The openings through it, in any order. They must not overlap, and must lie clear of a corner
    /// that sticks out; one may run right to an end that stops against something, which is then its side.
    /// </summary>
    public IReadOnlyList<Opening> Openings { get; init; } = [];

    /// <summary>The stretches of its front that are lined and painted; they must not overlap. The rest shows the wall itself.</summary>
    public IReadOnlyList<WallLining> FrontLinings { get; init; } = [];

    /// <summary>The same for its back.</summary>
    public IReadOnlyList<WallLining> BackLinings { get; init; } = [];

    /// <summary>
    /// Where the wall begins in the pattern its units are laid in (m): 0 if a unit of course 0
    /// begins exactly at the start, less if the start is a joint (a wall that abuts something).
    /// </summary>
    public float BondLead { get; init; }

    /// <summary>1 to lay the wall as if it began one course up, which swaps the courses that begin with a whole unit and those that do not; walls round a corner from one another differ in this.</summary>
    public int BondCourse { get; init; }

    public override Part Placed(in Matrix3x2 onto) =>
        this with { Start = Vector2.Transform(Start, onto), End = Vector2.Transform(End, onto) };

    private readonly record struct Panel(float From, float To, float Bottom, float Top);

    internal override void AddObstacles(List<Obstacle> obstacles)
    {
        // The wall as so many boxes: one for each piece between, under and over its openings.
        Vector2 run = End - Start;
        float length = run.Length();
        Vector2 along = run / length;
        Vector2 back = new(along.Y, -along.X);
        foreach (Panel panel in Panels(SortedOpenings(0f, length), 0f, length))
        {
            Vector2 middle = Start + along * (0.5f * (panel.From + panel.To)) + back * (0.5f * Thickness);
            obstacles.Add(new Obstacle(
                middle, along, 0.5f * (panel.To - panel.From), 0.5f * Thickness, Base + panel.Bottom, Base + panel.Top));
        }
    }

    internal override void AddFaces(FaceList faces)
    {
        Vector2 run = End - Start;
        float length = run.Length();
        if (length < 1e-3f || Height <= 0f || Thickness <= 0f)
        {
            throw new InvalidOperationException("A wall needs a length, a height and a thickness.");
        }

        Vector3 along = new(run.X / length, 0f, run.Y / length);
        Vector3 up = Vector3.UnitY;
        Vector3 outward = new(-along.Z, 0f, along.X);   // the way the front looks
        Vector3 back = -outward;
        Vector3 foot = new(Start.X, Base, Start.Y);
        Coursing coursing = Material.Coursing;
        float thickness = Thickness;
        Vector2 bond = new(BondLead, BondCourse * coursing.CourseHeight);

        // A point of the wall: so far along the front, so high, so deep behind the front.
        Vector3 At(float far, float high, float deep) => foot + along * far + up * high + back * deep;

        // Where the back and the top begin and end, measured as the front is, from the wall's start.
        float backStart = AtStart switch { WallEnd.OuterCorner => thickness, WallEnd.InnerCorner => -thickness, _ => 0f };
        float backEnd = length - AtEnd switch { WallEnd.OuterCorner => thickness, WallEnd.InnerCorner => -thickness, _ => 0f };

        // At a corner that sticks out the two walls share a square of top: it goes to the wall that
        // ends there. At one that goes in there is a square neither reaches: the wall that ends there fills it.
        float topStart = AtStart == WallEnd.OuterCorner ? thickness : 0f;
        float topEnd = AtEnd == WallEnd.InnerCorner ? length + thickness : length;

        Opening[] openings = SortedOpenings(MathF.Max(backStart, 0f), MathF.Min(backEnd, length));

        // The front and the back, each cut into rectangles round the openings - and those where a
        // lining begins or ends: a lined stretch is painted, the rest is the wall's own units.
        foreach (Panel panel in Panels(openings, 0f, length))
        {
            foreach ((float from, float to, Finishes.Paint? paint) in Stretches(panel, FrontLinings))
            {
                if (paint is null)
                {
                    faces.Add(
                        Material, Laying.Courses, At(from, panel.Bottom, 0f), along, to - from, up, panel.Top - panel.Bottom,
                        bond + new Vector2(from, panel.Bottom));
                }
                else
                {
                    faces.AddFinished(
                        paint, Finishes.Moulding.Lining, 0u, At(from, panel.Bottom, 0f), along, to - from, up, panel.Top - panel.Bottom,
                        new Vector2(from, panel.Bottom));
                }
            }
        }

        foreach (Panel panel in Panels(openings, backStart, backEnd))
        {
            foreach ((float from, float to, Finishes.Paint? paint) in Stretches(panel, BackLinings))
            {
                if (paint is null)
                {
                    faces.Add(
                        Material, Laying.Courses, At(to, panel.Bottom, thickness), -along, to - from, up, panel.Top - panel.Bottom,
                        bond + new Vector2(to, panel.Bottom), direction: -1f);
                }
                else
                {
                    faces.AddFinished(
                        paint, Finishes.Moulding.Lining, 0u, At(to, panel.Bottom, thickness), -along, to - from, up, panel.Top - panel.Bottom,
                        new Vector2(length - to, panel.Bottom));
                }
            }
        }

        // The top: the beds of the last course. (For beds the pattern runs along the wall and across
        // its thickness, and the course is said by the height of its middle.)
        faces.Add(
            Material, Laying.Beds, At(topStart, Height, 0f), along, topEnd - topStart, back, thickness,
            new Vector2(BondLead + topStart, 0f), extra: bond.Y + Height - 0.5f * coursing.UnitHeight);

        // The ends that show. Each is the next face round a corner from the front, so its courses
        // begin the other way wherever the face before it is an even number of steps long.
        if (AtStart == WallEnd.Free)
        {
            int swap = Coursing.CourseSwap(coursing.StepsIn(thickness + coursing.Joint));
            foreach ((float bottom, float top) in EndPanels(openings, 0f))
            {
                faces.Add(
                    Material, Laying.Courses, At(0f, bottom, thickness), outward, thickness, up, top - bottom,
                    new Vector2(0f, bottom + bond.Y + swap * coursing.CourseHeight));
            }
        }

        if (AtEnd == WallEnd.Free)
        {
            int swap = Coursing.CourseSwap(coursing.StepsIn(length + BondLead + coursing.Joint));
            foreach ((float bottom, float top) in EndPanels(openings, length))
            {
                faces.Add(
                    Material, Laying.Courses, At(length, bottom, 0f), back, thickness, up, top - bottom,
                    new Vector2(0f, bottom + bond.Y + swap * coursing.CourseHeight));
            }
        }

        // Inside every opening: its two sides, its sill and the underside of the wall over it.
        foreach (Opening opening in openings)
        {
            int swap = Coursing.CourseSwap(coursing.StepsIn(opening.Start + BondLead + coursing.Joint));
            faces.Add(
                Material, Laying.Courses, At(opening.Start, opening.Sill, 0f), back, thickness, up, opening.Height,
                new Vector2(0f, opening.Sill + bond.Y + swap * coursing.CourseHeight));
            faces.Add(
                Material, Laying.Courses, At(opening.End, opening.Sill, thickness), outward, thickness, up, opening.Height,
                new Vector2(0f, opening.Sill + bond.Y));

            if (opening.Sill > 0f)
            {
                faces.Add(
                    Material, Laying.Beds, At(opening.Start, opening.Sill, 0f), along, opening.Width, back, thickness,
                    new Vector2(BondLead + opening.Start, 0f), extra: bond.Y + opening.Sill - 0.5f * coursing.UnitHeight);
            }

            if (opening.Head < Height)
            {
                faces.Add(
                    Material, Laying.Beds, At(opening.Start, opening.Head, thickness), along, opening.Width, outward, thickness,
                    new Vector2(BondLead + opening.Start, 0f), extra: bond.Y + opening.Head + 0.5f * coursing.UnitHeight);
            }
        }
    }

    /// <summary>The openings from the start of the wall to its end, checked: each has to lie between <paramref name="from"/> and <paramref name="to"/>, within the wall's height, and clear of the others.</summary>
    private Opening[] SortedOpenings(float from, float to)
    {
        Opening[] openings = [.. Openings.OrderBy(opening => opening.Start)];
        float clear = from;
        foreach (Opening opening in openings)
        {
            const float Slack = 1e-4f;
            if (opening.Width <= 0f || opening.Height <= 0f || opening.Sill < 0f || opening.Head > Height + Slack
                || opening.Start < clear - Slack || opening.End > to + Slack)
            {
                throw new InvalidOperationException(
                    $"The opening {opening} does not fit its wall: openings have to lie within the wall, clear of its corners and of one another.");
            }

            clear = opening.End;
        }

        return openings;
    }

    /// <summary>A rectangle of the wall's side as the stretches it is cut into by linings, each with its paint - or none, where the wall itself shows.</summary>
    private static IEnumerable<(float From, float To, Finishes.Paint? Paint)> Stretches(Panel panel, IReadOnlyList<WallLining> linings)
    {
        float done = panel.From;
        if (linings.Count > 0)
        {
            foreach (WallLining lining in linings.OrderBy(lining => lining.From))
            {
                float from = MathF.Max(lining.From, done), to = MathF.Min(lining.To, panel.To);
                if (to - from <= 1e-4f)
                {
                    continue;
                }

                if (from - done > 1e-4f)
                {
                    yield return (done, from, null);
                }

                yield return (from, to, lining.Paint);
                done = to;
            }
        }

        if (panel.To - done > 1e-4f)
        {
            yield return (done, panel.To, null);
        }
    }

    /// <summary>What shows of an end of the wall, so far along it: all of its height, or - where an opening runs right to that end - what is under and over the opening.</summary>
    private IEnumerable<(float Bottom, float Top)> EndPanels(Opening[] openings, float at)
    {
        const float Slack = 1e-3f;
        foreach (Opening opening in openings)
        {
            if (MathF.Abs(opening.Start - at) < Slack || MathF.Abs(opening.End - at) < Slack)
            {
                if (opening.Sill > 0f)
                {
                    yield return (0f, opening.Sill);
                }

                if (opening.Head < Height)
                {
                    yield return (opening.Head, Height);
                }

                yield break;
            }
        }

        yield return (0f, Height);
    }

    /// <summary>The wall's side from <paramref name="from"/> to <paramref name="to"/> as rectangles that leave the openings out.</summary>
    private IEnumerable<Panel> Panels(Opening[] openings, float from, float to)
    {
        float done = from;
        foreach (Opening opening in openings)
        {
            if (opening.Start > done)
            {
                yield return new Panel(done, opening.Start, 0f, Height);
            }

            if (opening.Sill > 0f)
            {
                yield return new Panel(opening.Start, opening.End, 0f, opening.Sill);
            }

            if (opening.Head < Height)
            {
                yield return new Panel(opening.Start, opening.End, opening.Head, Height);
            }

            done = opening.End;
        }

        if (to > done)
        {
            yield return new Panel(done, to, 0f, Height);
        }
    }
}
