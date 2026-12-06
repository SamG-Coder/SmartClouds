using System.Numerics;

namespace SmartEngine.Scene;

/// <summary>The ground, as far as someone walking on it is concerned: how high it is at each spot.</summary>
public interface IGround
{
    /// <summary>Height of the ground (m) at a spot given by its x and z.</summary>
    float HeightAt(Vector2 spot);
}

/// <summary>Level ground at one height everywhere.</summary>
public sealed class FlatGround(float height = 0f) : IGround
{
    public float HeightAt(Vector2 spot) => height;
}
