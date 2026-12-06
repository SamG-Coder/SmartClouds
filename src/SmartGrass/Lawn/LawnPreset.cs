namespace SmartGrass.Lawn;

/// <summary>
/// A named state of the lawn. The <see cref="LawnSystem"/> blends smoothly from whatever the lawn
/// looks like now to the chosen preset, so switching never pops.
/// </summary>
/// <param name="Name">Display name; also accepted by the <c>--lawn</c> option.</param>
/// <param name="Vitality">Share of the grass that is alive, 0 to 1. The rest is dead and straw-coloured.</param>
/// <param name="Cover">Share of the ground that has a plant on it, 0 to 1.</param>
/// <param name="Patchiness">How unevenly both are spread: 0 = the same everywhere, 1 = lush patches next to dead ones.</param>
/// <param name="BladeLength">Length of a full-grown blade in metres.</param>
/// <param name="Thatch">Dead grass lying on the soil, 0 = none to 1 = a thick mat.</param>
/// <param name="Weeds">Broad-leaved weeds, 0 = none to 1 = as many as there is room for.</param>
public sealed record LawnPreset(
    string Name,
    float Vitality,
    float Cover,
    float Patchiness,
    float BladeLength,
    float Thatch,
    float Weeds)
{
    /// <summary>A lawn at the end of a dry summer: a mat of straw with scattered green tufts. The reference photos.</summary>
    public static readonly LawnPreset Parched = new("Parched", 0.60f, 0.80f, 0.75f, 0.045f, 0.90f, 0.45f);

    /// <summary>Half recovered: green patches spreading through the straw.</summary>
    public static readonly LawnPreset Patchy = new("Patchy", 0.62f, 0.62f, 0.90f, 0.080f, 0.70f, 0.50f);

    /// <summary>A healthy, recently mown lawn.</summary>
    public static readonly LawnPreset Mown = new("Mown", 1.00f, 1.00f, 0.15f, 0.055f, 0.10f, 0.08f);

    /// <summary>Left to grow: long grass, lush and full of weeds.</summary>
    public static readonly LawnPreset Meadow = new("Meadow", 0.95f, 0.95f, 0.35f, 0.200f, 0.25f, 0.80f);

    /// <summary>Worn to the soil, with a few survivors.</summary>
    public static readonly LawnPreset Bare = new("Bare", 0.30f, 0.10f, 0.60f, 0.060f, 0.30f, 0.15f);

    /// <summary>Presets in the order they are bound to the number keys.</summary>
    public static IReadOnlyList<LawnPreset> All { get; } = [Parched, Patchy, Mown, Meadow, Bare];

    public static LawnPreset? Find(string name)
    {
        foreach (LawnPreset preset in All)
        {
            if (string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return preset;
            }
        }

        return null;
    }
}
