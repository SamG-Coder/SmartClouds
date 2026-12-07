using System.Numerics;
using SmartBuildings.Finishes;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Structure;

/// <summary>The outline a run of moulding has.</summary>
public enum MouldingOutline
{
    /// <summary>A skirting: along the foot of a wall, flat, its top edge rounded over.</summary>
    Skirting = 2,

    /// <summary>A cornice: along the top of a wall, a cove hollowed out between the wall and the ceiling.</summary>
    Cornice = 3,
}

/// <summary>
/// A run of moulding along a wall: one outline drawn out along its length, in paint. Unlike a
/// <see cref="Board"/> it is not a box with a shape shaded into its face - its curve is its own
/// shape, and shows against whatever is behind it.
/// </summary>
/// <param name="Corner">
/// Where it begins, on the face of the wall, as seen from in front of the wall (m): at the floor
/// for a skirting, at the ceiling for a cornice.
/// </param>
/// <param name="Along">The way the wall's face runs from there, to the right (x, z); it is made a unit vector.</param>
/// <param name="Length">How long it is (m).</param>
/// <param name="Outline">Which outline.</param>
/// <param name="Paint">What it is painted.</param>
public sealed record MouldingRun(Vector3 Corner, Vector2 Along, float Length, MouldingOutline Outline, Paint Paint) : Part
{
    /// <summary>Height of a skirting (m), and how far it stands out from the wall: 92 by 15 mm, its top edge rounded to its thickness.</summary>
    public const float SkirtingHeight = 0.092f, SkirtingThickness = 0.015f;

    /// <summary>How far a cornice reaches down the wall, and out along the ceiling (m): a cove with a face of about 90 mm.</summary>
    public const float CorniceReach = 0.065f;

    public Vector2 Along { get; } = Along.LengthSquared() > 1e-12f
        ? Vector2.Normalize(Along)
        : throw new ArgumentException("A moulding needs a direction.", nameof(Along));

    /// <summary>A number of the run's own, by which its brush marks are told from another's; 0 to have it numbered by its place in its building.</summary>
    public int Identity { get; init; }

    internal override int Piece => Identity;

    public override Part Placed(in Matrix3x2 onto)
    {
        Vector2 corner = Vector2.Transform(new Vector2(Corner.X, Corner.Z), onto);
        return new MouldingRun(new Vector3(corner.X, Corner.Y, corner.Y), Vector2.TransformNormal(Along, onto), Length, Outline, Paint) { Identity = Identity };
    }

    internal override void AddObstacles(List<Obstacle> obstacles)
    {
        // Too slight to be in anyone's way.
    }

    internal override void AddFaces(FaceList faces)
    {
        if (Length <= 0f)
        {
            throw new InvalidOperationException("A moulding needs a length.");
        }

        // The piece's two ways have to turn so that across x run looks out from the wall: a skirting
        // is measured up from the floor and so runs from its right end to its left, a cornice
        // down from the ceiling and from left to right.
        Vector3 along = new(Along.X, 0f, Along.Y);
        if (Outline == MouldingOutline.Skirting)
        {
            faces.AddMoulding(Paint, (uint)Outline, Corner + along * Length, Vector3.UnitY, SkirtingHeight, -along, Length, SkirtingThickness);
        }
        else
        {
            faces.AddMoulding(Paint, (uint)Outline, Corner, -Vector3.UnitY, CorniceReach, along, Length, CorniceReach);
        }
    }
}
