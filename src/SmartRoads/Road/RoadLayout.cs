using System.Numerics;

namespace SmartRoads.Road;

/// <summary>
/// Where the road runs and what it is like in cross-section: a straight street with a kerb on
/// either side, highest along its middle so that rain runs off to the kerbs. The lawn's level
/// is height 0; the tops of the kerbs are at that level and the road lies below it.
/// </summary>
/// <param name="Point">A point on the road's centre line (x, z), in metres.</param>
/// <param name="Along">Unit vector along the road (x, z).</param>
/// <param name="Width">Width of the road between the faces of the kerbs (m), channels included.</param>
/// <param name="ChannelWidth">Width of the concrete channel that runs along the foot of each kerb and carries the rain away (m).</param>
/// <param name="KerbWidth">Width of a kerb's top (m).</param>
/// <param name="KerbHeight">Height of a kerb's top above the road at its foot (m).</param>
/// <param name="Crossfall">How much the road rises from the kerbs to its middle, as rise over run.</param>
/// <param name="LineOffset">Distance of the painted lines from the kerbs (m): the edge of the parking lanes.</param>
/// <param name="LineWidth">Width of a painted line (m).</param>
public sealed record RoadLayout(
    Vector2 Point,
    Vector2 Along,
    float Width,
    float ChannelWidth,
    float KerbWidth,
    float KerbHeight,
    float Crossfall,
    float LineOffset,
    float LineWidth)
{
    /// <summary>A quiet street running east to west, a few metres north of the origin.</summary>
    public static RoadLayout Street { get; } = new(
        new Vector2(0f, -13f), Vector2.UnitX, Width: 8f, ChannelWidth: 0.30f, KerbWidth: 0.16f, KerbHeight: 0.12f,
        Crossfall: 0.025f, LineOffset: 2.2f, LineWidth: 0.1f);

    /// <summary>Half the width of everything the road takes up, kerbs included (m).</summary>
    public float HalfWidth => Width * 0.5f + KerbWidth;
}
