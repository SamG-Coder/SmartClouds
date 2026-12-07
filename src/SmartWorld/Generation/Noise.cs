using System.Numerics;
using System.Runtime.CompilerServices;

namespace SmartWorld.Generation;

/// <summary>
/// Noise for making land out of: smooth random fields worked out from where a point is and a
/// seed, with nothing stored. The same point and seed give the same number on any machine and in
/// any order, which is what lets a world be made a piece at a time and still be one world.
/// </summary>
internal static class Noise
{
    /// <summary>Unit vectors a quarter of a degree and more apart all round, for the slopes at the corners of the grid.</summary>
    private static readonly Vector2[] Directions = MakeDirections();

    private static Vector2[] MakeDirections()
    {
        var directions = new Vector2[256];
        for (int n = 0; n < directions.Length; n++)
        {
            float turn = (n + 0.5f) * MathF.Tau / directions.Length;
            directions[n] = new Vector2(MathF.Cos(turn), MathF.Sin(turn));
        }

        return directions;
    }

    /// <summary>Scrambles two whole numbers and a seed into one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Hash(int x, int y, uint seed)
    {
        uint h = seed ^ ((uint)x * 0x9E3779B1u) ^ ((uint)y * 0x85EBCA77u);
        h ^= h >> 15;
        h *= 0x2C1B3C6Du;
        h ^= h >> 12;
        h *= 0x297A2D39u;
        h ^= h >> 15;
        return h;
    }

    /// <summary>A number from 0 to 1 that belongs to a pair of whole numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Chance(int x, int y, uint seed) => (Hash(x, y, seed) >> 8) * (1f / 16777216f);

    /// <summary>Smooth noise, about -1 to 1, one swell to a unit of x or y.</summary>
    public static float At(float x, float y, uint seed) => WithSlope(x, y, seed).X;

    /// <summary>Smooth noise with how fast it changes: X = the noise (about -1 to 1), Y and Z = its change per unit along x and along y.</summary>
    public static Vector3 WithSlope(float x, float y, uint seed)
    {
        float fx = MathF.Floor(x), fy = MathF.Floor(y);
        int ix = (int)fx, iy = (int)fy;
        float u = x - fx, v = y - fy;
        Vector2 ga = Directions[Hash(ix, iy, seed) & 255], gb = Directions[Hash(ix + 1, iy, seed) & 255];
        Vector2 gc = Directions[Hash(ix, iy + 1, seed) & 255], gd = Directions[Hash(ix + 1, iy + 1, seed) & 255];
        float va = ga.X * u + ga.Y * v, vb = gb.X * (u - 1f) + gb.Y * v;
        float vc = gc.X * u + gc.Y * (v - 1f), vd = gd.X * (u - 1f) + gd.Y * (v - 1f);

        // Eased from corner to corner so that neither the noise nor its slope has a crease at the lines of the grid.
        float su = u * u * u * (u * (u * 6f - 15f) + 10f), sv = v * v * v * (v * (v * 6f - 15f) + 10f);
        float du = 30f * u * u * (u * (u - 2f) + 1f), dv = 30f * v * v * (v * (v - 2f) + 1f);
        float cross = va - vb - vc + vd;
        float value = va + su * (vb - va) + sv * (vc - va) + su * sv * cross;
        float dx = ga.X + su * (gb.X - ga.X) + sv * (gc.X - ga.X) + su * sv * (ga.X - gb.X - gc.X + gd.X) + du * (vb - va + sv * cross);
        float dy = ga.Y + su * (gb.Y - ga.Y) + sv * (gc.Y - ga.Y) + su * sv * (ga.Y - gb.Y - gc.Y + gd.Y) + dv * (vc - va + su * cross);
        return new Vector3(value, dx, dy) * 1.41f;   // (scaled to reach about -1 and 1)
    }

    /// <summary>Noise of several sizes laid on one another, each half the size and half the strength of the one before: about -1 to 1.</summary>
    /// <param name="size">How far across the largest swells are, in the units of <paramref name="x"/>.</param>
    public static float Layered(float x, float y, float size, int layers, uint seed)
    {
        float sum = 0f, strength = 1f, total = 0f, scale = 1f / size;
        for (int layer = 0; layer < layers; layer++)
        {
            sum += strength * At(x * scale, y * scale, seed + (uint)layer * 0x9E3779B9u);
            total += strength;
            strength *= 0.5f;
            scale *= 2.03f;   // (not quite double: the grids of the layers never line up)
        }

        return sum / total;
    }

    /// <summary>
    /// Layered noise in which each finer layer is weaker where the ones before it are steep: fine
    /// detail gathers on the heights and the floors and the slopes between run smooth, as water
    /// leaves them. From 0 to about 1. (After Quilez's slope-damped noise.)
    /// </summary>
    /// <param name="worn">How strongly steepness damps what is laid on it: 0 for plain layered noise.</param>
    public static float Worn(float x, float y, float size, int layers, float worn, uint seed)
    {
        float sum = 0f, strength = 1f, total = 0f, scale = 1f / size;
        Vector2 slope = Vector2.Zero;
        for (int layer = 0; layer < layers; layer++)
        {
            Vector3 n = WithSlope(x * scale, y * scale, seed + (uint)layer * 0x9E3779B9u);
            slope += new Vector2(n.Y, n.Z);
            sum += strength * (0.5f + 0.5f * n.X) / (1f + worn * slope.LengthSquared());
            total += strength;
            strength *= 0.5f;
            scale *= 2.03f;
        }

        return sum / total;
    }

    /// <summary>Layered noise folded at its middle, so that its swells meet in sharp crests: ranges of hills. From 0 (the floors) to 1 (the crests).</summary>
    public static float Ridged(float x, float y, float size, int layers, uint seed)
    {
        float sum = 0f, strength = 1f, total = 0f, scale = 1f / size;
        for (int layer = 0; layer < layers; layer++)
        {
            float crest = 1f - MathF.Abs(At(x * scale, y * scale, seed + (uint)layer * 0x9E3779B9u));
            sum += strength * crest * crest;
            total += strength;
            strength *= 0.5f;
            scale *= 2.03f;
        }

        return sum / total;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Smooth(float from, float to, float x)
    {
        float t = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
