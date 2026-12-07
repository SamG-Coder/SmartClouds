namespace SmartWorld;

/// <summary>
/// The sizes a world is made to: how far apart its seas are, how high its mountains, how thick its
/// rivers run. Every length is in metres. The defaults make a land for walking: a new biome
/// every kilometre or two, a river to cross every so often, mountains a few hundred metres high.
/// </summary>
public sealed record WorldSettings
{
    /// <summary>How far it is, about, from one sea across the land to the next.</summary>
    public float ContinentSize { get; init; } = 7000f;

    /// <summary>How many of the world's cells have a sea in them, 0 to 1: with the size above, how much of the world is water.</summary>
    public float SeaShare { get; init; } = 0.8f;

    /// <summary>How far apart ranges of mountains are, and how wide a range is.</summary>
    public float RangeSize { get; init; } = 2600f;

    /// <summary>How high the highest mountains stand above the uplands they rise from.</summary>
    public float MountainHeight { get; init; } = 520f;

    /// <summary>How high the uplands in the middle of the land lie above the sea.</summary>
    public float UplandHeight { get; init; } = 110f;

    /// <summary>How deep the sea gets.</summary>
    public float SeaDepth { get; init; } = 45f;

    /// <summary>
    /// The spacing of the points that water is gathered at: one valley, about, to every so many metres.
    /// Rivers are these valleys once enough of them have run together.
    /// </summary>
    public float ValleySpacing { get; init; } = 300f;

    /// <summary>How many valleys have to run together, one after another, before the water in them is a stream; and how many make a river as large as rivers here get.</summary>
    public int StreamFrom { get; init; } = 3;
    public int RiverFull { get; init; } = 9;

    /// <summary>Half the width of the largest river's water.</summary>
    public float RiverHalfWidth { get; init; } = 11f;

    /// <summary>How far it is, about, from a warm part of the world to a cold one, and from a wet part to a dry one.</summary>
    public float ClimateSize { get; init; } = 9000f;

    /// <summary>How much colder it gets for each metre climbed (degrees C): far more than on Earth, where mountains are ten times the height.</summary>
    public float ColderPerMetre { get; init; } = 0.028f;
}
