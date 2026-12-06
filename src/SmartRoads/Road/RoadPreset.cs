namespace SmartRoads.Road;

/// <summary>
/// A named state of the road. The <see cref="RoadSystem"/> blends smoothly from whatever the road
/// looks like now to the chosen preset.
/// </summary>
/// <param name="Name">Display name; also accepted by the <c>--road</c> option.</param>
public sealed record RoadPreset(string Name, RoadSettings Settings)
{
    /// <summary>A street that has had some years of traffic, patched here and there. The reference photos.</summary>
    public static readonly RoadPreset Worn = new("Worn", new RoadSettings(Wear: 0.70f, Bleeding: 0.45f, Cracking: 0.20f, Patching: 0.50f, LineWear: 0.40f));

    /// <summary>Sealed last month: dark, coarse and clean, with bright lines.</summary>
    public static readonly RoadPreset Fresh = new("Fresh", new RoadSettings(Wear: 0.05f, Bleeding: 0.05f, Cracking: 0f, Patching: 0f, LineWear: 0.02f));

    /// <summary>Long overdue for resealing: polished, cracked, bled and patched, the lines half gone.</summary>
    public static readonly RoadPreset Tired = new("Tired", new RoadSettings(Wear: 0.95f, Bleeding: 0.75f, Cracking: 0.80f, Patching: 0.85f, LineWear: 0.80f));

    /// <summary>Presets in the order they are bound to keys.</summary>
    public static IReadOnlyList<RoadPreset> All { get; } = [Worn, Fresh, Tired];

    public static RoadPreset? Find(string name)
    {
        foreach (RoadPreset preset in All)
        {
            if (string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return preset;
            }
        }

        return null;
    }
}
