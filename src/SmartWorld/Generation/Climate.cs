using System.Numerics;

namespace SmartWorld.Generation;

/// <summary>
/// The third layer: how warm and how wet it is. The world has no poles and no equator - it goes
/// on for ever every way - so warmth and rain wander over it as two broad fields of their own;
/// then the land has its say: higher is colder, far from the sea is drier, a mountain catches
/// rain and the side of a river is never short of water. What grows where follows from these two
/// numbers (<see cref="Biomes.BiomeMix.For"/>).
/// </summary>
internal sealed class Climate(uint seed, WorldSettings settings)
{
    /// <summary>
    /// The two broad fields at a spot, before the land has its say: X = how warm that part of the
    /// world is, Y = how damp, each about -1 to 1. (They change so slowly that whoever fills a
    /// square of the world need only ask every few metres.)
    /// </summary>
    public Vector2 Wander(Vector2 spot) => new(
        Noise.Layered(spot.X, spot.Y, settings.ClimateSize, 3, seed ^ 0xC1u),
        Noise.Layered(spot.X - 5431f, spot.Y + 8123f, 0.8f * settings.ClimateSize, 3, seed ^ 0xC2u));

    /// <summary>The climate at a spot.</summary>
    /// <param name="wander">The two broad fields there (<see cref="Wander"/>).</param>
    /// <param name="height">How high the ground is there (m).</param>
    /// <param name="inland">How far from the sea it lies, 0 at the shore towards 1 (see <see cref="Lift.Inland"/>).</param>
    /// <param name="mountains">How much of a mountain range it is part of.</param>
    /// <param name="wet">How near a river or a pool it is, 0 to 1.</param>
    /// <returns>Its mean warmth (degrees C) and its rain (mm a year).</returns>
    public (float Warmth, float Rain) At(Vector2 wander, float height, float inland, float mountains, float wet)
    {
        float warmth = 13f + 52f * wander.X - settings.ColderPerMetre * MathF.Max(height, 0f);
        float share = Math.Clamp(0.5f + 1.5f * wander.Y, 0f, 1f);
        float rain = 60f + 2700f * share * MathF.Sqrt(share);
        rain *= 1f - 0.30f * Noise.Smooth(0.35f, 0.95f, inland);   // drier far from the sea
        rain += 450f * mountains + 260f * wet;                      // mountains catch it; a river's side has it
        return (warmth, rain);
    }
}
