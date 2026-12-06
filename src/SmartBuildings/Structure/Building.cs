using System.Numerics;

namespace SmartBuildings.Structure;

/// <summary>A building: a name and the parts it is made of. (<see cref="BuildingPlan"/> is the easy way to make one.)</summary>
public sealed record Building(string Name, IReadOnlyList<Part> Parts)
{
    /// <summary>The same building somewhere else.</summary>
    /// <param name="at">Where the point (0, 0) of its plan goes (x, z), in metres.</param>
    /// <param name="turnDegrees">How far it is turned about that point, clockwise as seen from above: 90 turns what faced south to face west.</param>
    public Building Placed(Vector2 at, float turnDegrees = 0f)
    {
        Matrix3x2 onto = Matrix3x2.CreateRotation(turnDegrees * (MathF.PI / 180f)) * Matrix3x2.CreateTranslation(at);
        return this with { Parts = [.. Parts.Select(part => part.Placed(in onto))] };
    }
}
