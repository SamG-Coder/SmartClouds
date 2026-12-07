using System.Numerics;

namespace SmartGrass.Rendering;

/// <summary>
/// Fits the shadow map to what needs shadows: a box seen from the sun's direction that just
/// contains every plant that can cast a shadow into view. The closer the camera is to the ground,
/// the smaller that box, and the finer the shadows.
/// </summary>
internal static class SunShadow
{
    /// <summary>Width and height of the shadow map in texels.</summary>
    public const uint MapSize = 4096;

    /// <summary>The box's width is rounded up to a multiple of this (m), so that it changes rarely as the camera moves.</summary>
    private const float SizeStep = 0.5f;

    /// <summary>Space (m) left in front of and behind the casters along the sun's direction.</summary>
    private const float DepthMargin = 0.5f;

    /// <param name="toSun">Unit vector towards the sun.</param>
    /// <param name="boundsMin">Corner of the box around the shadow casters.</param>
    /// <param name="boundsMax">Opposite corner; if it is below <paramref name="boundsMin"/> there are no casters.</param>
    /// <param name="texelSize">Metres one texel of the map covers.</param>
    /// <returns>World to the shadow map's clip space.</returns>
    /// <param name="mapSize">The map's side in texels.</param>
    public static Matrix4x4 Fit(Vector3 toSun, Vector3 boundsMin, Vector3 boundsMax, out float texelSize, uint mapSize = MapSize)
    {
        if (boundsMin.X > boundsMax.X || toSun.Y <= 0f)
        {
            texelSize = SizeStep / mapSize;
            return Matrix4x4.Identity;
        }

        // Look along the sunlight. Any 'up' will do as long as it is fixed in the world and not
        // parallel to the light.
        Vector3 up = MathF.Abs(toSun.Z) < 0.99f ? Vector3.UnitZ : Vector3.UnitX;
        Matrix4x4 view = Matrix4x4.CreateLookAt(toSun, Vector3.Zero, up);

        Vector3 min = new(float.MaxValue);
        Vector3 max = new(float.MinValue);
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new(
                (corner & 1) == 0 ? boundsMin.X : boundsMax.X,
                (corner & 2) == 0 ? boundsMin.Y : boundsMax.Y,
                (corner & 4) == 0 ? boundsMin.Z : boundsMax.Z);
            Vector3 seen = Vector3.Transform(point, view);
            min = Vector3.Min(min, seen);
            max = Vector3.Max(max, seen);
        }

        // A square whose size and position only take values on a grid: as the camera moves, the
        // map shifts by whole texels, so the shadows' edges do not crawl.
        float size = MathF.Ceiling(MathF.Max(max.X - min.X, max.Y - min.Y) / SizeStep) * SizeStep;
        texelSize = size / mapSize;
        float left = MathF.Floor(min.X / texelSize) * texelSize;
        float bottom = MathF.Floor(min.Y / texelSize) * texelSize;

        // The view looks down -Z, so the nearest caster has the largest z.
        Matrix4x4 projection = Matrix4x4.CreateOrthographicOffCenter(
            left, left + size, bottom, bottom + size, -max.Z - DepthMargin, -min.Z + DepthMargin);
        return view * projection;
    }
}
