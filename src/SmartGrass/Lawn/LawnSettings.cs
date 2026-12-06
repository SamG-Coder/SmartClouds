namespace SmartGrass.Lawn;

/// <summary>
/// The state of the lawn that is being drawn right now. The <see cref="LawnSystem"/> moves these
/// values towards the chosen <see cref="LawnPreset"/>; the renderer only reads them.
/// </summary>
public sealed class LawnSettings
{
    /// <summary>Share of the grass that is alive, 0 to 1.</summary>
    public float Vitality { get; set; }

    /// <summary>Share of the ground that has a plant on it, 0 to 1.</summary>
    public float Cover { get; set; }

    /// <summary>How unevenly vitality and cover are spread, 0 to 1.</summary>
    public float Patchiness { get; set; }

    /// <summary>Length of a full-grown blade in metres.</summary>
    public float BladeLength { get; set; }

    /// <summary>Dead grass lying on the soil, 0 to 1.</summary>
    public float Thatch { get; set; }

    /// <summary>Broad-leaved weeds, 0 to 1.</summary>
    public float Weeds { get; set; }

    /// <summary>
    /// Metres of ground one repeat of the lawn map covers: the lawn's pattern of patches comes round
    /// again after this distance. A whole number of tiles (see Rendering/GrassField).
    /// </summary>
    public float MapTile { get; } = 25.6f;
}
