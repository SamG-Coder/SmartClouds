using System.Numerics;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Structure;

/// <summary>
/// A piece of a stair cast in concrete: so many steps climbing one way, on a waist of concrete
/// that slopes up under them. Pieces put one after another along the way they climb are one
/// flight - each begins where the one before ends, under the steps as well as on them.
/// <para>
/// The underside slopes at the pitch of the steps, one riser below the line of their inner
/// corners; so the first piece of a flight, which stands on a floor, is solid under its first
/// step, and its underside rises off the floor from the foot of its second.
/// </para>
/// </summary>
/// <param name="Start">The foot of the first riser, at its left end as seen from below the steps, looking up them (x, z), in metres.</param>
/// <param name="Climbs">The way the steps climb, on the ground; it is made a unit vector.</param>
/// <param name="Width">Width of the steps (m).</param>
/// <param name="Foot">Height at which the first riser begins (m).</param>
/// <param name="Count">How many steps.</param>
/// <param name="Going">Each step's depth, front to back (m).</param>
/// <param name="Riser">Each step's height (m).</param>
/// <param name="Material">What it is cast in.</param>
public sealed record Steps(Vector2 Start, Vector2 Climbs, float Width, float Foot, int Count, float Going, float Riser, BuildingMaterial Material) : Part
{
    public Vector2 Climbs { get; } = Climbs.LengthSquared() > 1e-12f
        ? Vector2.Normalize(Climbs)
        : throw new ArgumentException("Steps need a way to climb.", nameof(Climbs));

    /// <summary>True for the first piece of a flight, which stands on the floor at its <see cref="Foot"/>: nothing of it goes below that.</summary>
    public bool OnFloor { get; init; }

    /// <summary>How much shorter than the others the last step is (m): for the last piece of a flight, where the slab it arrives at reaches a little way over its end.</summary>
    public float TopCut { get; init; }

    /// <summary>How far along the flight the piece begins (m): the concrete goes on from piece to piece.</summary>
    public float Run { get; init; }

    /// <summary>0 for steps cast by themselves; pieces of one building with the same other number are one pour.</summary>
    public int Pour { get; init; }

    /// <summary>What the steps are painted on top - treads and risers - or null for bare concrete.</summary>
    public Finishes.Paint? TopPaint { get; init; }

    /// <summary>What they are painted underneath and down their sides, or null for bare concrete.</summary>
    public Finishes.Paint? UnderPaint { get; init; }

    /// <summary>What is laid on the steps - a carpet, over every tread and down every riser - or null for none. It hides whatever they are painted with on top.</summary>
    public Finishes.FloorCovering? Covering { get; init; }

    internal override int Piece => Pour;

    public override Part Placed(in Matrix3x2 onto) =>
        new Steps(Vector2.Transform(Start, onto), Vector2.TransformNormal(Climbs, onto), Width, Foot, Count, Going, Riser, Material)
        {
            OnFloor = OnFloor,
            TopCut = TopCut,
            Run = Run,
            Pour = Pour,
            TopPaint = TopPaint,
            UnderPaint = UnderPaint,
            Covering = Covering,
        };

    /// <summary>Height of the underside above the piece's foot, so far along it (m): one riser under the line of the steps' inner corners - and for a piece on the floor, no lower than the floor.</summary>
    private float Under(float along)
    {
        float under = (along / Going - 1f) * Riser;
        return OnFloor ? MathF.Max(under, 0f) : under;
    }

    /// <summary>Where a step ends, along the piece (m).</summary>
    private float EndOf(int step) => (step + 1) * Going - (step == Count - 1 ? TopCut : 0f);

    internal override void AddObstacles(List<Obstacle> obstacles)
    {
        // A box to a step: from the underside where the step begins - what a head meets first - to its tread.
        // Underfoot each is a slope, from the foot of its riser to the back of its tread: a flight is
        // climbed, the feet rising all the way, and not sixteen kerbs taken one after another.
        Vector2 right = new(-Climbs.Y, Climbs.X);
        for (int step = 0; step < Count; step++)
        {
            float from = step * Going, to = EndOf(step);
            Vector2 middle = Start + right * (0.5f * Width) + Climbs * (0.5f * (from + to));
            obstacles.Add(new Obstacle(middle, Climbs, 0.5f * (to - from), 0.5f * Width, Foot + Under(from), Foot + (step + 1) * Riser, Rise: Riser));
        }
    }

