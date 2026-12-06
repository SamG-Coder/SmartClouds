using System.Numerics;

namespace SmartRoads.Road;

/// <summary>
/// Where the road runs and what it is like in cross-section: a straight street with a kerb and
/// a channel on either side, highest along its middle so that rain runs off to the channels. The
/// lawn's level is height 0; the tops of the kerbs are at that level and the road lies below it.
/// </summary>
/// <param name="Point">A point on the road's centre line (x, z), in metres.</param>
/// <param name="Along">Direction of the road (x, z); it is made a unit vector.</param>
/// <param name="Width">Width of the road between the feet of the kerbs (m), channels included.</param>
/// <param name="ChannelWidth">Width of the concrete channel that runs along the foot of each kerb and carries the rain away (m).</param>
/// <param name="KerbWidth">Width of a kerb, from its foot to its back (m).</param>
/// <param name="KerbHeight">Height of a kerb's top above the channel at its foot (m).</param>
/// <param name="Crossfall">How much the road rises from the channels to its middle, as rise over run.</param>
/// <param name="LineOffset">Distance of the painted lines from the feet of the kerbs (m): the edge of the parking lanes.</param>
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
    /// <summary>How far the top of a kerb's face leans back from its foot (m).</summary>
    public const float KerbLean = 0.035f;

    /// <summary>How much higher the edge of the asphalt stands than the channel beside it (m).</summary>
    public const float ChannelLip = 0.012f;

    /// <summary>The narrowest road the shaders' wheel paths and patches fit on (m).</summary>
    private const float NarrowestRoad = 5f;

    /// <summary>A quiet street running east to west, a few metres north of the origin.</summary>
    public static RoadLayout Street { get; } = new(
        new Vector2(0f, -13f), Vector2.UnitX, Width: 8f, ChannelWidth: 0.30f, KerbWidth: 0.16f, KerbHeight: 0.12f,
        Crossfall: 0.025f, LineOffset: 2.2f, LineWidth: 0.1f);

    public Vector2 Along { get; } = Along.LengthSquared() > 1e-12f
        ? Vector2.Normalize(Along)
        : throw new ArgumentException("The road needs a direction.", nameof(Along));

    public float Width { get; } = Width >= NarrowestRoad
        ? Width
        : throw new ArgumentOutOfRangeException(nameof(Width), $"A road has to be at least {NarrowestRoad} m wide.");

    public float KerbWidth { get; } = KerbWidth > KerbLean
        ? KerbWidth
        : throw new ArgumentOutOfRangeException(nameof(KerbWidth), $"A kerb has to be wider than its face leans back ({KerbLean} m).");

    public float KerbHeight { get; } = KerbHeight > 0f
        ? KerbHeight
        : throw new ArgumentOutOfRangeException(nameof(KerbHeight), "A kerb has to stand above the channel.");

    /// <summary>Half the width of everything the road takes up, kerbs included (m).</summary>
    public float HalfWidth => Width * 0.5f + KerbWidth;
}
