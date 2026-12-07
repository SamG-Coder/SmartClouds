using System.Numerics;
using SmartEngine.Scene;

namespace SmartEarth.Ground;

/// <summary>
/// The ground with whatever has been done to it: the ground as it was, and on it - or dug into it -
/// the heaps and holes of the <see cref="Earth"/>. What someone walking stands on.
/// </summary>
public sealed class DugGround(IGround under, Earth earth) : IGround
{
    public float HeightAt(Vector2 spot) => under.HeightAt(spot) + earth.HeightAt(spot);
}