    internal override void AddFaces(FaceList faces)
    {
        if (Count < 1 || Width <= 0f || Going <= 0f || Riser <= 0f || TopCut < 0f || TopCut >= Going)
        {
            throw new InvalidOperationException("Steps need a width, a going and a riser, and a last step with some depth left to it.");
        }

        // As seen from below the steps looking up them: right along the risers, forward up the flight.
        // A face of the steps: in its paint if it has one, otherwise the concrete.
        void Face(bool onTop, Laying laying, Vector3 origin, Vector3 along, float width, Vector3 rises, float height, Vector2 pattern, float direction = 1f, int cut = -1)
        {
            if ((onTop ? TopPaint : UnderPaint) is { } paint)
            {
                faces.AddFinished(paint, Finishes.Moulding.Lining, 0u, origin, along, width, rises, height, pattern, cut: cut);
            }
            else
            {
                faces.Add(Material, laying, origin, along, width, rises, height, pattern, direction, cut: cut);
            }
        }

        Vector3 forward = new(Climbs.X, 0f, Climbs.Y);
        Vector3 right = new(-Climbs.Y, 0f, Climbs.X);
        Vector3 up = Vector3.UnitY;
        Vector3 start = new(Start.X, Foot, Start.Y);
        float pitch = MathF.Atan2(Riser, Going);
        Vector3 upTheSlope = forward * MathF.Cos(pitch) + up * MathF.Sin(pitch);
        float end = EndOf(Count - 1);

        for (int step = 0; step < Count; step++)
        {
            float from = step * Going, to = EndOf(step), depth = to - from;
            float foot = step * Riser, tread = foot + Riser;

            // The concrete as if it were unfolded flat: up a riser, back along a tread, up the next.
            float unfolded = (Run / Going + step) * (Going + Riser);
            if (Covering is { } covering)
            {
                // Laid over it, one piece from the foot of the flight to its head: down each riser in front of the
                // concrete, over each tread above it, and its edge showing down both sides of the stair.
                float t = covering.Thickness;
                float below = step == 0 && Run == 0f ? 0f : t;                     // what it comes down onto: the floor, or itself on the tread below
                float beyond = step == Count - 1 && TopCut > 0f ? t : 0f;          // the last tread of a flight goes on to where the floor begins
                Vector3 front = start + forward * (from - t);
                faces.AddCovering(covering, front + up * (foot + below), right, Width, up, Riser + t - below, new Vector2(Start.X + Start.Y, unfolded));
                faces.AddCovering(covering, front + up * (tread + t), right, Width, forward, depth + beyond, new Vector2(Start.X + Start.Y, unfolded + Riser));
                faces.AddCovering(covering, front + right * Width + up * (foot + below), forward, t, up, Riser + t - below, default, edge: true);
                faces.AddCovering(covering, front + forward * t + up * (foot + below), -forward, t, up, Riser + t - below, default, edge: true);
                faces.AddCovering(covering, start + right * Width + forward * from + up * tread, forward, depth - t + beyond, up, t, default, edge: true);
                faces.AddCovering(covering, start + forward * (to - t + beyond) + up * tread, -forward, depth - t + beyond, up, t, default, edge: true);
            }
            else
            {
                Face(true, Laying.Courses, start + forward * from + up * foot, right, Width, up, Riser, new Vector2(0f, unfolded));
                Face(true, Laying.Beds, start + forward * from + up * tread, right, Width, forward, depth, new Vector2(0f, unfolded + Riser));
            }

            // Its two sides, each a rectangle under the tread down to where the underside is at
            // the step's far end, and under that the three-cornered piece down to the underside.
            float high = Under(to), low = Under(from);
            Vector2 side = new(Run + from, Foot);
            Face(false, Laying.Courses, start + right * Width + forward * from + up * high, forward, depth, up, tread - high, side + new Vector2(0f, high));
            Face(false, Laying.Courses, start + forward * to + up * high, -forward, depth, up, tread - high, side + new Vector2(depth + 40f, high), direction: -1f);
            if (high - low > 1e-4f)
            {
                Face(false, Laying.Courses, start + right * Width + forward * from + up * low, forward, depth, up, high - low, side + new Vector2(0f, low), cut: 1);
                Face(false, Laying.Courses, start + forward * to + up * low, -forward, depth, up, high - low, side + new Vector2(depth + 40f, low), direction: -1f, cut: 0);
            }
        }

        // The underside, sloping up from where it leaves the floor - or, for a piece that follows another, from where that one's ends.
        float leaves = OnFloor ? Going : 0f;
        if (end - leaves > 1e-4f)
        {
            Face(
                false, Laying.Courses, start + right * Width + forward * leaves + up * Under(leaves), -right, Width, upTheSlope,
                (end - leaves) / MathF.Cos(pitch), new Vector2(80f, (Run + leaves) / MathF.Cos(pitch)));
        }

        // Its far end: hidden while another piece follows, or a slab is arrived at.
        float last = Count * Riser;
        Face(false, Laying.Courses, start + right * Width + forward * end + up * Under(end), -right, Width, up, last - Under(end), new Vector2(120f, Under(end)));
    }
}
