using System.Numerics;
using SmartEngine.Scene;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Structure;

/// <summary>The edges of a slab's top, as seen from its front: for saying what lies beyond each.</summary>
[Flags]
public enum SlabEdges
{
    None = 0,
    Left = 1,
    Right = 2,
    Front = 4,
    Back = 8,
    All = Left | Right | Front | Back,
}

/// <summary>
/// A flat slab: lying on the ground - a floor, a path, a drive - or, with a <see cref="Base"/>,
/// up on something: across the tops of walls, or as a step of a stair. Its top is what is mostly
/// seen; its edges show as far as it is thick; raised, its underside shows as well.
/// </summary>
/// <param name="Corner">The front's left corner as seen from the front (x, z), in metres.</param>
/// <param name="Along">Direction of the front, from that corner to the right; it is made a unit vector. The slab lies behind its front.</param>
/// <param name="Length">Length of the front (m).</param>
/// <param name="Width">Front to back (m).</param>
/// <param name="Height">How far its top stands above the ground (m).</param>
/// <param name="Material">What it is made of.</param>
public sealed record Slab(Vector2 Corner, Vector2 Along, float Length, float Width, float Height, BuildingMaterial Material) : Part
{
    public Vector2 Along { get; } = Along.LengthSquared() > 1e-12f
        ? Vector2.Normalize(Along)
        : throw new ArgumentException("A slab needs a direction.", nameof(Along));

    /// <summary>Where the corner lies in the pattern the slab is divided by (m): slabs that share a pattern have their grooves in line.</summary>
    public Vector2 PatternStart { get; init; }

    /// <summary>0 for a slab poured by itself; slabs of one building with the same other number are one pour, however many rectangles it takes.</summary>
    public int Pour { get; init; }

    internal override int Piece => Pour;

    /// <summary>
    /// The edges the ground comes up to (a path across a lawn has it on every side): they are
    /// tooled smooth, and dirty. None for a floor between walls.
    /// </summary>
    public SlabEdges GroundAt { get; init; } = SlabEdges.All;

    /// <summary>
    /// The edges past which more of the same concrete goes on, in another slab of the pour or in
    /// something laid by someone else: a groove runs along each, as between any two slabs.
    /// </summary>
    public SlabEdges JoinedAt { get; init; }

    /// <summary>Height of its underside above the ground (m): 0 for a slab that lies on the ground. <see cref="Height"/> is its thickness above that.</summary>
    public float Base { get; init; }

    /// <summary>What its top is painted with, or null for bare concrete.</summary>
    public Finishes.Paint? TopPaint { get; init; }

    /// <summary>What its underside is painted with, if it is raised: the ceiling of what is below it. Null for bare concrete.</summary>
    public Finishes.Paint? UnderPaint { get; init; }

    /// <summary>What is laid on its top - a carpet - or null for none. It hides whatever the top is painted with.</summary>
    public Finishes.FloorCovering? Covering { get; init; }

    /// <summary>
    /// How far in from each edge of the slab its covering stops (m): x from its left edge, y from
    /// its front, z from its right, w from its back. A slab reaches under the walls that stand
    /// along its edges; what is laid on it does not.
    /// </summary>
    public Vector4 CoveringInset { get; init; }

    public override Part Placed(in Matrix3x2 onto) =>
        new Slab(Vector2.Transform(Corner, onto), Vector2.TransformNormal(Along, onto), Length, Width, Height, Material)
        {
            PatternStart = PatternStart,
            GroundAt = GroundAt,
            JoinedAt = JoinedAt,
            Pour = Pour,
            Base = Base,
            TopPaint = TopPaint,
            UnderPaint = UnderPaint,
            Covering = Covering,
            CoveringInset = CoveringInset,
        };

    /// <summary>The middle of the slab on the ground.</summary>
    private Vector2 Middle => Corner + Along * (0.5f * Length) + new Vector2(Along.Y, -Along.X) * (0.5f * Width);

    internal override void AddPaving(List<GroundRectangle> paving)
    {
        // Only a slab that lies on the ground keeps anything from growing.
        if (Base < 0.01f)
        {
            paving.Add(new GroundRectangle(Middle, Along, 0.5f * Length, 0.5f * Width));
        }
    }

    internal override void AddObstacles(List<Obstacle> obstacles) =>
        obstacles.Add(new Obstacle(Middle, Along, 0.5f * Length, 0.5f * Width, Base, Base + Height));

    internal override void AddFaces(FaceList faces)
    {
        if (Length <= 0f || Width <= 0f || Height < 0f)
        {
            throw new InvalidOperationException("A slab needs a length and a width, and cannot lie below the ground.");
        }

        Vector3 along = new(Along.X, 0f, Along.Y);
        Vector3 up = Vector3.UnitY;
        Vector3 outward = new(-along.Z, 0f, along.X);
        Vector3 back = -outward;
        Vector3 corner = new(Corner.X, Base, Corner.Y);

        // What is laid on it: its top a little above the slab's, and its edge all round where it stops.
        float laidLength = Length - CoveringInset.X - CoveringInset.Z, laidWidth = Width - CoveringInset.Y - CoveringInset.W;
        if (Covering is not null && laidLength > 0f && laidWidth > 0f)
        {
            Vector3 laid = corner + up * Height + along * CoveringInset.X + back * CoveringInset.Y;
            Vector2 onFloor = PatternStart + new Vector2(CoveringInset.X, CoveringInset.Y);
            faces.AddCovering(Covering, laid + up * Covering.Thickness, along, laidLength, back, laidWidth, onFloor);
            ReadOnlySpan<(Vector3 Origin, Vector3 Along, float Length)> edges =
            [
                (laid, along, laidLength),
                (laid + along * laidLength, back, laidWidth),
                (laid + along * laidLength + back * laidWidth, -along, laidLength),
                (laid + back * laidWidth, outward, laidWidth),
            ];

            foreach ((Vector3 origin, Vector3 direction, float length) in edges)
            {
                faces.AddCovering(Covering, origin, direction, length, up, Covering.Thickness, onFloor, edge: true);
            }
        }

        // The top: for a slab the pattern runs along the front and from front to back.
        if (TopPaint is not null)
        {
            faces.AddFinished(TopPaint, Finishes.Moulding.Lining, 0u, corner + up * Height, along, Length, back, Width, PatternStart);
        }
        else
        {
            faces.Add(
                Material, Laying.Beds, corner + up * Height, along, Length, back, Width, PatternStart, extra: (int)GroundAt + 16 * (int)JoinedAt);
        }

        // Raised, its underside: painted as a ceiling, or the bare concrete the formwork left.
        if (Base > 0.01f)
        {
            if (UnderPaint is not null)
            {
                faces.AddFinished(UnderPaint, Finishes.Moulding.Lining, 0u, corner + back * Width, along, Length, outward, Width, PatternStart);
            }
            else
            {
                faces.Add(Material, Laying.Courses, corner + back * Width, along, Length, outward, Width, Vector2.Zero);
            }
        }


        // The four edges, as far as they stand out of the ground.
        ReadOnlySpan<(Vector3 Origin, Vector3 Along, float Length)> sides =
        [
            (corner, along, Length),
            (corner + along * Length, back, Width),
            (corner + along * Length + back * Width, -along, Length),
            (corner + back * Width, outward, Width),
        ];

        foreach ((Vector3 origin, Vector3 direction, float length) in sides)
        {
            faces.Add(Material, Laying.Courses, origin, direction, length, up, Height, Vector2.Zero);
        }
    }
}
