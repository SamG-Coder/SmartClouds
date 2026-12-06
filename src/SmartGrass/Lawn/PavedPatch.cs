using System.Numerics;

namespace SmartGrass.Lawn;

/// <summary>
/// A rectangle of ground that is not lawn, because something else (a slab, a path, a floor) lies
/// there. Nothing grows on it, and whoever put it there draws over the lawn's ground. The lawn can
/// be told of up to <see cref="Most"/> of them, besides its <see cref="PavedStrip"/>s.
/// </summary>
/// <param name="Centre">The middle of the rectangle (x, z), in metres.</param>
/// <param name="Along">Unit vector along one of its sides (x, z).</param>
/// <param name="HalfLength">Half its size along that side (m).</param>
/// <param name="HalfWidth">Half its size the other way (m).</param>
public readonly record struct PavedPatch(Vector2 Centre, Vector2 Along, float HalfLength, float HalfWidth)
{
    /// <summary>The most patches the lawn can leave bare at once (PATCHES_MOST in Shaders/include/paving.glsl).</summary>
    public const int Most = 32;

    /// <summary>How far a spot on the ground is from the patch: negative on it, positive on the lawn.</summary>
    public float Beyond(Vector2 ground)
    {
        Vector2 from = ground - Centre;
        float along = MathF.Abs(Vector2.Dot(from, Along)) - HalfLength;
        float across = MathF.Abs(from.X * Along.Y - from.Y * Along.X) - HalfWidth;
        return MathF.Max(along, across);
    }

    /// <summary>True if a whole rectangle of ground (given by two opposite corners) lies on the patch.</summary>
    public bool Covers(Vector2 min, Vector2 max) =>
        Beyond(min) < 0f && Beyond(max) < 0f
        && Beyond(new Vector2(min.X, max.Y)) < 0f && Beyond(new Vector2(max.X, min.Y)) < 0f;

    /// <summary>The patch as the shaders take it, in two parts: xy = its middle, zw = unit vector along it ...</summary>
    internal Vector4 Place => new(Centre, Along.X, Along.Y);

    /// <summary>... and xy = half its size along that vector and across it (m).</summary>
    internal Vector4 Size => new(HalfLength, HalfWidth, 0f, 0f);
}
