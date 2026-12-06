using System.Numerics;

namespace SmartGrass.Lawn;

/// <summary>
/// A straight strip of ground that is not lawn, because something else (a road, a path, a row of
/// bricks) lies there. Nothing grows on it, and whoever put it there draws over the lawn's ground.
/// The lawn can be told of up to <see cref="Most"/> of them.
/// </summary>
/// <param name="Point">A point on the strip's centre line (x, z), in metres.</param>
/// <param name="Along">Unit vector along the strip (x, z).</param>
/// <param name="HalfWidth">Half the strip's width in metres.</param>
public readonly record struct PavedStrip(Vector2 Point, Vector2 Along, float HalfWidth)
{
    /// <summary>The most strips the lawn can leave bare at once (PAVED_MOST in Shaders/include/paving.glsl).</summary>
    public const int Most = 6;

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

    /// <summary>
    /// The strip as the shaders take it: xy = unit vector across it, z = where its middle is along
    /// that vector (m), w = half its width (m).
    /// </summary>
    internal Vector4 AsLine()
    {
        Vector2 across = new(Along.Y, -Along.X);
        return new Vector4(across, Vector2.Dot(Point, across), HalfWidth);
    }
}
