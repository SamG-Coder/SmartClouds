namespace SmartClouds.Clouds;

/// <summary>
/// A named sky. The <see cref="WeatherSystem"/> blends smoothly from whatever the sky looks like
/// now to the chosen preset, so switching never pops.
/// </summary>
/// <param name="Name">Display name; also accepted by the <c>--weather</c> option.</param>
/// <param name="Coverage">Fraction of sky covered by the main layer, 0 to 1.</param>
/// <param name="CloudType">0 = thin flat sheets, 1 = tall cumulus.</param>
/// <param name="Density">Extinction per metre at full density.</param>
/// <param name="WindSpeed">Metres per second.</param>
/// <param name="WindDirectionDegrees">Direction the clouds travel towards (0 = east, 90 = south).</param>
/// <param name="CirrusAmount">Fibrous high cloud, 0 to 1.</param>
/// <param name="RippleAmount">Rippled high cloud, 0 to 1.</param>
internal sealed record WeatherPreset(
    string Name,
    float Coverage,
    float CloudType,
    float Density,
    float WindSpeed,
    float WindDirectionDegrees,
    float CirrusAmount,
    float RippleAmount)
{
    /// <summary>Deep blue sky with a few small puffs and wisps.</summary>
    public static readonly WeatherPreset Clear = new("Clear", 0.16f, 0.10f, 0.009f, 8f, 20f, 0.30f, 0.00f);

    /// <summary>Scattered fair-weather cumulus with plenty of blue between them.</summary>
    public static readonly WeatherPreset Scattered = new("Scattered", 0.38f, 0.30f, 0.010f, 11f, 25f, 0.25f, 0.15f);

    /// <summary>Broken altocumulus and cumulus clumps with a mackerel sky above: the reference photos.</summary>
    public static readonly WeatherPreset Broken = new("Broken", 0.58f, 0.20f, 0.010f, 14f, 30f, 0.30f, 0.25f);

    /// <summary>Nearly continuous lumpy deck with a few gaps.</summary>
    public static readonly WeatherPreset Overcast = new("Overcast", 0.92f, 0.35f, 0.012f, 16f, 40f, 0.10f, 0.15f);

    /// <summary>Fewer but taller, denser cumulus.</summary>
    public static readonly WeatherPreset Towering = new("Towering", 0.42f, 0.85f, 0.020f, 9f, 15f, 0.15f, 0.00f);

    /// <summary>Presets in the order they are bound to the number keys.</summary>
    public static IReadOnlyList<WeatherPreset> All { get; } = [Clear, Scattered, Broken, Overcast, Towering];

    public static WeatherPreset? Find(string name)
    {
        foreach (WeatherPreset preset in All)
        {
            if (string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return preset;
            }
        }

        return null;
    }
}
