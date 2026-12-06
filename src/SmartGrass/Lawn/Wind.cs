using System.Numerics;

namespace SmartGrass.Lawn;

/// <summary>
/// The wind over the lawn. Gusts are a fixed pattern that travels downwind (see
/// <c>Shaders/include/wind.glsl</c>); this class keeps track of how far it has travelled.
/// </summary>
public sealed class Wind
{
    public const float MaxSpeed = 15f;

    /// <summary>
    /// Distance after which the gust pattern is back where it started: a multiple of both
    /// GUST_SIZE and RIPPLE_SIZE in wind.glsl, so wrapping the drift here is invisible.
    /// </summary>
    private const float PatternRepeat = 91f;

    private const float DegreesToRadians = MathF.PI / 180f;

    private float _speed = 2.5f;
    private Vector2 _drift;

    /// <summary>Metres per second. A light breeze is 2 to 3; at 8 the lawn is being flattened.</summary>
    public float Speed
    {
        get => _speed;
        set => _speed = Math.Clamp(value, 0f, MaxSpeed);
    }

    /// <summary>Direction the wind blows towards, in degrees (0 = east, 90 = south).</summary>
    public float DirectionDegrees { get; set; } = 30f;

    /// <summary>How much the wind varies from place to place and moment to moment, 0 = steady to 1 = gusty.</summary>
    public float Gustiness { get; set; } = 0.8f;

    /// <summary>Unit vector the wind blows towards (x, z).</summary>
    public Vector2 Direction => new(
        MathF.Cos(DirectionDegrees * DegreesToRadians), MathF.Sin(DirectionDegrees * DegreesToRadians));

    /// <summary>How far the gust pattern has travelled, in metres (x, z). A position, so changing the wind never makes the lawn jump.</summary>
    public Vector2 Drift => _drift;

    public void Update(float simulationSeconds)
    {
        _drift += Direction * Speed * simulationSeconds;
        _drift = new Vector2(Wrap(_drift.X), Wrap(_drift.Y));
    }

    private static float Wrap(float value) => value - PatternRepeat * MathF.Floor(value / PatternRepeat);
}
