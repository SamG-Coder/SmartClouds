namespace SmartWorld.Biomes;

/// <summary>
/// What covers the ground at a spot, as whoever grows the plants on it needs to know: how much of
/// it has a plant on it and how much of that is alive, the dead grass lying on it, the weeds, how
/// tall the grass grows, what the bare ground is like where it shows, and how many fallen leaves.
/// Every biome has one (<see cref="Biome.Ground"/>); a spot's is its biomes' mixed, then changed
/// by what is there - water near, a steep slope, a river over it.
/// </summary>
/// <param name="Living">Share of the grass that is alive, 0 to 1; the rest is dead and straw-coloured.</param>
/// <param name="Cover">Share of the ground with a plant on it, 0 (bare) to 1.</param>
/// <param name="Patchiness">How unevenly both are spread: 0 the same everywhere, 1 lush patches next to dead ones.</param>
/// <param name="Thatch">Dead grass lying on the ground, 0 to 1.</param>
/// <param name="Weeds">Broad-leaved weeds, 0 to 1.</param>
/// <param name="GrassHeight">How long a full-grown blade of grass is (m).</param>
/// <param name="Soil">What the bare ground is, as a place along the soils: <see cref="Loam"/>, <see cref="Crust"/>, <see cref="Sand"/>, <see cref="Stone"/>, <see cref="Snow"/>; between two, some of each.</param>
/// <param name="Litter">Fallen leaves lying on it, 0 to 1.</param>
/// <param name="Tussocks">Clumps of grass, a hand or two across, standing out of the rest, 0 to 1: dry grassland has them.</param>
/// <param name="Pebbles">Small stones lying on the bare ground, 0 to 1.</param>
/// <param name="Cracks">How cracked the bare ground's crust is, 0 to 1.</param>
public readonly record struct GroundCover(
    float Living, float Cover, float Patchiness, float Thatch, float Weeds, float GrassHeight, float Soil, float Litter,
    float Tussocks = 0f, float Pebbles = 0f, float Cracks = 0f)
{
    /// <summary>Dark crumbly earth, as under a lawn.</summary>
    public const float Loam = 0f;

    /// <summary>Pale sandy clay baked into a crust, as where a dry lawn has worn through.</summary>
    public const float Crust = 0.25f;

    /// <summary>Loose sand, as on a beach.</summary>
    public const float Sand = 0.5f;

    /// <summary>Bare rock and scree.</summary>
    public const float Stone = 0.75f;

    /// <summary>Snow and ice.</summary>
    public const float Snow = 1f;

    /// <summary>The longest grass that can be told (m): the most a <see cref="GrassHeight"/> is packed as.</summary>
    public const float TallestGrass = 0.4f;

    /// <summary>Nothing growing, nothing lying: bare ground of a kind.</summary>
    public static GroundCover Bare(float soil) => new(0f, 0f, 0f, 0f, 0f, 0.05f, soil, 0f);

    /// <summary>Some of one and the rest of another.</summary>
    public static GroundCover Mix(in GroundCover from, in GroundCover to, float share) => new(
        from.Living + (to.Living - from.Living) * share,
        from.Cover + (to.Cover - from.Cover) * share,
        from.Patchiness + (to.Patchiness - from.Patchiness) * share,
        from.Thatch + (to.Thatch - from.Thatch) * share,
        from.Weeds + (to.Weeds - from.Weeds) * share,
        from.GrassHeight + (to.GrassHeight - from.GrassHeight) * share,
        from.Soil + (to.Soil - from.Soil) * share,
        from.Litter + (to.Litter - from.Litter) * share,
        from.Tussocks + (to.Tussocks - from.Tussocks) * share,
        from.Pebbles + (to.Pebbles - from.Pebbles) * share,
        from.Cracks + (to.Cracks - from.Cracks) * share);

    /// <summary>
    /// The numbers as bytes, four to a whole number, in the order they are listed - the grass height
    /// as a share of <see cref="TallestGrass"/> - and the last five bytes kept for kinds of cover to
    /// come. This is how a map of the ground hands them on to whoever draws it (the lawn's
    /// <c>land.glsl</c> reads them back).
    /// </summary>
    public Packed Pack() => new(
        Byte(Living) | Byte(Cover) << 8 | Byte(Patchiness) << 16 | Byte(Thatch) << 24,
        Byte(Weeds) | Byte(GrassHeight / TallestGrass) << 8 | Byte(Soil) << 16 | Byte(Litter) << 24,
        Byte(Tussocks) | Byte(Pebbles) << 8 | Byte(Cracks) << 16,
        0u);

    /// <summary>A cover as four whole numbers (<see cref="Pack"/>).</summary>
    public readonly record struct Packed(uint A, uint B, uint C, uint D);

    private static uint Byte(float share) => (uint)Math.Clamp((int)(share * 255f + 0.5f), 0, 255);
}
