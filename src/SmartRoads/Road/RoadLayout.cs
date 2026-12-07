using System.Numerics;
using SmartEngine.Scene;

namespace SmartRoads.Road;

/// <summary>
/// Where the road runs and what the street is like in cross-section: a straight road with a
/// kerb and a channel on either side, highest along its middle so that rain runs off to the
/// channels; beyond each kerb a verge of lawn, a concrete footpath, and a row of bricks edging
/// the lawn behind it. The lawn's level is height 0; the tops of the kerbs are at that level
/// and the road lies below it.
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
/// <param name="VergeWidth">Width of the strip of lawn between each kerb and its footpath (m).</param>
/// <param name="PathWidth">Width of each footpath (m); 0 for none.</param>
/// <param name="EdgingGap">Width of the lawn between each footpath and the row of bricks behind it (m); negative for no bricks.</param>
public sealed record RoadLayout(
    Vector2 Point,
    Vector2 Along,
    float Width,
    float ChannelWidth,
    float KerbWidth,
    float KerbHeight,
    float Crossfall,
    float LineOffset,
    float LineWidth,
    float VergeWidth,
    float PathWidth,
    float EdgingGap) : IGround
{
    /// <summary>How far the top of a kerb's face leans back from its foot (m).</summary>
    public const float KerbLean = 0.035f;

    /// <summary>How much higher the edge of the asphalt stands than the channel beside it (m).</summary>
    public const float ChannelLip = 0.012f;

    /// <summary>The narrowest road the shaders' wheel paths and patches fit on (m).</summary>
    private const float NarrowestRoad = 5f;

    /// <summary>
    /// A quiet street running east to west, a few metres north of the origin. Its centre line and
    /// its footpaths lie on multiples of 1.2 m from the origin - the grid buildings are set out on -
    /// so that whatever is built up to a footpath meets it edge to edge.
    /// </summary>
    public static RoadLayout Street { get; } = new(
        new Vector2(0f, -13.2f), Vector2.UnitX, Width: 8f, ChannelWidth: 0.30f, KerbWidth: 0.16f, KerbHeight: 0.12f,
        Crossfall: 0.025f, LineOffset: 2.2f, LineWidth: 0.1f, VergeWidth: 3.04f, PathWidth: 1.2f, EdgingGap: 0.45f);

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

    /// <summary>
    /// Length of one slab of footpath, from joint to joint (m): the grooves fall on multiples of it
    /// from where the road starts. It is the step of the grid buildings are set out on, so the
    /// street's footpaths are cut where a path built up to them is.
    /// </summary>
    public const float SlabLength = 1.2f;

    /// <summary>How far a footpath stands above the lawn's soil (m): as far as a path that is built does, so the two meet level.</summary>
    public const float PathHeight = 0.02f;

    /// <summary>Length and width of an edging brick as it lies, on its side (m).</summary>
    public const float BrickLength = 0.230f;
    public const float BrickWidth = 0.076f;

    /// <summary>Room on either side of the row for bricks that sit a little out of line (m).</summary>
    public const float BrickPlay = 0.008f;

    /// <summary>How far the bricks stand above the lawn's soil (m).</summary>
    public const float BrickHeight = 0.015f;

    /// <summary>Half the width of the road, kerbs included (m).</summary>
    public float HalfWidth => Width * 0.5f + KerbWidth;

    /// <summary>Distance from the centre line to the near edge of each footpath (m).</summary>
    public float PathStart => HalfWidth + VergeWidth;

    /// <summary>Distance from the centre line to the near edge of each row of bricks, play included (m).</summary>
    public float EdgingStart => PathStart + PathWidth + EdgingGap - BrickPlay;

    /// <summary>Width of the ground a row of bricks takes up, play included (m).</summary>
    public const float EdgingWidth = BrickWidth + 2f * BrickPlay;

    public bool HasPaths => PathWidth > 0f;

    public bool HasEdging => HasPaths && EdgingGap >= 0f;

    /// <summary>
    /// Everything the street paves, as strips parallel to the road: for each, how far its middle
    /// is from the centre line (m, to one side or the other) and half its width (m). The lawn has
    /// to leave these bare.
    /// </summary>
    public IEnumerable<(float Offset, float HalfWidth)> Paved()
    {
        yield return (0f, HalfWidth);
        if (HasPaths)
        {
            float middle = PathStart + PathWidth * 0.5f;
            yield return (middle, PathWidth * 0.5f);
            yield return (-middle, PathWidth * 0.5f);
        }

        if (HasEdging)
        {
            float middle = EdgingStart + EdgingWidth * 0.5f;
            yield return (middle, EdgingWidth * 0.5f);
            yield return (-middle, EdgingWidth * 0.5f);
        }
    }

    /// <summary>
    /// Height of the street's surface at a spot (x, z), in metres above the lawn's level: below it
    /// on the road, a little above it on a footpath or a brick, and 0 off the street altogether.
    /// The same cross-section as the mesh in <c>Shaders/road.vert</c>.
    /// </summary>
    public float HeightAt(Vector2 spot)
    {
        Vector2 from = spot - Point;
        float across = MathF.Abs(from.Y * Along.X - from.X * Along.Y);   // distance from the centre line
        float foot = Width * 0.5f;                                        // where the kerbs' feet are
        float edge = foot - ChannelWidth;                                 // where the asphalt ends
        float edgeHeight = ChannelLip - KerbHeight;

        if (across < edge) return edgeHeight + Crossfall * (edge - across);
        if (across < foot) return float.Lerp(edgeHeight, -KerbHeight, (across - edge) / ChannelWidth);
        if (across < foot + KerbLean) return float.Lerp(-KerbHeight, 0f, (across - foot) / KerbLean);
        if (HasPaths && across >= PathStart && across <= PathStart + PathWidth) return PathHeight;
        if (HasEdging && across >= EdgingStart + BrickPlay && across <= EdgingStart + BrickPlay + BrickWidth) return BrickHeight;
        return 0f;
    }

    /// <summary>The middle of a strip that lies <paramref name="offset"/> metres to one side of the centre line (x, z).</summary>
    public Vector2 PointBeside(float offset) => Point + new Vector2(-Along.Y, Along.X) * offset;
}
