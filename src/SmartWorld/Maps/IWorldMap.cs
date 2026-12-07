using System.Numerics;
using SmartEngine.Scene;
using SmartWorld.Biomes;

namespace SmartWorld.Maps;

/// <summary>What the world is like at one spot.</summary>
/// <param name="Height">How high the ground is (m): 0 is the level of the sea.</param>
/// <param name="Water">The height of the water's surface, where the spot is under water - the sea, a river, a pool; otherwise negative infinity.</param>
/// <param name="Warmth">The mean temperature (degrees C).</param>
/// <param name="Rain">The rain in a year (mm).</param>
/// <param name="Biomes">What grows there.</param>
/// <param name="Wet">How near water it is, 0 to 1: 1 at the edge of a river or a pool, nothing some tens of metres off (more beside a river than a stream).</param>
public readonly record struct GroundPoint(float Height, float Water, float Warmth, float Rain, BiomeMix Biomes, float Wet = 0f)
{
    /// <summary>True if the spot is under water.</summary>
    public bool UnderWater => Water > Height;
}

/// <summary>
/// A square of the world, worked out all at once: the ground at the points of a grid, row by row.
/// Whoever wants a piece of the world makes one of these the size and fineness they need - a few
/// centimetres between points underfoot, tens of metres for the far hills - and has a map fill it.
/// </summary>
public sealed class WorldTile(int across)
{
    /// <summary>Points along its side.</summary>
    public int Across { get; } = across;

    /// <summary>The corner with the least x and z (m), and the distance from point to point.</summary>
    public Vector2 Origin { get; set; }
    public float Spacing { get; set; } = 1f;

    /// <summary>The ground's height at each point (m).</summary>
    public float[] Height { get; } = new float[across * across];

    /// <summary>The water's surface at each point (m); negative infinity where there is none.</summary>
    public float[] Water { get; } = new float[across * across];

    /// <summary>What grows at each point: the number of the biome that prevails (<see cref="Biome.All"/>), of the one it is passing into, and how much of that there is (0 to 127: 0 to a half).</summary>
    public byte[] Biome { get; } = new byte[across * across];
    public byte[] Other { get; } = new byte[across * across];
    public byte[] OtherShare { get; } = new byte[across * across];

    /// <summary>How near water each point is, 0 (dry) to 255 (at the water's edge).</summary>
    public byte[] Wet { get; } = new byte[across * across];

    /// <summary>Where a point of the grid lies (x, z).</summary>
    public Vector2 Spot(int column, int row) => Origin + new Vector2(column, row) * Spacing;
}

/// <summary>
/// A map: the world a game is played on, as far as anything needs to know of it - how high the
/// ground is at any spot, where there is water, what grows. There are two: a level plane
/// (<see cref="FlatMap"/>) and an endless land made from a seed (<see cref="BiomeMap"/>). A map
/// draws nothing and keeps nothing of what is built or dug: it is only the ground as it was.
/// </summary>
public interface IWorldMap : IGround
{
    /// <summary>What the map is called.</summary>
    string Name { get; }

    /// <summary>The world at a spot.</summary>
    GroundPoint At(Vector2 spot);

    /// <summary>
    /// Fills a square of the world. Any square can be asked for at any time, in any order and from
    /// any thread: what a point of the world is like depends on where it is and on nothing else.
    /// </summary>
    void Fill(WorldTile tile);
}

/// <summary>The plain map: level ground at one height for ever, all of it lawn.</summary>
public sealed class FlatMap(float height = 0f) : IWorldMap
{
    public string Name => "Flat";

    public float HeightAt(Vector2 spot) => height;

    public GroundPoint At(Vector2 spot) => new(height, float.NegativeInfinity, 14f, 700f, new BiomeMix(Biome.Grassland, Biome.Grassland, 0f));

    public void Fill(WorldTile tile)
    {
        Array.Fill(tile.Height, height);
        Array.Fill(tile.Water, float.NegativeInfinity);
        Array.Fill(tile.Biome, Biome.Grassland.Number);
        Array.Fill(tile.Other, Biome.Grassland.Number);
        Array.Clear(tile.OtherShare);
        Array.Clear(tile.Wet);
    }
}
