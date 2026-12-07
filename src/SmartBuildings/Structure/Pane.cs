using System.Numerics;
using SmartBuildings.Finishes;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Structure;

/// <summary>
/// A pane of glass standing upright: so long and so high, and no thickness to speak of. It is seen
/// through, and mirrors the sky and the ground the more the flatter it is looked along; the sun
/// shines through it, and nobody walks through it.
/// </summary>
/// <param name="Corner">Its lower left corner as seen from its front (m).</param>
/// <param name="Along">The way it runs from that corner to the right, on the ground (x, z); it is made a unit vector.</param>
/// <param name="Length">Its length (m).</param>
/// <param name="Height">Its height (m).</param>
public sealed record Pane(Vector3 Corner, Vector2 Along, float Length, float Height) : Part
{
    public Vector2 Along { get; } = Along.LengthSquared() > 1e-12f
        ? Vector2.Normalize(Along)
        : throw new ArgumentException("A pane needs a direction.", nameof(Along));

    /// <summary>What it is made of.</summary>
    public Glass Glass { get; init; } = Glass.Clear;

    public override Part Placed(in Matrix3x2 onto)
    {
        Vector2 corner = Vector2.Transform(new Vector2(Corner.X, Corner.Z), onto);
        return new Pane(new Vector3(corner.X, Corner.Y, corner.Y), Vector2.TransformNormal(Along, onto), Length, Height) { Glass = Glass };
    }

    internal override void AddObstacles(List<Obstacle> obstacles)
    {
        Vector2 middle = new Vector2(Corner.X, Corner.Z) + Along * (0.5f * Length);
        obstacles.Add(new Obstacle(middle, Along, 0.5f * Length, 0.006f, Corner.Y, Corner.Y + Height));
    }

    internal override void AddFaces(FaceList faces)
    {
        if (Length <= 0f || Height <= 0f)
        {
            throw new InvalidOperationException("A pane needs a length and a height.");
        }

        // Its two faces: the front, and the same seen from behind.
        Vector3 along = new(Along.X, 0f, Along.Y);
        Vector2 dust = new(Corner.X + Corner.Z, Corner.Y);
        faces.AddGlass(Glass, Corner, along, Length, Vector3.UnitY, Height, dust);
        faces.AddGlass(Glass, Corner + along * Length, -along, Length, Vector3.UnitY, Height, dust + new Vector2(5.3f, 0f));
    }
}
