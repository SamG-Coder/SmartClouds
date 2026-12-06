using System.Numerics;

namespace SmartEngine.Scene;

/// <summary>A rectangle lying on the ground, turned any way: how modules tell one another what ground something takes up.</summary>
/// <param name="Centre">Its middle (x, z), in metres.</param>
/// <param name="Along">Unit vector along one of its sides (x, z).</param>
/// <param name="HalfLength">Half its size along that side (m).</param>
/// <param name="HalfWidth">Half its size the other way (m).</param>
public readonly record struct GroundRectangle(Vector2 Centre, Vector2 Along, float HalfLength, float HalfWidth)
{
    /// <summary>How far a spot on the ground is from the rectangle: negative inside it.</summary>
    public float Beyond(Vector2 spot)
    {
        Vector2 from = spot - Centre;
        return MathF.Max(
            MathF.Abs(Vector2.Dot(from, Along)) - HalfLength,
            MathF.Abs(from.X * Along.Y - from.Y * Along.X) - HalfWidth);
    }
}
