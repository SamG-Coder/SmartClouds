using System.Numerics;
using SmartBuildings.Finishes;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Structure;

/// <summary>
/// A board standing upright: a box, so long, so high and so thick, of painted timber or of metal.
/// A door is one, and so are its frame, the architraves round it, a skirting, the plate of its
/// handle. What makes it a panelled door or a moulded architrave is the shape worked into its
/// front (<see cref="Moulding"/>), which the shaders draw: the box itself stays a box.
/// </summary>
/// <param name="Corner">The front's lower left corner as seen from the front (m).</param>
/// <param name="Along">The way the front runs from that corner to the right, on the ground (x, z); it is made a unit vector. The board's thickness lies behind its front.</param>
/// <param name="Length">Length of the front (m).</param>
/// <param name="Height">Its height (m).</param>
/// <param name="Thickness">Front to back (m).</param>
/// <param name="Material">What it is finished in: a <see cref="Paint"/>, or a <see cref="Metal"/>.</param>
public sealed record Board(Vector3 Corner, Vector2 Along, float Length, float Height, float Thickness, BuildingMaterial Material) : Part
{
    public Vector2 Along { get; } = Along.LengthSquared() > 1e-12f
        ? Vector2.Normalize(Along)
        : throw new ArgumentException("A board needs a direction.", nameof(Along));

    /// <summary>The shape worked into its front.</summary>
    public Moulding Front { get; init; } = Moulding.Flat;

    /// <summary>... and into its back.</summary>
    public Moulding Back { get; init; } = Moulding.Flat;

    /// <summary>For a front that is a strip: which way it runs, and how it ends.</summary>
    public StripEnds Ends { get; init; }

    /// <summary>True if it stands in the way: a door. False for what lies flat against a wall.</summary>
    public bool Solid { get; init; }

    /// <summary>A number of the board's own, by which its marks are told from another's (see <see cref="Wall.Identity"/>); 0 to have it numbered by its place in its building.</summary>
    public int Identity { get; init; }

    internal override int Piece => Identity;

    public override Part Placed(in Matrix3x2 onto)
    {
        Vector2 corner = Vector2.Transform(new Vector2(Corner.X, Corner.Z), onto);
        return new Board(new Vector3(corner.X, Corner.Y, corner.Y), Vector2.TransformNormal(Along, onto), Length, Height, Thickness, Material)
        {
            Front = Front,
            Back = Back,
            Ends = Ends,
            Solid = Solid,
            Identity = Identity,
        };
    }

    internal override void AddObstacles(List<Obstacle> obstacles)
    {
        if (Solid)
        {
            Vector2 back = new(Along.Y, -Along.X);
            Vector2 middle = new Vector2(Corner.X, Corner.Z) + Along * (0.5f * Length) + back * (0.5f * Thickness);
            obstacles.Add(new Obstacle(middle, Along, 0.5f * Length, 0.5f * Thickness, Corner.Y, Corner.Y + Height));
        }
    }

    internal override void AddFaces(FaceList faces)
    {
        if (Length <= 0f || Height <= 0f || Thickness <= 0f)
        {
            throw new InvalidOperationException("A board needs a length, a height and a thickness.");
        }

        Vector3 along = new(Along.X, 0f, Along.Y);
        Vector3 up = Vector3.UnitY;
        Vector3 outward = new(-along.Z, 0f, along.X);   // the way the front looks
        Vector3 back = -outward;

        // The front and the back: the back is the front's far side, seen the other way round.
        faces.AddFinished(Material, Front, (uint)Ends, Corner, along, Length, up, Height);
        faces.AddFinished(Material, Back, 0u, Corner + along * Length + back * Thickness, -along, Length, up, Height);

        // Its two ends, its top, and its underside if it is off the ground.
        faces.AddFinished(Material, Moulding.Flat, 0u, Corner + back * Thickness, outward, Thickness, up, Height);
        faces.AddFinished(Material, Moulding.Flat, 0u, Corner + along * Length, back, Thickness, up, Height);
        faces.AddFinished(Material, Moulding.Flat, 0u, Corner + up * Height, along, Length, back, Thickness);
        if (Corner.Y > 1e-3f)
        {
            faces.AddFinished(Material, Moulding.Flat, 0u, Corner + back * Thickness, along, Length, outward, Thickness);
        }
    }
}
