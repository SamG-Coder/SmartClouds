using System.Numerics;

namespace SmartEngine.Scene.Collision;

/// <summary>
/// Something solid, as far as anyone moving about is concerned: a box standing upright, turned
/// any way about the vertical. A wall is a few of these (one for each piece between and around
/// its openings), a pier or a slab one.
/// </summary>
/// <param name="Centre">The middle of its footprint (x, z), in metres.</param>
/// <param name="Along">Unit vector along one side of the footprint (x, z).</param>
/// <param name="HalfLength">Half the footprint's size along that side (m).</param>
/// <param name="HalfWidth">Half its size the other way (m).</param>
/// <param name="Bottom">Height of its underside (m): above the ground for something overhead, like the wall over a doorway.</param>
/// <param name="Top">Height of its top (m).</param>
/// <param name="Rise">
/// For something that is climbed and not stepped onto - a step of a stair: how much lower than its
/// <paramref name="Top"/> it is taken to be underfoot at the end it is come to first, the end
/// <paramref name="Along"/> points away from (m). Feet go up a flight as up a slope, from the foot of each
/// riser to the back of its tread, and not in jolts; what stops a body is still the box. 0 for a level top.
/// </param>
public readonly record struct Obstacle(Vector2 Centre, Vector2 Along, float HalfLength, float HalfWidth, float Bottom, float Top, float Rise = 0f)
{
    /// <summary>How high it is underfoot at a spot within its footprint (m): its top, or for something climbed, as far up its slope as the spot is.</summary>
    public float TopAt(Vector2 spot) =>
        Rise == 0f ? Top : Top - Rise * (0.5f - Math.Clamp(Vector2.Dot(spot - Centre, Along) / (2f * HalfLength), -0.5f, 0.5f));

    /// <summary>A spot measured from the middle of the footprint: x along it, y across it.</summary>
    internal Vector2 ToOwn(Vector2 spot)
    {
        Vector2 from = spot - Centre;
        return new Vector2(Vector2.Dot(from, Along), from.X * -Along.Y + from.Y * Along.X);
    }

    /// <summary>A direction given along and across the footprint, as a direction on the ground.</summary>
    internal Vector2 FromOwn(Vector2 direction) => Along * direction.X + new Vector2(-Along.Y, Along.X) * direction.Y;

    /// <summary>True if a spot on the ground lies within the footprint.</summary>
    public bool Covers(Vector2 spot)
    {
        Vector2 own = ToOwn(spot);
        return MathF.Abs(own.X) <= HalfLength && MathF.Abs(own.Y) <= HalfWidth;
    }

    /// <summary>The square of ground, with sides east-west and north-south, that the footprint fits in: its least and greatest x and z.</summary>
    internal (Vector2 Min, Vector2 Max) Bounds()
    {
        Vector2 reach = new(
            MathF.Abs(Along.X) * HalfLength + MathF.Abs(Along.Y) * HalfWidth,
            MathF.Abs(Along.Y) * HalfLength + MathF.Abs(Along.X) * HalfWidth);
        return (Centre - reach, Centre + reach);
    }
}
