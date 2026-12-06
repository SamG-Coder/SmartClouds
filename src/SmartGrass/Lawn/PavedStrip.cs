using System.Numerics;

namespace SmartGrass.Lawn;

/// <summary>
/// A straight strip of ground that is not lawn, because something else (a road) lies there.
/// Nothing grows on it and the lawn does not draw the ground under it; whoever put it there does.
/// </summary>
/// <param name="Point">A point on the strip's centre line (x, z), in metres.</param>
/// <param name="Along">Unit vector along the strip (x, z).</param>
/// <param name="HalfWidth">Half the strip's width in metres; 0 for no strip at all.</param>
public readonly record struct PavedStrip(Vector2 Point, Vector2 Along, float HalfWidth)
{
    /// <summary>No paving: lawn everywhere.</summary>
    public static readonly PavedStrip None = new(Vector2.Zero, Vector2.UnitX, 0f);

    /// <summary>How far a spot on the ground is from the strip: negative on it, positive on the lawn.</summary>
    public float Beyond(Vector2 ground)
    {
        Vector2 from = ground - Point;
        return MathF.Abs(from.X * Along.Y - from.Y * Along.X) - HalfWidth;
    }

    /// <summary>True if a whole rectangle of ground (given by two opposite corners) lies on the strip.</summary>
    public bool Covers(Vector2 min, Vector2 max) =>
        HalfWidth > 0f
        && Beyond(min) < 0f && Beyond(max) < 0f
        && Beyond(new Vector2(min.X, max.Y)) < 0f && Beyond(new Vector2(max.X, min.Y)) < 0f;
}
